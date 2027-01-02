using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Rendering.D3D11;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of a Fluent tile's rounded clip (row B4's 13a, PR #1569): the corners of a tile clip its content as WinUI's ItemContainer
// does. No window opens: the hardware's device draws into a texture of 1,280 x 800 at 100 %. The tree holds two dark Fluent
// GridViews of 100 tiles, 10 a line, whose lines fit the texture so that every tile is made and drawn, each a picture (a dark box
// with a lighter band under it, as the golden's "Dark" tile), every fifth one selected. In the second grid the scene turns the
// clip of every tile off after it is made (Unclip), so that the two grids differ by the clip alone. One grid shows at a time, and
// they alternate every 60 frames in one process, the first given by --first-unclipped; the two frames after each change are left
// out. Each frame changes the color of a hidden box, so that the window's display list is built again with nothing else to do.
//
// For each form the report gives the build stage (RunFrame up to the renderer's draw: the layout pass that finds nothing, the
// display list, the glyphs), the renderer's draw (instances, upload, the draw calls), the GPU time of the frame (timestamp queries,
// read after a pixel read waits for the GPU), and the bytes of the frames (around the change and RunFrame), the warm frames left
// out. The renderer's layers, refused layers, and draws of the last frame of each form tell whether a clip costs a layer.
internal static class TileClipCost
{
    private const int Tiles = 100;
    private const int Block = 60;
    private const int Blocks = 20;
    private const int Warm = 120;

    public static int Run(bool firstUnclipped)
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("tile-clip");
        using var scene = new GridScene();
        report.Number("tiles", Tiles);
        report.Number("clipped_roots", scene.Clipped);
        report.Number("unclipped_roots", scene.Unclipped);
        report.Text("first", firstUnclipped ? "unclipped" : "clipped");
        var build = new[] { new List<double>(), new List<double>() };
        var draw = new[] { new List<double>(), new List<double>() };
        var gpu = new[] { new List<double>(), new List<double>() };
        long[] bytes = [0, 0];
        int[] counted = [0, 0];
        var layers = new (int Layers, int Refused, int Draws)[2];
        int frame = 0;
        for (int block = 0; block < Blocks; block++)
        {
            int form = (block & 1) ^ (firstUnclipped ? 1 : 0);
            scene.Show(form);
            for (int i = 0; i < Block; i++, frame++)
            {
                FrameCost cost = scene.Frame(frame);
                if (frame < Warm || i < 2)
                {
                    continue;
                }

                build[form].Add(cost.Build);
                draw[form].Add(cost.Draw);
                gpu[form].Add(cost.Gpu);
                bytes[form] += cost.Bytes;
                counted[form]++;
            }

            layers[form] = (scene.Renderer.LayerCount, scene.Renderer.LayersRefused, scene.Renderer.LastDrawCount);
        }

        string[] names = ["clip", "no_clip"];
        for (int form = 0; form < 2; form++)
        {
            report.Series("build_ms_" + names[form], build[form]);
            report.Series("draw_ms_" + names[form], draw[form]);
            report.Series("gpu_ms_" + names[form], gpu[form]);
            report.Number("frames_" + names[form], counted[form]);
            report.Number("frame_bytes_" + names[form], bytes[form]);
            report.Number("layers_" + names[form], layers[form].Layers);
            report.Number("layers_refused_" + names[form], layers[form].Refused);
            report.Number("draws_" + names[form], layers[form].Draws);
        }

