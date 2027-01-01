namespace XylemUI.Primitives;

/// <summary>
/// What a theme gives a dock besides its options: the looks of its parts. A part with no function has a plain look: a panel's icon
/// and title, and a line of no width between two groups.
/// </summary>
/// <param name="group">Dresses the tabs of a group, as it is made; <see langword="null"/> for plain tabs.</param>
/// <param name="folded">Makes the content of the button of a tool folded to an edge, from the panel, the edge, and whether the tool is
/// slid out; <see langword="null"/> for the plain look.</param>
/// <param name="splitter">Makes the line between two groups; <see langword="null"/> for none.</param>
/// <param name="dropFace">Makes the face that shows where a dragged tab will be, which the dock places; <see langword="null"/> for one
/// with no look.</param>
/// <param name="menu">The parts of the menu of a tab and of a folded tool; <see langword="null"/> for the plain ones.</param>
/// <param name="strip">Dresses the box of the names folded to an edge; <see langword="null"/> for none.</param>
/// <param name="slide">Dresses a tool that slides out over the content; <see langword="null"/> for one that comes and goes at
/// once, with its content alone.</param>
internal sealed class DockDress(
    Func<DockGroupLook, DockGroupDress>? group = null,
    Func<DockPanelLook, DockSide, IReadOnlySignal<bool>, Element>? folded = null,
    Func<SplitterLook, Element>? splitter = null,
    Func<Element>? dropFace = null,
    AppMenuKit? menu = null,
    Action<DockSide, Element>? strip = null,
    DockSlideDress? slide = null
)
{
    /// <summary>
    /// Gets what dresses the tabs of a group.
    /// </summary>
    public Func<DockGroupLook, DockGroupDress>? Group { get; } = group;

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

    /// <summary>
    /// Gets what dresses the box of the names folded to an edge.
    /// </summary>
    public Action<DockSide, Element>? Strip { get; } = strip;

    /// <summary>
    /// Gets the looks of a tool that slides out.
    /// </summary>
    public DockSlideDress? Slide { get; } = slide;
}

/// <summary>
/// The looks of the tabs of one group of a dock.
/// </summary>
/// <param name="tab">Makes a tab, from its state.</param>
/// <param name="strip">Completes the settings of the strip: the buttons at its end and the look of its parts; <see langword="null"/>
/// for none.</param>
/// <param name="root">Dresses the box of the strip and the content; <see langword="null"/> for none.</param>
internal sealed class DockGroupDress(
    Func<TabLook<string>, Element> tab,
    Func<TabStripOptions<string>, TabStripOptions<string>>? strip = null,
    Action<Element>? root = null
)
{
    /// <summary>
    /// Gets what makes a tab.
    /// </summary>
    public Func<TabLook<string>, Element> Tab { get; } = tab;

    /// <summary>
    /// Gets what completes the settings of the strip.
    /// </summary>
    public Func<TabStripOptions<string>, TabStripOptions<string>>? Strip { get; } = strip;

    /// <summary>
    /// Gets what dresses the box of the strip and the content.
    /// </summary>
    public Action<Element>? Root { get; } = root;
}

/// <summary>
/// The looks of a tool that slides out over a dock's content.
/// </summary>
/// <param name="header">Makes the row over the tool's content, from the tool.</param>
/// <param name="surface">Dresses the box of the tool.</param>
/// <param name="motion">The move in from an edge and back.</param>
internal sealed class DockSlideDress(Func<DockToolLook, Element> header, Action<DockSide, Element> surface, Func<DockSide, ShowMotion> motion)
{
    /// <summary>
    /// Gets what makes the row over the tool's content.
    /// </summary>
    public Func<DockToolLook, Element> Header { get; } = header;

    /// <summary>
    /// Gets what dresses the box of the tool.
    /// </summary>
    public Action<DockSide, Element> Surface { get; } = surface;

    /// <summary>
    /// Gets the move in from an edge and back.
    /// </summary>
    public Func<DockSide, ShowMotion> Motion { get; } = motion;
}
