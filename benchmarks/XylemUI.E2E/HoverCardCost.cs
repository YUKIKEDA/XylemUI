using System.Diagnostics;
using Todo;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a hover card (row B7's fourth PR, design §13.1, "The dialog and flyout group", "What to measure" 3): a card of a
// 160 x 60 box holding a line of text, on a 100 x 30 box over the todo sample with 200 items, in a window of 420 x 360 with text and
// no GPU. Its open delay is 0, so that the pointer's move onto the box opens it in the same frame with no timer; its close delay is an
// hour, so that it stays while the pointer goes from the box onto the card. With it open, a frame of the pointer moved inside the
// box, and one moved inside the card, are timed, each with the bytes 1,000 such frames allocate; and, to compare, the same frame
// inside a box of the same size beside the anchor with no card.
internal static class HoverCardCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("hovercard");
        using var scene = new HoverCardScene();

        (double anchorUs, long anchorBytes) = scene.TimeMoves(40, 15);
        report.Number("anchor_move_frame_us_p50", anchorUs);
        report.Number("anchor_move_bytes_per_frame", (double)anchorBytes / Frames);
        (double cardUs, long cardBytes) = scene.TimeMoves(40, 60);
        report.Number("card_move_frame_us_p50", cardUs);
        report.Number("card_move_bytes_per_frame", (double)cardBytes / Frames);
        report.Number("bare_move_frame_us_p50", scene.TimeBareMoves());
        return 0;
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    private sealed class HoverCardScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;

        public HoverCardScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            var model = new TodoModel();
            var options = new HoverCardOptions { OpenDelay = TimeSpan.Zero, CloseDelay = TimeSpan.FromHours(1) };
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    for (int i = 0; i < 200; i++)
                    {
                        _ = model.Add($"Item {i + 1}");
                    }

                    Element anchor = Box()
                        .Width(100)
                        .Height(30)
                        .HoverCard(() => Box(Elements.Text("Ada Lovelace, 12 posts").Padding(6, 3)).Width(160).Height(60), options);

                    // The Todo sample has a dialog, which reads the primitives' strings of the locale.
                    Func<Element> window = () => Column(Row(anchor, Box().Width(100).Height(30)), TodoApp.Todo(model));
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), window).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(420, 360), 1);
            _frames.RunFrame();
            Move(400, 350);
            _frames.RunFrame();
        }

        // The median microseconds of a frame of a move around (x, y) with the card open, and the bytes of 1,000 after a warm-up. The
        // pointer comes onto the anchor first, which opens the card, and then to (x, y).
        public (double Us, long Bytes) TimeMoves(int x, int y)
        {
            Move(50, 15);
            _frames.RunFrame();
            for (int i = 0; i < 100; i++)
            {
                Frame(x, y, i);
            }

            Check(1, "The card did not stay open while the pointer moved over the anchor or the card.");
            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                Frame(x, y, i);
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            // The median first: its sort allocates the first time, and is not a frame's.
            double median = Median(times);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                Frame(x, y, i);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(1, "The card closed while the pointer moved over the anchor or the card.");
            return (median, bytes);
        }

        // The median microseconds of a frame of a move inside the box with no card, beside the anchor, with the card closed.
        public double TimeBareMoves()
        {
            _input.SetActive(false);
            _frames.RunFrame();
            _input.SetActive(true);
            Check(0, "The window's deactivation did not close the card.");
            for (int i = 0; i < 100; i++)
            {
                Frame(140, 15, i);
            }

            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                Frame(140, 15, i);
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            Check(0, "A card opened over the box with none.");
            return Median(times);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private void Check(int popups, string message)
        {
            if (_tree.MainWindow.Popups.Count != popups)
            {
                throw new InvalidOperationException(message);
            }
        }

        private void Frame(int x, int y, int i)
        {
            Move(x + (i & 7), y);
            _frames.RunFrame();
        }

        private void Move(int x, int y) =>
            _input.Handle(
                new PointerInput(
                    PointerInputKind.Move,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    TimeSpan.Zero,
                    PointerType.Mouse
                )
            );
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
