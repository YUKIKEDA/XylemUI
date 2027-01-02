using System.Diagnostics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.D3D_DRIVER_TYPE;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.E2E;

// Startup to the screen (design §11.3, the startup target; M1a review): the desktop image the compositor presents to the display
// (Desktop Duplication, IDXGIOutputDuplication), read at the scene's marker in the app's window, with the time the compositor
// presented that image (DXGI_OUTDUPL_FRAME_INFO.LastPresentTime, the performance counter). The window must not be covered:
// measure.ps1 minimizes every other window first, and a window over the marker's point stops the watch (row M1c). The process is
// made per-monitor DPI aware so that the window's client position and the desktop image use the same pixels.
internal static unsafe class DisplayWatch
{
    // Launches XylemUI.E2E's own scene and returns the milliseconds from just before the launch to the compositor's present of the
    // first desktop image that shows the marker, or null after 10 s.
    public static double? LaunchToMarkerOnScreen(string app, string arguments, out Process process) =>
        LaunchToMarkerOnScreen(app, arguments, out process, out _, out _);

    // The same, also giving the performance counter of that present and the output it was seen on (\\.\DISPLAYn, null when it was
    // not seen). The marker is read at (x, y) of the client area, in physical
    // pixels: (20, 20), inside the scene's marker, unless another app's marker is elsewhere (app-startup). With `logical`, (x, y)
    // is in logical pixels and is read at the physical pixel that holds it at the window's DPI (GetDpiForWindow, read with each
    // desktop image, since the window can move to a monitor of another scale): a point inside a control that is not at the
    // client area's corner moves with the scale (row M1c). Every output of every adapter is duplicated before the launch, and the
    // marker is read on the one that holds the point: an app that places its own window (XylemUI.E2E, on MonitorChoice's
    // monitor) and one that Windows places (the other frameworks' apps, on the primary monitor) can open on different outputs, and
    // with a second monitor the adapter's first output was not the one the app opened on (2026-12-26, row M1b: "The app's window
    // (285, 314) is not on the duplicated output (-1920, 156, 0, 1236)"). An output is duplicated before the launch, not when the
    // window shows, so that the first desktop image with the marker is one the duplication saw presented.
    public static double? LaunchToMarkerOnScreen(
        string app,
        string arguments,
        out Process process,
        out long presentQpc,
        out string? seenOn,
        int x = 20,
        int y = 20,
        bool logical = false
    )
    {
        presentQpc = 0;
        seenOn = null;
        _ = SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

        List<Watched> outputs = DuplicateAll();
        try
        {
            long launched = Stopwatch.GetTimestamp();

            // The app's standard output is read and dropped, so that a child that prints (startup-child) does not mix its lines
            // into this process's report.
            process = Process.Start(new ProcessStartInfo(app, arguments) { UseShellExecute = false, RedirectStandardOutput = true })!;
            process.OutputDataReceived += (_, _) => { };
            process.BeginOutputReadLine();
            try
            {
                HWND window = HWND.NULL;
                while (Stopwatch.GetElapsedTime(launched).TotalSeconds < 10)
                {
                    foreach (Watched watched in outputs)
                    {
                        if (window == HWND.NULL)
                        {
                            process.Refresh();
                            window = (HWND)process.MainWindowHandle;
                        }

                        if (Read(watched, outputs, window, x, y, logical) is long present)
                        {
                            presentQpc = present;
                            seenOn = watched.Name;
                            return Stopwatch.GetElapsedTime(launched, presentQpc).TotalMilliseconds;
                        }
                    }
                }

                return null;
            }
            catch (Exception watchError)
            {
                // A throw leaves the caller without the process, so the launched app is ended here (M1a review). Kill did not
                // throw for a process that had exited (.NET 10.0.13), but its documentation names a Win32Exception for one that
                // is exiting; the watch's exception then comes first (.cursor/rules/csharp.mdc).
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception killError)
                {
                    throw new AggregateException(watchError, killError);
                }

                throw;
            }
        }
        finally
        {
            foreach (Watched watched in outputs)
            {
                watched.Dispose();
            }
        }
    }

    // Waits up to 1 ms for the output's next desktop image and, when it is new and the window's point lies on this output, reads
    // the point there: the present's performance counter when it shows the marker, else null. A point on no output throws.
    private static long? Read(Watched watched, List<Watched> outputs, HWND window, int x, int y, bool logical)
    {
        DXGI_OUTDUPL_FRAME_INFO info;
        IDXGIResource* resource;
        HRESULT result = watched.Duplication->AcquireNextFrame(1, &info, &resource);
        if (result == DXGI.DXGI_ERROR_WAIT_TIMEOUT)
        {
            return null;
        }

        ThrowIfFailed(result);
        try
        {
            if (window == HWND.NULL || info.LastPresentTime.QuadPart == 0)
            {
                return null;
            }

            var point = logical ? PhysicalPoint(x, y, GetDpiForWindow(window)) : new POINT { x = x, y = y };
            _ = ClientToScreen(window, &point);
            Watched? holder = null;
            foreach (Watched output in outputs)
            {
                if (output.Holds(point))
                {
                    holder = output;
                    break;
                }
            }

            if (holder is null)
            {
                throw new InvalidOperationException(
                    $"The app's window ({point.x}, {point.y}) is on no output; the outputs are {string.Join(", ", outputs.Select(output => output.Describe()))}."
                );
            }

            if (holder != watched)
            {
                return null;
            }

            // A window over the point would hide the marker for the whole run (bench.mdc: a condition the scene depends on is read
            // back in every run). Launched by a harness that was not in the foreground, Todo's window opened on the measuring
            // machine under another app's window and was not the foreground window; in a run with a diagnostic, the hit test at
            // the point gave that window and the pixel there did not change for 10 s. All three runs of the first check were
            // counted as missed (row M1c, Issue #947).
            if (GetAncestor(WindowFromPoint(point), GA.GA_ROOT) != window)
            {
                throw new InvalidOperationException(
                    $"Another window covers the app's window at the marker's point ({point.x}, {point.y}) on the screen; minimize the other windows first, as benchmarks/compare/measure.ps1 does."
                );
            }

            point.x -= watched.Desktop.left;
            point.y -= watched.Desktop.top;
            ID3D11Texture2D* image;
            ThrowIfFailed(resource->QueryInterface(__uuidof<ID3D11Texture2D>(), (void**)&image));
            var box = new D3D11_BOX(point.x, point.y, 0, point.x + 1, point.y + 1, 1);
            watched.Context->CopySubresourceRegion((ID3D11Resource*)watched.Pixel, 0, 0, 0, 0, (ID3D11Resource*)image, 0, &box);
            _ = image->Release();
            D3D11_MAPPED_SUBRESOURCE mapped;
            ThrowIfFailed(watched.Context->Map((ID3D11Resource*)watched.Pixel, 0, D3D11_MAP.D3D11_MAP_READ, 0, &mapped));
            uint bgra = *(uint*)mapped.pData;
            watched.Context->Unmap((ID3D11Resource*)watched.Pixel, 0);

            // B8G8R8A8 in memory is 0xAARRGGBB as a little-endian uint; the marker is RGB 0x33, 0x66, 0xCC.
            return (bgra & 0x00FFFFFF) == 0x003366CC ? info.LastPresentTime.QuadPart : null;
        }
        finally
        {
            _ = resource->Release();
            _ = watched.Duplication->ReleaseFrame();
        }
    }

    // Reads points of a window from each desktop image with something new, until `stop`; the points are from `origin` on the desktop.
    internal static void ReadPixels(POINT origin, (int X, int Y)[] points, Func<bool> stop, Action<uint[]> read)
    {
        List<Watched> outputs = DuplicateAll();
        try
        {
            Watched watched = outputs.Find(output => output.Holds(origin)) ?? throw new InvalidOperationException("The window is on no output.");
            var pixels = new uint[points.Length];
            while (!stop())
            {
                DXGI_OUTDUPL_FRAME_INFO info;
                IDXGIResource* resource;
                HRESULT result = watched.Duplication->AcquireNextFrame(100, &info, &resource);
                if (result == DXGI.DXGI_ERROR_WAIT_TIMEOUT)
                {
                    continue;
                }

                ThrowIfFailed(result);
                if (info.LastPresentTime.QuadPart != 0)
                {
                    // All points from one image: the duplication holds it until ReleaseFrame.
                    ID3D11Texture2D* image;
                    ThrowIfFailed(resource->QueryInterface(__uuidof<ID3D11Texture2D>(), (void**)&image));
                    for (int i = 0; i < points.Length; i++)
                    {
                        int x = origin.x - watched.Desktop.left + points[i].X;
                        int y = origin.y - watched.Desktop.top + points[i].Y;
                        var box = new D3D11_BOX(x, y, 0, x + 1, y + 1, 1);
                        watched.Context->CopySubresourceRegion((ID3D11Resource*)watched.Pixel, 0, 0, 0, 0, (ID3D11Resource*)image, 0, &box);
                        D3D11_MAPPED_SUBRESOURCE mapped;
                        ThrowIfFailed(watched.Context->Map((ID3D11Resource*)watched.Pixel, 0, D3D11_MAP.D3D11_MAP_READ, 0, &mapped));
                        pixels[i] = *(uint*)mapped.pData;
                        watched.Context->Unmap((ID3D11Resource*)watched.Pixel, 0);
                    }

                    _ = image->Release();
                    read(pixels);
                }

                _ = resource->Release();
                _ = watched.Duplication->ReleaseFrame();
            }
        }
        finally
        {
            foreach (Watched output in outputs)
            {
                output.Dispose();
            }
        }
    }

    // Every output of every adapter that is part of the desktop, each duplicated with a device of its own adapter (an output's
    // duplication needs a device of the adapter it is on), with a staging texture of one pixel to read the marker's point into.
    private static List<Watched> DuplicateAll()
    {
        var outputs = new List<Watched>();
        IDXGIFactory1* factory = null;
        try
        {
            ThrowIfFailed(CreateDXGIFactory1(__uuidof<IDXGIFactory1>(), (void**)&factory));
            IDXGIAdapter1* adapter;
            for (uint a = 0; factory->EnumAdapters1(a, &adapter) != DXGI.DXGI_ERROR_NOT_FOUND; a++)
            {
                try
                {
                    IDXGIOutput* output;
                    for (uint o = 0; adapter->EnumOutputs(o, &output) != DXGI.DXGI_ERROR_NOT_FOUND; o++)
                    {
                        try
                        {
                            DXGI_OUTPUT_DESC description;
                            ThrowIfFailed(output->GetDesc(&description));
                            if (description.AttachedToDesktop != BOOL.FALSE)
                            {
                                outputs.Add(Watched.Make((IDXGIAdapter*)adapter, output, description));
                            }
                        }
                        finally
                        {
                            _ = output->Release();
                        }
                    }
                }
                finally
                {
                    _ = adapter->Release();
                }
            }
        }
        catch
        {
            foreach (Watched watched in outputs)
            {
                watched.Dispose();
            }

            throw;
        }
        finally
        {
            if (factory is not null)
            {
                _ = factory->Release();
            }
        }

        return outputs.Count > 0 ? outputs : throw new InvalidOperationException("No adapter has an output on the desktop.");
    }

    // The duplication of the adapter's output named `outputName` (its first output when null), and where that output is on the
    // desktop.
    internal static IDXGIOutputDuplication* Duplicate(ID3D11Device* device, string? outputName, out RECT desktop)
    {
        IDXGIDevice* dxgiDevice;
        ThrowIfFailed(device->QueryInterface(__uuidof<IDXGIDevice>(), (void**)&dxgiDevice));
        IDXGIAdapter* adapter;
        ThrowIfFailed(dxgiDevice->GetAdapter(&adapter));
        IDXGIOutput* output = null;
        DXGI_OUTPUT_DESC description = default;
        var names = new List<string>();
        for (uint i = 0; output is null; i++)
        {
            IDXGIOutput* candidate;
            HRESULT found = adapter->EnumOutputs(i, &candidate);
            if (found == DXGI.DXGI_ERROR_NOT_FOUND)
            {
                _ = adapter->Release();
                _ = dxgiDevice->Release();
                throw new InvalidOperationException($"The adapter has no output {outputName}; its outputs are {string.Join(", ", names)}.");
            }

            ThrowIfFailed(found);
            ThrowIfFailed(candidate->GetDesc(&description));
            string name = new((char*)&description.DeviceName);
            names.Add(name);
            if (outputName is null || name == outputName)
            {
                output = candidate;
            }
            else
            {
                _ = candidate->Release();
            }
        }

        desktop = description.DesktopCoordinates;
        IDXGIOutput1* output1;
        ThrowIfFailed(output->QueryInterface(__uuidof<IDXGIOutput1>(), (void**)&output1));
        IDXGIOutputDuplication* duplication;
        ThrowIfFailed(output1->DuplicateOutput((IUnknown*)device, &duplication));
        _ = output1->Release();
        _ = output->Release();
        _ = adapter->Release();
        _ = dxgiDevice->Release();
        return duplication;
    }

    // The physical pixel that holds the logical point (x, y) at `dpi` (96 is 100 %). The product is a long (int times uint), and
    // the division rounds down, so that a point left of or above the client area also gets the pixel that holds it (PR #1030's
    // review).
    internal static POINT PhysicalPoint(int x, int y, uint dpi) => new() { x = Floor(x, dpi), y = Floor(y, dpi) };

    private static int Floor(int value, uint dpi) => (int)Math.Floor(value * (long)dpi / 96.0);

    // One duplicated output: its device, made on the output's adapter, the duplication, the one-pixel staging texture, and where the
    // output is on the desktop.
    private sealed class Watched : IDisposable
    {
        private Watched(string name, RECT desktop) => (Name, Desktop) = (name, desktop);

        public string Name { get; }

        public RECT Desktop { get; }

        public ID3D11Device* Device { get; private set; }

        public ID3D11DeviceContext* Context { get; private set; }

        public IDXGIOutputDuplication* Duplication { get; private set; }

        public ID3D11Texture2D* Pixel { get; private set; }

        public static Watched Make(IDXGIAdapter* adapter, IDXGIOutput* output, DXGI_OUTPUT_DESC description)
        {
            var watched = new Watched(new string((char*)&description.DeviceName), description.DesktopCoordinates);
            try
            {
                D3D_FEATURE_LEVEL level = D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0;
                ID3D11Device* device;
                ID3D11DeviceContext* context;

                // A device on a given adapter takes the unknown driver type (D3D11CreateDevice's remarks).
                ThrowIfFailed(
                    D3D11CreateDevice(adapter, D3D_DRIVER_TYPE_UNKNOWN, HMODULE.NULL, 0, &level, 1, D3D11.D3D11_SDK_VERSION, &device, null, &context)
                );
                watched.Device = device;
                watched.Context = context;
                IDXGIOutput1* output1;
                ThrowIfFailed(output->QueryInterface(__uuidof<IDXGIOutput1>(), (void**)&output1));
                IDXGIOutputDuplication* duplication;
                HRESULT duplicated = output1->DuplicateOutput((IUnknown*)device, &duplication);
                _ = output1->Release();
                if (duplicated < 0)
                {
                    throw new InvalidOperationException($"Desktop Duplication of {watched.Describe()} failed: 0x{(uint)duplicated:X8}.");
                }

                watched.Duplication = duplication;
                var texture = new D3D11_TEXTURE2D_DESC
                {
                    Width = 1,
                    Height = 1,
                    MipLevels = 1,
                    ArraySize = 1,
                    Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                    SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
                    Usage = D3D11_USAGE.D3D11_USAGE_STAGING,
                    CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ,
                };
                ID3D11Texture2D* pixel;
                ThrowIfFailed(device->CreateTexture2D(&texture, null, &pixel));
                watched.Pixel = pixel;
                return watched;
            }
            catch
            {
                watched.Dispose();
                throw;
            }
        }

        public bool Holds(POINT point) => point.x >= Desktop.left && point.y >= Desktop.top && point.x < Desktop.right && point.y < Desktop.bottom;

        public string Describe() => $"{Name} ({Desktop.left}, {Desktop.top}, {Desktop.right}, {Desktop.bottom})";

        public void Dispose()
        {
            if (Pixel is not null)
            {
                _ = Pixel->Release();
                Pixel = null;
            }

            if (Duplication is not null)
            {
                _ = Duplication->Release();
                Duplication = null;
            }

            if (Context is not null)
            {
                _ = Context->Release();
                Context = null;
            }

            if (Device is not null)
            {
                _ = Device->Release();
                Device = null;
            }
        }
    }

    private static void ThrowIfFailed(HRESULT result)
    {
        if (result < 0)
        {
            throw new InvalidOperationException($"Desktop Duplication failed: 0x{(uint)result:X8}.");
        }
    }
}
