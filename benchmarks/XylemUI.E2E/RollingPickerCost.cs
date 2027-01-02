using System.Diagnostics;
using System.Numerics;
using Todo;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a date picker and a time picker (row B12, design §13.1, "The date and time group", "What to measure": the frame that
// opens the popup, and the rolling column's scroll frame): a date picker of 2026-06-15 and a time picker of 13:05, each at the top
// left over the todo sample with 200 items, in the "en" locale, in a window of 800 x 600 with text and no GPU. F4 on the focused
// field opens the popup and Esc closes it; with it open, in each column in turn, Up and Down move the column one row, which moves its
// rows round the ring and the selection, and the wheel over it moves it by a notch (100) or by deltas added up (50); in the columns
// that loop, a jump of the scroll position near either end (as a long fling's) moves it back to the middle by whole rings, which moves
// every row. The pickers are the ones with no look, whose columns take their width from their items, and then the Fluent ones under a
// light theme, whose columns have a width of their own (row B14); the first opening of each is reported alone, and so is a run of Up in
// the year column through years that were not shown before (new). Each is timed in four stages: the input, the materialization and the layout pass, the accessibility tree's update (with
// --a11y-tree, the tree alone, handed to no adapter, as the form scene), and the rest of the frame, with the bytes each stage
// allocates. A step that does not move the column's position, a column that no wheel moves, a jump that is not moved back, and an
// opening that does not focus the column, throw (a wheel at the end of a column that does not loop moves nothing, as at AM).
internal static class RollingPickerCost
{
    private const int Samples = 31;
    private const int Steps = 101;

    // Fewer than the 100 years before today's, and more than the rows that show.
    private const int NewSteps = 61;

    public static int Run(bool a11yTree)
    {
        UiThread.Initialize();
        using var report = new Report(a11yTree ? "rollingpicker-a11y-tree" : "rollingpicker");
        report.Number("todo_items", 200);
        foreach (
            (bool time, bool fluent, string name) in new[]
            {
                (false, false, "date_"),
                (true, false, "time_"),
                (false, true, "fluent_date_"),
                (true, true, "fluent_time_"),
            }
        )
        {
            using var scene = new PickerScene(time, fluent, a11yTree);
            var first = new Stages(1);
            var open = new Stages(Samples);
            var close = new Stages(Samples);
            int withGc = 0;
            for (int i = -3; i < Samples; i++)
            {
                int collections = GC.CollectionCount(0);
                Stage o = scene.Time(XylemUI.Key.F4, PickerScene.Kind.Opens);
                bool collected = GC.CollectionCount(0) != collections;
                Stage c = scene.Time(XylemUI.Key.Escape, PickerScene.Kind.Closes);
                if (i == -3)
                {
                    first.Add(0, o);
                }

                if (i >= 0)
                {
                    open.Add(i, o);
                    close.Add(i, c);
                    withGc += collected ? 1 : 0;
                }
            }

            first.Write(report, name + "first_open_");
            open.Write(report, name + "open_");
            close.Write(report, name + "close_");
            report.Number(name + "open_frames_with_gen0_gc", withGc);
            report.Number(name + "popup_nodes", scene.PopupNodes);

            // Each column's steps, from the first column to the last: Up and Down in turn, each crossing a row (Up first, so that the
            // day period's column, at PM, moves); the wheel up and down by a notch and by half of one (up first, for the same reason);
            // and in the first two columns, which loop, jumps near the start and near the end in turn.
            _ = scene.Time(XylemUI.Key.F4, PickerScene.Kind.Opens);
            for (int column = 0; column < 3; column++)
            {
                if (column > 0)
                {
                    scene.Key(XylemUI.Key.Right);
                }

                var step = new Stages(Steps);
                var wheel = new Stages(Steps);
                var jump = new Stages(Steps);
                for (int i = -10; i < Steps; i++)
                {
                    Stage s = scene.Time((i & 1) == 0 ? XylemUI.Key.Up : XylemUI.Key.Down, PickerScene.Kind.Steps);
                    if (i >= 0)
                    {
                        step.Add(i, s);
                    }
                }

                scene.Wheeled = 0;
                for (int i = -10; i < Steps; i++)
                {
                    Stage s = scene.Time(
                        default,
                        PickerScene.Kind.Wheels,
                        (i & 3) switch
                        {
                            0 => -100f,
                            1 => 100f,
                            2 => -50f,
                            _ => 50f,
                        }
                    );
                    if (i >= 0)
                    {
                        wheel.Add(i, s);
                    }
                }

                if (scene.Wheeled == 0)
                {
                    throw new InvalidOperationException($"No wheel moved the column {column}.");
                }

                string prefix = $"{name}column{column}_";
                step.Write(report, prefix + "step_");
                wheel.Write(report, prefix + "wheel_");
                if (column < 2)
                {
                    for (int i = -10; i < Steps; i++)
                    {
                        Stage s = scene.Time(default, PickerScene.Kind.Jumps, i & 1);
                        if (i >= 0)
                        {
                            jump.Add(i, s);
                        }
                    }

                    jump.Write(report, prefix + "jump_");
                }

                report.Number(prefix + "rows", scene.ColumnRows);
                if (!time && column == 2)
                {
                    var fresh = new Stages(NewSteps);
                    for (int i = 0; i < NewSteps; i++)
                    {
                        fresh.Add(i, scene.Time(XylemUI.Key.Up, PickerScene.Kind.Steps));
                    }

                    fresh.Write(report, prefix + "new_");
                }
            }

            _ = scene.Time(XylemUI.Key.Escape, PickerScene.Kind.Closes);
        }

        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    // One input's frame: the microseconds and the bytes of the input, the materialization and the layout pass, the accessibility
    // tree, and the rest of the frame.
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

    // The samples of one kind of frame: the medians of the times, the most of the whole with the sample that set it and its stages,
    // and the bytes of each stage, the most of the samples (a step that allocates in one sample shows).
    private sealed class Stages(int samples)
    {
        private readonly double[] _key = new double[samples];
        private readonly double[] _layout = new double[samples];
        private readonly double[] _a11y = new double[samples];
        private readonly double[] _draw = new double[samples];
        private readonly double[] _whole = new double[samples];
        private long _keyBytes;
        private long _layoutBytes;
        private long _a11yBytes;
        private long _drawBytes;

        public void Add(int i, Stage stage)
        {
            (_key[i], _layout[i], _a11y[i], _draw[i]) = (stage.KeyUs, stage.LayoutUs, stage.A11yUs, stage.DrawUs);
            _whole[i] = stage.KeyUs + stage.LayoutUs + stage.A11yUs + stage.DrawUs;
            _keyBytes = Math.Max(_keyBytes, stage.KeyBytes);
            _layoutBytes = Math.Max(_layoutBytes, stage.LayoutBytes);
            _a11yBytes = Math.Max(_a11yBytes, stage.A11yBytes);
            _drawBytes = Math.Max(_drawBytes, stage.DrawBytes);
        }

        public void Write(Report report, string prefix)
        {
            report.Number(prefix + "key_us_p50", Median(_key));
            report.Number(prefix + "layout_us_p50", Median(_layout));
            report.Number(prefix + "a11y_us_p50", Median(_a11y));
            report.Number(prefix + "draw_stage_us_p50", Median(_draw));
            report.Number(prefix + "frame_us_p50", Median(_whole));
            int most = Array.IndexOf(_whole, _whole.Max());
            report.Number(prefix + "frame_us_max", _whole[most]);
            report.Number(prefix + "frame_max_sample", most);
            report.Number(prefix + "frame_max_key_us", _key[most]);
            report.Number(prefix + "frame_max_layout_us", _layout[most]);
            report.Number(prefix + "frame_max_a11y_us", _a11y[most]);
            report.Number(prefix + "frame_max_draw_stage_us", _draw[most]);
            report.Number(prefix + "key_bytes_max", _keyBytes);
            report.Number(prefix + "layout_bytes_max", _layoutBytes);
            report.Number(prefix + "a11y_bytes_max", _a11yBytes);
            report.Number(prefix + "draw_stage_bytes_max", _drawBytes);
        }
    }

    // The picker over the todo sample, its field focused.
    private sealed class PickerScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly bool _a11y;
        private readonly NodeHandle _field;

        public PickerScene(bool time, bool fluent, bool a11y)
        {
            _a11y = a11y;
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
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

                    Element Window()
                    {
                        Signal<TimeOnly?> at = Signal.Create<TimeOnly?>(new TimeOnly(13, 5));
                        Signal<DateOnly?> on = Signal.Create<DateOnly?>(new DateOnly(2026, 6, 15));
                        Element picker = (time, fluent) switch
                        {
                            (true, true) => Fluent.TimePicker(at),
                            (true, false) => TimePicker(at),
                            (false, true) => Fluent.DatePicker(on),
                            _ => DatePicker(on),
                        };
                        return Column(picker, TodoApp.Todo(model));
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

            // The window is active, so that the focus moves; the field (the time's hour segment) is the first stop of Tab.
            _input.SetActive(true);
            _frames.Resize(new Size(800, 600), 1);
            _frames.RunFrame();
            if (a11y)
            {
                _tree.MainWindow.Accessibility.Start();
                _tree.MainWindow.Accessibility.Update();
            }

            _ = _tree.MainWindow.Focus.MoveInTabOrder(backward: false);
            _field = _tree.MainWindow.Focus.Focused;
            _frames.RunFrame();
        }

        public enum Kind
        {
            Opens,
            Closes,
            Steps,
            Wheels,
            Jumps,
        }

        // The nodes of the open popup, the last time it opened.
        public int PopupNodes { get; private set; }

        // The wheels that moved their column, counted since the count was set to 0.
        public int Wheeled { get; set; }

        // The rows of the focused column, the last time a step ran.
        public int ColumnRows { get; private set; }

        // A key and its frame, untimed.
        public void Key(Key key)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _frames.RunFrame();
        }

        // A key, a wheel of a delta over the focused column, or a jump of the focused column near its start (0) or its end (1); and
        // its frame, timed.
        public Stage Time(Key key, Kind kind, float value = 0)
        {
            NodeHandle column = _tree.MainWindow.Focus.Focused;
            ScrollState? scroll = _tree.ScrollStateOf(column);
            float before = scroll?.OffsetValue.Y ?? 0;
            (int x, int y) = kind == Kind.Wheels ? CenterOf(column) : default;
            float jumped = kind == Kind.Jumps ? JumpOffset(column, value == 0) : 0;
            long bytes0 = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            switch (kind)
            {
                case Kind.Wheels:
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
                            new Vector2(0, value)
                        )
                    );
                    break;
                case Kind.Jumps:
                    _ = scroll!.SetOffset(new Vector2(0, jumped));
                    break;
                default:
                    _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
                    break;
            }

            long keyed = Stopwatch.GetTimestamp();
            long bytes1 = GC.GetAllocatedBytesForCurrentThread();

            // The materialization and the layout pass, as the frame runs them (WindowFrames.RunFrame): the rows the columns make and
            // move are laid out here, and the scroll ranges the new boxes give are written, which the frame does after a layout pass
            // and skips when, as here, the pass has run before it.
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

            // A key that did not do what it is timed for would time nothing.
            NodeHandle focused = _tree.MainWindow.Focus.Focused;
            switch (kind)
            {
                case Kind.Opens when _tree.MainWindow.Popups.Count != 1 || _tree.ScrollStateOf(focused) is null:
                    throw new InvalidOperationException("F4 did not open the popup with the focus on a column.");
                case Kind.Closes when _tree.MainWindow.Popups.Count != 0 || focused != _field:
                    throw new InvalidOperationException("Esc did not close the popup and focus the field.");
                case Kind.Steps when scroll!.OffsetValue.Y == before:
                    throw new InvalidOperationException($"The key {key} did not move the column from {before}.");
                case Kind.Jumps when scroll!.OffsetValue.Y == jumped:
                    throw new InvalidOperationException($"The jump to {jumped} was not moved back.");
                case Kind.Opens:
                    PopupNodes = CountPopupNodes(focused);
                    break;
                case Kind.Steps or Kind.Wheels or Kind.Jumps:
                    Wheeled += kind == Kind.Wheels && scroll!.OffsetValue.Y != before ? 1 : 0;
                    ColumnRows = 0;
                    for (NodeHandle row = _tree.Nodes.GetRef(column).FirstChild; !row.IsNone; row = _tree.Nodes.GetRef(row).NextSibling)
                    {
                        ColumnRows++;
                    }

                    break;
            }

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

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // The offset that puts a column's third position, or its third from the end, in the middle of its viewport.
        private float JumpOffset(NodeHandle column, bool start)
        {
            IVirtualHost host = _tree.VirtualHostOf(column)!;
            float extent = host.FixedExtent!.Value;
            float view = _tree.Nodes.GetRef(column).Layout.Rect.Height;
            int position = start ? 2 : host.Count - 3;
            return (position * extent) - ((view - extent) / 2);
        }

        // A node's center in the window, as the test harness finds it: its place in each parent, less the parent's scroll.
        private (int X, int Y) CenterOf(NodeHandle node)
        {
            Rect rect = _tree.Nodes.GetRef(node).Layout.Rect;
            var point = new Vector2(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2));
            for (NodeHandle parent = _tree.Nodes.GetRef(node).Parent; !parent.IsNone; parent = _tree.Nodes.GetRef(parent).Parent)
            {
                Rect box = _tree.Nodes.GetRef(parent).Layout.Rect;
                point -= _tree.ScrollOffsetOf(parent);
                point += new Vector2(box.X, box.Y);
            }

            return ((int)MathF.Round(point.X), (int)MathF.Round(point.Y));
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
