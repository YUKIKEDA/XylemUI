using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.Text;
using XylemUI.Text.LineBreak;

namespace XylemUI;

// The lines of vertical text (design §4.16, "寝かせた字の描画"). A glyph's advance and x offset are down the line, and its y offset is
// to the right of the line's center. A line starts on a whole pixel, and its glyphs are rounded from there: the gaps between them stay
// the same while the line moves, as it does by whole pixels, like the lines of horizontal text that scroll up and down.
public sealed partial class DisplayList
{
    /// <summary>
    /// Appends one laid-out line of a vertical text leaf: an upright glyph with the image it has in horizontal text, on a quarter of
    /// a pixel across and a whole pixel down, and a sideways one turned 90 degrees to the right, on a whole pixel across and a
    /// quarter down, so that each keeps the steps along its own baseline (Skia's axis alignment, <c>SkScalerContext.cpp</c> at
    /// fae1d2bd, lines 1081 to 1102).
    /// </summary>
    /// <param name="glyphs">The line's glyphs, with advances and offsets in logical pixels. The room of an inline object draws
    /// nothing.</param>
    /// <param name="runs">The text's font runs, which the glyphs' <see cref="LaidGlyph.Run"/> index.</param>
    /// <param name="styles">What each run was shaped with.</param>
    /// <param name="atlas">The glyph atlas the renderer draws from.</param>
    /// <param name="center">The line's center, in logical pixels from the left.</param>
    /// <param name="top">Where the line's first glyph starts, in logical pixels from the top.</param>
    /// <param name="color">The text's color.</param>
    /// <param name="coverage">Grayscale, or ClearType where the window allows it.</param>
    /// <param name="aliased">Whether the glyphs are bilevel, because the OS does not smooth fonts.</param>
    /// <param name="pen">Where the first of the glyphs is from <paramref name="top"/>, in logical pixels.</param>
    internal void DrawColumn(
        ReadOnlySpan<LaidGlyph> glyphs,
        ReadOnlySpan<FontRun> runs,
        ReadOnlySpan<RunStyle> styles,
        GlyphAtlas atlas,
        float center,
        float top,
        Color color,
        GlyphCoverage coverage,
        bool aliased,
        float pen
    )
    {
        if (_mode != 0)
        {
            DrawColumn<Inside>(glyphs, runs, styles, atlas, center, top, color, coverage, aliased, pen);
        }
        else
        {
            DrawColumn<Outside>(glyphs, runs, styles, atlas, center, top, color, coverage, aliased, pen);
        }
    }

    // As DrawLine<TScope>, with the pen down the line.
    private void DrawColumn<TScope>(
        ReadOnlySpan<LaidGlyph> glyphs,
        ReadOnlySpan<FontRun> runs,
        ReadOnlySpan<RunStyle> styles,
        GlyphAtlas atlas,
        float center,
        float top,
        Color color,
        GlyphCoverage coverage,
        bool aliased,
        float pen
    )
        where TScope : struct, IScope
    {
        if (glyphs.IsEmpty || (TScope.In && !(_textScale > 0)))
        {
            return;
        }

        if (TScope.In && coverage == GlyphCoverage.Rgb && TextIsGray)
        {
            coverage = GlyphCoverage.Gray;
        }

        float toPixels = TScope.In ? Scale * _textScale : Scale;
        Vector2 shift = TScope.In ? _shift : default;
        float centerX = (center * toPixels) + shift.X;
        float startY = RoundToPixel((top * toPixels) + shift.Y);
        Span<GlyphInstance> destination = ReserveGlyphs(glyphs.Length);
        int first = GlyphCount;
        int written = 0;
        int runStart = 0;
        GlyphCoverage runCoverage = coverage;
        foreach (LaidGlyph laid in glyphs)
        {
            if (laid.IsPlaceholder)
            {
                pen += laid.Advance;
                continue;
            }

            FontRun run = runs[laid.Run];
            float across = centerX + (laid.OffsetY * toPixels);
            float down = startY + ((pen + laid.OffsetX) * toPixels);
            bool sideways = run.Orientation == RunOrientation.Sideways;
            float position = sideways ? down : across;
            int subpixel = 0;
            int snapped = aliased ? GlyphPosition.Round(position) : GlyphPosition.Snap(position, out subpixel);
            int pixel = sideways ? (int)RoundToPixel(across) : snapped;
            int row = sideways ? snapped : (int)RoundToPixel(down);
            var key = new GlyphKey(run.Font, laid.GlyphId, styles[laid.Run].Size * run.Scale * toPixels, subpixel, coverage, Aliased: aliased)
            {
                Sideways = sideways,
            };
            GlyphLookup lookup = atlas.Lookup(key, color.Packed, out AtlasGlyph glyph);
            pen += laid.Advance;
            if (lookup != GlyphLookup.Missing && (lookup != GlyphLookup.Found || glyph.Width == 0))
            {
                continue;
            }

            GlyphCoverage own = lookup == GlyphLookup.Found ? glyph.Coverage : coverage;
            if (own != runCoverage)
            {
                if (written > runStart)
                {
                    EndGlyphRun<TScope>(written - runStart, color, runCoverage, -1);
                    runStart = written;
                }

                runCoverage = own;
            }

            destination[written] =
                lookup == GlyphLookup.Missing ? Pend(first + written, key, color, position, pixel, row)
                : sideways ? PlaceSideways(glyph, position, pixel, row)
                : Place(glyph, position, pixel, row);
            written++;
        }

        if (written > runStart)
        {
            EndGlyphRun<TScope>(written - runStart, color, runCoverage, -1);
        }
    }

