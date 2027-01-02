using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The frames of a data grid without groups over the rows and the columns of datagrid-groups (row DG1e, design §13.1, "行のグループの形"):
// 100,000 rows of two columns in a window of 800 x 600 with text and no GPU, en. The median microseconds of a frame that changes
// nothing, of a frame that scrolls the rows by 40 px (two rows come into view), and of a frame that jumps a page of 600 px (a page of
// rows comes into view), with the bytes each allocates on the thread; the figures the toggle of a grid with groups is compared with.
// The same frames again over a list signal of the rows, as the grid with groups makes its lines from one.
internal static class DataGridScrollCost
{
    private const int Rows = 100_000;
    private const int Width = 800;
    private const int Height = 600;

    public static bool ByGroup { get; set; }

    public static int ByGroupRun()
    {
        ByGroup = true;
        return Run();
    }

    public static int ByGroupVariant(int variant)
    {
        ByGroup = true;
        return Variant(variant);
    }

    public static int PagesVariant(int variant)
    {
        XylemUI.Primitives.MeasureVariant.Value = variant;
        return Pages(3_000);
    }

    public static int Variant(int variant)
    {
        XylemUI.Primitives.MeasureVariant.Value = variant;
        return Run();
    }

    public static int Pages(int count, bool spliced = true)
    {
        UiThread.Initialize();
        using var scene = new PlainScene(spliced);
        scene.Pages(200);
        MeasureBytes.On = true;
        long all = GC.GetAllocatedBytesForCurrentThread();
        scene.Pages(count);
        all = GC.GetAllocatedBytesForCurrentThread() - all;
        MeasureBytes.On = false;
        Console.WriteLine($"page {all / (double)count:F1}");
        string[] names = ["materialize", "virtual make", "list MakeRow", "MakeLook", "cells", "name row", "MakeLine row", "headers"];
        for (int i = 0; i < names.Length; i++)
        {
            Console.WriteLine($"{names[i]} {MeasureBytes.Slots[i] / (double)count:F1} B/page, {MeasureBytes.Counts[i] / (double)count:F2} calls/page");
        }
        return 0;
    }

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("datagrid-scroll");
        Frames(report, string.Empty, spliced: false);
        Frames(report, "list_signal_", spliced: true);
        return 0;
    }

    private static void Frames(Report report, string prefix, bool spliced)
    {
        using var scene = new PlainScene(spliced);
        (double idle, double idleBytes) = scene.Frames(31, 0);
        (double scroll, double scrollBytes) = scene.Frames(31, 40);
        (double page, double pageBytes) = scene.Frames(31, Height);
        report.Number(prefix + "idle_frame_us_p50", idle);
        report.Number(prefix + "idle_frame_bytes", idleBytes);
        report.Number(prefix + "scroll_frame_us_p50", scroll);
        report.Number(prefix + "scroll_frame_bytes", scrollBytes);
        report.Number(prefix + "page_frame_us_p50", page);
        report.Number(prefix + "page_frame_bytes", pageBytes);
    }

    private sealed class PlainScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly SceneTime _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly ScrollState _scroll;

        public PlainScene(bool spliced)
        {
            var rows = new (int Key, int Group)[Rows];
            for (int i = 0; i < Rows; i++)
            {
                rows[i] = (i, (int)((i * 2654435761u) % 10u));
            }

            // Measuring only: the rows in the order of the grouped grid's lines (by group, then as they come), for the same text.
            if (ByGroup)
            {
                rows = [.. rows.OrderBy(static r => r.Group).ThenBy(static r => r.Key)];
            }

            IDataGridColumn<(int Key, int Group), int>[] columns =
            [
                new DataGridColumn<(int Key, int Group), int, int>(
                    0,
                    () => Elements.Text("Key").Height(24),
                    static r => r.Key,
                    Signal.Create(ColumnWidth.Fixed(150))
                ),
                new DataGridColumn<(int Key, int Group), int, int>(
                    1,
                    () => Elements.Text("Group").Height(24),
                    static r => r.Group,
                    Signal.Create(ColumnWidth.Fixed(150))
                ),
            ];
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            _frames.Resize(new Size(Width, Height), 1);
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    var options = new DataGridOptions<(int Key, int Group), int, int> { Cell = static cell => Elements.Row(cell.Content).Height(20) };
                    var shown = Signal.Create<IReadOnlyList<IDataGridColumn<(int Key, int Group), int>>>(columns);
                    Element Grid() =>
                        (
                            spliced
                                ? Primitive.DataGrid(
                                    Signal.CreateList<(int Key, int Group), int>(rows, static row => row.Key),
                                    shown,
                                    new SelectionModel<int>(SelectionMode.Single),
                                    options
                                )
                                : Primitive.DataGrid(
                                    Signal.Create<IReadOnlyList<(int Key, int Group)>>(rows),
                                    static row => row.Key,
                                    shown,
                                    new SelectionModel<int>(SelectionMode.Single),
                                    options
                                )
                        )
                            .Width(Width)
                            .Height(Height);
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Grid).Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            _frames.RunFrame();
            _frames.RunFrame();
            _scroll = ScrollOf(root) ?? throw new InvalidOperationException("The data grid's rows do not scroll.");
        }

        // The median microseconds of a frame after the rows scroll down by a step (none for 0), and the bytes a frame allocates on the
        // thread; two frames of the step first warm the code. The scroll goes back to the top after.
        // Many page jumps inside the rows, for an allocation profile.
        public void Pages(int count)
        {
            for (int i = 0; i < count; i++)
            {
                _ = _scroll.SetOffset(new Vector2(0, ((i % 3000) + 1) * Height));
                _time.Advance(TimeSpan.FromMilliseconds(16));
                _frames.RunFrame();
            }
        }

        public (double Micros, double Bytes) Frames(int samples, float step)
        {
            var times = new double[samples];
            long bytes = 0;
            for (int i = -2; i < samples; i++)
            {
                _ = _scroll.SetOffset(new Vector2(0, (i + 3) * step));
                _time.Advance(TimeSpan.FromMilliseconds(16));
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                if (i >= 0)
                {
                    times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                    bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                }
            }

            _ = _scroll.SetOffset(Vector2.Zero);
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _frames.RunFrame();
            Array.Sort(times);
            return (times[samples / 2], (double)bytes / samples);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // The first node under the root, depth first, that scrolls: the grid's rows.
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
