using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;
using XylemUI.Text;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The pictures an app draws with a D3D11 device of its own (design §5.0.5, row XS1), shown by the product's ExternalSurface in an
// offscreen window on the hardware device, whose frames run 60 times a second:
//   external-surface <form> <width> <height> <app GPU ms> [seconds]
//     paced     a thread of the app draws 57 pictures a second into three textures
//     free      it draws without a pause
//     callback  a FrameCallback on the UI thread draws each frame's picture
//     plots     12 surfaces of the size, each drawn by a FrameCallback on the app's one device
//     resize    a FrameCallback draws, and the size grows by a pixel on every frame: a new texture, import, and copy each time
// The app writes the number of a picture into its color, so the frame's pixel tells which one is shown. Times in ms:
//   frame    from the start of a frame that draws to the end of its GPU work (read through a pixel)
//   cpu      the frame's own work on the UI thread, the app's drawing in the callbacks left out
//   latency  from the start of the app's drawing to the end of the first frame that shows the picture
//   wait     the app's wait for a free texture
//   late     how many frames after the one whose callback drew it a picture shows (callback and plots)
//   import   Import on the thread that draws (resize)
// ui_bytes is what the measured frames allocated on the UI thread, the app's drawing in the callbacks left out, and
// ui_bytes_by_frame has the frames that did: their numbers and bytes.
internal static unsafe class ExternalSurfaceCost
{
    private const int Hz = 60;

    public static int Run(string form, int width, int height, double load, int seconds)
    {
        UiThread.Initialize();
        var context = new Queued();
        SynchronizationContext.SetSynchronizationContext(context);
        _ = timeBeginPeriod(1);
        int count = form == "plots" ? 12 : 1;

        // As large as what is shown, as a window is: 4 columns of 3 plots, or the widest size of a picture that grows by up to 500.
        (int across, int down) = form switch
        {
            "plots" => (width * 4, height * 3),
            "resize" => (width + 500, height),
            _ => (width, height),
        };
        using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(across, down, useWarp: false);
        using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(new LayoutStyle());
        var scheduler = new HeldFrames();
        var frames = new WindowFrames(tree, root, renderer, atlas, scheduler, Color.FromRgb(0xFFFFFF));
        ExternalSurface.AddTarget(renderer);

        var surfaces = new ExternalSurface[count];
        var views = new List<NodeHandle>();
        var draws = new FrameCallback[count];
        var plots = new Plot[count];
        double inCallbacks = 0;
        long bytesInCallbacks = 0;
        long frameNumber = 0;
        UiWindow.Current = tree.MainWindow;
        ScopeHandle scope;
        try
        {
            scope = Scope.Create(() =>
            {
                for (int i = 0; i < count; i++)
                {
                    surfaces[i] = new ExternalSurface();
                }

                var app = new AppDevice(surfaces[0].AdapterLuid, width, height, load);
                for (int i = 0; i < count; i++)
                {
                    Plot plot = plots[i] = new Plot(app, surfaces[i], width, height);
                    draws[i] = new FrameCallback(_ =>
                    {
                        long before = GC.GetAllocatedBytesForCurrentThread();
                        long start = Stopwatch.GetTimestamp();
                        if (form == "resize")
                        {
                            plot.Resize(surfaces[0].SizeNow.Width, height);
                        }

                        plot.Draw(frameNumber);
                        inCallbacks += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                        bytesInCallbacks += GC.GetAllocatedBytesForCurrentThread() - before;
                    });
                }

                Element[] rows =
                [
                    .. Enumerable
                        .Range(0, (count + 3) / 4)
                        .Select(row =>
                            Row([
                                .. surfaces
                                    .Skip(row * 4)
                                    .Take(4)
                                    .Select(surface =>
                                    {
                                        Element view = ExternalSurfaceView(surface).Width(width).Height(height).FlexShrink(0);
                                        views.Add(view.Node);
                                        return view;
                                    }),
                            ])
                        ),
                ];
                tree.AppendChild(root, Column(rows).Node);
            });
        }
        finally
        {
            UiWindow.Current = null;
        }

        frames.Resize(new Size(renderer.Width, renderer.Height), 1);
        bool stop = false;
        Thread? thread = null;
        if (form is "paced" or "free")
        {
            thread = new Thread(() =>
            {
                long next = Stopwatch.GetTimestamp();
                for (long number = 1; !Volatile.Read(ref stop); number++)
                {
                    plots[0].Draw(number);
                    next += Stopwatch.Frequency / 57;
                    if (form == "paced")
                    {
                        WaitUntil(next);
                    }
                }
            });
            thread.Start();
        }
        else
        {
            Array.ForEach(draws, static draw => draw.Start());
        }

        var frame = new List<double>();
        var cpu = new List<double>();
        var latency = new List<double>();
        var late = new List<double>();
        long shown = 0;
        long bytes = 0;
        var allocations = new StringBuilder();
        int warm = Hz;
        long tick = Stopwatch.GetTimestamp();
        for (int i = -warm; i < seconds * Hz; i++)
        {
            tick += Stopwatch.Frequency / Hz;
            WaitUntil(tick);
            if (form == "resize")
            {
                foreach (NodeHandle node in views)
                {
                    tree.SetStyle(node, tree.Nodes.GetRef(node).Layout.Style with { Width = Length.Px(width + ((i + warm) % 500)) });
                }
            }

            frameNumber++;
            (inCallbacks, bytesInCallbacks) = (0, 0);
            int presents = frames.PresentCount;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            context.Drain();
            scheduler.Run();
            double work = Stopwatch.GetElapsedTime(start).TotalMilliseconds - inCallbacks;
            long after = GC.GetAllocatedBytesForCurrentThread();
            if (frames.PresentCount == presents)
            {
                continue;
            }

            Color pixel = renderer.ReadPixel(4, 4);
            long end = Stopwatch.GetTimestamp();
            long number = Newest(pixel, plots[0].Newest);
            if (i < 0)
            {
                shown = number;
                continue;
            }

            frame.Add(Stopwatch.GetElapsedTime(start, end).TotalMilliseconds - inCallbacks);
            cpu.Add(work);
            long allocated = after - before - bytesInCallbacks;
            bytes += allocated;
            if (allocated != 0)
            {
                _ = allocations.Append($"{(allocations.Length == 0 ? string.Empty : " ")}{i}:{allocated}");
            }

            if (number > shown && plots[0].Started.TryGetValue(number, out long begun))
            {
                latency.Add(Stopwatch.GetElapsedTime(begun, end).TotalMilliseconds);
                late.Add(frameNumber - number);
            }

            shown = number;
        }

        Volatile.Write(ref stop, true);
        thread?.Join();
        using var report = new Report("external-surface");
        report.Text("form", form);
        report.Text("size", $"{width}x{height}");
        report.Number("app_gpu_ms", load);
        report.Number("frames", frame.Count);
        report.Number("pictures_shown", latency.Count);
        report.Series("frame_ms", frame);
        report.Series("cpu_ms", cpu);
        report.Series("latency_ms", latency);
        if (thread is null)
        {
            report.Series("late_frames", late);
        }

        report.Series("wait_ms", plots[0].Waits);
        report.Series("import_ms", plots[0].Imports);
        report.Number("ui_bytes", bytes);
        report.Text("ui_bytes_by_frame", allocations.ToString());
        Scope.Dispose(scope);
        Array.ForEach(surfaces, static surface => surface.Dispose());
        ExternalSurface.RemoveTarget(renderer);
        return 0;
    }

