namespace XylemUI.Theme.Fluent;

/// <summary>
/// How much room an item of a Fluent navigation view has above and below its label in the pane and the menus (design §13.1, "The
/// navigation group", "Theme"; the owner's answer to question 3, Issue #1258, comment 7947844816): Fluent v9's <c>density</c> of the
/// <c>NavDrawer</c>. It is apart from the theme's <see cref="Density"/>, and changes neither the indent of the children nor the band
/// at the top.
/// </summary>
public enum NavigationDensity : byte
{
    /// <summary>
    /// 10 above and below, an item 40 high; the default.
    /// </summary>
    Medium,

    /// <summary>
    /// 4 above and below, an item 28 high.
    /// </summary>
    Small,
}
