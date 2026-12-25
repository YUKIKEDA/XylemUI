using System.Diagnostics;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;

namespace XylemUI.E2E;

// An app's GPU pictures in a real window (design §5.0.5, row XS1): XylemApp.Run opens a window that an ExternalSurfaceView fills, and a
// FrameCallback draws each frame's picture at the surface's size with a D3D11 device of the app's own. The picture's number is in its
// red and green, the same all over it. A thread drives the window with SetWindowPos and ShowWindow and reads the client area as the
// desktop compositor has it (PrintWindow with PW_RENDERFULLCONTENT). Three parts, about 40 s:
//   still     8 s at one size: a read every 100 ms
//   resize    the window grows and shrinks by 4 px every 16 ms, 4 times over 1 s each way, with a read every 5 steps
//   minimize  2 s minimized, in which no picture may be drawn and the surface says it is not shown; then 2 s after it is restored
// A read is good when the middle and four points 16 px inside the corners have the same number, one that was drawn less than 30
// pictures ago. One whose middle is good and whose corners are not is counted apart ("edge"): while the size changes, a read may see
// the window's background past the picture. After the resizes the surface's size must be the client area's.
// It writes the reads of three moments to <folder> as PNG files and one JSON line, and returns 1 when something was wrong.
internal static unsafe class ExternalSurfaceWindow
{
    private const string Title = "XylemUI E2E external-surface-window";
    private const int Inset = 16;

    private static ExternalSurface? _surface;
    private static ExternalSurfaceCost.Plot? _plot;
    private static long _drawn;

    public static int Run(string folder)
    {
        Result? result = null;
        Exception? error = null;
        var driver = new Thread(() =>
        {
            HWND window = HWND.NULL;
            try
            {
                window = WaitForWindow();
                result = Drive(window, folder);
            }
            catch (Exception exception)
            {
                error = exception;
            }
            finally
            {
                if (window != HWND.NULL)
                {
                    _ = PostMessageW(window, WM.WM_CLOSE, 0, 0);
                }
            }
        })
        {
            IsBackground = true,
            Name = "external-surface-window driver",
        };
        driver.Start();
        int code = StaThread.Run(() => XylemApp.Run(Root, new WindowOptions(Title, 640, 400)));
        driver.Join();
        if (error is not null)
        {
            throw new InvalidOperationException("The window's run failed.", error);
        }

        Result r = result!;
        using (var report = new Report("external-surface-window"))
        {
            report.Text("client", $"{r.Width}x{r.Height}");
            report.Number("scale", r.Scale);
            report.Number("pictures_drawn", r.Drawn);
            report.Number("still_reads", r.Still.Reads);
            report.Number("still_good", r.Still.Good);
            report.Number("still_numbers", r.Still.Numbers.Count);
            report.Number("resize_reads", r.Resize.Reads);
            report.Number("resize_good", r.Resize.Good);
            report.Number("resize_edge", r.Resize.Edge);
            report.Number("resize_bad", r.Resize.Bad);
            report.Number("size_agrees", r.SizeAgrees ? 1 : 0);
            report.Number("drawn_while_minimized", r.DrawnMinimized);
            report.Number("shown_while_minimized", r.ShownMinimized ? 1 : 0);
            report.Number("restored_reads", r.Restored.Reads);
            report.Number("restored_good", r.Restored.Good);
            report.Text("first_wrong", r.Notes);
        }

        bool fine =
            r.Still.Good == r.Still.Reads
            && r.Still.Numbers.Count > r.Still.Reads / 2
            && r.Resize.Bad == 0
            && r.SizeAgrees
            && r.DrawnMinimized == 0
            && !r.ShownMinimized
            && r.Restored.Good == r.Restored.Reads;
        return code != 0 ? code
            : fine ? 0
            : 1;
    }

    private static Element Root()
    {
        var surface = new ExternalSurface();
        Scope.OnCleanup(surface.Dispose);
        var app = new ExternalSurfaceCost.AppDevice(surface.AdapterLuid, 640, 400, 1);
        var plot = new ExternalSurfaceCost.Plot(app, surface, 0, 0);
        long number = 0;
        var draw = new FrameCallback(_ =>
        {
            ExternalSurfaceSize size = surface.SizeNow;
            plot.Resize(size.Width, size.Height);
            if (plot.HasSize)
            {
                plot.Draw(++number);
                Volatile.Write(ref _drawn, number);
            }
        });
        draw.Start();
        _plot = plot;
        Volatile.Write(ref _surface, surface);
        return ExternalSurfaceView(surface).WidthFraction(1).HeightFraction(1);
    }

