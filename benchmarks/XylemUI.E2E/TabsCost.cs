using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a set of tabs (row B3, design §13.1, "The container group", "What to measure" 1 to 4), in a window of 800 x 600 with
// text and no GPU. Each tab is a text; each content is a column of 200 rows of nine 8 x 8 boxes, 2,001 nodes, whose first box takes
// the focus.
//
// 1. Twenty tabs, every content made: the frame of Control+Tab with the focus in the content, timed in three parts: the input (the
//    key's down and up, which select the next tab, resume its scope, show its panel, and hide and pause the other's), the layout
//    pass (the panel shown again), and the rest of the frame (the window's list built and drawn). Its bytes over 1,000 frames.
// 2. Twenty tabs, the first made: the first selection of each other tab by Control+Tab, which makes its content: the time of the
//    input, the layout, and the rest, and the bytes of each, as the median of 19 in each of 3 scenes.
// 3. The same twenty tabs, every content made, the focus on a tab: the frame of the right arrow, which moves the focus and the
//    selection; its time and its bytes over 1,000 frames.
// 4. A hundred tabs in the strip, each content one box, the strip overflowing: the frame of End and of Home on the focused tab,
//    each of which selects the tab at an end and scrolls it into view; their time and their bytes over 1,000 frames.
//
// The third implementation PR's frames (Issue #1089's answer to question 9 of that PR), in twenty tabs whose contents are all made
// and whose app answers a move and a close:
//
// 5. The frame of Control+Shift+Page Down and of Control+Shift+Page Up on the focused first tab, which ask to move it one place and
//    back; the app writes the items from two lists it made before, so that the bytes are the part's. Their time and their bytes
//    over 1,000 frames.
// 6. The frame of Delete on the focused tab, which asks for its close; the app writes the items without it, and the tab after it is
//    selected, focused, and shown, and the closed tab's content freed. The stages and the bytes, less the app's list, as the median
//    of 19 closes in each of 3 scenes timed whole and 3 timed with the layout pass apart.
// 7. A drag of the first tab over the others: the frame of a move of the pointer from one tab to the next, which moves the drag's
//    preview and its target, checked to have put the last tab passed in the drag-over state. Its time and its bytes over 1,000
//    frames.
//
// The fourth implementation PR's frames (Issue #1089's answer to question 6 of that PR), in a stepper of twenty steps whose steps
// are not taken in order and whose contents are all made, as the tabs' are:
//
// 8. The frame of the right arrow and of the left arrow on the focused step, which move the focus alone, checked after each.
// 9. The frame of Enter on the step the focus moved to, which selects it and shows its content; the right arrow before it runs
//    outside the timed and counted frame. Checked after each to have selected the focused step.
//
// Both are timed whole and with the layout pass apart, as 5 to 7 are, and their bytes counted over 1,000 frames.
internal static class TabsCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("tabs");
        using (var scene = new TabsScene(tabs: 20, rows: 200))
        {
            scene.MakeAll();
            report.Number("content_nodes", scene.ContentNodes);
            scene.FocusContent();
            (double input, double layout, double draw, long bytes) = scene.Time(scene.ControlTab, inContent: true);
            report.Number("switch_input_us_p50", input);
            report.Number("switch_layout_us_p50", layout);
            report.Number("switch_draw_stage_us_p50", draw);
            report.Number("switch_bytes_per_frame", (double)bytes / Frames);

            scene.FocusTab();
            (input, layout, draw, bytes) = scene.Time(scene.Right, inContent: false);
            report.Number("arrow_input_us_p50", input);
            report.Number("arrow_layout_us_p50", layout);
            report.Number("arrow_draw_stage_us_p50", draw);
            report.Number("arrow_bytes_per_frame", (double)bytes / Frames);
        }

        var firstInput = new List<double>();
        var firstLayout = new List<double>();
        var firstDraw = new List<double>();
        var firstBytes = new List<double>();
        for (int round = 0; round < 3; round++)
        {
            using var scene = new TabsScene(tabs: 20, rows: 200);
            scene.FocusContent();
            for (int tab = 1; tab < 20; tab++)
            {
                (double input, double layout, double draw, long bytes) = scene.TimeOnce(scene.ControlTab);
                firstInput.Add(input);
                firstLayout.Add(layout);
                firstDraw.Add(draw);
                firstBytes.Add(bytes);
            }

            scene.CheckMade(20);
        }

        report.Number("first_input_us_p50", Median(firstInput));
        report.Number("first_layout_us_p50", Median(firstLayout));
        report.Number("first_draw_stage_us_p50", Median(firstDraw));
        report.Number("first_bytes_p50", Median(firstBytes));
        report.Number("first_bytes_min", firstBytes.Min());
        report.Number("first_bytes_max", firstBytes.Max());

        using (var scene = new TabsScene(tabs: 100, rows: 0))
        {
            scene.MakeAll();
            scene.FocusTab();
            (double input, double layout, double draw, long bytes) = scene.Time(scene.EndOrHome, inContent: false);
            report.Number("overflow_input_us_p50", input);
            report.Number("overflow_layout_us_p50", layout);
            report.Number("overflow_draw_stage_us_p50", draw);
            report.Number("overflow_bytes_per_frame", (double)bytes / Frames);
            scene.CheckScrolled();
        }

        // The frames of 5 to 7 change the boxes and no paint, so a frame after a layout pass run apart builds no list: each is timed
        // as a whole frame, layout inside, and again with the layout pass apart for the layout's time; the draw stage is the
        // difference of the two medians (bench.mdc, "skip the stage and take the difference").
        // The move and the close run again with contents of one node, which tells the stages' share of the content from the rest.
        foreach ((int rows, string name) in ((int, string)[])[(200, "move"), (0, "move_small")])
        {
            using var scene = new TabsScene(tabs: 20, rows: rows, editable: true);
            scene.MakeAll();
            scene.FocusTab();
            Whole(report, name, scene.Time(scene.MoveKeys, inContent: false, split: false), scene.Time(scene.MoveKeys, inContent: false));
        }

        using (var scene = new TabsScene(tabs: 20, rows: 200, editable: true))
        {
            scene.MakeAll();
            scene.FocusTab();
            scene.StartDrag();
            var whole = scene.Time(scene.DragStep, inContent: false, split: false);
            var apart = scene.Time(scene.DragStep, inContent: false);
            scene.CheckDragOver();
            scene.EndDrag();
            Whole(report, "drag", whole, apart);
        }

        Closes(report, rows: 200, "close");
        Closes(report, rows: 0, "close_small");

        using (var scene = new TabsScene(tabs: 20, rows: 200, stepper: true))
        {
            scene.MakeAll();
            scene.FocusTab();
            Whole(report, "step_arrow", scene.Time(scene.StepArrow, inContent: null, split: false), scene.Time(scene.StepArrow, inContent: null));
            scene.FocusTab();
            Whole(
                report,
                "step_enter",
                scene.Time(scene.StepEnter, inContent: false, split: false, prepare: scene.Right),
                scene.Time(scene.StepEnter, inContent: false, prepare: scene.Right)
            );
        }

        return 0;
    }

    // A scene of a number of tabs, the first made, whose other tabs are selected for the first time in turn by Control+Tab with the
    // focus in the content, for a trace that counts their objects (design §13.1, "What to measure" 2). The count of a first selection
    // is the difference of the objects of two runs over the difference of their selections, so that the start of the app is taken
    // out.
    public static int Count(int tabs)
    {
        if (tabs < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(tabs), tabs, "A count needs two tabs or more.");
        }

        UiThread.Initialize();
        using var scene = new TabsScene(tabs, rows: 200);
        scene.FocusContent();
        for (int tab = 1; tab < tabs; tab++)
        {
            _ = scene.TimeOnce(scene.ControlTab);
        }

        scene.CheckMade(tabs);
        return 0;
    }

    // Scenes of twenty tabs, every content made, whose tabs are all closed one after another by Delete, for a trace that counts the
    // objects of a close (row B3's third PR). The count of a close is the difference of the objects of two runs over the difference
    // of their closes, so that the start of the app and the making of the contents are taken out.
    public static int Closes(int rounds)
    {
        UiThread.Initialize();
        for (int round = 0; round < rounds; round++)
        {
            using var scene = new TabsScene(tabs: 20, rows: 200, editable: true);
            scene.MakeAll();
            scene.FocusTab();
            for (int tab = 1; tab < 20; tab++)
            {
                _ = scene.TimeOnce(scene.Delete, split: false);
                scene.CheckClosed(tab);
            }
        }

        return 0;
    }

    // The closes of 6: three scenes timed whole and three with the layout pass apart, each closing 19 tabs by Delete.
    private static void Closes(Report report, int rows, string name)
    {
        var closes = new List<double>[5];
        for (int i = 0; i < closes.Length; i++)
        {
            closes[i] = [];
        }

        for (int round = 0; round < 6; round++)
        {
            bool split = round % 2 == 1;
            using var scene = new TabsScene(tabs: 20, rows: rows, editable: true);
            scene.MakeAll();
            scene.FocusTab();
            for (int tab = 1; tab < 20; tab++)
            {
                (double input, double layout, double frame, long bytes) = scene.TimeOnce(scene.Delete, split);
                long app = scene.TakeAppBytes();
                if (split)
                {
                    closes[3].Add(layout);
                }
                else
                {
                    closes[0].Add(input);
                    closes[1].Add(frame);
                    closes[2].Add(bytes - app);
                    closes[4].Add(app);
                }

                scene.CheckClosed(tab);
            }
        }

        double layoutMedian = Median(closes[3]);
        double frameMedian = Median(closes[1]);
        report.Number($"{name}_input_us_p50", Median(closes[0]));
        report.Number($"{name}_layout_us_p50", layoutMedian);
        report.Number($"{name}_frame_us_p50", frameMedian);
        report.Number($"{name}_draw_stage_us_p50", frameMedian - layoutMedian);
        report.Number($"{name}_bytes_p50", Median(closes[2]));
        report.Number($"{name}_bytes_min", closes[2].Min());
        report.Number($"{name}_bytes_max", closes[2].Max());
        report.Number($"{name}_app_bytes_p50", Median(closes[4]));
    }

    // Writes a frame timed whole (layout inside the frame) and with its layout pass apart: the input, the layout, the whole frame,
    // the draw stage as the difference, and the whole frames' bytes.
    private static void Whole(
        Report report,
        string name,
        (double Input, double Layout, double Draw, long Bytes) whole,
        (double Input, double Layout, double Draw, long Bytes) apart
    )
    {
        report.Number($"{name}_input_us_p50", whole.Input);
        report.Number($"{name}_layout_us_p50", apart.Layout);
        report.Number($"{name}_frame_us_p50", whole.Draw);
        report.Number($"{name}_draw_stage_us_p50", whole.Draw - apart.Layout);
        report.Number($"{name}_bytes_per_frame", (double)whole.Bytes / Frames);
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    // A set of tabs alone in the window.
    private sealed class TabsScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly HeldFrames _scheduler = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly Signal<int> _selected = Signal.Create(0);
        private readonly int _count;
        private readonly int _rows;
        private readonly Dictionary<int, NodeHandle> _tabs = [];
        private readonly Dictionary<int, NodeHandle> _firsts = [];
        private readonly int[] _keys;
        private readonly int[] _swapped;
        private readonly Signal<IReadOnlyList<int>> _items;
        private int _ends;
        private int _moves;
        private int _dragSteps;
        private int _stepArrows;
        private long _appBytes;

        public TabsScene(int tabs, int rows, bool editable = false, bool stepper = false)
        {
            (_count, _rows) = (tabs, rows);
            _keys = [.. Enumerable.Range(0, tabs)];
            _swapped = [.. _keys];
            (_swapped[0], _swapped[1]) = (_swapped[1], _swapped[0]);
            _items = Signal.Create<IReadOnlyList<int>>(_keys);
            TabStripOptions<int>? options = editable
                ? new TabStripOptions<int>
                {
                    IsClosable = static _ => true,
                    CloseRequested = Close,
                    MoveRequested = Move,
                }
                : null;
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element made = stepper
                        ? Stepper(_items, k => k, _selected, Step, Content, new StepperOptions<int> { IsLinear = false })
                        : Tabs(_items, k => k, _selected, Tab, Content, options);
                    _tree.AppendChild(root, made.Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(800, 600), 1);
            _frames.RunFrame();
        }

        // The nodes of one content.
        public int ContentNodes => 1 + (_rows * 10);

        // Selects every tab once, so that every content is made, and the first again.
        public void MakeAll()
        {
            for (int k = 1; k <= _count; k++)
            {
                _selected.Set(k % _count);
                _frames.RunFrame();
            }

            CheckMade(_count);
        }

        // Focuses the first box of the selected content.
        public void FocusContent()
        {
            _ = _tree.MainWindow.Focus.Focus(_firsts[_selected.Peek()]);
            _frames.RunFrame();
        }

        // Focuses the selected tab.
        public void FocusTab()
        {
            _ = _tree.MainWindow.Focus.Focus(_tabs[_selected.Peek()]);
            _frames.RunFrame();
        }

        public void ControlTab() => Press(Key.Tab, KeyModifiers.Control);

        public void Right() => Press(Key.Right, KeyModifiers.None);

        public void EndOrHome() => Press(_ends++ % 2 == 0 ? Key.End : Key.Home, KeyModifiers.None);

        public void MoveKeys() => Press(_moves++ % 2 == 0 ? Key.PageDown : Key.PageUp, KeyModifiers.Control | KeyModifiers.Shift);

        public void Delete() => Press(Key.Delete, KeyModifiers.None);

        // The right arrow and the left arrow in turn on the focused step: the focus moves to the next step and back, the selection
        // stays.
        public void StepArrow()
        {
            bool right = _stepArrows++ % 2 == 0;
            int from = _selected.Peek();
            Press(right ? Key.Right : Key.Left, KeyModifiers.None);
            int expected = right ? (from + 1) % _count : from;
            if (_tree.MainWindow.Focus.Focused != _tabs[expected] || _selected.Peek() != from)
            {
                throw new InvalidOperationException($"The arrow did not move the focus alone to the step {expected}.");
            }
        }

        // Enter on the focused step, which selects it.
        public void StepEnter()
        {
            NodeHandle focused = _tree.MainWindow.Focus.Focused;
            Press(Key.Enter, KeyModifiers.None);
            if (_tabs[_selected.Peek()] != focused)
            {
                throw new InvalidOperationException("Enter did not select the focused step.");
            }
        }

        // Presses the first tab, which takes the focus, and moves past the drag size, which starts the drag.
        public void StartDrag()
        {
            (int x, int y) = Center(0);
            Pointer(PointerInputKind.Move, x, y, PointerButton.None, PointerButtons.None);
            Pointer(PointerInputKind.Down, x, y, PointerButton.Left, PointerButtons.Left);
            Pointer(PointerInputKind.Move, x + 10, y, PointerButton.None, PointerButtons.Left);
            _frames.RunFrame();
        }

        // Moves the dragged pointer to the center of the next of the tabs 1 to 4.
        public void DragStep()
        {
            (int x, int y) = Center(1 + (_dragSteps++ % 4));
            Pointer(PointerInputKind.Move, x, y, PointerButton.None, PointerButtons.Left);
        }

        // The drag runs: the tab the pointer moved over last has the drag-over state.
        public void CheckDragOver()
        {
            int k = 1 + ((_dragSteps - 1) % 4);
            if ((_tree.Nodes.GetRef(_tabs[k]).Pseudo & PseudoState.DragOver) == 0)
            {
                throw new InvalidOperationException($"The tab {k} under the dragged tab is not dragged over.");
            }
        }

        // Releases the drag over the first tab, which asks for no move.
        public void EndDrag()
        {
            (int x, int y) = Center(0);
            Pointer(PointerInputKind.Move, x, y, PointerButton.None, PointerButtons.Left);
            Pointer(PointerInputKind.Up, x, y, PointerButton.Left, PointerButtons.None);
            _frames.RunFrame();
        }

        // The bytes the app allocated for its lists since the last call.
        public long TakeAppBytes()
        {
            long bytes = _appBytes;
            _appBytes = 0;
            return bytes;
        }

        // The close of a number of tabs: as many fewer, the tab after the closed one selected, and its tab focused.
        public void CheckClosed(int closed)
        {
            if (_items.Peek().Count != _count - closed || _selected.Peek() != closed)
            {
                throw new InvalidOperationException(
                    $"After {closed} closes, {_items.Peek().Count} tabs are left and {_selected.Peek()} is selected."
                );
            }

            CheckFocus(inContent: false);
        }

        // The median microseconds of the three parts of a frame of an input over the samples after a warm-up of 100, and the bytes
        // of 1,000 more; the focus checked to have followed the selection.
        // A frame prepared by another input runs that input and its frame first, outside the time and the bytes. The focus is not
        // checked when inContent is null (the arrows of a stepper check it after each).
        public (double Input, double Layout, double Draw, long Bytes) Time(Action input, bool? inContent, bool split = true, Action? prepare = null)
        {
            for (int i = 0; i < 100; i++)
            {
                Prepare(prepare);
                _ = TimeOnce(input, split);
            }

            var inputs = new double[Samples];
            var layouts = new double[Samples];
            var draws = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                Prepare(prepare);
                (inputs[i], layouts[i], draws[i], _) = TimeOnce(input, split);
            }

            // The medians first: their sorts allocate the first time, and are not a frame's.
            (double a, double b, double c) = (Median(inputs), Median(layouts), Median(draws));
            long bytes = 0;
            for (int i = 0; i < Frames; i++)
            {
                Prepare(prepare);
                long before = GC.GetAllocatedBytesForCurrentThread();
                input();
                if (split)
                {
                    LayoutEngine.RunLayoutPass(_tree);
                }

                _frames.RunFrame();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }

            if (inContent is { } content)
            {
                CheckFocus(content);
            }

            return (a, b, c, bytes);
        }

        // The three parts of one frame of an input, and its bytes.
        public (double Input, double Layout, double Draw, long Bytes) TimeOnce(Action input, bool split = true)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            input();
            long changed = Stopwatch.GetTimestamp();
            if (split)
            {
                LayoutEngine.RunLayoutPass(_tree);
            }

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

        // Every content of the count made.
        public void CheckMade(int count)
        {
            if (_firsts.Count != Math.Min(count, _count))
            {
                throw new InvalidOperationException($"{_firsts.Count} contents are made, not {count}.");
            }
        }

        // The last End or Home scrolled its tab into the strip's 800 logical pixels.
        public void CheckScrolled()
        {
            int k = _selected.Peek();
            if (k != 0 && k != _count - 1)
            {
                throw new InvalidOperationException($"End and Home selected the tab {k}.");
            }

            Rect rect = _frames.WindowBox(_tabs[k]);
            if (rect.X < -0.5f || rect.X + rect.Width > 800.5f)
            {
                throw new InvalidOperationException($"The tab {k} is at {rect}, out of the strip.");
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private void CheckFocus(bool inContent)
        {
            int k = _selected.Peek();
            NodeHandle expected = inContent ? _firsts[k] : _tabs[k];
            if (_tree.MainWindow.Focus.Focused != expected)
            {
                NodeHandle focused = _tree.MainWindow.Focus.Focused;
                string where =
                    focused.IsNone ? "nowhere"
                    : _tabs.FirstOrDefault(p => p.Value == focused) is { Value.IsNone: false } tab ? $"on the tab {tab.Key}"
                    : _firsts.FirstOrDefault(p => p.Value == focused) is { Value.IsNone: false } first ? $"on the content of {first.Key}"
                    : "on another node";
                throw new InvalidOperationException($"The focus is not on the {(inContent ? "content" : "tab")} of the tab {k}, but {where}.");
            }
        }

        // The app's answer to a move: one of the two lists made before.
        private void Move(int item, int to)
        {
            if (item != _selected.Peek() || to > 1)
            {
                throw new InvalidOperationException($"The move of {item} to {to} was not asked by the scene.");
            }

            _items.Set(to == 1 ? _swapped : _keys);
        }

        // The app's answer to a close: the items without the closed one, the list's bytes counted apart.
        private void Close(int item)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            int[] left = [.. _items.Peek().Where(k => k != item)];
            _appBytes += GC.GetAllocatedBytesForCurrentThread() - before;
            _items.Set(left);
        }

        private (int X, int Y) Center(int k)
        {
            Rect rect = _frames.WindowBox(_tabs[k]);
            return ((int)(rect.X + (rect.Width / 2)), (int)(rect.Y + (rect.Height / 2)));
        }

        private void Pointer(PointerInputKind kind, int x, int y, PointerButton button, PointerButtons buttons) =>
            _input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    button,
                    buttons,
                    KeyModifiers.None,
                    kind == PointerInputKind.Move ? 0 : 1,
                    TimeSpan.Zero,
                    PointerType.Mouse
                )
            );

        private void Press(Key key, KeyModifiers modifiers)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, modifiers, false, TimeSpan.Zero));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, modifiers, false, TimeSpan.Zero));
        }

        private void Prepare(Action? prepare)
        {
            if (prepare is not null)
            {
                prepare();
                _frames.RunFrame();
            }
        }

        // A step: its number as a text, as a tab's, with a background while it has the focus, so that a frame in which the focus
        // moves alone paints the two steps again (with no look for the focus, it would have nothing to draw).
        private Element Step(StepLook<int> look)
        {
            int k = look.Item.Get();
            Element step = Elements.Text($"Step {k + 1}").Padding(8, 4).Focused(new PaintStyle { Background = Color.FromRgb(0x8090B0) });
            _tabs[k] = step.Node;
            return step;
        }

        // A tab: its number as a text. The look made again for a drag's preview is not the tab, and is not kept.
        private Element Tab(TabLook<int> look)
        {
            int k = look.Item.Get();
            Element tab = Elements.Text($"Tab {k + 1}").Padding(8, 4);
            _ = _tabs.TryAdd(k, tab.Node);
            return tab;
        }

        // A content: a column of rows of nine boxes, the first focusable; one box when there are no rows.
        private Element Content(IReadOnlySignal<int> item)
        {
            int k = item.Get();
            Element first = Box().Width(8).Height(8).Focusable();
            _firsts[k] = first.Node;
            if (_rows == 0)
            {
                return first;
            }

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
