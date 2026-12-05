namespace XylemUI;

/// <summary>
/// A node's value in a range, read by the accessibility tree when it writes the node (design §13.1, "The selection group",
/// "Slider"): a part whose value changes at each move of a drag marks the node and writes no information of its own, so that the
/// change allocates nothing while no assistive technology reads the window. The node's information, the app's or the part's, wins
/// over each value given here.
/// </summary>
internal interface IAccessibilityRange
{
    /// <summary>
    /// Gets the range and the value.
    /// </summary>
    SemanticsRange Range { get; }

    /// <summary>
    /// Gets the value as text, or <see langword="null"/> for none.
    /// </summary>
    string? ValueText { get; }

    /// <summary>
    /// Gets the name the node takes when nothing else names it, or <see langword="null"/> for none.
    /// </summary>
    string? Name { get; }
}
