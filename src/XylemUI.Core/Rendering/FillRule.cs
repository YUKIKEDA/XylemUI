namespace XylemUI;

/// <summary>
/// Which points are inside a path that crosses itself or has several contours (design §5.0, "The API of paths"), as SVG's
/// <c>fill-rule</c>.
/// </summary>
public enum FillRule : byte
{
    /// <summary>
    /// A point is inside when the contours turn around it a number of times other than 0. Where the path overlaps itself is inside; a
    /// contour that runs the other way inside another makes a hole.
    /// </summary>
    NonZero,

    /// <summary>
    /// A point is inside when a line from it to the outside crosses the contours an odd number of times, so every second overlap is a
    /// hole.
    /// </summary>
    EvenOdd,
}