    // The number whose low 16 bits are in the color, the newest one drawn or one shortly before it.
    internal static long Newest(Color pixel, long newest)
    {
        long number = (newest & ~0xFFFFL) | (long)pixel.R | ((long)pixel.G << 8);
        return number > newest ? number - 0x10000 : number;
    }

    private static void WaitUntil(long timestamp)
    {
        while (Stopwatch.GetTimestamp() is long now && now < timestamp)
        {
            if (timestamp - now > Stopwatch.Frequency / 500)
            {
                Thread.Sleep(1);
            }
            else
            {
                Thread.SpinWait(50);
            }
        }
    }

    private static void Check(HRESULT result, string call)
    {
        if (result < 0)
        {
            throw new InvalidOperationException($"{call} failed (0x{(int)result:X8}).");
        }
    }

    // One surface's three textures, which the app goes round.
    internal sealed class Plot
    {
        private readonly AppDevice _app;
        private readonly ExternalSurface _surface;
        private readonly AppTexture[] _textures = new AppTexture[3];
        private int _height;
        private int _width;
        private int _next;

        public Plot(AppDevice app, ExternalSurface surface, int width, int height)
        {
            (_app, _surface) = (app, surface);
            Resize(width, height);
        }

        // When the drawing of each picture began.
        public ConcurrentDictionary<long, long> Started { get; } = [];

        public long Newest { get; private set; }

        public List<double> Waits { get; } = [];

        public List<double> Imports { get; } = [];

        // Whether there is a size to draw at, which a surface that is not laid out yet does not have.
        public bool HasSize => _width > 0;

        public void Resize(int width, int height)
        {
            if ((width == _width && height == _height) || width == 0 || height == 0)
            {
                return;
            }

            (_width, _height) = (width, height);
            for (int i = 0; i < _textures.Length; i++)
            {
                _textures[i]?.Release();
                _textures[i] = new AppTexture(_app, _surface, width, height, Imports);
            }
        }

