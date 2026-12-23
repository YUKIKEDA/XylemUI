// The window of row B4's Fluent property grid (design §13.1, "PropertyGrid の値"), for the check with a screen reader (NVDA) of the
// rows: each editor the focus moves to is read by its item's name and description, and a reset button by its own name.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system gets the reset button's name in
// Japanese (PrimitiveStrings, design §4.11).
[assembly: MessageLocales("ja")]

namespace PropertyGridSample;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en", since a CI runner
    // has English alone. The window is 600 high, the height the pull request counts the rows in.
    [STAThread]
    private static int Main(string[] args) =>
        XylemApp.Run(
            PropertyGridApp.Root,
            new WindowOptions("PropertyGrid", 640, 600)
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
            }
        );
}
