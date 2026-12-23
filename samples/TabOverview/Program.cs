// The window of row B5's tab overview (design §13.1, "ナビゲーションの組", "TabOverview の見た目"), for the check with a screen
// reader and for the size of an app that uses the overview.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system reads the search field and the
// buttons in Japanese (PrimitiveStrings, design §4.11).
[assembly: MessageLocales("ja")]

namespace TabOverview;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en" (Issues #1444 and
    // #1470), since a CI runner has English alone.
    [STAThread]
    private static int Main(string[] args) =>
        XylemApp.Run(
            TabOverviewApp.Root,
            new WindowOptions("Tab overview", 900, 600)
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
            }
        );
}
