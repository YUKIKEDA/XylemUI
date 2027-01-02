using System.Diagnostics;
using Todo;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The glyph atlas of several windows (row MW1, design §6.0.1, "グリフアトラス"; docs/benchmarks/mw1-atlas.md): N copies of the todo
// sample's window, 420 x 360 at 150 %, each with a tree and an offscreen renderer of its own on one hardware device, and one atlas for
// them all, as N windows of one app have. No window opens. `atlas-windows N [frames]` reports, from before the first window to after
// the last, the private bytes and the video memory, and the atlas's pages; then every window's line of text changes to 20 kanji not
// drawn before in each frame, a different line in each window, and draw_ms is the time of a window's Draw, which sends them.
//
// `atlas-rest [rounds]` measures a window at rest after another one evicted its glyphs: in each round the second window's line takes
// new kanji until the atlas has lost the first window's plots. The second one shows nothing but its line: a glyph
// it drew in every frame would keep its plot, and the first one's glyphs beside it, in the atlas. Its size changes with the round, so
// that no kanji of the round before is asked for again, which would keep a plot too. kept_ms is a whole frame of the first window
// with its glyphs in the atlas, evicted_ms the one after they went.
internal static unsafe class AtlasCost
{
    private const float Scale = 1.5f;
    private const int Items = 20;
    private const int LineLength = 20;
    private const int Warm = 10;

    // The glyphs of a line that fills the atlas (atlas-rest): fewer than a kind's limit holds.
    private const int RestLine = 200;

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

        using D3D11DeviceResources shared = Hardware();
        using var fonts = new DirectWriteFontProvider();
        using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
        using var report = new Report("atlas-windows");
        report.Number("windows", count);
        var windows = new List<TodoWindow>(count);
        try
        {
            // The first window makes what is made once in a process (the fonts, the locale's data): it is opened and closed before
            // the memory is read. Its atlas is its own, so that the windows measured start with an empty one.
            using (var once = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer()))
            using (var window = new TodoWindow(shared, fonts, once))
            {
                window.Frame();
            }

            shared.Context->Flush();
            (double video, double privateBytes) = TabOverviewCost.Read();
            for (int i = 0; i < count; i++)
            {
                windows.Add(new TodoWindow(shared, fonts, atlas));
                windows[^1].Frame();
            }

            shared.Context->Flush();
            (double videoOpen, double privateOpen) = TabOverviewCost.Read();
            report.Number("video_mb", videoOpen - video);
            report.Number("private_mb", privateOpen - privateBytes);
            report.Number("atlas_pages", Pages(atlas));
            report.Number("glyphs_rasterized", atlas.RasterizeCount);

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
            report.Number("region_uploads", windows[0].RegionUploads);
            report.Number("page_uploads", windows[0].Uploads - windows[0].RegionUploads);
            report.Number("evictions", atlas.EvictionCount);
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

    public static int Rest(int rounds)
    {
        UiThread.Initialize();
        using D3D11DeviceResources shared = Hardware();
        using var fonts = new DirectWriteFontProvider();
        using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
        using var report = new Report("atlas-rest");
        using var rest = new TodoWindow(shared, fonts, atlas);
        using var busy = new TodoWindow(shared, fonts, atlas, todo: false);
        var kept = new List<double>(rounds);
        var evicted = new List<double>(rounds);
        int next = 0;
        int fewest = int.MaxValue;
        int most = 0;
        for (int round = 0; round < rounds; round++)
        {
            next = 0;
            busy.SetLineSize(14 + (round % 2));
            for (int warm = 0; warm < Warm; warm++)
            {
                rest.Frame();
            }

            kept.Add(Timed(rest));

            // The plots used longest ago go first, so that twice as many evictions as the atlas has plots take those of the first window
            // too, wherever its glyphs found room. The first round fills an empty atlas before it evicts one, and needs half of them.
            int start = atlas.EvictionCount;
            int plots = Plots(atlas) * (round == 0 ? 1 : 2);
            while (atlas.EvictionCount - start < plots)
            {
                NextLine();
            }

            int before = atlas.RasterizeCount;
            evicted.Add(Timed(rest));
            int again = atlas.RasterizeCount - before;
            (fewest, most) = (Math.Min(fewest, again), Math.Max(most, again));
            if (again == 0)
            {
                throw new InvalidOperationException($"The window at rest rasterized no glyph in round {round}.");
            }
        }

        report.Number("glyphs_again_min", fewest);
        report.Number("glyphs_again_max", most);
        report.Series("kept_ms", kept);
        report.Series("evicted_ms", evicted);
        return 0;

        void NextLine()
        {
            Span<char> line = stackalloc char[RestLine];
            for (int i = 0; i < line.Length; i++)
            {
                line[i] = (char)(FirstKanji + next++);
            }

            if (next > Kanji)
            {
                throw new InvalidOperationException($"A round needs more than {Kanji} kanji.");
            }

            busy.SetLine(line.ToString());
            busy.Frame();
        }
    }

