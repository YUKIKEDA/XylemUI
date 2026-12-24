namespace XylemUI;

/// <summary>
/// One command of a path as it is stored (design §5.0, "The API of paths"). Arcs are stored as cubic curves.
/// </summary>
internal enum PathVerb : byte
{
    /// <summary>Starts a contour; one point.</summary>
    Move,

    /// <summary>A straight line; one point, its end.</summary>
    Line,

    /// <summary>A quadratic curve; two points, the control point and the end.</summary>
    Quad,

    /// <summary>A cubic curve; three points, the control points and the end.</summary>
    Cubic,

    /// <summary>Closes the contour; no point. The next command is a <see cref="Move"/>.</summary>
    Close,
}
