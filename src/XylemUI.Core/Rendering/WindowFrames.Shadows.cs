using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.Text;
using XylemUI.Text.LineBreak;

namespace XylemUI;

/// <content>
/// The shadows of text (design §4.8, "文字の影", row T14): which ones a text has, and what goes under it.
/// </content>
internal sealed partial class WindowFrames
{
    // Added to a node's pushed scopes, of which there are four at most (a transform, a cut-out, an opacity, a clip to a path), when the
    // node pushed the shadows its text has too. CutToPath is a multiple of it.
    private const int ShadowsPushed = 8;

    // The selected parts of the line whose shadows are drawn, from left to right: more than one where the direction changes (design §4.2).
    private readonly List<(float Left, float Right)> _selectedParts = [];

    // The shadows the text leaves drawn now take when they have none of their own: those of the nearest node around that says so. A field,
    // as a parameter of DrawNode made each node's draw about 10 ns longer (the PR for Issue #551); a node that says it keeps the ones
    // around it in _outerShadows while its subtree is drawn.
    private TextShadows? _textShadows;
    private TextShadows?[] _outerShadows = [];
    private int _outerShadowCount;

    // The text drawn last whose shadows follow their changes, and the ones it is drawn with in this frame.
    private TextLeaf? _movingText;
    private TextShadows? _movingShadows;

    private bool _highContrast;

    /// <summary>
    /// Gets or sets a value indicating whether the window is in high contrast (<see cref="SystemAppearance.HighContrast"/>), in which no
    /// shadow of text is drawn, as Chromium's forced colors draw none. Another value draws the window and its popups again.
    /// </summary>
    internal bool HighContrast
    {
        get => _highContrast;
        set => ChangeHighContrast(value);
    }

    private void ChangeHighContrast(bool highContrast)
    {
        if (highContrast != _highContrast)
        {
            _highContrast = highContrast;
            _window.MarkRootsToBuild();
        }
    }

    private void PushShadows(TextShadows shadows)
    {
        if (_outerShadowCount == _outerShadows.Length)
        {
            Array.Resize(ref _outerShadows, Math.Max(4, _outerShadowCount * 2));
        }

        _outerShadows[_outerShadowCount++] = _textShadows;
        _textShadows = shadows;
    }

    private void PopShadows() => _textShadows = _outerShadows[--_outerShadowCount];

    // After a list: none are around the next one's root, also when the draw threw in the middle.
    private void ResetShadows()
    {
        _textShadows = null;
        _movingText = null;
        _movingShadows = null;
        _outerShadowCount = 0;
    }

    // The shadows a text is drawn with where its ranges say none: its own, or those around it. A text whose shadows follow their
    // changes has them from its transition, which leaves the ones the text holds as they are.
    private TextShadows? OwnShadows(TextLeaf text) => (ReferenceEquals(text, _movingText) ? _movingShadows : text.Shadows) ?? _textShadows;

    // The shadows of a node that follow their changes: a container's go to its subtree, a text's to its own drawing alone, not to the
    // inline objects in it.
    private void FollowShadows(NodeTransitions transitions, TextLeaf? text, ref TextShadows? shadows)
    {
        if (text is null)
        {
            shadows = transitions.ApplyTextShadows(FrameTime, shadows, _textShadows);
            return;
        }

        _movingText = text;
        _movingShadows = transitions.ApplyTextShadows(FrameTime, text.Shadows ?? shadows, _textShadows);
    }

    // Whether a text says or takes shadows, which may be the empty list. The check every text's draw makes.
    private bool HasShadows(TextLeaf text) => OwnShadows(text) is not null || text.Ranges is { HasShadows: true };

