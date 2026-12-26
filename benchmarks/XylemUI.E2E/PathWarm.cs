using System.Diagnostics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;

namespace XylemUI.E2E;

// Scratch: what the first draw with a shader waits for, and how the wait leaves the UI thread. One process a run.
internal static unsafe class PathWarm
{
    private const int PathKind = (int)PixelKind.Path;
    private const int Kinds = QuadShaderBytecode.PixelKinds;

    private static readonly Process Me = Process.GetCurrentProcess();

    public static int Run(string[] args)
    {
        UiThread.Initialize();
        using var report = new Report("path-warm");
        report.Text("mode", string.Join(' ', args[1..]));
        switch (args[1])
        {
            case "compile":
                Idle(report, args[2], 0);
                break;
            case "idle":
                Idle(report, args[2], int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture));
                break;
            case "twice":
                Twice(report, args[2]);
                break;
            case "second":
                Worker(report, args[2], deferred: false);
                break;
            case "deferred":
                Worker(report, args[2], deferred: true);
                break;
            case "create":
                Create(report, args[2] == "with");
                break;
            case "late":
                Late(report, args[2], int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture));
                break;
            case "window":
                Window(report, args[2], int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture));
                break;
            default:
                return 1;
        }

        return 0;
    }

    private static double Since(long start) => Stopwatch.GetElapsedTime(start).TotalMilliseconds;

    private static double Cpu()
    {
        Me.Refresh();
        return Me.TotalProcessorTime.TotalMilliseconds;
    }

    private static long Private()
    {
        Me.Refresh();
        return Me.PrivateMemorySize64;
    }

    private static void Check(HRESULT result)
    {
        if (result < 0)
        {
            throw new InvalidOperationException($"0x{result.Value:X8}");
        }
    }

    private static D3D11DeviceResources Bare()
    {
        D3D11DeviceResources.Skip = static _ => true;
        return D3D11DeviceResources.CreateOn(D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE, featureLevel10: false);
    }

    // "Main", "StatedPath": a shader of the renderer; "path-NOCOUNT": a variant from a file beside the exe.
    private static byte[] Code(string spec, out bool stated, out bool path)
    {
        if (spec.StartsWith("path", StringComparison.Ordinal))
        {
            path = true;
            stated = spec.StartsWith("path-stated", StringComparison.Ordinal);
            return File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, spec + ".cso"));
        }

        stated = spec.StartsWith("Stated", StringComparison.Ordinal);
        PixelKind kind = Enum.Parse<PixelKind>(stated ? spec[6..] : spec);
        path = kind == PixelKind.Path;
        return QuadShaderBytecode.Pixel(kind, stated).ToArray();
    }

    private static void Write(Report report, string name, (double Draw, double Flush, double Done) time)
    {
        report.Number(name + "_draw_ms", time.Draw);
        report.Number(name + "_flush_ms", time.Flush);
        report.Number(name + "_done_ms", time.Done);
    }

    private static void Idle(Report report, string spec, int wait)
    {
        byte[] code = Code(spec, out bool stated, out bool path);
        using D3D11DeviceResources device = Bare();
        using var probe = new Probe(device, stated, path);
        report.Number("bytes", (long)code.Length);
        long memory = Private();
        double cpu = Cpu();
        report.Number("make_ms", probe.Make(code));
        if (wait > 0)
        {
            Thread.Sleep(wait);
            report.Number("cpu_while_waiting_ms", Cpu() - cpu);
        }

        Write(report, "first", probe.Draw());
        report.Number("cpu_ms", Cpu() - cpu);
        Write(report, "again", probe.Draw());
        report.Number("private_grown", Private() - memory);
    }

    // Two devices of one process, one after the other: whether what the first compiled serves the second.
    private static void Twice(Report report, string spec)
    {
        byte[] code = Code(spec, out bool stated, out bool path);
        using D3D11DeviceResources one = Bare();
        using D3D11DeviceResources two = Bare();
        using var first = new Probe(one, stated, path);
        using var second = new Probe(two, stated, path);
        _ = first.Make(code);
        Write(report, "first", first.Draw());
        report.Number("second_make_ms", second.Make(code));
        Write(report, "second", second.Draw());
    }

    // The shader is made ready on another thread, on a device of its own or in a deferred context of the main one, while the main
    // thread draws a small frame every few ms; then the main device draws with it.
    private static void Worker(Report report, string spec, bool deferred)
    {
        byte[] code = Code(spec, out bool stated, out bool path);
        using D3D11DeviceResources main = Bare();
        using var probe = new Probe(main, stated, path);
        using var other = new Probe(main, stated: false, path: false);
        _ = other.Make(Code("Main", out _, out _));
        _ = other.Draw();
        D3D11_FEATURE_DATA_THREADING threading;
        Check(main.Device->CheckFeatureSupport(D3D11_FEATURE.D3D11_FEATURE_THREADING, &threading, (uint)sizeof(D3D11_FEATURE_DATA_THREADING)));
        report.Number("driver_concurrent_creates", (long)(int)threading.DriverConcurrentCreates);
        report.Number("driver_command_lists", (long)(int)threading.DriverCommandLists);
        long memory = Private();
        double device = 0;
        double ready = 0;
        double record = 0;
        long most = 0;
        ID3D11CommandList* list = null;
        bool done = false;
        var worker = new Thread(() =>
        {
            UiThread.Bypass = true;
            long start = Stopwatch.GetTimestamp();
            if (deferred)
            {
                _ = probe.Make(code);
                ID3D11DeviceContext* context;
                Check(main.Device->CreateDeferredContext(0, &context));
                probe.Record(context);
                record = Since(start);
                ID3D11CommandList* made;
                Check(context->FinishCommandList(false, &made));
                list = made;
                _ = context->Release();
            }
            else
            {
                using D3D11DeviceResources own = Bare();
                device = Since(start);
                using var warm = new Probe(own, stated, path);
                _ = warm.Make(code);
                _ = warm.Draw();
                most = Private();
            }

            ready = Since(start);
            Volatile.Write(ref done, true);
        });
        worker.Start();
        double longest = 0;
        while (!Volatile.Read(ref done))
        {
            longest = Math.Max(longest, other.Draw().Done);
            Thread.Sleep(5);
        }

        worker.Join();
        report.Number("worker_device_ms", device);
        report.Number("worker_record_ms", record);
        report.Number("worker_ms", ready);
        report.Number("longest_frame_meanwhile_ms", longest);
        report.Number("private_grown_most", most - memory);
        report.Number("private_grown", Private() - memory);
        if (deferred)
        {
            long start = Stopwatch.GetTimestamp();
            main.Context->ExecuteCommandList(list, false);
            main.Context->Flush();
            report.Number("execute_ms", Since(start));
            _ = list->Release();
        }
        else
        {
            report.Number("make_ms", probe.Make(code));
        }

        Write(report, "first", probe.Draw());
        Write(report, "again", probe.Draw());
    }

    // The renderer's start as today, with and without the paths' two pixel shaders, and the processor's time of the second after it.
    private static void Create(Report report, bool with)
    {
        if (!with)
        {
            D3D11DeviceResources.Skip = static i => i % Kinds == PathKind;
        }

        double cpu = Cpu();
        long memory = Private();
        long start = Stopwatch.GetTimestamp();
        using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(1920, 1200, useWarp: false);
        report.Number("create_ms", Since(start));
        var list = new DisplayList();
        list.Reset(1);
        list.FillRect(0, 0, 100, 100, Color.FromRgb(0x404040));
        renderer.Draw(list, Color.FromRgb(0x202020));
        _ = renderer.ReadPixel(0, 0);
        report.Number("first_frame_ms", Since(start));
        Thread.Sleep(1000);
        report.Number("cpu_ms", Cpu() - cpu);
        report.Number("private_grown", Private() - memory);
    }

    // A window whose frames hold a box; the first shape comes in frame `at`. The frame clock drives it, as in an app.
    private static void Window(Report report, string shape, int at)
    {
        // warm-deferred and warm-second: the paths' shaders are not made at the start. Frame `at` asks a thread for them; the frames
        // until they are ready draw the box alone, where the renderer would draw painted masks; the next one draws the path with them.
        bool isWarmed = shape.StartsWith("warm", StringComparison.Ordinal);
        if (isWarmed)
        {
            D3D11DeviceResources.Skip = static i => i % Kinds == PathKind;
        }

        using var scene = new Scene("XylemUI E2E path-warm");
        Warmer? warmer = null;
        int switched = -1;
        scene.StartFrameClock();
        PathGeometry triangle = PathGeometry.Parse("M0 0L16 0L0 16Z");
        var list = new DisplayList();
        List<double> renders = [];
        List<double> gaps = [];
        long last = 0;
        int frame = 0;
        Action? step = null;
        step = () =>
        {
            list.Reset(1);
            list.FillRect(20 + (frame % 40), 20, 200, 200, Color.FromRgb(0x404040));
            if (frame >= at)
            {
                if (isWarmed)
                {
                    warmer ??= new Warmer(D3D11DeviceResources.First!, shape == "warm-deferred");
                    if (switched < 0 && warmer.IsReady)
                    {
                        switched = frame;
                    }
                }

                switch (isWarmed && switched >= 0 ? "path" : shape)
                {
                    case "path":
                        list.FillPath(triangle, Color.FromRgb(0xCC3333));
                        break;
                    case "line":
                        list.DrawLine(10, 10, 90, 60, new Stroke(Color.FromRgb(0xCC3333), 2));
                        break;
                    default:
                        break;
                }
            }

            long start = Stopwatch.GetTimestamp();
            if (frame == switched)
            {
                warmer!.Take();
            }

            scene.Renderer.Render(list, scene.Clear, scene.Atlas);
            renders.Add(Since(start));
            if (last != 0)
            {
                gaps.Add(Stopwatch.GetElapsedTime(last, start).TotalMilliseconds);
            }

            last = start;
            scene.Frames.FramePresented();
            if (++frame > (isWarmed ? Math.Max(switched, 0) + (switched < 0 ? 100_000 : 60) : at + 60))
            {
                Win32MessageLoop.Quit();
                return;
            }

            scene.Frames.RequestFrame(step!);
        };
        scene.Frames.RequestFrame(step);
        _ = Win32MessageLoop.Run();
        Scene.StopFrameClock();
        if (isWarmed)
        {
            report.Number("warm_ms", warmer!.Milliseconds);
            report.Number("frames_until_ready", (long)(switched - at));
            report.Number("switch_frame_ms", renders[switched]);
            report.Number("switch_gap_ms", gaps[switched]);
            report.Number("longest_until_ready_ms", renders.Skip(at).Take(switched - at).Max());
            report.Number("longest_gap_until_ready_ms", gaps.Skip(at).Take(switched - at).Max());
            report.Number("frame_after_switch_ms", renders[switched + 1]);
        }

        report.Number("frame_0_ms", renders[0]);
        report.Number("frame_with_shape_ms", renders[at]);
        report.Number("gap_after_ms", gaps[at]);
        report.Number("longest_other_ms", renders.Where((_, i) => i != 0 && i != at).Max());
        report.Number("longest_gap_after_ms", gaps.Skip(at).Max());
    }

    // A window without the paths' shaders. Frame 60 makes them on the UI thread, where the driver may finish them on threads of its own;
    // the frames after it draw the box alone for `wait` ms ("busy"), or no frame comes in that time ("idle"); then one draws a path, and
    // the next one a path in a transform. "query" draws a pixel with each shader in frame 60 too, and asks a query when it is done.
    private static void Late(Report report, string between, int wait)
    {
        D3D11DeviceResources.Skip = static i => i % Kinds == PathKind;
        using var scene = new Scene("XylemUI E2E path-warm");
        scene.StartFrameClock();
        PathGeometry triangle = PathGeometry.Parse("M0 0L16 0L0 16Z");
        var list = new DisplayList();
        double make = 0;
        var tests = new (double Draw, double Flush, double Done)[2];
        double plain = 0;
        double stated = 0;
        double others = 0;
        long made = 0;
        int frame = 0;
        int used = -1;
        Action? step = null;
        step = () =>
        {
            list.Reset(1);
            list.FillRect(20 + (frame % 40), 20, 200, 200, Color.FromRgb(0x404040));
            long start = Stopwatch.GetTimestamp();
            if (frame == 60)
            {
                D3D11DeviceResources device = D3D11DeviceResources.First!;
                var probes = new Probe?[2];
                for (int i = 0; i < 2; i++)
                {
                    var probe = new Probe(device, stated: i == 1, path: true);
                    _ = probe.Make(Code(i == 1 ? "StatedPath" : "Path", out _, out _));
                    probes[i] = probe;
                    device.PixelShaders[PathKind + (i * Kinds)] = probe.Shader;
                }

                make = Since(start);
                for (int i = 0; between == "query" && i < 2; i++)
                {
                    tests[i] = probes[i]!.Draw();
                }

                made = Stopwatch.GetTimestamp();
            }
            else if (made != 0 && used < 0 && Since(made) >= wait)
            {
                used = frame;
            }

            if (used >= 0)
            {
                if (frame > used)
                {
                    list.PushTransform(System.Numerics.Matrix3x2.CreateRotation(0.3f));
                }

                list.FillPath(triangle, Color.FromRgb(0xCC3333));
                if (frame > used)
                {
                    list.Pop();
                }
            }

            scene.Renderer.Render(list, scene.Clear, scene.Atlas);
            double time = Since(start);
            if (used >= 0 && frame == used)
            {
                plain = time;
            }
            else if (used >= 0 && frame == used + 1)
            {
                stated = time;
            }
            else if (frame is not 0 and not 60)
            {
                others = Math.Max(others, time);
            }

            scene.Frames.FramePresented();
            if (frame == 60 && between == "idle")
            {
                Thread.Sleep(wait);
            }

            frame++;
            if (used >= 0 && frame > used + 30)
            {
                Win32MessageLoop.Quit();
                return;
            }

            scene.Frames.RequestFrame(step!);
        };
        scene.Frames.RequestFrame(step);
        _ = Win32MessageLoop.Run();
        Scene.StopFrameClock();
        report.Number("make_both_ms", make);
        if (between == "query")
        {
            Write(report, "test", tests[0]);
            Write(report, "stated_test", tests[1]);
        }

        report.Number("first_path_frame_ms", plain);
        report.Number("first_stated_frame_ms", stated);
        report.Number("longest_other_ms", others);
    }

    // Makes both of the paths' pixel shaders ready on a thread: in deferred contexts of the device, or on a device of its own.
    private sealed class Warmer
    {
        private readonly D3D11DeviceResources _main;
        private readonly bool _deferred;
        private readonly byte[][] _codes = [Code("Path", out _, out _), Code("StatedPath", out _, out _)];
        private readonly nint[] _lists = new nint[2];
        private bool _ready;

        public Warmer(D3D11DeviceResources main, bool deferred)
        {
            _main = main;
            _deferred = deferred;
            new Thread(Make) { IsBackground = true }.Start();
        }

        public bool IsReady => Volatile.Read(ref _ready);

        public double Milliseconds { get; private set; }

        public void Take()
        {
            for (int i = 0; i < 2; i++)
            {
                if (_lists[i] != 0)
                {
                    var list = (ID3D11CommandList*)_lists[i];
                    _main.Context->ExecuteCommandList(list, true);
                    _ = list->Release();
                }
            }
        }

        private void Make()
        {
            UiThread.Bypass = true;
            long start = Stopwatch.GetTimestamp();
            using D3D11DeviceResources? own = _deferred ? null : Bare();
            for (int i = 0; i < 2; i++)
            {
                var probe = new Probe(own ?? _main, stated: i == 1, path: true);
                _ = probe.Make(_codes[i]);
                if (own is null)
                {
                    ID3D11DeviceContext* context;
                    Check(_main.Device->CreateDeferredContext(0, &context));
                    probe.Record(context);
                    ID3D11CommandList* list;
                    Check(context->FinishCommandList(false, &list));
                    _lists[i] = (nint)list;
                    _ = context->Release();
                    _main.PixelShaders[PathKind + (i * Kinds)] = probe.Shader;
                }
                else
                {
                    _ = probe.Draw();
                    probe.Dispose();
                    var made = new Probe(_main, stated: i == 1, path: true);
                    _ = made.Make(_codes[i]);
                    _main.PixelShaders[PathKind + (i * Kinds)] = made.Shader;
                }
            }

            Milliseconds = Since(start);
            Volatile.Write(ref _ready, true);
        }
    }

    // A draw with a shader in a target of the renderer's format, with its states and no buffers: the driver needs the shaders, the
    // blend, and the target's format to finish its code.
    private sealed class Probe : IDisposable
    {
        private readonly D3D11DeviceResources _device;
        private readonly bool _stated;
        private readonly bool _path;
        private readonly ID3D11Texture2D* _texture;
        private readonly ID3D11RenderTargetView* _view;
        private readonly ID3D11Query* _query;
        private ID3D11PixelShader* _shader;

        public Probe(D3D11DeviceResources device, bool stated, bool path)
        {
            _device = device;
            _stated = stated;
            _path = path;
            D3D11_TEXTURE2D_DESC description = default;
            description.Width = 64;
            description.Height = 64;
            description.MipLevels = 1;
            description.ArraySize = 1;
            description.Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM;
            description.SampleDesc.Count = 1;
            description.BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET;
            D3D11_QUERY_DESC asked = default;
            asked.Query = D3D11_QUERY.D3D11_QUERY_EVENT;
            ID3D11Texture2D* texture;
            ID3D11RenderTargetView* view;
            ID3D11Query* query;
            Check(device.Device->CreateTexture2D(&description, null, &texture));
            Check(device.Device->CreateRenderTargetView((ID3D11Resource*)texture, null, &view));
            Check(device.Device->CreateQuery(&asked, &query));
            _texture = texture;
            _view = view;
            _query = query;
        }

        public ID3D11PixelShader* Shader => _shader;

        public double Make(byte[] code)
        {
            long start = Stopwatch.GetTimestamp();
            fixed (byte* bytes = code)
            {
                ID3D11PixelShader* shader;
                Check(_device.Device->CreatePixelShader(bytes, (nuint)code.Length, null, &shader));
                _shader = shader;
            }

            return Since(start);
        }

        public void Record(ID3D11DeviceContext* context)
        {
            ID3D11RenderTargetView* view = _view;
            context->OMSetRenderTargets(1, &view, null);
            float* factor = stackalloc float[4];
            context->OMSetBlendState(_device.Blend, factor, 0xFFFFFFFF);
            D3D11_VIEWPORT viewport = default;
            viewport.Width = 64;
            viewport.Height = 64;
            viewport.MaxDepth = 1;
            context->RSSetViewports(1, &viewport);
            context->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY.D3D_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
            _device.Set(context, _stated, _path);
            context->PSSetShader(_shader, null, 0);
            context->DrawInstanced(4, 1, 0, 0);
        }

        // The draw call, the flush, and until the GPU is done.
        public (double Draw, double Flush, double Done) Draw()
        {
            ID3D11DeviceContext* context = _device.Context;
            long start = Stopwatch.GetTimestamp();
            Record(context);
            double draw = Since(start);
            context->End((ID3D11Asynchronous*)_query);
            context->Flush();
            double flush = Since(start);
            BOOL done = false;
            while (context->GetData((ID3D11Asynchronous*)_query, &done, 4, 0).Value != 0)
            {
                Thread.Sleep(0);
            }

            return (draw, flush, Since(start));
        }

        public void Dispose()
        {
            if (_shader is not null)
            {
                _ = _shader->Release();
            }

            _ = _query->Release();
            _ = _view->Release();
            _ = _texture->Release();
        }
    }
}
