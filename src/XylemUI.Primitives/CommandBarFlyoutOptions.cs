using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How a command bar flyout shows and what it looks like (design §13.1, "The menu and toolbar group", "CommandBarFlyout"). The looks
/// are the theme's; a flyout with none shows the labels as text.
/// </summary>
public sealed record CommandBarFlyoutOptions
{
    /// <summary>
    /// Gets whether the flyout takes the focus: <see cref="FlyoutShowMode.Standard"/>, the default, opens it as a context menu with
    /// the list of the secondary items open; <see cref="FlyoutShowMode.Transient"/> opens it beside a selection with the bar alone.
    /// </summary>
    public FlyoutShowMode ShowMode { get; init; }

    /// <summary>
    /// Gets a value indicating whether the list of the secondary items stays open: the flyout then opens as
    /// <see cref="FlyoutShowMode.Standard"/> whatever <see cref="ShowMode"/> says, and has no "More" button.
    /// </summary>
    public bool AlwaysExpanded { get; init; }

    /// <summary>
    /// Gets where the flyout goes against its anchor; below it from the left edge by default.
    /// </summary>
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;

    /// <summary>
    /// Gets what makes the look of an item of the bar; <see langword="null"/> for the icon and the label in a row.
    /// </summary>
    public Func<CommandBarView, Element>? Button { get; init; }

    /// <summary>
    /// Gets what makes the look of an item of the list of the secondary items; <see langword="null"/> for the icon and the label in
    /// a row.
    /// </summary>
    public Func<CommandBarView, Element>? MenuItem { get; init; }

    /// <summary>
    /// Gets what makes a separator, in the bar (<see cref="CommandBarPlace.FlyoutBar"/>) and in the list
    /// (<see cref="CommandBarPlace.Menu"/>); <see langword="null"/> for an empty box.
    /// </summary>
    public Func<CommandBarPlace, Element>? Separator { get; init; }

    /// <summary>
    /// Gets what makes the content of the "More" button; <see langword="null"/> for the text "…".
    /// </summary>
    public Func<Element>? MoreButton { get; init; }

    /// <summary>
    /// Gets what makes the list of the secondary items around them; <see langword="null"/> for a column of them.
    /// </summary>
    public Func<Element[], Element>? List { get; init; }

    /// <summary>
    /// Gets what makes the flyout's surface around the column of the bar and the list; <see langword="null"/> for the column itself.
    /// </summary>
    public Func<Element, Element>? Panel { get; init; }

    /// <summary>
    /// Gets how the flyout comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CommandBarFlyoutOptions";
        }

        var text = RecordText.Begin("CommandBarFlyoutOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
