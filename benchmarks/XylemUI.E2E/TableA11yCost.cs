using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The accessibility stage of a frame over the Primitives table (Issue #1460, design §4.4.1, "A row's name"): the stage joins the
// names of a row's made cells into the row's name, after its work. Two tables of text cells, in a tree with no window and no GPU,
// whose accessibility tree is made as by the first WM_GETOBJECT, with no UIA client:
// - sample: samples/Table's four rows of three columns (Name, Kind, Size) in a box of 480 x 320.
// - large: 1,000 rows 20 high of four columns 110 wide in a box of 480 x 600, about 30 rows in view and more within the cache.
// Each table times the stage (AccessibilityTree.Update alone, after the frame's materialization and layout) in four kinds of frame,
// with the bytes it allocates:
// - idle: nothing changed; the stage finds no work.
// - cell: the text of the first row's second cell changes between two values, which writes the cell's node and joins the row's name
//   again: a new name each frame, so one string.
// - select: the selection moves between the first two rows, which writes both rows' nodes and joins their names again: the names
//   are the same, so the join makes no string.
// - scroll (large only): the box scrolls down one row a frame and back, so that the list makes a row and drops one.
// It also reports the nodes of the tree, the nodes the last cell frame wrote, and the first row's name. The scene builds on a
// tree without the join (before Issue #1460) too, where the row has no name: the stage's times there are the base the join adds to.
// With --pad N, each cell frame's timed window also makes a string of N characters, as the join's name is one: on the base, it
// tells the cost of the join's allocation (the thread's allocation context running out more often) from that of its work.
internal static class TableA11yCost
{
    private const int Samples = 201;
    private const int Warmup = 50;

    private static readonly string[] Names = ["notes.txt", "photo.png", "Reports", "song.mp3"];
    private static readonly string[] Kinds = ["Text", "Image", "Folder", "Audio"];
    private static readonly string[] Sizes = ["4 KB", "2 MB", string.Empty, "5 MB"];

    // The string --pad makes in a cell frame's window, kept where the compiler cannot drop it.
    private static string? _padded;

    public static int Run(int pad = 0)
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("table-a11y");
        report.Number("pad", pad);
        int failed = Measure(report, "sample", rows: 4, columns: 3, new Size(480, 320), pad);
        failed += Measure(report, "large", rows: 1_000, columns: 4, new Size(480, 600), pad);
        report.Number("pad_made", _padded?.Length ?? 0);
        return failed;
    }

    // Builds a table, makes its accessibility tree, and times the stage in each kind of frame; 1 when a frame did not do what the
    // scene is for.
    private static int Measure(Report report, string name, int rows, int columns, Size size, int pad)
    {
        using var fonts = new DirectWriteFontProvider();
        var tree = new UiTree(new TextContext(fonts));
        NodeHandle root = tree.CreateNode(new LayoutStyle());
        Signal<string> tick = Signal.Create("even");
        var selection = new SelectionModel<int>(SelectionMode.Single);
        NodeHandle body = default;
        UiWindow.Current = tree.MainWindow;
        ScopeHandle scope;
        try
        {
            scope = Scope.Create(() =>
            {
                Element Made()
                {
                    Element table = Table(rows, columns, tick, selection).Width(size.Width).Height(size.Height);
                    body = tree.Nodes.GetRef(tree.Nodes.GetRef(table.Node).FirstChild).NextSibling;
                    return table;
                }

                tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Made).Node);
            });
        }
        finally
        {
            UiWindow.Current = null;
        }

        Invalidation.NotifyWindowResized(tree, root, size);

        // A few frames, so that the range of columns reads the viewport's size the batch published.
        for (int i = 0; i < 4; i++)
        {
            LayOutWithRows(tree);
        }

        ScrollState scroll = tree.ScrollStateOf(body)!;
        long started = Stopwatch.GetTimestamp();
        tree.MainWindow.Accessibility.Start();
        report.Number(name + "_start_us", Stopwatch.GetElapsedTime(started).TotalMicroseconds);
        report.Number(name + "_rows", rows);
        report.Number(name + "_columns", columns);
        report.Number(name + "_nodes", CountNodes(tree.MainWindow.Accessibility.Root!));
        NodeHandle firstRow = tree.Nodes.GetRef(body).FirstChild;
        report.Text(name + "_first_row_name", tree.MainWindow.Accessibility.Find(firstRow)?.Name ?? "(none)");

        var idle = new List<double>();
        var idleBytes = new List<double>();
        var cell = new List<double>();
        var cellBytes = new List<double>();
        var select = new List<double>();
        var selectBytes = new List<double>();
        int cellRefreshed = 0;
        for (int i = -Warmup; i < Samples; i++)
        {
            (double us, long bytes) = Stage(tree);
            Keep(i, idle, idleBytes, us, bytes);

            tick.Set((i & 1) == 0 ? "odd" : "even");
            (us, bytes) = Stage(tree, pad);
            Keep(i, cell, cellBytes, us, bytes);
            cellRefreshed = tree.MainWindow.Accessibility.LastRefreshed;

            selection.Select((i & 1) == 0 ? 0 : 1);
            (us, bytes) = Stage(tree);
            Keep(i, select, selectBytes, us, bytes);
        }

        report.Series(name + "_idle_stage_us", idle);
        report.Series(name + "_idle_stage_bytes", idleBytes);
        report.Series(name + "_cell_stage_us", cell);
        report.Series(name + "_cell_stage_bytes", cellBytes);
        report.Number(name + "_cell_refreshed", cellRefreshed);
        report.Series(name + "_select_stage_us", select);
        report.Series(name + "_select_stage_bytes", selectBytes);
        report.Text(name + "_first_row_name_after", tree.MainWindow.Accessibility.Find(tree.Nodes.GetRef(body).FirstChild)?.Name ?? "(none)");

        int failed = 0;
        if (rows > 100)
        {
            // One row a frame down, then back up: each frame makes a row and drops one.
            var scrolled = new List<double>();
            var scrolledBytes = new List<double>();
            int swaps = 0;
            float y = 0;
            for (int i = -Warmup; i < Samples; i++)
            {
                y += (i + Warmup) % 400 < 200 ? 20 : -20;
                NodeHandle before = tree.Nodes.GetRef(body).FirstChild;
                _ = scroll.SetOffset(new Vector2(0, y));
                (double us, long bytes) = Stage(tree);
                Keep(i, scrolled, scrolledBytes, us, bytes);
                swaps += i >= 0 && tree.Nodes.GetRef(body).FirstChild != before ? 1 : 0;
            }

            report.Series(name + "_scroll_stage_us", scrolled);
            report.Series(name + "_scroll_stage_bytes", scrolledBytes);
            report.Number(name + "_scroll_swaps", swaps);
            if (swaps == 0)
            {
                Console.Error.WriteLine($"table-a11y {name}: no scroll frame swapped a row; the scene measured nothing.");
                failed = 1;
            }
        }

        Scope.Dispose(scope);
        return failed;
    }

    // A frame's materialization and layout, then the accessibility stage alone, timed, with the bytes it allocates.
    private static (double Us, long Bytes) Stage(UiTree tree, int pad = 0)
    {
        LayOutWithRows(tree);
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long t0 = Stopwatch.GetTimestamp();
        tree.MainWindow.Accessibility.Update();
        if (pad > 0)
        {
            _padded = new string('x', pad);
        }

        long t1 = Stopwatch.GetTimestamp();
        return (Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds, GC.GetAllocatedBytesForCurrentThread() - allocated);
    }

    private static void Keep(int i, List<double> times, List<double> bytes, double us, long allocated)
    {
        if (i >= 0)
        {
            times.Add(us);
            bytes.Add(allocated);
        }
    }

    // The table of text cells: the first row's second cell reads the tick; a row's item is its index.
