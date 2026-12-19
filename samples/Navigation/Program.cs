// The window of row NS1's page stack and back button under the Fluent theme (design §13.1, "ページの積み重ね"), for the check with a
// screen reader (Narrator) on a real machine: the fifth PR of row NS1.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system reads the back button's name and
// tooltip in Japanese (PrimitiveStrings, design §4.11).
[assembly: MessageLocales("ja")]

namespace Navigation;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c).
    [STAThread]
    private static int Main() =>
        XylemApp.Run(NavigationApp.Root, new WindowOptions("Navigation", 480, 360) { SupportedLocales = [CldrLocales.En, CldrLocales.Ja] });
}
