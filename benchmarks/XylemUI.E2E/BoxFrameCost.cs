using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of a frame of 1,000 boxes, each with a background, a radius, and a hit region (Issue #1189, PR #1722): the draw stage
// (RunFrame up to the renderer's draw), the renderer's draw, the GPU time (timestamp queries, read after a pixel read waits for the
// GPU), and the bytes of the frames. No window opens: the hardware's device draws into a texture of 1,280 x 800 at 100 %.
//
// Four trees, one drawn at a time:
//   plain        the boxes alone
//   clip         each box clips its child, which overflows it, to its rounded padding box
//   transition   each box has a transition of its radius, which is at rest
//   rotated      each box is turned by a transform, so that its quad takes the states' vertex shader
// They alternate every 60 frames in one process; the first 60 frames of each tree and the two frames after each change are left out.
// Each frame changes the color of a hidden box, so that the window's display list is built again with nothing else to do.
internal static class BoxFrameCost
{
    private const int Boxes = 1_000;
    private const int Block = 60;
    private const int Rounds = 16;

    private static readonly string[] Forms = ["plain", "clip", "transition", "rotated"];

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("box-frame");
        report.Number("boxes", Boxes);
        using var scene = new BoxScene();
        var build = new List<double>[Forms.Length];
        var draw = new List<double>[Forms.Length];
        var gpu = new List<double>[Forms.Length];
        long[] bytes = new long[Forms.Length];
        int[] draws = new int[Forms.Length];
        int[] regions = new int[Forms.Length];
        for (int form = 0; form < Forms.Length; form++)
        {
            build[form] = new List<double>(Block * Rounds);
            draw[form] = new List<double>(Block * Rounds);
            gpu[form] = new List<double>(Block * Rounds);
        }

        int frame = 0;
        for (int round = 0; round < Rounds; round++)
        {
            for (int form = 0; form < Forms.Length; form++)
            {
                scene.Show(form);
                for (int i = 0; i < Block; i++, frame++)
                {
                    FrameCost cost = scene.Frame(frame);
                    if (round == 0 || i < 2)
                    {
                        continue;
                    }

                    build[form].Add(cost.Build);
                    draw[form].Add(cost.Draw);
                    gpu[form].Add(cost.Gpu);
                    bytes[form] += cost.Bytes;
                }

                draws[form] = scene.Renderer.LastDrawCount;
                regions[form] = scene.HitRegions;
            }
        }

        for (int form = 0; form < Forms.Length; form++)
        {
            string name = Forms[form];
            report.Series("build_ms_" + name, build[form]);
            report.Series("draw_ms_" + name, draw[form]);
            report.Series("gpu_ms_" + name, gpu[form]);
            report.Number("frame_bytes_" + name, bytes[form]);
            report.Number("draws_" + name, draws[form]);
            report.Number("hit_regions_" + name, regions[form]);
        }

        return 0;
    }

    private readonly record struct FrameCost(double Build, double Draw, double Gpu, long Bytes);

    private sealed class BoxScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly TimedTarget _target;
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly NodeHandle _hidden;
        private readonly NodeHandle[] _forms = new NodeHandle[Forms.Length];
        private readonly ScopeHandle _scope;

        public BoxScene()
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
                    for (int form = 0; form < Forms.Length; form++)
                    {
                        NodeHandle made = Make(Forms[form]).Node;
                        _forms[form] = made;
                        _tree.AppendChild(root, made);
                    }
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(1280, 800), 1);
        }

        public D3D11Renderer Renderer { get; }

        public int HitRegions => _frames.List.HitEntries.Length;

        // Shows one tree and hides the others.
        public void Show(int form)
        {
            for (int i = 0; i < _forms.Length; i++)
            {
                _tree.SetStyle(_forms[i], _tree.Nodes.GetRef(_forms[i]).Layout.Style with { Hidden = i != form });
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

        // 1,000 boxes of 24 x 24, 40 a line, 32 apart.
        private static Element Make(string form)
        {
            var boxes = new Element[Boxes];
            for (int i = 0; i < Boxes; i++)
            {
                Element box =
                    form == "clip" ? Box(Box().Width(30).Height(30).Background(Fill(0x5A6B7C))).Overflow(Overflow.Clip, Overflow.Clip) : Box();
                box = box.Absolute((i % 40) * 32, (i / 40) * 32)
                    .Width(24)
                    .Height(24)
                    .Background(Fill(0x33AA66))
                    .CornerRadius(4)
                    .OnClick(static () => { });
                boxes[i] = form switch
                {
                    "transition" => box.Transition(NodeProperties.CornerRadius, TimeSpan.FromMilliseconds(100)),
                    "rotated" => box.Transform(Matrix3x2.CreateRotation(0.1f)),
                    _ => box,
                };
            }

            return Column(boxes).Absolute(0, 0).Width(1280).Height(800);
        }

        private static Paint Fill(uint color) => new(Color.FromRgb(color));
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
