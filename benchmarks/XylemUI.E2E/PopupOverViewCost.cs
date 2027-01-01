using System.Diagnostics;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.E2E;

// The popups over a native view (design §5.0.6, "ポップアップの層の持ち方", row NV1). It opens a window for about 30 s. The renderer
// draws at the size given, whatever the window's is, on the hardware device: a list of 400 rectangles, and a popup's list of 100 over it.
//   popup-over-view <width> <height> [rounds]
// Two forms after each other: `plain`, a window with no native view; `moved`, one with a native view that shows nothing, with the
// popup's picture made at each opening and let go at each closing. Each round draws 20 frames with the popup and 20 without it, each
// after the compositor took the one before, so that no present waits for it. Times in ms on the UI thread:
//   open_draw, open_present     the first frame with the popup: with a native view, the draw makes the picture's swap chain
//   opened_draw, opened_present the 18 frames after it but the first
//   close_draw, close_present   the first frame without it
//   closed_draw, closed_present the 18 after it but the first
//   opened_gpu, closed_gpu      the GPU's time of those frames, and the bytes the UI thread allocated in them
//   video_*_mb                  the process's video memory before the first opening, open, and after the last closing
internal static unsafe class PopupOverViewCost
{
    private const int Frames = 20;
    private static readonly Color Clear = Color.FromRgb(0xFFFFFF);

    public static int Run(int width, int height, int rounds)
    {
        UiThread.Initialize();
        using var report = new Report("popup-over-view");
        report.Number("width", width);
        report.Number("height", height);
        report.Number("rounds", rounds);
        Measure(report, "plain", width, height, rounds, view: null);
        Measure(report, "moved", width, height, rounds, new EmptyView());
        return 0;
    }

    private static void Measure(Report report, string name, int width, int height, int rounds, INativeView? view)
    {
        using var window = new Win32Window("popup-over-view", 800, 600);
        MonitorChoice.Place(window.Handle);
        window.Show();
        MonitorChoice.KeepOnTop(window.Handle);
        using D3D11Renderer renderer = D3D11Renderer.Create(window.Handle, width, height);
        DisplayList main = Rectangles(400, 0, 0, width, height, 0xE0E0E0);
        if (view is not null)
        {
            main.NativeView(view, 100, 100, width / 2, height / 2);
        }

        DisplayList popup = Rectangles(100, width / 4, height / 4, 320, 240, 0x4080C0);
        DisplayList[] closed = [main];
        DisplayList[] open = [main, popup];
        var times = new Dictionary<string, List<double>>();
        foreach (string part in (string[])["open", "opened", "close", "closed"])
        {
            times[part + "_draw"] = new(rounds * Frames);
            times[part + "_present"] = new(rounds * Frames);
            times[part + "_gpu"] = new(rounds * Frames);
        }

        for (int i = 0; i < 30; i++)
        {
            _ = Frame(renderer, closed);
        }

        (double Video, double Private) before = TabOverviewCost.Read();
        IRenderTarget target = renderer;
        target.MeasureGpu(true);
        var parts = new List<string?>(rounds * Frames * 2);
        long allocated = 0;
        for (int round = 0; round < rounds; round++)
        {
            Frameset(open, "open", "opened");
            Frameset(closed, "close", "closed");
        }

        (double Video, double Private) after = TabOverviewCost.Read();
        for (int i = 0; i < Frames; i++)
        {
            _ = Frame(renderer, open);
        }

        (double Video, double Private) shown = TabOverviewCost.Read();
        foreach ((string part, List<double> values) in times)
        {
            report.Series(name + "_" + part, values);
        }

        report.Number(name + "_pictures", renderer.PictureCount);
        report.Number(name + "_steady_bytes", allocated);
        report.Number(name + "_video_before_mb", before.Video);
        report.Number(name + "_video_after_mb", after.Video);
        report.Number(name + "_video_open_mb", shown.Video);
        report.Number(name + "_private_before_mb", before.Private);
        report.Number(name + "_private_after_mb", after.Private);
        report.Number(name + "_private_open_mb", shown.Private);

        void Frameset(DisplayList[] lists, string first, string others)
        {
            for (int i = 0; i < Frames; i++)
            {
                long start = GC.GetAllocatedBytesForCurrentThread();
                (double draw, double present) = Frame(renderer, lists);
                if (i > 1)
                {
                    allocated += GC.GetAllocatedBytesForCurrentThread() - start;
                }

                // The second frame still has work of the first: it is in neither.
                string? part = i switch
                {
                    0 => first,
                    1 => null,
                    _ => others,
                };
                parts.Add(part);
                if (part is not null)
                {
                    times[part + "_draw"].Add(draw);
                    times[part + "_present"].Add(present);
                }

                while (target.TryReadGpu(out int measured, out double gpu))
                {
                    if (parts[measured] is { } of)
                    {
                        times[of + "_gpu"].Add(gpu);
                    }
                }
            }
        }
    }

    // One frame once the compositor took the one before: the time of the draw, and of the present with the tree's commit.
    private static (double Draw, double Present) Frame(D3D11Renderer renderer, DisplayList[] lists)
    {
        _ = WaitForSingleObject((HANDLE)renderer.FrameLatencyWaitableObject, 1_000);
        MSG message;
        while (PeekMessageW(&message, HWND.NULL, 0, 0, PM.PM_REMOVE))
        {
            _ = DispatchMessageW(&message);
        }

        long start = Stopwatch.GetTimestamp();
        renderer.Draw(lists, Clear);
        long drawn = Stopwatch.GetTimestamp();
        renderer.Present();
        return (Stopwatch.GetElapsedTime(start, drawn).TotalMilliseconds, Stopwatch.GetElapsedTime(drawn).TotalMilliseconds);
    }

    private static DisplayList Rectangles(int count, float left, float top, float width, float height, uint color)
    {
        var list = new DisplayList();
        list.FillRect(left, top, width, height, Color.FromRgb(0xF5F5F5));
        for (int i = 0; i < count; i++)
        {
            list.FillRect(
                left + ((i % 20) * (width / 20)),
                top + (i / 20 * (height * 20 / count)),
                width / 24,
                height * (16f / count),
                Color.FromRgb(color)
            );
        }

        return list;
    }

    private sealed class EmptyView : INativeView
    {
        public bool IsOpaque => true;

        public void Attached(nint layer) { }

        public void Resized(int width, int height) { }

        public void Detached() { }

        public void Refused() => throw new InvalidOperationException("The window could not move to DirectComposition.");
    }
}
