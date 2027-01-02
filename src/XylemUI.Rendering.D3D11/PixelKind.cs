namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The pixel shader of a draw: the rectangles', shapes', and grayscale and color glyphs'; ClearType glyphs'; lines', ellipses',
/// and arcs'; the two for glyphs with a gradient; a layer's composite; the variants (Faded) that multiply a gradient by the
/// opacity a group gave its children (row R4c); an image's (row IM1); a stretched glyph's (row T14); a painted path's; and a path's (row R5). Each kind
/// added in row R4b has a shader of its own, so that the main one does not grow with it (docs/benchmarks/r4b-curves.md): a draw
/// starts where the kind changes. <c>tools/ShaderGen</c> names the shader of each kind by it.
/// </summary>
internal enum PixelKind : byte
{
    /// <summary>Rectangles, shapes, and grayscale and color glyphs.</summary>
    Main,

    /// <summary>ClearType glyphs.</summary>
    ClearType,

    /// <summary>Lines, ellipses, and arcs.</summary>
    Curve,

    /// <summary>Grayscale and color glyphs with a gradient.</summary>
    Text,

    /// <summary>ClearType glyphs with a gradient.</summary>
    ClearTypeText,

    /// <summary>A layer's composite.</summary>
    Layer,

    /// <summary><see cref="Main"/> with a group's opacity.</summary>
    Faded,

    /// <summary><see cref="Curve"/> with a group's opacity.</summary>
    CurveFaded,

    /// <summary><see cref="Text"/> with a group's opacity.</summary>
    TextFaded,

    /// <summary>An image.</summary>
    Image,

    /// <summary>Stretched glyphs (<see cref="StretchedGlyph"/>), such as the shadows of text.</summary>
    Stretched,

    /// <summary>The images of paths painted on the CPU.</summary>
    Painted,

    /// <summary>A path's cells, whose vertex shader is another one too.</summary>
    Path,

    /// <summary>One direction of the blur of a path's shadow.</summary>
    Blur,
}
