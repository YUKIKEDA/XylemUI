using System.Diagnostics;
using System.Globalization;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.D3D_DRIVER_TYPE;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;

namespace XylemUI.E2E;

// Counts the stretched frames on the screen while a window is resized (row RS1, design §2.11.1, "画面に出る時期"; Issue #1104).
// XylemApp.Run opens a window whose tree is a row of black and white stripes of a fixed width, which do not move when the window's
// size changes. A worker thread places the window on the chosen monitor (MonitorChoice), keeps it on top, then changes its size
// with SetWindowPos every `--interval-ms` (8 by default, a mouse that reports at 125 Hz), growing it by 8 physical pixels a step for
// half the steps and shrinking it back for the other half: the call a resize drag makes in DefWindowProc's modal loop, through the
// same WM_SIZE and synchronous render. The window's own thread runs the render; the worker's call waits for it.
//
// Meanwhile a second thread reads every desktop image the compositor presents (Desktop Duplication) and reads one row of the window's
// client area, 50 physical pixels below its top. A frame drawn for the size the window has on the screen puts each boundary between
// stripes at a multiple of the stripe's width; a frame drawn for another size and stretched over the window by the swap chain
// (DXGI_SCALING_STRETCH) moves them by the ratio of the two widths. A desktop image whose boundaries are more than 1.5 pixels off
// counts as stretched. Only the part of the row inside the smallest client width is read, so that the desktop beside the window is
// never read. An image whose row shows no boundary near the first stripe's edge counts as unreadable (the window not drawn there).
//
// Reports: steps, desktop_images (images presented while the window was resized), stretched, unreadable, max_offset_px, and the
// series set_window_pos_ms (the call, its WM_SIZE, the render, and the wait for the composition when there is one).
internal static unsafe class ResizeCapture
{
    private const string Title = "XylemUI resize capture";
    private const float StripeWidth = 32;
    private const int Stripes = 96;
    private const int Step = 8;
    private const int Row = 50;

    public static int Run(string[] args)
    {
        _ = SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        int steps = Option(args, "--steps", 120);
        int interval = Option(args, "--interval-ms", 8);
        Result? result = null;
        Exception? error = null;
        var worker = new Thread(() =>
        {
            try
            {
                result = Drive(steps, interval);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        })
        {
            IsBackground = true,
            Name = "resize-capture driver",
        };
        worker.Start();
        int code = StaThread.Run(() => XylemApp.Run(Root, new WindowOptions(Title, 800, 480)));
        worker.Join();
        if (error is not null)
        {
            throw new InvalidOperationException("The resize capture failed.", error);
        }

        Result r = result!;
        using (var report = new Report("resize-capture"))
        {
            report.Number("steps", steps);
            report.Number("interval_ms", interval);
            report.Number("stripe_px", r.StripePixels);
            report.Number("desktop_images", r.Images);
            report.Number("stretched", r.Stretched);
            report.Number("unreadable", r.Unreadable);
            report.Number("max_offset_px", r.MaxOffset);
            report.Series("set_window_pos_ms", r.Calls);
        }

        return code;
    }

    private static Element Root()
    {
        var stripes = new Element[Stripes];
        for (int i = 0; i < Stripes; i++)
        {
            stripes[i] = Box()
                .Width(StripeWidth)
                .MinWidth(StripeWidth)
                .HeightFraction(1)
                .Background((i & 1) == 0 ? Color.FromRgb(0x000000) : Color.FromRgb(0xFFFFFF));
        }

        return Row(stripes).WidthFraction(1).HeightFraction(1);
    }

    private static Result Drive(int steps, int interval)
    {
        HWND window = WaitForWindow();
        MonitorChoice.Place(window);
        MonitorChoice.KeepOnTop(window);
        Thread.Sleep(500);

        RECT frame;
        RECT client;
        _ = GetWindowRect(window, &frame);
        _ = GetClientRect(window, &client);
        var origin = new POINT { x = 0, y = 0 };
        _ = ClientToScreen(window, &origin);
        int stripe = (int)MathF.Round(StripeWidth * GetDpiForWindow(window) / 96f);
        int width = frame.right - frame.left;
        int height = frame.bottom - frame.top;
        int readWidth = client.right - 16;

        var capture = new Capture(origin.x, origin.y + Row, readWidth, stripe);
        var thread = new Thread(capture.Run) { IsBackground = true, Name = "resize-capture duplication" };
        thread.Start();
        capture.Started.Wait();
        Thread.Sleep(200);

        var calls = new List<double>(steps);
        capture.Counting = true;
        for (int i = 0; i < steps; i++)
        {
            int grown = i < steps / 2 ? (i + 1) * Step : (steps - i - 1) * Step;
            long start = Stopwatch.GetTimestamp();
            BOOL resized = SetWindowPos(
                window,
                HWND.NULL,
                0,
                0,
                width + grown,
                height + grown,
                SWP.SWP_NOMOVE | SWP.SWP_NOZORDER | SWP.SWP_NOACTIVATE
            );
            calls.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            if (resized == BOOL.FALSE)
            {
                throw new InvalidOperationException($"SetWindowPos failed (error {GetLastError()}).");
            }

            Thread.Sleep(interval);
        }

        Thread.Sleep(200);
        capture.Counting = false;
        capture.Stop = true;
        thread.Join();
        _ = PostMessageW(window, WM.WM_CLOSE, 0, 0);
        if (capture.Error is not null)
        {
            throw new InvalidOperationException("The desktop duplication failed.", capture.Error);
        }

        if (!MonitorChoice.IsTopmost(window))
        {
            throw new InvalidOperationException("The window was not topmost at the end of the run.");
        }

        return new Result(stripe, capture.Images, capture.Stretched, capture.Unreadable, capture.MaxOffset, calls);
    }

    private static HWND WaitForWindow()
    {
        long start = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(start).TotalSeconds < 10)
        {
            fixed (char* title = Title)
            {
                HWND window = FindWindowW(null, title);
                if (window != HWND.NULL && IsWindowVisible(window) != BOOL.FALSE)
                {
                    uint process;
                    _ = GetWindowThreadProcessId(window, &process);
                    if (process == (uint)Environment.ProcessId)
                    {
                        return window;
                    }
                }
            }

            Thread.Sleep(20);
        }

        throw new TimeoutException("The scene's window did not show within 10 s.");
    }

