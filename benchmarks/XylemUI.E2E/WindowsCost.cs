using System.Diagnostics;
using System.Runtime.CompilerServices;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// Throwaway: 1,000 rows of 10 boxes, plain or with a scroll container with a scroll state in each of 200 of them.
internal static class WindowsCost
{
    private const int Rows = 1_000;
    private const int Warmup = 30;
    private const int Samples = 301;

    // Which scenes run, in turn ("plain,states"), and by how many bytes the large arrays made after the filler move.
    public static int Run(string order = "plain,states", int shift = 0)
    {
        UiThread.Initialize();
        using var report = new Report("windows-arena");
#pragma warning disable CS0162 // Unreachable code: the count is set for each build.
        report.Number("pads", CodePads.Count);
        if (CodePads.Count > 0)
        {
            report.Number("pad1", CodePads.Pad1(1, 2));
        }

        if (CodePads.Count > 1)
        {
            report.Number("pad2", CodePads.Pad2(3, 4));
        }

        if (CodePads.Count > 2)
        {
            report.Number("pad3", CodePads.Pad3(5, 6));
        }
#pragma warning restore CS0162
        byte[] filler = GC.AllocateUninitializedArray<byte>(100_000 + shift);
        foreach (string name in order.Split(','))
        {
            bool states = name == "states";
            var scene = new Scene(states);
            var write = new double[Samples];
            var repaint = new double[Samples];
            var relayout = new double[Samples];
            long bytes = 0;
            for (int i = -Warmup; i < Samples; i++)
            {
                long b = GC.GetAllocatedBytesForCurrentThread();
                long t0 = Stopwatch.GetTimestamp();
                scene.Paint(i);
                long t1 = Stopwatch.GetTimestamp();
                scene.Scheduler.Run();
                long t2 = Stopwatch.GetTimestamp();
                scene.Relayout(i);
                scene.Scheduler.Run();
                long t3 = Stopwatch.GetTimestamp();
                b = GC.GetAllocatedBytesForCurrentThread() - b;
                if (i >= 0)
                {
                    write[i] = Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds;
                    repaint[i] = Stopwatch.GetElapsedTime(t1, t2).TotalMicroseconds;
                    relayout[i] = Stopwatch.GetElapsedTime(t2, t3).TotalMicroseconds;
                    bytes += b;
                }
            }

            report.Number($"write_us_{name}", Median(write));
            report.Number($"repaint_us_{name}", Median(repaint));
            report.Number($"relayout_us_{name}", Median(relayout));
            report.Number($"bytes_{name}", (double)bytes / Samples);
            report.Number($"node_mod4096_{name}", scene.NodePlace);
        }

        GC.KeepAlive(filler);
        return 0;
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    private sealed class Scene
    {
        private readonly UiTree _tree = new();
        private readonly WindowFrames _frames;
        private readonly NodeHandle[] _marks = new NodeHandle[Rows];

        public Scene(bool states)
        {
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), new GlyphAtlas(new NoGlyphs()), Scheduler, default);
            UiWindow.Current = _tree.MainWindow;
            _ = Scope.Create(() =>
            {
                Element list = Column();
                for (int r = 0; r < Rows; r++)
                {
                    Element row = Row();
                    for (int c = 0; c < 9; c++)
                    {
                        Element cell = Box().Width(20).Height(20);
                        if (states && c == 0 && r % 5 == 0)
                        {
                            cell = cell.Overflow(Overflow.Visible, Overflow.Scroll);
                            _ = _tree.ScrollStateFor(cell.Node);
                        }

                        _tree.AppendChild(row.Node, cell.Node);
                        if (c == 8)
                        {
                            _marks[r] = cell.Node;
                        }
                    }

                    _tree.AppendChild(list.Node, row.Node);
                }

                _tree.AppendChild(root, list.Node);
            });
            UiWindow.Current = null;
            _frames.Resize(new Size(400, 600), 1);
        }

        public Scheduler Scheduler { get; } = new();

        // Where the first row's marked node lies in its page of memory.
        public long NodePlace => Unsafe.ByteOffset(ref Unsafe.NullRef<UiNode>(), ref _tree.Nodes.GetRef(_marks[0])) & 4095;

        public void Paint(int i)
        {
            Paint paint = Color.FromRgb((i & 1) == 0 ? 0x112233u : 0x445566u);
            foreach (NodeHandle mark in _marks)
            {
                _tree.SetBackground(mark, paint);
            }
        }

        public void Relayout(int i)
        {
            float width = (i & 1) == 0 ? 20 : 24;
            foreach (NodeHandle mark in _marks)
            {
                _tree.SetStyle(mark, _tree.Nodes.GetRef(mark).Layout.Style with { Width = Length.Px(width) });
            }
        }
    }

    private sealed class Scheduler : IFrameScheduler
    {
        private Action? _callback;

        public void RequestFrame(Action callback) => _callback = callback;

        public void CancelFrame() => _callback = null;

        public void Run()
        {
            Action? callback = _callback;
            _callback = null;
            (callback ?? throw new InvalidOperationException("No frame was asked for.")).Invoke();
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("No glyph is drawn.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) => throw new InvalidOperationException("No glyph is drawn.");
    }
}
