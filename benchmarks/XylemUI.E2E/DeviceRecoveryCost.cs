using System.Diagnostics;
using XylemUI.Imaging;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Rendering.D3D11;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of the recovery from a lost device (roadmap row R1, design §5.0.2, "測ること"), offscreen: no window opens. A shared
// device on WARP and on the hardware draws a scene of 1,280 x 800 at 100 %. The loss is the fault hook's (DeviceLossFaults): the
// device is not removed, and no other program's device is touched. The clock of the waits is the scene's, advanced at once.
//
// Scenes: "rows" (40 rows of a text and 23 boxes, 1,001 nodes), "tabs20" (an open tab overview of 20 tabs, whose pictures are
// drawn, each tab selected once before), and "images" (60 images of 64 x 48 from the JPEG file given, each decoded to a width of
// its own, so that each is a decode of its own).
//
// 1. For 11 recoveries of each: the time to make the device and its shared objects, to make each renderer's own again, the host's
//    part (the window's TargetRecreated: the images to decode again, the pictures dropped, the roots marked), and the frames from
//    the return until nothing is pending (the atlas's pages and the images sent again, the pictures drawn again), with the number
//    of frames, of decodes, and of pictures drawn.
// 2. The private memory and the image textures after the first recovery and after 20 more.
// 3. The bytes of the shaders' bytecode the process keeps, so that a recovery compiles nothing.
internal static class DeviceRecoveryCost
{
    private const int Recoveries = 11;
    private const int More = 20;

    public static int Run(string imagePath)
    {
        UiThread.Initialize();
        using var report = new Report("device-recovery");
        foreach (bool warp in (bool[])[true, false])
        {
            foreach (string kind in (string[])["rows", "tabs20", "images"])
            {
                using var scene = new Scene(warp, kind, imagePath);
                string name = $"{(warp ? "warp" : "hardware")}_{kind}";
                report.Text(name + "_adapter", scene.OnWarp ? "warp" : "hardware");
                var device = new List<double>();
                var renderers = new List<double>();
                var host = new List<double>();
                var frames = new List<double>();
                var total = new List<double>();
                int frameCount = 0;
                int decodes = 0;
                int pictures = 0;
                for (int i = 0; i < Recoveries; i++)
                {
                    Recovery r = scene.Recover();
                    device.Add(r.Device);
                    renderers.Add(r.Renderers);
                    host.Add(r.Host);
                    frames.Add(r.Frames);
                    total.Add(r.Device + r.Renderers + r.Host + r.Frames);
                    (frameCount, decodes, pictures) = (r.FrameCount, r.Decodes, r.Pictures);
                }

                report.Series(name + "_device_ms", device);
                report.Series(name + "_renderers_ms", renderers);
                report.Series(name + "_host_ms", host);
                report.Series(name + "_frames_ms", frames);
                report.Series(name + "_total_ms", total);
                report.Number(name + "_frames", frameCount);
                report.Number(name + "_decodes", decodes);
                report.Number(name + "_pictures", pictures);

                double first = PrivateMegabytes();
                int textures = scene.Textures;
                for (int i = 0; i < More; i++)
                {
                    _ = scene.Recover();
                }

                report.Number(name + "_private_mb_after_11", first);
                report.Number(name + "_private_mb_after_31", PrivateMegabytes());
                report.Number(name + "_image_textures_after_11", textures);
                report.Number(name + "_image_textures_after_31", scene.Textures);
            }
        }

        report.Number("shader_bytecode_bytes", ShaderCompiler.CompiledBytes);
        return 0;
    }

