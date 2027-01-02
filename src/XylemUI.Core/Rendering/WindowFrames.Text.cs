using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.Text;
using XylemUI.Text.LineBreak;

namespace XylemUI;

internal sealed partial class WindowFrames
{
    // The space between the two lines of a double decoration, in logical pixels (SkParagraph's kDoubleDecorationSpacing,
    // src/Decorations.cpp line 21).
    private const float DoubleSpacing = 3;

    // One line of a text leaf with ranges (design §4.8), in SkParagraph's order (src/TextLine.cpp lines 201 to 233): the
    // backgrounds, the text, then the decorations. The line's glyphs are cut where the look's range changes, and for the text and
    // the decorations also where the font run does, as the decorations take the metrics of their run's font. The room of an inline
    // object takes its range's background, as CSS's inline-block does and SkParagraph's placeholder; it draws no glyph, and the
    // decorations stop at it, as they do at an inline-block (Avalonia draws neither). Of the text, only the glyphs near the clip.
    private void DrawRanges(
        TextRanges ranges,
        ShapingResult result,
        ReadOnlySpan<LaidGlyph> glyphs,
        in GlyphWindow near,
        float x,
        float top,
        float height,
        float baseline,
        Color color,
        bool backgrounds
    )
    {
        ReadOnlySpan<PaintRun> paint = ranges.Paint;
        if (backgrounds && ranges.HasBackgrounds)
        {
            DrawBackgrounds(ranges, glyphs[..near.End], near, x, top, height);
        }

        // The text: one glyph run for each piece of one color, whatever else changes along it.
        ReadOnlySpan<LaidGlyph> shown = glyphs[..near.End];
        var pieces = new Pieces(shown, paint, byFont: false, near);
        int from = near.Start;
        float at = near.Pen;
        Color? current = null;
        while (pieces.Next(out int start, out int _, out PaintRun run, out float left, out float _))
        {
            Color ink = Look(ranges, run).Color ?? color;
            if (current is { } open && open != ink)
            {
                DrawGlyphs(ranges, result, shown[from..start], x, at, baseline, open);
                from = start;
                at = left;
            }

            current = ink;
        }

        if (current is { } last)
        {
            DrawGlyphs(ranges, result, shown[from..], x, at, baseline, last);
        }

        if (!ranges.HasDecorations)
        {
            return;
        }

        pieces = new Pieces(glyphs, paint, byFont: true);
        while (pieces.Next(out int start, out int end, out PaintRun run, out float left, out float right))
        {
            SpanStyle look = Look(ranges, run);
            if (look.Decoration is { Lines: not DecorationLines.None } decoration && right > left && !glyphs[start].IsPlaceholder)
            {
                int font = glyphs[start].Run;
                float size = result.GlyphStyles[font].Size * result.GlyphRuns[font].Scale;
                Color ink = decoration.Color ?? look.Color ?? color;
                (float lineLeft, float lineRight) = Inset(decoration, glyphs, start, end, run, left, right);
                if (lineRight > lineLeft)
                {
                    DrawDecoration(
                        decoration,
                        result.GlyphRuns[font].Font,
                        size,
                        glyphs[start..end],
                        x + lineLeft,
                        x + lineRight,
                        baseline,
                        new LineInk(ink)
                    );
                }
            }
        }
    }

    // The backgrounds of a line's ranges, from the first glyph of `near` on.
    private void DrawBackgrounds(TextRanges ranges, ReadOnlySpan<LaidGlyph> glyphs, in GlyphWindow near, float x, float top, float height)
    {
        var pieces = new Pieces(glyphs, ranges.Paint, byFont: false, near);
        while (pieces.Next(out int _, out int _, out PaintRun run, out float left, out float right))
        {
            if (Look(ranges, run).Background is { } background && right > left)
            {
                _building.FillRect(x + left, top, right - left, height, background);
            }
        }
    }

