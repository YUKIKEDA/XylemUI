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
internal static partial class TextsMarkerCost
{
    private const int Width = 1_860;
    private const int Height = 980;
    private const float Scale = 1.25f;
    private const int Warmup = 10;
    private const int Switches = 200;

    private static readonly SystemAppearance OsDark = new(ColorScheme.Dark, false, Color.FromRgb(0x0078D4), null);

    public static int Run(bool language, string accessibility)
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("texts-marker");
        report.Number("language", language ? 1 : 0);
        report.Text("accessibility", accessibility);
        using var scene = new MarkerScene(language, accessibility);
        report.Number("first_frame_ms", scene.FirstFrameMs);
        var total = new List<double>(Switches);
        var build = new List<double>(Switches);
        var draw = new List<double>(Switches);
        var gpu = new List<double>(Switches);
        long bytes = 0;
        var stages = new List<double[]>(Switches);

        for (int i = 0; i < Warmup + Switches; i++)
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
            bytes += cost.Bytes;
            AddStages(scene, stages);
        }

        report.Series("frame_ms", total);
        report.Series("build_ms", build);
        report.Series("draw_ms", draw);
        report.Series("gpu_ms", gpu);
        report.Number("frame_bytes", (double)bytes / Switches);
        report.Number("draws", scene.Renderer.LastDrawCount);
        ReportStages(report, stages);
        return 0;
    }

    // The stages of the frame just run, from the frame log, and their series in the report: nothing where the log is not in the
    // binary (TextsMarkerCost.Stages.cs).
    static partial void AddStages(MarkerScene scene, List<double[]> stages);

    static partial void ReportStages(Report report, List<double[]> stages);

    private readonly record struct FrameCost(double Total, double Build, double Draw, double Gpu, long Bytes);

    private sealed partial class MarkerScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly TextContext _text;
        private readonly ThemeFollowCost.FlagScheduler _scheduler = new();
        private readonly OffscreenWindow _window;
        private readonly ThemeFollowCost.SceneSettings _settings = new(OsDark);
        private readonly WindowCore _core;
        private readonly Signal<bool> _marked = Signal.Create(false);
        private readonly Signal<bool> _other = Signal.Create(false);

        public MarkerScene(bool language, string accessibility)
        {
            _text = new TextContext(_fonts);
            Renderer = D3D11Renderer.CreateOffscreen((int)(Width * Scale), (int)(Height * Scale), useWarp: false);
            Renderer.StartMeasuringFrames();
            Target = new TimedTarget(Renderer);
            _window = new OffscreenWindow(_scheduler, Target);
            _core = new WindowCore(_text, _settings, null, null, null, null);
            _core.Connect(_window, new GlyphAtlas(static () => new DirectWriteGlyphRasterizer()), Color.FromRgb(0x000000));
            _window.Attach();
            long start = Stopwatch.GetTimestamp();
            _core.Mount(
                () => WidgetApps.TextsTree(language, _marked, _other),
                FluentRoot.Wrap,
                OsDark,
                "texts-marker",
                new Size(Width, Height),
                Scale
            );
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
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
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

            return new FrameCost(
                Stopwatch.GetElapsedTime(start, end).TotalMilliseconds,
                Stopwatch.GetElapsedTime(start, Target.DrawStart).TotalMilliseconds,
                Stopwatch.GetElapsedTime(Target.DrawStart, Target.DrawEnd).TotalMilliseconds,
                gpu,
                bytes
            );
        }

        public void Dispose()
        {
            StopAccessibility();
            _core.Dispose();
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

        void IRenderTarget.Present() => _inner.Present();
    }

    // The window tier of the scene: shown and active, at the scene's size and scale, drawing into the offscreen target.
    private sealed partial class OffscreenWindow(ThemeFollowCost.FlagScheduler scheduler, IRenderTarget target) : IPlatformWindow
    {
        public (int Width, int Height) ClientSize => ((int)(Width * Scale), (int)(Height * Scale));

        public float ScaleFactor => Scale;

        public bool IsShowing => true;

        public bool IsActive => true;

        public string Title => "texts-marker";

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

        public void RequestClose() { }

        public void Minimize() { }

        public void ToggleMaximize() { }

        public void SetDarkTitleBar(bool dark) { }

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
