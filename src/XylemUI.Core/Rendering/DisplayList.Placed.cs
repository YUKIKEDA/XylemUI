using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.Text;
using XylemUI.Text.LineBreak;

namespace XylemUI;

public sealed partial class DisplayList
{
    /// <summary>
    /// Appends a line again from the quads it was drawn with last, and marks their plots used in the current frame, as asking the
    /// atlas for each glyph does. A line of several glyphs is written again only at the same place, as the quarter pixel of each of
    /// its glyphs follows from the place; a line of one glyph also where it moved by whole pixels.
    /// </summary>
    /// <param name="line">The line, kept by <see cref="DrawLineAndKeep"/>.</param>
    /// <param name="atlas">The glyph atlas the renderer draws from.</param>
    /// <param name="x">The line's left edge, in logical pixels.</param>
    /// <param name="baseline">The line's baseline, in logical pixels from the top.</param>
    /// <param name="color">The text's color.</param>
    /// <param name="coverage">Grayscale, or ClearType where the window allows it.</param>
    /// <param name="aliased">Whether the glyphs are bilevel.</param>
    /// <returns><see langword="false"/>, with nothing written, when the kept quads are not the line's: it is drawn anew.</returns>
    internal bool TryDrawPlaced(PlacedLine line, GlyphAtlas atlas, float x, float baseline, Color color, GlyphCoverage coverage, bool aliased) =>
        _mode != 0
            ? TryDrawPlacedInScope(line, atlas, x, baseline, color, coverage, aliased)
            : TryDrawPlaced<Outside>(line, atlas, x, baseline, color, coverage, aliased);

