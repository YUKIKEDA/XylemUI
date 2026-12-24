namespace XylemUI.Primitives;

/// <summary>
/// What a theme makes and draws of an emoji picker's parts (design §13.1, "絵文字の選択"). A part that is <see langword="null"/> is the
/// primitive's.
/// </summary>
internal sealed class EmojiPickerDress
{
    /// <summary>
    /// Gets what makes the search field.
    /// </summary>
    public Func<Signal<string>, SearchFieldOptions, Element>? Search { get; init; }

    /// <summary>
    /// Gets what makes a group's heading from its text.
    /// </summary>
    public Func<Element, Element>? Header { get; init; }

    /// <summary>
    /// Gets what draws a cell of the grid or of the skin tones: the node that takes the focus and the pointer.
    /// </summary>
    public Action<Element>? Cell { get; init; }

    /// <summary>
    /// Gets what draws the text shown while nothing matches.
    /// </summary>
    public Action<Element>? Empty { get; init; }

    /// <summary>
    /// Gets what makes the content of a group's button, from the group's index, -1 for the emoji picked before, and whether the
    /// group is the one at the top of the grid.
    /// </summary>
    public Func<int, IReadOnlySignal<bool>, Element>? GroupIcon { get; init; }

    /// <summary>
    /// Gets what draws a group's button, which has the checked pseudo-state while its group is the current one, from the button and
    /// the function that gives the group's name; it returns the node to put in the row.
    /// </summary>
    public Func<Element, Func<string>, Element>? GroupButton { get; init; }

    /// <summary>
    /// Gets the scroll bars of the grid.
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }
}
