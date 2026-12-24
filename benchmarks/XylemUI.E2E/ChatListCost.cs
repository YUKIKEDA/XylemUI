using System.Diagnostics;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of a list that keeps to its end (design §3.4, "下にそろえる一覧", row CT1a), with no window and no drawing: a box of
// 400 x 600 over 10,000 and 100,000 rows, 40 high as estimated, with BottomAligned and FollowEnd ("follow"), and beside it the same
// list with neither, scrolled to its end once ("plain").
//
// - first_us: the first frame of a new scene, the median of 21 scenes.
// - add_us and add_bytes: an item added at the end, and the frame after it, which moves "follow" to the new end.
// - grow_us and grow_bytes: the last row grown by a line of 20, and the frame after it, with both lists at their end before; the
//   last row is new for each list and ends 4,460 high.
//
// The last two are the medians of 201 samples, after 20 that are not counted.
internal static class ChatListCost
{
    private const int Scenes = 21;
    private const int Warmup = 20;
    private const int Samples = 201;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("chatlist");
        foreach ((int items, bool follow) in new[] { (10_000, true), (10_000, false), (100_000, true), (100_000, false) })
        {
            string name = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{(follow ? "follow" : "plain")}_{items}");
            var first = new double[Scenes];
            for (int i = -3; i < Scenes; i++)
            {
                long start = Stopwatch.GetTimestamp();
                using var scene = new ListScene(items, follow);
                double elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                if (i >= 0)
                {
                    first[i] = elapsed;
                }
            }

            report.Number($"first_us_p50_{name}", Median(first));
            using var steady = new ListScene(items, follow);
            steady.ToEnd();
            Measure(report, "add", name, steady.Add);
            steady.ToEnd();
            Measure(report, "grow", name, steady.Grow);
        }

        return 0;
    }

    private static void Measure(Report report, string step, string name, Action run)
    {
        var times = new double[Samples];
        var bytes = new long[Samples];
        for (int i = -Warmup; i < Samples; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            run();
            double elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            if (i >= 0)
            {
                times[i] = elapsed;
                bytes[i] = allocated;
            }
        }

        report.Number($"{step}_us_p50_{name}", Median(times));
        report.Number($"{step}_bytes_p50_{name}", Median(bytes));
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    private static long Median(long[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    private sealed class ListScene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly UiTree _tree = new();
        private readonly Scheduler _scheduler = new();
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly VirtualListState _state = new();
        private readonly ListSignal<int, int> _items;
        private readonly Signal<float> _lastHeight = Signal.Create(40f);
        private int _next;

        public ListScene(int count, bool follow)
        {
            _next = count;
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default);
            _items = Signal.CreateList<int, int>(Enumerable.Range(0, count).ToArray(), static i => i);
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                    _tree.AppendChild(
                        root,
                        Box()
                            .Width(400)
                            .Height(600)
                            .Overflow(Overflow.Visible, Overflow.Scroll)
                            .VirtualFor(
                                _items,
                                Row,
                                _state,
                                new VirtualOptions
                                {
                                    EstimatedExtent = 40,
                                    BottomAligned = follow,
                                    FollowEnd = follow,
                                }
                            )
                            .Node
                    )
                );
            }
            finally
            {
                UiTree.Current = null;
            }

            _frames.Resize(new Size(400, 600), 1);
        }

        public void Add()
        {
            _items.Add(_next++);
            _scheduler.Run();
        }

        // Grows the row that is the last one now; only it reads the height.
        public void Grow()
        {
            _lastHeight.Set(_lastHeight.Peek() + 20);
            _scheduler.Run();
        }

        public void ToEnd()
        {
            _state.ScrollToEnd();
            _scheduler.Run();
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
        }

        private Element Row(IReadOnlySignal<int> item)
        {
            Element row = Box();
            _ = Effect.Create(() => row.Height(item.Get() == _next - 1 ? _lastHeight.Get() : 40));
            return row;
        }
    }

    // Runs the frame asked for when the scene says.
    private sealed class Scheduler : IFrameScheduler
    {
        private Action? _callback;

        public void RequestFrame(Action callback) => _callback = callback;

        public void CancelFrame() => _callback = null;

        public void Run()
        {
            Action? callback = _callback;
            _callback = null;
            callback?.Invoke();
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public void Present() { }
    }

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("No glyph is drawn.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) => throw new InvalidOperationException("No glyph is drawn.");
    }
}