        public void Draw(long number)
        {
            AppTexture texture = _textures[_next];
            _next = (_next + 1) % _textures.Length;
            long start = Stopwatch.GetTimestamp();
            Started[number] = start;
            while (true)
            {
                HRESULT taken = texture.Mutex->AcquireSync(0, 100);
                Check(taken, "AcquireSync");
                if (taken == S.S_OK)
                {
                    break;
                }
            }

            Waits.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            _app.Draw(texture.Target, _width, _height, number, _app.Loops);
            Check(texture.Mutex->ReleaseSync(1), "ReleaseSync");
            Newest = number;
            _ = _surface.Update(texture.Image, 1, 0);
        }
    }

    private sealed class AppTexture
    {
        private readonly ID3D11Texture2D* _texture;

        public AppTexture(AppDevice app, ExternalSurface surface, int width, int height, List<double> imports)
        {
            var description = new D3D11_TEXTURE2D_DESC
            {
                Width = (uint)width,
                Height = (uint)height,
                MipLevels = 1,
                ArraySize = 1,
                Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
                BindFlags = (uint)(D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET | D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE),
                MiscFlags = (uint)D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX,
            };
            ID3D11Texture2D* texture;
            Check(app.Device->CreateTexture2D(&description, null, &texture), "CreateTexture2D");
            _texture = texture;
            ID3D11RenderTargetView* target;
            Check(app.Device->CreateRenderTargetView((ID3D11Resource*)texture, null, &target), "CreateRenderTargetView");
            Target = target;
            IDXGIKeyedMutex* mutex;
            Check(texture->QueryInterface(__uuidof<IDXGIKeyedMutex>(), (void**)&mutex), "IDXGIKeyedMutex");
            Mutex = mutex;
            IDXGIResource* resource;
            Check(texture->QueryInterface(__uuidof<IDXGIResource>(), (void**)&resource), "IDXGIResource");
            HANDLE handle;
            Check(resource->GetSharedHandle(&handle), "GetSharedHandle");
            _ = resource->Release();
            long start = Stopwatch.GetTimestamp();
            Image = surface.Import(ExternalImageHandle.FromSharedHandle(handle), width, height, ExternalImageFormat.Bgra8);
            imports.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        public ID3D11RenderTargetView* Target { get; }

        public IDXGIKeyedMutex* Mutex { get; }

        public ExternalImage Image { get; }

        public void Release()
        {
            Image.Dispose();
            _ = Mutex->Release();
            _ = Target->Release();
            _ = _texture->Release();
        }
    }

    // The app's device, and a shader that covers a texture and loops, which sets how long the GPU takes.
    internal sealed class AppDevice
    {
        private const string Hlsl = """
            cbuffer C : register(b0) { uint Loops; uint Number; float2 Pad; };
            struct V { float4 P : SV_Position; float2 U : TEXCOORD0; };
            V Vs(uint i : SV_VertexID) { V o; o.U = float2((i << 1) & 2, i & 2); o.P = float4(o.U * float2(2, -2) + float2(-1, 1), 0, 1); return o; }
            float4 Load(V v) : SV_Target { float x = v.U.x; [loop] for (uint i = 0; i < Loops; i++) { x = sin(x * 1.7 + v.U.y); }
                return float4((Number & 255) / 255.0, ((Number >> 8) & 255) / 255.0, abs(x), 1); }
            """;

        private readonly ID3D11DeviceContext* _context;
        private readonly ID3D11VertexShader* _vertex;
        private readonly ID3D11PixelShader* _pixel;
        private readonly ID3D11Buffer* _constants;

        public AppDevice(long luid, int width, int height, double milliseconds)
        {
            IDXGIFactory4* factory;
            Check(CreateDXGIFactory1(__uuidof<IDXGIFactory4>(), (void**)&factory), "CreateDXGIFactory1");
            IDXGIAdapter* adapter;
            var id = new LUID { LowPart = (uint)luid, HighPart = (int)(luid >> 32) };
            Check(factory->EnumAdapterByLuid(id, __uuidof<IDXGIAdapter>(), (void**)&adapter), "EnumAdapterByLuid");
            ID3D11Device* device;
            ID3D11DeviceContext* context;
            Check(
                D3D11CreateDevice(
                    adapter,
                    D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_UNKNOWN,
                    HMODULE.NULL,
                    (uint)D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                    null,
                    0,
                    D3D11.D3D11_SDK_VERSION,
                    &device,
                    null,
                    &context
                ),
                "D3D11CreateDevice"
            );
            _ = adapter->Release();
            _ = factory->Release();
            Device = device;
            _context = context;
            ID3DBlob* code = Compile("Vs", "vs_5_0");
            ID3D11VertexShader* vertex;
            Check(device->CreateVertexShader(code->GetBufferPointer(), code->GetBufferSize(), null, &vertex), "CreateVertexShader");
            _vertex = vertex;
            code = Compile("Load", "ps_5_0");
            ID3D11PixelShader* pixel;
            Check(device->CreatePixelShader(code->GetBufferPointer(), code->GetBufferSize(), null, &pixel), "CreatePixelShader");
            _pixel = pixel;
            var buffer = new D3D11_BUFFER_DESC { ByteWidth = 16, BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_CONSTANT_BUFFER };
            ID3D11Buffer* constants;
            Check(device->CreateBuffer(&buffer, null, &constants), "CreateBuffer");
            _constants = constants;
            Loops = Calibrated(width, height, milliseconds);
        }

