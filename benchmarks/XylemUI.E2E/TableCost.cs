using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of the Primitives table (row B4, design §13.1, "Table", "Measures" 7 and 8): 100,000 rows 20 high and 100 columns under
// a header row 24 high, in a window of 400 x 600 with text and no GPU. Four scenes, one after the other:
// - table: Primitive.Table, whose columns are virtualized, with 100 columns 100 wide. The app sets the position 3 px a frame across
//   (0 to 540 and back, so that the range of columns moves every 33 frames or so) and then down (0 to 540 and back, so that the list
//   makes rows and drops them).
// - all: the same rows and the same scrolls, with every column's cell made: rows of VirtualFor, each a row of 100 boxes 100 wide made
//   with For, and a header row of the same, which follows the box across. It is the form the table's virtualized columns are compared
//   with ("Measures" 7).
// - grow: the table with column 0 at 100 px and the other 99 columns sharing the rest by equal weights (ColumnResizeMode.Grow); the
//   mouse presses column 0's edge in the header and moves 3 px right and back each frame, so that the 99 shares are divided again.
// - redistribute: the table of ColumnResizeMode.Redistribute, with column 0 at a weight of 25 and the other 99 at 1; the same drag
//   takes the width from the columns after column 0 and gives it back.
// In the drags every column is in the range, so no frame makes a cell. A frame is timed in three stages: the input (the position's
// write, or the pointer's move), the materialization with its layout passes and the batch after them, and the rest of the frame (the
// draw stage); with the median and the largest of each over the samples. A drag's frame lays out in RunFrame, which builds the
// display lists only after a layout of its own or a paint update, and a width's change makes no paint update: its layout stage is
// 0, and its frame stage holds the layout and the draw. Then over 1,000 such frames: the bytes each stage
// allocates, the cells made, the frames whose batch after the layout asked for another layout, and the frames that made no cell with
// the bytes they allocated (0 is the threshold: making cells allocates).
// With "datagrid-edit" (RunGrid), the scene is Primitive.DataGrid over the same rows and columns, scrolled across and down, in four
// forms: read-only columns (TableColumn) and editable ones (DataGridColumn with a commit function, TableCost.Editable.cs), each with a
// cell look around the content and with none; a cell of an editable column with no look is held in one box more, which an editor
// replaces (Issue #1822).
// With "table-fluent" (RunFluent), the scene is Fluent.Table in the light theme with the same rows, columns, and scrolls: the rows'
// and the cells' looks, with the lines a table leaves out where they meet its frame (Issue #1751), whose cost the scene times.
internal static partial class TableCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Rows = 100_000;
    private const int Columns = 100;
    private const float Width = 400;
    private const float Height = 600;
    private const float HeaderHeight = 24;

    private enum Form
    {
        Table,
        All,
        Grow,
        Redistribute,
        Grid,
        GridBare,
        GridEdit,
        GridEditBare,
        Fluent,
    }

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("table");
        report.Number("rows", Rows);
        report.Number("columns", Columns);
        using (var scene = new TableScene(Form.Table))
        {
            scene.Write(report, "table_across", Motion.Across);
            scene.Write(report, "table_down", Motion.Down);
        }

        using (var scene = new TableScene(Form.All))
        {
            scene.Write(report, "all_across", Motion.Across);
            scene.Write(report, "all_down", Motion.Down);
        }

        using (var scene = new TableScene(Form.Grow))
        {
            scene.Write(report, "drag_grow", Motion.Drag);
        }

        using (var scene = new TableScene(Form.Redistribute))
        {
            scene.Write(report, "drag_redistribute", Motion.Drag);
        }

        return 0;
    }

    // The data grid's four forms, the editable ones when the build has them (TableCost.Editable.cs).
    public static int RunGrid()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("datagrid-edit");
        report.Number("rows", Rows);
        report.Number("columns", Columns);
        foreach ((Form form, string name) in new[] { (Form.Grid, "readonly"), (Form.GridBare, "readonly_bare") })
        {
            using var scene = new TableScene(form);
            scene.Write(report, name + "_across", Motion.Across, GridWarm, GridSamples, GridFrames);
            scene.Write(report, name + "_down", Motion.Down, GridWarm, GridSamples, GridFrames);
        }

        WriteEditable(report);
        return 0;
    }

    static partial void WriteEditable(Report report);

    // The data grid's frames per motion, fewer than the table's so that one process takes 10 to 20 s: the warm-up, the timed samples
    // whose median is the p50, and the frames counted for the bytes and the cells made.
    private const int GridWarm = 60;
    private const int GridSamples = 61;
    private const int GridFrames = 200;

    // The text of a grid's cell: one of 100 texts made once, so that a cell's text allocates nothing.
    private static readonly string[] Texts = [.. Enumerable.Range(0, 100).Select(static i => "c" + i)];

    private static string TextOf(int row, int column) => Texts[(row + column) % Texts.Length];

    // Fluent.Table over the same rows and columns, scrolled across and down.
    public static int RunFluent()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("table-fluent");
        report.Number("rows", Rows);
        report.Number("columns", Columns);
        using var scene = new TableScene(Form.Fluent);
        scene.Write(report, "fluent_across", Motion.Across);
        scene.Write(report, "fluent_down", Motion.Down);
        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private enum Motion
    {
        Across,
        Down,
        Drag,
    }

    private sealed partial class TableScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly SceneTime _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly ScrollState _scroll;
        private readonly float _edge;
        private int _step;
        private int _made;
        private bool _pressed;

        public TableScene(Form form)
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            _input.SetActive(true);

            // The window's size first, as a window lays its root out before the app's function mounts.
            _frames.Resize(new Size(Width, Height), 1);
            IReadOnlySignal<IReadOnlyList<int>> rows = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, Rows)]);
            NodeHandle body = default;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element Body()
                    {
                        if (form == Form.All)
                        {
                            (Element all, body) = AllColumns(rows);
                            return all;
                        }

                        if (form is Form.Grid or Form.GridBare or Form.GridEdit or Form.GridEditBare)
                        {
                            Element grid = form is Form.Grid or Form.GridBare ? Grid(form, rows) : default;
                            MakeEditable(form, rows, ref grid);
                            body = _tree.Nodes.GetRef(_tree.Nodes.GetRef(grid.Node).FirstChild).NextSibling;
                            return grid;
                        }

                        if (form == Form.Fluent)
                        {
                            Element frame = FluentTable(rows);
                            NodeHandle inner = _tree.Nodes.GetRef(frame.Node).FirstChild;
                            body = _tree.Nodes.GetRef(_tree.Nodes.GetRef(inner).FirstChild).NextSibling;
                            return frame;
                        }

                        Element table = Table(form, rows);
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

            // Column 0's right edge, where the grip of its header is: 100 px, or 25 of 124 weights of the 400 px.
            _edge = form == Form.Redistribute ? Width * 25 / 124 : 100;
            Frame();
        }

        // Times the stages over the samples, then counts the bytes, the cells made, and the layouts asked again of the frames (1,000 by
        // default).
        public void Write(Report report, string name, Motion motion, int warm = 400, int samples = Samples, int frames = Frames)
        {
            _step = 0;
            if (motion == Motion.Drag)
            {
                Pointer(PointerInputKind.Down, PointerButton.Left, PointerButtons.Left, _edge - 2);
                _pressed = true;
                Frame();
            }

            for (int i = 0; i < warm; i++)
            {
                _ = Step(motion, out _, out _, out _);
            }

            var input = new double[samples];
            var layout = new double[samples];
            var draw = new double[samples];
            for (int i = 0; i < samples; i++)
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
            for (int i = 0; i < frames; i++)
            {
                int before = _made;
                StageBytes step = Step(motion, out _, out _, out _);
                bytes = new StageBytes(bytes.Input + step.Input, bytes.Layout + step.Layout, bytes.Frame + step.Frame, false);
                extraPasses += step.LaidOutAgain ? 1 : 0;
                if (_made == before)
                {
                    quiet++;
                    quietBytes += step.Input + step.Layout + step.Frame;
                }
            }

            report.Number(name + "_input_bytes_per_frame", (double)bytes.Input / frames);
            report.Number(name + "_layout_bytes_per_frame", (double)bytes.Layout / frames);
            report.Number(name + "_frame_bytes_per_frame", (double)bytes.Frame / frames);
            report.Number(name + "_cells_made", _made - made);
            report.Number(name + "_frames_laid_out_again", extraPasses);
            report.Number(name + "_frames_making_nothing", quiet);
            report.Number(name + "_bytes_of_frames_making_nothing", quietBytes);
            if (_pressed)
            {
                Pointer(PointerInputKind.Up, PointerButton.Left, PointerButtons.None, _edge - 2);
                _pressed = false;
            }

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

        partial void MakeEditable(Form form, IReadOnlySignal<IReadOnlyList<int>> rows, ref Element grid);

        // A grid's cell text, counted as a cell made.
        private string Made(int row, int column)
        {
            _made++;
            return TextOf(row, column);
        }

        // The data grid of read-only columns: 100 columns 100 wide whose cells are texts, with a look around each cell or none.
        private Element Grid(Form form, IReadOnlySignal<IReadOnlyList<int>> rows)
        {
            var columns = new TableColumn<int, int>[Columns];
            for (int i = 0; i < Columns; i++)
            {
                int column = i;
                columns[i] = new TableColumn<int, int>(
                    column,
                    () => Box().Height(HeaderHeight),
                    item => Elements.Text(() => Made(item.Get(), column)),
                    Signal.Create(ColumnWidth.Fixed(100))
                );
            }

            return Primitive
                .DataGrid(
                    rows,
                    static i => i,
                    Signal.Create<IReadOnlyList<TableColumn<int, int>>>(columns),
                    new SelectionModel<int>(SelectionMode.Single),
                    GridOptions(form == Form.Grid)
                )
                .Width(Width)
                .Height(Height);
        }

        // A grid's options: with a look, each cell's content in a row 20 high.
        private static DataGridOptions<int, int, int> GridOptions(bool look) =>
            new() { Cell = look ? static cell => Row(cell.Content).Height(20) : null };

        // The table of the form: 100 columns 100 wide, or the shares of a drag.
        private Element Table(Form form, IReadOnlySignal<IReadOnlyList<int>> rows)
        {
            var columns = new TableColumn<int, int>[Columns];
            for (int i = 0; i < Columns; i++)
            {
                int column = i;
                ColumnWidth width = form switch
                {
                    Form.Table => ColumnWidth.Fixed(100),
                    Form.Grow => column == 0 ? ColumnWidth.Fixed(100) : ColumnWidth.Ratio(1),
                    _ => ColumnWidth.Ratio(column == 0 ? 25 : 1),
                };
                columns[i] = new TableColumn<int, int>(
                    column,
                    () => Box().Height(HeaderHeight),
                    item => Cell(item.Get(), column).Height(20),
                    Signal.Create(width)
                );
            }

            var options = new TableOptions<int, int, int>
            {
                ResizeMode = form == Form.Redistribute ? ColumnResizeMode.Redistribute : ColumnResizeMode.Grow,
            };
            return Primitive
                .Table(
                    rows,
                    static i => i,
                    Signal.Create<IReadOnlyList<TableColumn<int, int>>>(columns),
                    new SelectionModel<int>(SelectionMode.Single),
                    options
                )
                .Width(Width)
                .Height(Height);
        }

        // The Fluent table in the light theme: 100 columns 100 wide, its frame holding the table.
        private Element FluentTable(IReadOnlySignal<IReadOnlyList<int>> rows)
        {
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

            var theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
            return FluentTheme.Current.Provide(theme, () =>
                Fluent
                    .Table(
                        rows,
                        static i => i,
                        Signal.Create<IReadOnlyList<TableColumn<int, int>>>(columns),
                        new SelectionModel<int>(SelectionMode.Single)
                    )
                    .Width(Width)
                    .Height(Height)
            );
        }

        // Every column's cell made: rows of VirtualFor, each a row of 100 boxes made with For, under a header row of the same that
        // follows the box across, as the table's header does.
        private (Element Table, NodeHandle Body) AllColumns(IReadOnlySignal<IReadOnlyList<int>> rows)
        {
            IReadOnlySignal<IReadOnlyList<int>> columns = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, Columns)]);
            var state = new VirtualListState();
            Element MakeRow(IReadOnlySignal<int> item)
            {
                int row = item.Get();
                return Row().Height(20).For(columns, static c => c, column => Cell(row, column.Get()).Width(100).MinWidth(100));
            }

            Element header = Row().Height(HeaderHeight).For(columns, static c => c, column => Cell(-1, column.Get()).Width(100).MinWidth(100));
            Element list = Box()
                .Width(Width)
                .Height(Height - HeaderHeight)
                .Overflow(Overflow.Scroll, Overflow.Scroll)
                .VirtualFor(rows, static i => i, MakeRow, state, new VirtualOptions { Axis = ScrollAxis.Vertical });
            NodeHandle headerNode = header.Node;
            _ = Effect.Create(() => _tree.SetTransform(headerNode, Matrix3x2.CreateTranslation(-state.Scroll.Offset.Get().X, 0)));
            return (Column(Box(header).Overflow(Overflow.Clip, Overflow.Visible), list), list.Node);
        }
