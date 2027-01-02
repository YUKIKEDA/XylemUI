using System.Collections.Concurrent;
using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The closing of the fonts that were not read for 30 seconds (row T20, Issue #2120, design §4.5, "使っていないフォントを閉じる"). A window of
// 420 x 600 in the light Fluent theme with no GPU, as font-picker's: the Fluent font picker opens and goes to its end a page a frame,
// each page followed by the frames in which its names take their turns, which opens every family's font, and is then hidden; the text "A" stays. The clock is the system's, and the look's timer posts to
// the UI thread's context, which the loop runs, as a window's message loop does.
// - idle: for 75 s, no frame is asked for: the looks close up to 10 fonts each. look_us_*, look_bytes: the looks that closed a font;
//   idle_closed: the fonts closed.
// - busy: every font read again (the picker opened and scrolled again), then for 75 s each tick asks for a frame (the text's color),
//   so the look finds a frame waiting and, after 30 s of that, frames close one font each. closing_us_*, closing_bytes: the frames that
//   closed a font; kept_us_*, kept_bytes: the other frames of the same ticks; busy_closed: the fonts closed.
// - *_over_16_7: how many of those took longer than a frame of 60 Hz.
// - pass_closed_ms, pass_open_ms, reopen_us_per_font: the picker's pass over every font with their contents closed, then open,
//   and the difference over the fonts reopened.
// - fonts: the fonts open after the picker's first pass; private_mb_before, private_mb_idle, private_mb_busy: the process's private
//   bytes after the first pass, after the idle part, and after the busy part.
// The base before the closing runs the same ticks with Closed always 0 (the measurement of row T20 makes that copy).
internal static class FontClosingCost
{
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(16);

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        var context = new QueueContext();
        SynchronizationContext.SetSynchronizationContext(context);
        using var report = new Report("font-closing");
        using var process = Process.GetCurrentProcess();
        using var scene = new ClosingScene();
        scene.ReadEveryFont();
        report.Number("fonts", scene.Fonts);
        report.Number("private_mb_before", PrivateMb(process));

        // Idle: no frame asked for; the posted looks run.
        var looks = new List<double>();
        long lookBytes = 0;
        int closedBefore = scene.Closed;
        long end = Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * 75.0);
        while (Stopwatch.GetTimestamp() < end)
        {
            Thread.Sleep(Tick);
            int closed = scene.Closed;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            int ran = context.RunPosted();
            double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (ran > 0 && scene.Closed > closed)
            {
                looks.Add(us);
                lookBytes += bytes;
            }
        }

        report.Number("idle_closed", scene.Closed - closedBefore);
        Write(report, "look", looks);
        report.Number("look_bytes", looks.Count == 0 ? 0 : lookBytes / looks.Count);
        report.Number("private_mb_idle", PrivateMb(process));

        // Busy: every font read again, then a frame each tick for 75 s.
        scene.ReadEveryFont();
        closedBefore = scene.Closed;
        var closing = new List<double>();
        var kept = new List<double>();
        long closingBytes = 0;
        long keptBytes = 0;
        end = Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * 75.0);
        while (Stopwatch.GetTimestamp() < end)
        {
            Thread.Sleep(Tick);
            scene.Change();
            _ = context.RunPosted();
            int closed = scene.Closed;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            scene.Frame();
            double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (scene.Closed > closed)
            {
                closing.Add(us);
                closingBytes += bytes;
            }
            else
            {
                kept.Add(us);
                keptBytes += bytes;
            }
        }

        report.Number("busy_closed", scene.Closed - closedBefore);
        Write(report, "closing", closing);
        report.Number("closing_bytes", closing.Count == 0 ? 0 : closingBytes / closing.Count);
        Write(report, "kept", kept);
        report.Number("kept_bytes", kept.Count == 0 ? 0 : keptBytes / kept.Count);
        report.Number("private_mb_busy", PrivateMb(process));

        // Every font read again with their contents closed (after the busy part), then once more with them open: the difference
        // over the fonts closed is what a reopening costs.
        int reopened = scene.Closed;
        long t = Stopwatch.GetTimestamp();
        scene.ReadEveryFont();
        double closedPass = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
        t = Stopwatch.GetTimestamp();
        scene.ReadEveryFont();
        double openPass = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
        report.Number("pass_closed_ms", closedPass);
        report.Number("pass_open_ms", openPass);
        report.Number("reopened", reopened);
        report.Number("reopen_us_per_font", reopened == 0 ? -1 : (closedPass - openPass) * 1000 / reopened);
        return 0;
    }

    private static double PrivateMb(Process process)
    {
        _ = GC.GetTotalMemory(forceFullCollection: true);
        process.Refresh();
        return process.PrivateMemorySize64 / 1048576.0;
    }

    private static void Write(Report report, string name, List<double> values)
    {
        double[] sorted = [.. values.Order()];
        report.Number(name + "_frames", sorted.Length);
        report.Number(name + "_us_p50", sorted.Length == 0 ? -1 : sorted[sorted.Length / 2]);
        report.Number(name + "_us_p95", sorted.Length == 0 ? -1 : sorted[(int)(sorted.Length * 0.95)]);
        report.Number(name + "_us_max", sorted.Length == 0 ? -1 : sorted[^1]);
        report.Number(name + "_over_16_7", sorted.Count(us => us > 16_700));
    }

    // The UI thread's context: what the timer posts waits until the loop runs it.
    private sealed class QueueContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _posted = new();

        public override void Post(SendOrPostCallback d, object? state) => _posted.Enqueue((d, state));

        public int RunPosted()
        {
            int ran = 0;
            while (_posted.TryDequeue(out (SendOrPostCallback Callback, object? State) item))
            {
                item.Callback(item.State);
                ran++;
            }

            return ran;
        }
    }

    private sealed class ClosingScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly Signal<string?> _value = Signal.Create<string?>(null);
        private readonly Signal<bool> _shown = Signal.Create(false);
        private readonly Signal<Color> _color = Signal.Create(Color.FromRgb(0));
        private readonly ScopeHandle _scope;
        private NodeHandle _box;
        private bool _dark;

        public ClosingScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            _tree.Text!.FontChanges.Attach(_frames);
            var theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Func<Element> picker = () =>
                    {
                        Element box = Fluent.FontPicker(_value);
                        _box = box.Node;
                        return box;
                    };
                    Func<Element> window = () => Column(Elements.Text("A").Foreground(_color), Show(_shown, picker)).AlignItems(AlignItems.FlexStart);
                    _tree.AppendChild(
                        root,
                        Localization.Provide(Signal.Create(CldrLocales.En), () => FluentTheme.Current.Provide(theme, window)).Node
                    );
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(420, 600), 1);
            _frames.RunFrame();
            _value.Set(_fonts.FontFamilies(TextLanguage.FromTag("en")).Select(family => family.Name).Order(StringComparer.Ordinal).First());
        }

        public int Fonts => _fonts.OpenFonts;

        public int Closed => _fonts.ClosedFonts;

        // The picker shown, opened, and paged to its end, which reads each family's font; then hidden.
        public void ReadEveryFont()
        {
            _shown.Set(true);
            _frames.RunFrame();
            if (!_tree.MainWindow.Focus.Focus(_box))
            {
                throw new InvalidOperationException("The picker does not take the focus.");
            }

            Press(Key.Enter);
            if (_tree.MainWindow.Popups.Count != 1)
            {
                throw new InvalidOperationException("Enter did not open the list.");
            }

            while (true)
            {
                NodeHandle focused = _tree.MainWindow.Focus.Focused;
                Press(Key.PageDown);
                TakeTurns();
                if (_tree.MainWindow.Focus.Focused == focused)
                {
                    break;
                }
            }

            Press(Key.Escape);
            _shown.Set(false);
            _frames.RunFrame();
        }

        // A change that asks for a frame.
        public void Change()
        {
            _dark = !_dark;
            _color.Set(Color.FromRgb(_dark ? 0x202020u : 0u));
        }

        public void Frame() => _frames.RunFrame();

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // The picker opens a few new fonts a frame and draws the other rows in the ordinary font until their turn (PR #1987): frames
        // until four in a row open none, as font-picker's turns.
        private void TakeTurns()
        {
            for (int idle = 0; idle < 4; )
            {
                int fonts = _fonts.OpenFonts;
                _frames.RunFrame();
                idle = _fonts.OpenFonts > fonts ? 0 : idle + 1;
            }
        }

        private void Press(Key key)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _frames.RunFrame();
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

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