    // One line that a selection reaches (design §4.10, "Drawing"), with or without ranges, in DrawRanges' order: the glyphs are
    // also cut at the selection's ends; the selection's background goes over the range's, and its text color takes the place of
    // the range's. The room of an inline object is not selected. A line the selection does not reach goes through DrawRanges or
    // the plain glyph run, as before the selection (row P02b2: checking the selection in DrawRanges made the ranged leaves' draw
    // stage of rich-text 4 to 14 % longer).
    private void DrawSelected(
        TextRanges? ranges,
        LeafSelection selection,
        ShapingResult result,
        in TrimmedText trim,
        ReadOnlySpan<LaidGlyph> glyphs,
        in GlyphWindow near,
        float x,
        float top,
        float height,
        float baseline,
        Color color,
        bool backgrounds
    )
    {
        // The colors the selection has, or Windows' as the tree reads them now (design §4.10, "Drawing").
        Color selectedBackground = selection.Background ?? _tree.TextEditing.SelectionBackground;
        Color selectedInk = selection.Foreground ?? _tree.TextEditing.SelectionForeground;
        ReadOnlySpan<PaintRun> paint = ranges is null ? default : ranges.Paint;
        ReadOnlySpan<LaidGlyph> shown = glyphs[..near.End];
        var pieces = new SelectedPieces(shown, paint, selection, result, trim, near);
        while (pieces.Next(out int _, out PaintRun run, out bool selected, out float left, out float right))
        {
            if (backgrounds && ranges is not null && Look(ranges, run).Background is { } background && right > left)
            {
                _building.FillRect(x + left, top, right - left, height, background);
            }

            if (selected && right > left)
            {
                _building.FillRect(x + left, top, right - left, height, selectedBackground);
            }
        }

        pieces = new SelectedPieces(shown, paint, selection, result, trim, near);
        int from = near.Start;
        float at = near.Pen;
        Color? current = null;
        while (pieces.Next(out int start, out PaintRun run, out bool selected, out float left, out float _))
        {
            Color ink = selected ? selectedInk : (ranges is null ? null : Look(ranges, run).Color) ?? color;
            if (current is { } open && open != ink)
            {
                DrawSelectedGlyphs(ranges, result, shown[from..start], x, at, baseline, open);
                from = start;
                at = left;
            }

            current = ink;
        }

        if (current is { } last)
        {
            DrawSelectedGlyphs(ranges, result, shown[from..], x, at, baseline, last);
        }

        if (ranges is not { HasDecorations: true })
        {
            return;
        }

        var decorated = new Pieces(glyphs, paint, byFont: true);
        while (decorated.Next(out int start, out int end, out PaintRun run, out float left, out float right))
        {
            SpanStyle look = Look(ranges, run);
            if (look.Decoration is { Lines: not DecorationLines.None } decoration && right > left && !glyphs[start].IsPlaceholder)
            {
                int font = glyphs[start].Run;
                float size = result.GlyphStyles[font].Size * result.GlyphRuns[font].Scale;
                Color ink = decoration.Color ?? look.Color ?? color;
                (float lineLeft, float lineRight) = Inset(decoration, glyphs, start, end, run, left, right);
                if (lineRight > lineLeft)
                {
                    DrawDecoration(
                        decoration,
                        result.GlyphRuns[font].Font,
                        size,
                        glyphs[start..end],
                        x + lineLeft,
                        x + lineRight,
                        baseline,
                        new LineInk(ink)
                    );
                }
            }
        }
    }

    // The ends of a decoration's piece: a clause of a composition's is shortened by 1 logical pixel where the piece starts or ends
    // its range or its line, and not where a range is split across font runs (design §4.7, "Drawing the text being composed").
    private static (float From, float To) Inset(
        in TextDecoration decoration,
        ReadOnlySpan<LaidGlyph> glyphs,
        int start,
        int end,
        in PaintRun run,
        float left,
        float right
    )
    {
        if (!decoration.Composition)
        {
            return (left, right);
        }

        bool startsRange = start == 0 || !InRun(run, glyphs[start - 1].Cluster);
        bool endsRange = end == glyphs.Length || !InRun(run, glyphs[end].Cluster);
        return (startsRange ? left + ClauseGap : left, endsRange ? right - ClauseGap : right);
    }

    // The logical pixels a clause's underline is shortened by at each end (Blink's 1 px).
    private const float ClauseGap = 1;

    private static bool InRun(in PaintRun run, int cluster) => cluster >= run.Start && cluster < run.Start + run.Length;

    // A glyph run of one color of a selected line: with ranges, around the rooms of the inline objects.
    private void DrawSelectedGlyphs(
        TextRanges? ranges,
        ShapingResult result,
        ReadOnlySpan<LaidGlyph> glyphs,
        float x,
        float pen,
        float baseline,
        Color color
    )
    {
        if (ranges is null)
        {
            DrawGlyphs(result, glyphs, x, pen, baseline, color);
        }
        else
        {
            DrawGlyphs(ranges, result, glyphs, x, pen, baseline, color);
        }
    }

