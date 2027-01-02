using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.Text;
using XylemUI.Text.LineBreak;

namespace XylemUI;

// The drawing of a vertical text leaf (design §4.16, "行" and "寝かせた字の描画"): its backgrounds, its shadows, and its glyphs, each in
// the colors of its range. The decorations' lines and the selection come with row P03c6.
internal sealed partial class WindowFrames
{
    // The lines of the height the layout committed, from the content box's top left corner.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawVerticalText(TextLeaf text, float left, float top, float contentWidth, Color color, in Vector4 clip)
    {
        if (text.Shaped?.Result is not { } result || text.LineBreaks is not { Committed: >= 0 } cache)
        {
            return;
        }

        VerifyLineOverhang(text);
        LineLayoutResult layout = cache[cache.Committed].Layout;
        TextShadows? shadows = OwnShadows(text);
        if (text.Ranges is { HasBackgrounds: true })
        {
            DrawVerticalLines(VerticalLayer.Backgrounds, text, result, layout, left, top, contentWidth, color, shadows, clip);
        }

        if (!_highContrast && (shadows is { Count: > 0 } || text.Ranges is { HasShadows: true }))
        {
            DrawVerticalLines(VerticalLayer.Shadows, text, result, layout, left, top, contentWidth, color, shadows, clip);
        }

        DrawVerticalLines(VerticalLayer.Glyphs, text, result, layout, left, top, contentWidth, color, shadows, clip);
    }

    // One layer of every line that can show inside the clip, so that no line's background or shadow lies over another's glyphs.
    private void DrawVerticalLines(
        VerticalLayer layer,
        TextLeaf text,
        ShapingResult result,
        LineLayoutResult layout,
        float left,
        float top,
        float contentWidth,
        Color color,
        TextShadows? shadows,
        in Vector4 clip
    )
    {
        float stacked = 0;
        ReadOnlySpan<LaidLine> lines = layout.Lines;
        for (int i = 0; i < lines.Length; i++)
        {
            LaidLine line = lines[i];
            (float across, float center) = LayoutEngine.TextLine(text, result, line.Span);
            float x = left + LayoutEngine.VerticalLeft(text, contentWidth, stacked, across, 0, across);
            float y = top + text.LineLeft(line.Width);
            stacked += across;
            if (IsBeside(clip, x, y, x + across, y + line.Width) && IsLineBeside(clip, text, x, y, across, line.Width))
            {
                continue;
            }

            y -= line.HangsLeft;

            // The glyphs of a long line near the clip, which is along the line here.
            GlyphWindow near = Near(layout, i, result, y, new Vector4(clip.Y, clip.X, clip.W, clip.Z));
            ReadOnlySpan<LaidGlyph> glyphs = layout.Glyphs.Slice(line.GlyphStart, line.GlyphCount)[..near.End];
            DrawVerticalLine(layer, text.Ranges, result, glyphs, near, x, across, x + across - center, y, color, shadows);
        }
    }

    // One layer of a line, cut where the look's range changes what the layer draws.
    private void DrawVerticalLine(
        VerticalLayer layer,
        TextRanges? ranges,
        ShapingResult result,
        ReadOnlySpan<LaidGlyph> glyphs,
        in GlyphWindow near,
        float x,
        float across,
        float center,
        float y,
        Color color,
        TextShadows? shadows
    )
    {
        if (ranges is null)
        {
            DrawVerticalGlyphs(layer, result, glyphs[near.Start..], center, y, near.Pen, color, shadows);
            return;
        }

        var pieces = new Pieces(glyphs, ranges.Paint, byFont: false, near);
        while (pieces.Next(out int start, out int end, out PaintRun run, out float from, out float to))
        {
            SpanStyle look = Look(ranges, run);
            if (layer != VerticalLayer.Backgrounds)
            {
                DrawVerticalGlyphs(layer, result, glyphs[start..end], center, y, from, look.Color ?? color, look.Shadows ?? shadows);
            }
            else if (look.Background is { } background && to > from)
            {
                _building.FillRect(x, y + from, across, to - from, background);
            }
        }
    }

    // A piece of a line of one color and one list of shadows: the glyphs, or the shadows, the last of the list first.
    private void DrawVerticalGlyphs(
        VerticalLayer layer,
        ShapingResult result,
        ReadOnlySpan<LaidGlyph> glyphs,
        float center,
        float y,
        float pen,
        Color color,
        TextShadows? shadows
    )
    {
        bool aliased = _textRendering.IsAliased;
        if (layer == VerticalLayer.Glyphs)
        {
            _building.DrawColumn(glyphs, result.GlyphRuns, result.GlyphStyles, _atlas, center, y, color, _textRendering.Coverage, aliased, pen);
            return;
        }

        for (int i = (shadows?.Count ?? 0) - 1; i >= 0; i--)
        {
            if (shadows![i].Color.A > 0)
            {
                _building.DrawColumnShadow(glyphs, result.GlyphRuns, result.GlyphStyles, _atlas, center, y, shadows[i], aliased, pen);
            }
        }
    }

    // OverhangOf for a vertical leaf: how far its lines are past its box on any side.
    private static float VerticalOutside(TextLeaf text, ShapingResult result, ReadOnlySpan<LaidLine> lines, in Rect rect)
    {
        Edges edges = text.PaddingBorder;
        float contentWidth = Math.Max(0, rect.Width - edges.Horizontal);
        float outside = 0;
        float stacked = 0;
        foreach (LaidLine line in lines)
        {
            float across = LayoutEngine.TextLine(text, result, line.Span).Height;
            float left = edges.Left + LayoutEngine.VerticalLeft(text, contentWidth, stacked, across, 0, across);
            float top = edges.Top + text.LineLeft(line.Width);
            outside = MathF.Max(outside, MathF.Max(-left, left + across - rect.Width));
            outside = MathF.Max(outside, MathF.Max(-top, top + line.Width - rect.Height));
            stacked += across;
        }

        return outside;
    }

    // What DrawVerticalLines draws of the lines, in the order it is called.
    private enum VerticalLayer : byte
    {
        Backgrounds,
        Shadows,
        Glyphs,
    }
}
