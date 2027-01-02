using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of scrolling a table whose columns are virtualized (row B4, design §13.1, "列の仮想化"): a header row and a box of 400 x
// 600 that scrolls along both axes over 10,000 rows 20 high made with VirtualFor, each row's cells made with VirtualCells over 100
// columns 100 wide, in a window of 400 x 600 with text and no GPU. The app sets the position 3 px a frame, across (0 to 540 and
// back, so that the range of columns moves every 33 frames or so) and then down (0 to 540 and back, so that the list makes rows and
// drops them). A frame is timed in three stages: the input (the position's write), the materialization with its layout passes and
// the batch after them, and the rest of the frame (the draw stage); with the median and the largest of each over the samples. Then
// over 1,000 such frames: the bytes each stage allocates, the cells made, the frames whose batch after the layout asked for
// another layout, and the frames that made no cell with the bytes they allocated (0 is the threshold: making cells allocates). Then
// the same over 100,000 rows and 50 columns with the first two frozen (design §3.4, "先頭の列の固定", "測ること"), as "frozen_across"
// and "frozen_down". Then the first table again with a box in each header cell that stays at the visible start of its column
// (design §3.4, "項目の中の子を、見えている始まりの端に留める"), as "pinned_across".
internal static class TableScrollCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Rows = 10_000;
    private const int Columns = 100;
    private const float Width = 400;
    private const float Height = 600;
    private const int FrozenRows = 100_000;
    private const int FrozenColumns = 50;
    private const int Frozen = 2;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("table-scroll");
        report.Number("rows", Rows);
        report.Number("columns", Columns);
        report.Number("frozen_rows", FrozenRows);
        report.Number("frozen_columns", FrozenColumns);
        report.Number("frozen", Frozen);
        using (var scene = new TableScene(Rows, Columns, frozen: 0))
        {
            scene.Write(report, "across", across: true);
            scene.Write(report, "down", across: false);
        }

        using (var scene = new TableScene(FrozenRows, FrozenColumns, Frozen))
        {
            scene.Write(report, "frozen_across", across: true);
            scene.Write(report, "frozen_down", across: false);
        }

        using (var scene = new TableScene(Rows, Columns, frozen: 0, pinned: true))
        {
            scene.Write(report, "pinned_across", across: true);
        }

        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class TableScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly SceneTime _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly ScrollState _scroll;
        private int _step;
        private int _made;

        public TableScene(int rowCount, int columnCount, int frozen, bool pinned = false)
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);

            // The window's size first, as a window lays its root out before the app's function mounts.
            _frames.Resize(new Size(Width, Height), 1);
            IReadOnlySignal<IReadOnlyList<int>> rows = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, rowCount)]);
            IReadOnlySignal<IReadOnlyList<int>> columns = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, columnCount)]);
            var state = new VirtualListState();
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    var table = new VirtualColumns(state) { FrozenCount = frozen };
                    table.SetWidths([.. Enumerable.Repeat(100f, columnCount)]);

                    // A cell's key is its column, and a row's its item, so one read is the cell's color (XYLEM110).
#pragma warning disable XYLEM110
                    Element Cell(int row, IReadOnlySignal<int> column)
                    {
                        _made++;
                        return Box().Background(new Paint(((row + column.Get()) & 1) == 0 ? Color.FromRgb(0xCC3333) : Color.FromRgb(0x33AA66)));
                    }

                    Element Row(IReadOnlySignal<int> item)
                    {
                        int row = item.Get();
                        return Box().Height(20).VirtualCells(table, columns, static c => c, column => Cell(row, column));
                    }
