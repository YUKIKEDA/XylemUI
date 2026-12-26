// The window of row DG1's data grid (design §13.1, "編集できる表"), for the check with a screen reader (NVDA) of the current cell: a
// move along a row is read as the focus moving to the cell (the row's active descendant).
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system gets the parts' words in Japanese.
[assembly: MessageLocales("ja")]

namespace DataGrid;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en". "--wide" adds the
    // columns that make the grid scroll across.
    [STAThread]
    private static int Main(string[] args)
    {
        int at = Array.IndexOf(args, "--locale");
        string? tag = at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        bool wide = Array.IndexOf(args, "--wide") >= 0;
        return XylemApp.Run(
            () => DataGridApp.Root(wide),
            new WindowOptions("DataGrid", 480, 320)
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = tag is null ? null : (_, _) => Locale.Parse(tag),
            }
        );
    }
}
