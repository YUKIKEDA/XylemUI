// The window of row B4's table (design §13.1, "Table"), for the check with a screen reader (NVDA) of the rows' names: each row the
// focus moves to is read by its cells' text (Issue #1460). "--tree" shows a tree table and "--empty" a table with no rows instead,
// for the check of the box of the rows (row AX9, Issue #2455).
using XylemUI;
using XylemUI.Theme.Fluent;

[assembly: WindowTheme(typeof(FluentRoot))]

// The parts' words in Japanese as well as English, so that a screen reader on a Japanese system gets the parts' words, the text
// between a row's cells among them, in Japanese (PrimitiveStrings, design §4.11; issue #1043, item 6 of the Narrator check).
[assembly: MessageLocales("ja")]

namespace Table;

internal static class Program
{
    // XylemApp.Run needs the UI thread in COM's single-threaded apartment (design §7, "Touch and pen", I1c). "--locale <tag>" fixes
    // the window's locale whatever the user's languages are: the NVDA tests pass "--locale ja" and "--locale en" (Issues #1444 and
    // #1470), since a CI runner has English alone.
    [STAThread]
    private static int Main(string[] args)
    {
        int at = Array.IndexOf(args, "--locale");
        string? tag = at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        TableView view =
            Array.IndexOf(args, "--tree") >= 0 ? TableView.Tree
            : Array.IndexOf(args, "--empty") >= 0 ? TableView.Empty
            : TableView.Files;
        return XylemApp.Run(
            () => TableApp.Root(view),
            new WindowOptions("Table", 480, 320)
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                ResolveLocale = tag is null ? null : (_, _) => Locale.Parse(tag),
            }
        );
    }
}
