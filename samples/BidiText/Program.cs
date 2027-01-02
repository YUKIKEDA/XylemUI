// The window of the text of both directions (row P03a, design §4.2, "読み上げ"), for the check with a screen reader.
using XylemUI;

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system reads them in Japanese
// (PrimitiveStrings, design §4.11).
[assembly: MessageLocales("ja")]

namespace BidiText;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are, as the NVDA tests pass it.
    [STAThread]
    private static int Main(string[] args) =>
        XylemApp.Run(
            BidiTextApp.Root,
            new WindowOptions("BidiText", 560, 480)
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
            }
        );
}
