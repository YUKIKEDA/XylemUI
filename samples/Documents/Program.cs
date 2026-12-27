// The window of row DV4's document view (design §13.1, "文書の表示"), for the check with a screen reader (NVDA) of what is read
// at the start of a quote (the owner's decision on PR #2016).
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system gets them in Japanese
// (PrimitiveStrings, design §4.11).
[assembly: MessageLocales("ja")]

namespace Documents;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en", since a CI runner
    // has English alone.
    [STAThread]
    private static int Main(string[] args) =>
        XylemApp.Run(
            DocumentsApp.Root,
            new WindowOptions("Documents", 480, 360)
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
            }
        );
}
