// The window of row B12's calendar under the Fluent theme (design §13.1, "The date and time group", "Calendar"), for the check with
// a screen reader (Narrator) on a real machine: spike S4 of row B12.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

namespace Calendar;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c).
    [STAThread]
    private static int Main() => XylemApp.Run(CalendarApp.Root, new WindowOptions("Calendar", 980, 760));
}
