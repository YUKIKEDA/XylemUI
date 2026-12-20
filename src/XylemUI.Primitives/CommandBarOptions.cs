using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// Where a command bar makes an item (design §13.1, "The menu and toolbar group", "CommandBar"): the look a theme gives it depends on
/// it.
/// </summary>
public enum CommandBarPlace : byte
{
    /// <summary>
    /// A button of the bar.
    /// </summary>
    Bar,

    /// <summary>
    /// An item of the bar's "More" menu, or of a command bar flyout's list of secondary items.
    /// </summary>
    Menu,

    /// <summary>
    /// A button of a command bar flyout's bar.
    /// </summary>
    FlyoutBar,
}

/// <summary>
/// What a command bar gives the function that makes an item's look (design §13.1, "The menu and toolbar group", "CommandBar"): the
/// look holds the label and the icon; the bar's node around it takes the states, the keys, and the role.
/// </summary>
/// <param name="Place">Where the item is made.</param>
/// <param name="Label">The label.</param>
/// <param name="Icon">Makes the icon; <see langword="null"/> for none.</param>
/// <param name="Keys">The row of the keymap whose keys ask for the item's action, for a menu item that names one; else
/// <see langword="null"/>.</param>
/// <param name="IsChecked">Whether a toggle is checked; <see langword="null"/> for a button.</param>
public sealed record CommandBarView(
    CommandBarPlace Place,
    Func<string> Label,
    Func<Element>? Icon,
    Computed<KeyBinding?>? Keys,
    IReadOnlySignal<bool>? IsChecked
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CommandBarView";
        }

        var text = RecordText.Begin("CommandBarView");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// How a command bar lays its items out and what they look like (design §13.1, "The menu and toolbar group", "CommandBar"). The
/// looks are the theme's; a bar with none shows the labels as text.
/// </summary>
public sealed record CommandBarOptions
{
    /// <summary>
    /// Gets a value indicating whether the bar is a column, whose items the up and down arrows move between; by default it is a row,
    /// moved in with the left and right arrows.
    /// </summary>
    public bool Vertical { get; init; }

    /// <summary>
    /// Gets the end of the bar the items are moved to the "More" menu from, among items of the same priority; the end by default.
    /// </summary>
    public OverflowFrom From { get; init; } = OverflowFrom.End;

    /// <summary>
    /// Gets what makes the look of an item of the bar; <see langword="null"/> for the icon and the label in a row.
    /// </summary>
    public Func<CommandBarView, Element>? Button { get; init; }

    /// <summary>
    /// Gets what makes the look of an item of the "More" menu; <see langword="null"/> for the icon and the label in a row.
    /// </summary>
    public Func<CommandBarView, Element>? MenuItem { get; init; }

    /// <summary>
    /// Gets what makes a separator, in the bar and in the menu; <see langword="null"/> for an empty box.
    /// </summary>
    public Func<CommandBarPlace, Element>? Separator { get; init; }

    /// <summary>
    /// Gets what makes the content of the "More" button; <see langword="null"/> for the text "…".
    /// </summary>
    public Func<Element>? MoreButton { get; init; }

    /// <summary>
    /// Gets what makes the "More" menu's panel around its items; <see langword="null"/> for a column of them.
    /// </summary>
    public Func<Element[], Element>? Panel { get; init; }

    /// <summary>
    /// Gets how the "More" menu comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CommandBarOptions";
        }

        var text = RecordText.Begin("CommandBarOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
