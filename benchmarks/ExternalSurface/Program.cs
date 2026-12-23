using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using ExternalSurface;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static ExternalSurface.Numbers;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

// The spike of row XS1 (Issue #1754, design §5.0.5). Offscreen: no window, no swap chain. Times are in microseconds.
// Usage: ExternalSurface.exe <scene> [seconds per cell of "share"]
//   check    sharing between two devices of the hardware, of WARP, and of the two mixed; the pixels that arrive
//   cost     one device's work back to back: the quad from an own and from a shared texture, and the copy
//   share    an app thread (57 Hz or as fast as it can) and a UI thread at 60 Hz, with one texture (1) and with three (3):
//              copy     copy on the notice                      frame    copy the newest at the start of the UI's frame
//              direct   read in place while the frame is drawn  ...done  the app gives a frame once its GPU work is finished
//              relay    a thread and a device of the UI library's own copy on the notice, and give the UI's frame a finished copy
//              apart    the same load, with nothing shared
//   d3d12    a D3D12 texture copied into the shared D3D11 one through a shared fence
//   pixels   the CPU pixel buffer: UpdateSubresource, and a dynamic texture copied into the drawn one
string scene = args.Length > 0 ? args[0] : "check";
double seconds = args.Length > 1 ? double.Parse(args[1]) : 4;
(int Width, int Height)[] sizes = [(1280, 720), (3840, 2160)];
_ = timeBeginPeriod(1);
switch (scene)
{
    case "check":
        Scenes.Check();
        break;
    case "cost":
        foreach ((int w, int h) in sizes)
        {
            Scenes.Cost(w, h);
        }

        break;
    case "share":
        foreach ((int w, int h) in sizes)
        {
            foreach (bool heavy in (bool[])[false, true])
            {
                foreach (bool paced in (bool[])[true, false])
                {
                    foreach (
                        string form in (string[])
                            ["apart", "copy1", "frame1", "direct1", "copy3", "frame3", "direct3", "frame3done", "direct3done", "relay1", "relay3"]
                    )
                    {
                        Scenes.Share(form, w, h, heavy, paced, seconds);
                    }
                }
            }
        }

        break;
    case "d3d12":
        foreach ((int w, int h) in sizes)
        {
            Scenes.Direct12(w, h);
        }

        break;
    case "pixels":
        foreach ((int w, int h) in sizes)
        {
            Scenes.Pixels(w, h);
        }

        break;
    default:
        return 2;
}

return 0;

internal static unsafe class Scenes
{
    private const uint Drawn = (uint)(D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET | D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE);

    private static readonly Dictionary<int, uint> Loops = [];
    private const uint GenericAll = 0x10000000;

    public static void Check()
    {
        float* color = stackalloc float[4] { 1, 0.5f, 0, 1 };
        foreach (
            (string name, bool appWarp, bool uiWarp) in ((string, bool, bool)[])
                [("hardware", false, false), ("warp", true, true), ("hardware to warp", false, true)]
        )
        {
            string result;
            try
            {
                var ui = new Gpu(null, uiWarp);
                var app = new Gpu(appWarp == uiWarp ? ui.Adapter() : null, appWarp);
                var shared = new SharedTexture(app, ui, 64, 64);
                ID3D11Texture2D* own = ui.Texture(64, 64, Drawn);
                _ = SharedTexture.Take(shared.AppMutex, 0, 1000);
                app.Context->ClearRenderTargetView(shared.AppTarget, color);
                Gpu.Check(shared.AppMutex->ReleaseSync(1), "ReleaseSync");
                bool stale = SharedTexture.Take(shared.UiMutex, 0, 0);
                bool taken = SharedTexture.Take(shared.UiMutex, 1, 1000);
                ui.Context->CopyResource((ID3D11Resource*)own, (ID3D11Resource*)shared.UiTexture);
                Gpu.Check(shared.UiMutex->ReleaseSync(0), "ReleaseSync");
                result = $"\"wrong_key\":{(stale ? "true" : "false")},\"taken\":{(taken ? "true" : "false")},\"pixel\":\"{ui.Pixel(own, 5, 5):X8}\"";
            }
            catch (InvalidOperationException e)
            {
                result = $"\"error\":\"{e.Message}\"";
            }

            Console.WriteLine($"{{\"scene\":\"check\",\"devices\":\"{name}\",{result}}}");
        }

        // Does an app reach the library's adapter from its LUID, as the contract asks, when that is WARP (a headless test)?
        foreach (bool warp in (bool[])[false, true])
        {
            var ui = new Gpu(null, warp);
            DXGI_ADAPTER_DESC description;
            Gpu.Check(ui.Adapter()->GetDesc(&description), "GetDesc");
            IDXGIFactory4* factory;
            Gpu.Check(CreateDXGIFactory1(__uuidof<IDXGIFactory4>(), (void**)&factory), "CreateDXGIFactory1");
            IDXGIAdapter* found;
            HRESULT enumerated = factory->EnumAdapterByLuid(description.AdapterLuid, __uuidof<IDXGIAdapter>(), (void**)&found);
            string result;
            try
            {
                Gpu.Check(enumerated, "EnumAdapterByLuid");
                _ = new SharedTexture(new Gpu(found, false), ui, 64, 64);
                result = "\"opened\":true";
            }
            catch (InvalidOperationException e)
            {
                result = $"\"error\":\"{e.Message}\"";
            }

            Console.WriteLine($"{{\"scene\":\"luid\",\"warp\":{(warp ? "true" : "false")},{result}}}");
        }
    }

