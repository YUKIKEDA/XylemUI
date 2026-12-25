// A window whose tree draws its title bar (row TB1, design §6.0.2 and §13.2, "タイトルバーの見た目"): the Fluent title bar with
// the window's title and a search field in it, under the Fluent theme, for the record of the bar on a real machine (Inspect,
// Narrator, the buttons beside the OS's).
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system reads the title bar's buttons in
// Japanese (PrimitiveStrings, design §4.11; issue #1448).
[assembly: MessageLocales("ja")]

namespace TitleBar;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en" (Issues #1444 and
    // #1470), since a CI runner has English alone.
    [STAThread]
    private static int Main(string[] args) =>
        XylemApp.Run(
            TitleBarApp.Root,
            new WindowOptions("Title bar: a long window title that a narrow bar cuts with an ellipsis", 480, 400)
            {
                TitleBar = TitleBarKind.Custom,
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
            }
        );
}
