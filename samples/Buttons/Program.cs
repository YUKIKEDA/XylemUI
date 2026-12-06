// The window of row B1's buttons under the Fluent theme (design §13.1, "The button group"), for the check with a screen reader
// (Narrator) on a real machine: spike S4 of row B1.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

namespace Buttons;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c).
    [STAThread]
    private static int Main() => XylemApp.Run(ButtonsApp.Root, new WindowOptions("Buttons", 520, 560));
}
