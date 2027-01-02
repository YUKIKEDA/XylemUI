namespace XylemUI;

/// <summary>
/// How <see cref="PathPainter"/> computes the pixels of a path.
/// </summary>
internal enum PathPaint
{
    /// <summary>As the paths' pixel shader: areas, and 32 points where the shape overlaps itself.</summary>
    Exact,

    /// <summary>
    /// The areas alone, about four times as fast: where the shape overlaps itself, its edges are too dark. Its curves are cut into
    /// fewer lines too (<see cref="PathLines.LightTolerance"/>). Large paths are painted so until their shaders are ready (design §5.0, "The
    /// first path").
    /// </summary>
    Light,

    /// <summary>A pixel is painted whole when its middle is inside, and not at all when it is not.</summary>
    Aliased,
}