#pragma warning restore XYLEM110

                    Element Heading() => Box().Width(50).Height(10).Background(new Paint(Color.FromRgb(0x3333CC))).PinToSpanStart();
                    Element PinnedCell()
                    {
                        _made++;
                        return Box(Heading());
                    }

                    Element HeaderCell(IReadOnlySignal<int> column) => pinned ? PinnedCell() : Cell(-1, column);
                    Element header = Box().Height(24).VirtualCells(table, columns, static c => c, HeaderCell);
                    Element list = Box()
                        .Width(Width)
                        .Height(Height - 24)
                        .Overflow(Overflow.Scroll, Overflow.Scroll)
                        .VirtualFor(rows, static i => i, Row, state, new VirtualOptions { Axis = ScrollAxis.Vertical });
                    Element Body() => Column(header, list);
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Body).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _scroll = state.Scroll;
            Frame();
        }

        // Times the stages over the samples, then counts the bytes, the cells made, and the layouts asked again of 1,000 frames.
        public void Write(Report report, string name, bool across)
        {
            _step = 0;
            for (int i = 0; i < 400; i++)
            {
                _ = Step(across, out _, out _, out _);
            }

            var input = new double[Samples];
            var layout = new double[Samples];
            var draw = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                _ = Step(across, out input[i], out layout[i], out draw[i]);
            }

            report.Number(name + "_input_us_p50", Median(input));
            report.Number(name + "_input_us_max", input.Max());
            report.Number(name + "_layout_us_p50", Median(layout));
            report.Number(name + "_layout_us_max", layout.Max());
            report.Number(name + "_frame_us_p50", Median(draw));
            report.Number(name + "_frame_us_max", draw.Max());

            int made = _made;
            int extraPasses = 0;
            int quiet = 0;
            long quietBytes = 0;
            var bytes = default(StageBytes);
            for (int i = 0; i < Frames; i++)
            {
                int before = _made;
                StageBytes step = Step(across, out _, out _, out _);
                bytes = new StageBytes(bytes.Input + step.Input, bytes.Layout + step.Layout, bytes.Frame + step.Frame, false);
                extraPasses += step.LaidOutAgain ? 1 : 0;
                if (_made == before)
                {
                    quiet++;
                    quietBytes += step.Input + step.Layout + step.Frame;
                }
            }

            report.Number(name + "_input_bytes_per_frame", (double)bytes.Input / Frames);
            report.Number(name + "_layout_bytes_per_frame", (double)bytes.Layout / Frames);
            report.Number(name + "_frame_bytes_per_frame", (double)bytes.Frame / Frames);
            report.Number(name + "_cells_made", _made - made);
            report.Number(name + "_frames_laid_out_again", extraPasses);
            report.Number(name + "_frames_making_nothing", quiet);
            report.Number(name + "_bytes_of_frames_making_nothing", quietBytes);
            _ = _scroll.SetOffset(Vector2.Zero);
            Frame();
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // One frame: the position 3 px further along the axis, over 540 px and back; the materialization with its layout passes and
        // the batch after them, as RunFrame runs them; and the frame.
        private StageBytes Step(bool across, out double input, out double layout, out double draw)
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            int t = _step++ % 360;
            float at = (t < 180 ? t : 360 - t) * 3;
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            _ = _scroll.SetOffset(across ? new Vector2(at, 0) : new Vector2(0, at));
            long t1 = Stopwatch.GetTimestamp();
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            _ = _tree.Materialize(0);
            LayoutEngine.RunLayoutPass(_tree);
            for (int round = 1; round <= 32 && _tree.Materialize(round); round++)
            {
                LayoutEngine.RunLayoutPass(_tree);
            }

            _tree.TellWatchersAfterLayout();
            int requests = _tree.MainWindow.LayoutRequestsMade;
            _tree.PublishLayoutValues();
            bool again = _tree.MainWindow.LayoutRequestsMade != requests;
            long t2 = Stopwatch.GetTimestamp();
            long b2 = GC.GetAllocatedBytesForCurrentThread();
            _frames.RunFrame();
            long t3 = Stopwatch.GetTimestamp();
            long b3 = GC.GetAllocatedBytesForCurrentThread();
            input = Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds;
            layout = Stopwatch.GetElapsedTime(t1, t2).TotalMicroseconds;
            draw = Stopwatch.GetElapsedTime(t2, t3).TotalMicroseconds;
            return new StageBytes(b1 - b0, b2 - b1, b3 - b2, again);
        }

        private void Frame()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _frames.RunFrame();
        }
    }

    // The bytes each stage of a frame allocated: the input, the materialization with its layout passes, and the rest of the frame;
    // and whether the batch after the layout asked for another layout (a value it wrote changed the tree).
    private readonly record struct StageBytes(long Input, long Layout, long Frame, bool LaidOutAgain);

    // The scene's clock, which moves only when told.
    private sealed class SceneTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan time) => _ticks += time.Ticks;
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