    // A glyph run of one color, `pen` from the first glyph of its line, at `x`; with inline objects, a run on each side of each one's
    // room, which has no glyph to draw.
    private void DrawGlyphs(TextRanges ranges, ShapingResult result, ReadOnlySpan<LaidGlyph> glyphs, float x, float pen, float baseline, Color color)
    {
        if (!ranges.HasInlines)
        {
            DrawGlyphs(result, glyphs, x, pen, baseline, color);
            return;
        }

        int from = 0;
        float at = pen;
        for (int g = 0; g < glyphs.Length; g++)
        {
            if (glyphs[g].IsPlaceholder)
            {
                DrawGlyphs(result, glyphs[from..g], x, at, baseline, color);
                from = g + 1;
                at = pen + glyphs[g].Advance;
            }

            pen += glyphs[g].Advance;
        }

        DrawGlyphs(result, glyphs[from..], x, at, baseline, color);
    }

    private void DrawGlyphs(ShapingResult result, ReadOnlySpan<LaidGlyph> glyphs, float x, float pen, float baseline, Color color) =>
        _building.DrawLine(
            glyphs,
            result.GlyphRuns,
            result.GlyphStyles,
            _atlas,
            x,
            baseline,
            color,
            _textRendering.Coverage,
            _textRendering.IsAliased,
            pen
        );

    // A range's look: its own fields, under those of its link's hovered style while a pointer is over the link.
    private static SpanStyle Look(TextRanges ranges, in PaintRun run)
    {
        var own = new SpanStyle(Color: run.Color, Background: run.Background, Decoration: run.Decoration, Shadows: ranges.ShadowsOf(run));
        return run.Link >= 0 && run.Link == ranges.HoveredLink ? ranges.Links[run.Link].Hovered.Over(own) : own;
    }

    // The lines of a decoration under a piece of a line from `left` to `right`, as SkParagraph places them (src/Decorations.cpp
    // lines 139 to 204): the font's thickness and positions, or a fourteenth of the size and its defaults where the font has
    // none. An underline and an overline skip the glyphs' outlines; a line through does not.
    private void DrawDecoration(
        in TextDecoration decoration,
        Font font,
        float size,
        ReadOnlySpan<LaidGlyph> glyphs,
        float left,
        float right,
        float baseline,
        in LineInk ink
    )
    {
        DecorationMetrics metrics = font.Decorations;
        float units = size / font.UnitsPerEm;
        float underline = metrics.UnderlineSize is > 0 and int u ? u * units : size / 14;
        foreach (
            DecorationLines line in (ReadOnlySpan<DecorationLines>)[DecorationLines.Underline, DecorationLines.Overline, DecorationLines.LineThrough]
        )
        {
            if ((decoration.Lines & line) == 0)
            {
                continue;
            }

            // The line is centered on the font's offset (y up), as SkParagraph and Avalonia center theirs (Avalonia's
            // TextDecoration.cs lines 193, 196, and 258 to 261), though OpenType calls post.underlinePosition and
            // OS/2.yStrikeoutPosition the line's top. GPUI does not read the font's offset.
            float own = line == DecorationLines.LineThrough && metrics.StrikeoutSize is > 0 and int s ? s * units : underline;
            float thickness = own * decoration.Thickness;
            float center = line switch
            {
                DecorationLines.Underline => metrics.UnderlineOffset is < 0 and int offset ? -offset * units : thickness,
                DecorationLines.Overline => -font.Ascent * units,
                _ => metrics.StrikeoutOffset is int offset ? -offset * units : -(metrics.XHeight ?? 0) * units / 2,
            };
            bool skips = line != DecorationLines.LineThrough && !decoration.Composition;
            DrawDecorationLine(decoration.Style, font, size, glyphs, left, right, baseline, center, thickness, skips, ink);
            if (decoration.Style == DecorationStyle.Double)
            {
                DrawDecorationLine(decoration.Style, font, size, glyphs, left, right, baseline, center + DoubleSpacing, thickness, skips, ink);
            }
        }
    }

