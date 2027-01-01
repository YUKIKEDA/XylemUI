using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How a <see cref="Primitive.NavigationView{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Func{T, IReadOnlySignal{IReadOnlyList{T}}}, Func{T, bool}, Signal{TKey?}, Func{NavigationItemLook{T}, Element}, Func{IReadOnlySignal{T}, Element}, NavigationViewOptions{T, TKey}?, StackOptions?)"/>
/// shows its pane (design §13.1, "The navigation group", "NavigationView", the modes).
/// </summary>
public enum NavigationViewMode : byte
{
    /// <summary>
    /// The form follows the view's own width: <see cref="Left"/> from <see cref="NavigationViewOptions{T, TKey}.ExpandedModeThreshold"/>
    /// up, <see cref="LeftMinimal"/> under <see cref="NavigationViewOptions{T, TKey}.CompactModeThreshold"/>, and
    /// <see cref="LeftCompact"/> between them and before the first layout.
    /// </summary>
    Auto,

    /// <summary>
    /// The pane takes room at the left and pushes the content; closed, it is the compact strip, which pushes the content too.
    /// </summary>
    Left,

    /// <summary>
    /// The compact strip takes room at the left; open, the pane lies over it in a modal drawer.
    /// </summary>
    LeftCompact,

    /// <summary>
    /// No pane takes room: the button that opens the pane lies over the content, and the pane opens in a modal drawer.
    /// </summary>
    LeftMinimal,

    /// <summary>
    /// The items lie in a band across the top, over the content, with no pane: the items that do not fit go, from the band's end, to
    /// the "More" menu, and the children of an item show in a flyout below it. <see cref="Auto"/> never takes this form.
    /// </summary>
    Top,
}

/// <summary>
/// What an item of a navigation view is (design §13.1, "The navigation group", "NavigationView", the items).
/// </summary>
public enum NavigationItemKind : byte
{
    /// <summary>An item that can be chosen, and may have children.</summary>
    Item,

    /// <summary>A heading over the items after it, which takes no focus.</summary>
    Header,

    /// <summary>A line between items, which assistive technology does not read.</summary>
    Separator,
}

/// <summary>
/// Where an item of a navigation view lies (design §13.1, "The navigation group", "NavigationView"; the owner's answer to question 4,
/// Issue #1258, comment 7947844816).
/// </summary>
public enum NavigationItemPlacement : byte
{
    /// <summary>In the open pane, at the left of the content or in the drawer over it.</summary>
    OpenPane,

    /// <summary>In the pane closed to the compact strip.</summary>
    CompactPane,

    /// <summary>In the flyout of the children of an item of the compact strip or of the top form's band.</summary>
    Flyout,

    /// <summary>In the top form's band.</summary>
    TopBand,

    /// <summary>In the top form's "More" menu.</summary>
    MoreMenu,
}