    public static void Cost(int width, int height)
    {
        var ui = new Gpu(null, false);
        var app = new Gpu(ui.Adapter(), false);
        var shared = new SharedTexture(app, ui, width, height);
        ID3D11Texture2D* own = ui.Texture(width, height, Drawn);
        ID3D11ShaderResourceView* ownSource = ui.Source(own);
        ID3D11RenderTargetView* target = ui.Target(ui.Texture(width, height, Drawn));
        _ = SharedTexture.Take(shared.AppMutex, 0, 1000);
        app.DrawLoad(shared.AppTarget, width, height, 1, 0.5f);
        _ = shared.AppMutex->ReleaseSync(0);
        _ = SharedTexture.Take(shared.UiMutex, 0, 1000);
        ui.Context->CopyResource((ID3D11Resource*)own, (ID3D11Resource*)shared.UiTexture);
        _ = shared.UiMutex->ReleaseSync(0);
        ID3D11Query* done = ui.Query(D3D11_QUERY.D3D11_QUERY_EVENT);
        string[] works = ["empty", "quad_own", "quad_shared", "copy"];
        var gpu = new GpuTimer[works.Length];
        var cpu = new List<double>[works.Length];
        for (int k = 0; k < works.Length; k++)
        {
            gpu[k] = new GpuTimer(ui);
            cpu[k] = new List<double>(2048);
        }

        for (int i = 0; i < 1200; i++)
        {
            for (int k = 0; k < works.Length; k++)
            {
                if (i == 200)
                {
                    gpu[k].Times.Clear();
                    cpu[k].Clear();
                }

                long start = Stopwatch.GetTimestamp();
                bool mutex = k >= 2;
                if (mutex)
                {
                    _ = SharedTexture.Take(shared.UiMutex, 0, 1000);
                }

                gpu[k].Begin();
                if (k is 1 or 2)
                {
                    ui.DrawQuad(target, width, height, k == 1 ? ownSource : shared.UiSource);
                }
                else if (k == 3)
                {
                    ui.Context->CopyResource((ID3D11Resource*)own, (ID3D11Resource*)shared.UiTexture);
                }

                gpu[k].End();
                if (mutex)
                {
                    _ = shared.UiMutex->ReleaseSync(0);
                }

                ui.Context->End((ID3D11Asynchronous*)done);
                ui.Context->Flush();
                cpu[k].Add(Ms(Stopwatch.GetTimestamp() - start));
                while (!ui.Done(done))
                {
                    Thread.SpinWait(20);
                }

                gpu[k].Read();
            }
        }

        for (int k = 0; k < works.Length; k++)
        {
            Console.WriteLine(
                $"{{\"scene\":\"cost\",\"size\":\"{width}x{height}\",\"work\":\"{works[k]}\",{Us("gpu", gpu[k].Times)},{Us("cpu", cpu[k])}}}"
            );
        }
    }

