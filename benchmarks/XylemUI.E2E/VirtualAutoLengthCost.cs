using System.Diagnostics;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of a virtualized list whose box takes its length from its rows, up to a limit (design §3.4, "フレームの中の段", Issue
// #1188's item 5a), with no window and no drawing: a column holding a box 200 wide with a MaxHeight of 300 over 10,000 rows, with
// an estimated extent of 20, and rows 20 (the estimate is right), 40 (too small), or 10 (too large) high. For each row height:
//
// - first_us: the first frame of a new scene (the materialization rounds and their layout passes), the median of 21 scenes.
// - resize_us and resize_bytes: a frame after the window's width changes by 1 and back, which lays the list out again from its
//   parent, with the bytes the frame allocates; the median of 201 frames.
// - rows: the rows the list made after the first frame; height: the box's height.
internal static class VirtualAutoLengthCost
{
    private const int Items = 10_000;
    private const int Scenes = 21;
    private const int Samples = 201;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("virtual-auto-length");
        foreach (float row in new[] { 20f, 40f, 10f })
        {
            var first = new double[Scenes];
            for (int i = -3; i < Scenes; i++)
            {
                long start = Stopwatch.GetTimestamp();
                using var scene = new ListScene(row);
                double elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                if (i >= 0)
                {
                    first[i] = elapsed;
                }
            }

            using var steady = new ListScene(row);
            var resize = new double[Samples];
            var bytes = new long[Samples];
            for (int i = -5; i < Samples; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                steady.Resize(i % 2 == 0 ? 401 : 400);
                double elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                if (i >= 0)
                {
                    resize[i] = elapsed;
                    bytes[i] = allocated;
                }
            }

            string name = row.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            report.Number($"first_us_p50_{name}", Median(first));
            report.Number($"resize_us_p50_{name}", Median(resize));
            report.Number($"resize_bytes_p50_{name}", Median(bytes));
            report.Number($"rows_{name}", steady.Rows);
            report.Number($"height_{name}", steady.Height);
        }

        return 0;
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

    // The column and the list in a window of 400 × 600, laid out by its first frame.
    private sealed class ListScene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly UiTree _tree = new();
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private NodeHandle _box;

        public ListScene(float row)
        {
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>(Enumerable.Range(0, Items).ToArray());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element box = Box()
                        .Width(200)
                        .MaxHeight(300)
                        .Overflow(Overflow.Visible, Overflow.Scroll)
                        .VirtualFor(
                            items,
                            static i => i,
                            _ => Box().Height(row),
                            new VirtualListState(),
                            new VirtualOptions { EstimatedExtent = 20 }
                        );
                    _box = box.Node;
                    _tree.AppendChild(root, Column(box).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(400, 600), 1);
        }

        public int Rows
        {
            get
            {
                int count = 0;
                for (NodeHandle child = _tree.Nodes.GetRef(_box).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
                {
                    count++;
                }

                return count;
            }
        }

        public float Height => _tree.GetRect(_box).Height;

        public void Resize(float width) => _frames.Resize(new Size(width, 600), 1);

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
        }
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

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("No glyph is drawn.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) => throw new InvalidOperationException("No glyph is drawn.");
    }
}
