using System.Diagnostics;
using System.Globalization;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The copy of a data grid's rows (row DG1f, design §13.1, "表のコピー", Issue #2331): a grid of 100,000 rows and 10 columns of each type
// the grid has a text for, with no window and no GPU, and text::Copy dispatched to it, as Control+C does, with the first 1,000, 10,000,
// and 100,000 rows selected one by one, with all selected by SelectAll, and with the last row alone selected, whose copy looks at every
// row. The clipboard keeps the text: the OS's own time is not in it. For each: the median and the longest of the copies, the bytes a
// copy allocates after the first, and the characters it gives.
internal static class GridCopyCost
{
    private const int Rows = 100_000;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("datagrid-copy");
        report.Number("rows", Rows);
        report.Number("columns", 10);
        using var fonts = new DirectWriteFontProvider();
        using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
        var tree = new UiTree(new TextContext(fonts));
        NodeHandle root = tree.CreateNode(new LayoutStyle());
        var frames = new WindowFrames(tree, root, new NoTarget(), atlas, new NoScheduler(), default);
        frames.Resize(new Size(800, 600), 1);
        var clipboard = new KeptClipboard();
        var selection = new SelectionModel<int>(SelectionMode.Extended);
        int[] items = [.. Enumerable.Range(0, Rows)];
        Element grid = default;
        UiWindow.Current = tree.MainWindow;
        ScopeHandle scope;
        try
        {
            scope = Scope.Create(() =>
            {
                Element page = Localization.Provide(Signal.Create(CldrLocales.En), () => Clipboard.Current.Provide(clipboard, Grid));
                tree.AppendChild(root, page.Node);
            });
        }
        finally
        {
            UiWindow.Current = null;
        }

        frames.RunFrame();
        var rows = new Element(tree, tree.Nodes.GetRef(tree.Nodes.GetRef(grid.Node).FirstChild).NextSibling);
        foreach ((string name, int count, int samples) in new[] { ("rows_1000", 1_000, 101), ("rows_10000", 10_000, 31), ("rows_100000", Rows, 11) })
        {
            selection.Clear();
            selection.SelectRange(items, static i => i, 0, count - 1);
            Write(name, samples);
        }

        selection.SelectAll();
        Write("all", 11);
        selection.Clear();
        selection.Toggle(Rows - 1);
        Write("last", 31);
        Scope.Dispose(scope);
        return 0;

        Element Grid() =>
            grid = Primitive
                .DataGrid(
                    Signal.Create<IReadOnlyList<int>>(items),
                    static i => i,
                    Signal.Create<IReadOnlyList<IDataGridColumn<int, int>>>(Columns()),
                    selection
                )
                .Width(800)
                .Height(600);

        void Write(string name, int samples)
        {
            var copy = new TextActions.Copy();
            var times = new List<double>(samples);
            long bytes = 0;
            for (int i = -2; i < samples; i++)
            {
                clipboard.Text = null;
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                bool done = rows.Dispatch(copy, rows);
                double took = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (!done || clipboard.Text is null)
                {
                    throw new InvalidOperationException("The grid copied nothing.");
                }

                if (i >= 0)
                {
                    times.Add(took);
                }
            }

            times.Sort();
            report.Number(name + "_ms_p50", times[samples / 2]);
            report.Number(name + "_ms_max", times[^1]);
            report.Number(name + "_bytes", bytes);
            report.Number(name + "_chars", (long)clipboard.Text!.Length);
        }
    }

    private static IDataGridColumn<int, int>[] Columns()
    {
        string[] names = [.. Enumerable.Range(0, 100).Select(static i => "Name " + i.ToString(CultureInfo.InvariantCulture))];
        return
        [
            Column(0, static row => row),
            Column(1, row => names[row % names.Length]),
            Column(2, static row => row * 1.2345678),
            Column(3, static row => row * 0.01m),
            Column(4, static row => new DateOnly(2026, 1, 1).AddDays(row % 365)),
            Column(5, static row => new DateTime(2026, 1, 1).AddMinutes(row)),
            Column(6, static row => (row & 1) == 0),
            Column(7, row => names[(row + 7) % names.Length]),
            Column(8, static row => (row & 3) == 0 ? null : (int?)row),
            Column(9, static row => row / 3d),
        ];
    }

    private static DataGridColumn<int, int, TValue> Column<TValue>(int key, Func<int, TValue> value) =>
        new(key, () => Box(), value, Signal.Create(ColumnWidth.Fixed(80)));

    private sealed class KeptClipboard : IClipboard
    {
        public string? Text { get; set; }

        public string? GetText() => Text;

        public string? GetHtml() => null;

        public ClipboardImage? GetImage() => null;

        public bool HasImage() => false;

        public bool HasText() => Text is not null;

        public bool SetText(string text)
        {
            Text = text;
            return true;
        }

        public bool SetText(string text, string? html) => SetText(text);

        public bool SetText(string text, ClipboardPrivacy privacy) => SetText(text);

        public bool SetText(string text, string? html, ClipboardPrivacy privacy) => SetText(text);

        public bool SetImage(ClipboardImage image, string? text = null, string? html = null, ClipboardPrivacy privacy = ClipboardPrivacy.Normal) =>
            false;

        public bool ClearAfter(TimeSpan delay) => false;
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }
}
