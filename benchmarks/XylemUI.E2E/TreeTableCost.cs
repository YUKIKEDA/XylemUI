using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of the Primitives tree with columns (row B4, design §13.1, "The tree with columns"): 100 roots with 1,000 children each,
// every root open (100,100 rows 20 high), and 100 columns 100 wide under a header row 24 high, in a window of 400 x 600 with text and
// no GPU. Column 0 holds the expander: an indent and a disclosure before the column's cell. Three motions, one after the other:
// - across: the app sets the position 3 px a frame across (0 to 540 and back), so that the range of columns moves every 33 frames or
//   so, as the table's scene does (TableCost.cs).
// - down: the same down, so that the list makes rows and drops them.
// - toggle: the app closes and opens root 0 each frame by writing one of two sets made before, so that the 1,000 rows under it leave
//   and come back and the rows on the screen are made again.
// A frame is timed in three stages, as the table's: the input (the position's or the set's write), the materialization with its
// layout passes and the batch after them, and the rest of the frame; with the median and the largest of each over the samples. Then
// over 1,000 such frames: the bytes each stage allocates, the cells made, the frames whose batch after the layout asked for another
// layout, and the frames that made no cell with the bytes they allocated (0 is the threshold: making cells allocates).
internal static class TreeTableCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Columns = 100;
    private const float Width = 400;
    private const float Height = 600;
    private const float HeaderHeight = 24;

    private enum Motion
    {
        Across,
        Down,
        Toggle,
    }

    // The roots and the children of each root; `tree-table --roots N --children M` changes them, so that the bytes of an opening
    // and a closing can be told apart into the part that follows the rows and the part that follows the open set.
    private static int Roots = 100;
    private static int Children = 1_000;

    public static int Run(int roots, int children)
    {
        (Roots, Children) = (roots, children);
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("tree-table");
        report.Number("roots", Roots);
        report.Number("children", Children);
        report.Number("rows", Roots + (Roots * Children));
        report.Number("columns", Columns);
        using var scene = new TreeTableScene();
        scene.Write(report, "across", Motion.Across);
        scene.Write(report, "down", Motion.Down);
        scene.Write(report, "toggle", Motion.Toggle);
        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class TreeTableScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly SceneTime _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly ScrollState _scroll;
        private readonly Signal<IReadOnlySet<int>> _expanded;
        private readonly IReadOnlySet<int> _allOpen;
        private readonly IReadOnlySet<int> _firstClosed;
        private int _step;
        private int _made;
        private bool _closing;

        public TreeTableScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            var input = new WindowInput(_tree, _frames, new NoPlatform());
            input.SetActive(true);

            // The window's size first, as a window lays its root out before the app's function mounts.
            _frames.Resize(new Size(Width, Height), 1);
            _allOpen = new HashSet<int>(Enumerable.Range(0, Roots));
            _firstClosed = new HashSet<int>(Enumerable.Range(1, Roots - 1));
            _expanded = Signal.Create(_allOpen);
            NodeHandle body = default;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element Body()
                    {
                        Element table = TreeTable();
                        body = _tree.Nodes.GetRef(_tree.Nodes.GetRef(table.Node).FirstChild).NextSibling;
                        return table;
                    }

                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Body).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _scroll = _tree.ScrollStateOf(body)!;
            Frame();
        }

        // Times the stages over the samples, then counts the bytes, the cells made, and the layouts asked again of 1,000 frames.
        public void Write(Report report, string name, Motion motion)
        {
            _step = 0;
            for (int i = 0; i < 400; i++)
            {
                _ = Step(motion, out _, out _, out _);
            }

            var input = new double[Samples];
            var layout = new double[Samples];
            var draw = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                _ = Step(motion, out input[i], out layout[i], out draw[i]);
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
            long closeInput = 0;
            long openInput = 0;
            for (int i = 0; i < Frames; i++)
            {
                int before = _made;
                StageBytes step = Step(motion, out _, out _, out _);
                bytes = new StageBytes(bytes.Input + step.Input, bytes.Layout + step.Layout, bytes.Frame + step.Frame, false);
                closeInput += _closing ? step.Input : 0;
                openInput += _closing ? 0 : step.Input;
                extraPasses += step.LaidOutAgain ? 1 : 0;
                if (_made == before)
                {
                    quiet++;
                    quietBytes += step.Input + step.Layout + step.Frame;
                }
            }

            report.Number(name + "_input_bytes_per_frame", (double)bytes.Input / Frames);
            if (motion == Motion.Toggle)
            {
                // Half the frames close root 0 and half open it.
                report.Number(name + "_close_input_bytes_per_frame", (double)closeInput / (Frames / 2));
                report.Number(name + "_open_input_bytes_per_frame", (double)openInput / (Frames / 2));
            }

            report.Number(name + "_layout_bytes_per_frame", (double)bytes.Layout / Frames);
            report.Number(name + "_frame_bytes_per_frame", (double)bytes.Frame / Frames);
            report.Number(name + "_cells_made", _made - made);
            report.Number(name + "_frames_laid_out_again", extraPasses);
            report.Number(name + "_frames_making_nothing", quiet);
            report.Number(name + "_bytes_of_frames_making_nothing", quietBytes);
            _expanded.Set(_allOpen);
            _ = _scroll.SetOffset(Vector2.Zero);
            Frame();
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // A cell's key is its column, and a row's its item, so one read is the cell's color (XYLEM110).
#pragma warning disable XYLEM110
        private Element Cell(int row, int column)
        {
            _made++;
            return Box().Background(new Paint(((row + column) & 1) == 0 ? Color.FromRgb(0xCC3333) : Color.FromRgb(0x33AA66)));
        }

        // The tree table: root r's children are Roots + r * Children + j, each list made before; 100 columns 100 wide; column 0's
        // expander is an indent of 12 a level and a disclosure 12 wide.
        private Element TreeTable()
        {
            var children = new IReadOnlySignal<IReadOnlyList<int>>[Roots];
            for (int r = 0; r < Roots; r++)
            {
                children[r] = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(Roots + (r * Children), Children)]);
            }

            IReadOnlySignal<IReadOnlyList<int>> none = Signal.Create<IReadOnlyList<int>>([]);
            var columns = new TableColumn<int, int>[Columns];
            for (int i = 0; i < Columns; i++)
            {
                int column = i;
                columns[i] = new TableColumn<int, int>(
                    column,
                    () => Box().Height(HeaderHeight),
                    item => Cell(item.Get(), column).Height(20),
                    Signal.Create(ColumnWidth.Fixed(100))
                );
            }

            var options = new TableOptions<int, int, int>
            {
                Expander = static look => Row(Box().Width(12 * (look.Level - 1)), Box().Width(12).Height(20).TreeDisclosure()),
            };
            return Primitive
                .TreeTable(
                    Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, Roots)]),
                    static i => i,
                    item => item < Roots ? children[item] : none,
                    static item => item < Roots,
                    _expanded,
                    Signal.Create<IReadOnlyList<TableColumn<int, int>>>(columns),
                    new SelectionModel<int>(SelectionMode.Single),
                    static item => item.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    options
                )
                .Width(Width)
                .Height(Height);
        }
#pragma warning restore XYLEM110

        // One frame: the position 3 px further along the axis, over 540 px and back, or root 0 closed or opened; the materialization
        // with its layout passes and the batch after them, as RunFrame runs them; and the frame.
        private StageBytes Step(Motion motion, out double input, out double layout, out double draw)
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            int t = _step++ % 360;
            float at = (t < 180 ? t : 360 - t) * 3;
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            switch (motion)
            {
                case Motion.Across:
                    _ = _scroll.SetOffset(new Vector2(at, 0));
                    break;
                case Motion.Down:
                    _ = _scroll.SetOffset(new Vector2(0, at));
                    break;
                default:
                    _closing = (t & 1) == 0;
                    _expanded.Set(_closing ? _firstClosed : _allOpen);
                    break;
            }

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

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
