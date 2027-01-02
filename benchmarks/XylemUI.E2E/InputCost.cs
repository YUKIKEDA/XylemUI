using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of delivering the pointer's input (row V1c, design §7, "Pointer input"), with no GPU: a move over a leaf at the end of a
// chain of nested boxes, each with a move handler in both phases, through a route of depth 1 and of 50; and a move between two leaves
// that changes the hover (a leave and an enter, and the hovered state of the leaves). The display list is built once, as a frame
// builds it; the moves change nothing that asks for a frame, so each one is the input's work alone. `scoped` adds the handlers in a
// scope, as the component API does (row V1d, design §2.13): each call enters it and leaves it. A click is a press and a release
// on the first leaf, whose click handler counts. A wheel (row V2) is routed from a leaf in a scroll container 300 high whose content
// is 3,000 high, alternately down and up by 50 pixels, so that each one moves the container's scroll position (design §3.4.1). A key
// (row K1a) is routed from a focused leaf at the end of a chain of depth 1 and 50, each box with a key handler in both phases; a Tab
// walks a tree of 10,101 nodes whose 10,000 leaves are focusable (design §7.1), whose root is also disabled and enabled again (row
// K1b). A key that scrolls moves a scroll container from a focused leaf in it, and Enter makes a click from that leaf. A pen's move goes
// through the same chains as the mouse's; a touch's tap is a down, an up, and the end of the touch on the first leaf; and a pen's move
// brings 8 coalesced points that the first leaf's handler reads (row I1a, design §7, "Touch and pen"). The tap also goes through
// 50 boxes, which a press looks up for a long press's handler, and under a long press's handler, whose timer each press starts and
// each release stops (row I2, design §7, "Gestures"). A touch's drag moves the wheel's
// scroll container 1 pixel up and down by turns; a fling's frame moves a container 100,000 high one step of a fling at 8,000 pixels a
// second; and a frame reads its time from the system's clock (row I1b). The wheel's container also lets its content zoom, at 1.5:
// a wheel scrolls it, a wheel with Ctrl zooms it out and in by turns, and a frame steps the factor's flow after a pinch (row I2). The text field's typing, word move, blink, and drag are in
// TextFieldCost (row P02b). A group's hover change (row P02d5, design §2.13, "親の状態に従う子の見た目") moves between two leaves that
// are state groups' marks with no look of their own, over their padding, each holding a child with a group hovered look; its control
// is the same move between leaves with a hovered look of their own. Both count the leaves' enters, so that each move is checked to
// change the hover.
internal static class InputCost
{
    private const int Moves = 10_000;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("input");
        foreach (bool scoped in new[] { false, true })
        {
            string suffix = scoped ? "_scoped" : string.Empty;
            foreach (int depth in new[] { 1, 50 })
            {
                using var chain = new Chain(depth, scoped);
                report.Number($"us_per_move_depth_{depth}{suffix}_p50", Median(21, () => chain.Time(changeHover: false)));
                report.Number($"handlers_per_move_depth_{depth}{suffix}", chain.HandlersPerMove);
            }

            using var hover = new Chain(1, scoped);
            report.Number($"us_per_hover_change{suffix}_p50", Median(21, () => hover.Time(changeHover: true)));
            report.Number($"us_per_click{suffix}_p50", Median(21, hover.TimeClicks));
        }

        foreach (bool group in new[] { false, true })
        {
            using var counted = new Chain(1, scoped: false, countEnters: true, group: group);
            string name = group ? "us_per_group_hover_change_p50" : "us_per_hover_change_counted_p50";
            report.Number(name, Median(21, () => counted.Time(changeHover: true)));
            report.Number(group ? "group_hover_marks_dependents" : "hover_counted_leaves", counted.Dependents);
        }

        foreach (int depth in new[] { 1, 50 })
        {
            using var pens = new Chain(depth, scoped: false);
            report.Number($"us_per_pen_move_depth_{depth}_p50", Median(21, () => pens.Time(changeHover: false, PointerType.Pen)));
        }

        using (var taps = new Chain(1, scoped: false))
        {
            report.Number("us_per_touch_tap_p50", Median(21, taps.TimeTaps));
        }

        // A press looks up its route for a handler of a long press before it waits for one (row I2): through 50 boxes with none.
        using (var deepTaps = new Chain(50, scoped: false))
        {
            report.Number("us_per_touch_tap_depth_50_p50", Median(21, deepTaps.TimeTaps));
        }

        // With a long press's handler on the root, each press also starts the window's timer of 500 ms and each release stops it.
        using (var heldTaps = new Chain(1, scoped: false, longPress: true))
        {
            report.Number("us_per_touch_tap_long_press_p50", Median(21, heldTaps.TimeTaps));
        }

        using (var points = new Chain(1, scoped: false, readPoints: true))
        {
            report.Number("us_per_pen_move_8_points_p50", Median(21, points.TimePoints));
        }

        using var wheel = new WheelScroll();
        report.Number("us_per_wheel_p50", Median(21, wheel.Time));
        report.Number("us_per_touch_drag_move_p50", Median(21, wheel.TimeDrag));
        report.Number("us_per_touchpad_pan_update_p50", Median(21, wheel.TimePan));
        using (var fling = new WheelScroll(100_000))
        {
            report.Number("us_per_fling_frame_p50", Median(21, fling.TimeFling));
        }

