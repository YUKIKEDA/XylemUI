// The window that follows the OS's appearance (row TH1, design §13.2): Fluent buttons under the Fluent theme, and a line of
// text that shows the appearance the window read, for the record of switching light, dark, and high contrast on a real machine.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

namespace ThemeFollow;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c).
    [STAThread]
    private static int Main() => XylemApp.Run(ThemeFollowApp.Root, new WindowOptions("Theme follow", 480, 220));
}
