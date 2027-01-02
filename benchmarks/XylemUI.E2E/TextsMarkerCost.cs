using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;
using XylemUI.Text;
using XylemUI.Theme.Fluent;

namespace XylemUI.E2E;

// The frame of row M1b's texts window when only its marker changes (Issue #1769): in the window run of 2026-12-26 the space key
// took 461 ms to the screen in XylemUI's build of d4b7e5d5c, against 30 ms in Avalonia and GPUI, and most keys took more than
// the harness's 1 s. No window opens: a window core (WindowCore) is mounted with FluentRoot.Wrap around WidgetApps.TextsTree, as
// `app --texts` mounts it, at 1,860 x 980 logical pixels at scale 1.25 (the owner's monitor) with the OS's dark appearance, and its
// target is the hardware's device drawing into a texture of 2,325 x 1,225.
//
// Two trees, each in a process of its own: "texts-marker" with each leaf's language (the window's tree), and "texts-marker
// nolanguage" without it. The first frame (layout, text shaped, display list, glyphs) is timed once; then the marker is switched
// 200 times, each followed by its frame, after 10 that are not counted. Each switched frame is timed whole (the signal set and
// RunFrame), in the part up to the renderer's draw (build) and the renderer's draw, with its GPU time (timestamp queries, read
// after a pixel read waits for the GPU) and its bytes, and the marker's pixel is read back. Where the developer tools' frame log is in the
// binary (TextsMarkerCost.Stages.cs, a build with -p:XylemUIDevToolsSupport=true), each frame's stages come from it too.
//
// "buttons-theme <switches>" mounts the buttons window (WidgetApps.ButtonsTree) the same way, at scale 1 (the key runs' window, at
// 96 DPI) with the OS's light appearance, and each switch sets the dark theme and the marker as the T key's handler does: the T key
// took 24.0 ms to the screen in the build of d4b7e5d5c and 21.2 ms in that of 20de4585 (2026-12-26), and this scene times the
// frame of each build with no window. The frames that the switched frame asks for after it are run, counted, and timed apart; the
// screen shows the marker from the switched frame.
internal static partial class TextsMarkerCost
{
    private const int Width = 1_860;
    private const int Height = 980;
    private const float TextsScale = 1.25f;
    private const int Warmup = 10;
    private const int Switches = 200;
    private const int MaxSettleFrames = 10;

    private static readonly SystemAppearance OsDark = new(ColorScheme.Dark, false, Color.FromRgb(0x0078D4), null);
    private static readonly SystemAppearance OsLight = new(ColorScheme.Light, false, Color.FromRgb(0x0078D4), null);

    // texts: "none" (the marker alone), "all" (every leaf's text, the C key), or "one" (the first leaf's text) (#2053).
    public static int Run(bool language, string accessibility, string texts)
    {
        Start();
        using var report = new Report("texts-marker");
        report.Number("language", language ? 1 : 0);
        report.Text("accessibility", accessibility);
        report.Text("texts", texts);
        Signal<bool> other = Signal.Create(false);
        Signal<bool> first = texts == "one" ? Signal.Create(false) : other;
        Action? change = texts switch
        {
            "none" => null,
            "all" => () => other.Set(!other.Peek()),
            "one" => () => first.Set(!first.Peek()),
            _ => throw new ArgumentException($"--texts is none, all, or one, not '{texts}'."),
        };
        using var scene = new MarkerScene(
            marked => WidgetApps.TextsTree(language, marked, other, first),
            change,
            OsDark,
            TextsScale,
            "texts-marker",
            accessibility
        );
        Measure(report, scene, Switches);
        return 0;
    }

    public static int RunButtons(int switches)
    {
        Start();
        using var report = new Report("buttons-theme");
        Signal<bool> dark = Signal.Create(false);
        using var scene = new MarkerScene(
            marked => WidgetApps.ButtonsTree(marked, dark),
            () => dark.Set(!dark.Peek()),
            OsLight,
            1,
            "buttons-theme",
            "none"
        );
        Measure(report, scene, switches);
        return 0;
    }

