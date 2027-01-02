using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;

namespace XylemUI.E2E;

// The costs of the Fluent dialog (row B7, design §13.1, "The dialog and flyout group", "Theme"; PR #1429's review O1): the dialog
// scene's confirm dialog drawn by Fluent.Dialog and Fluent.DialogButtons, with the theme's motions (the surface's scale and fade and
// the backdrop's fade, 250 ms each way), over 1,000 buttons of text. No window opens: a window core is connected to the
// theme-follow scene's window tier (no GPU, a target that draws nothing) and mounted with FluentRoot.Wrap, light, as
// CardHoverCost does. The window is 800 x 600 at scale 1, with text by DirectWrite; the clock steps 16 ms a frame.
//
// 1. The frame that opens it, timed in three parts over 31 rounds: the change (the signal set, whose effect makes the popup), the
//    layout pass, and the rest of the frame; and the bytes of the frames of the opening motion after it and of the closing motion
//    after the frame that closes, with their counts.
// 2. 1,000 frames with the dialog open and nothing changed: the bytes.
// 3. 1,000 frames that each resize the open dialog's window between 800 and 820 wide, which the button row's narrow-window check
//    reads but does not cross: the bytes, the nodes the layout ran over (LayoutRunHook), and the frames that changed the row's
//    direction.
// 4. 100 frames that each resize it across 480 (470 and 490): the bytes, and the frames that changed the row's direction.
internal static class FluentDialogCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Crossings = 100;

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("fluent-dialog");
        using var scene = new FluentDialogScene();
        report.Number("buttons", 1_000);

        var change = new double[Samples];
        var layout = new double[Samples];
        var draw = new double[Samples];
        (int InFrames, long InBytes, int OutFrames, long OutBytes) motion = default;
        for (int i = -3; i < Samples; i++)
        {
            (double c, double l, double d) = scene.TimeOpen();
            (int inFrames, long inBytes) = scene.Settle();
            scene.Close();
            (int outFrames, long outBytes) = scene.Settle();
            if (i >= 0)
            {
                (change[i], layout[i], draw[i]) = (c, l, d);
                motion = (inFrames, inBytes, outFrames, outBytes);
            }
        }

        // Both motions take more than one frame each way; a dialog that did not move would count nothing.
        if (motion.InFrames < 9 || motion.OutFrames < 9)
        {
            throw new InvalidOperationException("The dialog did not move.");
        }

        report.Number("open_change_us_p50", Median(change));
        report.Number("open_layout_us_p50", Median(layout));
        report.Number("open_draw_stage_us_p50", Median(draw));
        report.Number("motion_in_frames", motion.InFrames);
        report.Number("motion_in_bytes", motion.InBytes);
        report.Number("motion_out_frames", motion.OutFrames);
        report.Number("motion_out_bytes", motion.OutBytes);

        scene.Open();
        _ = scene.Settle();
        report.Number("steady_bytes_per_frame", (double)scene.CountFrames(Frames, static _ => null).Bytes / Frames);
        (long resizeBytes, int resizeLayouts, int resizeTurns) = scene.CountFrames(Frames, static i => i % 2 == 0 ? 820 : 800);
        report.Number("resize_bytes_per_frame", (double)resizeBytes / Frames);
        report.Number("resize_layouts", resizeLayouts);
        report.Number("resize_row_turns", resizeTurns);
        (long crossBytes, _, int crossTurns) = scene.CountFrames(Crossings, static i => i % 2 == 0 ? 470 : 490);
        report.Number("cross_bytes_per_frame", (double)crossBytes / Crossings);
        report.Number("cross_row_turns", crossTurns);
        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class FluentDialogScene : IDisposable
    {
        private const float Height = 600;

        private static readonly SystemAppearance Os = new(ColorScheme.Light, false, Color.FromRgb(0x0078D4), null);

        private static readonly DialogButton<int>[] Buttons =
        [
            new("Remove", 1) { IsDefault = true, IsDestructive = true },
            new("Cancel", 0, DialogButtonKind.Cancel),
        ];

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly TextContext _text;
        private readonly ThemeFollowCost.FlagScheduler _scheduler = new();
        private readonly ThemeFollowCost.NoWindow _window;
        private readonly WindowCore _core;
        private readonly GlyphAtlas _atlas;
        private readonly UiTree _tree;
        private readonly StepClock _time = new();
        private readonly Signal<bool> _open = Signal.Create(false);
        private Element _row;
        private int _layouts;

        public FluentDialogScene()
        {
            _text = new TextContext(_fonts);
            _window = new ThemeFollowCost.NoWindow(_scheduler);
            _core = new WindowCore(new UiTree(_text), new ThemeFollowCost.SceneSettings(Os), null, null, null, null);
            _tree = _core.Tree;
            _atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
            _core.Connect(_window, _atlas, Color.FromRgb(0xFFFFFF), _time);
            _window.Attach();
            _core.Mount(Root, FluentRoot.Wrap, Os, "fluent-dialog", new Size(800, Height), 1);
            _window.RootMounted();
            _core.Input.SetActive(true);
            _core.Frames.RunFrame();
            _tree.LayoutRunHook = _ => _layouts++;
        }

        public void Open()
        {
            Step();
            _open.Set(true);
            _core.Frames.RunFrame();
        }

        public void Close()
        {
            Step();
            _open.Set(false);
            _core.Frames.RunFrame();
        }

        // The microseconds of the signal set, of the layout pass after it, and of the rest of the frame.
        public (double Change, double Layout, double Draw) TimeOpen()
        {
            Step();
            long start = Stopwatch.GetTimestamp();
            _open.Set(true);
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _core.Frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            return (
                Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds,
                Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds
            );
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

        // Runs frames, each after the window is resized to the width the function gives for it (none for null), after 100 such
        // frames uncounted: the bytes, the layouts that ran, and the frames after which the row's direction differed.
        public (long Bytes, int Layouts, int Turns) CountFrames(int count, Func<int, float?> width)
        {
            for (int i = 0; i < 100; i++)
            {
                Frame(width(i));
            }

            if (_tree.MainWindow.Popups.PopupContaining(_tree.MainWindow.Focus.Focused) is null)
            {
                throw new InvalidOperationException("The dialog is not open.");
            }

            int layouts = _layouts;
            int turns = 0;
            long bytes = 0;
            for (int i = 0; i < count; i++)
            {
                bool stacked = Stacked();
                long before = GC.GetAllocatedBytesForCurrentThread();
                Frame(width(i));
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                if (Stacked() != stacked)
                {
                    turns++;
                }
            }

            return (bytes, _layouts - layouts, turns);
        }

        public void Dispose()
        {
            _core.Dispose();
            _atlas.Dispose();
            _text.Dispose();
            _fonts.Dispose();
        }

        private void Frame(float? width)
        {
            Step();
            if (width is { } w)
            {
                _core.Resize(new Size(w, Height), 1);
            }

            _core.Frames.RunFrame();
        }

        private void Step() => _time.Now += TimeSpan.FromMilliseconds(16);

        // Whether the row's buttons stand one under the other.
        private bool Stacked() =>
            _tree.Nodes.GetRef(_row.Node).Layout.Style.Algorithm is LayoutAlgorithm.Flex { Props.Direction: FlexDirection.Column };

        private Element Root()
        {
            var buttons = new Element[1_000];
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i] = Primitive.Button(Elements.Text($"Button {i + 1}"), static () => { });
            }

            return Elements.Column(Fluent.Dialog(_open, Panel), Elements.Column(buttons));
        }

        private Element Panel() =>
            Elements
                .Column(
                    Primitive.DialogTitle(Elements.Text("Remove the item?")),
                    Primitive.DialogDescription(Elements.Text("It cannot be brought back.")),
                    _row = Fluent.DialogButtons(Buttons, static _ => { })
                )
                .Gap(8);
    }

    private sealed class StepClock : TimeProvider
    {
        public TimeSpan Now { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;
    }
}
