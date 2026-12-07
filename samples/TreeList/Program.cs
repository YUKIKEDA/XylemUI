// A window with a virtualized list of 10,000 items in trees of ten whose rows nest in the accessibility tree and whose parents stay
// at the start (row B4's first implementation PR, design §4.4.1, "A flattened tree", and §3.4.2), for the check with a screen reader
// (Narrator) on a real machine.
using XylemUI;

namespace TreeList;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c).
    [STAThread]
    private static int Main() => XylemApp.Run(TreeListApp.Root, new WindowOptions("TreeList", 360, 480));
}
