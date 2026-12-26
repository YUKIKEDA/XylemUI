// The window of row SC2's schedule (design §13.1, "予定表"), for the check with a screen reader (NVDA) of its appointments and its
// slot, and for the measurements of a week of many appointments.
using System.Globalization;
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system gets the parts' words in Japanese.
[assembly: MessageLocales("ja")]

namespace Schedule;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en".
    // "--appointments <n>" shows that many appointments instead of the sample's own.
    [STAThread]
    private static int Main(string[] args)
    {
        int count = args is ["--appointments", string text] ? int.Parse(text, CultureInfo.InvariantCulture) : 0;
        return XylemApp.Run(
            () => ScheduleApp.Root(count),
            new WindowOptions("Schedule", 960, 640)
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = args is ["--locale", string tag] ? (_, _) => Locale.Parse(tag) : null,
            }
        );
    }
}
