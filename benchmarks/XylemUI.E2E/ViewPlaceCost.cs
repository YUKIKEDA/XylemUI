using System.Diagnostics;
using System.Numerics;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;

namespace XylemUI.E2E;

// The part of a frame that gives the native views their places (WindowComposition.Place; design §5.0.6, rows NV1 and WV1), on its own:
// no frame is drawn and the window is never shown, so neither the GPU nor the display's refresh is in the figures. A window that has
// no native view and had none the frame before does not run this part at all. The modes:
// - "none": a list with no native view, the least this part can do.
// - "rest", "scroll", and "turn": the lists of ViewScene, with the view in the same place, moved, and turned each frame.
// - "zoom": a transform around the view that enlarges it by another amount each frame, from 1 to 2 and back.
// Figures of each mode, of 101 samples after 20 unmeasured: ns_<mode>_p50 and ns_<mode>_min, the time of one frame's call, each sample
// the mean of 50 rounds of the mode's 120 frames (the tree is committed after a round, outside the time); bytes_<mode>, what the calls
// of 10 rounds allocate.
internal static class ViewPlaceCost
{
    private const int Frames = 120;
    private const int Rounds = 50;
    private const int Samples = 101;
    private const int Warmup = 20;
    private static readonly string[] Modes = ["none", "rest", "scroll", "turn", "zoom"];

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("view-place");
        foreach (string mode in Modes)
        {
            Measure(report, mode);
        }

        return 0;
    }

    private static void Measure(Report report, string mode)
    {
        using var window = new Win32Window("view-place", 800, 600);
        using var view = new ViewScene(mode == "zoom" ? "rest" : mode);
        using WindowComposition composition = WindowComposition.TryCreate((HWND)window.Handle)
            ?? throw new InvalidOperationException("The window's tree could not be made.");
        DisplayList[] lists = [.. Enumerable.Range(0, Frames).Select(frame => List(view, mode, frame))];
        var times = new double[Samples];
        for (int i = -Warmup; i < Samples; i++)
        {
            long ticks = 0;
            for (int round = 0; round < Rounds; round++)
            {
                long start = Stopwatch.GetTimestamp();
                Round(composition, lists);
                ticks += Stopwatch.GetTimestamp() - start;
                composition.Commit(wait: false);
            }

            if (i >= 0)
            {
                times[i] = ticks * 1e9 / Stopwatch.Frequency / (Rounds * Frames);
            }
        }

        long bytes = 0;
        for (int round = 0; round < 10; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Round(composition, lists);
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            composition.Commit(wait: false);
        }

        // The view has one layer from the first frame to the last, or the calls placed something else than the mode says.
        int layers = mode == "none" ? 0 : 1;
        if (view.Attaches != layers || view.Sizes != layers)
        {
            throw new InvalidOperationException($"{mode}: {view.Attaches} layers and {view.Sizes} sizes, not {layers} of each.");
        }

        Array.Sort(times);
        report.Number($"ns_{mode}_p50", times[Samples / 2]);
        report.Number($"ns_{mode}_min", times[0]);
        report.Number($"bytes_{mode}", bytes);
    }

    private static void Round(WindowComposition composition, DisplayList[] lists)
    {
        for (int i = 0; i < lists.Length; i++)
        {
            composition.Place(new ReadOnlySpan<DisplayList>(ref lists[i]), pictures: 0);
        }
    }

    private static DisplayList List(ViewScene view, string mode, int frame)
    {
        var list = new DisplayList();
        if (mode != "zoom")
        {
            view.Draw(list, frame);
            return list;
        }

        int phase = frame < Frames / 2 ? frame : Frames - frame;
        list.PushTransform(Matrix3x2.CreateScale(1 + (phase / (Frames / 2f))));
        list.NativeView(view, 150, 150, 300, 200);
        list.Pop();
        return list;
    }
}