    private static Result Drive(HWND window, string folder)
    {
        _ = Directory.CreateDirectory(folder);
        MonitorChoice.Place(window);
        MonitorChoice.KeepOnTop(window);
        Thread.Sleep(1_000);
        ExternalSurface surface = Volatile.Read(ref _surface) ?? throw new InvalidOperationException("The root function made no surface.");
        var result = new Result();

        for (int i = 0; i < 80; i++)
        {
            Read(window, result.Still, result, i == 0 ? Path.Combine(folder, "still.png") : null);
            Thread.Sleep(100);
        }

        RECT frame;
        _ = GetWindowRect(window, &frame);
        int width = frame.right - frame.left;
        int height = frame.bottom - frame.top;
        for (int step = 1; step <= 8 * 60; step++)
        {
            int along = step % 120;
            int grown = 4 * (along <= 60 ? along : 120 - along);
            Resize(window, width + grown, height + grown);
            if (step % 5 == 0)
            {
                Read(window, result.Resize, result, step == 150 ? Path.Combine(folder, "resize.png") : null);
            }

            Thread.Sleep(16);
        }

        // Not the size the window began with, so that the agreement below is of a new one.
        Resize(window, width + 101, height + 53);
        Thread.Sleep(500);
        RECT client;
        _ = GetClientRect(window, &client);
        ExternalSurfaceSize size = surface.SizeNow;
        result.SizeAgrees = size.Width == client.right && size.Height == client.bottom;
        (result.Width, result.Height, result.Scale) = (client.right, client.bottom, size.Scale);

        _ = ShowWindow(window, SW.SW_MINIMIZE);
        Thread.Sleep(500);
        long before = Volatile.Read(ref _drawn);
        result.ShownMinimized = surface.IsShownNow;
        Thread.Sleep(2_000);
        result.DrawnMinimized = Volatile.Read(ref _drawn) - before;
        _ = ShowWindow(window, SW.SW_RESTORE);
        Thread.Sleep(1_000);
        for (int i = 0; i < 20; i++)
        {
            Read(window, result.Restored, result, i == 0 ? Path.Combine(folder, "restored.png") : null);
            Thread.Sleep(100);
        }

        result.Drawn = Volatile.Read(ref _drawn);
        return result;
    }

    private static void Resize(HWND window, int width, int height)
    {
        if (SetWindowPos(window, HWND.NULL, 0, 0, width, height, SWP.SWP_NOMOVE | SWP.SWP_NOZORDER | SWP.SWP_NOACTIVATE) == BOOL.FALSE)
        {
            throw new InvalidOperationException($"SetWindowPos failed (error {GetLastError()}).");
        }
    }

    // Reads the client area and counts what it shows.
    private static void Read(HWND window, Counts counts, Result result, string? file)
    {
        RECT client;
        _ = GetClientRect(window, &client);
        (int width, int height) = (client.right, client.bottom);
        Color[] pixels = Capture(window, width, height);
        if (file is not null)
        {
            File.WriteAllBytes(file, PngWriter.Encode(pixels, width, height));
        }

        counts.Reads++;
        long newest = _plot!.Newest;
        long middle = At(width / 2, height / 2);
        ReadOnlySpan<long> corners =
        [
            At(Inset, Inset),
            At(width - 1 - Inset, Inset),
            At(Inset, height - 1 - Inset),
            At(width - 1 - Inset, height - 1 - Inset),
        ];
        bool recent = middle > 0 && newest - middle < 30;
        if (recent && corners.IndexOfAnyExcept(middle) < 0)
        {
            counts.Good++;
            _ = counts.Numbers.Add(middle);
            return;
        }

        if (recent)
        {
            counts.Edge++;
        }
        else
        {
            counts.Bad++;
        }

        if (result.Notes.Length < 600)
        {
            result.Notes += $"{width}x{height} newest {newest} middle {middle} corners {string.Join(',', corners.ToArray())}; ";
        }

        long At(int x, int y) => ExternalSurfaceCost.Newest(pixels[(y * width) + x], newest);
    }

    private static Color[] Capture(HWND window, int width, int height)
    {
        HDC screen = GetDC(HWND.NULL);
        HDC memory = CreateCompatibleDC(screen);
        HBITMAP bitmap = CreateCompatibleBitmap(screen, width, height);
        HGDIOBJ previous = SelectObject(memory, (HGDIOBJ)bitmap);
        try
        {
            // PW_CLIENTONLY | PW_RENDERFULLCONTENT.
            if (!PrintWindow(window, memory, 1 | 2))
            {
                throw new InvalidOperationException($"PrintWindow failed (error {GetLastError()}).");
            }

            _ = SelectObject(memory, previous);
            var info = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)sizeof(BITMAPINFOHEADER),
                    biWidth = width,
                    biHeight = -height,
                    biPlanes = 1,
                    biBitCount = 32,
                },
            };
            uint[] bits = new uint[width * height];
            fixed (uint* data = bits)
            {
                if (GetDIBits(memory, bitmap, 0, (uint)height, data, &info, DIB.DIB_RGB_COLORS) != height)
                {
                    throw new InvalidOperationException("GetDIBits did not return the whole window.");
                }
            }

            return Array.ConvertAll(bits, static bgra => Color.FromRgb(bgra & 0xFFFFFF));
        }
        finally
        {
            _ = SelectObject(memory, previous);
            _ = DeleteObject((HGDIOBJ)bitmap);
            _ = DeleteDC(memory);
            _ = ReleaseDC(HWND.NULL, screen);
        }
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

    private sealed class Counts
    {
        public int Reads { get; set; }

        public int Good { get; set; }

        public int Edge { get; set; }

        public int Bad { get; set; }

        public HashSet<long> Numbers { get; } = [];
    }

    private sealed class Result
    {
        public Counts Still { get; } = new();

        public Counts Resize { get; } = new();

        public Counts Restored { get; } = new();

        public int Width { get; set; }

        public int Height { get; set; }

        public float Scale { get; set; }

        public long Drawn { get; set; }

        public bool SizeAgrees { get; set; }

        public long DrawnMinimized { get; set; }

        public bool ShownMinimized { get; set; }

        public string Notes { get; set; } = string.Empty;
    }
}