        // The same container letting its content zoom, at 1.5 (row I2): a wheel that scrolls it, the wheel with Ctrl that zooms it,
        // and a frame's step of the factor's flow after a pinch.
        using (var zoomed = new WheelScroll(zoom: true))
        {
            report.Number("us_per_wheel_zoom_box_p50", Median(21, zoomed.Time));
            report.Number("us_per_ctrl_wheel_zoom_p50", Median(21, zoomed.TimeCtrlWheel));
            report.Number("us_per_zoom_fling_frame_p50", Median(21, zoomed.TimeZoomFling));
        }

        report.Number("us_per_frame_time_read_p50", Median(21, TimeFrameClock));
        foreach (int depth in new[] { 1, 50 })
        {
            using var keys = new KeyChain(depth);
            report.Number($"us_per_key_depth_{depth}_p50", Median(21, keys.Time));
            report.Number($"key_handlers_per_key_depth_{depth}", keys.HandlersPerKey);
        }

        using (var tabs = new TabTree(transient: false))
        {
            report.Number("us_per_tab_10101_nodes_p50", Median(21, tabs.Time));
            report.Number("us_per_disabled_change_10101_nodes_p50", Median(21, tabs.TimeDisabled));
        }

        using (var tabs = new TabTree(transient: true))
        {
            report.Number("us_per_tab_10101_nodes_transient_p50", Median(21, tabs.Time));
        }

        using var keyScroll = new KeyScroll();
        report.Number("us_per_scroll_key_p50", Median(21, keyScroll.TimeScroll));
        report.Number("us_per_key_click_p50", Median(21, keyScroll.TimeClick));
        using (var window = new SmallWindow())
        {
            report.Number("us_per_plain_key_p50", Median(21, () => window.Time(Key.J)));
            report.Number("us_per_tab_2_leaves_p50", Median(21, () => window.Time(Key.Tab)));
            report.Number("us_per_f6_p50", Median(21, () => window.Time(Key.F6)));
        }

        using (var window = new SmallWindow(view: true))
        {
            report.Number("us_per_view_plain_key_p50", Median(21, () => window.TimeAsked(Key.J, KeyModifiers.None, taken: false)));
            report.Number("us_per_view_tab_p50", Median(21, () => window.TimeAsked(Key.Tab, KeyModifiers.None, taken: false)));
            report.Number("us_per_view_f6_p50", Median(21, () => window.TimeAsked(Key.F6, KeyModifiers.None, taken: false)));
            report.Number("us_per_view_bound_key_p50", Median(21, () => window.TimeAsked(Key.S, KeyModifiers.Control, taken: true)));
            report.Number("us_per_view_enter_and_leave_p50", Median(21, window.TimeEnterAndLeave));

            // A key a web view reports is read by a hidden window of Win32 first, with the modifiers held and the character (row WV1).
            using var reader = new Win32Window("XylemUI view keys", 200, 100);
            report.Number("us_per_view_read_plain_key_p50", Median(21, () => window.TimeReadAndAsked(reader, 'J', Key.J)));
            report.Number("us_per_view_read_f6_p50", Median(21, () => window.TimeReadAndAsked(reader, 0x75, Key.F6)));
        }

