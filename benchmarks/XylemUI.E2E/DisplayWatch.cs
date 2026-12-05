using System.Diagnostics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.D3D_DRIVER_TYPE;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.E2E;

// Startup to the screen (design §11.3, the startup target; M1a review): the desktop image the compositor presents to the display
// (Desktop Duplication, IDXGIOutputDuplication), read at the scene's marker in the app's window, with the time the compositor
// presented that image (DXGI_OUTDUPL_FRAME_INFO.LastPresentTime, the performance counter). The window must be on the duplicated
// output and not covered: measure.ps1 minimizes every other window first, and a window over the marker's point stops the watch
// (row M1c). The process is made per-monitor DPI aware so that
// the window's client position and the desktop image use the same pixels.
internal static unsafe class DisplayWatch
{
    // Launches XylemUI.E2E's own scene and returns the milliseconds from just before the launch to the compositor's present of the
    // first desktop image that shows the marker, or null after 10 s. The scene opens on the chosen monitor (MonitorChoice), whose
    // output is duplicated: on the measuring machine the adapter's first output was the primary virtual monitor, and the scene's
    // window was on the 60 Hz panel (Issue #669).
    public static double? LaunchToMarkerOnScreen(string app, string arguments, out Process process) =>
        LaunchToMarkerOnScreen(app, arguments, out process, out _, output: MonitorChoice.Device);

    // The same, also giving the performance counter of that present. The marker is read at (x, y) of the client area, in physical
    // pixels: (20, 20), inside the scene's marker, unless another app's marker is elsewhere (app-startup). With `logical`, (x, y)
    // is in logical pixels and is read at the physical pixel that holds it at the window's DPI (GetDpiForWindow, read with each
    // desktop image, since the window can move to a monitor of another scale): a point inside a control that is not at the
    // client area's corner moves with the scale (row M1c). `output` names the output to duplicate (\\.\DISPLAYn); null takes the
    // adapter's first output, where Windows opens an app it does not place.
    public static double? LaunchToMarkerOnScreen(
        string app,
        string arguments,
        out Process process,
        out long presentQpc,
        int x = 20,
        int y = 20,
        string? output = null,
        bool logical = false
    )
    {
        presentQpc = 0;
        _ = SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

        ID3D11Device* device = null;
        ID3D11DeviceContext* context = null;
        IDXGIOutputDuplication* duplication = null;
        ID3D11Texture2D* pixel = null;
        try
        {
            D3D_FEATURE_LEVEL level = D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0;
            ThrowIfFailed(
                D3D11CreateDevice(null, D3D_DRIVER_TYPE_HARDWARE, HMODULE.NULL, 0, &level, 1, D3D11.D3D11_SDK_VERSION, &device, null, &context)
            );
            duplication = Duplicate(device, outputName: output, out RECT duplicated);
            var description = new D3D11_TEXTURE2D_DESC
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
            ThrowIfFailed(device->CreateTexture2D(&description, null, &pixel));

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
                    DXGI_OUTDUPL_FRAME_INFO info;
                    IDXGIResource* resource;
                    HRESULT result = duplication->AcquireNextFrame(2, &info, &resource);
                    if (result == DXGI.DXGI_ERROR_WAIT_TIMEOUT)
                    {
                        continue;
                    }

                    ThrowIfFailed(result);
                    try
                    {
                        if (window == HWND.NULL)
                        {
                            process.Refresh();
                            window = (HWND)process.MainWindowHandle;
                        }

                        if (window == HWND.NULL || info.LastPresentTime.QuadPart == 0)
                        {
                            continue;
                        }

                        var point = logical ? PhysicalPoint(x, y, GetDpiForWindow(window)) : new POINT { x = x, y = y };
                        _ = ClientToScreen(window, &point);

                        // The desktop image is the duplicated output's; a window outside it would never show the marker.
                        if (point.x < duplicated.left || point.y < duplicated.top || point.x >= duplicated.right || point.y >= duplicated.bottom)
                        {
                            throw new InvalidOperationException(
                                $"The app's window ({point.x}, {point.y}) is not on the duplicated output ({duplicated.left}, {duplicated.top}, {duplicated.right}, {duplicated.bottom})."
                            );
                        }

                        // A window over the point would hide the marker for the whole run (bench.mdc: a condition the scene depends
                        // on is read back in every run). Launched by a harness that was not in the foreground, Todo's window
                        // opened on the measuring machine under another app's window and was not the foreground window; in a run
                        // with a diagnostic, the hit test at the point gave that window and the pixel there did not change for
                        // 10 s. All three runs of the first check were counted as missed (row M1c, Issue #947).
                        if (GetAncestor(WindowFromPoint(point), GA.GA_ROOT) != window)
                        {
                            throw new InvalidOperationException(
                                $"Another window covers the app's window at the marker's point ({point.x}, {point.y}) on the screen; minimize the other windows first, as benchmarks/compare/measure.ps1 does."
                            );
                        }

                        point.x -= duplicated.left;
                        point.y -= duplicated.top;
                        ID3D11Texture2D* image;
                        ThrowIfFailed(resource->QueryInterface(__uuidof<ID3D11Texture2D>(), (void**)&image));
                        var box = new D3D11_BOX(point.x, point.y, 0, point.x + 1, point.y + 1, 1);
                        context->CopySubresourceRegion((ID3D11Resource*)pixel, 0, 0, 0, 0, (ID3D11Resource*)image, 0, &box);
                        _ = image->Release();
                        D3D11_MAPPED_SUBRESOURCE mapped;
                        ThrowIfFailed(context->Map((ID3D11Resource*)pixel, 0, D3D11_MAP.D3D11_MAP_READ, 0, &mapped));
                        uint bgra = *(uint*)mapped.pData;
                        context->Unmap((ID3D11Resource*)pixel, 0);

                        // B8G8R8A8 in memory is 0xAARRGGBB as a little-endian uint; the marker is RGB 0x33, 0x66, 0xCC.
                        if ((bgra & 0x00FFFFFF) == 0x003366CC)
                        {
                            presentQpc = info.LastPresentTime.QuadPart;
                            return Stopwatch.GetElapsedTime(launched, presentQpc).TotalMilliseconds;
                        }
                    }
                    finally
                    {
                        _ = resource->Release();
                        _ = duplication->ReleaseFrame();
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
            if (pixel is not null)
            {
                _ = pixel->Release();
            }

            if (duplication is not null)
            {
                _ = duplication->Release();
            }

            if (context is not null)
            {
                _ = context->Release();
            }

            if (device is not null)
            {
                _ = device->Release();
            }
        }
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

    private static void ThrowIfFailed(HRESULT result)
    {
        if (result < 0)
        {
            throw new InvalidOperationException($"Desktop Duplication failed: 0x{(uint)result:X8}.");
        }
    }
}
