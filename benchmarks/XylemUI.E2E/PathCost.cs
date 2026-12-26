using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Rendering.D3D11;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.E2E;

// The cost of paths (row R5, design §5.0, "How a path is drawn"), without a window: a texture of 1,920 x 1,200 on the hardware's device,
// or on WARP with --warp. The scenes are those the design's table measured with the spike, drawn with the public commands:
//   line-1000, line-10000    a polyline 1.5 wide over 1,200 x 450, whose points all change in each frame
//   area-10000               the area under it, and the line over it, the same
//   links                    500 boxes, and between them 500 curves 1.5 wide that all change in each frame
//   icons                    200 shapes of 20 x 20 with a hole, which do not change
//   icons-moving             the same, moved by a part of a pixel in each frame
//   none                     500 boxes and no path
//   cards-1, -10, -100       cards of ten boxes, each cut to a ticket with a round bite on two sides (a layer each)
//   nested-10, scrolled-10   ten cards cut to a star inside the ticket too; ten whose boxes move in each frame
//   plain-1, -10, -100       the cards of cards-N, not cut
//   shade-10, -100           cards that are one ticket filled, over its shadow of a blur of 16 (three layers each)
//   shade-wide               one ticket of 1,440 x 880 over its shadow of a blur of 64
//   bare-10, -100, -wide     the cards of shade-N, without a shadow
//   curves, curves-turned    500 cells with a dashed line, an ellipse, an arc, and a sector, and no path; each cell turned
//   boxes, boxes-turned      500 rounded boxes with a border and a shadow, and no path; each turned (Issue #1886)
// With -gradient after the name, the paths and the curves of the scene are painted with a gradient of two colors.
// A frame is timed in three parts: the points (the app's work), the list (the commands), and the draw (the renderer's CPU work, with the
// cells of the shapes that changed); the GPU's time is from its own clock. With each the median and the 95th percentile, the bytes a
// frame allocates, and the bytes of the cells kept. Before the frames, the draw of the first path of the process is timed, for which the
// driver may finish the paths' shaders, and that of the first one in a clip; each is drawn again, to tell what the first cost more.
// `paths machine` writes what the figures of another computer need: its GPUs in their order, each with its driver, whether it runs on its
// battery, its processor, and its screens. --adapter takes one of those GPUs. Neither writes a name of the computer, of its user, or a path.
internal static unsafe class PathCost
{
    private const int Warm = 60;

    public static int Run(string scene, int frames, bool warp, int adapter)
    {
        if (scene == "machine")
        {
            return Machine();
        }

        UiThread.Initialize();
        using var report = new Report("paths");
        report.Text("scene", scene);
        report.Text("device", warp ? "warp" : "hardware");
        using ComPtr<IDXGIAdapter1> gpu1 = adapter < 0 ? default : Adapter(adapter);
        if (gpu1.Get() is not null)
        {
            report.Text("gpu", Name(gpu1.Get(), out _));
        }

        using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(1920, 1200, warp, (IDXGIAdapter*)gpu1.Get());
        renderer.StartMeasuringFrames();
        var list = new DisplayList();
        TimeFirstPaths(report, renderer, list);
        var shapes = new Shapes(scene);
        List<double> points = [];
        List<double> writes = [];
        List<double> draws = [];
        List<double> gpu = [];
        long bytes = 0;
        for (int frame = 0; frame < Warm + frames; frame++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            shapes.Update(frame);
            long updated = Stopwatch.GetTimestamp();
            list.Reset(1);
            shapes.Write(list, frame);
            long written = Stopwatch.GetTimestamp();
            renderer.Draw(list, Color.FromRgb(0x202020));
            long drawn = Stopwatch.GetTimestamp();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            // A pixel read waits for the GPU; then the frame's queries are ready.
            _ = renderer.ReadPixel(0, 0);
            double time = 0;
            while (renderer.TryReadGpuMilliseconds(out double read))
            {
                time = read;
            }

            if (frame >= Warm)
            {
                points.Add(Stopwatch.GetElapsedTime(start, updated).TotalMilliseconds);
                writes.Add(Stopwatch.GetElapsedTime(updated, written).TotalMilliseconds);
                draws.Add(Stopwatch.GetElapsedTime(written, drawn).TotalMilliseconds);
                gpu.Add(time);
                bytes += allocated;
            }
        }

        Write(report, "points_ms", points);
        Write(report, "list_ms", writes);
        Write(report, "draw_ms", draws);
        Write(report, "gpu_ms", gpu);
        report.Number("bytes_per_frame", (double)bytes / frames);
        report.Number("draw_calls", (long)renderer.LastDrawCount);
        report.Number("layers", (long)renderer.LayerCount);
        report.Number("layers_refused", (long)renderer.LayersRefused);
        report.Number("cells", (long)PathCellBuilder.Shared.CellCount);
        report.Number("edges", (long)PathCellBuilder.Shared.EdgeCount);
        report.Number("kept_bytes", PathCellBuilder.Shared.Bytes);
        return 0;
    }