        TextFieldCost.Run(report);
        return 0;
    }

    // The microseconds of one read of the frame's time from the system's clock (WindowFrames.RunFrame), 10,000 reads.
    private static double TimeFrameClock()
    {
        TimeSpan last = default;
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < Moves; i++)
        {
            last = TimeProvider.System.GetElapsedTime(0);
        }

        double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / Moves;
        return last == default ? -1 : microseconds;
    }

    private static double Median(int samples, Func<double> sample)
    {
        var values = new double[samples];
        for (int i = 0; i < samples; i++)
        {
            values[i] = sample();
        }

        Array.Sort(values);
        return values[samples / 2];
    }

    // A window of 400 x 300 whose root holds a chain of nested boxes of the depth asked for, and two 10 x 10 leaves at its end.
    private sealed class Chain : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly bool _readPoints;
        private readonly bool _countEnters;
        private readonly bool _group;
        private readonly bool _longPress;
        private WindowInput _input = null!;
        private int _enters;
        private ScopeHandle _scope;
        private int _handled;
        private int _moves;
        private int _clicks;
        private int _points;

        public Chain(int depth, bool scoped, bool readPoints = false, bool countEnters = false, bool group = false, bool longPress = false)
        {
            _longPress = longPress;
            _readPoints = readPoints;
            _countEnters = countEnters;
            _group = group;
            var tree = new UiTree();
            if (scoped)
            {
                _scope = Scope.Create(() => _input = Build(tree, depth));
            }
            else
            {
                _input = Build(tree, depth);
            }
        }

        public double HandlersPerMove => (double)_handled / _moves;

        // The marks' counts of dependents, summed (2 for the group's chain), or the leaves for the control.
        public int Dependents { get; private set; }

        // The microseconds of one move: over the first leaf, or alternately over each when the hover changes. Moves as many before,
        // unmeasured.
        public double Time(bool changeHover, PointerType type = PointerType.Mouse)
        {
            _handled = 0;
            _moves = 0;
            Move(changeHover, type);
            _enters = 0;
            long start = Stopwatch.GetTimestamp();
            Move(changeHover, type);
            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
            if (_countEnters && _enters != InputCost.Moves)
            {
                throw new InvalidOperationException($"The leaves counted {_enters} enters of {InputCost.Moves} moves.");
            }

            return microseconds;
        }

        // The microseconds of one click, a press and a release on the first leaf. Clicks as many before, unmeasured.
        public double TimeClicks()
        {
            Click();
            long start = Stopwatch.GetTimestamp();
            Click();
            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
            if (_clicks != 2 * InputCost.Moves)
            {
                throw new InvalidOperationException($"The leaf counted {_clicks} clicks of {2 * InputCost.Moves}.");
            }

            _clicks = 0;
            return microseconds;
        }

        // The microseconds of one touch's tap on the first leaf: its down, its up, which clicks, and its end. Taps as many before,
        // unmeasured.
        public double TimeTaps()
        {
            Tap();
            long start = Stopwatch.GetTimestamp();
            Tap();
            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
            if (_clicks != 2 * InputCost.Moves)
            {
                throw new InvalidOperationException($"The leaf counted {_clicks} taps of {2 * InputCost.Moves}.");
            }

            _clicks = 0;
            return microseconds;
        }

        // The microseconds of one pen's move over the first leaf with 8 coalesced points, which its handler reads. Moves as many
        // before, unmeasured.
        public double TimePoints()
        {
            _points = 0;
            MovePen(8);
            long start = Stopwatch.GetTimestamp();
            MovePen(8);
            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
            if (_points != 2 * 8 * InputCost.Moves)
            {
                throw new InvalidOperationException($"The leaf read {_points} points of {2 * 8 * InputCost.Moves}.");
            }

            return microseconds;
        }

        public void Dispose()
        {
            if (!_scope.IsNone)
            {
                Scope.Dispose(_scope);
            }

            _atlas.Dispose();
        }

        private WindowInput Build(UiTree tree, int depth)
        {
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle parent = root;
            PointerHandler count = (in PointerEvent _) => _handled++;
            if (_longPress)
            {
                tree.AddPointerHandler(root, PointerEventKind.LongPress, EventPhase.Bubble, count);
            }

            for (int i = 0; i < depth - 1; i++)
            {
                NodeHandle box = tree.CreateNode(new LayoutStyle { Width = Length.Px(300), Height = Length.Px(200) });
                tree.AppendChild(parent, box);
                tree.AddPointerHandler(box, PointerEventKind.Move, EventPhase.Capture, count);
                tree.AddPointerHandler(box, PointerEventKind.Move, EventPhase.Bubble, count);
                parent = box;
            }

            foreach (float x in new[] { 0f, 20f })
            {
                NodeHandle leaf = tree.CreateNode(
                    new LayoutStyle
                    {
                        Position = Position.Absolute,
                        Inset = new EdgeInsets<LengthPercentageAuto>(
                            LengthPercentageAuto.Px(x),
                            LengthPercentageAuto.Px(0),
                            LengthPercentageAuto.Auto,
                            LengthPercentageAuto.Auto
                        ),
                        Width = Length.Px(10),
                        Height = Length.Px(10),
                    }
                );
                tree.AppendChild(parent, leaf);
                tree.AddPointerHandler(leaf, PointerEventKind.Move, EventPhase.Capture, count);
                tree.AddPointerHandler(leaf, PointerEventKind.Move, EventPhase.Bubble, count);
                if (_countEnters)
                {
                    tree.AddPointerHandler(leaf, PointerEventKind.Enter, EventPhase.Bubble, (in PointerEvent _) => _enters++);
                }

                if (_group)
                {
                    // The mark's child is away from the point the moves aim at, so that they hover the mark over its padding.
                    var key = new StateGroup();
                    tree.SetStateGroup(leaf, key);
                    NodeHandle child = tree.CreateNode(
                        new LayoutStyle
                        {
                            Position = Position.Absolute,
                            Inset = new EdgeInsets<LengthPercentageAuto>(
                                LengthPercentageAuto.Px(8),
                                LengthPercentageAuto.Px(8),
                                LengthPercentageAuto.Auto,
                                LengthPercentageAuto.Auto
                            ),
                            Width = Length.Px(2),
                            Height = Length.Px(2),
                        }
                    );
                    tree.AppendChild(leaf, child);
                    tree.SetGroupStyle(child, key, PseudoState.Hovered, new PaintStyle { Background = Color.FromRgb(0xE8E8E8) });
                    Dependents += tree.Nodes.GetRef(leaf).Input!.GroupDependents;
                }
                else
                {
                    tree.SetHoveredStyle(leaf, new PaintStyle { Background = Color.FromRgb(0xE8E8E8) });
                    Dependents++;
                }

                if (x == 0)
                {
                    tree.AddPointerHandler(leaf, PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent _) => _clicks++);
                    if (_readPoints)
                    {
                        tree.AddPointerHandler(leaf, PointerEventKind.Move, EventPhase.Bubble, (in PointerEvent e) =>
                            _points += e.GetIntermediatePoints().Length
                        );
                    }
                }
            }

            var frames = new WindowFrames(tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            frames.Resize(new Size(400, 300), 1);
            return new WindowInput(tree, frames, new NoPlatform());
        }

        private void Click()
        {
            for (int i = 0; i < InputCost.Moves; i++)
            {
                _input.Handle(
                    new PointerInput(PointerInputKind.Down, 5, 5, PointerButton.Left, PointerButtons.Left, 0, 1, TimeSpan.Zero, PointerType.Mouse)
                );
                _input.Handle(
                    new PointerInput(PointerInputKind.Up, 5, 5, PointerButton.Left, PointerButtons.None, 0, 1, TimeSpan.Zero, PointerType.Mouse)
                );
            }
        }

        private void Move(bool changeHover, PointerType type)
        {
            int id = type == PointerType.Mouse ? 0 : 1;
            for (int i = 0; i < InputCost.Moves; i++)
            {
                int x = changeHover && (i & 1) == 1 ? 25 : 5;
                _input.Handle(new PointerInput(PointerInputKind.Move, x, 5, PointerButton.None, 0, 0, 0, TimeSpan.Zero, type, PointerId: id));
                _moves++;
            }
        }

        private void Tap()
        {
            for (int i = 0; i < InputCost.Moves; i++)
            {
                _input.Handle(Touch(PointerInputKind.Down, PointerButton.Left, PointerButtons.Left));
                _input.Handle(Touch(PointerInputKind.Up, PointerButton.Left, PointerButtons.None));
                _input.Handle(Touch(PointerInputKind.Leave, PointerButton.None, PointerButtons.None));
            }
        }

        private static PointerInput Touch(PointerInputKind kind, PointerButton button, PointerButtons buttons) =>
            new(kind, 5, 5, button, buttons, 0, 1, TimeSpan.Zero, PointerType.Touch, PointerId: 1, Pressure: buttons == 0 ? 0 : 0.5f);

        private void MovePen(int points)
        {
            for (int i = 0; i < InputCost.Moves; i++)
            {
                _input.Handle(
                    new PointerInput(
                        PointerInputKind.Move,
                        5,
                        5,
                        PointerButton.None,
                        0,
                        0,
                        0,
                        TimeSpan.Zero,
                        PointerType.Pen,
                        PointerId: 1,
                        HistoryCount: points
                    )
                );
            }
        }
    }

    // A window of 400 x 300 whose root is a scroll container as large, holding a column 3,000 high of one box 10 high.
    private sealed class WheelScroll : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly WindowInput _input;
        private readonly ScrollState _state;

        // The time of the pinches of TimeZoomFling, which goes on from one to the next so that each one's speed is its own.
        private double _clock;

        public WheelScroll(float height = 3_000, bool zoom = false)
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle { OverflowY = Overflow.Scroll });
            NodeHandle content = tree.CreateNode(new LayoutStyle { Height = Length.Px(height) });
            NodeHandle leaf = tree.CreateNode(new LayoutStyle { Height = Length.Px(10) });
            tree.AppendChild(root, content);
            tree.AppendChild(content, leaf);
            var frames = new WindowFrames(tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            frames.Resize(new Size(400, 300), 1);
            _input = new WindowInput(tree, frames, new NoPlatform());
            _state = tree.ScrollStateFor(root);
            if (zoom)
            {
                tree.SetZoom(root, 0.5f, 4);
                _state.ZoomTo(1.5f, System.Numerics.Vector2.Zero);
            }
        }

        // The microseconds of one wheel that moves the position. Wheels as many before, unmeasured.
        public double Time()
        {
            Turn(KeyModifiers.None);
            long start = Stopwatch.GetTimestamp();
            Turn(KeyModifiers.None);
            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
            if (_state.OffsetValue.Y != 0)
            {
                throw new InvalidOperationException($"The wheels left the position at {_state.OffsetValue.Y}.");
            }

            return microseconds;
        }

        // The microseconds of one wheel with Ctrl that zooms the container about (5, 5), out and in by turns, which moves the position
        // too. Wheels as many before, unmeasured.
        public double TimeCtrlWheel()
        {
            Turn(KeyModifiers.Control);
            long start = Stopwatch.GetTimestamp();
            Turn(KeyModifiers.Control);
            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
            if (Math.Abs(_state.ZoomValue - 1.5f) > 0.001f)
            {
                throw new InvalidOperationException($"The wheels left the factor at {_state.ZoomValue}.");
            }

            _state.ZoomTo(1.5f, System.Numerics.Vector2.Zero);
            _state.ScrollTo(default);
            return microseconds;
        }

        // The microseconds of one frame's step of the factor's flow after a pinch released at a scale of 20 a second, 0.01 ms apart
        // so that it does not end. Steps as many before, unmeasured.
        public double TimeZoomFling()
        {
            double t = _clock += 10_000;
            Finger(PointerInputKind.Down, 1, 100, t);
            Finger(PointerInputKind.Down, 2, 200, t);
            Finger(PointerInputKind.Move, 2, 220, t + 10);
            Finger(PointerInputKind.Move, 1, 80, t + 20);
            Finger(PointerInputKind.Move, 2, 240, t + 30);
            Finger(PointerInputKind.Up, 2, 240, t + 30);
            Finger(PointerInputKind.Leave, 2, 240, t + 30);
            Finger(PointerInputKind.Up, 1, 80, t + 30);
            Finger(PointerInputKind.Leave, 1, 80, t + 30);
            var time = TimeSpan.FromMilliseconds(t + 30);
            for (int i = 0; i < InputCost.Moves; i++)
            {
                time += TimeSpan.FromMilliseconds(0.01);
                _ = _input.AdvanceFlings(time);
            }

            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < InputCost.Moves; i++)
            {
                time += TimeSpan.FromMilliseconds(0.01);
                if (!_input.AdvanceFlings(time))
                {
                    throw new InvalidOperationException("The factor's flow ended.");
                }
            }

            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
            _state.ZoomTo(1.5f, System.Numerics.Vector2.Zero);
            _state.ScrollTo(default);
            return microseconds;
        }

        // The microseconds of one move of a touch that drags the container, 1 pixel up and down by turns. Moves as many before,
        // unmeasured. The drag starts with a move of 50 up and a move of 10, and ends with a slow release, which does not fling.
        public double TimeDrag()
        {
            Touch(PointerInputKind.Down, 150, 0);
            Touch(PointerInputKind.Move, 100, 1);
            Touch(PointerInputKind.Move, 90, 2);
            Drag(90);
            long start = Stopwatch.GetTimestamp();
            Drag(90);
            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
            Touch(PointerInputKind.Up, 90, 1_000);
            Touch(PointerInputKind.Leave, 90, 1_000);
            if (_state.OffsetValue.Y != 10)
            {
                throw new InvalidOperationException($"The drag left the position at {_state.OffsetValue.Y}.");
            }

            _state.ScrollTo(default);
            return microseconds;
        }

        // The microseconds of one update of a touchpad's pan that the container took, 1 pixel up and down by turns (row I1c). Updates
        // as many before, unmeasured. The pan starts with an update of 20 up, past the slop, and an update of 10, and ends at once, so
        // slowly that it does not fling.
        public double TimePan()
        {
            Pan(PointerInputKind.PanStart, 0, 0);
            Pan(PointerInputKind.PanUpdate, -20, 1);
            Pan(PointerInputKind.PanUpdate, -10, 2);
            Panning();
            long start = Stopwatch.GetTimestamp();
            Panning();
            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
            Pan(PointerInputKind.PanEnd, 0, 1_000);
            if (_state.OffsetValue.Y != 10)
            {
                throw new InvalidOperationException($"The pan left the position at {_state.OffsetValue.Y}.");
            }

            _state.ScrollTo(default);
            return microseconds;
        }

        // The microseconds of one frame's step of a fling at 8,000 pixels a second, 0.05 ms apart so that it neither ends nor reaches
        // the end of the range. Steps as many before, unmeasured.
        public double TimeFling()
        {
            _state.ScrollTo(default);
            Touch(PointerInputKind.Down, 200, 0);
            for (int i = 1; i <= 10; i++)
            {
                Touch(PointerInputKind.Move, 200 - (10 * i), i);
            }

            Touch(PointerInputKind.Up, 100, 10);
            Touch(PointerInputKind.Leave, 100, 10);
            var time = TimeSpan.FromMilliseconds(10);
            for (int i = 0; i < InputCost.Moves; i++)
            {
                time += TimeSpan.FromMilliseconds(0.05);
                _ = _input.AdvanceFlings(time);
            }

            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < InputCost.Moves; i++)
            {
                time += TimeSpan.FromMilliseconds(0.05);
                if (!_input.AdvanceFlings(time))
                {
                    throw new InvalidOperationException("The fling ended.");
                }
            }

            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
            _state.ScrollTo(default);
            Touch(PointerInputKind.Down, 100, time.TotalMilliseconds + 1_000);
            Touch(PointerInputKind.Up, 100, time.TotalMilliseconds + 2_000);
            Touch(PointerInputKind.Leave, 100, time.TotalMilliseconds + 2_000);
            return microseconds;
        }

        public void Dispose() => _atlas.Dispose();

        private void Drag(int y)
        {
            for (int i = 0; i < InputCost.Moves; i++)
            {
                Touch(PointerInputKind.Move, (i & 1) == 0 ? y - 1 : y, 3);
            }
        }

        private void Panning()
        {
            for (int i = 0; i < InputCost.Moves; i++)
            {
                Pan(PointerInputKind.PanUpdate, (i & 1) == 0 ? -1 : 1, 3);
            }
        }

        private void Pan(PointerInputKind kind, float dy, double milliseconds) =>
            _input.Handle(
                new PointerInput(
                    kind,
                    5,
                    150,
                    PointerButton.None,
                    PointerButtons.None,
                    0,
                    0,
                    TimeSpan.FromMilliseconds(milliseconds),
                    PointerType.Touchpad,
                    new System.Numerics.Vector2(0, dy),
                    PointerId: 2
                )
            );

        private void Touch(PointerInputKind kind, int y, double milliseconds)
        {
            bool down = kind is PointerInputKind.Down or PointerInputKind.Move;
            _input.Handle(
                new PointerInput(
                    kind,
                    5,
                    y,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                    down ? PointerButtons.Left : PointerButtons.None,
                    0,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? 1 : 0,
                    TimeSpan.FromMilliseconds(milliseconds),
                    PointerType.Touch,
                    PointerId: 1,
                    Pressure: down ? 0.5f : 0
                )
            );
        }

        private void Turn(KeyModifiers modifiers)
        {
            for (int i = 0; i < InputCost.Moves; i++)
            {
                var delta = new System.Numerics.Vector2(0, (i & 1) == 0 ? 50 : -50);
                _input.Handle(
                    new PointerInput(PointerInputKind.Wheel, 5, 5, PointerButton.None, 0, modifiers, 0, TimeSpan.Zero, PointerType.Mouse, delta)
                );
            }
        }

        // A touch of a pinch on the container's line y = 150, at x.
        private void Finger(PointerInputKind kind, int id, int x, double milliseconds)
        {
            bool down = kind is PointerInputKind.Down or PointerInputKind.Move;
            _input.Handle(
                new PointerInput(
                    kind,
                    x,
                    150,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                    down ? PointerButtons.Left : PointerButtons.None,
                    0,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? 1 : 0,
                    TimeSpan.FromMilliseconds(milliseconds),
                    PointerType.Touch,
                    PointerId: id,
                    IsPrimary: id == 1,
                    Pressure: down ? 0.5f : 0
                )
            );
        }
    }

    // A window of 400 x 300 whose root holds a chain of nested boxes of the depth asked for, each with a key-down handler in both
    // phases, ending at a focusable leaf with the focus: a key goes through the whole chain (row K1a, design §7, "Keys and the focus").
    private sealed class KeyChain : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly WindowInput _input;
        private int _handled;
        private int _keys;

        public KeyChain(int depth)
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle node = root;
            KeyHandler count = (in KeyEvent _) => _handled++;
            for (int i = 0; i < depth; i++)
            {
                NodeHandle box = tree.CreateNode(new LayoutStyle { Width = Length.Px(300), Height = Length.Px(200) });
                tree.AppendChild(node, box);
                tree.AddKeyHandler(box, KeyEventKind.Down, EventPhase.Capture, count);
                tree.AddKeyHandler(box, KeyEventKind.Down, EventPhase.Bubble, count);
                node = box;
            }

            tree.SetFocusable(node, true);
            var frames = new WindowFrames(tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            frames.Resize(new Size(400, 300), 1);
            _input = new WindowInput(tree, frames, new NoPlatform());
            _input.SetActive(true);
            if (!tree.MainWindow.Focus.Focus(node))
            {
                throw new InvalidOperationException("The leaf of the chain did not take the focus.");
            }
        }

        public double HandlersPerKey => (double)_handled / _keys;

        // The microseconds of one key's down. Sends as many before, unmeasured.
        public double Time()
        {
            _handled = 0;
            _keys = 0;
            Press();
            long start = Stopwatch.GetTimestamp();
            Press();
            return Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
        }

        public void Dispose() => _atlas.Dispose();

        private void Press()
        {
            for (int i = 0; i < InputCost.Moves; i++)
            {
                _ = _input.Handle(new KeyInput(KeyEventKind.Down, Key.A, PhysicalKey.KeyA, default, KeyModifiers.None, false, TimeSpan.Zero));
                _keys++;
            }
        }
    }

    // A window of 400 x 300 whose root holds 100 rows of 100 focusable leaves, 10,101 nodes: each Tab walks the tree once (design
    // §7.1) and moves the focus to the next leaf, with its focus-out, focus-in, and states. With transient, the root anchors an open
    // popup of PopupShowMode.Transient of a box, whose content each walk goes through after the root's subtree (row PP1, design §7.3,
    // "Entering from the keyboard"); the box takes no focus, so that the Tabs, which wrap round the leaves, do not stay in the popup.
    private sealed class TabTree : IDisposable
    {
        private const int Tabs = 1_000;
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly WindowInput _input;
        private readonly UiTree _tree;
        private readonly ScopeHandle _scope;

        public TabTree(bool transient)
        {
            _tree = new UiTree();
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            for (int row = 0; row < 100; row++)
            {
                NodeHandle line = _tree.CreateNode(new LayoutStyle());
                _tree.AppendChild(root, line);
                for (int column = 0; column < 100; column++)
                {
                    NodeHandle leaf = _tree.CreateNode(new LayoutStyle { Width = Length.Px(2), Height = Length.Px(2) });
                    _tree.AppendChild(line, leaf);
                    _tree.SetFocusable(leaf, true);
                }
            }

            var frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            frames.Resize(new Size(400, 300), 1);
            _input = new WindowInput(_tree, frames, new NoPlatform());
            _input.SetActive(true);
            if (transient)
            {
                UiTree.Current = _tree;
                try
                {
                    _scope = Scope.Create(() =>
                        _ = PopupBlock.Create(
                            _tree,
                            root,
                            Signal.Create(true),
                            static () => Elements.Box().Width(10).Height(10),
                            new PopupOptions { ShowMode = PopupShowMode.Transient }
                        )
                    );
                }
                finally
                {
                    UiTree.Current = null;
                }

                frames.RunFrame();
                if (_tree.MainWindow.Popups.TransientCount != 1)
                {
                    throw new InvalidOperationException("The popup of Transient did not open.");
                }
            }
        }

        // The microseconds of one Tab. Tabs as many before, unmeasured.
        public double Time()
        {
            Tab();
            long start = Stopwatch.GetTimestamp();
            Tab();
            return Stopwatch.GetElapsedTime(start).TotalMicroseconds / Tabs;
        }

        // The microseconds of disabling the root and enabling it again, each of which sets the state of the 10,101 nodes (row K1b).
        // Times as many before, unmeasured.
        public double TimeDisabled()
        {
            const int Changes = 100;
            NodeHandle root = _tree.MainWindow.Root;
            for (int i = 0; i < Changes; i++)
            {
                _tree.SetDisabled(root, (i & 1) == 0);
            }

            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < Changes; i++)
            {
                _tree.SetDisabled(root, (i & 1) == 0);
            }

            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / Changes;
            if ((_tree.Nodes.GetRef(root).Pseudo & PseudoState.Disabled) != 0)
            {
                throw new InvalidOperationException("The root stayed disabled.");
            }

            return microseconds;
        }

        public void Dispose()
        {
            if (!_scope.IsNone)
            {
                Scope.Dispose(_scope);
            }

            _atlas.Dispose();
        }

        private void Tab()
        {
            for (int i = 0; i < Tabs; i++)
            {
                NodeHandle before = _tree.MainWindow.Focus.Focused;
                if (!_input.Handle(new KeyInput(KeyEventKind.Down, Key.Tab, PhysicalKey.Tab, default, KeyModifiers.None, false, TimeSpan.Zero)))
                {
                    throw new InvalidOperationException("Tab moved no focus.");
                }

                if (_tree.MainWindow.Focus.Focused == before)
                {
                    throw new InvalidOperationException("Tab left the focus where it was.");
                }
            }
        }
    }

    // A window of 400 x 300 whose root is a scroll container as large, holding a column 3,000 high with a focused leaf: Down and Up
    // alternate, each moving the position by 50 (row K1b, design §7, "Keyboard scrolling"). The leaf's Enter makes a click, as the
    // button's does.
    private sealed class KeyScroll : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly WindowInput _input;
        private readonly UiTree _tree;
        private readonly NodeHandle _root;
        private int _clicks;

        public KeyScroll()
        {
            _tree = new UiTree();
            _root = _tree.CreateNode(new LayoutStyle { OverflowY = Overflow.Scroll });
            NodeHandle content = _tree.CreateNode(new LayoutStyle { Height = Length.Px(3_000) });
            NodeHandle leaf = _tree.CreateNode(new LayoutStyle { Height = Length.Px(10) });
            _tree.AppendChild(_root, content);
            _tree.AppendChild(content, leaf);
            _tree.SetFocusable(leaf, true);
            _tree.AddKeyHandler(leaf, KeyEventKind.Down, EventPhase.Bubble, static (in KeyEvent e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.StopPropagation();
                    e.Input.ClickFromKey(e.CurrentNode, e.Timestamp);
                }
            });
            _tree.AddPointerHandler(leaf, PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent _) => _clicks++);
            var frames = new WindowFrames(_tree, _root, new NoTarget(), _atlas, new NoScheduler(), default);
            frames.Resize(new Size(400, 300), 1);
            _input = new WindowInput(_tree, frames, new NoPlatform());
            _input.SetActive(true);
            if (!_tree.MainWindow.Focus.Focus(leaf))
            {
                throw new InvalidOperationException("The leaf did not take the focus.");
            }
        }

        // The microseconds of one key that moves the position. Sends as many before, unmeasured.
        public double TimeScroll()
        {
            Press(scroll: true);
            long start = Stopwatch.GetTimestamp();
            Press(scroll: true);
            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
            if (_tree.ScrollOffsetOf(_root).Y != 0)
            {
                throw new InvalidOperationException($"The keys left the position at {_tree.ScrollOffsetOf(_root).Y}.");
            }

            return microseconds;
        }

        // The microseconds of one click from Enter. Clicks as many before, unmeasured.
        public double TimeClick()
        {
            _clicks = 0;
            Press(scroll: false);
            long start = Stopwatch.GetTimestamp();
            Press(scroll: false);
            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
            if (_clicks != 2 * InputCost.Moves)
            {
                throw new InvalidOperationException($"The leaf counted {_clicks} clicks of {2 * InputCost.Moves}.");
            }

            return microseconds;
        }

        public void Dispose() => _atlas.Dispose();

        private void Press(bool scroll)
        {
            for (int i = 0; i < InputCost.Moves; i++)
            {
                Key key =
                    !scroll ? Key.Enter
                    : (i & 1) == 0 ? Key.Down
                    : Key.Up;
                if (!_input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero)))
                {
                    throw new InvalidOperationException($"The key {key} was not handled.");
                }
            }
        }
    }

    // A window of two focusable leaves under its root, with no key handler and no popup: the keys of the window itself (row NV1). A key
    // with no binding, a Tab that moves the focus from one leaf to the other, and F6, which finds no popup to go to. With a native view, it is
    // the second leaf's: the keys it asks the window about while it has the focus, of which the window takes the app's own alone, and a Tab
    // into it with the Tab out of it, which the view tells.
    private sealed class SmallWindow : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly WindowInput _input;
        private readonly UiTree _tree = new();
        private readonly NodeHandle _first;
        private readonly NodeHandle _second;
        private int _actions;

        public SmallWindow(bool view = false)
        {
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _first = Leaf(root);
            _second = Leaf(root);
            var frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            frames.Resize(new Size(400, 300), 1);
            _input = new WindowInput(_tree, frames, new NoPlatform());
            _input.SetActive(true);
            if (!_tree.MainWindow.Focus.Focus(_first))
            {
                throw new InvalidOperationException("The leaf did not take the focus.");
            }

            if (view)
            {
                _tree.MainWindow.Keymap = new Keymap();
                _ = _tree.MainWindow.Keymap.Bind("ctrl-s", new ActionCost.Probe());
                _tree.AddActionHandler(root, EventPhase.Bubble, (in ActionEvent<ActionCost.Probe> _) => _actions++);
                _tree.SetNativeView(_second, new NoView());
            }
        }

        // The microseconds of one key the view asks about. Asks about as many before, unmeasured.
        public double TimeAsked(Key key, KeyModifiers modifiers, bool taken)
        {
            if (!_tree.MainWindow.Focus.Focus(_second))
            {
                throw new InvalidOperationException("The view did not take the focus.");
            }

            _actions = 0;
            Ask(key, modifiers, taken);
            long start = Stopwatch.GetTimestamp();
            Ask(key, modifiers, taken);
            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
            if (_actions != (taken ? 2 * InputCost.Moves : 0))
            {
                throw new InvalidOperationException($"The key {key} ran {_actions} actions.");
            }

            return microseconds;
        }

        // The microseconds of one key a web view reports as a message's values (WebView2's AcceleratorKeyPressed): the window reads it
        // (Win32Window.ReadNativeViewKey, which reads GetKeyState and ToUnicodeEx), then the view asks about it. The window takes neither
        // key. Reads and asks as many before, unmeasured.
        public double TimeReadAndAsked(Win32Window reader, uint virtualKey, Key key)
        {
            if (!_tree.MainWindow.Focus.Focus(_second))
            {
                throw new InvalidOperationException("The view did not take the focus.");
            }

            ReadAndAsk(reader, virtualKey, key);
            long start = Stopwatch.GetTimestamp();
            ReadAndAsk(reader, virtualKey, key);
            return Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
        }

        // The microseconds of one Tab into the view and one out of it. Makes as many before, unmeasured.
        public double TimeEnterAndLeave()
        {
            _ = _tree.MainWindow.Focus.Focus(_first);
            EnterAndLeave();
            long start = Stopwatch.GetTimestamp();
            EnterAndLeave();
            return Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
        }

        // The microseconds of one key. Sends as many before, unmeasured.
        public double Time(Key key)
        {
            Press(key);
            long start = Stopwatch.GetTimestamp();
            Press(key);
            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds / InputCost.Moves;
            if (_tree.MainWindow.Focus.Focused != _first)
            {
                throw new InvalidOperationException($"An even number of {key} left the focus on another leaf.");
            }

            return microseconds;
        }

        public void Dispose() => _atlas.Dispose();

        private NodeHandle Leaf(NodeHandle root)
        {
            NodeHandle leaf = _tree.CreateNode(new LayoutStyle { Width = Length.Px(10), Height = Length.Px(10) });
            _tree.AppendChild(root, leaf);
            _tree.SetFocusable(leaf, true);
            return leaf;
        }

        private void Ask(Key key, KeyModifiers modifiers, bool taken)
        {
            Func<KeyInput, bool> ask = _tree.MainWindow.NativeViewKey!;
            var input = new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, modifiers, false, TimeSpan.Zero);
            for (int i = 0; i < InputCost.Moves; i++)
            {
                if (ask(input) != taken)
                {
                    throw new InvalidOperationException($"The window did not answer {taken} for {key}.");
                }
            }
        }

        private void ReadAndAsk(Win32Window reader, uint virtualKey, Key key)
        {
            Func<KeyInput, bool> ask = _tree.MainWindow.NativeViewKey!;
            for (int i = 0; i < InputCost.Moves; i++)
            {
                // WM_KEYDOWN, with the repeat count 1 and the key's scan code in the lParam.
                if (reader.ReadNativeViewKey(0x0100, (nint)virtualKey, 0x1) is not { } input || input.Key != key || ask(input))
                {
                    throw new InvalidOperationException($"The window did not read {key}, or took it.");
                }
            }
        }

        private void EnterAndLeave()
        {
            var tab = new KeyInput(KeyEventKind.Down, Key.Tab, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero);
            FocusManager focus = _tree.MainWindow.Focus;
            for (int i = 0; i < InputCost.Moves; i++)
            {
                _ = _input.Handle(tab);
                if (focus.Focused != _second)
                {
                    throw new InvalidOperationException("Tab did not enter the view.");
                }

                focus.LeaveNativeView(_second, backward: false);
                if (focus.Focused != _first)
                {
                    throw new InvalidOperationException("Tab did not leave the view.");
                }
            }
        }

        private void Press(Key key)
        {
            NodeHandle before = _tree.MainWindow.Focus.Focused;
            var input = new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero);
            for (int i = 0; i < InputCost.Moves; i++)
            {
                _ = _input.Handle(input);
                if (key == Key.Tab && (_tree.MainWindow.Focus.Focused == before) != ((i & 1) == 1))
                {
                    throw new InvalidOperationException("Tab left the focus where it was.");
                }
            }
        }
    }

    // A view that takes the keyboard and does nothing with it.
    private sealed class NoView : INativeView
    {
        public bool IsOpaque => true;

        public void Attached(nint layer, INativeViewSite site) { }

        public void Resized(int width, int height) { }

        public void Detached() { }

        public void Refused() { }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    // The hover's marks ask for frames, which nothing runs here: the moves time the input alone.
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

        // A history of as many points as asked, as Win32 gives a pen's coalesced moves.
        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination)
        {
            destination.Clear();
            return destination.Length;
        }
    }

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("No glyph is drawn.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) => throw new InvalidOperationException("No glyph is drawn.");
    }
}
