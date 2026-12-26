using System.Diagnostics;

namespace NativeViews;

/// <summary>
/// Part flip (question 1 of row NV0): an opaque window presents with CreateSwapChainForHwnd, then moves to
/// DirectComposition while it keeps showing frames, as a window does when it gets its first WebView (design §5.0.6,
/// decision 3). Every frame carries its number (<see cref="Marker"/>); the capture of the window reads each composed
/// frame back. A flicker is a composed frame whose number or background does not read back, or whose number goes back.
/// Reports, before and after the move: GPU time of the frame's work, present-to-composition time, private bytes and the
/// GPU memory of the process; and the time the move itself takes on the UI thread.
/// </summary>
/// <remarks>
/// Two orders are run, one window each: "target-first" makes the DirectComposition target, its visual and the new swap
/// chain, presents the next frame into it and commits before the window's swap chain is released; "release-first"
/// releases the window's swap chain first. The window is made without WS_EX_NOREDIRECTIONBITMAP: a style that cannot be
/// changed after the window is made, so a window that moves keeps its redirection surface.
/// </remarks>
internal static unsafe class FlipPart
{
    private const int Width = 640;
    private const int Height = 400;

    public static void Run(TimeSpan until)
    {
        TimeSpan each = until / 2;
        RunOrder("target-first", each);
        RunOrder("release-first", each);
    }

    private static void RunOrder(string order, TimeSpan time)
    {
        using var gpu = new Gpu();
        using var window = new Window("NV0 flip " + order, Width, Height);
        window.Show();
        var swapChain = SwapChain.ForWindow(gpu, window.Handle, Width, Height);
        Composition? composition = null;
        SwapChain? compositionChain = null;
        TerraFX.Interop.DirectX.IDCompositionVisual3* visual = null;
        using var capture = new Capture(gpu, window.Handle);
        Report.Line("flip_start", ("order", order), ("border_removed", capture.BorderRemoved));

        var presented = new Dictionary<int, long>();
        var stats = new Stats[2] { new(), new() };
        int phase = 0;
        int lastRead = -1;
        long memoryBefore = 0;
        long privateBefore = 0;
        long end = Stopwatch.GetTimestamp() + (long)(time.TotalSeconds * Stopwatch.Frequency);
        long switchAt = Stopwatch.GetTimestamp() + (long)(time.TotalSeconds * Stopwatch.Frequency / 2);
        int index = 0;

        void ReadFrame(CapturedFrame frame)
        {
            (int X, int Y) client = window.ClientOriginInCapture();
            int read = Marker.Read(frame, client);
            bool background = Marker.BackgroundHolds(frame, client, Width, Height);
            Stats stat = stats[phase];
            stat.Captured++;
            if (read < 0 || !background || read < lastRead)
            {
                stat.Bad++;
                Report.Line(
                    "flip_bad_frame",
                    ("order", order),
                    ("phase", phase == 0 ? "hwnd" : "dcomp"),
                    ("read", read),
                    ("last", lastRead),
                    ("background", background),
                    ("center", Marker.Hex(frame.Pixel(client.X + (Width / 2), client.Y + (Height / 2))))
                );
            }

            if (read >= 0 && presented.TryGetValue(read, out long at))
            {
                stat.Latency.Add((frame.Time - Capture.ToHundredNanoseconds(at)) / 10_000.0);
            }

            if (read > lastRead)
            {
                lastRead = read;
            }
        }

        while (Stopwatch.GetTimestamp() < end && window.Pump())
        {
            if (phase == 0 && Stopwatch.GetTimestamp() >= switchAt)
            {
                memoryBefore = gpu.LocalMemory();
                privateBefore = Gpu.PrivateBytes();
                long start = Stopwatch.GetTimestamp();
                if (order == "release-first")
                {
                    swapChain.Dispose();
                }

                composition = new Composition(window.Handle);
                visual = composition.NewVisual();
                compositionChain = SwapChain.ForComposition(gpu, Width, Height);
                Composition.SetContent(visual, compositionChain);
                Composition.Add(composition.Root, visual);

                index++;
                Marker.Draw(compositionChain, index);
                presented[index] = compositionChain.Present();
                composition.Commit();
                if (order == "target-first")
                {
                    swapChain.Dispose();
                }

                double switchMs = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                phase = 1;
                Report.Line("flip_switch", ("order", order), ("ui_ms", switchMs), ("frame", index));
                continue;
            }

            SwapChain target = phase == 0 ? swapChain : compositionChain!;
            index++;
            gpu.BeginTiming();
            Marker.Draw(target, index);
            double gpuUs = gpu.EndTiming();
            if (gpuUs >= 0)
            {
                stats[phase].Gpu.Add(gpuUs);
            }

            presented[index] = target.Present();
            stats[phase].Presented++;
            _ = capture.Poll(ReadFrame);
        }

        // The last frames composed after the loop.
        window.PumpFor(TimeSpan.FromMilliseconds(100));
        _ = capture.Poll(ReadFrame);
        long memoryAfter = gpu.LocalMemory();
        long privateAfter = Gpu.PrivateBytes();
        for (int p = 0; p < 2; p++)
        {
            (double gpuMedian, double gpuMax) = Report.Spread(stats[p].Gpu);
            (double latencyMedian, double latencyMax) = Report.Spread(stats[p].Latency);
            Report.Line(
                "flip_phase",
                ("order", order),
                ("phase", p == 0 ? "hwnd" : "dcomp"),
                ("presented", stats[p].Presented),
                ("captured", stats[p].Captured),
                ("bad", stats[p].Bad),
                ("gpu_us_median", gpuMedian),
                ("gpu_us_max", gpuMax),
                ("present_to_compose_ms_median", latencyMedian),
                ("present_to_compose_ms_max", latencyMax)
            );
        }

        Report.Line(
            "flip_memory",
            ("order", order),
            ("gpu_local_before", memoryBefore),
            ("gpu_local_after", memoryAfter),
            ("private_before", privateBefore),
            ("private_after", privateAfter)
        );

        if (visual != null)
        {
            Composition.SetContent(visual, null);
            _ = visual->Release();
        }

        compositionChain?.Dispose();
        composition?.Dispose();
        if (phase == 0)
        {
            swapChain.Dispose();
        }
    }

    private sealed class Stats
    {
        public int Presented;
        public int Captured;
        public int Bad;
        public readonly List<double> Gpu = [];
        public readonly List<double> Latency = [];
    }
}