    // The first frame draws a rectangle in a clip and no path, so that the shaders of the other commands are there.
    private static void TimeFirstPaths(Report report, D3D11Renderer renderer, DisplayList list)
    {
        PathGeometry triangle = PathGeometry.Parse("M0 0L16 0L0 16Z");
        _ = Draw(path: false, clipped: true);
        report.Number("first_path_ms", Draw(path: true, clipped: false));
        report.Number("second_path_ms", Draw(path: true, clipped: false));
        report.Number("first_path_in_clip_ms", Draw(path: true, clipped: true));
        report.Number("second_path_in_clip_ms", Draw(path: true, clipped: true));

        double Draw(bool path, bool clipped)
        {
            list.Reset(1);
            if (clipped)
            {
                list.PushClip(0, 0, 12, 12, default);
            }

            list.FillRect(0, 0, 16, 16, Color.FromRgb(0x404040));
            if (path)
            {
                list.FillPath(triangle, Color.FromRgb(0xCC3333));
            }

            if (clipped)
            {
                list.Pop();
            }

            long start = Stopwatch.GetTimestamp();
            renderer.Draw(list, Color.FromRgb(0x202020));
            double time = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

            // Waits for the GPU, so that the next draw starts on an idle one, and takes the frame's times off the queue.
            _ = renderer.ReadPixel(0, 0);
            while (renderer.TryReadGpuMilliseconds(out _)) { }

            return time;
        }
    }