    // What goes under a leaf's text: the backgrounds of its ranges, then all its shadows, so that no shadow lies on the text or on the
    // background of its neighbor. The selection's background comes after, over the shadows that reach it. Returns whether it drew them;
    // a leaf without a shadow to draw is left as it is.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool DrawUnderText(TextLeaf text, float left, float y, in Vector4 clip)
    {
        TextShadows? own = OwnShadows(text);
        TextRanges? ranges = text.Ranges;
        if (
            _highContrast
            || (own is not { Count: > 0 } && ranges is not { HasShadows: true })
            || text.Shaped?.Result is not { } result
            || text.LineBreaks is not { Committed: >= 0 } cache
        )
        {
            return false;
        }

        LineBreakEntry entry = cache[cache.Committed];
        LineLayoutResult layout = entry.Layout;
        TrimmedText trim = cache.IsTrimmed ? entry.Trim : default;
        LeafSelection? selection = text.Selection is { IsEmpty: false } selected ? selected : null;
        if (ranges is not null)
        {
            float top = y;
            foreach (LaidLine line in layout.Lines)
            {
                float height = LayoutEngine.TextLine(text, result, line.Span).Height;
                float x = left + text.LineLeft(line.Width);
                if (!IsBeside(clip, x, top, x + line.Width, top + height) || !IsLineBeside(clip, text, x, top, line.Width, height))
                {
                    DrawBackgrounds(ranges, layout.Glyphs.Slice(line.GlyphStart, line.GlyphCount), default, x - line.HangsLeft, top, height);
                }

                top += height;
            }
        }

        float at = y;
        foreach (LaidLine line in layout.Lines)
        {
            (float height, float baseline) = LayoutEngine.TextLine(text, result, line.Span);
            float x = left + text.LineLeft(line.Width);
            if (!IsBeside(clip, x, at, x + line.Width, at + height) || !IsLineBeside(clip, text, x, at, line.Width, height))
            {
                ReadOnlySpan<LaidGlyph> glyphs = layout.Glyphs.Slice(line.GlyphStart, line.GlyphCount);
                DrawLineShadows(ranges, own, selection, result, trim, glyphs, x - line.HangsLeft, at + baseline);
            }

            at += height;
        }

        return true;
    }

    // The shadows of one line: of its glyphs, cut where the shadows change and where the selection starts and ends, then of its
    // decorations. A range's own shadows replace the leaf's, and selected text has none.
    private void DrawLineShadows(
        TextRanges? ranges,
        TextShadows? own,
        LeafSelection? selection,
        ShapingResult result,
        in TrimmedText trim,
        ReadOnlySpan<LaidGlyph> glyphs,
        float x,
        float baseline
    )
    {
        ReadOnlySpan<PaintRun> paint = ranges is null ? default : ranges.Paint;
        var pieces = new SelectedPieces(glyphs, paint, selection, result, trim);
        int from = 0;
        float at = 0;
        TextShadows? current = null;
        _selectedParts.Clear();
        while (pieces.Next(out int start, out PaintRun run, out bool selected, out float left, out float right))
        {
            TextShadows? shadows = selected ? null : (ranges is null ? null : Look(ranges, run).Shadows) ?? own;
            if (!TextShadows.Same(current, shadows))
            {
                DrawGlyphShadows(current, result, glyphs[from..start], x + at, baseline);
                (from, at, current) = (start, left, shadows);
            }

            if (selected)
            {
                _selectedParts.Add((x + left, x + right));
            }
        }

        DrawGlyphShadows(current, result, glyphs[from..], x + at, baseline);
        if (ranges is null)
        {
            return;
        }

        var decorated = new Pieces(glyphs, paint, byFont: true);
        while (decorated.Next(out int start, out int end, out PaintRun run, out float left, out float right))
        {
            SpanStyle look = Look(ranges, run);
            if (
                look.Decoration is not { Lines: not DecorationLines.None, Composition: false } decoration
                || (look.Shadows ?? own) is not { Count: > 0 } shadows
                || right <= left
                || glyphs[start].IsPlaceholder
            )
            {
                continue;
            }

            int font = glyphs[start].Run;
            float size = result.GlyphStyles[font].Size * result.GlyphRuns[font].Scale;
            for (int i = shadows.Count - 1; i >= 0; i--)
            {
                if (shadows[i].Color.A > 0)
                {
                    var ink = new LineInk(default, shadows[i]);
                    DrawDecoration(decoration, result.GlyphRuns[font].Font, size, glyphs[start..end], x + left, x + right, baseline, ink);
                }
            }
        }
    }

