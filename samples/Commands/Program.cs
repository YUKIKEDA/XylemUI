// The window of row B8's command bar and command palette under the Fluent theme (design §13.1, "メニューとツールバーの組", "CommandBar"
// and "コマンドパレット"), for the check with a screen reader (Narrator) on a real machine: the third and the fifth implementation PRs
// of row B8 (PR #1404 and PR #1582).
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system reads the "More" button's name in
// Japanese (PrimitiveStrings, design §4.11; issue #1043, item 6 of the Narrator check).
[assembly: MessageLocales("ja")]

namespace Commands;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en" (Issues #1444 and
    // #1470), since a CI runner has English alone.
    [STAThread]
    private static int Main(string[] args) =>
        XylemApp.Run(
            Root,
            new WindowOptions("Commands", 640, 360)
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
            }
        );

    // The keymap takes rows on the UI thread, which Run starts, so the root function of the one window binds the keys.
    private static Element Root()
    {
        CommandsApp.BindKeys(Keymap.Default);
        return CommandsApp.Root();
    }
}
