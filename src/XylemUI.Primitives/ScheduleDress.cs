namespace XylemUI.Primitives;

/// <summary>
/// What a theme gives a schedule besides its options: the sizes of its parts, and the nodes it lays its look on.
/// </summary>
/// <param name="part">Takes each part's node once it is made; <see langword="null"/> for none.</param>
/// <param name="axisWidth">The width of the column of the hours' labels.</param>
/// <param name="allDayHeight">The height of a line of the all-day row.</param>
/// <param name="more">Makes the content of the button that opens the appointments the all-day row has no room for, from its text;
/// <see langword="null"/> for the text alone.</param>
/// <param name="popup">Makes the surface of the popup of those appointments around its content; <see langword="null"/> for none.</param>
internal sealed class ScheduleDress(
    Action<Element, SchedulePart>? part = null,
    float axisWidth = 64,
    float allDayHeight = 24,
    Func<Element, Element>? more = null,
    Func<Element, Element>? popup = null
)
{
    /// <summary>
    /// Gets what takes each part's node.
    /// </summary>
    public Action<Element, SchedulePart>? Part { get; } = part;

    /// <summary>
    /// Gets the width of the column of the hours' labels.
    /// </summary>
    public float AxisWidth { get; } = axisWidth;

    /// <summary>
    /// Gets the height of a line of the all-day row.
    /// </summary>
    public float AllDayHeight { get; } = allDayHeight;

    /// <summary>
    /// Gets what makes the content of the button of the appointments not shown.
    /// </summary>
    public Func<Element, Element>? More { get; } = more;

    /// <summary>
    /// Gets what makes the surface of the popup.
    /// </summary>
    public Func<Element, Element>? Popup { get; } = popup;
}
