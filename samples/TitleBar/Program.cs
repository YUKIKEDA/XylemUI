// A window whose tree draws its title bar (row TB1, design §6.0.2 and §13.2, "タイトルバーの見た目"): the Fluent title bar with
// the window's title and a search field in it, under the Fluent theme, for the record of the bar on a real machine (Inspect,
// Narrator, the buttons beside the OS's).
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

namespace TitleBar;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c).
    [STAThread]
    private static int Main() => XylemApp.Run(TitleBarApp.Root, new WindowOptions("Title bar", 640, 400) { TitleBar = TitleBarKind.Custom });
}
