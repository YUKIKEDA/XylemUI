using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a page stack (row NS1, design §13.1, "The page stack", "What to measure"), in a window of 800 x 600 with text and no
// GPU. Each page is a column of 100 rows of nine 8 x 8 boxes, 1,001 nodes, whose first box takes the focus. Ten pages are stacked:
// nine made below and hidden, the tenth shown.
//
// 1. Going on: the app writes the pages with a new tenth page, which is made, takes the focus, and shows, while the ninth is hidden
//    and paused. The frame is timed in three parts: the input (the write of the pages, which runs the stack's effect and makes the
//    page), the layout pass, and the rest of the frame (the window's list built and drawn).
// 2. Stopped: Alt+Left on the tenth page's focused box while the page's guard (GuardBack) says no; the guard is told and nothing
//    else changes. The same three parts.
// 3. Going back: Alt+Left on the tenth page's focused box, its guard letting it go, takes it off, writes the pages, disposes the
//    tenth page, and shows the ninth again, whose box takes the focus back. The same three parts.
//
// Every page has one guard. The three alternate, so that every going on makes a new page and every going back frees it. Each part
// is the median of 31 rounds after 100 to warm up; the bytes of each frame are the median of 1,000 more rounds, the app's list of a
// going on counted apart.
internal static class PageStackCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("page-stack");
        using var scene = new PageStackScene(pages: 10, rows: 100);
        report.Number("page_nodes", scene.PageNodes);
        for (int i = 0; i < 100; i++)
        {
            _ = scene.Push();
            _ = scene.Stopped();
            _ = scene.Back();
        }

        var push = new double[3][];
        var stopped = new double[3][];
        var back = new double[3][];
        for (int s = 0; s < 3; s++)
        {
            push[s] = new double[Samples];
            stopped[s] = new double[Samples];
            back[s] = new double[Samples];
        }

        for (int i = 0; i < Samples; i++)
        {
            (push[0][i], push[1][i], push[2][i], _) = scene.Push();
            (stopped[0][i], stopped[1][i], stopped[2][i], _) = scene.Stopped();
            (back[0][i], back[1][i], back[2][i], _) = scene.Back();
        }

        var pushBytes = new List<double>(Frames);
        var stoppedBytes = new List<double>(Frames);
        var backBytes = new List<double>(Frames);
        for (int i = 0; i < Frames; i++)
        {
            pushBytes.Add(scene.Push().Bytes);
            stoppedBytes.Add(scene.Stopped().Bytes);
            backBytes.Add(scene.Back().Bytes);
        }

        Write(report, "push", push, pushBytes);
        report.Number("push_app_bytes", scene.AppBytes);
        Write(report, "stopped", stopped, stoppedBytes);
        Write(report, "back", back, backBytes);
        return 0;
    }

    private static void Write(Report report, string name, double[][] stages, List<double> bytes)
    {
        report.Number($"{name}_input_us_p50", Median(stages[0]));
        report.Number($"{name}_layout_us_p50", Median(stages[1]));
        report.Number($"{name}_draw_stage_us_p50", Median(stages[2]));
        bytes.Sort();
        report.Number($"{name}_bytes_p50", bytes[bytes.Count / 2]);
        report.Number($"{name}_bytes_min", bytes[0]);
        report.Number($"{name}_bytes_max", bytes[^1]);
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    // A page stack alone in the window.
    private sealed class PageStackScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly HeldFrames _scheduler = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly int _rows;
        private readonly int[] _below;
        private readonly Signal<IReadOnlyList<int>> _pages;
        private readonly Dictionary<int, NodeHandle> _firsts = [];
        private readonly Signal<bool> _lets = Signal.Create(true);
        private readonly Action _told;
        private int _next;
        private int _stops;

        public PageStackScene(int pages, int rows)
        {
            _rows = rows;
            _told = () => _stops++;
            _below = [.. Enumerable.Range(0, pages - 1)];
            _next = pages - 1;
            _pages = Signal.Create<IReadOnlyList<int>>([_below[0]]);
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() => _tree.AppendChild(root, PageStack(_pages, k => k, Page).Node));
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(800, 600), 1);
            _frames.RunFrame();

            // Every page below made once, from the first up, and the focus on the box of the last of them.
            for (int k = 1; k < _below.Length; k++)
            {
                _pages.Set(_below[..(k + 1)]);
                _frames.RunFrame();
            }

            _ = _tree.MainWindow.Focus.Focus(_firsts[_below[^1]]);
            _frames.RunFrame();
            Check(_below.Length, _below[^1]);
        }

        // The nodes of one page.
        public int PageNodes => 1 + (_rows * 10);

        // The bytes of the app's list of the last going on.
        public long AppBytes { get; private set; }

        // A going on: the pages below and a new page above them.
        public (double Input, double Layout, double Draw, long Bytes) Push()
        {
            int page = _next++;
            long before = GC.GetAllocatedBytesForCurrentThread();
            int[] list = [.. _below, page];
            AppBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            var timed = TimeOnce(() => _pages.Set(list));
            timed.Bytes -= AppBytes;
            Check(_below.Length + 1, page);
            return timed;
        }

        // Alt+Left from the focused box of the last page while its guard says no: the guard is told, and the pages stay.
        public (double Input, double Layout, double Draw, long Bytes) Stopped()
        {
            int stops = _stops;
            _lets.Set(false);
            var timed = TimeOnce(PressBack);
            _lets.Set(true);
            Check(_below.Length + 1, _next - 1);
            if (_stops != stops + 1)
            {
                throw new InvalidOperationException("The guard was not told once.");
            }

            return timed;
        }

        // A going back by Alt+Left from the focused box of the last page; the scene forgets the page taken off.
        public (double Input, double Layout, double Draw, long Bytes) Back()
        {
            var timed = TimeOnce(PressBack);
            Check(_below.Length, _below[^1]);
            _ = _firsts.Remove(_next - 1);
            return timed;
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private void PressBack()
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, Key.Left, PhysicalKey.None, default, KeyModifiers.Alt, false, TimeSpan.Zero));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, Key.Left, PhysicalKey.None, default, KeyModifiers.Alt, false, TimeSpan.Zero));
        }

        // The three parts of one frame of an input, and its bytes.
        private (double Input, double Layout, double Draw, long Bytes) TimeOnce(Action input)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            input();
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            return (
                Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds,
                Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds,
                bytes
            );
        }

        // The pages are as many as expected, and the focus is on the first box of the last.
        private void Check(int count, int last)
        {
            if (_pages.Peek().Count != count || _tree.MainWindow.Focus.Focused != _firsts[last])
            {
                throw new InvalidOperationException($"{_pages.Peek().Count} pages, not {count}, or the focus is not on the page {last}.");
            }
        }

        // A page: a column of rows of nine boxes, the first focusable, and a guard.
        private Element Page(IReadOnlySignal<int> item)
        {
            int k = item.Get();
            GuardBack(_lets, _told);
            Element first = Box().Width(8).Height(8).Focusable();
            _firsts[k] = first.Node;
            var rows = new Element[_rows];
            for (int r = 0; r < _rows; r++)
            {
                var boxes = new Element[9];
                for (int b = 0; b < 9; b++)
                {
                    boxes[b] = r == 0 && b == 0 ? first : Box().Width(8).Height(8);
                }

                rows[r] = Row(boxes);
            }

            return Column(rows);
        }
    }

    // The scene runs each frame itself.
    private sealed class HeldFrames : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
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
