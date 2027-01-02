namespace XylemUI;

/// <summary>
/// The shape of a stroke's corners, where two lines or curves of a path meet (design §5.0, "The API of paths"), as SVG's
/// <c>stroke-linejoin</c>.
/// </summary>
public enum LineJoin : byte
{
    /// <summary>
    /// The outer edges go on until they meet in a point. A point longer than the stroke's miter limit is cut off as
    /// <see cref="Bevel"/>.
    /// </summary>
    Miter,

    /// <summary>A disc as wide as the stroke lies on the corner.</summary>
    Round,

    /// <summary>A straight line joins the ends of the outer edges.</summary>
    Bevel,
}