    private static double PrivateMegabytes()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        using var self = Process.GetCurrentProcess();
        return self.PrivateMemorySize64 / 1048576.0;
    }

    private readonly record struct Recovery(double Device, double Renderers, double Host, double Frames, int FrameCount, int Decodes, int Pictures);

    private sealed class Scene : IDisposable
    {
        private static readonly Color[] Fills = [Color.FromRgb(0x3366CC), Color.FromRgb(0xCC6633), Color.FromRgb(0x33AA66), Color.FromRgb(0x999999)];

        private readonly ManualTime _time = new();
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly D3D11SharedDevice _device;
        private readonly D3D11Renderer _renderer;
        private readonly Captures _target;
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly HeldFrames _held = new();
        private readonly string _imagePath;
        private readonly Signal<int> _selected = Signal.Create(0);
        private long _hostStart;
        private long _hostEnd;

        public Scene(bool warp, string kind, string imagePath)
        {
            _imagePath = imagePath;
            _device = new D3D11SharedDevice(warp, _time)
            {
                RendererLost = _ => _frames!.TargetLost(),
                RendererRecreated = _ =>
                {
                    _hostStart = Stopwatch.GetTimestamp();
                    _frames!.TargetRecreated();
                    _hostEnd = Stopwatch.GetTimestamp();
                },
            };
            _renderer = _device.CreateRenderer(0, 1280, 800, composed: false);
            _target = new Captures(_renderer);
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, _target, _atlas, _held, Color.FromRgb(0xFFFFFF));
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element made = Localization.Provide(Signal.Create(CldrLocales.En), () => Content(kind));
                    _tree.AppendChild(root, made.Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            _frames.Resize(new Size(1280, 800), 1);
            Settle();

            // Each tab is selected once, so that its content is made and the overview has its picture to draw again.
            if (kind == "tabs20")
            {
                for (int k = 1; k <= 20; k++)
                {
                    _selected.Set(k % 20);
                    Settle();
                }
            }
        }

        public bool OnWarp => _device.Resources!.IsWarp;

        public int Textures => _renderer.ImageTextureCount;

        public Recovery Recover()
        {
            int decodes = _tree.CachedImages.Decodes;

            // Each loss more than 10 s after the one before: a run of losses within 10 s would end the recovery on WARP and leave
            // the hardware for WARP (design §5.0.2, "喪失が続く時").
            _time.Advance(TimeSpan.FromSeconds(11));
            DeviceLossFaults.RingLossEvent(_device);
            _device.LossEventSignaled();
            if (!_renderer.IsLost)
            {
                throw new InvalidOperationException("The fault hook did not lose the device.");
            }

            _device.TimingStart = 0;
            _time.Advance(D3D11SharedDevice.FirstWait);
            if (_renderer.IsLost)
            {
                throw new InvalidOperationException("The device was not made again.");
            }

            double device = Ms(_device.TimingStart, _device.TimingMade);
            double renderers = Ms(_device.TimingMade, _device.TimingRebuilt);
            double host = Ms(_hostStart, _hostEnd);
            _target.Captured = 0;
            long start = Stopwatch.GetTimestamp();
            int frames = Settle();
            double frameMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            return new Recovery(device, renderers, host, frameMs, frames, _tree.CachedImages.Decodes - decodes, _target.Captured);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _renderer.Dispose();
            _device.Dispose();
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private static double Ms(long from, long to) => Stopwatch.GetElapsedTime(from, to).TotalMilliseconds;

        // Runs frames until none is wanted: the decodes run inline, as no context is set.
        private int Settle()
        {
            int frames = 0;
            bool again = true;
            while (again && frames < 100)
            {
                _held.Requested = false;
                _frames.RunFrame();
                frames++;
                again = _held.Requested;
            }

            return frames;
        }

        private Element Content(string kind) =>
            kind switch
            {
                "rows" => Column([.. Enumerable.Range(0, 40).Select(row => RowOf(0, row))]),
                "tabs20" => Overview(_selected),
                _ => Column([
                    .. Enumerable
                        .Range(0, 6)
                        .Select(r =>
                            Row([
                                .. Enumerable
                                    .Range(0, 10)
                                    .Select(c =>
                                        Image(ImageSource.FromFile(_imagePath), new ImageOptions { DecodeWidth = 40 + (r * 10) + c })
                                            .Width(64)
                                            .Height(48)
                                    ),
                            ])
                        ),
                ]),
            };

        private static Element Overview(Signal<int> selected)
        {
            Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 20)]);
            Signal<bool> open = Signal.Create(true);
            return TabOverview(
                items,
                static k => k,
                selected,
                open,
                static k => $"Tab {k}",
                static look => Column(look.Thumbnail, Elements.Text(() => $"Tab {look.Item.Get()}")),
                Column(
                        Tabs(
                            items,
                            static k => k,
                            selected,
                            static _ => Box().Width(20).Height(20),
                            static item => Column([.. Enumerable.Range(0, 40).Select(row => RowOf(item.Get(), row))]).Height(740)
                        )
                    )
                    .Height(800)
            );
        }

        private static Element RowOf(int k, int row)
        {
            var children = new Element[24];
            children[0] = Elements.Text($"Tab {k}, row {row}: a line of text").Width(300);
            for (int i = 1; i < children.Length; i++)
            {
                Element box = Box().Width(30).Height(16).Background(Fills[i % Fills.Length]);
                children[i] = i % 4 == 0 ? box.CornerRadius(4) : box;
            }

            return Row(children);
        }
    }

    // Passes the draws on, and counts the pictures drawn into images.
    private sealed class Captures(D3D11Renderer renderer) : IRenderTarget
    {
        private readonly IRenderTarget _inner = renderer;

        public int Captured { get; set; }

        void IRenderTarget.Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) =>
            _inner.Draw(lists, clearColor, atlas, images);

        void IRenderTarget.CaptureInto(DisplayList list, ImageHandle image, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            Captured++;
            _inner.CaptureInto(list, image, clearColor, atlas, images);
        }

        void IRenderTarget.Present() => _inner.Present();
    }

    // Runs no frame: the scene runs them, while one was asked for.
    private sealed class HeldFrames : IFrameScheduler
    {
        public bool Requested { get; set; }

        public void RequestFrame(Action callback) => Requested = true;

        public void CancelFrame() { }
    }

    // A clock the scene advances: a timer rings inline when its time comes.
    private sealed class ManualTime : TimeProvider
    {
        private readonly List<Timer> _timers = [];
        private long _now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Timer(this, callback, state);
            _ = timer.Change(dueTime, period);
            return timer;
        }

        public void Advance(TimeSpan by)
        {
            long end = _now + by.Ticks;
            while (true)
            {
                Timer? next = null;
                foreach (Timer timer in _timers)
                {
                    if (timer.Due <= end && (next is null || timer.Due < next.Due))
                    {
                        next = timer;
                    }
                }

                if (next is null)
                {
                    break;
                }

                _now = Math.Max(_now, next.Due);
                _ = _timers.Remove(next);
                next.Ring();
            }

            _now = end;
        }

        private sealed class Timer(ManualTime time, TimerCallback callback, object? state) : ITimer
        {
            public long Due { get; private set; }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                _ = time._timers.Remove(this);
                if (dueTime != Timeout.InfiniteTimeSpan)
                {
                    Due = time._now + dueTime.Ticks;
                    time._timers.Add(this);
                }

                return true;
            }

            public void Ring() => callback(state);

            public void Dispose() => _ = time._timers.Remove(this);

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