    // One line of a decoration, its center `center` below the baseline, cut where the glyphs' outlines cross it when it skips them: each crossing widened by
    // the line's thickness on both sides, and a piece shorter than a twelfth of an em before a crossing left out (Avalonia's
    // Avalonia.Base/Media/TextDecoration.cs lines 213 to 252, whose comment says the math is Chrome's).
    private void DrawDecorationLine(
        DecorationStyle style,
        Font font,
        float size,
        ReadOnlySpan<LaidGlyph> glyphs,
        float left,
        float right,
        float baseline,
        float center,
        float thickness,
        bool skips,
        in LineInk ink
    )
    {
        float y = baseline + center;
        if (!skips || _tree.Text is not { } text)
        {
            DrawDecorationPiece(style, size, left, left, right, y, thickness, ink);
            return;
        }

        // A wave reaches as far as the line is thick, half of it by its curve.
        float reach = style == DecorationStyle.Wavy ? thickness : thickness / 2;
        float top = (center - reach) / size;
        float bottom = (center + reach) / size;
        float last = left;
        float pen = left;
        foreach (LaidGlyph glyph in glyphs)
        {
            // The band from the glyph's own baseline: a glyph raised by its offset meets the line lower in its outline.
            float lift = glyph.OffsetY / size;
            if (text.Intercepts.Intercept(font, glyph.GlyphId, top + lift, bottom + lift, out float from, out float to))
            {
                float origin = pen + glyph.OffsetX;
                float start = MathF.Min(origin + (from * size) - thickness, right);
                float end = origin + (to * size) + thickness;
                if (start > last && last + (size / 12) < start)
                {
                    DrawDecorationPiece(style, size, left, last, start, y, thickness, ink);
                }

                last = MathF.Max(last, end);
            }

            pen += glyph.Advance;
        }

        if (last < right)
        {
            DrawDecorationPiece(style, size, left, last, right, y, thickness, ink);
        }
    }

    // A piece of a decoration's line, a line with flat ends: the rectangle SkParagraph fills (draw_line_as_rect, src/Decorations.cpp lines 11 to 19),
    // at its thickness. A FillRect would put its edges on pixels, and the 0.7 px underline of a 14 px text would be 0 or 1 px. A
    // dotted or dashed one keeps the pattern of the whole line, which starts at `origin` (SkParagraph's intervals: a dot of a
    // fourteenth of the size and a gap of 1.5 dots; a dash of four and a gap of two), and a wavy one its wave.
    private void DrawDecorationPiece(
        DecorationStyle style,
        float size,
        float origin,
        float from,
        float to,
        float center,
        float thickness,
        in LineInk ink
    )
    {
        if (ink.Shadow is { } shadow)
        {
            // The parts of the line between those selected.
            foreach ((float left, float right) in _selectedParts)
            {
                DrawDecorationShadow(style, size, origin, from, MathF.Min(to, left), center, thickness, shadow);
                from = MathF.Max(from, right);
            }

            DrawDecorationShadow(style, size, origin, from, to, center, thickness, shadow);
            return;
        }

        if (style == DecorationStyle.Wavy)
        {
            if (thickness > 0 && to > from)
            {
                _building.PushTransform(Matrix3x2.CreateTranslation(from, center));
                _building.DrawPath(_building.Waves.Get(thickness, from - origin, to - from), new Stroke(new Paint(ink.Color), thickness));
                _building.Pop();
            }

            return;
        }

        float unit = size / 14;
        Dash? dash = style switch
        {
            DecorationStyle.Dotted => new Dash(unit, 1.5f * unit, from - origin),
            DecorationStyle.Dashed => new Dash(4 * unit, 2 * unit, from - origin),
            _ => null,
        };
        _building.DrawLine(from, center, to, center, new Stroke(new Paint(ink.Color), thickness, LineCap.Flat, dash));
    }

