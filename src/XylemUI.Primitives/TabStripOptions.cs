using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// Which way a tab strip runs, which of its tabs can be chosen and closed, what is asked to close and to move a tab, what lies before
/// and after its tabs, and the content of its close and scroll buttons (design §13.1, "The container group").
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
    /// Gets how the keys choose a tab: <see cref="TabSelection.Automatic"/>, the default, selects the tab the arrows, Home, and End
    /// move the focus to; <see cref="TabSelection.Manual"/> moves the focus alone, and Enter and Space select the focused tab.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="TabSelection"/>.</exception>
    public TabSelection Selection
    {
        get;
        init =>
            field = value is TabSelection.Automatic or TabSelection.Manual
                ? value
                : throw new ArgumentOutOfRangeException(nameof(Selection), value, "A tab strip selects automatically or by hand.");
    }

    /// <summary>
    /// Gets whether an item's tab can be chosen; <see langword="null"/>, the default, lets every tab be chosen. A tab that cannot is
    /// disabled, and the keys pass over it.
    /// </summary>
    public Func<T, bool>? IsEnabled { get; init; }

    /// <summary>
    /// Gets whether an item's tab can be closed; <see langword="null"/>, the default, closes no tab. A tab closes only with
    /// <see cref="CloseRequested"/> too: its close button, Delete on it, Control+F4 while it is selected in a set of tabs, and a press
    /// and a release of the middle button on it then ask for its close. A tab that cannot be chosen cannot be closed either.
    /// </summary>
    public Func<T, bool>? IsClosable { get; init; }

    /// <summary>
    /// Gets what is asked to close an item's tab; <see langword="null"/>, the default, closes no tab. The strip removes nothing: the
    /// app takes the item out of the items, and the strip then selects another tab as it does for any item that leaves. A tab that
    /// had the focus gives it to the tab selected then, and a content that had it gives it to the content shown then.
    /// </summary>
    public Action<T>? CloseRequested { get; init; }

    /// <summary>
    /// Gets what is asked to move an item's tab to another place, with the place the item takes once it is taken out of the items
    /// and put back there; <see langword="null"/>, the default, moves no tab. With it, a tab that can be chosen is dragged within
    /// the strip, and dropping it on a tab asks for that tab's place, or on the strip past the tabs for the last place; and
    /// Control+Shift+Page Up and Control+Shift+Page Down in a set of tabs ask to move the selected tab one place, up to the ends.
    /// The strip moves nothing: the app writes the items in their new order.
    /// </summary>
    public Action<T, int>? MoveRequested { get; init; }

    /// <summary>
    /// Gets the content of each tab's close button (its icon); <see langword="null"/>, the default, makes no close button. With
    /// <see cref="IsClosable"/> and <see cref="CloseRequested"/>, each tab gets a button that asks for its close, which the look
    /// places from <see cref="TabLook{T}.CloseButton"/>: it is not a Tab stop, keeps the focus where it is on a press, is hidden
    /// while its tab cannot be closed, is named for assistive technology, and shows a tooltip with the keys of Control+F4 on the
    /// selected tab of a set of tabs.
    /// </summary>
    public Func<Element>? CloseButton { get; init; }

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

    /// <summary>
    /// Gets the gap between the tabs, in logical pixels, written again when it changes; <see langword="null"/>, the default, for
    /// none. A theme sets it from its spacing: Fluent's circular tabs stand apart (react-tabs' useTabListStyles.styles.ts lines 31
    /// to 54).
    /// </summary>
    internal IReadOnlySignal<float>? Gap { get; init; }

    /// <summary>
    /// Gets a value indicating whether the row of the tabs of a horizontal strip may be narrower than its tabs' widths, so that
    /// tabs with a width and a least width shrink alike toward the least before they overflow; <see langword="false"/>, the
    /// default, keeps the row as wide as its tabs. A theme sets it for WinUI's tabs of equal width (TabView.cpp lines 1180 to
    /// 1230).
    /// </summary>
    internal bool ShrinkTabs { get; init; }

    /// <summary>
    /// Gets whether a tab can be moved, for a strip with <see cref="MoveRequested"/>: one that cannot is no drag's source, and the keys
    /// that move it go on to the strip's ancestors; <see langword="null"/>, the default, lets every tab move. A dock sets it from
    /// <see cref="DockPanel.CanMove"/>.
    /// </summary>
    internal Func<T, bool>? IsMovable { get; init; }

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
/// question 3 on Issue #1089): the item, whether its tab is selected, can be chosen, and can be closed, and its close button. A
/// selected tab also has the pseudo-state <c>Selected</c>, which a look shows with <see cref="ElementExtensions.Selected"/>; the
/// signals are for the values that change the look's structure.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <param name="Item">The item, written again when the item of the tab's key changes.</param>
/// <param name="IsSelected">Whether the tab is selected.</param>
/// <param name="IsEnabled">Whether the tab can be chosen (<see cref="TabStripOptions{T}.IsEnabled"/>).</param>
/// <param name="IsClosable">Whether the tab can be closed (<see cref="TabStripOptions{T}.IsClosable"/> with
/// <see cref="TabStripOptions{T}.CloseRequested"/>).</param>
/// <param name="CloseButton">The tab's close button, which the look places in the tab; <see langword="null"/> when the strip makes
/// none (<see cref="TabStripOptions{T}.CloseButton"/>). The look of a drag's preview gets none.</param>
public readonly record struct TabLook<T>(
    IReadOnlySignal<T> Item,
    IReadOnlySignal<bool> IsSelected,
    IReadOnlySignal<bool> IsEnabled,
    IReadOnlySignal<bool> IsClosable,
    Element? CloseButton
)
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
/// How the keys of a tab strip choose a tab (design §13.1, "The container group", "Keys").
/// </summary>
public enum TabSelection : byte
{
    /// <summary>
    /// The arrows, Home, and End select the tab they move the focus to; Enter and Space go on to the ancestors.
    /// </summary>
    Automatic,

    /// <summary>
    /// The arrows, Home, and End move the focus alone; Enter and Space select the focused tab.
    /// </summary>
    Manual,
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
