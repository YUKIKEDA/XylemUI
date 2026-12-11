// The window of row B2a's parts under the Fluent theme (design §13.1, "選ぶ組"), for the check with a screen reader (Narrator) on
// a real machine: the fifth PR of row B2a.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

namespace Selection;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c).
    [STAThread]
    private static int Main() => XylemApp.Run(SelectionApp.Root, new WindowOptions("Selection", 560, 640));
}
