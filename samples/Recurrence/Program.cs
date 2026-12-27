// The window of row SC7's recurrence field (design §13.1, "予定表の繰り返し"), for the check with a screen reader (NVDA) of its name, its
// sentence, its error, and the start that its rule moves.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system gets the parts' words in Japanese.
[assembly: MessageLocales("ja")]

namespace Recurrence;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en".
    [STAThread]
    private static int Main(string[] args) =>
        XylemApp.Run(
            RecurrenceApp.Root,
            RecurrenceApp.Options with
            {
                ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
            }
        );
}