        public ID3D11Device* Device { get; }

        // The loops of one picture.
        public uint Loops { get; }

        public void Draw(ID3D11RenderTargetView* target, int width, int height, long number, uint loops)
        {
            uint* data = stackalloc uint[4] { loops, (uint)(number & 0xFFFF), 0, 0 };
            _context->UpdateSubresource((ID3D11Resource*)_constants, 0, null, data, 0, 0);
            ID3D11Buffer* constants = _constants;
            _context->PSSetConstantBuffers(0, 1, &constants);
            var viewport = new D3D11_VIEWPORT(0, 0, width, height);
            _context->RSSetViewports(1, &viewport);
            _context->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY.D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
            _context->VSSetShader(_vertex, null, 0);
            _context->PSSetShader(_pixel, null, 0);
            _context->OMSetRenderTargets(1, &target, null);
            _context->Draw(3, 0);
            ID3D11RenderTargetView* none = null;
            _context->OMSetRenderTargets(1, &none, null);
        }

        // The loops that take the GPU the time asked for: twice from a measured draw, as the clocks rise under load.
        private uint Calibrated(int width, int height, double milliseconds)
        {
            var description = new D3D11_TEXTURE2D_DESC
            {
                Width = (uint)width,
                Height = (uint)height,
                MipLevels = 1,
                ArraySize = 1,
                Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
                BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET,
            };
            ID3D11Texture2D* texture;
            Check(Device->CreateTexture2D(&description, null, &texture), "CreateTexture2D");
            ID3D11RenderTargetView* target;
            Check(Device->CreateRenderTargetView((ID3D11Resource*)texture, null, &target), "CreateRenderTargetView");
            var ask = new D3D11_QUERY_DESC { Query = D3D11_QUERY.D3D11_QUERY_EVENT };
            ID3D11Query* query;
            Check(Device->CreateQuery(&ask, &query), "CreateQuery");
            double loops = 20;
            for (int round = 0; round < 3; round++)
            {
                long start = 0;
                for (int i = 0; i < 60; i++)
                {
                    if (i == 30)
                    {
                        Finish(query);
                        start = Stopwatch.GetTimestamp();
                    }

                    Draw(target, width, height, 0, (uint)loops);
                }

                Finish(query);
                double took = Stopwatch.GetElapsedTime(start).TotalMilliseconds / 30;
                loops = Math.Clamp(loops * milliseconds / took, 1, 100_000);
            }

            _ = query->Release();
            _ = target->Release();
            _ = texture->Release();
            return (uint)loops;
        }

        private void Finish(ID3D11Query* query)
        {
            _context->End((ID3D11Asynchronous*)query);
            _context->Flush();
            BOOL done;
            while (_context->GetData((ID3D11Asynchronous*)query, &done, (uint)sizeof(BOOL), 0) != S.S_OK)
            {
                Thread.SpinWait(50);
            }
        }

        private static ID3DBlob* Compile(string entry, string target)
        {
            byte[] source = Encoding.ASCII.GetBytes(Hlsl);
            ID3DBlob* code;
            fixed (
                byte* text = source,
                    name = Encoding.ASCII.GetBytes(entry + "\0"),
                    profile = Encoding.ASCII.GetBytes(target + "\0")
            )
            {
                Check(D3DCompile(text, (nuint)source.Length, null, null, null, (sbyte*)name, (sbyte*)profile, 0, 0, &code, null), "D3DCompile");
            }

            return code;
        }
    }

    // The UI thread's queue: what other threads post, run at the start of a frame's slot.
    private sealed class Queued : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _posts = new();

        public override void Post(SendOrPostCallback d, object? state) => _posts.Enqueue((d, state));

        public void Drain()
        {
            while (_posts.TryDequeue(out (SendOrPostCallback Callback, object? State) post))
            {
                post.Callback(post.State);
            }
        }
    }

    private sealed class HeldFrames : IFrameScheduler
    {
        private Action? _callback;

        public void RequestFrame(Action callback) => _callback = callback;

        public void CancelFrame() => _callback = null;

        public void Run()
        {
            Action? callback = _callback;
            _callback = null;
            callback?.Invoke();
        }
    }
}
