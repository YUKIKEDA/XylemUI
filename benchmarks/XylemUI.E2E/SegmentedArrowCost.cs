using System.Diagnostics;
using Todo;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The frame of a segmented button's arrow (row B1, design §13.1, "The button group", "What to measure" 9): two segmented buttons of
// four texts over the todo sample with 200 items, in a window of 420 x 360 with text and no GPU. A sample is the down and the up of
// the right arrow on the focused segment and the frame after them: where one segment is chosen at a time the arrow chooses the next
// one, and where several can be it only moves the focus. For each, the median microseconds of a sample, and the bytes 1,000 samples
// allocate on the thread, the input included, which is the window's whole.
internal static class SegmentedArrowCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("segmented-arrow");
        using var scene = new SegmentedScene();
        foreach (bool multi in (ReadOnlySpan<bool>)[false, true])
        {
            scene.Focus(multi);
            (double us, long bytes) = Measure(scene.Arrow);
            scene.Check(multi);
            string name = multi ? "multi" : "single";
            report.Number($"{name}_arrow_us_p50", us);
            report.Number($"{name}_arrow_bytes_per_frame", (double)bytes / Frames);
        }

        return 0;
    }

    // The median microseconds of a sample after a warm-up of 100, and the bytes of 1,000 more.
    private static (double Us, long Bytes) Measure(Action sample)
    {
        for (int i = 0; i < 100; i++)
        {
            sample();
        }

        var times = new double[Samples];
        for (int i = 0; i < Samples; i++)
        {
            long start = Stopwatch.GetTimestamp();
            sample();
            times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        }

        // The median first: its sort allocates the first time, and is not a frame's.
        Array.Sort(times);
        double median = times[times.Length / 2];
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Frames; i++)
        {
            sample();
        }

        return (median, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private sealed class SegmentedScene : IDisposable
    {
        private static readonly string[] Segments = ["Day", "Week", "Month", "Year"];

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly HeldFrames _scheduler = new();
        private readonly UiTree _tree;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly Signal<IReadOnlySet<string>> _single = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Day" });
        private readonly Signal<IReadOnlySet<string>> _multi = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Day" });
        private readonly NodeHandle[] _singleTexts = new NodeHandle[Segments.Length];
        private readonly NodeHandle[] _multiTexts = new NodeHandle[Segments.Length];
        private int _arrows;

        public SegmentedScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            var frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default);
            _input = new WindowInput(_tree, frames, new NoPlatform());
            var model = new TodoModel();
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    for (int i = 0; i < 200; i++)
                    {
                        _ = model.Add($"Item {i + 1}");
                    }

                    Element single = SegmentedButton(_single, Segments, v => Segment(v, _singleTexts));
                    Element multi = SegmentedButton(
                        _multi,
                        Segments,
                        v => Segment(v, _multiTexts),
                        new SegmentedButtonOptions<string> { MultiSelect = true }
                    );

                    // The Todo sample has a dialog, which reads the primitives' strings of the locale.
                    Func<Element> window = () => Column(Row(single, multi), TodoApp.Todo(model));
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), window).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            frames.Resize(new Size(420, 360), 1);
            frames.RunFrame();
        }

        // Focuses the first segment of one of the segmented buttons, whose arrows the next samples press.
        public void Focus(bool multi)
        {
            _arrows = 0;
            _ = _tree.MainWindow.Focus.Focus(SegmentOf(multi ? _multiTexts : _singleTexts, 0));
            _scheduler.Run();
        }

        // The down and the up of the right arrow, and the frame after them.
        public void Arrow()
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, Key.Right, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, Key.Right, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _arrows++;
            _scheduler.Run();
        }

        // The focus, and where one is chosen at a time the choice, on the segment the arrows reached round the four.
        public void Check(bool multi)
        {
            int at = _arrows % Segments.Length;
            NodeHandle[] texts = multi ? _multiTexts : _singleTexts;
            if (_tree.MainWindow.Focus.Focused != SegmentOf(texts, at))
            {
                throw new InvalidOperationException($"After {_arrows} arrows the focus is not on the segment {Segments[at]}.");
            }

            IReadOnlySet<string> chosen = multi ? _multi.Peek() : _single.Peek();
            string expected = multi ? "Day" : Segments[at];
            if (chosen.Count != 1 || !chosen.Contains(expected))
            {
                throw new InvalidOperationException($"After {_arrows} arrows the chosen segments are not {expected} alone.");
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private static Element Segment(string value, NodeHandle[] texts)
        {
            Element text = Elements.Text(value);
            texts[Array.IndexOf(Segments, value)] = text.Node;
            return text;
        }

        private NodeHandle SegmentOf(NodeHandle[] texts, int index) => _tree.Nodes.GetRef(texts[index]).Parent;
    }

    private sealed class HeldFrames : IFrameScheduler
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

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
