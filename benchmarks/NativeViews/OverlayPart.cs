using System.Diagnostics;

namespace NativeViews;

/// <summary>
/// Part overlay (question 2 of row NV0): a window on DirectComposition shows its frame on one visual; a second
/// transparent swap chain is opened above it on its own visual, as the popup layer above a WebView is (design §5.0.6,
/// decision 2), shows a half-transparent red rectangle, and is closed again, over and over. Reports per cycle the UI-thread
/// time to open (swap chain, first present, commit) and to close, the GPU memory and private bytes with the layer open
/// and closed, and whether the capture shows the blend inside the rectangle and the frame alone outside it.
/// </summary>
internal static unsafe class OverlayPart
{
    private const int Width = 640;
    private const int Height = 400;

    // The overlay's rectangle and color (premultiplied: red 1 at alpha 0.5).
    private const int Left = 200;
    private const int Top = 120;
    private const int Right = 440;
    private const int Bottom = 280;

    public static void Run(TimeSpan until)
    {
        using var gpu = new Gpu();
        using var window = new Window("NV0 overlay", Width, Height, noRedirectionBitmap: true);
        window.Show();
        using var composition = new Composition(window.Handle);
        var baseVisual = composition.NewVisual();
        using var baseChain = SwapChain.ForComposition(gpu, Width, Height);
        Composition.SetContent(baseVisual, baseChain);
        Composition.Add(composition.Root, baseVisual);
        Marker.Draw(baseChain, 0);
        _ = baseChain.Present();
        composition.Commit();
        using var capture = new Capture(gpu, window.Handle);

        var open = new List<double>();
        var close = new List<double>();
        long baseMemory = gpu.LocalMemory();
        long basePrivate = Gpu.PrivateBytes();
        long openMemory = 0;
        long openPrivate = 0;
        int cycles = 0;
        int wrongOpen = 0;
        int wrongClosed = 0;
        long end = Stopwatch.GetTimestamp() + (long)(until.TotalSeconds * Stopwatch.Frequency);
        while (Stopwatch.GetTimestamp() < end && window.Pump())
        {
            long start = Stopwatch.GetTimestamp();
            var overlayVisual = composition.NewVisual();
            var overlay = SwapChain.ForComposition(gpu, Width, Height);
            overlay.Clear(0, 0, 0, 0);
            overlay.Fill(Left, Top, Right, Bottom, 0.5f, 0, 0, 0.5f);
            _ = overlay.Present();
            Composition.SetContent(overlayVisual, overlay);
            Composition.Add(composition.Root, overlayVisual);
            composition.Commit();
            open.Add(Ms(start));

            window.PumpFor(TimeSpan.FromMilliseconds(200));
            openMemory = gpu.LocalMemory();
            openPrivate = Gpu.PrivateBytes();
            if (!Sample(capture, window, expectOverlay: true))
            {
                wrongOpen++;
            }

            start = Stopwatch.GetTimestamp();
            Composition.Remove(composition.Root, overlayVisual);
            Composition.SetContent(overlayVisual, null);
            composition.Commit();
            overlay.Dispose();
            _ = overlayVisual->Release();
            close.Add(Ms(start));

            window.PumpFor(TimeSpan.FromMilliseconds(200));
            if (!Sample(capture, window, expectOverlay: false))
            {
                wrongClosed++;
            }

            cycles++;
        }

        (double openMedian, double openMax) = Report.Spread(open);
        (double closeMedian, double closeMax) = Report.Spread(close);
        Report.Line(
            "overlay",
            ("cycles", cycles),
            ("open_ms_median", openMedian),
            ("open_ms_max", openMax),
            ("close_ms_median", closeMedian),
            ("close_ms_max", closeMax),
            ("wrong_open", wrongOpen),
            ("wrong_closed", wrongClosed)
        );
        Report.Line(
            "overlay_memory",
            ("gpu_local_closed_first", baseMemory),
            ("gpu_local_open", openMemory),
            ("gpu_local_closed_last", gpu.LocalMemory()),
            ("private_closed_first", basePrivate),
            ("private_open", openPrivate),
            ("private_closed_last", Gpu.PrivateBytes())
        );
        Composition.SetContent(baseVisual, null);
        _ = baseVisual->Release();
    }

    /// <summary>Reads the newest capture: inside the rectangle red over gray, outside gray; returns whether both hold.</summary>
    private static bool Sample(Capture capture, Window window, bool expectOverlay)
    {
        bool right = false;
        bool any = false;
        _ = capture.Poll(frame =>
        {
            (int X, int Y) client = window.ClientOriginInCapture();
            uint inside = frame.Pixel(client.X + ((Left + Right) / 2), client.Y + ((Top + Bottom) / 2));
            uint outside = frame.Pixel(client.X + Left - 40, client.Y + ((Top + Bottom) / 2));
            float g = Marker.Gray;
            uint gray = Marker.Rgb(g, g, g);
            uint blend = Marker.Rgb(0.5f + (g * 0.5f), g * 0.5f, g * 0.5f);
            right = Marker.Near(inside, expectOverlay ? blend : gray, 6) && Marker.Near(outside, gray, 6);
            any = true;
            if (!right)
            {
                Report.Line("overlay_wrong", ("expect_overlay", expectOverlay), ("inside", Marker.Hex(inside)), ("outside", Marker.Hex(outside)));
            }
        });
        return any && right;
    }

    private static double Ms(long start) => (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
}
