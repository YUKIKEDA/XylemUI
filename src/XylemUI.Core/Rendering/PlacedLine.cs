using System.Numerics;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// Where a text layout of one line was drawn last (design §3.2, "Text from a draw function"): the glyphs' quads with their places
/// in the glyph atlas, which the next frame writes again without asking the atlas for each glyph. The places hold as long as the
/// atlas's generation does (<see cref="GlyphAtlas.Generation"/>), as Skia keeps a run's texture coordinates
/// (<c>src/gpu/ganesh/text/GlyphData.cpp</c> lines 188 to 260 at fae1d2bd). Owned by a <see cref="TextLayout"/>, filled and read by
/// <see cref="DisplayList"/>.
/// </summary>
internal sealed class PlacedLine
{
    /// <summary>The quads, in pixels, as the display list holds them: <see cref="Count"/> of them.</summary>
    public GlyphInstance[] Glyphs = [];

    /// <summary>The plots the quads' glyphs are in, each once: <see cref="PlotCount"/> of them.</summary>
    public int[] Plots = [];

    /// <summary>The atlas, or <see langword="null"/> while nothing is kept.</summary>
    public GlyphAtlas? Atlas;

    /// <summary>The atlas's generation when the glyphs were found.</summary>
    public long Generation;

    /// <summary>The pixels of a logical pixel: the window's scale, times the text's scale inside a transform.</summary>
    public float ToPixels;

    /// <summary>The line's left edge and baseline, in pixels.</summary>
    public float OriginX;

    /// <inheritdoc cref="OriginX"/>
    public float OriginY;

    /// <summary>How far left of the line's left edge its first glyph starts (<c>LaidLine.HangsLeft</c>).</summary>
    public float HangsLeft;

    /// <summary>The coverage the line was asked for, and the coverage its glyphs have (color for an emoji).</summary>
    public GlyphCoverage Asked;

    /// <inheritdoc cref="Asked"/>
    public GlyphCoverage Coverage;

    /// <summary>Whether the glyphs are bilevel.</summary>
    public bool Aliased;

    /// <summary>Whether the line has one glyph, whose quad moves by whole pixels when the line does.</summary>
    public bool Single;

    /// <summary>Whether the line was drawn at the kept origin and not kept: it is kept the second time.</summary>
    public bool Seen;

    /// <summary>The text's color, packed: a color glyph may hold it in its pixels.</summary>
    public uint Color;

    /// <summary>The one glyph's offset from the pen, in logical pixels, and its pixel, quarter, and row.</summary>
    public float OffsetX;

    /// <inheritdoc cref="OffsetX"/>
    public float OffsetY;

    /// <inheritdoc cref="OffsetX"/>
    public int Pixel;

    /// <inheritdoc cref="OffsetX"/>
    public int Subpixel;

    /// <inheritdoc cref="OffsetX"/>
    public int Row;

    /// <summary>Whether glyphs beside the clip were left out, so that the quads hold only under <see cref="Clip"/>.</summary>
    public bool LeftOut;

    /// <summary>The bounds of the clip the quads were written under, in the pixels of <see cref="OriginX"/>.</summary>
    public Vector4 Clip;

    /// <summary>The number of quads; 0 for a line with no ink.</summary>
    public int Count;

    /// <summary>The number of plots.</summary>
    public int PlotCount;

    /// <summary>The width the committed lines were broken at, which finds them in the layout's cache.</summary>
    public float BreakWidth;

    /// <summary>The line's width and its baseline from the box's top, in logical pixels.</summary>
    public float LineWidth;

    /// <inheritdoc cref="LineWidth"/>
    public float Baseline;

    /// <summary>Forgets the glyphs, when the text is shaped again.</summary>
    public void Forget()
    {
        Atlas = null;
        Seen = false;
    }
}
