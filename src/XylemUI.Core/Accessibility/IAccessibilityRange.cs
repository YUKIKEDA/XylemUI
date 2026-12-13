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
    /// Gets the range and the value, or <see langword="null"/> for none: an indeterminate progress has no value in a range (design
    /// §13.1, "The status and notification group", "Progress").
    /// </summary>
    SemanticsRange? Range { get; }

    /// <summary>
    /// Gets the value as text, or <see langword="null"/> for none.
    /// </summary>
    string? ValueText { get; }

    /// <summary>
    /// Gets the name the node takes when nothing else names it, or <see langword="null"/> for none.
    /// </summary>
    string? Name { get; }

    /// <summary>
    /// Gets a text read before the node's name, whatever names it, or <see langword="null"/> for none: the state of a progress, such
    /// as "Paused" (design §13.1, "Progress"), as WinUI's ProgressBarAutomationPeer puts its state's text before the name
    /// (<c>ProgressBarAutomationPeer.cpp</c> lines 42 to 63).
    /// </summary>
    string? NamePrefix => null;
}
