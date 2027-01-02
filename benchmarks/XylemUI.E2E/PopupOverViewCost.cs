using System.Diagnostics;
using System.Numerics;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.E2E;

// The popups over a native view (design §5.0.6, "ポップアップの層の持ち方", row NV1). It opens a window. The renderer draws at the size
// given, whatever the window's is, on the hardware device: a list of 400 rectangles, and the scene's popups over it, each of 100.
//   popup-over-view <width> <height> [rounds] [scene]
// The scenes: `plain`, a menu in a window with no native view; the others over a native view that shows nothing: `menu`; `grow` and
// `move`, a menu that grows or moves in each frame; `pair` and `three`, popups apart and over each other; `dialog`, with a backdrop.
// Each round draws 20 frames with the popups and 20 without them, each after the compositor took the one before, so that no present
// waits for it. Times in ms on the UI thread, of the draw and of the present with the tree's commit:
//   open, open2, opened         the first frame with the popups, the second, and the 18 after them
//   close, close2, closed       the same without them
//   *_gpu                       the GPU's time of the frame; null where the GPU gave none: gpu_frames_skipped counts the frames not
//                               measured while older ones had no result yet, gpu_clock_changes those whose clock changed
//   *_done                      in frames of their own: from the end of the draw, with the present, until the GPU had finished the
//                               frame, each after a pause in which the display takes the frame before it
//   *_interval                  from the frame's start to the next one's: a frame that held the compositor up has a longer one
//   missed_frames               the intervals longer than 1.5 refreshes of the monitor, of `frames`; missed_frames_open, those with the popups open
//   steady_bytes                the bytes the UI thread allocated in those 18
//   remakes_per_opening         how often a picture got another place or size while open
//   video_*_mb                  the process's video memory before the first opening, open, and after the last closing
internal static unsafe class PopupOverViewCost
{
    private const int Frames = 20;
    private static readonly Color Clear = Color.FromRgb(0xFFFFFF);

    public static int Run(int width, int height, int rounds, string scene)
    {
        UiThread.Initialize();
        using var report = new Report("popup-over-view");
        report.Number("width", width);
        report.Number("height", height);
        report.Number("rounds", rounds);
        Measure(report, scene, width, height, rounds);
        return 0;
    }

    // The lists of the popups in a frame after the opening.
    private static DisplayList[] Popups(string scene, int frame, int width, int height) =>
        scene switch
        {
            "plain" or "menu" => [Popup(width / 4, height / 4, 320, 480)],
            "grow" => [Popup(width / 4, height / 4, 320, 100 + (frame * 20))],
            "move" => [Popup((width / 4) + (frame * 12), (height / 4) + (frame * 12), 320, 480)],
            "pair" => [Popup(40, 40, 320, 480), Popup(width - 360, height - 520, 320, 480)],
            "three" => [Popup(40, 40, 320, 480), Popup(344, 80, 320, 480), Popup(648, 120, 320, 480)],
            "dialog" => [Dialog(width, height)],
            _ => throw new ArgumentException($"There is no scene {scene}.", nameof(scene)),
        };

    private static DisplayList Popup(float left, float top, float width, float height)
    {
        var list = new DisplayList();
        list.GatherInk();
        list.DrawShadow(left, top, width, height, default, new BoxShadow(new Color(0, 0, 0, 77), new Vector2(0, 8), 16));
        Rectangles(list, 100, left, top, width, height, 0x4080C0);
        return list;
    }

    private static DisplayList Dialog(int width, int height)
    {
        var list = new DisplayList();
        list.GatherInk();
        list.FillRect(0, 0, width, height, new Color(0, 0, 0, 77));
        Rectangles(list, 100, (width / 2) - 300, (height / 2) - 200, 600, 400, 0x4080C0);
        return list;
    }

