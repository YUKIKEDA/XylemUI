namespace XylemUI.Theme.Fluent;

/// <summary>
/// The height of a <see cref="Fluent.TitleBar"/> (design §13.2, "タイトルバーの見た目", Issue #995): WinUI's two heights of its
/// <c>TitleBar</c>, <c>TitleBarCompactHeight</c> and <c>TitleBarExpandedHeight</c> (microsoft-ui-xaml's
/// TitleBar_themeresources.xaml lines 77-78). WinUI picks one by the bar's content; here the app picks it, so a bar that holds
/// parts other than the title asks for <see cref="Expanded"/>. The density does not change either.
/// </summary>
public enum TitleBarHeight : byte
{
    /// <summary>
    /// The bar of a title alone, the default: 32 high.
    /// </summary>
    Compact,

    /// <summary>
    /// The bar that holds the app's parts, such as a search box: 48 high.
    /// </summary>
    Expanded,
}