    // Writes the computer's parts, and returns the number of its GPUs.
    private static int Machine()
    {
        int count = 0;
        for (; ; count++)
        {
            using ComPtr<IDXGIAdapter1> adapter = Adapter(count);
            if (adapter.Get() is null)
            {
                break;
            }

            string name = Name(adapter.Get(), out DXGI_ADAPTER_DESC1 description);
            LARGE_INTEGER version;
            Guid device = IID.IID_IDXGIDevice;
            string driver =
                adapter.Get()->CheckInterfaceSupport(&device, &version) >= 0
                    ? $"{(version.QuadPart >> 48) & 0xFFFF}.{(version.QuadPart >> 32) & 0xFFFF}.{(version.QuadPart >> 16) & 0xFFFF}.{version.QuadPart & 0xFFFF}"
                    : "unknown";
            Console.WriteLine(
                $"gpu {count}: {name}, driver {driver}, own memory {(long)description.DedicatedVideoMemory >> 20} MiB, shared memory {(long)description.SharedSystemMemory >> 20} MiB"
            );
        }

        for (uint i = 0; ; i++)
        {
            DISPLAY_DEVICEW screen = new() { cb = (uint)sizeof(DISPLAY_DEVICEW) };
            if (!EnumDisplayDevicesW(null, i, &screen, 0))
            {
                break;
            }

            DEVMODEW mode = new() { dmSize = (ushort)sizeof(DEVMODEW) };
            if (EnumDisplaySettingsW((char*)&screen.DeviceName, uint.MaxValue, &mode))
            {
                Console.WriteLine(
                    $"screen: {mode.dmPelsWidth} x {mode.dmPelsHeight}, {mode.dmDisplayFrequency} Hz, on {new string((char*)&screen.DeviceString)}"
                );
            }
        }

        object? processor = Microsoft.Win32.Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
            "ProcessorNameString",
            null
        );
        SYSTEM_POWER_STATUS power;
        bool onBattery = GetSystemPowerStatus(&power) && power.ACLineStatus == 0;
        Console.WriteLine($"processor: {processor ?? "unknown"}, {Environment.ProcessorCount} threads");
        Console.WriteLine($"power: {(onBattery ? "battery" : "mains")}");
        Console.WriteLine($"windows: {Environment.OSVersion.Version}");
        return count;
    }

    // The GPU at a place among those that are not software, or null past the last.
    private static ComPtr<IDXGIAdapter1> Adapter(int index)
    {
        using ComPtr<IDXGIFactory1> factory = default;
        Marshal.ThrowExceptionForHR(CreateDXGIFactory1(__uuidof<IDXGIFactory1>(), (void**)factory.GetAddressOf()));
        for (uint i = 0; ; i++)
        {
            ComPtr<IDXGIAdapter1> adapter = default;
            if (factory.Get()->EnumAdapters1(i, adapter.GetAddressOf()) < 0)
            {
                return default;
            }

            _ = Name(adapter.Get(), out DXGI_ADAPTER_DESC1 description);
            if ((description.Flags & (uint)DXGI_ADAPTER_FLAG.DXGI_ADAPTER_FLAG_SOFTWARE) == 0 && index-- == 0)
            {
                return adapter;
            }

            adapter.Dispose();
        }
    }

    private static string Name(IDXGIAdapter1* adapter, out DXGI_ADAPTER_DESC1 description)
    {
        DXGI_ADAPTER_DESC1 read;
        Marshal.ThrowExceptionForHR(adapter->GetDesc1(&read));
        description = read;
        return new string((char*)&read.Description);
    }

    private static void Write(Report report, string name, List<double> values)
    {
        values.Sort();
        report.Number(name, Report.Percentile(values, 0.5));
        report.Number(name + "_p95", Report.Percentile(values, 0.95));
    }

    private sealed class Shapes
    {
        private const int Links = 500;
        private const int Icons = 200;

        private static readonly Color Ink = Color.FromRgb(0x60A0F0);
        private static readonly Color Box = Color.FromRgb(0x806040);
        private static readonly Color Fill = Color.FromRgb(0x203050);

        private readonly string _scene;
        private readonly Paint _ink = Ink;
        private readonly Paint _fill = Fill;
        private readonly PathBuilder _builder = new();
        private readonly PathGeometry[] _paths;
        private readonly int _cards;
        private readonly int _shaded;

        public Shapes(string scene)
        {
            const string Gradient = "-gradient";
            if (scene.EndsWith(Gradient, StringComparison.Ordinal))
            {
                scene = scene[..^Gradient.Length];
                _ink = _fill = GradientBrush.Linear(90, [new(0, Color.FromRgb(0xE02020)), new(1, Color.FromRgb(0x2040E0))]);
            }

            _scene = scene;
            _cards = scene is "cards-1" or "cards-10" or "cards-100" or "plain-1" or "plain-10" or "plain-100" or "nested-10" or "scrolled-10"
                ? int.Parse(scene.AsSpan(scene.IndexOf('-') + 1), CultureInfo.InvariantCulture)
                : 0;
            _shaded = scene switch
            {
                "shade-10" or "bare-10" => 10,
                "shade-100" or "bare-100" => 100,
                "shade-wide" or "bare-wide" => 1,
                _ => 0,
            };
            _paths = scene switch
            {
                _ when _cards > 0 => [Ticket(), PathGeometry.Parse("M90 0L142 110L6 42L174 42L38 110Z")],
                "line-1000" or "line-10000" => [new PathGeometry()],
                "area-10000" => [new PathGeometry(), new PathGeometry()],
                "links" => [.. Enumerable.Range(0, Links).Select(static _ => new PathGeometry())],
                "icons" or "icons-moving" => [.. Enumerable.Range(0, Icons).Select(Icon)],
                "none" or "curves" or "curves-turned" or "boxes" or "boxes-turned" => [],
                _ when _shaded > 0 => [Ticket()],
                _ => throw new ArgumentException($"There is no scene {scene}.", nameof(scene)),
            };
        }

        public void Update(int frame)
        {
            switch (_scene)
            {
                case "line-1000":
                    Series(frame, 1_000, _paths[0]);
                    break;
                case "line-10000":
                    Series(frame, 10_000, _paths[0]);
                    break;
                case "area-10000":
                    Series(frame, 10_000, _paths[0]);
                    _builder.LineTo(1200, 450).LineTo(0, 450).Close().BuildInto(_paths[1]);
                    break;
                case "links":
                    for (int i = 0; i < Links; i++)
                    {
                        float dip = 60 + (10 * MathF.Sin((frame * 0.05f) + i));
                        _builder.Reset();
                        _builder.MoveTo(0, 0).QuadTo(40, 0, 50, dip / 2).QuadTo(60, dip, 100, dip).BuildInto(_paths[i]);
                    }

                    break;
            }
        }

        public void Write(DisplayList list, int frame)
        {
            switch (_scene)
            {
                case { } when _cards > 0:
                    for (int i = 0; i < _cards; i++)
                    {
                        Card(list, i, frame);
                    }

                    break;
                case { } when _shaded > 0:
                    for (int i = 0; i < _shaded; i++)
                    {
                        Shaded(list, i);
                    }

                    break;
                case "none" or "links":
                    for (int i = 0; i < Links; i++)
                    {
                        float x = (i % 25) * 74;
                        float y = (i / 25) * 56;
                        if (_paths.Length > 0)
                        {
                            list.PushTransform(Matrix3x2.CreateTranslation(x + 10.5f, y + 10.5f));
                            list.DrawPath(_paths[i], new Stroke(_ink, 1.5f));
                            list.Pop();
                        }

                        list.FillRect(x + 30, y + 20, 40, 24, Box);
                    }

                    break;
                case "curves" or "curves-turned" or "boxes" or "boxes-turned":
                    for (int i = 0; i < Links; i++)
                    {
                        Shape(list, (i % 25) * 74, (i / 25) * 56);
                    }

                    break;
                case "icons" or "icons-moving":
                    float moved = _scene == "icons" ? 0 : (frame % 97) * 0.37f;
                    for (int i = 0; i < Icons; i++)
                    {
                        list.PushTransform(Matrix3x2.CreateTranslation(20.3f + ((i % 20) * 40) + moved, 20.6f + ((i / 20) * 40)));
                        list.FillPath(_paths[i], _ink);
                        list.Pop();
                    }

                    break;
                default:
                    list.PushTransform(Matrix3x2.CreateTranslation(200, 200));
                    if (_paths.Length > 1)
                    {
                        list.FillPath(_paths[1], _fill);
                    }

                    list.DrawPath(_paths[0], new Stroke(_ink, 1.5f));
                    list.Pop();
                    break;
            }
        }

        private void Card(DisplayList list, int index, int frame)
        {
            list.PushTransform(Matrix3x2.CreateTranslation(8.3f + ((index % 10) * 190), 6.6f + ((index / 10) * 118)));
            int clips = _scene[0] switch
            {
                'p' => 0,
                'n' => 2,
                _ => 1,
            };
            for (int clip = 0; clip < clips; clip++)
            {
                list.PushClip(_paths[clip]);
            }

            float moved = _scene[0] == 's' ? frame % 20 : 0;
            list.FillRect(0, 0, 180, 110, Fill);
            for (int row = 0; row < 9; row++)
            {
                list.FillRect(10, 6 + (row * 12) - moved, 160, 9, Box);
            }

            for (int clip = 0; clip <= clips; clip++)
            {
                list.Pop();
            }
        }

        private void Shaded(DisplayList list, int index)
        {
            bool isWide = _shaded == 1;
            list.PushTransform(
                isWide
                    ? Matrix3x2.CreateScale(8) * Matrix3x2.CreateTranslation(200.3f, 120.6f)
                    : Matrix3x2.CreateTranslation(8.3f + ((index % 10) * 190), 6.6f + ((index / 10) * 118))
            );
            if (_scene[0] == 's')
            {
                list.DrawShadow(_paths[0], new PathShadow(new Color(0, 0, 0, 0x80), new Vector2(0, isWide ? 2 : 4), isWide ? 8 : 16));
            }

            list.FillPath(_paths[0], Fill);
            list.Pop();
        }

        // A box, or a line and three curves, in a cell of 74 by 56, turned about the cell's middle in the turned scenes.
        private void Shape(DisplayList list, float x, float y)
        {
            bool turned = _scene.EndsWith("-turned", StringComparison.Ordinal);
            if (turned)
            {
                list.PushTransform(Matrix3x2.CreateRotation(0.2f, new Vector2(x + 37, y + 28)));
            }

            if (_scene.StartsWith("boxes", StringComparison.Ordinal))
            {
                list.DrawShadow(x + 10, y + 8, 54, 40, new CornerRadii(8), new BoxShadow(Ink, new Vector2(0, 2), 4));
                list.FillRect(x + 10, y + 8, 54, 40, Box, new CornerRadii(8), new Border(new BorderWidths(1), Ink));
            }
            else
            {
                list.DrawLine(x + 4, y + 6, x + 70, y + 10, new Stroke(_ink, 2, LineCap.Round, new Dash(6, 4)));
                list.DrawEllipse(x + 16, y + 32, 12, 16, new Stroke(_ink, 2));
                list.DrawArc(x + 40, y + 32, 10, 20, 250, new Stroke(_ink, 3, LineCap.Round));
                list.FillSector(x + 62, y + 32, 10, 30, 270, _fill);
            }

            if (turned)
            {
                list.Pop();
            }
        }

        // A card of 180 by 110 with a half circle taken out of its left and its right side.
        private PathGeometry Ticket() =>
            _builder
                .MoveTo(0, 0)
                .LineTo(180, 0)
                .LineTo(180, 43)
                .ArcTo(12, 12, 0, false, false, 180, 67)
                .LineTo(180, 110)
                .LineTo(0, 110)
                .LineTo(0, 67)
                .ArcTo(12, 12, 0, false, false, 0, 43)
                .Close()
                .Build();

        // Two slow waves, and noise that differs for each point and moves with the frame.
        private void Series(int frame, int count, PathGeometry path)
        {
            _builder.Reset();
            for (int i = 0; i < count; i++)
            {
                uint hash = (uint)(i + frame) * 2654435761u;
                float noise = ((hash >> 16) / 65535f) - 0.5f;
                float t = (float)(i + frame) / (count - 1);
                float x = 1200f * i / (count - 1);
                float y = 225 - (120 * MathF.Sin(t * 9)) - (50 * MathF.Sin(t * 31)) - (60 * noise);
                _ = i == 0 ? _builder.MoveTo(x, y) : _builder.LineTo(x, y);
            }

            _builder.BuildInto(path);
        }

        // A waved ring of 5 to 9 lobes, with a round hole turned the other way.
        private PathGeometry Icon(int index)
        {
            int lobes = 5 + (index % 5);
            int n = lobes * 2;
            _builder.Reset();
            Vector2 At(int i)
            {
                float radius = 10 * (1 + ((i & 1) == 0 ? 0.12f : -0.12f));
                return new Vector2(12) + (new Vector2(MathF.Sin(MathF.Tau * i / n), -MathF.Cos(MathF.Tau * i / n)) * radius);
            }

            Vector2 start = (At(n - 1) + At(0)) / 2;
            _ = _builder.MoveTo(start.X, start.Y);
            for (int i = 0; i < n; i++)
            {
                Vector2 end = (At(i) + At((i + 1) % n)) / 2;
                _ = _builder.QuadTo(At(i).X, At(i).Y, end.X, end.Y);
            }

            return _builder.Close().ArcAround(12, 12, 4.5f, 4.5f, 0, -360).Close().Build();
        }
    }
}
