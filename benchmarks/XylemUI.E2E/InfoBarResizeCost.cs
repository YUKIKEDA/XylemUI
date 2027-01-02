using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of resizing a page of info bars (row B6's wrapped form; design §13.1, "Theme", "InfoBar"): 20 open Fluent info bars, each with
// an icon, a title, a message, an action, and a close button, in a column as wide as the window, with text by DirectWrite and no GPU,
// in the light theme. The window's width goes between two widths, one a frame:
// - line_: 900 and 899, where every bar is on one line
// - wrapped_: 320 and 319, where every bar is wrapped
// - change_: 900 and 320, where every bar changes between the two
// - still_: 900 in every frame, with one box of the page repainted: a frame with no resize
//
// Each side has 200 unmeasured frames before:
// - frame_us_p50: the median microseconds of a resize and its frame, 401 of them
// - bytes: the bytes of 1,000 such frames
// - layouts: the layout passes of one frame, the most of the 1,000
// --reverse runs the sides in the reverse order, so that rounds can alternate the order (.cursor/rules/bench.mdc).
internal static class InfoBarResizeCost
{
    private const int Samples = 401;
    private const int Warmup = 200;
    private const int Frames = 1_000;
    private const int Bars = 20;

    public static int Run(bool reverse)
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("info-bar-resize");
        report.Number("bars", Bars);
        (string Name, float One, float Other)[] sides = [("still", 900, 900), ("line", 900, 899), ("wrapped", 320, 319), ("change", 900, 320)];
        if (reverse)
        {
            Array.Reverse(sides);
        }

        foreach ((string name, float one, float other) in sides)
        {
            using var scene = new BarsScene(one, other);
            (double frame, long bytes, int layouts) = scene.Time();
            report.Number(name + "_frame_us_p50", frame);
            report.Number(name + "_bytes", bytes);
            report.Number(name + "_layouts", layouts);
        }

        return 0;
    }

    private sealed class BarsScene : IDisposable
    {
        private const float Height = 3_000;

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly StepClock _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly Signal<Paint> _mark = Signal.Create(new Paint(Color.FromRgb(0x336699)));
        private readonly float _one;
        private readonly float _other;
        private int _step;

        public BarsScene(float one, float other)
        {
            (_one, _other) = (one, other);
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            var theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element page = Localization.Provide(Signal.Create(CldrLocales.En), () =>
                        FluentTheme.Current.Provide(theme, () =>
                        {
                            var parts = new Element[Bars + 1];
                            parts[0] = Box().Height(8).Background(_mark);
                            for (int i = 1; i < parts.Length; i++)
                            {
                                parts[i] = Fluent.InfoBar(
                                    Signal.Create(true),
                                    new InfoBarContent("Offline")
                                    {
                                        Message = "Changes are kept on this device until the network is back.",
                                        Severity = InfoSeverity.Warning,
                                        Action = static () => Fluent.Button(Elements.Text("Retry"), static () => { }),
                                    }
                                );
                            }

                            return Column(parts).Gap(8);
                        })
                    );
                    _tree.AppendChild(root, page.Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(_one, Height), 1);
        }

        // The median microseconds of a frame, the bytes of 1,000 frames, and the most layout passes one of them took.
        public (double Us, long Bytes, int Layouts) Time()
        {
            for (int i = 0; i < Warmup; i++)
            {
                Frame();
            }

            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                Frame();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            long bytes = 0;
            int layouts = 0;
            for (int i = 0; i < Frames; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                Frame();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                layouts = Math.Max(layouts, _frames.LayoutPasses);
            }

            Array.Sort(times);
            return (times[Samples / 2], bytes, layouts);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private void Frame()
        {
            _step++;
            _time.Now += TimeSpan.FromMilliseconds(16);
            if (_one == _other)
            {
                _mark.Set(new Paint(Color.FromRgb((_step & 1) != 0 ? 0x224466u : 0x336699u)));
                _frames.RunFrame();
            }
            else
            {
                // A resize runs its own frame.
                _frames.Resize(new Size((_step & 1) != 0 ? _other : _one, Height), 1);
            }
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

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }
}