    // The pieces of a line's glyphs that share a range of the look, and with byFont a font run too: their glyphs, their range,
    // and where they start and end from the line's first glyph. The glyphs are in the order they are drawn, so the clusters go back
    // only where a part runs right to left, and the ranges are walked from the last one found, at first that of the first glyph of
    // `near`.
    private ref struct Pieces(ReadOnlySpan<LaidGlyph> glyphs, ReadOnlySpan<PaintRun> paint, bool byFont, GlyphWindow near = default)
    {
        private readonly ReadOnlySpan<LaidGlyph> _glyphs = glyphs;
        private readonly ReadOnlySpan<PaintRun> _paint = paint;
        private int _next = near.Start;
        private int _range = near.Start == 0 ? 0 : RangeAt(paint, glyphs[near.Start].Cluster);
        private float _pen = near.Pen;

        public bool Next(out int start, out int end, out PaintRun run, out float left, out float right)
        {
            start = _next;
            left = _pen;
            if (_next >= _glyphs.Length)
            {
                end = start;
                run = default;
                right = left;
                return false;
            }

            _range = RangeOf(_glyphs[_next].Cluster);
            int font = _glyphs[_next].Run;
            while (_next < _glyphs.Length && RangeOf(_glyphs[_next].Cluster) == _range && (!byFont || _glyphs[_next].Run == font))
            {
                _pen += _glyphs[_next].Advance;
                _next++;
            }

            end = _next;
            run = _paint[_range];
            right = _pen;
            return true;
        }

        // The range of a cluster, from the one the last piece was in on.
        private int RangeOf(int cluster)
        {
            int range = _range;
            while (range > 0 && cluster < _paint[range].Start)
            {
                range--;
            }

            while (range + 1 < _paint.Length && cluster >= _paint[range + 1].Start)
            {
                range++;
            }

            return range;
        }
    }

    // The pieces of a line that a selection may reach: the glyphs that share a range of the look (when there are ranges) and whether
    // the selection holds them, with their range, and where they start and end from the line's left edge.
    private ref struct SelectedPieces(
        ReadOnlySpan<LaidGlyph> glyphs,
        ReadOnlySpan<PaintRun> paint,
        LeafSelection? selection,
        ShapingResult result,
        TrimmedText trim,
        GlyphWindow near = default
    )
    {
        private readonly ReadOnlySpan<LaidGlyph> _glyphs = glyphs;
        private readonly ReadOnlySpan<PaintRun> _paint = paint;
        private int _next = near.Start;
        private int _range = near.Start == 0 ? 0 : RangeAt(paint, glyphs[near.Start].Cluster);
        private float _pen = near.Pen;

        public bool Next(out int start, out PaintRun run, out bool selected, out float left, out float right)
        {
            start = _next;
            left = _pen;
            if (_next >= _glyphs.Length)
            {
                run = default;
                selected = false;
                right = left;
                return false;
            }

            _range = RangeOf(_glyphs[_next].Cluster);
            selected = Selected(_glyphs[_next]);
            while (_next < _glyphs.Length && RangeOf(_glyphs[_next].Cluster) == _range && Selected(_glyphs[_next]) == selected)
            {
                _pen += _glyphs[_next].Advance;
                _next++;
            }

            run = _paint.IsEmpty ? default : _paint[_range];
            right = _pen;
            return true;
        }

        // Whether the selection holds a glyph: the one of a cluster it holds, not the room of an inline object. The ellipsis of a
        // trimmed line stands for the text it hid, and is selected where the selection reaches that text (design §4.13).
        private readonly bool Selected(in LaidGlyph glyph) =>
            selection is not null
            && (
                result.IsEllipsis(glyph)
                    ? selection.Start < trim.HiddenEnd && selection.End > trim.HiddenStart
                    : !glyph.IsPlaceholder && selection.Holds(glyph.Cluster)
            );

        // The range of a cluster, from the one the last piece was in on; 0 with no ranges.
        private int RangeOf(int cluster)
        {
            int range = _range;
            while (range > 0 && cluster < _paint[range].Start)
            {
                range--;
            }

            while (range + 1 < _paint.Length && cluster >= _paint[range + 1].Start)
            {
                range++;
            }

            return range;
        }
    }

    // The glyphs of a line that can show inside the clip (design §5.0, "Glyphs beside the clip"): all of a line that is not long.
    private static GlyphWindow Near(LineLayoutResult layout, int index, ShapingResult result, float x, in Vector4 clip)
    {
        int count = layout.Lines[index].GlyphCount;
        return count >= LineLayoutResult.LongLine && (float.IsFinite(clip.X) || float.IsFinite(clip.Z))
            ? layout.Near(index, result.GlyphRuns, result.GlyphStyles, clip.X - x, clip.Z - x)
            : new GlyphWindow(0, count, 0);
    }

    // Whether a rectangle is wholly outside the clip (DisplayList.ClipOfText). An edge that is not a number is not.
    private static bool IsBeside(in Vector4 clip, float left, float top, float right, float bottom) =>
        bottom < clip.Y || top > clip.W || right < clip.X || left > clip.Z;