    private static void Start()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
    }

    private static void Measure(Report report, MarkerScene scene, int switches)
    {
        report.Number("switches", switches);
        report.Number("first_frame_ms", scene.FirstFrameMs);
        var total = new List<double>(switches);
        var build = new List<double>(switches);
        var draw = new List<double>(switches);
        var gpu = new List<double>(switches);
        var settle = new List<double>(switches);
        long bytes = 0;
        long settleFrames = 0;
        var stages = new List<double[]>(switches);

        for (int i = 0; i < Warmup + switches; i++)
        {
            FrameCost cost = scene.Switch();
            if (i < Warmup)
            {
                continue;
            }

            total.Add(cost.Total);
            build.Add(cost.Build);
            draw.Add(cost.Draw);
            gpu.Add(cost.Gpu);
            settle.Add(cost.SettleMs);
            bytes += cost.Bytes;
            settleFrames += cost.SettleFrames;
            AddStages(scene, stages);
        }

        report.Series("frame_ms", total);
        report.Series("build_ms", build);
        report.Series("draw_ms", draw);
        report.Series("gpu_ms", gpu);
        report.Series("settle_ms", settle);
        report.Number("frame_bytes", (double)bytes / switches);
        report.Number("settle_frames", (double)settleFrames / switches);
        report.Number("draws", scene.Renderer.LastDrawCount);
        ReportStages(report, stages);
    }

    // The stages of the frame just run, from the frame log, and their series in the report: nothing where the log is not in the
    // binary (TextsMarkerCost.Stages.cs).
    static partial void AddStages(MarkerScene scene, List<double[]> stages);

    static partial void ReportStages(Report report, List<double[]> stages);

    private readonly record struct FrameCost(double Total, double Build, double Draw, double Gpu, long Bytes, int SettleFrames, double SettleMs);

    private sealed partial class MarkerScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly TextContext _text;
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly ThemeFollowCost.FlagScheduler _scheduler = new();
        private readonly OffscreenWindow _window;
        private readonly ThemeFollowCost.SceneSettings _settings;
        private readonly WindowCore _core;
        private readonly Signal<bool> _marked = Signal.Create(false);
        private readonly Action? _change;

        // The tree is made from the marker's signal; `change` runs before each switch of the marker, as the key's handler runs it.
        public MarkerScene(
            Func<Signal<bool>, Element> tree,
            Action? change,
            SystemAppearance appearance,
            float scale,
            string title,
            string accessibility
        )
        {
            _change = change;
            _settings = new ThemeFollowCost.SceneSettings(appearance);
            _text = new TextContext(_fonts);
            Renderer = D3D11Renderer.CreateOffscreen((int)(Width * scale), (int)(Height * scale), useWarp: false);
            Renderer.StartMeasuringFrames();
            Target = new TimedTarget(Renderer);
            _window = new OffscreenWindow(_scheduler, Target, scale, title);
            _core = new WindowCore(new UiTree(_text), _settings, null, null, null, null);
            _core.Connect(_window, _atlas, Color.FromRgb(0x000000));
            _window.Attach();
            long start = Stopwatch.GetTimestamp();
            _core.Mount(() => tree(_marked), FluentRoot.Wrap, appearance, title, new Size(Width, Height), scale);
            _window.RootMounted();
            _core.Frames.RunFrame();
            _ = Renderer.ReadPixel(0, 0);
            FirstFrameMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            AttachLog();
            StartAccessibility(accessibility);
        }

        public D3D11Renderer Renderer { get; }

        public TimedTarget Target { get; }

        public double FirstFrameMs { get; }

        public WindowFrames Frames => _core.Frames;

        public FrameCost Switch()
        {
            _scheduler.Requested = false;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _change?.Invoke();
            _marked.Set(!_marked.Peek());
            _core.Frames.RunFrame();
            long end = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (Target.DrawStart < start)
            {
                throw new InvalidOperationException("The marker's frame drew nothing.");
            }

            // A pixel read waits for the GPU; then the frame's queries are ready. The marker is at the client area's top left.
            Color pixel = Renderer.ReadPixel(4, 4);
            Color want = Color.FromRgb(_marked.Peek() ? 0xCC6633u : 0x3366CCu);
            if (pixel != want)
            {
                throw new InvalidOperationException($"The marker is {pixel}, not {want}.");
            }

            double gpu = 0;
            while (Renderer.TryReadGpuMilliseconds(out double read))
            {
                gpu = read;
            }

            double total = Stopwatch.GetElapsedTime(start, end).TotalMilliseconds;
            double buildMs = Stopwatch.GetElapsedTime(start, Target.DrawStart).TotalMilliseconds;
            double drawMs = Stopwatch.GetElapsedTime(Target.DrawStart, Target.DrawEnd).TotalMilliseconds;

            // The frames the switched one asks for after it (a theme's transitions), until none is asked for.
            int settle = 0;
            long settleStart = Stopwatch.GetTimestamp();
            while (_scheduler.Requested && settle < MaxSettleFrames)
            {
                _scheduler.Requested = false;
                _core.Frames.RunFrame();
                settle++;
            }

            if (_scheduler.Requested)
            {
                throw new InvalidOperationException($"The frames still asked for a frame after the switch and {MaxSettleFrames} more.");
            }

            return new FrameCost(total, buildMs, drawMs, gpu, bytes, settle, Stopwatch.GetElapsedTime(settleStart).TotalMilliseconds);
        }

        public void Dispose()
        {
            StopAccessibility();
            _core.Dispose();
            _atlas.Dispose();
            Renderer.Dispose();
            _text.Dispose();
            _fonts.Dispose();
        }

        partial void AttachLog();

        partial void StartAccessibility(string accessibility);

        partial void StopAccessibility();
    }

    // Passes the draws on to the renderer, and keeps when the last one started and ended.
    private sealed class TimedTarget(D3D11Renderer renderer) : IRenderTarget
    {
        private readonly IRenderTarget _inner = renderer;

        public long DrawStart { get; private set; }

        public long DrawEnd { get; private set; }

        void IRenderTarget.Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            DrawStart = Stopwatch.GetTimestamp();
            _inner.Draw(lists, clearColor, atlas, images);
            DrawEnd = Stopwatch.GetTimestamp();
        }

        PresentResult IRenderTarget.Present() => _inner.Present();
    }

    // The window tier of the scene: shown and active, at the scene's size and scale, drawing into the offscreen target.
    private sealed partial class OffscreenWindow(ThemeFollowCost.FlagScheduler scheduler, IRenderTarget target, float scale, string title)
        : IPlatformWindow
    {
        public (int Width, int Height) ClientSize => ((int)(Width * scale), (int)(Height * scale));

        public float ScaleFactor => scale;

        public bool IsShowing => true;

        public bool IsActive => true;

        public string Title => title;

        public TitleBarKind TitleBar => TitleBarKind.System;

        public bool UsesMica => false;

        public bool IsMaximized => false;

        public TextRenderingParameters TextRendering => TextRenderingParameters.Default;

        public IRenderTarget Target => target;

        public IFrameScheduler FrameScheduler => scheduler;

        public IPointerPlatform Pointer { get; } = new NoPointer();

        public ITextInputPlatform? TextInput => null;

        public void Attach() { }

        public void RootMounted() { }

        public void Show() { }

        public System.Numerics.Vector2 ClientToScreen(System.Numerics.Vector2 clientPoint) => clientPoint;

        public System.Numerics.Vector2 ScreenToClient(System.Numerics.Vector2 screenPoint) => screenPoint;

        public void SetEnabled(bool enabled) { }

        public void SetOwner(IPlatformWindow owner) { }

        public void RequestClose() { }

        public void Minimize() { }

        public void ToggleMaximize() { }

        public void SetDarkTitleBar(bool dark) { }

        public bool HearsAnnouncements => false;

        public void Announce(string message, AnnouncePriority priority) { }

        public void Dispose() { }
    }

    private sealed class NoPointer : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
