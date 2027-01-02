using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// What a row costs when VirtualFor makes it (row Q32, Issue #1384): three lists of 100,000 rows 20 high, each in a box of 800 x 600 in a
// tree with text and no GPU, en:
// - list: VirtualFor with the rows of the scrollbar scene, a box 20 high with a background (row B10's 576 bytes a row).
// - table: the Primitives table, two columns 150 wide of text cells 20 high.
// - datagrid: the Primitives data grid, two columns 150 wide of number cells in a row 20 high (the rows of datagrid-scroll).
// Each list jumps down a page (600 px) a frame, so that a frame makes the rows of a page and drops as many; 10 frames warm it, then
// 101 frames are timed and their bytes counted. Reports, for each: the median microseconds of such a frame, the rows made in the
// counted frames, the bytes a frame allocates on the thread, and the bytes a row (a frame's bytes over the rows it made; the rest of
// such a frame is measured as 0 by the scenes of each list). Then the same with a step of 7 px, which makes a row in about one frame of
// three, for the frames that make no row: their bytes are the part that is not the rows'.
internal static class RowBytesCost
{
    private const int Rows = 100_000;
    private const int Width = 800;
    private const int Height = 600;
    private const int Warm = 10;
    private const int Counted = 101;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("row-bytes");
        report.Number("rows", Rows);
        foreach (string kind in (string[])["list", "table", "datagrid"])
        {
            using var scene = new RowScene(kind);
            scene.Write(report, kind);
        }

        return 0;
    }

    private sealed class RowScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly SceneTime _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly ScrollState _scroll;
        private readonly int _cellsInRow;
        private long _made;

        public RowScene(string kind)
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            _frames.Resize(new Size(Width, Height), 1);
            int[] items = [.. Enumerable.Range(0, Rows)];
            _cellsInRow = kind == "list" ? 1 : 2;
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element Body() =>
                        kind switch
                        {
                            "list" => List(items),
                            "table" => Table(items),
                            _ => Grid(items),
                        };
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Body).Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            _frames.RunFrame();
            _frames.RunFrame();
            _scroll = ScrollOf(root) ?? throw new InvalidOperationException($"The {kind}'s rows do not scroll.");
        }

        public void Write(Report report, string kind)
        {
            Measure(report, kind, Height);
            Measure(report, kind + "_small", 7);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // Jumps by a step a frame from the top, then back to the top.
        private void Measure(Report report, string name, float step)
        {
            var times = new double[Counted];
            long bytes = 0;
            long made = 0;
            for (int i = -Warm; i < Counted; i++)
            {
                _ = _scroll.SetOffset(new Vector2(0, (i + Warm + 1) * step));
                _time.Advance(TimeSpan.FromMilliseconds(16));
                long madeBefore = _made;
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                double micros = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                if (i >= 0)
                {
                    times[i] = micros;
                    bytes += allocated;
                    made += _made - madeBefore;
                }
            }

            _ = _scroll.SetOffset(Vector2.Zero);
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _frames.RunFrame();
            Array.Sort(times);
            long rows = made / _cellsInRow;
            report.Number(name + "_frame_us_p50", times[Counted / 2]);
            report.Number(name + "_rows_made", rows);
            report.Number(name + "_frame_bytes", (double)bytes / Counted);
            report.Number(name + "_row_bytes", rows == 0 ? 0 : (double)bytes / rows);
        }

        // A row's key is its item, so the item of a row never changes and one read is the row's color (XYLEM110).
#pragma warning disable XYLEM110
        private Element List(int[] items)
        {
            Element Row(IReadOnlySignal<int> item)
            {
                _made++;
                return Box().Height(20).Background(new Paint((item.Get() & 1) == 0 ? Color.FromRgb(0xCC3333) : Color.FromRgb(0x33AA66)));
            }

            return Box()
                .Width(Width)
                .Height(Height)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(Signal.Create<IReadOnlyList<int>>(items), static i => i, Row, new VirtualListState());
        }

        private Element Table(int[] items)
        {
            string[] heads = ["Key", "Group"];
            var columns = new TableColumn<int, int>[2];
            for (int c = 0; c < 2; c++)
            {
                int column = c;
                columns[c] = new TableColumn<int, int>(
                    column,
                    () => Elements.Text(heads[column]),
                    item =>
                    {
                        _made++;
                        int at = item.Get();
                        return Elements.Text((ref text) => text.Write(column == 0 ? at : at % 10)).Height(20);
                    },
                    Signal.Create(ColumnWidth.Fixed(150))
                );
            }

            return Primitive
                .Table(
                    Signal.Create<IReadOnlyList<int>>(items),
                    static i => i,
                    Signal.Create<IReadOnlyList<TableColumn<int, int>>>(columns),
                    new SelectionModel<int>(SelectionMode.Single)
                )
                .Width(Width)
                .Height(Height);
        }
#pragma warning restore XYLEM110

        private Element Grid(int[] items)
        {
            IDataGridColumn<int, int>[] columns =
            [
                new DataGridColumn<int, int, int>(0, () => Elements.Text("Key").Height(24), static r => r, Signal.Create(ColumnWidth.Fixed(150))),
                new DataGridColumn<int, int, int>(
                    1,
                    () => Elements.Text("Group").Height(24),
                    static r => r % 10,
                    Signal.Create(ColumnWidth.Fixed(150))
                ),
            ];
            return Primitive
                .DataGrid(
                    Signal.Create<IReadOnlyList<int>>(items),
                    static row => row,
                    Signal.Create<IReadOnlyList<IDataGridColumn<int, int>>>(columns),
                    new SelectionModel<int>(SelectionMode.Single),
                    new DataGridOptions<int, int, int>
                    {
                        Cell = cell =>
                        {
                            _made++;
                            return Row(cell.Content).Height(20);
                        },
                    }
                )
                .Width(Width)
                .Height(Height);
        }

        // The first node under the root, depth first, that scrolls: the rows.
        private ScrollState? ScrollOf(NodeHandle node)
        {
            if (_tree.ScrollStateOf(node) is { } state)
            {
                return state;
            }

            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                if (ScrollOf(child) is { } found)
                {
                    return found;
                }
            }

            return null;
        }
    }

    // The scene's clock, which moves only when told.
    private sealed class SceneTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan by) => _ticks += by.Ticks;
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
