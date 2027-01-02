// The window of row B6's progress and meter (design §13.1, "状態と知らせの組"), for the check with a screen reader (Narrator) on a
// real machine: the first implementation PR of row B6.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system reads the states of a progress in
// Japanese (PrimitiveStrings, design §4.11).
[assembly: MessageLocales("ja")]

namespace Status;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en" (Issues #1444 and
    // #1470), since a CI runner has English alone. "--hold-copy" after it keeps the progress dialog's work at 10% until it is
    // cancelled, for the test that presses Cancel.
    [STAThread]
    private static int Main(string[] args) =>
        XylemApp.Run(
            () => StatusApp.Root(args.Contains("--hold-copy")),
            new WindowOptions("Status", 880, 560)
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = args is ["--locale", string tag, ..] ? (_, _) => Locale.Parse(tag) : null,
            }
        );
}
