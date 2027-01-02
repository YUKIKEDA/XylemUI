using System.Diagnostics;
using Todo;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a calendar's keys (row B12, design §13.1, "The date and time group", "What to measure": the month's grid made when the
// month changes, and an arrow's frame inside the grid): a calendar of one day, 2026-06-15 chosen, with week numbers, at the top left
// over the todo sample with 200 items, in the "en" locale, in a window of 800 x 600 with text and no GPU; first the calendar of the
// Primitives without a look, then the Fluent one under a light theme. The frame that makes the grid when a popup opens is in the
// scene datepicker. Three keys and their way back are timed: Right and Left inside June; Right and Left over the end of June, which
// show July and June; and Page Down and Page Up. Each is timed in four stages, as the scene rollingpicker does: the input, the
// materialization and the layout pass, the accessibility tree's update (with --a11y-tree, the tree alone, handed to no adapter), and
// the rest of the frame, with the most bytes each stage allocates. A key that does not move the focus to the day it is timed for
// throws. Last, the frames asked for while the calendar waits with nothing to do, which are 0.
internal static class CalendarCost
{
    private const int Samples = 101;

    public static int Run(bool a11yTree)
    {
        UiThread.Initialize();
        using var report = new Report(a11yTree ? "calendar-a11y-tree" : "calendar");
        report.Number("todo_items", 200);
        foreach ((bool fluent, string name) in new[] { (false, "plain_"), (true, "fluent_") })
        {
            using var scene = new CalendarScene(fluent, a11yTree);
            scene.Measure(report, name + "arrow_", Key.Right, Key.Left, "June 16, 2026", "June 15, 2026");
            scene.Measure(report, name + "page_", Key.PageDown, Key.PageUp, "July 15, 2026", "June 15, 2026");
            for (int day = 16; day <= 30; day++)
            {
                _ = scene.Time(Key.Right, $"June {day}, 2026");
            }

            scene.Measure(report, name + "arrow_over_the_end_", Key.Right, Key.Left, "July 1, 2026", "June 30, 2026");
            report.Number(name + "frames_asked_for_after", scene.FramesAskedFor());
        }

        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    // One key's frame: the microseconds and the bytes of the input, the materialization and the layout pass, the accessibility tree,
    // and the rest of the frame.
    private readonly record struct Stage(
        double KeyUs,
        double LayoutUs,
        double A11yUs,
        double DrawUs,
        long KeyBytes,
        long LayoutBytes,
        long A11yBytes,
        long DrawBytes
    );

    // The calendar over the todo sample, its day of 2026-06-15 focused.
    private sealed class CalendarScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly CountingScheduler _scheduler = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly bool _a11y;

        public CalendarScene(bool fluent, bool a11y)
        {
            _a11y = a11y;
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            var model = new TodoModel();
            var options = new CalendarOptions { ShowWeekNumbers = true };
            Element calendar = default;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    for (int i = 0; i < 200; i++)
                    {
                        _ = model.Add($"Item {i + 1}");
                    }

                    Element Window()
                    {
                        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2026, 6, 15));
                        calendar = fluent ? Fluent.Calendar(value, options) : Primitive.Calendar(value, options);
                        return Column(calendar, TodoApp.Todo(model));
                    }

