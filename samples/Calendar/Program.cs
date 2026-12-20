// The window of row B12's calendar under the Fluent theme (design §13.1, "The date and time group", "Calendar"), for the check with
// a screen reader (Narrator) on a real machine: spike S4 of row B12.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words and the dates in Japanese as well as English, so that a screen reader on a Japanese system reads the months, the
// weekdays, and the parts' words in Japanese (PrimitiveStrings and the CLDR tables, design §4.11; issue #1448).
[assembly: MessageLocales("ja")]

namespace Calendar;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en" (Issues #1444 and
    // #1470), since a CI runner has English alone.
    [STAThread]
    private static int Main(string[] args) =>
        XylemApp.Run(
            CalendarApp.Root,
            CalendarApp.Options with
            {
                ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
            }
        );
}