        return 0;
    }

    private readonly record struct FrameCost(double Build, double Draw, double Gpu, long Bytes);

    private sealed class GridScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly TimedTarget _target;
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly NodeHandle _hidden;
        private readonly NodeHandle[] _grids = new NodeHandle[2];
        private readonly ScopeHandle _scope;

        public GridScene()
        {
            Renderer = D3D11Renderer.CreateOffscreen(1280, 800, useWarp: false);
            Renderer.StartMeasuringFrames();
            _target = new TimedTarget(Renderer);
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, _target, _atlas, new HeldFrames(), Color.FromRgb(0x202020));
            _hidden = _tree.CreateNode(new LayoutStyle { Hidden = true });
            _tree.AppendChild(root, _hidden);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    for (int form = 0; form < 2; form++)
                    {
                        Element grid = Themed(Grid);
                        _grids[form] = grid.Node;
                        _tree.AppendChild(root, grid.Node);
                    }
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(1280, 800), 1);
            _frames.RunFrame();
            Clipped = Unclip(_grids[0], clip: true);
            Unclipped = Unclip(_grids[1], clip: false);
            if (Clipped != Tiles || Unclipped != Tiles)
            {
                throw new InvalidOperationException($"The grids made {Clipped} and {Unclipped} clipped tiles, not {Tiles} each.");
            }
        }

        public D3D11Renderer Renderer { get; }

        // The tile roots found in each grid: the boxes that clip on both axes and do not scroll.
        public int Clipped { get; }

        public int Unclipped { get; }

        // Shows one grid and hides the other: 0 the clipped one, 1 the one with no clip.
        public void Show(int form)
        {
            for (int i = 0; i < 2; i++)
            {
                _tree.SetStyle(_grids[i], _tree.Nodes.GetRef(_grids[i]).Layout.Style with { Hidden = i != form });
            }
        }

        public FrameCost Frame(int frame)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            _tree.SetBackground(_hidden, new Paint((frame & 1) == 0 ? Color.FromRgb(0x000000) : Color.FromRgb(0xFFFFFF)));
            long start = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (_target.DrawStart < start)
            {
                throw new InvalidOperationException($"Frame {frame} drew nothing.");
            }

            // A pixel read waits for the GPU; then the frame's queries are ready.
            _ = Renderer.ReadPixel(0, 0);
            double gpu = 0;
            while (Renderer.TryReadGpuMilliseconds(out double read))
            {
                gpu = read;
            }

            return new FrameCost(
                Stopwatch.GetElapsedTime(start, _target.DrawStart).TotalMilliseconds,
                Stopwatch.GetElapsedTime(_target.DrawStart, _target.DrawEnd).TotalMilliseconds,
                gpu,
                bytes
            );
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            Renderer.Dispose();
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // A grid of 100 tiles, 10 a line, whose 10 lines fill the texture's 800 below a room of 20.
        private static Element Grid()
        {
            const float Extent = 74;
            var items = new int[Tiles];
            var selection = new SelectionModel<int>(SelectionMode.Multiple);
            for (int i = 0; i < Tiles; i++)
            {
                items[i] = i;
                if (i % 5 == 0)
                {
                    selection.Select(i);
                }
            }

            return Fluent
                .GridView(
                    Signal.Create<IReadOnlyList<int>>(items),
                    static i => i,
                    selection,
                    static _ =>
                        Elements.Column(
                            Elements.Box().Height(Extent * 0.7f).Background(new Paint(Color.FromRgb(0x202020))),
                            Elements.Box().Height(Extent * 0.3f).Background(new Paint(Color.FromRgb(0x5A6B7C)))
                        ),
                    new TileLayout
                    {
                        Columns = 10,
                        TileExtent = Extent,
                        MainSpacing = 4,
                        CrossSpacing = 4,
                    }
                )
                .Absolute(0, 20)
                .Width(1280)
                .Height(780);
        }

        // Makes the elements under the dark Fluent theme and the English strings.
        private static Element Themed(Func<Element> body)
        {
            Signal<FluentTheme> theme = Signal.Create(FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null));
            return Localization.Provide(Signal.Create(CldrLocales.En), () => FluentTheme.Current.Provide(theme, body));
        }

        // Counts the tile roots under a node, the boxes that clip on both axes and do not scroll, and with `clip` false turns their
        // clip off.
        private int Unclip(NodeHandle handle, bool clip)
        {
            int found = 0;
            LayoutStyle style = _tree.Nodes.GetRef(handle).Layout.Style;
            if (style.OverflowX == Overflow.Clip && style.OverflowY == Overflow.Clip && !style.IsScrollContainer)
            {
                found++;
                if (!clip)
                {
                    _tree.SetStyle(handle, style with { OverflowX = Overflow.Visible, OverflowY = Overflow.Visible });
                }
            }

            for (NodeHandle child = _tree.Nodes.GetRef(handle).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                found += Unclip(child, clip);
            }

            return found;
        }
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

    private sealed class HeldFrames : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }
}
