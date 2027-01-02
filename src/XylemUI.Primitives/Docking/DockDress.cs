namespace XylemUI.Primitives;

/// <summary>
/// What a theme gives a dock besides its options: the looks of its parts. A part with no function has a plain look: a panel's icon
/// and title, and a line of no width between two groups.
/// </summary>
/// <param name="tab">Makes a panel's tab, from the panel and the tab's state; <see langword="null"/> for the plain look.</param>
/// <param name="folded">Makes the content of the button of a tool folded to an edge, from the panel, the edge, and whether the tool is
/// slid out; <see langword="null"/> for the plain look.</param>
/// <param name="splitter">Makes the line between two groups; <see langword="null"/> for none.</param>
/// <param name="dropFace">Makes the face that shows where a dragged tab will be, which the dock places; <see langword="null"/> for one
/// with no look.</param>
/// <param name="menu">The parts of the menu of a tab and of a folded tool; <see langword="null"/> for the plain ones.</param>
internal sealed class DockDress(
    Func<DockPanelLook, TabLook<string>, Element>? tab = null,
    Func<DockPanelLook, DockSide, IReadOnlySignal<bool>, Element>? folded = null,
    Func<SplitterLook, Element>? splitter = null,
    Func<Element>? dropFace = null,
    AppMenuKit? menu = null
)
{
    /// <summary>
    /// Gets what makes a panel's tab.
    /// </summary>
    public Func<DockPanelLook, TabLook<string>, Element>? Tab { get; } = tab;

    /// <summary>
    /// Gets what makes the content of a folded tool's button.
    /// </summary>
    public Func<DockPanelLook, DockSide, IReadOnlySignal<bool>, Element>? Folded { get; } = folded;

    /// <summary>
    /// Gets what makes the line between two groups.
    /// </summary>
    public Func<SplitterLook, Element>? Splitter { get; } = splitter;

    /// <summary>
    /// Gets what makes the face that shows where a dragged tab will be.
    /// </summary>
    public Func<Element>? DropFace { get; } = dropFace;

    /// <summary>
    /// Gets the parts of the menu.
    /// </summary>
    public AppMenuKit? Menu { get; } = menu;
}

/// <summary>
/// What the look of a panel's tab or button shows.
/// </summary>
/// <param name="title">The title.</param>
/// <param name="icon">Makes the icon before the title; <see langword="null"/> for none.</param>
internal sealed class DockPanelLook(IReadOnlySignal<string> title, Func<Element>? icon)
{
    /// <summary>
    /// Gets the title.
    /// </summary>
    public IReadOnlySignal<string> Title { get; } = title;

    /// <summary>
    /// Gets what makes the icon.
    /// </summary>
    public Func<Element>? Icon { get; } = icon;
}
