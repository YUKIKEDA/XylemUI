using System.Diagnostics;
using System.Numerics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;
using XylemUI.Text;

namespace XylemUI.E2E;

// `paths uneven-first [--warp] [--wait <ms>]`: the first frame that draws under different scales in x and y (Issue #1886), in a process
// whose window drew 120 frames without one, 16 ms apart, in clips and turns. First with boxes alone, then with curves too: each needs a
// shader of its own. --wait changes how long the driver is given before they are drawn with it; 0 draws with it at once.
//
// - usual_ms, usual_total_ms: the frames before.
// - first_boxes_ms, second_boxes_ms, first_curves_ms, second_curves_ms: the draw on the UI thread; _cpu_ms the part in which the thread
//   ran, and _total_ms with the wait for the GPU.
// - later_ms, later_max_ms, later_total_max_ms: the frames of the next 1.5 seconds, in which the shaders become ready. later_total_max_frame
//   is the longest one's number, and last_stand_in_frame the last one's that still drew with a shader of even scales (-1 for none).
//
// `paths even-first [--warp]`: to compare with, the first frame that draws turned boxes and curves ("first_both") after 120 frames that drew
// them upright: with two shaders that were made with the device, each drawn with for the first time.
//
// `paths uneven-create [--warp]`: after the same 120 frames, the time of the call that makes each of those shaders, and of all.
internal static unsafe partial class PathCost
{
    private static int Uneven(bool warp, int adapter, int wait, string scene)
    {
        UiThread.Initialize();
        using var report = new Report("paths");
        report.Text("scene", scene);
        report.Text("device", warp ? "warp" : "hardware");
        report.Number("wait_ms", (long)wait);
        using ComPtr<IDXGIAdapter1> gpu = adapter < 0 ? default : Adapter(adapter);
        using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(1920, 1200, warp, (IDXGIAdapter*)gpu.Get());
        if (wait >= 0)
        {
            SetUnevenWait(renderer, TimeSpan.FromMilliseconds(wait));
        }

        var list = new DisplayList();
        using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
        double cyclesPerMillisecond = CyclesPerMillisecond();
        List<double> usual = [];
        List<double> usualTotal = [];

        // Whether the frames draw without a clip and a turn.
        bool even = scene == "even-first";
        for (int frame = 0; frame < 120; frame++)
        {
            (double time, _, double total) = Draw(boxes: false, curves: false);
            usual.Add(time);
            usualTotal.Add(total);
            Thread.Sleep(16);
        }

        Write(report, "usual_ms", usual);
        Write(report, "usual_total_ms", usualTotal);
        if (scene == "uneven-create")
        {
            CreateUneven(report, renderer);
            return 0;
        }

        if (even)
        {
            even = false;
            Number("first_both", Draw(boxes: false, curves: false));
            Number("second_both", Draw(boxes: false, curves: false));
            return 0;
        }

        Number("first_boxes", Draw(boxes: true, curves: false));
        Number("second_boxes", Draw(boxes: true, curves: false));
        Number("first_curves", Draw(boxes: true, curves: true));
        Number("second_curves", Draw(boxes: true, curves: true));
        List<double> later = [];
        List<double> laterTotal = [];
        int lastStandIn = -1;
        long start = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < 1500)
        {
            Thread.Sleep(16);
            (double time, _, double total) = Draw(boxes: true, curves: true);
            later.Add(time);
            laterTotal.Add(total);
            if (((IRenderTarget)renderer).DrewStandIns)
            {
                lastStandIn = later.Count - 1;
            }
        }

        report.Number("later_max_ms", later.Max());
        report.Number("later_total_max_ms", laterTotal.Max());
        report.Number("later_total_max_frame", (long)laterTotal.IndexOf(laterTotal.Max()));
        report.Number("last_stand_in_frame", (long)lastStandIn);
        Write(report, "later_ms", later);
        Write(report, "later_total_ms", laterTotal);
        return 0;

        void Number(string name, (double Time, double Processor, double Total) measured)
        {
            report.Number(name + "_ms", measured.Time);
            report.Number(name + "_cpu_ms", measured.Processor);
            report.Number(name + "_total_ms", measured.Total);
        }

        (double Time, double Processor, double Total) Draw(bool boxes, bool curves)
        {
            list.Reset(1);
            for (int i = 0; i < 20; i++)
            {
                var middle = new Vector2((i * 74) + 37, 28);
                if (even)
                {
                    Cell(middle, boxes: true, curves: true);
                    continue;
                }

                list.PushTransform(Matrix3x2.CreateRotation(0.2f, middle));
                Cell(middle, boxes: true, curves: true);
                list.Pop();
            }

            if (even)
            {
                return Time();
            }

            list.PushClip(10, 110, 200, 60, new CornerRadii(8));
            Cell(new Vector2(47, 138), boxes: true, curves: true);
            list.Pop();
            for (int i = 0; i < 4 && boxes; i++)
            {
                var middle = new Vector2((i * 74) + 37, 208);
                list.PushTransform(Matrix3x2.CreateScale(1.2f, 1 / 1.2f, middle));
                Cell(middle, boxes: true, curves);
                list.Pop();
            }

            return Time();
        }

        (double Time, double Processor, double Total) Time()
        {
            atlas.BeginFrame();
            ulong cycles = Cycles();
            long started = Stopwatch.GetTimestamp();
            renderer.Draw(list, Color.FromRgb(0x202020), atlas);
            double time = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            double processor = (Cycles() - cycles) / cyclesPerMillisecond;
            _ = renderer.ReadPixel(0, 0);
            return (time, processor, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }

        void Cell(Vector2 middle, bool boxes, bool curves)
        {
            var color = Color.FromRgb(0x4040C0);
            if (boxes)
            {
                list.FillRect(middle.X - 27, middle.Y - 20, 54, 40, color, new CornerRadii(8), new Border(new BorderWidths(1), color));
            }

            if (curves)
            {
                list.DrawEllipse(middle.X, middle.Y, 12, 16, new Stroke(Color.FromRgb(0xC04040), 2));
            }
        }
    }

    private static void SetUnevenWait(D3D11Renderer renderer, TimeSpan wait) => renderer.UnevenShaders.Wait = wait;

    // Asked whether a shader is ready for the first time, the renderer makes it.
    private static void CreateUneven(Report report, D3D11Renderer renderer)
    {
        double sum = 0;
        foreach (PixelKind kind in Enum.GetValues<PixelKind>())
        {
            if (kind == PixelKind.Blur)
            {
                continue;
            }

            // A frame makes one.
            renderer.UnevenShaders.BeginFrame();
            long start = Stopwatch.GetTimestamp();
            _ = renderer.UnevenShaders.IsReady(kind);
            double time = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            report.Number("create_" + kind.ToString().ToLowerInvariant() + "_ms", time);
            sum += time;
        }

        report.Number("create_all_ms", sum);
    }
}
