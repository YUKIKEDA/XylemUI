using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Navigation;

/// <summary>
/// The app of the real-machine check of row B5's navigation view (design §13.1, "ナビゲーションの組", "NavigationView"): a view in the
/// left form at the window's width of 1,100, whose pane holds "Home", "Documents" with the children "Recent" and "Shared", a
/// heading "Media" over "Music" and "Videos", and "Settings" at its foot. Under it are a pips pager of 5 pages and a pager control
/// of 20 pages, each with a row of its own, and a status bar that says the selected item and pages, so that what a screen reader
/// reads, the current page above all, can be compared. Narrowing the window takes the compact
/// form under 1,008 and the minimal one under 641. The look is Fluent's (<see cref="Fluent"/>).
/// </summary>
public static class NavigationApp
{
    private static readonly string[] Roots = ["Home", "Documents", "Media", "Music", "Videos"];

    private static readonly string[] Footer = ["Settings"];

    private static readonly string[] Documents = ["Recent", "Shared"];

    /// <summary>
    /// Makes the root: the view, 480 high, then the pagers, and the status bar.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var selected = Signal.Create<string?>("Home");
        Signal<int> pip = Signal.Create(0);
        Signal<int> page = Signal.Create(0);
        return Column(
            View(selected).Height(480),
            Fluent.PipsPager(Signal.Create(5), pip).Padding(12, 0),
            Fluent.PagerControl(Signal.Create(20), page, new PagerControlOptions { DisplayMode = PagerDisplayMode.ButtonPanel }).Padding(12, 0),
            Fluent.StatusBar(Text((ref text) => text.Write($"selected {selected.Get() ?? "none"}, pip {pip.Get() + 1}, page {page.Get() + 1}")))
        );
    }

    /// <summary>
    /// Makes the navigation view over the sample's items, with the selection given.
    /// </summary>
    /// <param name="selected">The key of the selected item.</param>
    /// <returns>The navigation view.</returns>
    public static Element View(Signal<string?> selected) =>
        Fluent.NavigationView(
            Signal.Create<IReadOnlyList<string>>(Roots),
            s => s,
            s => Signal.Create<IReadOnlyList<string>>(s == "Documents" ? Documents : []),
            s => s == "Documents",
            selected,
            look => Text(() => look.Item.Get()),
            item => Text(() => "The page " + item.Get()).Padding(24),
            Icons,
            new NavigationViewOptions<string, string>
            {
                KindOf = static s => s == "Media" ? NavigationItemKind.Header : NavigationItemKind.Item,
                FooterItems = Signal.Create<IReadOnlyList<string>>(Footer),
            }
        );

    private static NavigationIcons? Icons(string item) =>
        item switch
        {
            "Home" => new NavigationIcons(FluentIcons.Home20Regular, FluentIcons.Home20Filled),
            "Documents" => new NavigationIcons(FluentIcons.Folder20Regular, FluentIcons.Folder20Filled),
            "Music" => new NavigationIcons(FluentIcons.MusicNote220Regular, FluentIcons.MusicNote220Filled),
            "Videos" => new NavigationIcons(FluentIcons.Video20Regular, FluentIcons.Video20Filled),
            "Settings" => new NavigationIcons(FluentIcons.Settings20Regular, FluentIcons.Settings20Filled),
            _ => null,
        };
}
