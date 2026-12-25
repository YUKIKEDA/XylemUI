using XylemUI.Primitives;
using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The two icons of an item of a Fluent navigation view (design §13.1, "The navigation group", "Theme"; the owner's answer to question
/// 6, Issue #1258, comment 7947844816): the theme shows the filled one while the item is selected.
/// </summary>
/// <param name="Regular">The icon of lines, shown while the item is not selected.</param>
/// <param name="Filled">The filled icon, shown while the item is selected or, closed, holds the selected item.</param>
public readonly record struct NavigationIcons(IconGlyph Regular, IconGlyph Filled)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "NavigationIcons";
        }

        var text = RecordText.Begin("NavigationIcons");
        return RecordText.End(text, PrintMembers(text));
    }
}