    /// <summary>
    /// Appends a line as <see cref="DrawLine(ReadOnlySpan{LaidGlyph}, ReadOnlySpan{FontRun}, ReadOnlySpan{RunStyle}, GlyphAtlas, float, float, Color, GlyphCoverage, bool, float)"/>
    /// does, and keeps its quads for <see cref="TryDrawPlaced(PlacedLine, GlyphAtlas, float, float, Color, GlyphCoverage, bool)"/>.
    /// It keeps nothing while a glyph waits for <see cref="ResolveGlyphs"/> or was refused, or when the line mixes kinds of coverage.
    /// </summary>
    /// <param name="line">Where the quads are kept.</param>
    /// <param name="glyphs">The line's glyphs.</param>
    /// <param name="runs">The text's font runs.</param>
    /// <param name="styles">What each run was shaped with.</param>
    /// <param name="atlas">The glyph atlas the renderer draws from.</param>
    /// <param name="x">The line's left edge, in logical pixels.</param>
    /// <param name="baseline">The line's baseline, in logical pixels from the top.</param>
    /// <param name="color">The text's color.</param>
    /// <param name="coverage">Grayscale, or ClearType where the window allows it.</param>
    /// <param name="aliased">Whether the glyphs are bilevel.</param>
    /// <param name="near">The glyphs that can show inside the clip (<see cref="TryGetClipAlong"/>): the only ones drawn.</param>
    internal void DrawLineAndKeep(
        PlacedLine line,
        ReadOnlySpan<LaidGlyph> glyphs,
        ReadOnlySpan<FontRun> runs,
        ReadOnlySpan<RunStyle> styles,
        GlyphAtlas atlas,
        float x,
        float baseline,
        Color color,
        GlyphCoverage coverage,
        bool aliased,
        in GlyphWindow near
    )
    {
        int first = GlyphCount;
        int firstRun = _usedRuns;
        int pending = _pendingCount;
        DrawLine(glyphs[near.Start..near.End], runs, styles, atlas, x, baseline, color, coverage, aliased, near.Pen);

        line.Atlas = null;
        bool inScope = _mode != 0;
        if (glyphs.IsEmpty || (inScope && !(_textScale > 0)))
        {
            return;
        }

        Vector2 origin = PlaceInPixels(inScope, x, baseline, ref coverage, out float toPixels);
        bool single = glyphs.Length == 1;

        // A line of several glyphs that moves in each frame is never written again from its quads: it is kept only once it stays.
        bool stays = single || (line.Seen && line.OriginX == origin.X && line.OriginY == origin.Y && line.ToPixels == toPixels);
        line.Seen = true;
        line.OriginX = origin.X;
        line.OriginY = origin.Y;
        line.ToPixels = toPixels;
        if (!stays || _pendingCount != pending || atlas.RefusedInFrame || _usedRuns - firstRun > 1)
        {
            return;
        }

        int count = GlyphCount - first;
        if (line.Glyphs.Length < count)
        {
            line.Glyphs = new GlyphInstance[count];
            line.Plots = new int[count];
        }

        GlyphCoverage own = count > 0 ? _runCoverages[firstRun] : coverage;
        ReadOnlySpan<GlyphInstance> written = _glyphs.AsSpan(first, count);
        written.CopyTo(line.Glyphs);
        int plots = 0;
        foreach (GlyphInstance glyph in written)
        {
            int plot = atlas.PlotOf(own, glyph.Page, glyph.AtlasX, glyph.AtlasY);
            if (!line.Plots.AsSpan(0, plots).Contains(plot))
            {
                line.Plots[plots++] = plot;
            }
        }

        line.Count = count;
        line.PlotCount = plots;
        line.Generation = atlas.Generation;
        line.Asked = coverage;
        line.Coverage = own;
        line.Aliased = aliased;
        line.Color = color.Packed;
        line.Single = single;
        line.LeftOut = near.End - near.Start < glyphs.Length;
        line.Clip = line.LeftOut ? TextClip() : default;
        if (single)
        {
            LaidGlyph glyph = glyphs[0];
            line.OffsetX = glyph.OffsetX;
            line.OffsetY = glyph.OffsetY;
            PlaceSingle(line, origin, aliased, out line.Pixel, out line.Subpixel, out line.Row);
        }

        line.Atlas = atlas;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryDrawPlacedInScope(
        PlacedLine line,
        GlyphAtlas atlas,
        float x,
        float baseline,
        Color color,
        GlyphCoverage coverage,
        bool aliased
    ) => TryDrawPlaced<Inside>(line, atlas, x, baseline, color, coverage, aliased);

    private bool TryDrawPlaced<TScope>(PlacedLine line, GlyphAtlas atlas, float x, float baseline, Color color, GlyphCoverage coverage, bool aliased)
        where TScope : struct, IScope
    {
        if (line.Atlas != atlas || line.Generation != atlas.Generation || line.Aliased != aliased || (TScope.In && !(_textScale > 0)))
        {
            return false;
        }

        Vector2 origin = PlaceInPixels(TScope.In, x, baseline, ref coverage, out float toPixels);
        if (line.ToPixels != toPixels || line.Asked != coverage || (line.Coverage == GlyphCoverage.Color && line.Color != color.Packed))
        {
            return false;
        }

        // The quads without the glyphs beside the clip are the line's only under the same clip; at another place a line of
        // several glyphs is drawn anew below.
        if (line.LeftOut && line.Clip != (TScope.In ? TextClip() : NoClip))
        {
            return false;
        }

        int moveX = 0;
        int moveY = 0;
        if (line.OriginX != origin.X || line.OriginY != origin.Y)
        {
            if (!line.Single)
            {
                return false;
            }

            PlaceSingle(line, origin, aliased, out int pixel, out int subpixel, out int row);
            if (subpixel != line.Subpixel)
            {
                return false;
            }

            moveX = pixel - line.Pixel;
            moveY = row - line.Row;
        }

        int count = line.Count;
        if (count == 0)
        {
            return true;
        }

        Span<GlyphInstance> destination = ReserveGlyphs(count);
        ReadOnlySpan<GlyphInstance> kept = line.Glyphs.AsSpan(0, count);
        if ((moveX | moveY) == 0)
        {
            kept.CopyTo(destination);
        }
        else
        {
            for (int i = 0; i < destination.Length; i++)
            {
                GlyphInstance glyph = kept[i];
                destination[i] = glyph with { X = glyph.X + moveX, Y = glyph.Y + moveY };
            }
        }

        foreach (int plot in line.Plots.AsSpan(0, line.PlotCount))
        {
            atlas.MarkUsed(line.Coverage, plot);
        }

        EndGlyphRun<TScope>(count, color, line.Coverage, -1);
        return true;
    }

    // The line's left edge and baseline in the pixels the glyphs are placed in, and the coverage they are drawn with, as DrawLine
    // takes them.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector2 PlaceInPixels(bool inScope, float x, float baseline, ref GlyphCoverage coverage, out float toPixels)
    {
        if (!inScope)
        {
            toPixels = Scale;
            return new Vector2(x * toPixels, baseline * toPixels);
        }

        if (coverage == GlyphCoverage.Rgb && TextIsGray)
        {
            coverage = GlyphCoverage.Gray;
        }

        toPixels = Scale * _textScale;
        return new Vector2((x * toPixels) + _shift.X, (baseline * toPixels) + _shift.Y);
    }

    // The pixel, quarter, and row of the line's one glyph, as DrawLine places it. A color glyph has no quarters.
    private static void PlaceSingle(PlacedLine line, Vector2 origin, bool aliased, out int pixel, out int subpixel, out int row)
    {
        float position = origin.X + (line.OffsetX * line.ToPixels);
        subpixel = 0;
        pixel = aliased || line.Coverage == GlyphCoverage.Color ? GlyphPosition.Round(position) : GlyphPosition.Snap(position, out subpixel);
        row = RowOf(origin.Y, line.OffsetY, line.ToPixels);
    }

    // The row of a glyph's baseline, by the rounding of the boxes, so that a text moves with its box.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int RowOf(float originY, float offsetY, float toPixels) => (int)RoundToPixel(originY - (offsetY * toPixels));
}
