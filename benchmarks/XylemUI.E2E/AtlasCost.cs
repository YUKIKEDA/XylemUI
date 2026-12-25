using System.Diagnostics;
using Todo;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The glyph atlases of several windows (row MW1, design §6.0.1, "グリフアトラス"; docs/benchmarks/mw1-atlas.md): N copies of the todo
// sample's window, 420 x 360 at 150 %, each with a tree, an atlas, and an offscreen renderer of its own on one hardware device, as N
// windows of one app have. No window opens. `atlas-windows N [frames]` reports, from before the first window to after the last, the
// private bytes and the video memory, and the atlases' pages; then every window's line of text changes to 20 kanji not drawn before
// in each frame, a different line in each window, and draw_ms is the time of a window's Draw, which sends them.
internal static unsafe class AtlasCost
{
    private const float Scale = 1.5f;
    private const int Items = 20;
    private const int LineLength = 20;
    private const int Warm = 10;

    // The kanji of the lines, from U+4E00 on: more than the frames' lines take.
    private const int FirstKanji = 0x4E00;
    private const int Kanji = 20_000;

    public static int Run(int count, int frames)
    {
        UiThread.Initialize();
        if (count * frames * LineLength > Kanji)
        {
            throw new ArgumentException($"{count} windows of {frames} frames need more than {Kanji} kanji.", nameof(frames));
        }

        using D3D11DeviceResources shared = D3D11DeviceResources.TryCreateHardware(featureLevel10: false)
            ?? throw new InvalidOperationException("No hardware device.");
        shared.Stated!.Wait();
        using var fonts = new DirectWriteFontProvider();
        using var report = new Report("atlas-windows");
        report.Number("windows", count);
        var windows = new List<TodoWindow>(count);
        try
        {
            // The first window makes what is made once in a process (the fonts, the locale's data): it is opened and closed before
            // the memory is read.
            using (var once = new TodoWindow(shared, fonts, new GlyphAtlas(static () => new DirectWriteGlyphRasterizer())))
            {
                once.Frame();
            }

            shared.Context->Flush();
            (double video, double privateBytes) = TabOverviewCost.Read();
            for (int i = 0; i < count; i++)
            {
                windows.Add(new TodoWindow(shared, fonts, new GlyphAtlas(static () => new DirectWriteGlyphRasterizer())));
                windows[^1].Frame();
            }

            shared.Context->Flush();
            (double videoOpen, double privateOpen) = TabOverviewCost.Read();
            report.Number("video_mb", videoOpen - video);
            report.Number("private_mb", privateOpen - privateBytes);
            report.Number("atlas_pages", windows.Select(w => w.Atlas).Distinct().Sum(Pages));
            report.Number("glyphs_rasterized", windows.Select(w => w.Atlas).Distinct().Sum(a => a.RasterizeCount));

            var draw = new List<double>(count * frames);
            int next = FirstKanji;
            Span<char> line = stackalloc char[LineLength];
            for (int frame = 0; frame < frames; frame++)
            {
                foreach (TodoWindow window in windows)
                {
                    for (int i = 0; i < LineLength; i++)
                    {
                        line[i] = (char)next++;
                    }

                    window.SetLine(line.ToString());
                }

                foreach (TodoWindow window in windows)
                {
                    int uploads = window.Uploads;
                    window.Frame();

                    // A scene checks that it measured what it says it measures: the window's Draw sent its line.
                    if (window.Uploads == uploads)
                    {
                        throw new InvalidOperationException($"A window's Draw in frame {frame} sent no glyph.");
                    }

                    if (frame >= Warm)
                    {
                        draw.Add(window.DrawMilliseconds);
                    }
                }
            }

            report.Series("draw_ms", draw);
            report.Number("region_uploads", windows.Sum(w => w.RegionUploads));
            report.Number("page_uploads", windows.Sum(w => w.Uploads - w.RegionUploads));
            report.Number("evictions", windows.Select(w => w.Atlas).Distinct().Sum(a => a.EvictionCount));
            return 0;
        }
        finally
        {
            foreach (TodoWindow window in windows)
            {
                window.Dispose();
            }
        }
    }

    private static int Pages(GlyphAtlas atlas) =>
        atlas.GetPageCount(GlyphCoverage.Gray) + atlas.GetPageCount(GlyphCoverage.Rgb) + atlas.GetPageCount(GlyphCoverage.Color);

    // One window's tree, atlas, and renderer, with the todo sample over a model of 20 items and a line of text.
    private sealed class TodoWindow : IDisposable
    {
        private readonly UiTree _tree;
        private readonly TimedTarget _target;
        private readonly D3D11Renderer _renderer;
        private readonly WindowFrames _frames;
        private readonly NodeHandle _root;
        private readonly NodeHandle _line;
        private readonly ScopeHandle _scope;

        public TodoWindow(D3D11DeviceResources shared, DirectWriteFontProvider fonts, GlyphAtlas atlas)
        {
            Atlas = atlas;
            _renderer = D3D11Renderer.Create(shared, 0, (int)(420 * Scale), (int)(360 * Scale), composed: false);
            _renderer.TextRendering = _renderer.TextRendering with { Coverage = GlyphCoverage.Rgb };
            _target = new TimedTarget(_renderer);
            _tree = new UiTree(new TextContext(fonts));
            _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, _root, _target, atlas, new NoScheduler(), Color.FromRgb(0xFFFFFF), _renderer.TextRendering);
            var model = new TodoModel();
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    for (int i = 0; i < Items; i++)
                    {
                        _ = model.Add($"Item {i + 1} の用事");
                    }

                    // The Todo sample has a dialog, which reads the primitives' strings of the locale.
                    Func<Element> window = () => TodoApp.Todo(model);
                    _tree.AppendChild(_root, Localization.Provide(Signal.Create(CldrLocales.En), window).Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            _line = _tree.CreateTextNode(
                new LayoutStyle { Position = Position.Absolute },
                new TextStyle(FontRequest.Default, 14, TextLanguage.FromTag("ja"), float.NaN)
            );
            _tree.SetText(_line, "用事");
            _tree.AppendChild(_root, _line);
            _frames.Resize(new Size(420, 360), Scale);
        }

        public GlyphAtlas Atlas { get; }

        public int Uploads => _renderer.AtlasPageUploads + _renderer.AtlasRegionUploads;

        public int RegionUploads => _renderer.AtlasRegionUploads;

        public double DrawMilliseconds => _target.DrawMilliseconds;

        public void SetLine(string text) => _tree.SetText(_line, text);

        public void Frame()
        {
            Invalidation.Invalidate(_tree, _root, ChangeKind.Color);
            _frames.RunFrame();
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            Atlas.Dispose();
            _renderer.Dispose();
        }
    }

    private sealed class TimedTarget(D3D11Renderer renderer) : IRenderTarget
    {
        public double DrawMilliseconds { get; private set; }

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            long start = Stopwatch.GetTimestamp();
            renderer.Draw(lists, clearColor, atlas, images);
            DrawMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        public void Present() => renderer.Present();
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }
}
