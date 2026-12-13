namespace XylemUI.Primitives;

/// <summary>
/// Which region of a meter its value is in (design §13.1, "The status and notification group", "Meter"), from the low and high
/// boundaries and the optimum point as HTML's <c>meter</c> element has them: the theme chooses a color for each.
/// </summary>
public enum MeterRegion : byte
{
    /// <summary>
    /// The optimum region.
    /// </summary>
    Optimum,

    /// <summary>
    /// A suboptimal region.
    /// </summary>
    Suboptimal,

    /// <summary>
    /// The region HTML calls even less good: on the other side of the suboptimal one from the optimum.
    /// </summary>
    Poor,
}
