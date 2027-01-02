using System.Diagnostics;
using Todo;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of row B2a's parts with their Fluent looks (design §13.1, "選ぶ組", "測ること" 1, 2, 3, and 5). No window opens: a
// window core is connected to the theme-follow scene's window tier (no GPU, a target that draws nothing) and mounted with
// FluentRoot.Wrap, light, as ThemeFollowCost mounts its buttons. The window is 1,920 x 1,600 at scale 1, with text by DirectWrite.
//
// The parts, in a column over the todo sample with 200 items (SliderCost's tree): a Fluent.Slider of 0 to 100 with the step 1 and
// its value tip, 300 wide; a range Fluent.Slider of 0 to 100 from 20 to 80 with the step 1, 300 wide; a medium Fluent.Dial of 0 to
// 100; a Fluent.Rating; a radio group of five Fluent.Radios; and a Fluent.ColorSwatchPicker of eight colors.
//
// Each workload is timed in three stages over 31 samples after 200 unmeasured frames: the input (the pointer's move or the key,
// with the effects it runs), the layout pass (LayoutEngine.RunLayoutPass; nothing asks for one, so it is the cost of the check), and
// the rest of the frame (the draw stage). Then 1,000 frames of it are counted: the bytes, the layouts that ran, the changes of the
// part's value, and the window's main display lists built again. A drag's bytes are also given apart for the frames that release
// and press again and for the frames that only move.
// - drag_: the slider's thumb pressed every 50 moves and moved 3 px a time over a sawtooth of its track (SliderCost.DragAt), with
//   its value tip shown from the press (measures 1 and 5).
// - range_drag_: the range slider's end thumb, the same way over the values 60 to 93 (measure 1).
// - dial_drag_: the dial pressed every 50 moves and moved 3 px a time over a sawtooth across its top, 20 px above its center, so
//   each move turns the angle (measure 1).
// - key_: Right on the slider's focused thumb, Left after 100 (measure 2).
// - rating_key_: Right on the focused rating, Left after 4, so the value runs 1 to 5 and back (measure 2).
// - radio_key_: Down on the focused radio, which chooses the next and wraps at the end (measure 3).
// - swatch_key_: Right on the focused swatch, Left after 7 (measure 3).
internal static class SelectionCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Width = 1_920;
    private const int Height = 1_600;

    private static readonly Color[] Swatches =
    [
        Color.FromRgb(0xD13438),
        Color.FromRgb(0x00A36C),
        Color.FromRgb(0x0078D4),
        Color.FromRgb(0xFFB900),
        Color.FromRgb(0x8764B8),
        Color.FromRgb(0x000000),
        Color.FromRgb(0x7A7574),
        Color.FromRgb(0xFFFFFF),
    ];

    private static readonly string[] Choices = ["a", "b", "c", "d", "e"];

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("selection");
        using var scene = new SelectionScene();
        scene.Write(report, "drag_", scene.Drag);
        scene.Write(report, "range_drag_", scene.RangeDrag);
        scene.Write(report, "dial_drag_", scene.DialDrag);
        scene.FocusOn(scene.Thumb);
        scene.Write(report, "key_", scene.SliderKey);
        scene.FocusOn(scene.Rating);
        scene.Write(report, "rating_key_", scene.RatingKey);
        scene.FocusOn(scene.ChosenRadio);
        scene.Write(report, "radio_key_", scene.RadioKey);
        scene.FocusOn(scene.ChosenSwatch);
        scene.Write(report, "swatch_key_", scene.SwatchKey);
        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class SelectionScene : IDisposable
    {
        private static readonly SystemAppearance Os = new(ColorScheme.Light, false, Color.FromRgb(0x0078D4), null);

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly TextContext _text;
        private readonly ThemeFollowCost.FlagScheduler _scheduler = new();
        private readonly ThemeFollowCost.NoWindow _window;
        private readonly WindowCore _core;
        private readonly GlyphAtlas _atlas;
        private readonly UiTree _tree;
        private readonly Signal<double> _value = Signal.Create(0.0);
        private readonly Signal<SliderRange> _range = Signal.Create(new SliderRange(20, 80));
        private readonly Signal<double> _dial = Signal.Create(50.0);
        private readonly Signal<double?> _rating = Signal.Create<double?>(3);
        private readonly Signal<string?> _choice = Signal.Create<string?>("a");
        private readonly Signal<Color?> _swatch = Signal.Create<Color?>(Swatches[0]);
        private Element _slider;
        private Element _rangeSlider;
        private Element _dialPart;
        private Element _ratingPart;
        private Element _radios;
        private Element _swatches;
        private (float X, float Y) _sliderStart;
        private (float X, float Y) _rangeStart;
        private (float X, float Y) _dialCenter;
        private int _step;
        private int _layouts;
        private int _changes;
        private bool _pressed;

        public SelectionScene()
        {
            _text = new TextContext(_fonts);
            _window = new ThemeFollowCost.NoWindow(_scheduler);
            _core = new WindowCore(new UiTree(_text), new ThemeFollowCost.SceneSettings(Os), null, null, null, null);
            _tree = _core.Tree;
            _atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
            _core.Connect(_window, _atlas, Color.FromRgb(0xFFFFFF));
            _window.Attach();
            _core.Mount(Root, FluentRoot.Wrap, Os, "selection", new Size(Width, Height), 1);
            _window.RootMounted();
            _core.Frames.RunFrame();

            // The tracks' starts: the thumb's center at the minimum is half a thumb in from the track's left.
            (float x, float y, _, float h) = WindowRect(_tree.Nodes.GetRef(_slider.Node).FirstChild);
            _sliderStart = (x, y + (h / 2));
            (x, y, _, h) = WindowRect(_tree.Nodes.GetRef(_rangeSlider.Node).FirstChild);
            _rangeStart = (x, y + (h / 2));
            (x, y, float w, h) = WindowRect(_dialPart.Node);
            _dialCenter = (x + (w / 2), y + (h / 2));
            Thumb = _tree.Nodes.GetRef(_slider.Node).LastChild;
            Rating = _ratingPart.Node;
            ChosenRadio = FirstFocusable(_radios.Node);
            ChosenSwatch = FirstFocusable(_swatches.Node);
            _tree.LayoutRunHook = _ => _layouts++;
        }

        public NodeHandle Thumb { get; }

        public NodeHandle Rating { get; }

        public NodeHandle ChosenRadio { get; }

        public NodeHandle ChosenSwatch { get; }

        public void FocusOn(NodeHandle node)
        {
            if (!_tree.MainWindow.Focus.Focus(node))
            {
                throw new InvalidOperationException("The part does not take the focus.");
            }

            _core.Frames.RunFrame();
        }

        // The slider's thumb: a press every 50 moves, then moves of 3 px over the track from its start, back at the start at the end.
        public void Drag() => DragAt(_sliderStart.X + 10, _sliderStart.Y, 280);

        // The range slider's end thumb, over the values 60 to 93 of its 280 px of travel.
        public void RangeDrag() => DragAt(_rangeStart.X + 10 + 168, _rangeStart.Y, 96);

        // Across the dial's top, 20 px above its center, from 20 px left of it to 20 px right.
        public void DialDrag() => DragAt(_dialCenter.X - 20, _dialCenter.Y - 20, 40);

        public void SliderKey() => Key((_step++ / 100) % 2 == 0 ? XylemUI.Key.Right : XylemUI.Key.Left);

        public void RatingKey() => Key((_step++ / 4) % 2 == 0 ? XylemUI.Key.Right : XylemUI.Key.Left);

        public void RadioKey()
        {
            _step++;
            Key(XylemUI.Key.Down);
        }

        public void SwatchKey() => Key((_step++ / 7) % 2 == 0 ? XylemUI.Key.Right : XylemUI.Key.Left);

        // Times the input, the layout pass, and the frame after it over the samples; then the bytes, the layouts, the value changes,
        // and the main display lists built of 1,000 frames.
        public void Write(Report report, string prefix, Action input)
        {
            _step = 0;
            for (int i = 0; i < 200; i++)
            {
                Frame(input);
            }

            var change = new double[Samples];
            var layout = new double[Samples];
            var draw = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                input();
                long changed = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();
                _core.Frames.RunFrame();
                long drawn = Stopwatch.GetTimestamp();
                change[i] = Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds;
                layout[i] = Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds;
                draw[i] = Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds;
            }

            report.Number(prefix + "input_us_p50", Median(change));
            report.Number(prefix + "input_us_max", change.Max());
            report.Number(prefix + "layout_us_p50", Median(layout));
            report.Number(prefix + "layout_us_max", layout.Max());
            report.Number(prefix + "frame_us_p50", Median(draw));
            report.Number(prefix + "frame_us_max", draw.Max());
            int layouts = _layouts;
            int changes = _changes;
            int builds = _core.Frames.MainBuilds;
            long bytes = 0;
            long pressBytes = 0;
            int presses = 0;
            for (int i = 0; i < Frames; i++)
            {
                _pressed = false;
                long before = GC.GetAllocatedBytesForCurrentThread();
                Frame(input);
                long frame = GC.GetAllocatedBytesForCurrentThread() - before;
                bytes += frame;
                if (_pressed)
                {
                    pressBytes += frame;
                    presses++;
                }
            }

            report.Number(prefix + "bytes_per_frame", (double)bytes / Frames);
            report.Number(prefix + "presses", presses);
            report.Number(prefix + "press_bytes", pressBytes);
            report.Number(prefix + "move_bytes", bytes - pressBytes);
            report.Number(prefix + "layouts", _layouts - layouts);
            report.Number(prefix + "value_changes", _changes - changes);
            report.Number(prefix + "window_builds", _core.Frames.MainBuilds - builds);
            report.Number(prefix + "popups", _tree.MainWindow.Popups.Opened.Count);
            Release();
            _core.Frames.RunFrame();
        }

        public void Dispose()
        {
            _core.Dispose();
            _atlas.Dispose();
            _text.Dispose();
            _fonts.Dispose();
        }

        // The root function: the parts in a column over the todo sample, and an effect that counts the changes of their values.
        private Element Root()
        {
            var model = new TodoModel();
            for (int i = 0; i < 200; i++)
            {
                _ = model.Add($"Item {i + 1}");
            }

            _slider = Fluent.Slider(_value, new SliderOptions { Step = 1 }).Width(300);
            _rangeSlider = Fluent.Slider(_range, new SliderOptions { Step = 1 }).Width(300);
            _dialPart = Fluent.Dial(_dial);
            _ratingPart = Fluent.Rating(_rating);
            _radios = Primitive.RadioGroup(_choice, () =>
                Elements.Column(
                    Fluent.Radio(Choices[0], Elements.Text("A")),
                    Fluent.Radio(Choices[1], Elements.Text("B")),
                    Fluent.Radio(Choices[2], Elements.Text("C")),
                    Fluent.Radio(Choices[3], Elements.Text("D")),
                    Fluent.Radio(Choices[4], Elements.Text("E"))
                )
            );
            _swatches = Fluent.ColorSwatchPicker(_swatch, Swatches);
            _ = Effect.Create(() =>
            {
                _ = _value.Get();
                _ = _range.Get();
                _ = _dial.Get();
                _ = _rating.Get();
                _ = _choice.Get();
                _ = _swatch.Get();
                _changes++;
            });
            return Elements
                .Column(
                    Elements.Row(_slider),
                    Elements.Row(_rangeSlider),
                    Elements.Row(_dialPart, _ratingPart),
                    Elements.Row(_radios, _swatches),
                    TodoApp.Todo(model)
                )
                .Padding(40)
                .AlignItems(AlignItems.FlexStart);
        }

        // A press at the first step and every 50th, then moves of 3 px over the span from its start.
        private void DragAt(float fromX, float y, int span)
        {
            int x = (int)fromX + ((_step * 3) % span);
            if (_step % 50 == 0)
            {
                _pressed = true;
                Release();
                Pointer(PointerInputKind.Down, x, (int)y, PointerButton.Left, PointerButtons.Left);
            }
            else
            {
                Pointer(PointerInputKind.Move, x, (int)y, PointerButton.None, PointerButtons.Left);
            }

            _step++;
        }

        private void Release() => Pointer(PointerInputKind.Up, 0, 0, PointerButton.Left, PointerButtons.None);

        private void Pointer(PointerInputKind kind, int x, int y, PointerButton button, PointerButtons buttons) =>
            _core.Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    button,
                    buttons,
                    KeyModifiers.None,
                    kind == PointerInputKind.Down ? 1 : 0,
                    TimeSpan.Zero,
                    PointerType.Mouse
                )
            );

        private void Key(XylemUI.Key key)
        {
            _ = _core.Input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _ = _core.Input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
        }

        private void Frame(Action input)
        {
            input();
            _core.Frames.RunFrame();
        }

        // The first node under a node, depth first, that takes the focus.
        private NodeHandle FirstFocusable(NodeHandle node)
        {
            if (_tree.MainWindow.Focus.CanFocus(node))
            {
                return node;
            }

            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                if (FirstFocusable(child) is { IsNone: false } found)
                {
                    return found;
                }
            }

            return default;
        }

        // A node's rectangle in the window: its own, moved by each of its ancestors'.
        private (float X, float Y, float Width, float Height) WindowRect(NodeHandle node)
        {
            Rect rect = _tree.Nodes.GetRef(node).Layout.Rect;
            float x = rect.X;
            float y = rect.Y;
            for (NodeHandle parent = _tree.Nodes.GetRef(node).Parent; !parent.IsNone; parent = _tree.Nodes.GetRef(parent).Parent)
            {
                Rect box = _tree.Nodes.GetRef(parent).Layout.Rect;
                x += box.X;
                y += box.Y;
            }

            return (x, y, rect.Width, rect.Height);
        }
    }
}
