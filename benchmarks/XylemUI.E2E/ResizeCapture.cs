using System.Diagnostics;
using System.Globalization;
using System.Text;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.D3D_DRIVER_TYPE;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;

namespace XylemUI.E2E;

// Counts the frames on the screen that do not fit the window while it is resized (row RS1, design §2.11.1, "画面に出る時期";
// Issue #1104). XylemApp.Run opens a window whose tree is a row of black and white stripes of a fixed width, which do not move
// when the window's size changes. With --mica the window has the tree's title bar and Mica (row TB1's Mica window): a bar 32
// high that paints nothing, so the material shows, with a black block 138 wide at its right end where the caption buttons are;
// with --custom the same bar without Mica, as the control. A worker thread places the window on the chosen monitor
// (MonitorChoice), shows a magenta window of the scene's own behind it, keeps the measured window on top, and waits
// `--settle-ms` (500 by default; longer lets a tracer started with the app begin). Then it changes the window's size with
// SetWindowPos every `--interval-ms` (8 by default, a mouse that reports at 125 Hz), growing it by 8 physical pixels a step for
// half the steps and shrinking it back for the other half: the call a resize drag makes in DefWindowProc's modal loop, through
// the same WM_SIZE and synchronous render. The window's own thread runs the render; the worker's call waits for it.
//
// Meanwhile a second thread reads every desktop image the compositor presents (Desktop Duplication): one row 50 physical pixels
// below the stripes' top, and with a bar one row through the bar, both from the client's left edge to past the largest size, over
// the magenta window. The first magenta pixel is the window's right edge on the screen. Each image counts as one of:
// - unreadable: no edge, or no boundary between stripes near the first stripe's edge (the window not drawn there);
// - stretched: two or more boundaries more than 1.5 pixels off a multiple of the stripe's width (a frame for another size,
//   stretched over the window by DXGI_SCALING_STRETCH);
// - gap: the stripes end more than 4 pixels before the edge (a frame for a smaller size, not stretched: DXGI_SCALING_NONE or the
//   Mica window's composition swap chain);
// - fits: none of these.
// With a bar, an image whose bar row is not black over [edge - 130, edge - 20] counts as missing_buttons.
//
// Reports the counts, max_offset_px, max_gap_px, the series set_window_pos_ms (the call, its WM_SIZE, the render, and the wait
// for the composition when there is one), and the first twelve images of each kind not counted as fitting: unreadable_samples
// (the image's index, edge, boundaries, first pixel, and the class of the window under the read point), gap_samples (the edge,
// the last boundary, and three pixels of the band), and missing_buttons_samples (the edge and the last runs of dark pixels in
// the bar row).
internal static unsafe class ResizeCapture
{
    private const string Title = "XylemUI resize capture";
    private const float StripeWidth = 32;
    private const int Stripes = 96;
    private const int Step = 8;
    private const int Row = 50;
    private const float BarHeight = 32;
    private const float ButtonsWidth = 138;
    private static readonly Color Behind = Color.FromRgb(0x3366CC);

