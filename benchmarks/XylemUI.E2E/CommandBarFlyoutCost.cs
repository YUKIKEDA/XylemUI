using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of the command bar flyout (row B8, design §13.1, "The menu and toolbar group", CommandBarFlyout): Fluent.CommandBarFlyout
// with 5 primary and 6 secondary items (a separator among them), each with an icon, against an anchor over 1,000 buttons of text,
// with the popover's motion (a fade and a slide in over 400 ms, no exit). No window opens: a window core is connected to the
// theme-follow scene's window tier (no GPU, a target that draws nothing) and mounted with FluentRoot.Wrap, light, as FluentDialogCost
// does. The window is 800 x 600 at scale 1, with text by DirectWrite; the clock steps 16 ms a frame.
//
// 1. The frame that opens it, standard (the list open, the focus on the first item of the bar) and transient (the bar alone, the
//    focus left at the anchor), timed in three parts over 31 rounds: the change (the signal set, whose effect makes the popup and
//    its content), the layout pass, and the rest of the frame, checked to build the popup's list alone; and the bytes of the frames
//    of the motion after it, with their count.
// 2. With the standard flyout open, the frames of a key, each timed whole (input and frame) over 31 frames of each kind, then their
//    bytes over 1,000 frames: Down (through the bar, "More", and the list, round the ends); Right and Left in turn (in the bar),
//    timed apart; and Enter on "More" (which closes and opens the list in turn, a layout of the list each time), the closing and
//    the opening frames timed apart.
// 3. With the transient flyout open and the focus moved into its bar by Tab, the frame of Tab again, which opens the list, focuses
//    its first item, and turns the flyout standard (design §13.1, "CommandBarFlyout", PR #1489's question 3), timed whole over the
//    31 rounds of part 1, with the greatest bytes of one such frame.
internal static class CommandBarFlyoutCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("commandbar-flyout");
        report.Number("buttons", 1_000);
        foreach (FlyoutShowMode mode in (FlyoutShowMode[])[FlyoutShowMode.Standard, FlyoutShowMode.Transient])
        {
            using var scene = new FlyoutScene(mode);
            string prefix = mode == FlyoutShowMode.Standard ? "standard_" : "transient_";
            var change = new double[Samples];
            var layout = new double[Samples];
            var draw = new double[Samples];
            var turn = new double[Samples];
            long turnBytes = 0;
            (int Frames, long Bytes) motion = default;
            for (int i = -3; i < Samples; i++)
            {
                (double c, double l, double d) = scene.TimeOpen(check: i >= 0);
                (int frames, long bytes) = scene.Settle();
                if (mode == FlyoutShowMode.Transient)
                {
                    (double t, long b) = scene.TimeTurn();
                    if (i >= 0)
                    {
                        turn[i] = t;
                        turnBytes = Math.Max(turnBytes, b);
                    }
                }

                scene.Close();
                _ = scene.Settle();
                if (i >= 0)
                {
                    (change[i], layout[i], draw[i]) = (c, l, d);
                    motion = (frames, bytes);
                }
            }

            // The motion takes more than one frame; a flyout that did not move would count nothing.
            if (motion.Frames < 9)
            {
                throw new InvalidOperationException("The flyout did not move.");
            }

            report.Number(prefix + "open_change_us_p50", Median(change));
            report.Number(prefix + "open_layout_us_p50", Median(layout));
            report.Number(prefix + "open_draw_stage_us_p50", Median(draw));
            report.Number(prefix + "motion_in_frames", motion.Frames);
            report.Number(prefix + "motion_in_bytes", motion.Bytes);
            if (mode == FlyoutShowMode.Standard)
            {
                scene.WriteKeys(report);
            }
            else
            {
                report.Number("transient_turn_frame_us_p50", Median(turn));
                report.Number("transient_turn_frame_us_max", turn.Max());
                report.Number("transient_turn_bytes_max", turnBytes);
            }
        }

        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class FlyoutScene : IDisposable
    {
        private static readonly SystemAppearance Os = new(ColorScheme.Light, false, Color.FromRgb(0x0078D4), null);

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly TextContext _text;
        private readonly ThemeFollowCost.FlagScheduler _scheduler = new();
        private readonly ThemeFollowCost.NoWindow _window;
        private readonly WindowCore _core;
        private readonly GlyphAtlas _atlas;
        private readonly UiTree _tree;
        private readonly StepClock _time = new();
        private readonly Signal<bool> _open = Signal.Create(false);
        private readonly FlyoutShowMode _mode;
        private Element _anchor;

        public FlyoutScene(FlyoutShowMode mode)
        {
            _mode = mode;
            _text = new TextContext(_fonts);
            _window = new ThemeFollowCost.NoWindow(_scheduler);
            _core = new WindowCore(new UiTree(_text), new ThemeFollowCost.SceneSettings(Os), null, null, null, null);
            _tree = _core.Tree;
            _atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
            _core.Connect(_window, _atlas, Color.FromRgb(0xFFFFFF), _time);
            _window.Attach();
            _core.Mount(Root, FluentRoot.Wrap, Os, "commandbar-flyout", new Size(800, 600), 1);
            _window.RootMounted();
            _core.Input.SetActive(true);
            _core.Frames.RunFrame();
            if (!_tree.MainWindow.Focus.Focus(_anchor.Node))
            {
                throw new InvalidOperationException("The anchor takes no focus.");
            }

            _core.Frames.RunFrame();
        }

        public void Close()
        {
            Step();
            _open.Set(false);
            _core.Frames.RunFrame();
            if (_tree.MainWindow.Popups.Count != 0)
            {
                throw new InvalidOperationException("The flyout did not close.");
            }
        }

        // The microseconds of the signal set, of the layout pass after it, and of the rest of the frame; checked, when asked, to build
        // the popup's list alone.
        public (double Change, double Layout, double Draw) TimeOpen(bool check)
        {
            Step();
            long start = Stopwatch.GetTimestamp();
            _open.Set(true);
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            int builds = _core.Frames.MainBuilds;
            _core.Frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();

            // Opening a popup builds its list alone; a node left out of the tree would build the window's list of 1,000 buttons too.
            // The warm-up rounds are not checked.
            if (check && _core.Frames.MainBuilds != builds)
            {
                throw new InvalidOperationException("The frame that opened the flyout built the window's list.");
            }

            bool inside = _tree.MainWindow.Popups.PopupContaining(_tree.MainWindow.Focus.Focused) is not null;
            if (_tree.MainWindow.Popups.Count != 1 || inside != (_mode == FlyoutShowMode.Standard))
            {
                throw new InvalidOperationException("The flyout did not open as its mode does.");
            }

            return (
                Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds,
                Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds
            );
        }

        // With the transient flyout open: Tab into its bar, then the frame of Tab again, which opens the list and turns the flyout
        // standard, timed whole with its bytes; checked to turn it.
        public (double Micros, long Bytes) TimeTurn()
        {
            Step();
            _ = _core.Input.Handle(new KeyInput(KeyEventKind.Down, Key.Tab, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _core.Frames.RunFrame();
            if (_tree.MainWindow.Popups.PopupContaining(_tree.MainWindow.Focus.Focused) is null)
            {
                throw new InvalidOperationException("Tab did not reach the flyout's bar.");
            }

            Step();
            int builds = _core.Frames.MainBuilds;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _ = _core.Input.Handle(new KeyInput(KeyEventKind.Down, Key.Tab, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _core.Frames.RunFrame();
            double micros = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (_tree.MainWindow.Popups.TransientCount != 0 || _tree.MainWindow.Popups.Count != 1)
            {
                throw new InvalidOperationException("Tab did not turn the flyout standard.");
            }

            if (_core.Frames.MainBuilds != builds)
            {
                throw new InvalidOperationException("The frame that turned the flyout built the window's list.");
            }

            return (micros, bytes);
        }

        // Runs frames 16 ms apart until no motion is left: their count and bytes.
        public (int Frames, long Bytes) Settle()
        {
            int frames = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            while (_tree.MainWindow.Animations.Count > 0)
            {
                Step();
                _core.Frames.RunFrame();
                frames++;
            }

            return (frames, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        // The frames of Down, of Right and Left in turn, and of Enter on "More", with the standard flyout open.
        public void WriteKeys(Report report)
        {
            Step();
            _open.Set(true);
            _core.Frames.RunFrame();
            _ = Settle();
            NodeHandle first = _tree.MainWindow.Focus.Focused;
            NodeHandle bar = _tree.Nodes.GetRef(first).Parent;
            NodeHandle list = _tree.Nodes.GetRef(bar).NextSibling;
            NodeHandle more = _tree.Nodes.GetRef(bar).LastChild;
            WriteKey(report, "down_", static _ => Key.Down, () => true);
            if (!_tree.MainWindow.Focus.Focus(first))
            {
                throw new InvalidOperationException("The bar's first item takes no focus.");
            }

            _core.Frames.RunFrame();
            WriteKey(report, "right_left_", static i => i % 2 == 0 ? Key.Right : Key.Left, () => true, "right", "left");
            if (!_tree.MainWindow.Focus.Focus(more))
            {
                throw new InvalidOperationException("The \"More\" button takes no focus.");
            }

            _core.Frames.RunFrame();
            bool shown = !_tree.Nodes.GetRef(list).HidesSubtree;
            WriteKey(
                report,
                "more_enter_",
                static _ => Key.Enter,
                () =>
                {
                    bool now = !_tree.Nodes.GetRef(list).HidesSubtree;
                    bool turned = now != shown;
                    shown = now;
                    return turned;
                },
                "close",
                "open"
            );
        }

        public void Dispose()
        {
            _core.Dispose();
            _atlas.Dispose();
            _text.Dispose();
            _fonts.Dispose();
        }

        // The frames of a key, each checked to move the focus (or, for "More", to pass the check), after 100 uncounted: with two
        // names, the frames in turn are two kinds (an even count of frames before them, so the first name is the first kind), each
        // timed over the samples; with one, all are; their median and greatest time; then their bytes over 1,000 frames.
        private void WriteKey(Report report, string prefix, Func<int, Key> key, Func<bool> changed, params string[] kinds)
        {
            int n = 0;
            for (int i = 0; i < 100; i++)
            {
                Press(key(n++), changed);
            }

            int count = Math.Max(1, kinds.Length);
            var times = new double[count][];
            for (int k = 0; k < count; k++)
            {
                times[k] = new double[Samples];
            }

            for (int i = 0; i < Samples * count; i++)
            {
                long start = Stopwatch.GetTimestamp();
                Press(key(n++), changed);
                times[i % count][i / count] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                Press(key(n++), changed);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            for (int k = 0; k < count; k++)
            {
                string name = kinds.Length == 0 ? prefix : prefix + kinds[k] + "_";
                report.Number(name + "frame_us_p50", Median(times[k]));
                report.Number(name + "frame_us_max", times[k].Max());
            }

            report.Number(prefix + "bytes_per_frame", (double)bytes / Frames);
        }

        private void Press(Key key, Func<bool> changed)
        {
            NodeHandle before = _tree.MainWindow.Focus.Focused;
            Step();
            _ = _core.Input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _core.Frames.RunFrame();
            if (key == Key.Enter ? !changed() : _tree.MainWindow.Focus.Focused == before)
            {
                throw new InvalidOperationException($"{key} did nothing.");
            }
        }

        private void Step() => _time.Now += TimeSpan.FromMilliseconds(16);

        private Element Root()
        {
            var buttons = new Element[1_000];
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i] = Primitive.Button(Elements.Text($"Button {i + 1}"), static () => { });
            }

            _anchor = Primitive.Button(Elements.Text("Edit"), static () => { });
            CommandBarItem[] primary =
            [
                Item("Cut", FluentIcons.Cut20Regular),
                Item("Copy", FluentIcons.Copy20Regular),
                Item("Paste", FluentIcons.ClipboardPaste20Regular),
                new CommandBarToggle(Signal.Create(false), static () => "Bold", static () => Primitive.Icon(FluentIcons.TextBold20Regular, 20)),
                Item("Italic", FluentIcons.TextItalic20Regular),
            ];
            CommandBarItem[] secondary =
            [
                Item("Undo", FluentIcons.ArrowUndo20Regular),
                Item("Redo", FluentIcons.ArrowRedo20Regular),
                new CommandBarSeparator(),
                Item("Select all", FluentIcons.SelectAllOn20Regular),
                new CommandBarToggle(Signal.Create(true), static () => "Word wrap", static () => Primitive.Icon(FluentIcons.TextWrap20Regular, 20)),
                Item("Settings", FluentIcons.Settings20Regular),
            ];
            Element flyout = Fluent.CommandBarFlyout(_anchor, _open, primary, secondary, options: new() { ShowMode = _mode });
            return Elements.Column(flyout, Elements.Column(buttons));
        }

        private static CommandBarButton Item(string label, IconGlyph icon) => new(() => label, static () => { }, () => Primitive.Icon(icon, 20));
    }

    private sealed class StepClock : TimeProvider
    {
        public TimeSpan Now { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;
    }
}
