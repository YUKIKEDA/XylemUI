// The window of row B7's dialogs and flyouts under the Fluent theme (design §13.1, "ダイアログとフライアウトの組"), for the check with
// a screen reader (Narrator and NVDA) on a real machine: spike S1 of row B7.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system reads the kinds of parts and the
// buttons' words in Japanese (PrimitiveStrings, design §4.11; issue #1043, item 6 of the Narrator check).
[assembly: MessageLocales("ja")]

namespace DialogsSample;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en" (Issues #1444 and
    // #1470), since a CI runner has English alone.
    [STAThread]
    private static int Main(string[] args) =>
        XylemApp.Run(
            DialogsApp.Root,
            new WindowOptions("Dialogs", 760, 560)
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
            }
        );
}