    /// <summary>
    /// Appends one shadow of a line of a vertical text leaf, its glyphs placed as
    /// <see cref="DrawColumn(ReadOnlySpan{LaidGlyph}, ReadOnlySpan{FontRun}, ReadOnlySpan{RunStyle}, GlyphAtlas, float, float, Color, GlyphCoverage, bool, float)"/>
    /// places them and moved by the shadow's offset.
    /// </summary>
    /// <param name="glyphs">The line's glyphs.</param>
    /// <param name="runs">The text's font runs.</param>
    /// <param name="styles">What each run was shaped with.</param>
    /// <param name="atlas">The glyph atlas the renderer draws from.</param>
    /// <param name="center">The line's center, in logical pixels from the left.</param>
    /// <param name="top">Where the line's first glyph starts, in logical pixels from the top.</param>
    /// <param name="shadow">The shadow.</param>
    /// <param name="aliased">Whether the text is bilevel.</param>
    /// <param name="pen">Where the first of the glyphs is from <paramref name="top"/>, in logical pixels.</param>
    internal void DrawColumnShadow(
        ReadOnlySpan<LaidGlyph> glyphs,
        ReadOnlySpan<FontRun> runs,
        ReadOnlySpan<RunStyle> styles,
        GlyphAtlas atlas,
        float center,
        float top,
        in TextShadow shadow,
        bool aliased,
        float pen
    )
    {
        bool inside = _mode != 0;
        float unit = Scale * (inside ? _textScale : 1);
        if (!(unit > 0) || glyphs.IsEmpty)
        {
            return;
        }

        Vector2 shift = inside ? _shift : default;
        float centerX = ((center + shadow.Offset.X) * unit) + shift.X;
        float startY = RoundToPixel(((top + shadow.Offset.Y) * unit) + shift.Y);
        int blur = GlyphBlur.StepOf(shadow.BlurRadius / 2 * unit);
        bool shrunk = GlyphBlur.IsShrunk(blur);
        Span<StretchedGlyph> destination = ReserveStretched(glyphs.Length);
        int first = _stretchedCount;
        int written = 0;
        foreach (LaidGlyph laid in glyphs)
        {
            if (!laid.IsPlaceholder)
            {
                FontRun run = runs[laid.Run];
                bool sideways = run.Orientation == RunOrientation.Sideways;
                float across = centerX + (laid.OffsetY * unit);
                float down = startY + ((pen + laid.OffsetX) * unit);
                int subpixel = SubpixelOf(sideways ? down : across, shrunk || aliased);
                var glyph = new GlyphKey(run.Font, laid.GlyphId, styles[laid.Run].Size * run.Scale * unit, subpixel, Aliased: aliased)
                {
                    Sideways = sideways,
                };
                CastGlyph(destination, first, ref written, atlas, new ShadowKey(glyph, blur), across, down);
            }

            pen += laid.Advance;
        }

        if (written > 0)
        {
            EndStretchedRun(written, shadow.Color);
        }
    }

    // A sideways glyph's quad: its baseline on a whole pixel across, and down on the whole pixel of its quarter, or on the nearest
    // one for a color glyph, which has no quarters.
    private static GlyphInstance PlaceSideways(in AtlasGlyph glyph, float position, int pixel, int row)
    {
        int baseline = glyph.Coverage == GlyphCoverage.Color ? GlyphPosition.Round(position) : row;
        return new GlyphInstance(pixel + glyph.BearingX, baseline - glyph.BearingY, glyph.Width, glyph.Height, glyph.Page, glyph.X, glyph.Y);
    }
}
