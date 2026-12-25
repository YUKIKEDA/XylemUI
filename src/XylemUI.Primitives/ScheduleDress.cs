namespace XylemUI.Primitives;

/// <summary>
/// What a theme gives a schedule besides its options: the sizes of its parts, and the nodes it lays its look on.
/// </summary>
/// <param name="Part">Takes each part's node once it is made; <see langword="null"/> for none.</param>
/// <param name="AxisWidth">The width of the column of the hours' labels.</param>
/// <param name="AllDayHeight">The height of a line of the all-day row.</param>
/// <param name="More">Makes the content of the button that opens the appointments the all-day row has no room for, from its text;
/// <see langword="null"/> for the text alone.</param>
/// <param name="Popup">Makes the surface of the popup of those appointments around its content; <see langword="null"/> for none.</param>
internal sealed class ScheduleDress(
    Action<Element, SchedulePart>? Part = null,
    float AxisWidth = 64,
    float AllDayHeight = 24,
    Func<Element, Element>? More = null,
    Func<Element, Element>? Popup = null
)
{
    /// <summary>
    /// Gets what takes each part's node.
    /// </summary>
    public Action<Element, SchedulePart>? Part { get; } = Part;

    /// <summary>
    /// Gets the width of the column of the hours' labels.
    /// </summary>
    public float AxisWidth { get; } = AxisWidth;

    /// <summary>
    /// Gets the height of a line of the all-day row.
    /// </summary>
    public float AllDayHeight { get; } = AllDayHeight;

    /// <summary>
    /// Gets what makes the content of the button of the appointments not shown.
    /// </summary>
    public Func<Element, Element>? More { get; } = More;

    /// <summary>
    /// Gets what makes the surface of the popup.
    /// </summary>
    public Func<Element, Element>? Popup { get; } = Popup;
}
