using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.Text;
using XylemUI.Text.LineBreak;

namespace XylemUI;

public sealed partial class DisplayList
{
    /// <summary>
    /// Appends one laid-out line of a text leaf (design §5.0, "The draw stage and the frame drive"): its glyphs as the layout's
    /// Pass2 placed them, each in the font of its run, from <paramref name="x"/> along the baseline. The glyphs are placed as
    /// <see cref="DrawText(ReadOnlySpan{ShapedGlyph}, Font, float, GlyphAtlas, float, float, Color, GlyphCoverage, bool)"/> places
    /// them, and wait for <see cref="ResolveGlyphs"/> where the atlas does not hold them yet.
    /// </summary>
    /// <param name="glyphs">The line's glyphs, with advances and offsets in logical pixels.</param>
    /// <param name="runs">The text's font runs, which the glyphs' <see cref="LaidGlyph.Run"/> index.</param>
    /// <param name="styles">What each run was shaped with: its size in logical pixels per em, which the run's scale multiplies.</param>
    /// <param name="atlas">The glyph atlas the renderer draws from.</param>
    /// <param name="x">The line's left edge, in logical pixels.</param>
    /// <param name="baseline">The line's baseline, in logical pixels from the top.</param>
    /// <param name="color">The text's color.</param>
    /// <param name="coverage">Grayscale, or ClearType where the window allows it.</param>
    /// <param name="aliased">Whether the glyphs are bilevel, because the OS does not smooth fonts.</param>
    /// <param name="pen">Where the first of the glyphs is from the line's left edge, in logical pixels.</param>
    /// <exception cref="ArgumentException"><paramref name="aliased"/> is set with ClearType coverage, as for DrawText.</exception>
    internal void DrawLine(
        ReadOnlySpan<LaidGlyph> glyphs,
        ReadOnlySpan<FontRun> runs,
        ReadOnlySpan<RunStyle> styles,
        GlyphAtlas atlas,
        float x,
        float baseline,
        Color color,
        GlyphCoverage coverage,
        bool aliased,
        float pen = 0
    )
    {
        if (aliased && coverage == GlyphCoverage.Rgb)
        {
            throw new ArgumentException("Bilevel text has no ClearType coverage.", nameof(aliased));
        }

        if (_mode != 0)
        {
            DrawLineInScope(glyphs, runs, styles, atlas, x, baseline, color, coverage, aliased, pen);
        }
        else
        {
            DrawLine<Outside>(glyphs, runs, styles, atlas, x, baseline, color, coverage, aliased, pen);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawLineInScope(
        ReadOnlySpan<LaidGlyph> glyphs,
        ReadOnlySpan<FontRun> runs,
        ReadOnlySpan<RunStyle> styles,
        GlyphAtlas atlas,
        float x,
        float baseline,
        Color color,
        GlyphCoverage coverage,
        bool aliased,
        float pen
    ) => DrawLine<Inside>(glyphs, runs, styles, atlas, x, baseline, color, coverage, aliased, pen);

    // As DrawText<TScope>, with the pen in logical pixels and the font and size taken from each glyph's run and its style.
    private void DrawLine<TScope>(
        ReadOnlySpan<LaidGlyph> glyphs,
        ReadOnlySpan<FontRun> runs,
        ReadOnlySpan<RunStyle> styles,
        GlyphAtlas atlas,
        float x,
        float baseline,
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

        // From logical pixels to the pixels the glyphs are placed in: physical, and inside a transform the text's.
        float toPixels = TScope.In ? Scale * _textScale : Scale;
        Vector2 shift = TScope.In ? _shift : default;
        float originX = (x * toPixels) + shift.X;
        float originY = (baseline * toPixels) + shift.Y;
        Span<GlyphInstance> destination = ReserveGlyphs(glyphs.Length);
        int first = GlyphCount;
        int written = 0;
        int runStart = 0;
        GlyphCoverage runCoverage = coverage;
        foreach (LaidGlyph laid in glyphs)
        {
            FontRun run = runs[laid.Run];
            float pixelSize = styles[laid.Run].Size * run.Scale * toPixels;
            float position = originX + ((pen + laid.OffsetX) * toPixels);
            int subpixel = 0;
            int pixel = aliased ? GlyphPosition.Round(position) : GlyphPosition.Snap(position, out subpixel);
            var key = new GlyphKey(run.Font, laid.GlyphId, pixelSize, subpixel, coverage, Aliased: aliased);
            int row = RowOf(originY, laid.OffsetY, toPixels);
            GlyphLookup lookup = atlas.Lookup(key, color.Packed, out AtlasGlyph glyph);
            if (lookup == GlyphLookup.Found && glyph.Width > 0)
            {
                if (glyph.Coverage != runCoverage)
                {
                    if (written > runStart)
                    {
                        EndGlyphRun<TScope>(written - runStart, color, runCoverage, -1);
                        runStart = written;
                    }

                    runCoverage = glyph.Coverage;
                }

                destination[written++] = Place(glyph, position, pixel, row);
            }
            else if (lookup == GlyphLookup.Missing)
            {
                if (runCoverage != coverage)
                {
                    if (written > runStart)
                    {
                        EndGlyphRun<TScope>(written - runStart, color, runCoverage, -1);
                        runStart = written;
                    }

                    runCoverage = coverage;
                }

                destination[written] = Pend(first + written, key, color, position, pixel, row);
                written++;
            }

            pen += laid.Advance;
        }

        if (written > runStart)
        {
            EndGlyphRun<TScope>(written - runStart, color, runCoverage, -1);
        }
    }

    /// <summary>
    /// Tells which part of a line can show inside the clip: its glyphs beside it need not be drawn (design §5.0, "Glyphs beside the
    /// clip"). The edges hold two pixels more on each side, for the rounding of a glyph's origin to a pixel and its antialiased or
    /// ClearType edge, and one for the rounding of the sums.
    /// </summary>
    /// <param name="x">The line's left edge, in logical pixels.</param>
    /// <param name="from">The left edge of the part, from the line's left edge, in logical pixels.</param>
    /// <param name="to">Its right edge.</param>
    /// <returns><see langword="false"/> where no clip ends the line.</returns>
    internal bool TryGetClipAlong(float x, out float from, out float to)
    {
        from = float.NegativeInfinity;
        to = float.PositiveInfinity;
        if (_mode == 0 || !(_textScale > 0))
        {
            return false;
        }

        Vector4 clip = TextClip();
        float toPixels = Scale * _textScale;
        float origin = (x * toPixels) + _shift.X;
        from = (clip.X - 3 - origin) / toPixels;
        to = (clip.Z + 3 - origin) / toPixels;
        return float.IsFinite(from) || float.IsFinite(to);
    }

    // The bounds of the clip in the pixels text is placed in: physical, and inside a transform the text's own.
    private Vector4 TextClip()
    {
        if (!_transformed)
        {
            return _clipRect;
        }

        // An edge without an end stays out of the arithmetic, which would make it not a number.
        bool ends = float.IsFinite(_clipRect.X) && float.IsFinite(_clipRect.Y) && float.IsFinite(_clipRect.Z) && float.IsFinite(_clipRect.W);
        return ends && Matrix3x2.Invert(Physical, out Matrix3x2 inverse) ? Bounds(inverse, _clipRect) * _textScale : NoClip;
    }
}