    public static int Run(string[] args)
    {
        _ = SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        int steps = Option(args, "--steps", 120);
        int interval = Option(args, "--interval-ms", 8);
        int settle = Option(args, "--settle-ms", 500);
        bool mica = args.Contains("--mica");
        bool bar = mica || args.Contains("--custom");
        Result? result = null;
        Exception? error = null;
        var worker = new Thread(() =>
        {
            try
            {
                result = Drive(steps, interval, settle, bar);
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
        var options = new WindowOptions(Title, 800, 480)
        {
            TitleBar = bar ? TitleBarKind.Custom : TitleBarKind.System,
            Backdrop = mica ? WindowBackdrop.Mica : WindowBackdrop.Solid,
        };
        int code = StaThread.Run(() => XylemApp.Run(() => Root(bar), options));
        worker.Join();
        if (error is not null)
        {
            throw new InvalidOperationException("The resize capture failed.", error);
        }

        Result r = result!;
        using (var report = new Report("resize-capture"))
        {
            report.Text("window", Kind(mica, bar));
            report.Number("steps", steps);
            report.Number("interval_ms", interval);
            report.Number("stripe_px", r.Capture.StripePixels);
            report.Number("desktop_images", r.Capture.Images);
            report.Number("fits", r.Capture.Fits);
            report.Number("stretched", r.Capture.Stretched);
            report.Number("gap", r.Capture.Gaps);
            report.Number("unreadable", r.Capture.Unreadable);
            report.Number("max_offset_px", r.Capture.MaxOffset);
            report.Number("max_gap_px", r.Capture.MaxGap);
            if (bar)
            {
                report.Number("missing_buttons", r.Capture.MissingButtons);
            }

            report.Series("set_window_pos_ms", r.Calls);
            report.Text("unreadable_samples", r.Capture.UnreadableNotes.ToString());
            report.Text("gap_samples", r.Capture.GapNotes.ToString());
            report.Text("missing_buttons_samples", r.Capture.ButtonNotes.ToString());
        }

        return code;
    }

    private static string Kind(bool mica, bool bar) =>
        mica ? "mica"
        : bar ? "custom"
        : "system";

    private static Element Root(bool bar)
    {
        // The color behind the tree, which the opaque window's swap chain shows where a frame drawn for a smaller size does not
        // cover the window (design §2.11.1, "画面に出る時期"): neither the stripes' black and white nor the backdrop's magenta, so
        // the notes of the gaps show it. A Mica window keeps it transparent, as a theme does.
        WindowSurface surface = WindowSurface.Current.Use();
        _ = Effect.Create(() => surface.SetBackdrop(surface.UsesMica ? default : Behind));
        var stripes = new Element[Stripes];
        for (int i = 0; i < Stripes; i++)
        {
            stripes[i] = Box()
                .Width(StripeWidth)
                .MinWidth(StripeWidth)
                .HeightFraction(1)
                .Background((i & 1) == 0 ? Color.FromRgb(0x000000) : Color.FromRgb(0xFFFFFF));
        }

        Element row = Row(stripes).WidthFraction(1).HeightFraction(1);
        if (!bar)
        {
            return row;
        }

        Element title = Row(Box(), Box().Width(ButtonsWidth).HeightFraction(1).Background(Color.FromRgb(0x000000)))
            .WidthFraction(1)
            .Height(BarHeight)
            .JustifyContent(JustifyContent.SpaceBetween)
            .WindowControlArea(WindowControlArea.Drag);
        return Column(title, row).WidthFraction(1).HeightFraction(1);
    }

    private static Result Drive(int steps, int interval, int settle, bool bar)
    {
        HWND window = WaitForWindow();
        MonitorChoice.Place(window);
        RECT frame;
        RECT client;
        _ = GetWindowRect(window, &frame);
        _ = GetClientRect(window, &client);
        var origin = new POINT { x = 0, y = 0 };
        _ = ClientToScreen(window, &origin);
        int width = frame.right - frame.left;
        int height = frame.bottom - frame.top;
        int grownMost = steps / 2 * Step;

        using var backdrop = new Backdrop(frame.left - 40, frame.top - 40, width + grownMost + 80, height + grownMost + 80);
        MonitorChoice.KeepOnTop(window);
        Thread.Sleep(settle);

        float dpi = GetDpiForWindow(window) / 96f;
        int stripe = (int)MathF.Round(StripeWidth * dpi);
        int barPixels = bar ? (int)MathF.Round(BarHeight * dpi) : 0;
        int readWidth = client.right + grownMost + 30;
        var capture = new Capture(origin.x, origin.y + barPixels + Row, bar ? origin.y + (barPixels / 2) : -1, readWidth, stripe);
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

        return new Result(capture, calls);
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

    private sealed record Result(Capture Capture, List<double> Calls);

    // A topmost magenta popup of the scene's own behind the measured window, on its own thread with a message loop, so that the
    // read rows show where the measured window ends. It never takes the focus.
    private sealed class Backdrop : IDisposable
    {
        private readonly Thread _thread;
        private readonly ManualResetEventSlim _shown = new();
        private volatile bool _stop;
        private Exception? _error;

        public Backdrop(int left, int top, int width, int height)
        {
            _thread = new Thread(() => Loop(left, top, width, height)) { IsBackground = true, Name = "resize-capture backdrop" };
            _thread.Start();
            _shown.Wait();
            if (_error is not null)
            {
                throw new InvalidOperationException("The backdrop window failed.", _error);
            }
        }

        public void Dispose()
        {
            _stop = true;
            _thread.Join();
        }

        private void Loop(int left, int top, int width, int height)
        {
            HWND window = HWND.NULL;
            try
            {
                HINSTANCE instance = (HINSTANCE)GetModuleHandleW(null);
                HMODULE user32;
                fixed (char* name = "user32.dll")
                {
                    user32 = GetModuleHandleW(name);
                }

                delegate* unmanaged<HWND, uint, WPARAM, LPARAM, LRESULT> proc;
                fixed (byte* name = "DefWindowProcW"u8)
                {
                    proc = (delegate* unmanaged<HWND, uint, WPARAM, LPARAM, LRESULT>)GetProcAddress(user32, (sbyte*)name);
                }

                fixed (char* className = "XylemUI.ResizeCapture.Backdrop")
                {
                    var windowClass = new WNDCLASSEXW
                    {
                        cbSize = (uint)sizeof(WNDCLASSEXW),
                        lpfnWndProc = proc,
                        hInstance = instance,
                        hbrBackground = CreateSolidBrush(RGB(255, 0, 255)),
                        lpszClassName = className,
                    };
                    _ = RegisterClassExW(&windowClass);
                    window = CreateWindowExW(
                        (uint)(WS.WS_EX_TOPMOST | WS.WS_EX_TOOLWINDOW | WS.WS_EX_NOACTIVATE),
                        className,
                        null,
                        WS.WS_POPUP,
                        left,
                        top,
                        width,
                        height,
                        HWND.NULL,
                        HMENU.NULL,
                        instance,
                        null
                    );
                }

                if (window == HWND.NULL)
                {
                    throw new InvalidOperationException($"CreateWindowExW failed (error {GetLastError()}).");
                }

                _ = ShowWindow(window, SW.SW_SHOWNOACTIVATE);
                _ = UpdateWindow(window);
            }
            catch (Exception exception)
            {
                _error = exception;
            }
            finally
            {
                _shown.Set();
            }

            MSG message;
            while (!_stop)
            {
                while (PeekMessageW(&message, HWND.NULL, 0, 0, PM.PM_REMOVE) != BOOL.FALSE)
                {
                    _ = TranslateMessage(&message);
                    _ = DispatchMessageW(&message);
                }

                Thread.Sleep(5);
            }

            if (window != HWND.NULL)
            {
                _ = DestroyWindow(window);
            }
        }
    }

    private sealed class Capture(int left, int top, int barTop, int width, int stripe)
    {
        public ManualResetEventSlim Started { get; } = new();

        public volatile bool Counting;

        public volatile bool Stop;

        public Exception? Error { get; private set; }

        public int StripePixels => stripe;

        public int Images { get; private set; }

        public int Fits { get; private set; }

        public int Stretched { get; private set; }

        public int Gaps { get; private set; }

        public int Unreadable { get; private set; }

        public int MissingButtons { get; private set; }

        public double MaxOffset { get; private set; }

        public int MaxGap { get; private set; }

        // The first images of each kind that is not counted as fitting, described for the report.
        public Notes UnreadableNotes { get; } = new();

        public Notes GapNotes { get; } = new();

        public Notes ButtonNotes { get; } = new();

        public void Run()
        {
            ID3D11Device* device = null;
            ID3D11DeviceContext* context = null;
            IDXGIOutputDuplication* duplication = null;
            ID3D11Texture2D* rows = null;
            try
            {
                D3D_FEATURE_LEVEL level = D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0;
                Check(
                    D3D11CreateDevice(null, D3D_DRIVER_TYPE_HARDWARE, HMODULE.NULL, 0, &level, 1, D3D11.D3D11_SDK_VERSION, &device, null, &context)
                );
                duplication = DisplayWatch.Duplicate(device, MonitorChoice.Device, out RECT desktop);
                int x = left - desktop.left;
                int readable = Math.Min(width, desktop.right - desktop.left - x);
                var description = new D3D11_TEXTURE2D_DESC
                {
                    Width = (uint)readable,
                    Height = 2,
                    MipLevels = 1,
                    ArraySize = 1,
                    Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                    SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
                    Usage = D3D11_USAGE.D3D11_USAGE_STAGING,
                    CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ,
                };
                Check(device->CreateTexture2D(&description, null, &rows));
                int y = top - desktop.top;
                var stripeBox = new D3D11_BOX(x, y, 0, x + readable, y + 1, 1);
                int by = barTop - desktop.top;
                var barBox = new D3D11_BOX(x, by, 0, x + readable, by + 1, 1);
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
                        context->CopySubresourceRegion((ID3D11Resource*)rows, 0, 0, 0, 0, (ID3D11Resource*)image, 0, &stripeBox);
                        if (barTop >= 0)
                        {
                            context->CopySubresourceRegion((ID3D11Resource*)rows, 0, 0, 1, 0, (ID3D11Resource*)image, 0, &barBox);
                        }

                        _ = image->Release();
                        D3D11_MAPPED_SUBRESOURCE mapped;
                        Check(context->Map((ID3D11Resource*)rows, 0, D3D11_MAP.D3D11_MAP_READ, 0, &mapped));
                        var stripes = new ReadOnlySpan<uint>(mapped.pData, readable);
                        var barRow = new ReadOnlySpan<uint>((byte*)mapped.pData + mapped.RowPitch, readable);
                        Classify(stripes, barTop >= 0 ? barRow : default);
                        context->Unmap((ID3D11Resource*)rows, 0);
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
                if (rows is not null)
                {
                    _ = rows->Release();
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

        private void Classify(ReadOnlySpan<uint> pixels, ReadOnlySpan<uint> bar)
        {
            Images++;
            int edge = Edge(pixels);
            bool dark = IsDark(pixels[0]);
            int boundaries = 0;
            int last = 0;
            int off = 0;
            double worst = 0;
            bool first = false;
            for (int i = 1; i < edge; i++)
            {
                bool next = IsDark(pixels[i]);
                if (next == dark)
                {
                    continue;
                }

                dark = next;
                boundaries++;
                last = i;
                int nearest = (int)Math.Round(i / (double)stripe) * stripe;
                worst = Math.Max(worst, Math.Abs(i - nearest));
                off += Math.Abs(i - nearest) > 1.5 ? 1 : 0;
                first |= Math.Abs(i - stripe) <= 2;
            }

            // Where the black and white end: past it, up to the edge, is what the frame does not cover.
            int covered = edge;
            while (covered > 0 && !IsStripe(pixels[covered - 1]))
            {
                covered--;
            }

            if (edge == pixels.Length || !first || boundaries < 2)
            {
                Unreadable++;
                NoteUnreadable(pixels, edge, boundaries);
                return;
            }

            if (bar.Length > 0 && !ButtonsAtEdge(bar, Edge(bar)))
            {
                MissingButtons++;
                ButtonNotes.Add($"#{Images} edge={edge} bar_edge={Edge(bar)} dark_runs={DarkRuns(bar)}");
            }

            // A frame stretched over the window moves every boundary past the first few; a frame for a smaller size that is not
            // stretched moves none but the one where it ends, which counts with the gap.
            int gap = Math.Max(edge - covered, edge - last - stripe);
            if (off == 1)
            {
                gap = Math.Max(gap, edge - last);
            }

            MaxOffset = Math.Max(MaxOffset, off >= 2 ? worst : 0);
            if (off >= 2)
            {
                Stretched++;
            }
            else if (gap > 4)
            {
                Gaps++;
                MaxGap = Math.Max(MaxGap, gap);
                GapNotes.Add(
                    $"#{Images} edge={edge} last={last} band={pixels[Math.Max(0, edge - gap + 1)]:X8}/{pixels[Math.Max(0, edge - (gap / 2))]:X8}/{pixels[Math.Max(0, edge - 2)]:X8}"
                );
            }
            else
            {
                Fits++;
            }
        }

        // The runs of dark pixels in a row, as start-end, the last six.
        private static string DarkRuns(ReadOnlySpan<uint> row)
        {
            var runs = new List<string>();
            int start = -1;
            for (int i = 0; i <= row.Length; i++)
            {
                bool dark = i < row.Length && IsDark(row[i]) && !IsMagenta(row[i]);
                if (dark && start < 0)
                {
                    start = i;
                }
                else if (!dark && start >= 0)
                {
                    runs.Add(string.Create(CultureInfo.InvariantCulture, $"{start}-{i - 1}"));
                    start = -1;
                }
            }

            return string.Join(',', runs.Skip(Math.Max(0, runs.Count - 6)));
        }

        // The image's edge and boundaries, its first pixel, and the window under the read point: whether another window covered it.
        private void NoteUnreadable(ReadOnlySpan<uint> pixels, int edge, int boundaries)
        {
            HWND under = WindowFromPoint(new POINT { x = left + (stripe / 2), y = top });
            HWND root = GetAncestor(under, GA.GA_ROOT);
            char* name = stackalloc char[64];
            int length = GetClassNameW(root, name, 64);
            uint process;
            _ = GetWindowThreadProcessId(root, &process);
            UnreadableNotes.Add(
                $"#{Images} edge={edge} boundaries={boundaries} px0={pixels[0]:X8} under={new string(name, 0, length)}/{(process == (uint)Environment.ProcessId ? "own" : "other")}"
            );
        }

        // The first of four magenta pixels in a row; the row's length when there is none.
        private static int Edge(ReadOnlySpan<uint> pixels)
        {
            for (int i = 0; i + 4 <= pixels.Length; i++)
            {
                if (IsMagenta(pixels[i]) && IsMagenta(pixels[i + 1]) && IsMagenta(pixels[i + 2]) && IsMagenta(pixels[i + 3]))
                {
                    return i;
                }
            }

            return pixels.Length;
        }

        // Whether the bar row is black over most of [edge - 130, edge - 20], where the block of the caption buttons ends.
        private static bool ButtonsAtEdge(ReadOnlySpan<uint> bar, int edge)
        {
            int from = edge - 130;
            int to = edge - 20;
            if (from < 0 || to > bar.Length)
            {
                return false;
            }

            int black = 0;
            for (int i = from; i < to; i++)
            {
                black += IsDark(bar[i]) && !IsMagenta(bar[i]) ? 1 : 0;
            }

            return black >= (to - from) * 9 / 10;
        }

        // B8G8R8A8 in memory is 0xAARRGGBB as a little-endian uint.
        private static bool IsDark(uint bgra) => ((bgra >> 16) & 0xFF) + ((bgra >> 8) & 0xFF) + (bgra & 0xFF) < 384;

        // Pure black or white, as the stripes are; Mica, the window's border, and the backdrop are not.
        private static bool IsStripe(uint bgra)
        {
            uint r = (bgra >> 16) & 0xFF;
            uint g = (bgra >> 8) & 0xFF;
            uint b = bgra & 0xFF;
            return (r <= 24 && g <= 24 && b <= 24) || (r >= 250 && g >= 250 && b >= 250);
        }

        // Magenta, also under the window's shadow, which darkens it but keeps its hue.
        private static bool IsMagenta(uint bgra)
        {
            uint r = (bgra >> 16) & 0xFF;
            uint g = (bgra >> 8) & 0xFF;
            uint b = bgra & 0xFF;
            return r > 40 && b > 40 && g * 2 < Math.Min(r, b);
        }

        private static void Check(HRESULT result)
        {
            if (result < 0)
            {
                throw new InvalidOperationException($"Desktop Duplication failed: 0x{(uint)result:X8}.");
            }
        }
    }

    // At most twelve notes, in the order they came.
    private sealed class Notes
    {
        private readonly StringBuilder _text = new();
        private int _count;

        public void Add(string note)
        {
            if (_count++ < 12)
            {
                _ = _text.Append(note).Append("; ");
            }
        }

        public override string ToString() => _text.ToString();
    }
}
