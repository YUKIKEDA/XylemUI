using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of a toolbar that hides the commands that do not fit (row B5, design §13.1, "Measures" 4, carried over from row B8's
// round 11): a row the window's width stretches, of 20 commands, each an 16 x 16 icon and a label ("Command 1" to "Command 20")
// with padding, and a "More" button of 32 x 32 after them, in a window 600 high with text and no GPU. Two forms are measured:
// - a, the mechanism of Core: the row is an OverflowItems box, whose layout decides which commands to hide in the same pass.
// - b, the trial: a plain row; after the layout pass, the first command that does not fit is found from the row's width and the
//   commands' widths (taken from a layout with every command shown), written to a signal, and an effect hides the commands from
//   it with their style and shows the button; a second layout pass then lays the row out again.
// Two kinds of resize are timed for each, alternating between two widths: one that hides and shows commands each frame (900 and
// 1,200), and one that keeps them (900 and 910). A frame is timed in stages: the input (the new size marked on the root), the
// layout pass, the step after it (a: the count written; b: the signal, the effect, and the second layout pass), and the rest of the
// frame (the draw stage); with the median and the largest of each. Over 1,000 such frames it counts the bytes and the layouts the algorithm
// runs. Each frame checks that the number of hidden commands is the one its width gives.
//
// Row B8's command bar (design §13.1, "The menu and toolbar group", "CommandBar", "Cost") adds three forms of the same 20 commands:
// - p, the mechanism of Core with priorities: form a, each command with a priority (0 to 4, mixed along the row) and an
//   OverflowItemState, so that the layout hides the lowest first and writes each command's state after it.
// - bar, Primitive.CommandBar: the 20 commands as CommandBarButtons with the same icon and label, its "More" button last.
// - barp, the same bar with the priorities of p.
// For bar and barp it also times a frame of Right, the focus to the next item of the bar, round at the end, with its bytes.
//
// Row B5's fifth PR adds the top form of a navigation view (design §13.1, "NavigationView", "上の形であふれた時"; "Measures" 5):
// - nav, Primitive.NavigationView in the top form: the 20 commands as its items, each the same row of icon and label, nothing
//   selected (the first item is the one it keeps), its "More" button of 32 x 32 last, and one box of 10 x 10 as each content.
internal static class OverflowCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Commands = 20;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("overflow");
        foreach (Form form in (Form[])[Form.A, Form.B, Form.P, Form.Bar, Form.BarP, Form.Nav])
        {
            using var scene = new OverflowScene(form);
            scene.Write(report, "change", 900, 1_200);
            scene.Write(report, "keep", 900, 910);
            if (form is Form.Bar or Form.BarP)
            {
                scene.WriteArrow(report);
            }
        }

        return 0;
    }

    // The priority of the command at an index in p and barp: 0 to 4, mixed along the row, so that the hidden commands are not the
    // ones at one end.
    private static int Priority(int index) => (index * 7) % 5;

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private enum Form
    {
        A,
        B,
        P,
        Bar,
        BarP,
        Nav,
    }

    private sealed class OverflowScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private readonly Form _form;
        private readonly bool _trial;
        private readonly string _name;
        private readonly WindowInput _input;
        private readonly OverflowState _state = new();
        private readonly OverflowItemState[] _states = new OverflowItemState[Commands];
        private readonly Signal<int> _fit = Signal.Create(Commands);
        private readonly NodeHandle[] _commands = new NodeHandle[Commands];
        private readonly float[] _widths = new float[Commands];
        private readonly int[] _order = new int[Commands];
        private Element _row;
        private Element _button;
        private float _buttonWidth = 32;
        private int _layouts;

        public OverflowScene(Form form)
        {
            _form = form;
            _trial = form == Form.B;
            _name = form switch
            {
                Form.A => "a",
                Form.B => "b",
                Form.P => "p",
                Form.Bar => "bar",
                Form.BarP => "barp",
                _ => "nav",
            };
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            bool priorities = form is Form.P or Form.BarP;
            for (int i = 0; i < Commands; i++)
            {
                _order[i] = i;
            }

            // The order the commands are placed in: the highest priority first, the first in the row first among equal ones.
            if (priorities)
            {
                Array.Sort(_order, static (x, y) => Priority(x) != Priority(y) ? Priority(y).CompareTo(Priority(x)) : x.CompareTo(y));
            }

            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    if (form is Form.Bar or Form.BarP)
                    {
                        // The window's locale, as a window gives it at its root: the "More" button's name comes from it.
                        _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), () => MakeBar(priorities)).Node);
                        return;
                    }

                    if (form == Form.Nav)
                    {
                        _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), MakeNav).Node);
                        return;
                    }

                    var commands = new Element[Commands];
                    for (int i = 0; i < Commands; i++)
                    {
                        commands[i] = Row(Box().Width(16).Height(16).Background(Color.FromRgb(0x0078D4)), Elements.Text($"Command {i + 1}"))
                            .Gap(8)
                            .Padding(8, 8, 8, 8)
                            .Focusable();
                        if (priorities)
                        {
                            _states[i] = new OverflowItemState();
                            commands[i] = commands[i].OverflowPriority(Priority(i)).OverflowItem(_states[i]);
                        }

                        _commands[i] = commands[i].Node;
                    }

                    _button = Box().Width(32).Height(32).Focusable();
                    _row = Row([.. commands, _button]);
                    if (_trial)
                    {
                        // b: the effect hides the commands from the first that does not fit, and shows the button only then.
                        _ = Effect.Create(() =>
                        {
                            int fit = _fit.Get();
                            for (int i = 0; i < Commands; i++)
                            {
                                SetHidden(_commands[i], i >= fit);
                            }

                            SetHidden(_button.Node, fit >= Commands);
                        });
                    }
                    else
                    {
                        _ = _row.OverflowItems(_state);
                        _ = _button.OverflowButton();
                    }

                    _tree.AppendChild(root, _row.Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            // The commands' widths, from a window wide enough for all of them.
            _frames.Resize(new Size(4_000, 600), 1);
            _frames.RunFrame();
            for (int i = 0; i < Commands; i++)
            {
                _widths[i] = _tree.GetRect(_commands[i]).Width;
            }

            // The bar's "More" button, from a window that shows it.
            if (form is Form.Bar or Form.BarP or Form.Nav)
            {
                _frames.Resize(new Size(300, 600), 1);
                _frames.RunFrame();
                _buttonWidth = _tree.GetRect(_button.Node).Width;
            }

            _tree.LayoutRunHook = _ => _layouts++;
        }

        // Times the stages over the samples; then the bytes and the layouts of 1,000 frames.
        public void Write(Report report, string kind, float first, float second)
        {
            string prefix = $"{_name}_{kind}_";
            int expectedFirst = Hidden(first);
            int expectedSecond = Hidden(second);
            report.Number(prefix + "hidden_first", expectedFirst);
            report.Number(prefix + "hidden_second", expectedSecond);
            if ((kind == "change") == (expectedFirst == expectedSecond))
            {
                throw new InvalidOperationException($"The widths {first} and {second} do not give the kind {kind}.");
            }

            int step = 0;
            for (int i = 0; i < 200; i++)
            {
                Frame(step++ % 2 == 0 ? first : second);
            }

            var input = new double[Samples];
            var layout = new double[Samples];
            var trial = new double[Samples];
            var draw = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                float width = step++ % 2 == 0 ? first : second;
                long start = Stopwatch.GetTimestamp();
                Resize(width);
                long changed = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();
                if (_trial)
                {
                    LayOutAgain();
                }
                else
                {
                    // What the frame writes after its own layout pass, which this sample ran apart.
                    _tree.PublishOverflow();
                }

                long marked = Stopwatch.GetTimestamp();

                // The frame's draw stage runs after a layout pass of its own; with the passes run apart, a paint mark on the root, made
                // untimed, has it build the whole list as that frame does.
                Invalidation.Invalidate(_tree, _root, ChangeKind.Color);
                long again = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long drawn = Stopwatch.GetTimestamp();
                Check(width);
                input[i] = Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds;
                layout[i] = Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds;
                trial[i] = Stopwatch.GetElapsedTime(laidOut, marked).TotalMicroseconds;
                draw[i] = Stopwatch.GetElapsedTime(again, drawn).TotalMicroseconds;
            }

            report.Number(prefix + "input_us_p50", Median(input));
            report.Number(prefix + "input_us_max", input.Max());
            report.Number(prefix + "layout_us_p50", Median(layout));
            report.Number(prefix + "layout_us_max", layout.Max());
            report.Number(prefix + "after_us_p50", Median(trial));
            report.Number(prefix + "after_us_max", trial.Max());
            report.Number(prefix + "frame_us_p50", Median(draw));
            report.Number(prefix + "frame_us_max", draw.Max());
            int layouts = _layouts;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                Frame(step++ % 2 == 0 ? first : second);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            report.Number(prefix + "bytes_per_frame", (double)bytes / Frames);
            report.Number(prefix + "layouts_per_frame", (double)(_layouts - layouts) / Frames);
        }

        // A frame of Right in the bar at 900, the focus moved to the next item shown, round at the end: its median time, input and
        // frame, over the samples; then its bytes over 1,000 frames.
        public void WriteArrow(Report report)
        {
            Frame(900);
            _input.SetActive(true);
            NodeHandle first = Array.Find(_commands, node => !_tree.Nodes.GetRef(node).HidesSubtree);
            if (!_tree.MainWindow.Focus.Focus(first))
            {
                throw new InvalidOperationException($"{_name}: the first command takes no focus.");
            }

            _frames.RunFrame();
            for (int i = 0; i < 200; i++)
            {
                Right();
            }

            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                NodeHandle before = _tree.MainWindow.Focus.Focused;
                long start = Stopwatch.GetTimestamp();
                Right();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                if (_tree.MainWindow.Focus.Focused == before)
                {
                    throw new InvalidOperationException($"{_name}: Right did not move the focus.");
                }
            }

            report.Number(_name + "_arrow_us_p50", Median(times));
            report.Number(_name + "_arrow_us_max", times.Max());
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                Right();
            }

            // Read before the key is made, whose string would count.
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            report.Number(_name + "_arrow_bytes_per_frame", (double)bytes / Frames);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // The number of commands a row of the width hides: none when all fit; else the ones after those that fit beside the button, in
        // the order of placing (the row's order, or the highest priority first).
        private int Hidden(float width)
        {
            float all = _widths.Sum();
            if (all <= width)
            {
                return 0;
            }

            float used = _buttonWidth;
            for (int i = 0; i < Commands; i++)
            {
                used += _widths[_order[i]];
                if (used > width)
                {
                    return Commands - i;
                }
            }

            return 0;
        }

        // The frame hid the number of commands its width gives, in both forms.
        private void Check(float width)
        {
            int hidden = 0;
            for (int i = 0; i < Commands; i++)
            {
                bool hides = _tree.Nodes.GetRef(_commands[i]).HidesSubtree;
                hidden += hides ? 1 : 0;

                // p's states tell what the layout hid; and the hidden ones are the last in the order of placing.
                if ((_form == Form.P && _states[i].IsHidden.Get() != hides) || (hides && !HiddenAt(i, width)))
                {
                    throw new InvalidOperationException($"{_name}: at {width} command {i + 1} is hidden {hides}, against its state or order.");
                }
            }

            int expected = Hidden(width);
            if (hidden != expected || (_form is Form.A or Form.P && _state.HiddenCountValue != expected))
            {
                throw new InvalidOperationException($"{_name}: at {width} the row hid {hidden} commands, not {expected}.");
            }
        }

        // Whether the command at an index is one a row of the width hides: among the last Hidden(width) in the order of placing.
        private bool HiddenAt(int index, float width) => Array.IndexOf(_order, index) >= Commands - Hidden(width);

        // b's step after the layout pass: the first command that does not fit, written to the signal, whose effect hides the commands
        // from it; then the second layout pass, when the effect changed a style.
        private void LayOutAgain()
        {
            _fit.Set(Commands - Hidden(_tree.GetRect(_row.Node).Width));
            LayoutEngine.RunLayoutPass(_tree);
        }

        private void SetHidden(NodeHandle node, bool hidden)
        {
            LayoutStyle style = _tree.Nodes.GetRef(node).Layout.Style;
            if (style.Hidden != hidden)
            {
                _tree.SetStyle(node, style with { Hidden = hidden });
            }
        }

        // bar and barp: the command bar of the 20 commands, the priorities of p on barp's; its buttons are the commands, the "More"
        // button is the button.
        private Element MakeBar(bool priorities)
        {
            var items = new CommandBarItem[Commands];
            for (int i = 0; i < Commands; i++)
            {
                string label = $"Command {i + 1}";
                items[i] = new CommandBarButton(
                    () => label,
                    static () => { },
                    static () => Box().Width(16).Height(16).Background(Color.FromRgb(0x0078D4))
                )
                {
                    OverflowPriority = priorities ? Priority(i) : 0,
                };
            }

            Element bar = Primitive.CommandBar(items);
            _row = bar;
            NodeHandle child = _tree.Nodes.GetRef(bar.Node).FirstChild;
            for (int i = 0; i < Commands; i++)
            {
                _commands[i] = child;
                child = _tree.Nodes.GetRef(child).NextSibling;
            }

            _button = new Element(_tree, child);
            return bar;
        }

        // nav: the navigation view in the top form; its band's box of items is the row, whose children are the commands and the "More"
        // button last.
        private Element MakeNav()
        {
            string[] labels = [.. Enumerable.Range(1, Commands).Select(i => $"Command {i}")];
            Element view = Primitive.NavigationView(
                Signal.Create<IReadOnlyList<string>>(labels),
                static s => s,
                static _ => Signal.Create<IReadOnlyList<string>>([]),
                static _ => false,
                Signal.Create<string?>(null),
                static look =>
                    Row(Box().Width(16).Height(16).Background(Color.FromRgb(0x0078D4)), Elements.Text(() => look.Item.Get()))
                        .Gap(8)
                        .Padding(8, 8, 8, 8),
                static _ => Box().Width(10).Height(10),
                new NavigationViewOptions<string, string> { Mode = NavigationViewMode.Top, MoreIcon = static () => Box().Width(32).Height(32) }
            );
            NodeHandle band = _tree.Nodes.GetRef(view.Node).FirstChild;
            NodeHandle child = _tree.Nodes.GetRef(_tree.Nodes.GetRef(band).FirstChild).FirstChild;
            _row = new Element(_tree, _tree.Nodes.GetRef(child).Parent);
            for (int i = 0; i < Commands; i++)
            {
                _commands[i] = child;
                child = _tree.Nodes.GetRef(child).NextSibling;
            }

            _button = new Element(_tree, child);
            return view;
        }

        private void Right()
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, Key.Right, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _frames.RunFrame();
        }

        // A new width of the window's root, which asks for a layout.
        private void Resize(float width) => Invalidation.NotifyWindowResized(_tree, _root, new Size(width, 600));

        private void Frame(float width)
        {
            Resize(width);
            if (_trial)
            {
                // The draw stage after the passes run apart, as in the timed samples.
                LayoutEngine.RunLayoutPass(_tree);
                LayOutAgain();
                Invalidation.Invalidate(_tree, _root, ChangeKind.Color);
            }

            _frames.RunFrame();
            Check(width);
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
