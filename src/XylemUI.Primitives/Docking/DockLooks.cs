namespace XylemUI.Primitives;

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

/// <summary>
/// What the buttons of a tool act on: the selected tool of a group, or the one slid out.
/// </summary>
internal sealed class DockToolLook
{
    /// <summary>
    /// Gets the tool slid out; <see langword="null"/> for a group, whose tabs show its tools.
    /// </summary>
    public DockPanelLook? Panel { get; init; }

    /// <summary>
    /// Gets a value indicating whether the tool is folded to an edge now.
    /// </summary>
    public bool IsFolded { get; init; }

    /// <summary>
    /// Gets whether the tool can be folded, or put back.
    /// </summary>
    public required IReadOnlySignal<bool> CanFold { get; init; }

    /// <summary>
    /// Gets whether the tool can be closed.
    /// </summary>
    public required IReadOnlySignal<bool> CanClose { get; init; }

    /// <summary>
    /// Gets what folds the tool, or puts it back.
    /// </summary>
    public required Action ToggleFold { get; init; }

    /// <summary>
    /// Gets what closes the tool.
    /// </summary>
    public required Action Close { get; init; }

    /// <summary>
    /// Gets what makes the tool's menu, as it opens.
    /// </summary>
    public required Func<Element> Menu { get; init; }
}

/// <summary>
/// What the look of a group of a dock shows.
/// </summary>
internal sealed class DockGroupLook
{
    /// <summary>
    /// Gets a value indicating whether the group is in the documents' area; a group at an edge is not.
    /// </summary>
    public required bool IsDocuments { get; init; }

    /// <summary>
    /// Gets the panels, in the order of their tabs.
    /// </summary>
    public required IReadOnlySignal<IReadOnlyList<string>> Panels { get; init; }

    /// <summary>
    /// Gets the selected panel.
    /// </summary>
    public required Signal<string> Selected { get; init; }

    /// <summary>
    /// Gets whether the focus is in the group.
    /// </summary>
    public required IReadOnlySignal<bool> IsActive { get; init; }

    /// <summary>
    /// Gets whether the group takes the whole dock.
    /// </summary>
    public required IReadOnlySignal<bool> IsZoomed { get; init; }

    /// <summary>
    /// Gets what gives the group the whole dock, or gives it back.
    /// </summary>
    public required Action ToggleZoom { get; init; }

    /// <summary>
    /// Gets what a panel's tab shows.
    /// </summary>
    public required Func<string, DockPanelLook> PanelOf { get; init; }

    /// <summary>
    /// Gets what the buttons act on: the selected panel.
    /// </summary>
    public required DockToolLook Tool { get; init; }
}
