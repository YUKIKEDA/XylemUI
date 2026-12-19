using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Navigation;

/// <summary>
/// The app of the real-machine check of row B5's navigation view (design §13.1, "ナビゲーションの組", "NavigationView"): a view in the
/// left form at the window's width of 1,100, whose pane holds "Home", "Documents" with the children "Recent" and "Shared", a
/// heading "Media" over "Music" and "Videos", and "Settings" at its foot, with a line of text that says the selected item, so
/// that what a screen reader reads, the current page above all, can be compared. Narrowing the window takes the compact
/// form under 1,008 and the minimal one under 641. The looks are plain boxes until the Fluent look of row B5's ninth PR.
/// </summary>
public static class NavigationApp
{
    private static readonly string[] Roots = ["Home", "Documents", "Media", "Music", "Videos"];

    private static readonly string[] Footer = ["Settings"];

    private static readonly string[] Documents = ["Recent", "Shared"];

    /// <summary>
    /// Makes the root: the line of the selection, then the view, 480 high.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var selected = Signal.Create<string?>("Home");
        return Column(Text((ref text) => text.Write($"selected {selected.Get() ?? "none"}")).Padding(12, 8), View(selected).Height(480));
    }

    /// <summary>
    /// Makes the navigation view over the sample's items, with the selection given.
    /// </summary>
    /// <param name="selected">The key of the selected item.</param>
    /// <returns>The navigation view.</returns>
    public static Element View(Signal<string?> selected) =>
        Primitive.NavigationView(
            Signal.Create<IReadOnlyList<string>>(Roots),
            s => s,
            s => Signal.Create<IReadOnlyList<string>>(s == "Documents" ? Documents : []),
            s => s == "Documents",
            selected,
            look =>
                look.Kind == NavigationItemKind.Header
                    ? Box(Text(() => look.Item.Get())).Padding(12, 8)
                    : Box(Text(() => look.Item.Get()))
                        .Height(36)
                        .Padding(16 * look.Level, 8, 12, 8)
                        .Background(
                            Computed.Create<Paint>(() => Color.FromRgb(look.IsSelected.Get() || look.IsChildSelected.Get() ? 0xDDE6F4u : 0xF3F3F3u))
                        ),
            item => Text(() => "The page " + item.Get()).Padding(24),
            new NavigationViewOptions<string, string>
            {
                KindOf = static s => s == "Media" ? NavigationItemKind.Header : NavigationItemKind.Item,
                FooterItems = Signal.Create<IReadOnlyList<string>>(Footer),
                PaneToggleIcon = static () => Box(Primitive.Icon(FluentIcons.Navigation20Regular, 20)).Width(48).Height(40),
            }
        );
}