#pragma warning restore XYLEM110

        // One frame: the position 3 px further along the axis, over 540 px and back, or the pointer 3 px right of column 0's edge
        // and back; the materialization with its layout passes and the batch after them, as RunFrame runs them; and the frame.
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
                    Pointer(PointerInputKind.Move, PointerButton.None, PointerButtons.Left, _edge - 2 + ((t & 1) == 0 ? 3 : 0));
                    break;
            }

            long t1 = Stopwatch.GetTimestamp();
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            bool again = false;
            if (motion != Motion.Drag)
            {
                _ = _tree.Materialize(0);
                LayoutEngine.RunLayoutPass(_tree);
                for (int round = 1; round <= 32 && _tree.Materialize(round); round++)
                {
                    LayoutEngine.RunLayoutPass(_tree);
                }

                _tree.TellWatchersAfterLayout();
                int requests = _tree.MainWindow.LayoutRequestsMade;
                _tree.PublishLayoutValues();
                again = _tree.MainWindow.LayoutRequestsMade != requests;
            }

            long t2 = Stopwatch.GetTimestamp();
            long b2 = GC.GetAllocatedBytesForCurrentThread();
            _frames.RunFrame();
            again |= motion == Motion.Drag && _frames.LayoutPasses > 1;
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

        // The mouse in the header's middle, at x.
        private void Pointer(PointerInputKind kind, PointerButton button, PointerButtons buttons, float x) =>
            _input.Handle(
                new PointerInput(
                    kind,
                    (int)x,
                    (int)(HeaderHeight / 2),
                    button,
                    buttons,
                    KeyModifiers.None,
                    kind == PointerInputKind.Down ? 1 : 0,
                    TimeSpan.Zero,
                    PointerType.Mouse
                )
            );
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
