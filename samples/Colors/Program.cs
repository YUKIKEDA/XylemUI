// The window of row B2b's color picker under the Fluent theme (design §13.1, "色の選択のテーマ"), whose words the NVDA tests check:
// the second PR of row B2b (PR #1632).
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system reads the names of the parts and of
// the colors in Japanese (PrimitiveStrings, design §4.11).
[assembly: MessageLocales("ja")]

namespace Colors;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en" (Issues #1444 and
    // #1470), since a CI runner has English alone.
    [STAThread]
    private static int Main(string[] args) =>
        XylemApp.Run(
            ColorsApp.Root,
            new WindowOptions("Colors", 440, 720)
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
            }
        );
}
