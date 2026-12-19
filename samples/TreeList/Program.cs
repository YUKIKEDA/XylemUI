// A window with a tree (Primitive.Tree) of 10,000 items in trees of ten whose rows nest in the accessibility tree and whose ancestors
// stay at the start (design §13.1, "Tree"; §4.4.1, "A flattened tree"), for the check with a screen reader (Narrator and NVDA) on a
// real machine.
using XylemUI;

namespace TreeList;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c).
    [STAThread]
    private static int Main() => XylemApp.Run(TreeListApp.Root, new WindowOptions("TreeList", 360, 480));
}
