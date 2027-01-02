using System.Diagnostics;
using Todo;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a calendar date picker (row B12, design §13.1, "The date and time group", "What to measure": the frame that opens
// the popup): a picker of one day and one of a range, each 2026-06-15 (to 2026-06-20) chosen, at the top left over the todo sample
// with 200 items, in the "en" locale, in a window of 800 x 600 with text and no GPU. F4 on the focused field opens the calendar and
// Esc closes it; each is timed in three stages, as the dialog scene does: the key (the field's text read, the signal set, and the
// popup's calendar made, its grid focused), the layout pass, and the rest of the frame (the window's list and the popup's built,
// their glyphs rasterized by DirectWrite), with the bytes each stage allocates and whether a gen-0 collection ran in the opening.
// A third picker of one day makes its 42 days as empty boxes (CalendarOptions.Day), so that the share of the days' text shows.
internal static class DatePickerCost
{
    private const int Samples = 31;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("datepicker");
        report.Number("todo_items", 200);
        foreach ((bool range, bool boxDays, string name) in new[] { (false, false, "single_"), (true, false, "range_"), (false, true, "boxdays_") })
        {
            using var scene = new PickerScene(range, boxDays);
            var open = new Stages(Samples);
            var close = new Stages(Samples);
            int withGc = 0;
            for (int i = -3; i < Samples; i++)
            {
                int collections = GC.CollectionCount(0);
                Stage o = scene.Time(XylemUI.Key.F4, opens: true);
                bool collected = GC.CollectionCount(0) != collections;
                Stage c = scene.Time(XylemUI.Key.Escape, opens: false);
                if (i >= 0)
                {
                    open.Add(i, o);
                    close.Add(i, c);
                    withGc += collected ? 1 : 0;
                }
            }

            open.Write(report, name + "open_");
            close.Write(report, name + "close_");
            report.Number(name + "open_frames_with_gen0_gc", withGc);
            report.Number(name + "popup_nodes", scene.PopupNodes);

            // How many times the layout ran each node's algorithm or measure function in one opening's frame: the figures that
            // explain the layout stage (docs/benchmarks/l15-measure-cache.md counts the same way).
            LayoutRuns runs = scene.CountOpening();
            report.Number(name + "open_layout_runs", runs.Runs);
            report.Number(name + "open_layout_runs_outside_popup", runs.Runs - runs.PopupRuns);
            report.Number(name + "open_grid_nodes", runs.GridNodes);
            report.Number(name + "open_grid_runs", runs.GridRuns);
            report.Number(name + "open_leaf_nodes", runs.LeafNodes);
            report.Number(name + "open_leaf_runs", runs.LeafRuns);
            report.Number(name + "open_other_runs", runs.PopupRuns - runs.GridRuns - runs.LeafRuns);
            report.Number(name + "open_most_runs_of_a_node", runs.MostRuns);
        }

        return 0;
    }

    // Opens and closes the calendar of the picker of one day n times, for a profile of the opening (the layout stage's share).
    public static int Profile(int opens)
    {
        UiThread.Initialize();
        using var scene = new PickerScene(range: false, boxDays: false);
        for (int i = 0; i < opens; i++)
        {
            _ = scene.Time(XylemUI.Key.F4, opens: true);
            _ = scene.Time(XylemUI.Key.Escape, opens: false);
        }

        return 0;
    }

    // The bytes of the parts of a closing (JIT or NativeAOT): the focus leaving the field for the next stop and coming back to it,
    // with no popup, beside the closing by Esc, whose last step gives the focus back to the field.
    public static int CloseParts(int rounds)
    {
        UiThread.Initialize();
        using var report = new Report("datepicker-close-parts");
        using var scene = new PickerScene(range: false, boxDays: false);
        for (int i = 0; i < 10; i++)
        {
            _ = scene.Time(XylemUI.Key.F4, opens: true);
            _ = scene.Time(XylemUI.Key.Escape, opens: false);
            _ = scene.FocusAwayAndBack();
        }

        long close = 0;
        long away = 0;
        long back = 0;
        for (int i = 0; i < rounds; i++)
        {
            _ = scene.Time(XylemUI.Key.F4, opens: true);
            close += scene.Time(XylemUI.Key.Escape, opens: false).KeyBytes;
            (long a, long b) = scene.FocusAwayAndBack();
            (away, back) = (away + a, back + b);
        }

        report.Number("close_key_bytes", (double)close / rounds);
        report.Number("focus_away_bytes", (double)away / rounds);
        report.Number("focus_back_bytes", (double)back / rounds);
        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    // The layout's runs in one opening: all of them, those of the popup's nodes, and those of its grids and its leaves.
    private readonly record struct LayoutRuns(int Runs, int PopupRuns, int GridNodes, int GridRuns, int LeafNodes, int LeafRuns, int MostRuns);

    // One opening or closing: the microseconds and the bytes of the key, the layout pass, and the rest of the frame.
    private readonly record struct Stage(double KeyUs, double LayoutUs, double DrawUs, long KeyBytes, long LayoutBytes, long DrawBytes);

    // The samples of one kind of stage: the medians of the times, and the bytes of the last sample (the same in each, as the scene
    // makes the same popup each time).
    private sealed class Stages(int samples)
    {
        private readonly double[] _key = new double[samples];
        private readonly double[] _layout = new double[samples];
        private readonly double[] _draw = new double[samples];
        private readonly double[] _whole = new double[samples];
        private Stage _last;

        public void Add(int i, Stage stage)
        {
            (_key[i], _layout[i], _draw[i]) = (stage.KeyUs, stage.LayoutUs, stage.DrawUs);
            _whole[i] = stage.KeyUs + stage.LayoutUs + stage.DrawUs;
            _last = stage;
        }

        public void Write(Report report, string prefix)
        {
            report.Number(prefix + "key_us_p50", Median(_key));
            report.Number(prefix + "layout_us_p50", Median(_layout));
            report.Number(prefix + "draw_stage_us_p50", Median(_draw));
            report.Number(prefix + "frame_us_p50", Median(_whole));
            report.Number(prefix + "frame_us_max", _whole.Max());
            report.Number(prefix + "key_bytes", _last.KeyBytes);
            report.Number(prefix + "layout_bytes", _last.LayoutBytes);
            report.Number(prefix + "draw_stage_bytes", _last.DrawBytes);
        }
    }

    // The picker over the todo sample, its field focused.
    private sealed class PickerScene : IDisposable
    {
        // A day as an empty box of the size of the default day's text, so that the opening's cost without the 42 days' text shows.
        private static readonly CalendarDatePickerOptions BoxDays = new()
        {
            Calendar = new CalendarOptions { Day = static (_, _) => Box().Width(16).Height(16) },
        };

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private NodeHandle _field;

        public PickerScene(bool range, bool boxDays)
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            var model = new TodoModel();
            var day = new DateOnly(2026, 6, 15);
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
                        Element picker = range
                            ? CalendarDatePicker(Signal.Create<DateRange?>(new DateRange(day, day.AddDays(5))))
                            : CalendarDatePicker(Signal.Create<DateOnly?>(day), boxDays ? BoxDays : null);
                        return Column(picker, TodoApp.Todo(model));
                    }

                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Window).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            // The window is active, so that the focus moves; the field is the first stop of Tab.
            _input.SetActive(true);
            _frames.Resize(new Size(800, 600), 1);
            _frames.RunFrame();
            _ = _tree.MainWindow.Focus.MoveInTabOrder(backward: false);
            _field = _tree.MainWindow.Focus.Focused;
            _frames.RunFrame();
        }

        // The nodes of the open popup, the last time it opened.
        public int PopupNodes { get; private set; }

        // The bytes of the focus moving from the field to the next stop, and of it coming back, each with its frame.
        public (long Away, long Back) FocusAwayAndBack()
        {
            long start = GC.GetAllocatedBytesForCurrentThread();
            _ = _tree.MainWindow.Focus.MoveInTabOrder(backward: false);
            _frames.RunFrame();
            long moved = GC.GetAllocatedBytesForCurrentThread();
            if (_tree.MainWindow.Focus.Focused == _field)
            {
                throw new InvalidOperationException("Tab did not leave the field.");
            }

            _ = _tree.MainWindow.Focus.Focus(_field);
            _frames.RunFrame();
            return (moved - start, GC.GetAllocatedBytesForCurrentThread() - moved);
        }

        // Opens the calendar once with each run of a node's layout counted, and closes it.
        public LayoutRuns CountOpening()
        {
            var runs = new Dictionary<NodeHandle, int>();
            _tree.LayoutRunHook = node => runs[node] = runs.GetValueOrDefault(node) + 1;
            _ = Time(XylemUI.Key.F4, opens: true);
            _tree.LayoutRunHook = null;
            NodeHandle top = _tree.MainWindow.Focus.Focused;
            while (!_tree.Nodes.GetRef(top).Parent.IsNone)
            {
                top = _tree.Nodes.GetRef(top).Parent;
            }

            var popup = new HashSet<NodeHandle>();
            Collect(top, popup);
            (int all, int inPopup, int grids, int gridRuns, int leaves, int leafRuns, int most) = (0, 0, 0, 0, 0, 0, 0);
            foreach ((NodeHandle node, int count) in runs)
            {
                all += count;
                most = Math.Max(most, count);
                if (!popup.Contains(node))
                {
                    continue;
                }

                inPopup += count;
                if (_tree.Nodes.GetRef(node).Layout.Style.Algorithm is LayoutAlgorithm.Grid)
                {
                    (grids, gridRuns) = (grids + 1, gridRuns + count);
                }
                else if (_tree.Nodes.GetRef(node).FirstChild.IsNone)
                {
                    (leaves, leafRuns) = (leaves + 1, leafRuns + count);
                }
            }

            _ = Time(XylemUI.Key.Escape, opens: false);
            return new LayoutRuns(all, inPopup, grids, gridRuns, leaves, leafRuns, most);
        }

        // The stages of a key on the field (F4) or in the popup (Esc) and the frame after it.
        public Stage Time(Key key, bool opens)
        {
            long bytes0 = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            long keyed = Stopwatch.GetTimestamp();
            long bytes1 = GC.GetAllocatedBytesForCurrentThread();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            long bytes2 = GC.GetAllocatedBytesForCurrentThread();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            long bytes3 = GC.GetAllocatedBytesForCurrentThread();

            // A key that did not open or close the popup, or an opening that left the focus outside its grid, would time nothing.
            NodeHandle focused = _tree.MainWindow.Focus.Focused;
            if (opens && (_tree.MainWindow.Popups.Count != 1 || _tree.MainWindow.Popups.PopupContaining(focused) is null))
            {
                throw new InvalidOperationException("F4 did not open the calendar with the focus in it.");
            }

            if (!opens && (_tree.MainWindow.Popups.Count != 0 || focused != _field))
            {
                throw new InvalidOperationException("Esc did not close the calendar and focus the field.");
            }

            if (opens)
            {
                PopupNodes = CountPopupNodes(focused);
            }

            return new Stage(
                Stopwatch.GetElapsedTime(start, keyed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(keyed, laidOut).TotalMicroseconds,
                Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds,
                bytes1 - bytes0,
                bytes2 - bytes1,
                bytes3 - bytes2
            );
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // The nodes under the root of the popup a node is in.
        private int CountPopupNodes(NodeHandle inside)
        {
            NodeHandle top = inside;
            while (!_tree.Nodes.GetRef(top).Parent.IsNone)
            {
                top = _tree.Nodes.GetRef(top).Parent;
            }

            return Count(top);
        }

        private void Collect(NodeHandle node, HashSet<NodeHandle> into)
        {
            _ = into.Add(node);
            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                Collect(child, into);
            }
        }

        private int Count(NodeHandle node)
        {
            int count = 1;
            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                count += Count(child);
            }

            return count;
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