#pragma warning disable XYLEM110
    private static Element Table(int rows, int columns, IReadOnlySignal<string> tick, SelectionModel<int> selection)
    {
        string[] headers = ["Name", "Kind", "Size", "Modified"];
        var list = new TableColumn<int, int>[columns];
        for (int c = 0; c < columns; c++)
        {
            int column = c;
            list[c] = new TableColumn<int, int>(
                column,
                () => Elements.Text(headers[column]),
                item => Cell(item.Get(), column, tick).Height(20),
                Signal.Create(ColumnWidth.Fixed(columns == 3 ? 140 : 110))
            );
        }

        return Primitive.Table(
            Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, rows)]),
            static i => i,
            Signal.Create<IReadOnlyList<TableColumn<int, int>>>(list),
            selection
        );
    }

    private static Element Cell(int row, int column, IReadOnlySignal<string> tick)
    {
        if (row == 0 && column == 1)
        {
            return Elements.Text((ref text) => text.Write(tick.Get()));
        }

        int at = row % Names.Length;
        return Elements.Text(
            column switch
            {
                0 => row < Names.Length ? Names[at] : $"file{row}.txt",
                1 => Kinds[at],
                2 => Sizes[at],
                _ => "2026-12-20",
            }
        );
    }
#pragma warning restore XYLEM110

    // A frame's stages before the accessibility stage (WindowFrames.RunFrame), as TableCost's: the materialization with its layout
    // passes, and the batch after them, which publishes the viewport's size that the range of columns reads.
    private static void LayOutWithRows(UiTree tree)
    {
        _ = tree.Materialize(0);
        LayoutEngine.RunLayoutPass(tree);
        for (int round = 1; round <= 32 && tree.Materialize(round); round++)
        {
            LayoutEngine.RunLayoutPass(tree);
        }

        tree.TellWatchersAfterLayout();
        tree.PublishLayoutValues();
    }

    private static int CountNodes(AccessibilityNode node)
    {
        int count = 1;
        foreach (AccessibilityNode child in node.Children)
        {
            count += CountNodes(child);
        }

        return count;
    }
}