    private static double Timed(TodoWindow window)
    {
        long start = Stopwatch.GetTimestamp();
        window.Frame();
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    // The plots of the ClearType pages kept in steady state, which every glyph of the scene is on.
    private static int Plots(GlyphAtlas atlas)
    {
        int side = atlas.GetPageSize(GlyphCoverage.Rgb) / atlas.PlotSize;
        return atlas.GetMaxPages(GlyphCoverage.Rgb) * side * side;
    }

    private static D3D11DeviceResources Hardware() =>
        D3D11DeviceResources.TryCreateHardware(featureLevel10: false) ?? throw new InvalidOperationException("No hardware device.");

    private static int Pages(GlyphAtlas atlas) =>
        atlas.GetPageCount(GlyphCoverage.Gray) + atlas.GetPageCount(GlyphCoverage.Rgb) + atlas.GetPageCount(GlyphCoverage.Color);

    // One window's tree and renderer, with the todo sample over a model of 20 items, or without it, and a line of text.
    private sealed class TodoWindow : IDisposable
    {
        private readonly UiTree _tree;
        private readonly TimedTarget _target;
        private readonly D3D11Renderer _renderer;
        private readonly WindowFrames _frames;
        private readonly NodeHandle _root;
        private readonly NodeHandle _line;
        private readonly ScopeHandle _scope;

        public TodoWindow(D3D11DeviceResources shared, DirectWriteFontProvider fonts, GlyphAtlas atlas, bool todo = true)
        {
            _renderer = D3D11Renderer.Create(shared, 0, (int)(420 * Scale), (int)(360 * Scale), composed: false);
            _renderer.TextRendering = _renderer.TextRendering with { Coverage = GlyphCoverage.Rgb };
            _target = new TimedTarget(_renderer);
            _tree = new UiTree(new TextContext(fonts));
            _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, _root, _target, atlas, new NoScheduler(), Color.FromRgb(0xFFFFFF), _renderer.TextRendering);
            var model = new TodoModel();
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    if (!todo)
                    {
                        return;
                    }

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
                UiWindow.Current = null;
            }

            _line = _tree.CreateTextNode(new LayoutStyle { Position = Position.Absolute }, LineStyle(14));
            _tree.SetText(_line, "用事");
            _tree.AppendChild(_root, _line);
            _frames.Resize(new Size(420, 360), Scale);
        }

        public int Uploads => _renderer.AtlasPageUploads + _renderer.AtlasRegionUploads;

        public int RegionUploads => _renderer.AtlasRegionUploads;

        public double DrawMilliseconds => _target.DrawMilliseconds;

        public void SetLine(string text) => _tree.SetText(_line, text);

        public void SetLineSize(float size) => _tree.SetTextStyle(_line, LineStyle(size));

        public void Frame()
        {
            Invalidation.Invalidate(_tree, _root, ChangeKind.Color);
            _frames.RunFrame();
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _renderer.Dispose();
        }

        private static TextStyle LineStyle(float size) => new(FontRequest.Default, size, TextLanguage.FromTag("ja"), float.NaN);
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

        public PresentResult Present() => ((IRenderTarget)renderer).Present();
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }
}