    // Whether nothing a leaf's text draws can show inside the clip, from the leaf's box and its overhang alone. A leaf inside the clip
    // pays for the comparisons.
    private bool IsTextBeside(in Vector4 clip, TextLeaf text, float x, float y, in Rect rect)
    {
        byte overhang = text.Overhang;
        float past = overhang == TextLeaf.UnknownOverhang ? 0 : overhang;
        return IsBeside(clip, x - past, y - past, x + rect.Width + past, y + rect.Height + past) && IsMeasuredTextBeside(clip, text, x, y, rect);
    }

    // The same for a leaf whose box is outside: its overhang is measured when it is not known.
    private bool IsMeasuredTextBeside(in Vector4 clip, TextLeaf text, float x, float y, in Rect rect)
    {
        if (text.Overhang == TextLeaf.UnknownOverhang)
        {
            text.Overhang = OverhangOf(text, rect);
        }

        VerifyOverhang(text, rect);
        float past = text.Overhang + OuterShadowReach(text);
        return text.Overhang != TextLeaf.FarOverhang && IsBeside(clip, x - past, y - past, x + rect.Width + past, y + rect.Height + past);
    }

    // Whether nothing a line draws can show inside the clip (design §5.0, "Lines beside the clip"): its box with what its glyphs, its
    // decorations, and its shadows reach past it. Asked only for a line whose box is outside, so that a line inside pays for four
    // comparisons.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool IsLineBeside(in Vector4 clip, TextLeaf text, float x, float top, float width, float height)
    {
        byte overhang = LineOverhangOf(text);
        float past = overhang + OuterShadowReach(text);
        return overhang != TextLeaf.FarOverhang && IsBeside(clip, x - past, top - past, x + width + past, top + height + past);
    }

    // How far past its box a leaf's text draws on the side it reaches farthest: what its lines draw past their own boxes, and how far
    // these are past the leaf's.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static byte OverhangOf(TextLeaf text, in Rect rect)
    {
        if (text.Shaped?.Result is not { } result || text.LineBreaks is not { Committed: >= 0 } cache)
        {
            return 0;
        }

        byte each = LineOverhangOf(text);
        if (each == TextLeaf.FarOverhang)
        {
            return each;
        }

        if (text.IsVertical)
        {
            return WholePixels(each + VerticalOutside(text, result, cache[cache.Committed].Layout.Lines, rect));
        }

        float outside = 0;
        float top = text.PaddingBorder.Top;
        foreach (LaidLine line in cache[cache.Committed].Layout.Lines)
        {
            float left = text.PaddingBorder.Left + text.LineLeft(line.Width);
            outside = MathF.Max(outside, MathF.Max(-left, left + line.Width - rect.Width));
            outside = MathF.Max(outside, -top);
            top += LayoutEngine.TextLine(text, result, line.Span).Height;
        }

        return WholePixels(each + MathF.Max(outside, top - rect.Height));
    }

    // How far past its own box any of a leaf's committed lines draws: kept with the leaf until its lines or its look change.
    private static byte LineOverhangOf(TextLeaf text)
    {
        if (text.LineOverhang == TextLeaf.UnknownOverhang)
        {
            text.LineOverhang = ReadLineOverhang(text);
        }

        return text.LineOverhang;
    }

    // The walk over the glyphs, the decorations, and the shadows the text says itself. Those around it, and those that move, are added
    // when a clip is compared (OuterShadowReach): they change with no change to the text.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static byte ReadLineOverhang(TextLeaf text)
    {
        if (text.Shaped?.Result is not { } result || text.LineBreaks is not { Committed: >= 0 } cache)
        {
            return 0;
        }

        LineLayoutResult layout = cache[cache.Committed].Layout;
        float decorated = DecorationReach(text, result);
        float past = 0;
        foreach (LaidLine line in layout.Lines)
        {
            (float height, float baseline) = LayoutEngine.TextLine(text, result, line.Span);
            LineReach reach = layout.ReachOf(line, result.GlyphRuns, result.GlyphStyles);
            past = MathF.Max(past, MathF.Max(-reach.Left, reach.Right - line.Width));
            past = MathF.Max(past, MathF.Max(reach.Above, decorated) - baseline);
            past = MathF.Max(past, MathF.Max(reach.Below, decorated) + baseline - height);
        }

        return WholePixels(past + ShadowReach(text));
    }

