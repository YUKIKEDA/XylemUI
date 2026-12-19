namespace XylemUI.Theme.Fluent;

/// <summary>
/// Where a Fluent command bar shows the labels of the buttons in the bar (design §13.1, "The menu and toolbar group", "CommandBar";
/// WinUI's <c>CommandBarDefaultLabelPosition</c>): beside the icon as Fluent v9's toolbar button, under it as its vertical button,
/// or not at all, the label then being the button's name and its tooltip. The items of the "More" menu always show theirs.
/// </summary>
public enum CommandBarLabelPosition
{
    /// <summary>
    /// After the icon, the default: Fluent v9's <c>ToolbarButton</c>.
    /// </summary>
    Right,

    /// <summary>
    /// Under the icon: Fluent v9's <c>ToolbarButton</c> with <c>vertical</c>. The icon keeps the size the item makes it.
    /// </summary>
    Bottom,

    /// <summary>
    /// No label, the icon alone in a square: the label names the button and is its tooltip. A button with no icon shows its label.
    /// </summary>
    Collapsed,
}