    private static int Option(string[] args, string name, int fallback)
    {
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? int.Parse(args[at + 1], CultureInfo.InvariantCulture) : fallback;
    }

    private sealed record Result(int StripePixels, int Images, int Stretched, int Unreadable, double MaxOffset, List<double> Calls);

    private sealed class Capture(int left, int top, int width, int stripe)
    {
        public ManualResetEventSlim Started { get; } = new();

        public volatile bool Counting;

        public volatile bool Stop;

        public Exception? Error { get; private set; }

        public int Images { get; private set; }

        public int Stretched { get; private set; }

        public int Unreadable { get; private set; }

        public double MaxOffset { get; private set; }

        public void Run()
        {
            ID3D11Device* device = null;
            ID3D11DeviceContext* context = null;
            IDXGIOutputDuplication* duplication = null;
            ID3D11Texture2D* row = null;
            try
            {
                D3D_FEATURE_LEVEL level = D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0;
                Check(
                    D3D11CreateDevice(null, D3D_DRIVER_TYPE_HARDWARE, HMODULE.NULL, 0, &level, 1, D3D11.D3D11_SDK_VERSION, &device, null, &context)
                );
                duplication = DisplayWatch.Duplicate(device, MonitorChoice.Device, out RECT desktop);
                var description = new D3D11_TEXTURE2D_DESC
                {
                    Width = (uint)width,
                    Height = 1,
                    MipLevels = 1,
                    ArraySize = 1,
                    Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                    SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
                    Usage = D3D11_USAGE.D3D11_USAGE_STAGING,
                    CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ,
                };
                Check(device->CreateTexture2D(&description, null, &row));
                int x = left - desktop.left;
                int y = top - desktop.top;
                var box = new D3D11_BOX(x, y, 0, x + width, y + 1, 1);
                Started.Set();
                while (!Stop)
                {
                    DXGI_OUTDUPL_FRAME_INFO info;
                    IDXGIResource* resource;
                    HRESULT result = duplication->AcquireNextFrame(16, &info, &resource);
                    if (result == DXGI.DXGI_ERROR_WAIT_TIMEOUT)
                    {
                        continue;
                    }

                    Check(result);
                    try
                    {
                        if (!Counting || info.LastPresentTime.QuadPart == 0)
                        {
                            continue;
                        }

                        ID3D11Texture2D* image;
                        Check(resource->QueryInterface(__uuidof<ID3D11Texture2D>(), (void**)&image));
                        context->CopySubresourceRegion((ID3D11Resource*)row, 0, 0, 0, 0, (ID3D11Resource*)image, 0, &box);
                        _ = image->Release();
                        D3D11_MAPPED_SUBRESOURCE mapped;
                        Check(context->Map((ID3D11Resource*)row, 0, D3D11_MAP.D3D11_MAP_READ, 0, &mapped));
                        Classify(new ReadOnlySpan<uint>(mapped.pData, width));
                        context->Unmap((ID3D11Resource*)row, 0);
                    }
                    finally
                    {
                        _ = resource->Release();
                        _ = duplication->ReleaseFrame();
                    }
                }
            }
            catch (Exception exception)
            {
                Error = exception;
                Started.Set();
            }
            finally
            {
                if (row is not null)
                {
                    _ = row->Release();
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

        // Each change between dark and light along the row is a stripe's boundary; its offset from the nearest multiple of the
        // stripe's width says how far the frame was stretched there.
        private void Classify(ReadOnlySpan<uint> pixels)
        {
            Images++;
            bool dark = IsDark(pixels[0]);
            int boundaries = 0;
            double worst = 0;
            bool first = false;
            for (int i = 1; i < pixels.Length; i++)
            {
                bool next = IsDark(pixels[i]);
                if (next == dark)
                {
                    continue;
                }

                dark = next;
                boundaries++;
                int nearest = (int)Math.Round(i / (double)stripe) * stripe;
                double offset = Math.Abs(i - nearest);
                worst = Math.Max(worst, offset);
                first |= Math.Abs(i - stripe) <= 2;
            }

            if (!first || boundaries < 2)
            {
                Unreadable++;
                return;
            }

            MaxOffset = Math.Max(MaxOffset, worst);
            if (worst > 1.5)
            {
                Stretched++;
            }
        }

        // B8G8R8A8 in memory is 0xAARRGGBB as a little-endian uint.
        private static bool IsDark(uint bgra) => ((bgra >> 16) & 0xFF) + ((bgra >> 8) & 0xFF) + (bgra & 0xFF) < 384;

        private static void Check(HRESULT result)
        {
            if (result < 0)
            {
                throw new InvalidOperationException($"Desktop Duplication failed: 0x{(uint)result:X8}.");
            }
        }
    }
}