    // The shadows of a run of glyphs, the last of the list first, so that the first lies on top.
    private void DrawGlyphShadows(TextShadows? shadows, ShapingResult result, ReadOnlySpan<LaidGlyph> glyphs, float x, float baseline)
    {
        if (shadows is null)
        {
            return;
        }

        for (int i = shadows.Count - 1; i >= 0; i--)
        {
            if (shadows[i].Color.A > 0)
            {
                _building.DrawLineShadow(glyphs, result.GlyphRuns, result.GlyphStyles, _atlas, x, baseline, shadows[i], _textRendering.IsAliased);
            }
        }
    }

    // One shadow of a piece of a decoration's line, whose pattern starts at `origin`. Without a blur it is the line itself, moved, in the
    // shadow's color; with one, each dot or dash has a shadow of its own, by the formula of a box's shadow.
    private void DrawDecorationShadow(
        DecorationStyle style,
        float size,
        float origin,
        float from,
        float to,
        float center,
        float thickness,
        in TextShadow shadow
    )
    {
        if (!(to > from))
        {
            return;
        }

        if (shadow.BlurRadius == 0)
        {
            float x = shadow.Offset.X;
            var ink = new LineInk(shadow.Color);
            DrawDecorationPiece(style, size, origin + x, from + x, to + x, center + shadow.Offset.Y, thickness, ink);
            return;
        }

        if (style == DecorationStyle.Wavy)
        {
            // The wave itself, blurred (the decision https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8298832912).
            if (thickness > 0)
            {
                _building.PushTransform(Matrix3x2.CreateTranslation(from, center));
                var ink = new Stroke(new Paint(shadow.Color), thickness);
                var blurred = new PathShadow(shadow.Color, shadow.Offset, shadow.BlurRadius);
                _building.DrawShadow(_building.Waves.Get(thickness, from - origin, to - from), ink, blurred);
                _building.Pop();
            }

            return;
        }

        float unit = size / 14;
        (float on, float off) = style switch
        {
            DecorationStyle.Dotted => (unit, 1.5f * unit),
            DecorationStyle.Dashed => (4 * unit, 2 * unit),
            _ => (0f, 0f),
        };
        float top = center - (thickness / 2);
        float period = on + off;
        if (period == 0)
        {
            _building.DrawRectShadow(from, top, to - from, thickness, shadow);
            return;
        }

        if (period * _building.Scale < 0.25f)
        {
            // A pattern finer than a quarter of a pixel is an even line of the share it covers: its dots are not counted out one by one.
            DrawEvenShadow(from, to, center, thickness, on / period, shadow);
            return;
        }

        for (int i = (int)MathF.Floor((from - origin) / period); origin + (i * period) < to; i++)
        {
            float start = MathF.Max(origin + (i * period), from);
            float end = MathF.Min(origin + (i * period) + on, to);
            if (end > start)
            {
                _building.DrawRectShadow(start, top, end - start, thickness, shadow);
            }
        }
    }

    // The shadow of a line that covers a share of a band, in the middle of its height.
    private void DrawEvenShadow(float from, float to, float center, float height, float share, in TextShadow shadow)
    {
        Color color = shadow.Color;
        var even = new Color(color.R, color.G, color.B, (byte)MathF.Round(color.A * share));
        _building.DrawRectShadow(from, center - (height / 2), to - from, height, shadow with { Color = even });
    }

    // What a decoration's lines are drawn as: the lines in a color, or one of their shadows, left out where the selection is
    // (_selectedParts). A plain struct, as RingEntry.
    private readonly struct LineInk(Color color, TextShadow? shadow = null)
    {
        public Color Color { get; } = color;

        public TextShadow? Shadow { get; } = shadow;
    }
}
