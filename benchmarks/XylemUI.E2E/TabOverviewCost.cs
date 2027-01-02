using System.Diagnostics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Rendering.D3D11;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a tab overview (row B5, design §13.1, "The navigation group", "What to measure" 11), on the hardware's device, which
// draws into a texture of the window's size: no window opens. The window is 1,280 x 800 logical pixels, at 100, 150, and 200 %, with
// 20 and with 50 tabs, each selected once before. Each content is a column of 40 rows of a text and 23 boxes, five of them
// rounded: 1,001 nodes. A card is the picture and the title, with a color of its own while it has the focus.
//
// 1. Each frame from the opening until every picture is drawn: its time, the number of pictures drawn into images, the time of the
//    pictures and its parts (the layout of what was shown and hidden, the list and the glyphs, the renderer's draw into the image),
//    and the GPU time of the whole frame. The time of the pictures is checked against 4 ms and the longest single picture.
// 2. The overview's frame after that, in which the focus moves from one card to the next: its time, the time of the one picture
//    drawn in it, its GPU time, and its bytes over 1,000 frames. The selected tab is drawn again in it, as in every frame that draws.
// 3. The frame in which the selected content changes a color: the same figures.
// 4. The frames from a resize of the window to 1,200 x 800 until every picture is drawn again.
// 5. The video memory and the private memory before the opening, with every picture drawn, and after the closing, on the third
//    opening, once the pools that stay are made, and after 40 openings more. The
//    driver keeps the memory of released textures for a time of its own, so the memory is recorded and only the textures are
//    checked: none is left after a closing.
internal static class TabOverviewCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("tab-overview");
        foreach (int tabs in (int[])[20, 50])
        {
            foreach (float scale in (float[])[1, 1.5f, 2])
            {
                using var scene = new OverviewScene(tabs, scale);
                string name = $"tabs{tabs}_{(int)(scale * 100)}";
                scene.MakeAll();

                // The first opening makes what stays: the lists, the pools, the glyphs at the pictures' scale.
                Opening(report, name + "_first_open", scene, tabs, scene.Open);
                scene.Close();
                Opening(report, name + "_open", scene, tabs, scene.Open);
                Steady(report, name + "_focus", scene, scene.MoveFocus);
                Steady(report, name + "_live", scene, scene.ChangeContent);
                Opening(report, name + "_resize", scene, tabs, scene.Resize);
                scene.Close();
                Memory(report, name, scene, tabs);
            }
        }

        return 0;
    }

    private static void Opening(Report report, string name, OverviewScene scene, int tabs, Action start)
    {
        List<FrameCost> frames = scene.UntilDrawn(start, tabs);
        report.Number(name + "_frames", frames.Count);
        report.Number(name + "_pictures", frames.Sum(static f => f.Pictures));
        report.Series(name + "_frame_ms", [.. frames.Select(static f => f.Total)]);
        report.Series(name + "_stage_ms", [.. frames.Select(static f => f.Stage)]);
        report.Series(name + "_gpu_ms", [.. frames.Select(static f => f.Gpu)]);
        double pictures = frames.Sum(static f => f.Pictures);
        report.Number(name + "_layout_ms_per_picture", frames.Sum(static f => f.Layout) / pictures);
        report.Number(name + "_list_ms_per_picture", frames.Sum(static f => f.List) / pictures);
        report.Number(name + "_draw_ms_per_picture", frames.Sum(static f => f.Draw) / pictures);
        report.Number(name + "_longest_picture_ms", frames.Max(static f => f.Longest));

        // The rule of question G: a frame's pictures take no more than 4 ms and the last of them.
        report.Series(name + "_pictures_ms", [.. frames.Select(static f => f.Layout + f.List + f.Draw)]);
        report.Number(name + "_over_ms", frames.Max(static f => f.Layout + f.List + f.Draw - f.Longest - 4));
    }

    private static void Steady(Report report, string name, OverviewScene scene, Action step)
    {
        for (int i = 0; i < 100; i++)
        {
            step();
            scene.Frame();
        }

        var times = new List<double>();
        var pictures = new List<double>();
        var gpu = new List<double>();
        for (int i = 0; i < Samples; i++)
        {
            step();
            FrameCost frame = scene.Measure();
            if (frame.Pictures != 1)
            {
                throw new InvalidOperationException($"{name}: a frame drew {frame.Pictures} pictures, not the selected tab's alone.");
            }

            times.Add(frame.Total);
            pictures.Add(frame.Layout + frame.List + frame.Draw);
            gpu.Add(frame.Gpu);
        }

        report.Series(name + "_frame_ms", times);
        report.Series(name + "_picture_ms", pictures);
        report.Series(name + "_gpu_ms", gpu);
        long bytes = 0;
        for (int i = 0; i < Frames; i++)
        {
            long before = GC.GetTotalAllocatedBytes(precise: true);
            step();
            scene.Frame();
            bytes += GC.GetTotalAllocatedBytes(precise: true) - before;
        }

        report.Number(name + "_bytes_per_frame", (double)bytes / Frames);
    }

    private static void Memory(Report report, string name, OverviewScene scene, int tabs)
    {
        scene.Settle();
        (double Video, double Private) before = Read();
        _ = scene.UntilDrawn(scene.Open, tabs);
        scene.Settle();
        (double Video, double Private) open = Read();
        int textures = scene.Textures;
        scene.Close();
        scene.Settle();
        (double Video, double Private) after = Read();
        int left = scene.Textures;
        for (int i = 0; i < 40; i++)
        {
            _ = scene.UntilDrawn(scene.Open, tabs);
            scene.Close();
            scene.Settle();
        }

        (double Video, double Private) repeated = Read();
        report.Number(name + "_textures_open", textures);
        report.Number(name + "_textures_closed", left);
        report.Number(name + "_video_open_mb", open.Video - before.Video);
        report.Number(name + "_video_closed_mb", after.Video - before.Video);
        report.Number(name + "_video_closed_40_mb", repeated.Video - before.Video);
        report.Number(name + "_private_open_mb", open.Private - before.Private);
        report.Number(name + "_private_closed_mb", after.Private - before.Private);
        report.Number(name + "_private_closed_40_mb", repeated.Private - before.Private);
    }

    // The process's video memory on the first adapter, the local segment, and its private memory, in MB.
    internal static unsafe (double Video, double Private) Read()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        IDXGIFactory1* factory = null;
        IDXGIAdapter1* adapter = null;
        IDXGIAdapter3* memory = null;
        try
        {
            Check(DirectX.CreateDXGIFactory1(TerraFX.Interop.Windows.Windows.__uuidof<IDXGIFactory1>(), (void**)&factory));
            Check(factory->EnumAdapters1(0, &adapter));
            Check(adapter->QueryInterface(TerraFX.Interop.Windows.Windows.__uuidof<IDXGIAdapter3>(), (void**)&memory));
            DXGI_QUERY_VIDEO_MEMORY_INFO info;
            Check(memory->QueryVideoMemoryInfo(0, DXGI_MEMORY_SEGMENT_GROUP.DXGI_MEMORY_SEGMENT_GROUP_LOCAL, &info));
            using var self = Process.GetCurrentProcess();
            return (info.CurrentUsage / 1048576.0, self.PrivateMemorySize64 / 1048576.0);
        }
        finally
        {
            if (memory is not null)
            {
                _ = memory->Release();
            }

            if (adapter is not null)
            {
                _ = adapter->Release();
            }

            if (factory is not null)
            {
                _ = factory->Release();
            }
        }

        static void Check(HRESULT result)
        {
            if (result < 0)
            {
                throw new InvalidOperationException($"DXGI failed: 0x{(int)result:X8}");
            }
        }
    }

    // One frame: its time, the time of the pictures and of its parts, and the GPU's, in ms.
    private readonly record struct FrameCost(
        double Total,
        double Stage,
        double Layout,
        double List,
        double Draw,
        double Longest,
        double Gpu,
        int Pictures
    );

    private sealed class OverviewScene : IDisposable
    {
        private static readonly Color[] Fills = [Color.FromRgb(0x3366CC), Color.FromRgb(0xCC6633), Color.FromRgb(0x33AA66), Color.FromRgb(0x999999)];

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly HeldFrames _scheduler = new();
        private readonly D3D11Renderer _renderer;
        private readonly CaptureTimes _target;
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly StageTimes _stage;
        private readonly Signal<int> _selected = Signal.Create(0);
        private readonly Signal<bool> _isOpen = Signal.Create(false);
        private readonly Signal<IReadOnlyList<int>> _items;
        private readonly Dictionary<int, NodeHandle> _contents = [];
        private readonly float _scale;
        private int _steps;
        private int _width = 1280;

        public OverviewScene(int tabs, float scale)
        {
            _scale = scale;
            _items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, tabs)]);
            _renderer = D3D11Renderer.CreateOffscreen((int)(1280 * scale), (int)(800 * scale), useWarp: false);
            _renderer.StartMeasuringFrames();
            _target = new CaptureTimes(_renderer);
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, _target, _atlas, _scheduler, Color.FromRgb(0xFFFFFF));
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            _stage = new StageTimes(_tree, _target);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element made = Localization.Provide(Signal.Create(CldrLocales.En), () => Overview().Height(800));
                    _tree.AppendChild(root, made.Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(1280, 800), scale);
            Frame();
        }

        private Element Overview() =>
            TabOverview(
                _items,
                static k => k,
                _selected,
                _isOpen,
                static k => $"Tab {k}",
                Card,
                Column(Tabs(_items, static k => k, _selected, static _ => Box().Width(20).Height(20), Content)).Height(800)
            );

        private Element Card(TabCardLook<int> look)
        {
            IReadOnlySignal<int> item = look.Item;
            return Column(look.Thumbnail, Elements.Text(() => $"Tab {item.Get()}")).Focused(new PaintStyle { Background = Color.FromRgb(0xCCE4F7) });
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

        private Element Content(IReadOnlySignal<int> item)
        {
            int k = item.Get();
            Element content = Column([.. Enumerable.Range(0, 40).Select(row => RowOf(k, row))]);
            _contents[k] = content.Node;
            CaptureTimes target = _target;
            return content.Height(740).Background(Color.FromRgb(0xF0F0F0)).Draw((_, _) => target.NoteList());
        }

        public int Textures => _renderer.ImageTextureCount;

        public void MakeAll()
        {
            int count = _items.Peek().Count;
            for (int k = 1; k <= count; k++)
            {
                _selected.Set(k % count);
                Frame();
            }

            if (_contents.Count != count)
            {
                throw new InvalidOperationException("Not every content was made.");
            }
        }

        public void Open() => _isOpen.Set(true);

        public void Close()
        {
            _isOpen.Set(false);
            Frame();
            Frame();
            if (_renderer.ImageTextureCount != 0)
            {
                throw new InvalidOperationException("The closing left a picture's texture.");
            }
        }

        public void Resize()
        {
            // Within the texture the frames are drawn into, whose size stays: the pictures are what is timed. A resize runs a frame at
            // once, which is the first of the ones timed.
            _width = _width == 1280 ? 1200 : 1280;
            _frames.Resize(new Size(_width, 800), _scale);
        }

        // The focus goes from the first card to the second and back.
        public void MoveFocus()
        {
            NodeHandle before = _tree.MainWindow.Focus.Focused;
            Key key = _steps++ % 2 == 0 ? Key.Right : Key.Left;
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            if (_tree.MainWindow.Focus.Focused == before)
            {
                throw new InvalidOperationException("The focus did not move.");
            }
        }

        public void ChangeContent() =>
            _tree.SetBackground(_contents[_selected.Peek()], new Paint(Color.FromRgb(_steps++ % 2 == 0 ? 0xF0F0F0u : 0xE0E0E0u)));

        public void Frame() => _frames.RunFrame();

        // Runs frames until every picture was drawn since the start, and returns the ones that drew one.
        public List<FrameCost> UntilDrawn(Action start, int tabs)
        {
            var costs = new List<FrameCost>();
            _target.Images.Clear();
            FrameCost first = Measure(start);
            if (first.Pictures > 0)
            {
                costs.Add(first);
            }

            for (int i = 0; _target.Images.Count < tabs; i++)
            {
                if (i == 1_000)
                {
                    // A part that threw is an error node: the first exception says more than the count.
                    _ = SceneErrors.Finish(0);
                    throw new InvalidOperationException($"{_target.Images.Count} of {tabs} pictures were drawn.");
                }

                FrameCost cost = Measure();
                if (cost.Pictures > 0)
                {
                    costs.Add(cost);
                }
            }

            return costs;
        }

        public FrameCost Measure(Action? start = null)
        {
            _target.Clear();
            _stage.Clear();
            long from = Stopwatch.GetTimestamp();
            start?.Invoke();
            _stage.Arrange();
            if (_target.Draws == 0)
            {
                // A resize ran its frame already.
                _frames.RunFrame();
            }

            double total = Stopwatch.GetElapsedTime(from).TotalMilliseconds;
            double gpu = 0;
            if (_target.Draws > 0)
            {
                // A pixel read waits for the GPU; then the frame's queries are ready.
                Settle();
                while (_renderer.TryReadGpuMilliseconds(out double read))
                {
                    gpu = read;
                }
            }

            double stage = _stage.Milliseconds;
            return new FrameCost(total, stage, _target.Layout, _target.List, _target.Draw, _target.Longest, gpu, _target.Captures);
        }

        public void Settle() => _ = _renderer.ReadPixel(0, 0);

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _renderer.Dispose();
            _atlas.Dispose();
            _fonts.Dispose();
        }
    }

    // Times the stage of the pictures: two entries of the tree's list, one before the overview's and one after, put in place once the
    // overview is open.
    private sealed class StageTimes
    {
        private readonly UiTree _tree;
        private readonly Mark _first;
        private readonly Mark _last;
        private readonly CaptureTimes _target;
        private long _start;

        public StageTimes(UiTree tree, CaptureTimes target)
        {
            (_tree, _target) = (tree, target);
            _first = new Mark(Start);
            _last = new Mark(End);
        }

        public double Milliseconds { get; private set; }

        public void Clear() => Milliseconds = 0;

        public void Arrange()
        {
            _ = _tree.MainWindow.Pictures.Remove(_first);
            _ = _tree.MainWindow.Pictures.Remove(_last);
            if (_tree.MainWindow.Pictures.Count > 0)
            {
                _tree.MainWindow.Pictures.Insert(0, _first);
                _tree.MainWindow.Pictures.Add(_last);
            }
        }

        private void Start()
        {
            _start = Stopwatch.GetTimestamp();
            _target.Previous = _start;
        }

        private void End() => Milliseconds += Stopwatch.GetElapsedTime(_start).TotalMilliseconds;

        private sealed class Mark(Action pass) : ISubtreePictures
        {
            public void DrawDue(WindowFrames frames) => pass();

            public void DrawLive(WindowFrames frames) => pass();

            // The scene loses no device.
            public void PicturesLost() { }
        }
    }

    // Passes the draws and the captures on to the renderer, and times each picture: the layout from the picture before to the
    // content's first draw function, the list from there to the capture, and the capture.
    private sealed class CaptureTimes(D3D11Renderer renderer) : IRenderTarget
    {
        private readonly IRenderTarget _inner = renderer;
        private long _list;

        public long Previous { get; set; }

        public double Layout { get; private set; }

        public double List { get; private set; }

        public double Draw { get; private set; }

        public double Longest { get; private set; }

        public int Captures { get; private set; }

        public int Draws { get; private set; }

        public HashSet<ImageHandle> Images { get; } = [];

        public void Clear() => (Layout, List, Draw, Longest, Captures, Draws) = (0, 0, 0, 0, 0, 0);

        public void NoteList() => _list = Stopwatch.GetTimestamp();

        void IRenderTarget.Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            Draws++;
            _inner.Draw(lists, clearColor, atlas, images);
        }

        void IRenderTarget.CaptureInto(DisplayList list, ImageHandle image, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            long start = Stopwatch.GetTimestamp();
            _inner.CaptureInto(list, image, clearColor, atlas, images);
            long end = Stopwatch.GetTimestamp();
            Layout += Stopwatch.GetElapsedTime(Previous, _list).TotalMilliseconds;
            List += Stopwatch.GetElapsedTime(_list, start).TotalMilliseconds;
            Draw += Stopwatch.GetElapsedTime(start, end).TotalMilliseconds;
            Longest = Math.Max(Longest, Stopwatch.GetElapsedTime(Previous, end).TotalMilliseconds);
            Previous = end;
            Captures++;
            _ = Images.Add(image);
        }

        PresentResult IRenderTarget.Present() => _inner.Present();
    }

    private sealed class HeldFrames : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