/// <summary>
/// What the function that makes an item of a navigation view sees of it (design §13.1, "The navigation group", "NavigationView"):
/// the item, its level and kind, and its state as signals, which change the look made once. A selected item also has the
/// pseudo-state <c>Selected</c>.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <param name="Item">The item, written again when the item of its key changes.</param>
/// <param name="Level">The item's level, from 1 for an item of the pane's lists.</param>
/// <param name="Kind">What the item is, from <see cref="NavigationViewOptions{T, TKey}.KindOf"/> when it is made.</param>
/// <param name="IsSelected">Whether the item is selected.</param>
/// <param name="IsChildSelected">Whether the item shows the selection of an item under it that is not shown: true on the deepest
/// shown ancestor of the selected item.</param>
/// <param name="IsExpanded">Whether the item's children show: open in the pane, or in a flyout from the compact strip.</param>
/// <param name="Mode">The form of the view now, with <see cref="NavigationViewMode.Auto"/> resolved.</param>
/// <param name="Placement">Where the item lies now: an item of the pane goes between the open pane and the compact strip as the pane
/// opens and closes.</param>
public readonly record struct NavigationItemLook<T>(
    IReadOnlySignal<T> Item,
    int Level,
    NavigationItemKind Kind,
    IReadOnlySignal<bool> IsSelected,
    IReadOnlySignal<bool> IsChildSelected,
    IReadOnlySignal<bool> IsExpanded,
    IReadOnlySignal<NavigationViewMode> Mode,
    IReadOnlySignal<NavigationItemPlacement> Placement
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "NavigationItemLook";
        }

        var text = RecordText.Begin("NavigationItemLook");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The form, the items' kinds and states, the pane's open state and sizes, and the looks of a navigation view (design §13.1, "The
/// navigation group", "NavigationView").
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <typeparam name="TKey">The type of an item's key.</typeparam>
public sealed record NavigationViewOptions<T, TKey>
    where TKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "NavigationViewOptions";
        }

        var text = RecordText.Begin("NavigationViewOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the form of the view; <see cref="NavigationViewMode.Auto"/> by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is no form.</exception>
    public NavigationViewMode Mode
    {
        get;
        init =>
            field =
                value <= NavigationViewMode.Top
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(Mode), value, "The mode of a navigation view is one of its forms.");
    } = NavigationViewMode.Auto;

    /// <summary>
    /// Gets the width, in logical pixels, under which <see cref="NavigationViewMode.Auto"/> takes the minimal form; 641 by default
    /// (WinUI's <c>CompactModeThresholdWidth</c>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number of at least 0.</exception>
    public double CompactModeThreshold
    {
        get;
        init => field = Width(value, nameof(CompactModeThreshold));
    } = 641;

    /// <summary>
    /// Gets the width, in logical pixels, from which <see cref="NavigationViewMode.Auto"/> takes the left form; 1,008 by default
    /// (WinUI's <c>ExpandedModeThresholdWidth</c>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number of at least 0.</exception>
    public double ExpandedModeThreshold
    {
        get;
        init => field = Width(value, nameof(ExpandedModeThreshold));
    } = 1008;

    /// <summary>
    /// Gets what an item is, read when its look is made; <see langword="null"/>, the default, makes every item an
    /// <see cref="NavigationItemKind.Item"/>. A heading and a line have no children and are not selected.
    /// </summary>
    public Func<T, NavigationItemKind>? KindOf { get; init; }

    /// <summary>
    /// Gets the items of the list at the pane's foot, which shares the selection with the main list; <see langword="null"/>, the
    /// default, for none. An app puts its settings item here: the view has none of its own. In the top form the list lies at the band's
    /// end, before <see cref="Trailing"/>, and hides none of its items.
    /// </summary>
    public IReadOnlySignal<IReadOnlyList<T>>? FooterItems { get; init; }

    /// <summary>
    /// Gets the keys of the open items, written both ways; <see langword="null"/>, the default, keeps them in the view, all closed at
    /// first. The view writes a new set when an item opens or closes.
    /// </summary>
    public Signal<IReadOnlySet<TKey>>? Expanded { get; init; }

    /// <summary>
    /// Gets whether a press of an item selects it; <see langword="null"/>, the default, selects every item. An item with children
    /// that is not selected still opens and closes.
    /// </summary>
    public Func<T, bool>? SelectsOnInvoked { get; init; }

    /// <summary>
    /// Gets whether an item can be chosen; <see langword="null"/>, the default, lets every item be chosen. An item that cannot is
    /// disabled, and the keys pass over it.
    /// </summary>
    public Func<T, bool>? IsEnabled { get; init; }

    /// <summary>
    /// Gets whether the pane is open, written both ways; <see langword="null"/>, the default, keeps it in the view. The view opens
    /// the pane when it enters the left form, unless it was closed by other than a change of form, and closes it when it leaves the
    /// left form for the compact one and when it enters the minimal form.
    /// </summary>
    public Signal<bool>? PaneOpen { get; init; }

    /// <summary>
    /// Gets the width of the open pane, in logical pixels; 260 by default (Fluent 2's <c>defaultDrawerWidth</c>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number of at least 0.</exception>
    public double OpenPaneLength
    {
        get;
        init => field = Width(value, nameof(OpenPaneLength));
    } = 260;

    /// <summary>
    /// Gets the width of the compact strip, in logical pixels; 48 by default (WinUI's <c>CompactPaneLength</c>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number of at least 0.</exception>
    public double CompactPaneLength
    {
        get;
        init => field = Width(value, nameof(CompactPaneLength));
    } = 48;

    /// <summary>
    /// Gets a value indicating whether a splitter between the open pane and the content of the left form changes the pane's width;
    /// <see langword="false"/> by default. The drawer of the compact and the minimal forms has none.
    /// </summary>
    public bool Resizable { get; init; }

    /// <summary>
    /// Gets the width of the open pane in the left form while <see cref="Resizable"/> is set, in logical pixels, written both ways;
    /// <see langword="null"/>, the default, keeps it in the view, from <see cref="OpenPaneLength"/>. The splitter does not take it
    /// under <see cref="CompactPaneLength"/>.
    /// </summary>
    public Signal<double>? PaneLength { get; init; }

    /// <summary>
    /// Gets what lies at the top of the pane, under the button that opens and closes it, and in the top form's band before the main
    /// list; <see langword="null"/>, the default, for nothing. It is made again for each pane the view makes.
    /// </summary>
    public Func<Element>? PaneHeader { get; init; }

    /// <summary>
    /// Gets what lies over the list at the pane's foot, and in the top form's band before that list; <see langword="null"/>, the
    /// default, for nothing. It is made again for each pane the view makes.
    /// </summary>
    public Func<Element>? PaneFooter { get; init; }

    /// <summary>
    /// Gets the search field of the pane, between its header and its main list, and in the top form's band after the space that
    /// follows the main list; <see langword="null"/>, the default, for nothing. It is made again for each pane the view makes.
    /// </summary>
    public Func<Element>? PaneSearch { get; init; }

    /// <summary>
    /// Gets the content of the button that opens and closes the pane, which the view makes; <see langword="null"/>, the default,
    /// leaves it empty.
    /// </summary>
    public Func<Element>? PaneToggleIcon { get; init; }

    /// <summary>
    /// Gets what lies at the start of the top form's band, before <see cref="PaneHeader"/>; <see langword="null"/>, the default, for
    /// nothing. The other forms do not show it.
    /// </summary>
    public Func<Element>? Leading { get; init; }

    /// <summary>
    /// Gets what lies at the end of the top form's band, after the list of <see cref="FooterItems"/>; <see langword="null"/>, the
    /// default, for nothing. The other forms do not show it.
    /// </summary>
    public Func<Element>? Trailing { get; init; }

    /// <summary>
    /// Gets the content of the top form's "More" button, which the view makes and shows while the band hides an item;
    /// <see langword="null"/>, the default, leaves it empty.
    /// </summary>
    public Func<Element>? MoreIcon { get; init; }

    /// <summary>
    /// Gets what lies in the content's place while the selection is <see langword="null"/>, such as a page of search results that
    /// no item has; <see langword="null"/>, the default, shows nothing there. No item shows the selection meanwhile. The view makes it
    /// once, the first time the selection is <see langword="null"/> (when the view is made, if it is so from the start), and keeps it,
    /// hidden and paused, while an item is selected, as it keeps an item's content; it is never made while the selection never is
    /// <see langword="null"/>. The function takes nothing: what the page shows comes from the app's signals. A swipe of the content
    /// neither leaves it nor comes to it.
    /// </summary>
    public Func<Element>? NoSelectionContent { get; init; }

    /// <summary>
    /// Gets the look of the pane's box, which takes the form now and the pane's content and returns the box that holds it, the top
    /// form's band included; <see langword="null"/>, the default, takes the content as it is.
    /// </summary>
    public Func<IReadOnlySignal<NavigationViewMode>, Element, Element>? Pane { get; init; }

    /// <summary>
    /// Gets the look of the surface of the flyout of an item's children and of the top form's "More" menu, which takes the list and
    /// returns the box that holds it; <see langword="null"/>, the default, takes the list as it is.
    /// </summary>
    public Func<Element, Element>? FlyoutPanel { get; init; }

    /// <summary>
    /// Gets the scroll bars of the pane's main list and of the list at its foot, which scroll when they do not fit in the pane;
    /// <see langword="null"/>, the default, for the scroll bar with no look of its own.
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }

    /// <summary>
    /// Gets what shows between the pane's main list and what lies at its foot while the two do not fit in the pane, over the top
    /// edge of the foot; <see langword="null"/>, the default, for nothing. It is made again for each pane the view makes, and takes no
    /// height from the lists.
    /// </summary>
    public Func<Element>? FooterSeparator { get; init; }

    /// <summary>
    /// Gets the function that makes the line of the splitter of <see cref="Resizable"/>, as a split view's
    /// (<see cref="SplitViewOptions.Splitter"/>); <see langword="null"/>, the default, makes an empty box.
    /// </summary>
    public Func<SplitterLook, Element>? Splitter { get; init; }

    private static double Width(double value, string name) =>
        double.IsFinite(value) && value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(name, value, "A width of a navigation view is a finite number of at least 0.");
}