    // The loops that make the app's draw take about 6 ms of the GPU at this size.
    private static uint HeavyLoops(Gpu app, int width, int height)
    {
        ID3D11Texture2D* texture = app.Texture(width, height, Drawn);
        ID3D11RenderTargetView* target = app.Target(texture);
        ID3D11Query* done = app.Query(D3D11_QUERY.D3D11_QUERY_EVENT);
        uint loops = 100;
        for (int round = 0; round < 4; round++)
        {
            var timer = new GpuTimer(app);
            for (int i = 0; i < 30; i++)
            {
                timer.Begin();
                app.DrawLoad(target, width, height, loops, 0.5f);
                timer.End();
                app.Context->End((ID3D11Asynchronous*)done);
                app.Context->Flush();
                while (!app.Done(done))
                {
                    Thread.SpinWait(20);
                }

                timer.Read();
            }

            timer.Times.Sort();
            loops = (uint)Math.Clamp(loops * 6.0 / Math.Max(0.01, timer.Times[timer.Times.Count / 2]), 10, 60000);
        }

        _ = target->Release();
        _ = texture->Release();
        return loops;
    }

    public static void Share(string form, int width, int height, bool heavy, bool paced, double seconds)
    {
        var ui = new Gpu(null, false);
        var app = new Gpu(ui.Adapter(), false);
        uint loops = 1;
        if (heavy && !Loops.TryGetValue(width, out loops))
        {
            loops = HeavyLoops(app, width, height);
            Loops[width] = loops;
        }

        int count = form.Contains('3') ? 3 : 1;
        bool finish = form.EndsWith("done");
        bool copies = form.StartsWith("copy");
        bool copiesInFrame = form.StartsWith("frame");
        bool apart = form == "apart";
        bool inPlace1 = form == "direct1";
        bool relays = form.StartsWith("relay");
        Gpu? relay = relays ? new Gpu(ui.Adapter(), false) : null;
        var slots = new SharedTexture[count];
        for (int i = 0; i < count; i++)
        {
            slots[i] = new SharedTexture(app, relays ? relay! : ui, width, height);
        }

        // The relay's copies, which the UI reads in place.
        SharedTexture[] read = slots;
        if (relays)
        {
            read = new SharedTexture[3];
            for (int i = 0; i < read.Length; i++)
            {
                read[i] = new SharedTexture(relay!, ui, width, height);
            }
        }

        // The app's thread. The keys: 0 = the app may draw, 1 = a frame is ready; "direct1" is one texture both take with key 0, and
        // "apart" is the same load on a texture the UI never opens a mutex of.
        ulong ready = apart || inPlace1 ? 0UL : 1UL;
        var frames = new ConcurrentQueue<int>();
        using var notice = new AutoResetEvent(false);
        var appWait = new List<double>(65536);
        var appFrame = new List<double>(65536);
        var appGpu = new GpuTimer(app);
        long[] begun = new long[3];
        long[] copied = new long[3];
        var ready1 = new ConcurrentQueue<int>();
        var relayGpu = relays ? new GpuTimer(relay!) : null;
        ID3D11Query* appDone = app.Query(D3D11_QUERY.D3D11_QUERY_EVENT);
        bool stop = false;
        bool count0 = false;
        int appFrames = 0;
        int appTimeouts = 0;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                long period = Stopwatch.Frequency / 57; // not 60: the two threads would keep one phase
                long next = Stopwatch.GetTimestamp();
                for (int i = 0; !Volatile.Read(ref stop); i++)
                {
                    if (paced)
                    {
                        next += period;
                        WaitUntil(next, null);
                    }

                    SharedTexture slot = slots[i % count];
                    long start = Stopwatch.GetTimestamp();
                    while (!SharedTexture.Take(slot.AppMutex, 0, 200))
                    {
                        appTimeouts++;
                        if (Volatile.Read(ref stop))
                        {
                            return;
                        }
                    }

                    long taken = Stopwatch.GetTimestamp();
                    appGpu.Begin();
                    app.DrawLoad(slot.AppTarget, width, height, loops, (i & 255) / 255f);
                    appGpu.End();
                    Gpu.Check(slot.AppMutex->ReleaseSync(ready), "ReleaseSync");
                    app.Context->End((ID3D11Asynchronous*)appDone);
                    app.Context->Flush();
                    while (finish && !app.Done(appDone))
                    {
                        Thread.SpinWait(50);
                    }

                    begun[i % count] = start;
                    if (!apart)
                    {
                        frames.Enqueue(i % count);
                        _ = notice.Set();
                    }

                    if (Volatile.Read(ref count0))
                    {
                        appWait.Add(Ms(taken - start));
                        appFrame.Add(Ms(Stopwatch.GetTimestamp() - start));
                        appFrames++;
                    }
                    else
                    {
                        appGpu.Times.Clear();
                    }
                }
            }
            catch (Exception e)
            {
                failure = e;
            }
        });

        var relayThread = new Thread(() =>
        {
            try
            {
                ID3D11Query* relayDone = relay!.Query(D3D11_QUERY.D3D11_QUERY_EVENT);
                for (int i = 0; !Volatile.Read(ref stop); )
                {
                    _ = notice.WaitOne(20);
                    int newest = -1;
                    while (frames.TryDequeue(out int index))
                    {
                        if (newest >= 0)
                        {
                            _ = SharedTexture.Take(slots[newest].UiMutex, 1, 1000);
                            Gpu.Check(slots[newest].UiMutex->ReleaseSync(0), "ReleaseSync");
                        }

                        newest = index;
                    }

                    if (newest < 0)
                    {
                        continue;
                    }

                    // The oldest copy the UI has given back; the newest frame waits for it, as the app draws on.
                    SharedTexture to = read[i % 3];
                    while (!SharedTexture.Take(to.AppMutex, 0, 100))
                    {
                        if (Volatile.Read(ref stop))
                        {
                            return;
                        }
                    }

                    _ = SharedTexture.Take(slots[newest].UiMutex, 1, 1000);
                    copied[i % 3] = begun[newest];
                    relayGpu!.Begin();
                    relay.Context->CopyResource((ID3D11Resource*)to.AppTexture, (ID3D11Resource*)slots[newest].UiTexture);
                    relayGpu.End();
                    Gpu.Check(slots[newest].UiMutex->ReleaseSync(0), "ReleaseSync");
                    relay.Context->End((ID3D11Asynchronous*)relayDone);
                    relay.Context->Flush();
                    while (!relay.Done(relayDone))
                    {
                        Thread.SpinWait(50);
                    }

                    Gpu.Check(to.AppMutex->ReleaseSync(1), "ReleaseSync");
                    ready1.Enqueue(i % 3);
                    i++;
                }
            }
            catch (Exception e)
            {
                failure = e;
            }
        });

        ID3D11Texture2D* own = ui.Texture(width, height, Drawn);
        ID3D11ShaderResourceView* ownSource = ui.Source(own);
        ID3D11Texture2D* targetTexture = ui.Texture(width, height, Drawn);
        ID3D11RenderTargetView* target = ui.Target(targetTexture);
        var drawGpu = new GpuTimer(ui);
        var copyGpu = new GpuTimer(ui);
        var uiWait = new List<double>(4096);
        var drawCpu = new List<double>(4096);
        var copyCpu = new List<double>(65536);
        var finished = new List<double>(4096);
        var age = new List<double>(4096);
        long shown = 0;
        long drawnFrom = 0;
        ID3D11Query* done = ui.Query(D3D11_QUERY.D3D11_QUERY_EVENT);
        bool waiting = false;
        long submitted = 0;
        int current = -1;
        int missed = 0;
        int uiFrames = 0;
        int skipped = 0;

        // Takes a mutex on the UI's thread: at once if it is free; the time it would have to wait is measured when it is not.
        void TakeUi(SharedTexture slot, ulong key)
        {
            if (SharedTexture.Take(slot.UiMutex, key, 0))
            {
                return;
            }

            missed++;
            long start = Stopwatch.GetTimestamp();
            if (!SharedTexture.Take(slot.UiMutex, key, 1000))
            {
                throw new InvalidOperationException("the UI's AcquireSync took more than 1 s");
            }

            uiWait.Add(Ms(Stopwatch.GetTimestamp() - start));
        }

        // The newest frame of those that came; the others go back to the app unread.
        int Newest()
        {
            int newest = -1;
            while ((relays ? ready1 : frames).TryDequeue(out int index))
            {
                if (newest >= 0 && !inPlace1)
                {
                    TakeUi(read[newest], 1);
                    Gpu.Check(read[newest].UiMutex->ReleaseSync(0), "ReleaseSync");
                    skipped++;
                }

                newest = index;
            }

            return newest;
        }

        float* clear = stackalloc float[4] { 1, 1, 1, 1 };
        // Copies the newest frame that came, if one did.
        void CopyNewest()
        {
            long start = Stopwatch.GetTimestamp();
            int newest = Newest();
            if (newest >= 0)
            {
                TakeUi(read[newest], 1);
                shown = begun[newest];
                copyGpu.Begin();
                ui.Context->CopyResource((ID3D11Resource*)own, (ID3D11Resource*)read[newest].UiTexture);
                copyGpu.End();
                Gpu.Check(read[newest].UiMutex->ReleaseSync(0), "ReleaseSync");
                ui.Context->Flush();
                copyCpu.Add(Ms(Stopwatch.GetTimestamp() - start));
            }
        }

        void Quad(ID3D11ShaderResourceView* source)
        {
            drawGpu.Begin();
            ui.DrawQuad(target, width, height, source);
            drawGpu.End();
        }

        // The end of the frame before, on the GPU: how long after its start, and how old the app's frame in it was.
        void Finished()
        {
            waiting = false;
            long now = Stopwatch.GetTimestamp();
            finished.Add(Ms(now - submitted));
            if (drawnFrom != 0)
            {
                age.Add(Ms(now - drawnFrom));
            }
        }

        thread.Start();
        if (relays)
        {
            relayThread.Start();
        }

        long uiPeriod = Stopwatch.Frequency / 60;
        long begin = Stopwatch.GetTimestamp();
        long warm = begin + (Stopwatch.Frequency / 2);
        long end = warm + (long)(seconds * Stopwatch.Frequency);
        long tick = begin;
        while (tick < end)
        {
            tick += uiPeriod;
            while (Stopwatch.GetTimestamp() < tick)
            {
                if (waiting && ui.Done(done))
                {
                    Finished();
                }

                if (copies)
                {
                    CopyNewest();
                }

                if (waiting)
                {
                    Thread.SpinWait(20);
                }
                else
                {
                    WaitUntil(tick, copies ? notice : null);
                }
            }

            if (!count0 && tick >= warm)
            {
                Volatile.Write(ref count0, true);
                drawGpu.Times.Clear();
                copyGpu.Times.Clear();
                uiWait.Clear();
                drawCpu.Clear();
                copyCpu.Clear();
                finished.Clear();
                age.Clear();
                missed = uiFrames = skipped = 0;
            }

            // A frame of the UI: 1 ms of work before the draws, and 0.3 ms of other draws' commands with the surface's.
            Spin(1);
            while (waiting)
            {
                if (ui.Done(done))
                {
                    Finished();
                }

                Thread.SpinWait(20);
            }

            submitted = Stopwatch.GetTimestamp();
            if (copiesInFrame)
            {
                CopyNewest();
            }

            ui.Context->ClearRenderTargetView(target, clear);
            if (copies || copiesInFrame || apart)
            {
                Spin(0.3);
                Quad(ownSource);
            }
            else if (inPlace1)
            {
                frames.Clear();
                TakeUi(read[0], 0);
                shown = begun[0];
                Spin(0.3);
                Quad(read[0].UiSource);
                Gpu.Check(read[0].UiMutex->ReleaseSync(0), "ReleaseSync");
            }
            else
            {
                int newest = Newest();
                if (newest >= 0)
                {
                    if (current >= 0)
                    {
                        TakeUi(read[current], 1);
                        Gpu.Check(read[current].UiMutex->ReleaseSync(0), "ReleaseSync");
                    }

                    current = newest;
                }

                if (current >= 0)
                {
                    TakeUi(read[current], 1);
                    shown = (relays ? copied : begun)[current];
                    Spin(0.3);
                    Quad(read[current].UiSource);
                    Gpu.Check(read[current].UiMutex->ReleaseSync(1), "ReleaseSync");
                }
            }

            drawnFrom = shown;
            ui.Context->End((ID3D11Asynchronous*)done);
            ui.Context->Flush();
            waiting = true;
            drawCpu.Add(Ms(Stopwatch.GetTimestamp() - submitted) - 0.3);
            uiFrames++;
            drawGpu.Read();
            copyGpu.Read();
        }

        Volatile.Write(ref stop, true);
        thread.Join();
        if (relays)
        {
            relayThread.Join();
            copyGpu.Times.AddRange(relayGpu!.Times);
        }

        if (failure is not null)
        {
            throw failure;
        }

        uint pixel = ui.Pixel(targetTexture, width / 2, height / 2);
        Console.WriteLine(
            $"{{\"scene\":\"share\",\"form\":\"{form}\",\"size\":\"{width}x{height}\",\"app\":\"{(heavy ? "heavy" : "light")}\",\"app_rate\":\"{(paced ? "57" : "free")}\",\"loops\":{loops},"
                + $"\"ui_frames\":{uiFrames},\"app_frames\":{appFrames},\"app_timeouts\":{appTimeouts},\"skipped\":{skipped},\"ui_would_wait\":{missed},"
                + $"{Us("app_acquire", appWait)},{Us("app_frame", appFrame)},{Us("app_gpu", appGpu.Times)},{Us("ui_acquire", uiWait)},{Us("ui_draw_gpu", drawGpu.Times)},"
                + $"{Us("ui_copy_gpu", copyGpu.Times)},{Us("ui_draw_cpu", drawCpu)},{Us("ui_copy_cpu", copyCpu)},{Us("ui_frame_done", finished)},{Us("age", age)},\"pixel\":\"{pixel:X8}\"}}"
        );
        foreach (SharedTexture slot in relays ? [.. slots, .. read] : slots)
        {
            slot.Release();
        }

        _ = ownSource->Release();
        _ = own->Release();
        _ = target->Release();
        _ = targetTexture->Release();
        ui.Context->ClearState();
        ui.Context->Flush();
        app.Context->ClearState();
        app.Context->Flush();
    }

    public static void Direct12(int width, int height)
    {
        var ui = new Gpu(null, false);
        IDXGIAdapter* adapter = ui.Adapter();
        var app = new Gpu(adapter, false);
        var shared = new SharedTexture(app, ui, width, height);
        ID3D12Device* device;
        Gpu.Check(
            D3D12CreateDevice((IUnknown*)adapter, D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0, __uuidof<ID3D12Device>(), (void**)&device),
            "D3D12CreateDevice"
        );
        var queueDescription = new D3D12_COMMAND_QUEUE_DESC { Type = D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_DIRECT };
        ID3D12CommandQueue* queue;
        Gpu.Check(device->CreateCommandQueue(&queueDescription, __uuidof<ID3D12CommandQueue>(), (void**)&queue), "CreateCommandQueue");
        ID3D12CommandAllocator* allocator;
        Gpu.Check(
            device->CreateCommandAllocator(
                D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_DIRECT,
                __uuidof<ID3D12CommandAllocator>(),
                (void**)&allocator
            ),
            "CreateCommandAllocator"
        );
        ID3D12GraphicsCommandList* list;
        Gpu.Check(
            device->CreateCommandList(
                0,
                D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_DIRECT,
                allocator,
                null,
                __uuidof<ID3D12GraphicsCommandList>(),
                (void**)&list
            ),
            "CreateCommandList"
        );
        Gpu.Check(list->Close(), "Close");

        var heap = new D3D12_HEAP_PROPERTIES(D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_DEFAULT);
        D3D12_RESOURCE_DESC description = D3D12_RESOURCE_DESC.Tex2D(
            DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
            (ulong)width,
            (uint)height,
            1,
            1,
            1,
            0,
            D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_ALLOW_RENDER_TARGET
        );
        ID3D12Resource* texture;
        Gpu.Check(
            device->CreateCommittedResource(
                &heap,
                D3D12_HEAP_FLAGS.D3D12_HEAP_FLAG_SHARED,
                &description,
                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON,
                null,
                __uuidof<ID3D12Resource>(),
                (void**)&texture
            ),
            "CreateCommittedResource"
        );
        var viewHeap = new D3D12_DESCRIPTOR_HEAP_DESC { Type = D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_RTV, NumDescriptors = 1 };
        ID3D12DescriptorHeap* views;
        Gpu.Check(device->CreateDescriptorHeap(&viewHeap, __uuidof<ID3D12DescriptorHeap>(), (void**)&views), "CreateDescriptorHeap");
        D3D12_CPU_DESCRIPTOR_HANDLE view = views->GetCPUDescriptorHandleForHeapStart();
        device->CreateRenderTargetView(texture, null, view);

        ID3D12Fence* fence;
        Gpu.Check(device->CreateFence(0, D3D12_FENCE_FLAGS.D3D12_FENCE_FLAG_SHARED, __uuidof<ID3D12Fence>(), (void**)&fence), "CreateFence");
        HANDLE textureHandle;
        HANDLE fenceHandle;
        Gpu.Check(device->CreateSharedHandle((ID3D12DeviceChild*)texture, null, GenericAll, null, &textureHandle), "CreateSharedHandle");
        Gpu.Check(device->CreateSharedHandle((ID3D12DeviceChild*)fence, null, GenericAll, null, &fenceHandle), "CreateSharedHandle");
        ID3D11Texture2D* opened;
        ID3D11Fence* opened11;
        Gpu.Check(app.Device->OpenSharedResource1(textureHandle, __uuidof<ID3D11Texture2D>(), (void**)&opened), "OpenSharedResource1 (D3D12)");
        Gpu.Check(app.Device->OpenSharedFence(fenceHandle, __uuidof<ID3D11Fence>(), (void**)&opened11), "OpenSharedFence");

        ID3D11Query* done = app.Query(D3D11_QUERY.D3D11_QUERY_EVENT);
        var copyGpu = new GpuTimer(app);
        var copyCpu = new List<double>(2048);
        var with = new List<double>(2048);
        var without = new List<double>(2048);
        ulong value = 0;
        float* color = stackalloc float[4] { 1, 0.5f, 0, 1 };
        for (int i = 0; i < 1200; i++)
        {
            if (i == 200)
            {
                copyGpu.Times.Clear();
                copyCpu.Clear();
                with.Clear();
                without.Clear();
            }

            bool copy = (i & 1) == 0;
            Gpu.Check(allocator->Reset(), "Reset");
            Gpu.Check(list->Reset(allocator, null), "Reset");
            D3D12_RESOURCE_BARRIER to = D3D12_RESOURCE_BARRIER.InitTransition(
                texture,
                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON,
                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RENDER_TARGET
            );
            D3D12_RESOURCE_BARRIER back = D3D12_RESOURCE_BARRIER.InitTransition(
                texture,
                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RENDER_TARGET,
                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON
            );
            list->ResourceBarrier(1, &to);
            list->ClearRenderTargetView(view, color, 0, null);
            list->ResourceBarrier(1, &back);
            Gpu.Check(list->Close(), "Close");
            long start = Stopwatch.GetTimestamp();
            queue->ExecuteCommandLists(1, (ID3D12CommandList**)&list);
            Gpu.Check(queue->Signal(fence, ++value), "Signal");
            if (copy)
            {
                long before = Stopwatch.GetTimestamp();
                Gpu.Check(app.Context->Wait(opened11, value), "Wait");
                _ = SharedTexture.Take(shared.AppMutex, 0, 1000);
                copyGpu.Begin();
                app.Context->CopyResource((ID3D11Resource*)shared.AppTexture, (ID3D11Resource*)opened);
                copyGpu.End();
                Gpu.Check(shared.AppMutex->ReleaseSync(0), "ReleaseSync");
                app.Context->End((ID3D11Asynchronous*)done);
                app.Context->Flush();
                copyCpu.Add(Ms(Stopwatch.GetTimestamp() - before));
                while (!app.Done(done))
                {
                    Thread.SpinWait(20);
                }

                copyGpu.Read();
            }
            else
            {
                while (fence->GetCompletedValue() < value)
                {
                    Thread.SpinWait(20);
                }
            }

            (copy ? with : without).Add(Ms(Stopwatch.GetTimestamp() - start));
        }

        _ = SharedTexture.Take(shared.UiMutex, 0, 1000);
        uint pixel = ui.Pixel(shared.UiTexture, 5, 5);
        _ = shared.UiMutex->ReleaseSync(0);
        Console.WriteLine(
            $"{{\"scene\":\"d3d12\",\"size\":\"{width}x{height}\",{Us("copy_gpu", copyGpu.Times)},{Us("copy_cpu", copyCpu)},{Us("done_with_copy", with)},{Us("done_d3d12_only", without)},\"pixel\":\"{pixel:X8}\"}}"
        );
    }

    public static void Pixels(int width, int height)
    {
        var ui = new Gpu(null, false);
        ID3D11Texture2D* drawn = ui.Texture(width, height, Drawn);
        ID3D11Texture2D*[] upload = new ID3D11Texture2D*[1];
        upload[0] = ui.Texture(
            width,
            height,
            (uint)D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE,
            0,
            D3D11_USAGE.D3D11_USAGE_DYNAMIC,
            (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_WRITE
        );
        ID3D11Query* done = ui.Query(D3D11_QUERY.D3D11_QUERY_EVENT);
        nuint bytes = (nuint)width * (nuint)height * 4;
        byte* pixels = (byte*)NativeMemory.Alloc(bytes);
        byte* second = (byte*)NativeMemory.Alloc(bytes);
        NativeMemory.Fill(pixels, bytes, 0x7F);
        NativeMemory.Fill(second, bytes, 0x7F);
        string[] works = ["update", "dynamic", "memcpy"];
        var gpu = new GpuTimer[works.Length];
        var cpu = new List<double>[works.Length];
        var finished = new List<double>[works.Length];
        for (int k = 0; k < works.Length; k++)
        {
            gpu[k] = new GpuTimer(ui);
            cpu[k] = new List<double>(1024);
            finished[k] = new List<double>(1024);
        }

        for (int i = 0; i < 360; i++)
        {
            for (int k = 0; k < works.Length; k++)
            {
                if (i == 60)
                {
                    gpu[k].Times.Clear();
                    cpu[k].Clear();
                    finished[k].Clear();
                }

                // The app writes the buffer between two frames; its time is not counted.
                NativeMemory.Fill(pixels, bytes, (byte)(i + k));
                long start = Stopwatch.GetTimestamp();
                if (k == 2)
                {
                    Buffer.MemoryCopy(pixels, second, bytes, bytes);
                    cpu[k].Add(Ms(Stopwatch.GetTimestamp() - start));
                    continue;
                }

                gpu[k].Begin();
                if (k == 0)
                {
                    ui.Context->UpdateSubresource((ID3D11Resource*)drawn, 0, null, pixels, (uint)width * 4, 0);
                }
                else
                {
                    D3D11_MAPPED_SUBRESOURCE mapped;
                    Gpu.Check(ui.Context->Map((ID3D11Resource*)upload[0], 0, D3D11_MAP.D3D11_MAP_WRITE_DISCARD, 0, &mapped), "Map");
                    for (int y = 0; y < height; y++)
                    {
                        Buffer.MemoryCopy(
                            pixels + ((nint)y * width * 4),
                            (byte*)mapped.pData + ((nint)y * (nint)mapped.RowPitch),
                            width * 4,
                            width * 4
                        );
                    }

                    ui.Context->Unmap((ID3D11Resource*)upload[0], 0);
                    ui.Context->CopyResource((ID3D11Resource*)drawn, (ID3D11Resource*)upload[0]);
                }

                gpu[k].End();
                ui.Context->End((ID3D11Asynchronous*)done);
                ui.Context->Flush();
                cpu[k].Add(Ms(Stopwatch.GetTimestamp() - start));
                while (!ui.Done(done))
                {
                    Thread.SpinWait(20);
                }

                finished[k].Add(Ms(Stopwatch.GetTimestamp() - start));
                gpu[k].Read();
            }
        }

        for (int k = 0; k < works.Length; k++)
        {
            Console.WriteLine(
                $"{{\"scene\":\"pixels\",\"size\":\"{width}x{height}\",\"way\":\"{works[k]}\",{Us("cpu", cpu[k])},{Us("gpu", gpu[k].Times)},{Us("done", finished[k])}}}"
            );
        }

        NativeMemory.Free(pixels);
        NativeMemory.Free(second);
    }

    // Sleeps to within 2 ms of a time, or until the event, and spins the rest.
    private static void WaitUntil(long time, AutoResetEvent? notice)
    {
        while (true)
        {
            double left = Ms(time - Stopwatch.GetTimestamp());
            if (left <= 0)
            {
                return;
            }

            if (notice is not null && notice.WaitOne(left > 2 ? (int)(left - 1.5) : 0))
            {
                return;
            }

            if (notice is null && left > 2)
            {
                Thread.Sleep((int)(left - 1.5));
            }
            else
            {
                Thread.SpinWait(20);
            }
        }
    }
}
