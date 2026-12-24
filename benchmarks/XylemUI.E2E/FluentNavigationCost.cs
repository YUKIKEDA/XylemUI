using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of the motion of Fluent.NavigationView (row B5's 9a, design §13.1, "ナビゲーションの組", "テーマ"), in a window of
// 1,200 x 800 with text and no GPU: 10 items with two icons each, over contents of one text, all made before the timing. The band
// (the top form) slides its bar over 600 ms from the item selected before to the new one; the pane (the left form) fades its mark in
// over 100 ms. In each form:
//
// 1. paint: a frame that repaints a box beside the view, whose list is built again: what a frame of the view costs with no motion.
// 2. select: the frame of a selection, the next item each time: the input (the selection written), the layout pass (the content
//    shown changes), and the rest of the frame.
// 3. move: the frames after it, 16 ms apart, until no animation runs: the animations' tick (the marks' effects write the transform
//    and the opacity in it), the layout pass, and the rest of the frame, with the layouts they ran, which are none.
//
// The bytes are those of whole frames, over as many selections and their motion.
internal static class FluentNavigationCost
{
    private const int Items = 10;
    private const int Samples = 31;
    private const int Warm = 20;
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(16);

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("navigation-fluent");
        foreach ((string name, NavigationViewMode mode) in new[] { ("band_", NavigationViewMode.Top), ("pane_", NavigationViewMode.Left) })
        {
            using var scene = new MotionScene(mode);
            scene.Write(report, name);
        }

        return 0;
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }

    private sealed class MotionScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly StepClock _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly string[] _names = [.. Enumerable.Range(1, Items).Select(i => $"Item{i}")];
        private readonly Signal<string?> _selected = Signal.Create<string?>("Item1");
        private Element _swatch;
        private bool _flip;
        private int _at;
        private int _runs;

        public MotionScene(NavigationViewMode mode)
        {
            var roots = Signal.Create<IReadOnlyList<string>>(_names);
            var none = Signal.Create<IReadOnlyList<string>>([]);
            var theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element View()
                    {
                        _swatch = Box().Width(8).Height(8);
                        Element view = Fluent.NavigationView(
                            roots,
                            static s => s,
                            _ => none,
                            static _ => false,
                            _selected,
                            static look => Elements.Text(() => look.Item.Get()),
                            static item => Elements.Text(() => item.Get()),
                            static _ => new NavigationIcons(FluentIcons.Home20Regular, FluentIcons.Home20Filled),
                            new NavigationViewOptions<string, string> { Mode = mode }
                        );
                        return Column(_swatch, view.Width(1_200).Height(700));
                    }

                    Element made = Localization.Provide(Signal.Create(CldrLocales.En), () => FluentTheme.Current.Provide(theme, View));
                    _tree.AppendChild(root, made.Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            _frames.Resize(new Size(1_200, 800), 1);
            _frames.RunFrame();
            _tree.LayoutRunHook = _ => _runs++;

            // Every content is made here, so that no frame timed makes one.
            for (int i = 0; i < Items + Warm; i++)
            {
                Select();
                _frames.RunFrame();
                Rest();
            }
        }

        public void Write(Report report, string prefix)
        {
            (List<double> input, List<double> layout, List<double> draw) = ([], [], []);
            for (int i = 0; i < Samples; i++)
            {
                Time(Paint, input, layout, draw);
            }

            WriteStages(report, prefix + "paint_", input, layout, draw);
            (input, layout, draw) = ([], [], []);
            (List<double> tick, List<double> moveLayout, List<double> moveDraw) = ([], [], []);
            int runs = 0;
            for (int i = 0; i < Samples; i++)
            {
                Time(Select, input, layout, draw);
                _runs = 0;
                while (_tree.Animations.Count > 0)
                {
                    Time(Tick, tick, moveLayout, moveDraw);
                }

                runs += _runs;
            }

            WriteStages(report, prefix + "select_", input, layout, draw);
            WriteStages(report, prefix + "move_", tick, moveLayout, moveDraw);
            report.Number(prefix + "move_frames", tick.Count);
            report.Number(prefix + "move_layout_runs", runs);

            long selectBytes = 0;
            long moveBytes = 0;
            int frames = 0;
            for (int i = 0; i < Samples; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                Select();
                _frames.RunFrame();
                long selected = GC.GetAllocatedBytesForCurrentThread();
                frames += Rest();
                moveBytes += GC.GetAllocatedBytesForCurrentThread() - selected;
                selectBytes += selected - before;
            }

            report.Number(prefix + "select_bytes_per_frame", (double)selectBytes / Samples);
            report.Number(prefix + "move_bytes", moveBytes);
            report.Number(prefix + "move_bytes_frames", frames);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private static void WriteStages(Report report, string prefix, List<double> input, List<double> layout, List<double> draw)
        {
            foreach ((string stage, List<double> values) in new[] { ("input", input), ("layout", layout), ("frame", draw) })
            {
                report.Number($"{prefix}{stage}_us_p50", Median(values));
                report.Number($"{prefix}{stage}_us_max", values.Max());
            }
        }

        private void Time(Action input, List<double> change, List<double> layout, List<double> draw)
        {
            int built = _frames.MainBuilds;
            long start = Stopwatch.GetTimestamp();
            input();
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            change.Add(Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds);
            layout.Add(Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds);
            draw.Add(Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds);
            if (_frames.MainBuilds != built + 1)
            {
                throw new InvalidOperationException($"A frame built the list {_frames.MainBuilds - built} times, not once.");
            }
        }

        private void Paint()
        {
            _flip = !_flip;
            _ = _swatch.Background(_flip ? Color.FromRgb(0xFFFFFF) : Color.FromRgb(0x000000));
        }

        private void Select()
        {
            _at = (_at + 1) % Items;
            _selected.Set(_names[_at]);
        }

        private void Tick()
        {
            _time.Now += Step;
            _tree.Animations.Tick(_time.Now);
        }

        // The frames of the motion, each the clock moved by 16 ms, until none runs.
        private int Rest()
        {
            int frames = 0;
            while (_tree.Animations.Count > 0)
            {
                _time.Now += Step;
                _frames.RunFrame();
                frames++;
            }

            return frames;
        }
    }

    // A clock that moves only when the scene moves it.
    private sealed class StepClock : TimeProvider
    {
        public TimeSpan Now { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public void Present() { }
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }
}