    // A distance in whole pixels, or FarOverhang: for one the byte does not hold, and for one that is not a number.
    private static byte WholePixels(float distance) => distance <= TextLeaf.FarOverhang - 1 ? (byte)MathF.Ceiling(distance) : TextLeaf.FarOverhang;

    // That the overhangs kept are still enough: a change that should have forgotten them fails at the next frame that draws the text.
    [Conditional("DEBUG")]
    private static void VerifyOverhang(TextLeaf text, in Rect rect)
    {
        VerifyLineOverhang(text);
        if (OverhangOf(text, rect) > text.Overhang)
        {
            FailOverhang();
        }
    }

    [Conditional("DEBUG")]
    private static void VerifyLineOverhang(TextLeaf text)
    {
        if (text.LineOverhang != TextLeaf.UnknownOverhang && ReadLineOverhang(text) > text.LineOverhang)
        {
            FailOverhang();
        }
    }

    private static void FailOverhang() =>
        Invariant.Fail("A text draws farther out than it did when its overhang was measured; forget the overhang at the change.");

    // How far from the baseline the decorations of a text's ranges can draw, above or below.
    private static float DecorationReach(TextLeaf text, ShapingResult result)
    {
        if (text.Ranges is not { HasDecorations: true } ranges)
        {
            return 0;
        }

        float thickness = 0;
        foreach (PaintRun run in ranges.Paint)
        {
            thickness = MathF.Max(thickness, Look(ranges, run).Decoration?.Thickness ?? 0);
        }

        float far = 0;
        for (int i = 0; i < result.GlyphRuns.Length; i++)
        {
            FontRun run = result.GlyphRuns[i];
            far = MathF.Max(far, DecorationReach(run.Font, result.GlyphStyles[i].Size * run.Scale, thickness));
        }

        return far;
    }

    // How far from the baseline a decoration of a font can draw, above or below: the farthest of the three lines DrawDecoration
    // places, half the thickness more, and the second line of a double one or the height of a wave, whose curve is a thickness high.
    private static float DecorationReach(Font font, float size, float factor)
    {
        DecorationMetrics metrics = font.Decorations;
        float units = size / font.UnitsPerEm;
        float thickness = MathF.Max(size / 14, Math.Max(metrics.UnderlineSize ?? 0, metrics.StrikeoutSize ?? 0) * units) * factor;
        int center = Math.Max(Math.Abs(metrics.UnderlineOffset ?? 0), Math.Max(Math.Abs(metrics.StrikeoutOffset ?? 0), Math.Abs(font.Ascent)));
        return (Math.Max(center, Math.Abs(metrics.XHeight ?? 0)) * units) + (1.5f * thickness) + DoubleSpacing;
    }

    // How far past the text the shadows it says itself go, on the side they go farthest.
    private static float ShadowReach(TextLeaf text)
    {
        float reach = ShadowReach(text.Shadows);
        if (text.Ranges is { HasShadows: true } ranges)
        {
            foreach (PaintRun run in ranges.Paint)
            {
                reach = MathF.Max(reach, ShadowReach(Look(ranges, run).Shadows));
            }
        }

        return reach;
    }

    // The same for the shadows that come from around the text, or that move in this frame.
    private float OuterShadowReach(TextLeaf text) => _textShadows is null && !ReferenceEquals(text, _movingText) ? 0 : ShadowReach(OwnShadows(text));

    // The farthest offset, and twice the blur's radius, which is four standard deviations; the image of a glyph's shadow ends at three.
    private static float ShadowReach(TextShadows? shadows)
    {
        float reach = 0;
        for (int i = 0; i < (shadows?.Count ?? 0); i++)
        {
            Vector2 offset = Vector2.Abs(shadows![i].Offset);
            reach = MathF.Max(reach, MathF.Max(offset.X, offset.Y) + (2 * shadows[i].BlurRadius));
        }

        return reach;
    }

    // The range of the look that holds a cluster in the middle of a line, which a walk from the line's start would reach.
    private static int RangeAt(ReadOnlySpan<PaintRun> paint, int cluster)
    {
        int low = 0;
        int high = paint.Length - 1;
        while (low < high)
        {
            int middle = (low + high + 1) >>> 1;
            if (paint[middle].Start <= cluster)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }
}
