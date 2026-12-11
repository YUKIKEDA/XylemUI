using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// Which way a tab strip runs, which of its tabs can be chosen, what lies before and after its tabs, and the look of its scroll
/// buttons (design §13.1, "The container group").
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
public sealed record TabStripOptions<T>
{
    /// <summary>
    /// Gets which way the tabs run: <see cref="SemanticsOrientation.Horizontal"/>, the default, moves with the left and the right
    /// arrows; <see cref="SemanticsOrientation.Vertical"/> moves with the up and the down arrows.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is <see cref="SemanticsOrientation.None"/> or no orientation.</exception>
    public SemanticsOrientation Orientation
    {
        get;
        init =>
            field = value is SemanticsOrientation.Vertical or SemanticsOrientation.Horizontal
                ? value
                : throw new ArgumentOutOfRangeException(nameof(Orientation), value, "A tab strip runs vertically or horizontally.");
    } = SemanticsOrientation.Horizontal;

    /// <summary>
    /// Gets whether an item's tab can be chosen; <see langword="null"/>, the default, lets every tab be chosen. A tab that cannot is
    /// disabled, and the keys pass over it.
    /// </summary>
    public Func<T, bool>? IsEnabled { get; init; }

    /// <summary>
    /// Gets what lies before the tabs, outside the order of the arrows (an app's menu); <see langword="null"/>, the default, for
    /// nothing.
    /// </summary>
    public Func<Element>? Leading { get; init; }

    /// <summary>
    /// Gets what lies after the tabs, outside the order of the arrows (an app's button that adds a tab); <see langword="null"/>, the
    /// default, for nothing.
    /// </summary>
    public Func<Element>? Trailing { get; init; }

    /// <summary>
    /// Gets the content of the two buttons that scroll the tabs while they overflow; <see langword="null"/>, the default, makes no
    /// scroll buttons, and the strip scrolls only to bring the selected tab into view.
    /// </summary>
    public Func<ScrollButtonLook, Element>? ScrollButton { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TabStripOptions";
        }

        var text = RecordText.Begin("TabStripOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// What the function that makes a tab's look sees of it (design §13.1, "The container group"; the decision of
/// question 3 on Issue #1089): the item, and whether its tab is selected and can be chosen. A selected tab also has the pseudo-state
/// <c>Selected</c>, which a look shows with <see cref="ElementExtensions.Selected"/>; the signals are for the values that change the
/// look's structure.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <param name="Item">The item, written again when the item of the tab's key changes.</param>
/// <param name="IsSelected">Whether the tab is selected.</param>
/// <param name="IsEnabled">Whether the tab can be chosen (<see cref="TabStripOptions{T}.IsEnabled"/>).</param>
public readonly record struct TabLook<T>(IReadOnlySignal<T> Item, IReadOnlySignal<bool> IsSelected, IReadOnlySignal<bool> IsEnabled)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TabLook";
        }

        var text = RecordText.Begin("TabLook");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// Which way a scroll button of a tab strip scrolls the tabs.
/// </summary>
public enum ScrollDirection : byte
{
    /// <summary>
    /// Toward the first tab.
    /// </summary>
    Backward,

    /// <summary>
    /// Toward the last tab.
    /// </summary>
    Forward,
}

/// <summary>
/// What the function that makes the content of a tab strip's scroll button sees of it (design §13.1, "The container group").
/// </summary>
/// <param name="Direction">Which way the button scrolls.</param>
/// <param name="IsEnabled">Whether the tabs can scroll that way; the button is disabled at that end.</param>
public readonly record struct ScrollButtonLook(ScrollDirection Direction, IReadOnlySignal<bool> IsEnabled)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScrollButtonLook";
        }

        var text = RecordText.Begin("ScrollButtonLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
