// The window of the code field (row DV3, design §13.1, "コードの欄"), for the check with a screen reader: a text long enough that only
// the lines around the screen are given to it.
using XylemUI;

// The part's words in Japanese as well as English, so that a screen reader on a Japanese system reads how to leave the field in
// Japanese (PrimitiveStrings, design §4.11).
[assembly: MessageLocales("ja")]

namespace Code;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are, as the NVDA tests pass it.
    [STAThread]
    private static int Main(string[] args) =>
        XylemApp.Run(
            CodeApp.Root,
            new WindowOptions("Code", 560, 480)
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
            }
        );
}
