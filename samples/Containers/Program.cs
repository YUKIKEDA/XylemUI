// The window of row B3's containers under the Fluent theme (design §13.1, "入れ物の組"), for the check with a screen reader (Narrator)
// on a real machine: the PR 7b of row B3.
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system reads the kinds of parts and the
// steps' states in Japanese (PrimitiveStrings, design §4.11; issue #1043, item 6 of the Narrator check).
[assembly: MessageLocales("ja")]

namespace Containers;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c).
    [STAThread]
    private static int Main() =>
        XylemApp.Run(ContainersApp.Root, new WindowOptions("Containers", 760, 720) { SupportedLocales = [CldrLocales.En, CldrLocales.Ja] });
}
