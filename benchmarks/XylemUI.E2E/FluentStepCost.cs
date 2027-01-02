using System.Diagnostics;
using Todo;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of the frames that change row B3's Fluent stepper and splitter looks (design §13.1, "Stepper と区切りの値"). No window
// opens: a window core is connected to the theme-follow scene's window tier (no GPU, a target that draws nothing) and mounted with
// FluentRoot.Wrap, light, as SelectionCost does. The window is 1,920 x 1,600 at scale 1, with text by DirectWrite.
//
// The parts, in a column over the todo sample with 200 items: a horizontal Fluent.Stepper of five steps, not taken in order, each
// content a text; and a Fluent.SplitView of three panes side by side, each a text, 300 high.
//
// Each workload is timed in three stages over 31 samples after 200 unmeasured frames: the input (the pointer's press or release,
// or the keys, with the effects they run), the layout pass, and the rest of the frame (the draw stage). Then 1,000 frames of it are
// counted: the bytes and the layouts that ran.
// - splitter_: the first splitter's band pressed (the look on: dragged and focused), released (the look stays: focused), and the
//   focus moved to the first step (the look off), one per frame in turn; checked on the thick line's paint.
// `fluent-step primitive` makes the stepper with Primitive.Stepper and a step of its name alone, so that the step_ figures of the
// two runs differ by the theme's look.
// - step_: the focus on a step; Right then Enter, and Left then Enter, in turn, one pair per frame, so that each frame selects the
//   next or the previous step and both steps' looks change (checked on the selected key).
internal static class FluentStepCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Width = 1_920;
    private const int Height = 1_600;

    private static readonly string[] Steps = ["a", "b", "c", "d", "e"];

    public static int Run(bool primitive)
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report(primitive ? "fluent-step-primitive" : "fluent-step");
        using var scene = new StepScene(primitive);
        scene.Write(report, "splitter_", scene.SplitterStep);
        scene.FocusStep();
        scene.Write(report, "step_", scene.SelectNext);
        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class StepScene : IDisposable
    {
        private static readonly SystemAppearance Os = new(ColorScheme.Light, false, Color.FromRgb(0x0078D4), null);

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly TextContext _text;
        private readonly ThemeFollowCost.FlagScheduler _scheduler = new();
        private readonly ThemeFollowCost.NoWindow _window;
        private readonly WindowCore _core;
        private readonly GlyphAtlas _atlas;
        private readonly UiTree _tree;
        private readonly Signal<string> _selected = Signal.Create("b");
        private readonly Paint _clear;
        private readonly bool _primitive;
        private Element _stepper;
        private Element _view;
        private NodeHandle _thick;
        private (int X, int Y) _line;
        private int _phase;
        private NodeHandle _firstStep;
        private int _step;
        private int _layouts;

        public StepScene(bool primitive)
        {
            _primitive = primitive;
            _text = new TextContext(_fonts);
            _window = new ThemeFollowCost.NoWindow(_scheduler);
            _core = new WindowCore(new UiTree(_text), new ThemeFollowCost.SceneSettings(Os), null, null, null, null);
            _tree = _core.Tree;
            _atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
            _core.Connect(_window, _atlas, Color.FromRgb(0xFFFFFF));
            _window.Attach();
            _core.Mount(Root, FluentRoot.Wrap, Os, "fluent-step", new Size(Width, Height), 1);
            _window.RootMounted();
            _core.Frames.RunFrame();
            _clear = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors.ColorTransparentBackground;

            // The first splitter's line: the first child of the view whose child has a child (the slot, its line, the thick line).
            for (NodeHandle child = First(_view.Node); !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                NodeHandle line = First(child);
                if (!line.IsNone && !First(line).IsNone)
                {
                    _thick = First(line);
                    (float x, float y, float w, float h) = WindowRect(line);
                    _line = ((int)(x + (w / 2)), (int)(y + (h / 2)));
                    break;
                }
            }

            if (_thick.IsNone)
            {
                throw new InvalidOperationException("The split view has no theme's line.");
            }

            _firstStep = FirstFocusable(_stepper.Node);
            if (_firstStep.IsNone)
            {
                throw new InvalidOperationException("No step takes the focus.");
            }

            _tree.LayoutRunHook = _ => _layouts++;
        }

        // Checks that the frame after the last input gave the thick line its paint (the line's effect runs in the frame), then
        // takes the next of three inputs: the band pressed, which focuses it and starts a drag (the look on); released (the look
        // stays, as the band keeps the focus); and the focus moved to a step (the look off).
        public void SplitterStep()
        {
            bool brand = _tree.Nodes.GetRef(_thick).Visual!.Background != _clear;
            if (brand != (_phase != 0))
            {
                throw new InvalidOperationException("The splitter's look did not follow the press and the focus.");
            }

            switch (_phase)
            {
                case 0:
                    Pointer(PointerInputKind.Down, _line.X, _line.Y, PointerButtons.Left);
                    break;
                case 1:
                    Pointer(PointerInputKind.Up, _line.X, _line.Y, PointerButtons.None);
                    break;
                default:
                    if (!_tree.MainWindow.Focus.Focus(_firstStep))
                    {
                        throw new InvalidOperationException("The step does not take the focus.");
                    }

                    break;
            }

            _phase = (_phase + 1) % 3;
        }

        public void FocusStep()
        {
            // The first step selected and focused: four Rights go to the last step and four Lefts back.
            _selected.Set("a");
            if (!_tree.MainWindow.Focus.Focus(_firstStep))
            {
                throw new InvalidOperationException("No step takes the focus.");
            }

            _core.Frames.RunFrame();
            _step = 0;
        }

        // Right and Enter, or Left and Enter, so that the steps a to e are selected in turn and back; checked on the selected key.
        public void SelectNext()
        {
            string before = _selected.Get();
            bool forward = (_step / 4) % 2 == 0;
            _step++;
            Key(forward ? XylemUI.Key.Right : XylemUI.Key.Left);
            Key(XylemUI.Key.Enter);
            if (_selected.Get() == before)
            {
                throw new InvalidOperationException("The keys did not select another step.");
            }
        }

        // Times the input, the layout pass, and the frame after it over the samples; then the bytes and the layouts of 1,000 frames,
        // each frame's bytes counted around its calls alone.
        public void Write(Report report, string prefix, Action input)
        {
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
            long bytes = 0;
            for (int i = 0; i < Frames; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                Frame(input);
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }

            report.Number(prefix + "bytes", bytes);
            report.Number(prefix + "bytes_per_frame", (double)bytes / Frames);
            report.Number(prefix + "layouts", _layouts - layouts);
        }

        public void Dispose()
        {
            _core.Dispose();
            _atlas.Dispose();
            _text.Dispose();
            _fonts.Dispose();
        }

        // The root function: the stepper and the split view over the todo sample.
        private Element Root()
        {
            var model = new TodoModel();
            for (int i = 0; i < 200; i++)
            {
                _ = model.Add($"Item {i + 1}");
            }

            var options = new StepperOptions<string>
            {
                IsLinear = false,
                State = static s =>
                    s switch
                    {
                        "a" => StepState.Completed,
                        "c" => StepState.Error,
                        _ => StepState.None,
                    },
            };
            IReadOnlySignal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>(Steps);
            _stepper = _primitive
                ? Primitive.Stepper(
                    items,
                    static s => s,
                    _selected,
                    static look => Elements.Text(() => "Step " + look.Item.Get()),
                    static item => Elements.Text(() => "Content " + item.Get()),
                    options
                )
                : Fluent.Stepper(
                    items,
                    static s => s,
                    _selected,
                    static look => Elements.Text(() => "Step " + look.Item.Get()),
                    static item => Elements.Text(() => "Content " + item.Get()),
                    options
                );
            _view = Fluent
                .SplitView(
                    Signal.Create<IReadOnlyList<string>>(["x", "y", "z"]),
                    static s => s,
                    static s => new SplitPane(Signal.Create(1d)) { Name = s },
                    static item => Elements.Text(() => "Pane " + item.Get())
                )
                .Height(300);
            return Elements.Column(_stepper, _view, TodoApp.Todo(model)).Padding(40);
        }

        private void Pointer(PointerInputKind kind, int x, int y, PointerButtons buttons) =>
            _core.Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    PointerButton.Left,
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

        private NodeHandle First(NodeHandle node) => _tree.Nodes.GetRef(node).FirstChild;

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