                    Signal<FluentTheme> theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
                    Element Themed() => fluent ? FluentTheme.Current.Provide(theme, Window) : Window();
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Themed).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            // The window is active, so that the focus moves; the chosen day is the fourth stop of Tab, after the title and the two
            // buttons of the head.
            _input.SetActive(true);
            _frames.Resize(new Size(800, 600), 1);
            _frames.RunFrame();
            if (a11y)
            {
                _tree.MainWindow.Accessibility.Start();
                _tree.MainWindow.Accessibility.Update();
            }

            for (int i = 0; i < 4; i++)
            {
                _ = _tree.MainWindow.Focus.MoveInTabOrder(backward: false);
            }

            _frames.RunFrame();
            RequireDay("June 15, 2026", "Tab");
        }

        // Times a key and its way back over the samples, after 20 pairs that are not counted, and writes the medians of the two
        // together, the longest frame, and the most bytes of each stage.
        public void Measure(Report report, string prefix, Key forth, Key back, string reached, string home)
        {
            var key = new double[Samples];
            var layout = new double[Samples];
            var a11y = new double[Samples];
            var draw = new double[Samples];
            var whole = new double[Samples];
            (long keyBytes, long layoutBytes, long a11yBytes, long drawBytes) = (0, 0, 0, 0);
            for (int i = -40; i < Samples; i++)
            {
                Stage s = (i & 1) == 0 ? Time(forth, reached) : Time(back, home);
                if (i < 0)
                {
                    continue;
                }

                (key[i], layout[i], a11y[i], draw[i]) = (s.KeyUs, s.LayoutUs, s.A11yUs, s.DrawUs);
                whole[i] = s.KeyUs + s.LayoutUs + s.A11yUs + s.DrawUs;
                keyBytes = Math.Max(keyBytes, s.KeyBytes);
                layoutBytes = Math.Max(layoutBytes, s.LayoutBytes);
                a11yBytes = Math.Max(a11yBytes, s.A11yBytes);
                drawBytes = Math.Max(drawBytes, s.DrawBytes);
            }

            // The samples end after the way forth: the way back leaves the calendar as it was.
            _ = Time(back, home);
            report.Number(prefix + "key_us_p50", Median(key));
            report.Number(prefix + "layout_us_p50", Median(layout));
            report.Number(prefix + "a11y_us_p50", Median(a11y));
            report.Number(prefix + "draw_stage_us_p50", Median(draw));
            report.Number(prefix + "frame_us_p50", Median(whole));
            report.Number(prefix + "frame_us_max", whole.Max());
            report.Number(prefix + "key_bytes_max", keyBytes);
            report.Number(prefix + "layout_bytes_max", layoutBytes);
            report.Number(prefix + "a11y_bytes_max", a11yBytes);
            report.Number(prefix + "draw_stage_bytes_max", drawBytes);
        }

        // A key on the focused day and its frame, in stages.
        public Stage Time(Key key, string reached)
        {
            long bytes0 = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            long keyed = Stopwatch.GetTimestamp();
            long bytes1 = GC.GetAllocatedBytesForCurrentThread();

            // The materialization and the layout pass, as the frame runs them (WindowFrames.RunFrame).
            _ = _tree.Materialize(0);
            bool layout = _tree.MainWindow.LayoutRoots.Count > 0;
            LayoutEngine.RunLayoutPass(_tree);
            for (int round = 1; round <= 32 && _tree.Materialize(round); round++)
            {
                LayoutEngine.RunLayoutPass(_tree);
            }

            if (layout)
            {
                _tree.TellWatchersAfterLayout();
                _tree.PublishLayoutValues();
            }

            long laidOut = Stopwatch.GetTimestamp();
            long bytes2 = GC.GetAllocatedBytesForCurrentThread();
            if (_a11y)
            {
                _tree.MainWindow.Accessibility.Update();
            }

            long updated = Stopwatch.GetTimestamp();
            long bytes3 = GC.GetAllocatedBytesForCurrentThread();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            long bytes4 = GC.GetAllocatedBytesForCurrentThread();
            RequireDay(reached, key.ToString());
            return new Stage(
                Stopwatch.GetElapsedTime(start, keyed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(keyed, laidOut).TotalMicroseconds,
                Stopwatch.GetElapsedTime(laidOut, updated).TotalMicroseconds,
                Stopwatch.GetElapsedTime(updated, drawn).TotalMicroseconds,
                bytes1 - bytes0,
                bytes2 - bytes1,
                bytes3 - bytes2,
                bytes4 - bytes3
            );
        }

        // Runs the frames still asked for, at most 10, and returns how many a frame with nothing to do asks for after them.
        public int FramesAskedFor()
        {
            for (int i = 0; i < 10 && _scheduler.Requests > 0; i++)
            {
                _scheduler.Requests = 0;
                _frames.RunFrame();
            }

            return _scheduler.Requests;
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // A key that did not reach its day would time nothing.
        private void RequireDay(string day, string key)
        {
            string? name = _tree.PartAccessibilityOf(_tree.MainWindow.Focus.Focused)?.Name;
            if (name?.Contains(day, StringComparison.Ordinal) != true)
            {
                throw new InvalidOperationException($"{key} reached '{name}', not {day}.");
            }
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class CountingScheduler : IFrameScheduler
    {
        public int Requests { get; set; }

        public void RequestFrame(Action callback) => Requests++;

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