    private static void Measure(Report report, string scene, int width, int height, int rounds)
    {
        using var window = new Win32Window("popup-over-view", 800, 600);
        MonitorChoice.Place(window.Handle);
        window.Show();
        MonitorChoice.KeepOnTop(window.Handle);
        using D3D11Renderer renderer = D3D11Renderer.Create(window.Handle, width, height);
        var main = new DisplayList();
        Rectangles(main, 400, 0, 0, width, height, 0xE0E0E0);
        if (scene != "plain")
        {
            main.NativeView(new EmptyView(), 100, 100, width / 2, height / 2);
        }

        DisplayList[] closed = [main];
        var open = new DisplayList[Frames][];
        for (int i = 0; i < Frames; i++)
        {
            open[i] = [main, .. Popups(scene, i, width, height)];
        }

        var times = new Dictionary<string, List<double>>();
        foreach (string part in (string[])["open", "open2", "opened", "close", "close2", "closed"])
        {
            times[part + "_draw"] = new(rounds * Frames);
            times[part + "_present"] = new(rounds * Frames);
            times[part + "_gpu"] = new(rounds * Frames);
            times[part + "_interval"] = new(rounds * Frames);
        }

        times["opened_done"] = new(rounds * Frames);
        times["closed_done"] = new(rounds * Frames);
        for (int i = 0; i < 30; i++)
        {
            _ = Frame(renderer, closed);
        }

        (double Video, double Private) before = TabOverviewCost.Read();
        IRenderTarget target = renderer;
        target.MeasureGpu(true);
        var parts = new List<string>(rounds * Frames * 2);
        long allocated = 0;
        int missed = 0;
        long started = 0;
        string shownPart = string.Empty;
        int missedOpen = 0;
        double longest = 1_500.0 / MonitorChoice.RefreshHz;
        for (int round = 0; round < rounds; round++)
        {
            Frameset(null, "open");
            Frameset(closed, "close");
        }

        // The pictures of one opening, apart from the frames whose bytes are counted.
        int remakes = 0;
        Vector4[] regions = [];
        for (int i = 0; i < Frames; i++)
        {
            _ = Frame(renderer, open[i]);
            Vector4[] now = renderer.PictureRegions;
            remakes += i > 0 && !now.AsSpan().SequenceEqual(regions) ? 1 : 0;
            regions = now;
        }

        int pictures = renderer.PictureCount;
        for (int i = 0; i < Frames; i++)
        {
            _ = Frame(renderer, closed);
        }

        (double Video, double Private) after = TabOverviewCost.Read();
        for (int i = 0; i < Frames; i++)
        {
            _ = Frame(renderer, open[i]);
        }

        (double Video, double Private) shown = TabOverviewCost.Read();
        for (int round = 0; round < rounds; round++)
        {
            for (int i = 0; i < Frames * 2; i++)
            {
                // With no pause some runs took a refresh's length for each frame, open and closed alike, for the GPU held the frame back.
                Sleep(40);
                (_, double present, _) = Frame(renderer, i < Frames ? open[i] : closed);
                long presented = Stopwatch.GetTimestamp();
                _ = WaitForSingleObject((HANDLE)renderer.LastFrameDoneEvent, 1_000);
                if (i % Frames > 1)
                {
                    times[i < Frames ? "opened_done" : "closed_done"].Add(present + Stopwatch.GetElapsedTime(presented).TotalMilliseconds);
                }
            }
        }

        foreach ((string part, List<double> values) in times)
        {
            report.Series(part, values);
        }

        report.Number("pictures", pictures);
        report.Number("remakes_per_opening", remakes);
        report.Number("frames", rounds * Frames * 2);
        report.Number("missed_frames", missed);
        report.Number("missed_frames_open", missedOpen);
        report.Number("gpu_clock_changes", renderer.GpuClockChanges);
        report.Number("gpu_frames_skipped", renderer.GpuFramesSkipped);
        report.Number("steady_bytes", allocated);
        report.Number("video_before_mb", before.Video);
        report.Number("video_after_mb", after.Video);
        report.Number("video_open_mb", shown.Video);
        report.Number("private_before_mb", before.Private);
        report.Number("private_after_mb", after.Private);
        report.Number("private_open_mb", shown.Private);

        void Frameset(DisplayList[]? lists, string first)
        {
            for (int i = 0; i < Frames; i++)
            {
                long start = GC.GetAllocatedBytesForCurrentThread();
                (double draw, double present, long at) = Frame(renderer, lists ?? open[i]);
                if (i > 1)
                {
                    allocated += GC.GetAllocatedBytesForCurrentThread() - start;
                }

                string part = i switch
                {
                    0 => first,
                    1 => first + "2",
                    _ => first == "open" ? "opened" : "closed",
                };
                parts.Add(part);
                if (started != 0)
                {
                    double interval = Stopwatch.GetElapsedTime(started, at).TotalMilliseconds;
                    times[shownPart + "_interval"].Add(interval);
                    missed += interval > longest ? 1 : 0;
                    missedOpen += interval > longest && shownPart.StartsWith("open", StringComparison.Ordinal) ? 1 : 0;
                }

                started = at;
                shownPart = part;
                times[part + "_draw"].Add(draw);
                times[part + "_present"].Add(present);

                while (target.TryReadGpu(out int measured, out double gpu))
                {
                    times[parts[measured] + "_gpu"].Add(gpu);
                }
            }
        }
    }

