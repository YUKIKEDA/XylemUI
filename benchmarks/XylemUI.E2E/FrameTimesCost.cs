using System.Diagnostics;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// What the developer tools' times add to an app (row DT2, design §12.6), with no GPU, in a window of 400 x 300 over a column of boxes,
// of which one changes its color, or its width, each frame. Publish it with -p:XylemUIDevToolsSupport=true: without the switch the
// code that writes the times is not in the binary, and every difference is that of nothing.
//
// The frame: batches of 50 frames without and with the log, in turn, in the same process. The entry: batches of 100,000 empty runs of
// the app's code without and with it. The details: frames of 10,000 boxes without and with the times of the nodes, in turn.
internal static class FrameTimesCost
{
    private const int Batches = 201;
    private const int FramesPerBatch = 50;
    private const int Entries = 100_000;
    private const int DetailedFrames = 31;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("frame-times");
        report.Number("supported", DevToolsSupport.IsSupported ? 1 : 0);
        foreach (bool layout in new[] { false, true })
        {
            using var scene = new TimesScene(100, layout);
            string name = layout ? "layout" : "paint";
            (double off, double on, long bytes) = scene.Compare(Batches, FramesPerBatch, scene.SetLog);
            report.Number($"frame_us_p50_{name}_off", off);
            report.Number($"frame_us_p50_{name}_on", on);
            report.Number($"frame_bytes_{name}_on", (double)bytes / (Batches * FramesPerBatch));
        }

        (double without, double with, long entryBytes) = CompareEntries();
        report.Number("entry_ns_p50_off", without);
        report.Number("entry_ns_p50_on", with);
        report.Number("entry_bytes_on", (double)entryBytes / (Batches * (double)Entries));

        foreach (bool layout in new[] { false, true })
        {
            using var scene = new TimesScene(10_000, layout);
            string name = layout ? "layout" : "paint";
            scene.SetLog(true);
            (double off, double on, _) = scene.Compare(DetailedFrames, 1, scene.SetDetails);
            report.Number($"frame_us_p50_10000_{name}", off);
            report.Number($"frame_us_p50_10000_{name}_details", on);
        }

        return 0;
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    private static (double Off, double On, long Bytes) CompareEntries()
    {
        double[][] times = [new double[Batches], new double[Batches]];
        var work = new UiWork();
        long bytes = 0;
        for (int batch = -5; batch < Batches; batch++)
        {
            for (int side = 0; side < 2; side++)
            {
                UiWork.Current = side == 1 ? work : null;
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < Entries; i++)
                {
                    if (UiWork.Begin(WorkKind.Window))
                    {
                        UiWork.End();
                    }
                }

                TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
                if (batch >= 0)
                {
                    times[side][batch] = elapsed.TotalNanoseconds / Entries;
                    bytes += side == 1 ? GC.GetAllocatedBytesForCurrentThread() - before : 0;
                }
            }
        }

        UiWork.Current = null;
        return (Median(times[0]), Median(times[1]), bytes);
    }

    private sealed class TimesScene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly UiTree _tree = new();
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly Signal<int> _step = Signal.Create(0);
        private readonly FrameLog _log;

        public TimesScene(int boxes, bool layout)
        {
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _log = new FrameLog(_frames, new UiWork());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    var items = new Element[boxes];
                    for (int i = 0; i < boxes; i++)
                    {
                        items[i] = Box().Height(0.02f).Width(100).Background(new Paint(Color.FromRgb(0x808080)));
                    }

                    Element first = items[0];
                    if (layout)
                    {
                        _ = Effect.Create(() => first.Width(100 + (_step.Get() % 2)));
                    }
                    else
                    {
                        _ = first.Background(Computed.Create(() => new Paint(Color.FromRgb(_step.Get() % 2 == 0 ? 0x808080u : 0x909090u))));
                    }

                    _tree.AppendChild(root, Column(items).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(400, 300), 1);
        }

        public void SetLog(bool on) => _frames.Log = on ? _log : null;

        public void SetDetails(bool on)
        {
            if (on)
            {
                _log.StartDetails();
            }
            else if (_log.IsDetailed)
            {
                _ = _log.StopDetails();
            }
        }

        // The medians of a frame, in microseconds, without and with what the switch turns on, and the bytes with it.
        public (double Off, double On, long Bytes) Compare(int batches, int frames, Action<bool> turn)
        {
            double[][] times = [new double[batches], new double[batches]];
            long bytes = 0;
            for (int batch = -5; batch < batches; batch++)
            {
                for (int side = 0; side < 2; side++)
                {
                    turn(side == 1);
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    for (int i = 0; i < frames; i++)
                    {
                        _step.Set(_step.Peek() + 1);
                        _frames.RunFrame();
                    }

                    TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
                    if (batch >= 0)
                    {
                        times[side][batch] = elapsed.TotalMicroseconds / frames;
                        bytes += side == 1 ? GC.GetAllocatedBytesForCurrentThread() - before : 0;
                    }
                }
            }

            turn(false);
            return (Median(times[0]), Median(times[1]), bytes);
        }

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
