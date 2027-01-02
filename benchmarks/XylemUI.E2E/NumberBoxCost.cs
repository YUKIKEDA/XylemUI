using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The frames of a number box's moves (row B9, design §13.1, "文字の入力の組", "測ること" 5): a number box of the default options
// (the window locale's decimal format, en) holding 100,000, with the focus, in a window of 420 x 360 with text and no GPU. A sample
// of the arrows is Up or Down in turn and the frame; of the wheel, a notch away or toward in turn and the frame: the value moves
// between 100,000 and 100,001, so that the text keeps its length. A sample of the held button is the clock moved by 16 ms and the
// frame while the left button holds the Increase button, which repeats on the OS's default delay and interval (300 and 100 ms
// here, with no OS): the value counts up from 100,000. For each, the median microseconds of a sample, the bytes 1,000 samples
// allocate on the thread, the input included, and the moves they made; the bytes of the new text (the format's string) are
// reported apart, as the design leaves them out.
internal static class NumberBoxCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const double Start = 100_000;

    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("number-box");
        using var scene = new BoxScene();
        Write(report, "arrow_", scene, scene.Arrow);
        Write(report, "wheel_", scene, scene.Wheel);
        scene.PressIncrease();
        Write(report, "held_", scene, scene.Hold);
        scene.ReleaseIncrease();

        // The text of one move: "100,001" in a new string (the format's) of 7 characters, 22 B and 2 B a character.
        report.Number("text_bytes", 22 + (2 * 7));
        return 0;
    }

    private static void Write(Report report, string prefix, BoxScene scene, Action sample)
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

        Array.Sort(times);
        int moves = scene.Moves;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Frames; i++)
        {
            sample();
        }

        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        report.Number(prefix + "frame_us_p50", times[Samples / 2]);
        report.Number(prefix + "bytes_per_frame", (double)bytes / Frames);
        report.Number(prefix + "moves", scene.Moves - moves);
        report.Number(prefix + "bytes_per_move", scene.Moves == moves ? 0 : (double)bytes / (scene.Moves - moves));
    }

    private sealed class BoxScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly HeldFrames _scheduler = new();
        private readonly ManualTime _time = new();
        private readonly Signal<double?> _value = Signal.Create<double?>(Start);
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private NodeHandle _field;
        private NodeHandle _increase;
        private int _step;

        public BoxScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default, time: _time);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Func<Element> window = () =>
                    {
                        Element box = NumberBox(
                                _value,
                                new NumberBoxOptions
                                {
                                    SpinButton = (which, button) =>
                                    {
                                        Element sized = button.Width(20).Height(15);
                                        if (which == NumberBoxButton.Increase)
                                        {
                                            _increase = sized.Node;
                                        }

                                        return sized;
                                    },
                                }
                            )
                            .Width(200);
                        _field = _tree.Nodes.GetRef(box.Node).FirstChild;
                        return Column(box);
                    };
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), window).Node);

                    // Counts the value's changes, so that the report says how many samples moved it.
                    _ = Effect.Create(() =>
                    {
                        _ = _value.Get();
                        Moves++;
                    });
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(420, 360), 1);
            _frames.RunFrame();
            _ = _tree.MainWindow.Focus.Focus(_field);
            _frames.RunFrame();
        }

        public int Moves { get; private set; }

        // Up, then Down: between 100,000 and 100,001.
        public void Arrow()
        {
            Key key = (_step++ & 1) == 0 ? Key.Up : Key.Down;
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _frames.RunFrame();
        }

        // A notch away, then toward.
        public void Wheel()
        {
            float delta = (_step++ & 1) == 0 ? -100 : 100;
            (int x, int y) = CenterOf(_field);
            _input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    TimeSpan.Zero,
                    PointerType.Mouse,
                    new Vector2(0, delta)
                )
            );
            _frames.RunFrame();
        }

        // The clock moved by 16 ms and the frame, while the Increase button is held.
        public void Hold()
        {
            _time.Advance(Frame);
            _scheduler.Run();
        }

        public void PressIncrease()
        {
            _value.Set(Start);
            _frames.RunFrame();
            (int x, int y) = CenterOf(_increase);
            _input.Handle(
                new PointerInput(
                    PointerInputKind.Down,
                    x,
                    y,
                    PointerButton.Left,
                    PointerButtons.Left,
                    KeyModifiers.None,
                    1,
                    _time.GetElapsedTime(0),
                    PointerType.Mouse
                )
            );
            _scheduler.Run();
        }

        public void ReleaseIncrease()
        {
            (int x, int y) = CenterOf(_increase);
            _input.Handle(
                new PointerInput(
                    PointerInputKind.Up,
                    x,
                    y,
                    PointerButton.Left,
                    PointerButtons.None,
                    KeyModifiers.None,
                    1,
                    _time.GetElapsedTime(0),
                    PointerType.Mouse
                )
            );
            _scheduler.Run();
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private (int X, int Y) CenterOf(NodeHandle node)
        {
            Rect rect = _tree.Nodes.GetRef(node).Layout.Rect;
            var point = new Vector2(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2));
            for (NodeHandle parent = _tree.Nodes.GetRef(node).Parent; !parent.IsNone; parent = _tree.Nodes.GetRef(parent).Parent)
            {
                Rect box = _tree.Nodes.GetRef(parent).Layout.Rect;
                point += new Vector2(box.X, box.Y);
            }

            return ((int)point.X, (int)point.Y);
        }
    }

    // A clock whose time moves only when told to, and whose timers never tick.
    private sealed class ManualTime : TimeProvider
    {
        private long _now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new Timer();

        public void Advance(TimeSpan by) => _now += by.Ticks;

        private sealed class Timer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose() { }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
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