    // One frame once the compositor took the one before: the time of the draw, and of the present with the tree's commit.
    private static (double Draw, double Present, long Start) Frame(D3D11Renderer renderer, DisplayList[] lists)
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
        return (Stopwatch.GetElapsedTime(start, drawn).TotalMilliseconds, Stopwatch.GetElapsedTime(drawn).TotalMilliseconds, start);
    }

    private static void Rectangles(DisplayList list, int count, float left, float top, float width, float height, uint color)
    {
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
    }

    // The edge between the bands of a fading backdrop and the dialog's picture, read from the images the compositor shows. The backdrop's
    // alpha goes up and down by 8 a frame over a white window, so that a frame between them is 8 levels.
    public static int Fade(int frames)
    {
        UiThread.Initialize();
        using var report = new Report("popup-fade");
        const int width = 760;
        const int height = 540;
        using var window = new Win32Window("popup-fade", 800, 600);
        MonitorChoice.Place(window.Handle);
        window.Show();
        MonitorChoice.KeepOnTop(window.Handle);
        using D3D11Renderer renderer = D3D11Renderer.Create(window.Handle, width, height);
        DisplayList main = new();
        main.FillRect(0, 0, width, height, Color.FromRgb(0xFFFFFF));
        main.NativeView(new EmptyView(), 10, 10, 20, 20);
        var lists = new DisplayList[50][];
        for (int i = 0; i < lists.Length; i++)
        {
            var backdrop = new Color(0, 0, 0, (byte)(8 * (i < 25 ? i + 1 : 50 - i)));
            var list = new DisplayList();
            list.GatherInk();
            list.FillRect(0, 0, width, height, backdrop);
            list.FillRect(300, 230, 160, 110, Color.FromRgb(0x4080C0));
            lists[i] = [main, list];
        }

        for (int i = 0; i < 30; i++)
        {
            _ = Frame(renderer, lists[0]);
        }

        POINT corner = default;
        _ = ClientToScreen((HWND)window.Handle, &corner);
        POINT origin = corner;
        bool stop = false;
        int read = 0;
        int levels = 0;
        int body = 0;
        int last = -1;
        Exception? failure = null;
        var differences = new double[4][];
        for (int i = 0; i < 4; i++)
        {
            differences[i] = new double[frames * 2];
        }

        var reader = new Thread(() =>
        {
            try
            {
                DisplayWatch.ReadPixels(
                    origin,
                    [(255, 288), (256, 288), (511, 288), (512, 288), (384, 191), (384, 192), (384, 383), (384, 384), (380, 280)],
                    () => Volatile.Read(ref stop) || read == frames * 2,
                    pixels =>
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            differences[i][read] = Math.Abs((int)(pixels[2 * i] & 0xFF) - (int)(pixels[(2 * i) + 1] & 0xFF));
                        }

                        levels += (int)(pixels[0] & 0xFF) != last ? 1 : 0;
                        last = (int)(pixels[0] & 0xFF);
                        body += (pixels[8] & 0xFFFFFF) == 0x4080C0 ? 1 : 0;
                        read++;
                    }
                );
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        reader.Start();
        for (int i = 0; i < frames; i++)
        {
            _ = Frame(renderer, lists[i % lists.Length]);
        }

        Volatile.Write(ref stop, true);
        reader.Join();
        if (failure is not null)
        {
            throw new InvalidOperationException("The screen could not be read.", failure);
        }

        int off = 0;
        int one = 0;
        double most = 0;
        for (int i = 0; i < read; i++)
        {
            double difference = Math.Max(Math.Max(differences[0][i], differences[1][i]), Math.Max(differences[2][i], differences[3][i]));
            off += difference > 1 ? 1 : 0;
            one += difference == 1 ? 1 : 0;
            most = Math.Max(most, difference);
        }

        report.Number("images", read);
        report.Number("images_of_a_new_level", levels);
        report.Number("images_with_the_body", body);
        report.Number("images_with_an_edge", off);
        report.Number("images_one_level_apart", one);
        report.Number("most_levels_apart", most);
        return 0;
    }

    private sealed class EmptyView : INativeView
    {
        public bool IsOpaque => true;

        public void Attached(nint layer, INativeViewSite site) { }

        public void Resized(int width, int height, float scale) { }

        public void Detached() { }

        public void Refused() => throw new InvalidOperationException("The window could not move to DirectComposition.");
    }
}
