using System.Diagnostics;
using XylemUI.Platform.Windows;

namespace XylemUI.E2E;

// Frames of the scene, paced by the swap chain (design §11.3; roadmap row M1a): the CPU time of building the display list, of
// Draw (atlas upload, instances, the draw call), and of Present; the GPU time of the draws (timestamp queries); the time from
// each present call to the refresh that showed it (frame statistics); and the interval between frames. A frame whose interval
// is more than 1.5 times the median missed a refresh. `heavy` loads the GPU with full-window translucent rectangles. The text is
// ClearType where the window allows it, or grayscale with --gray (roadmap row T2); the report names it and the draws of a frame.
// --shapes, --curves, and --groups change the scene's rectangles (rows R4a, R4b, and R4c, Scene.Build), and
// --cross-fade gives those of --shapes a gradient halfway to one of another kind (row AN2); --scopes puts them in clips
// and transforms (row R4d), or draws avatars in place of them (row R11, Scene.BuildAvatars); --images draws them as images (row
// IM1). --view none, rest, scroll, or turn adds a scrolling area with a native view in it (row NV1, ViewScene). The plain scene's
// report adds the last frame's instances, commands, and states, and frame_bytes, the bytes its frames allocate from the build to
// the present. --view adds to it the thread's time on the processor in each frame, which a wait adds nothing to
// (QueryThreadCycleTime): thread_kcycles from one present's end to the next, present_kcycles in Present alone (the commit of the
// view's place included), and kcycles_per_ms, the rate to read them as time; and the places in the run of the frames that came late
// (late_at), that allocated (allocated_at), and that made a layer (layer_at). --tree draws the plain scene from a UI tree with
// WindowFrames (row V1b, TreeScene): build_ms is then the
// draw stage (the display list from the tree and its glyphs), layout_ms the layout pass after the boxes moved, and cpu_frame_ms
// leaves the layout out. --no-text leaves the line of text out of either scene, so that the draw stages compare the boxes alone.
// --hover (with --tree, row V1c) keeps the boxes still with a hovered background and moves the pointer between two of them each
// frame: input_ms is the input's delivery of the move, and the frame draws for the change of color alone.
// --scroll (with --tree, row V2) keeps the boxes still in a scroll container and changes its scroll position each frame: the frame
// draws them moved with no layout (layout_ms is the pass that finds nothing to do). --zoom (with --scroll, row I2) lets the container
// zoom and sets it at 1.5: the frame draws the boxes scaled as well as moved.
// --list virtual and --list for (with --tree, row P02e) put a box over 10,000 rows 20 high in place of the boxes, made with
// VirtualFor or with For, and scroll it 7 px each frame: layout_ms is the materialization stage with its layout passes. --list sticky
// (row B4) is the virtualized list in groups of 100 whose headers stay at the viewport's start. --bars (row B10, design §13.1, "The
// scroll group", "Measures" 2) puts the Fluent scroll bars that always show, expanded with the track and the arrows, on the scroll
// container of --scroll or on the list's box, dark: the frame draws them and moves the thumb with the position. Every 60 frames the
// scene hides the bars from the layout or shows them again, and build_ms_bars and build_ms_no_bars split the draw stage's frames
// by it, the two frames after each change left out: the two forms alternate in one process. --avatars N (with --tree, row B11,
// design §13.1, "そのほかの組") draws N Fluent avatars of size 32 at row R11's places, standing still, whose ring moves all the
// time (the activity changes between Active and Unset every 30 frames); every 60 frames the scene shows the same avatars with no
// activity and so no ring in their place, or back, and build_ms_halos, build_ms_no_halos, cpu_frame_ms_halos, and
// cpu_frame_ms_no_halos split the frames by it, the two frames after each change left out (TreeScene.ToggleAvatars).
// With --tree the scene draws in a window of the Windows host, through its window core (row PL1, Scene's `hosted`), on a thread in
// COM's single-threaded apartment (StaThread); the frames stay run by this callback. Its report adds host, presents (the target's
// presents, the first frame's and the resizes' included), frames_not_presented (frames, the warm ones included, whose RunFrame
// did not present), main_builds, text_input and accessibility_tree (whether the host made TSF, and whether a UIA client made the
// tree's accessibility tree), a11y_ms (the accessibility stage, which the tree scene runs and times before t0, so that build_ms
// and cpu_frame_ms keep what they timed on main's direct window), uia_provider and os_pointer (Scene's two experiments, read
// back), and with --hover hover_misses (moves after which the node the window's hit test gives at the move's point was not
// hovered), hover_on_other_box (moves whose point that test gives to a box other than the target: a later box over the target's
// middle), hover_other_box_index (the first such box's index in _boxes, or -1), hover_targets (the indexes of the two boxes the
// moves aim at, TreeScene.ChooseTargets), and layout_width and layout_height (the logical size the boxes' places wrap in). A hover
// run with a move that missed or hovered another box throws.
// `wmSize` (the `wm-size` scenario) runs the tree scene with its --resizes and --resizes-late through the host's WM_SIZE
// (HostResize) instead of the window core's Resize, and adds HostResize's fields.
internal static class Frames
{
    // How long the loop may run no frame before the scene ends with an error.
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(10);

    public static int Run(
        int frames,
        int heavy,
        bool warp,
        bool gray = false,
        bool shapes = false,
        bool curves = false,
        bool groups = false,
        int layers = 50,
        string scopes = "",
        int nested = 0,
        bool tree = false,
        bool noText = false,
        bool hover = false,
        bool scroll = false,
        bool zoom = false,
        bool bars = false,
        int avatars = 0,
        string list = "",
        int resizes = 0,
        int resizesLate = 0,
        bool images = false,
        bool wmSize = false,
        bool mica = false,
        bool crossFade = false,
        string view = ""
    )
    {
        if (view.Length > 0 && (tree || scopes.Length > 0))
        {
            throw new ArgumentException("--view draws over the plain scene: not with --tree or --scopes.");
        }

        UiThread.Initialize();

        // With `mica` (and the tree), the host's window shows Mica behind a composition swap chain (design §6.0.2, "測ること" 2).
        using var scene = new Scene("XylemUI E2E frames", warp, gray, hosted: tree, backdrop: mica ? WindowBackdrop.Mica : WindowBackdrop.Solid);

        if (view.Length > 0)
        {
            scene.StartView(view);
        }

        // The clock is set before the tree scene, whose WindowFrames presents its first frame on the synchronous resize path and
        // tells the window's scheduler, so that the scheduler counts the present that did not wait (design §2.11, "Presents that did
        // not wait"; Issue #679). The host set it when it made its renderer; the plain scene sets it here.
        if (!tree)
        {
            scene.StartFrameClock();
        }

        using TreeScene? treeScene = tree ? new TreeScene(scene, noText, hover, scroll, list, bars, avatars, zoom) : null;
        HostResize? hostResize = wmSize && treeScene is not null ? new HostResize(scene, treeScene.Target, resizes + resizesLate) : null;
        var layout = new List<double>(frames);
        var barsPhase = new List<int>(frames);
        var avatarPhase = new List<int>(frames);
        var input = new List<double>(frames);
        var accessibility = new List<double>(frames);
        scene.Renderer.StartMeasuringFrames();

        // A resize drag's frames, each presented on the synchronous resize path without waiting on the swap chain's object, and
        // told to the window's scheduler by the window core's WindowFrames: the object keeps a signal for each, up to 40 on the
        // measuring machine (PR #680's review), and the frames after them must not fall a refresh behind or stall.
        var coreResizes = new List<double>(resizes + resizesLate);
        for (int i = 0; i < resizes && treeScene is not null; i++)
        {
            Resize(treeScene, hostResize, coreResizes);
        }

        var build = new List<double>(frames);
        var draw = new List<double>(frames);
        var present = new List<double>(frames);
        var cpu = new List<double>(frames);
        var interval = new List<double>(frames);
        var gpu = new List<double>(frames);
        var latency = new List<double>(frames);
        var displayed = new DisplayedRefreshes();

        // A resize drag that starts while a frame waits for its late start (--resizes-late N, PR #695's review): N presents on the
        // synchronous resize path at the first loop iteration after frame 300 that finds the late start waiting, as WM_SIZE would
        // give inside the OS's modal loop.
        int lateResizes = resizesLate;
        Win32MessageLoop.IterationHook = () =>
        {
            if (lateResizes > 0 && treeScene is not null && scene.Frames.IsLateWaiting && interval.Count >= 300)
            {
                for (int i = 0; i < lateResizes; i++)
                {
                    Resize(treeScene, hostResize, coreResizes);
                }

                lateResizes = 0;
            }
        };

        // The bytes the plain scene's frames allocate, from the build to the present, the warm frames left out.
        const int Warm = 10;
        long frameBytes = 0;
        bool timesThread = view.Length > 0;
        var threadCycles = new List<double>(frames);
        var presentCycles = new List<double>(frames);
        List<double> allocatedAt = [];
        List<double> layerAt = [];
        ulong lastCycles = 0;
        int lastLayers = 0;
        int frame = 0;
        int notPresented = 0;
        long last = 0;

        // The loop's deadline (PR #943's review): a run whose frames stop, as when the tree's request replaces the callback after
        // the window was hidden or minimized, ends with an error after StallLimit with no frame, in place of a loop that only whoever
        // runs it can stop. Every report kept on the measuring machine (218, in .dev/logs on 2026-12-13) has an interval_ms_max of
        // 696 ms or less.
        long lastFrame = Stopwatch.GetTimestamp();
        bool stalled = false;
        SendOrPostCallback checkStall = _ =>
        {
            if (!stalled && frame < frames && Stopwatch.GetElapsedTime(lastFrame) > StallLimit)
            {
                stalled = true;
                Win32MessageLoop.Quit(1);
            }
        };

        // The plain scene's frame presents as WindowFrames does (row R2, design §2.11, "待つ順"): at once when the GPU finished the
        // frame presented before, or through the scheduler's RequestPresent, which handles messages until it has. Each frame posts a
        // callback after its draw, and message_delay_ms is the time until the loop ran it: the delay of input meanwhile.
        var messageDelay = new List<double>(frames);
        long drawnAt = 0;
        long frameStart = 0;
        long buildEnd = 0;
        long bytesBeforePresent = 0;
        long probeSent = 0;
        SendOrPostCallback probe = _ => messageDelay.Add(Stopwatch.GetElapsedTime(probeSent).TotalMilliseconds);
        Action? step = null;
        Action presentPlain = null!;
        void Finish(long t0, long t1, long t2, long t3)
        {
            build.Add(Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds);
            draw.Add(Stopwatch.GetElapsedTime(t1, t2).TotalMilliseconds);
            present.Add(Stopwatch.GetElapsedTime(t2, t3).TotalMilliseconds);
            cpu.Add(Stopwatch.GetElapsedTime(t0, t3).TotalMilliseconds);
            while (scene.Renderer.TryReadGpuMilliseconds(out double gpuMs))
            {
                gpu.Add(gpuMs);
            }

            if (scene.Renderer.TryReadPresentLatency(out double latencyMs, out _))
            {
                latency.Add(latencyMs);
            }

            if (frame >= Warm)
            {
                displayed.Read(scene.Renderer);
            }

            if (++frame < frames)
            {
                scene.Frames.RequestFrame(step!);
            }
            else
            {
                Win32MessageLoop.Quit();
            }
        }

        presentPlain = () =>
        {
            // A frame that waited for its present counts the wait in present_ms, from its draw's end: cpu_frame_ms is the frame's
            // time on the thread and in the loop's wait, as Present held it on main.
            long before = GC.GetAllocatedBytesForCurrentThread();
            ulong beforePresent = timesThread ? MessagesCost.ThreadCycles() : 0;
            scene.Renderer.Present();
            long t3 = Stopwatch.GetTimestamp();
            long frameAllocated = bytesBeforePresent + GC.GetAllocatedBytesForCurrentThread() - before;
            frameBytes += frame >= Warm ? frameAllocated : 0;
            if (timesThread)
            {
                ulong cycles = MessagesCost.ThreadCycles();
                presentCycles.Add((cycles - beforePresent) / 1000.0);
                threadCycles.Add((cycles - lastCycles) / 1000.0);
                lastCycles = cycles;
                if (frameAllocated > 0)
                {
                    allocatedAt.Add(frame);
                }

                if (scene.Renderer.LayerCount != lastLayers)
                {
                    lastLayers = scene.Renderer.LayerCount;
                    layerAt.Add(frame);
                }
            }

            // A callback that presents says so, or the next frame waits on the 16 ms timer in place of the swap chain (design
            // §2.11, I1c).
            scene.Frames.FramePresented();
            Finish(frameStart, buildEnd, drawnAt, t3);
        };
        step = () =>
        {
            long t0 = Stopwatch.GetTimestamp();
            if (last != 0)
            {
                interval.Add(Stopwatch.GetElapsedTime(last, t0).TotalMilliseconds);
            }

            last = t0;
            lastFrame = t0;
            long t1;
            long t2;
            long t3;
            if (treeScene is not null)
            {
                layout.Add(treeScene.Update(frame));
                barsPhase.Add(treeScene.BarsPhase);
                avatarPhase.Add(treeScene.AvatarPhase);
                input.Add(treeScene.InputMilliseconds);

                // The accessibility stage, timed apart and before t0: build_ms and cpu_frame_ms keep what they timed on main's
                // direct window, whose tree had no accessibility tree (PL1-e2e, "計測の後の調べ").
                accessibility.Add(treeScene.UpdateAccessibility());
                t0 = Stopwatch.GetTimestamp();
                treeScene.RunFrame();
                t1 = treeScene.Target.DrawStart;
                t2 = treeScene.Target.DrawEnd;
                t3 = treeScene.Target.PresentEnd;

                // The window core's WindowFrames told its scheduler of its present itself.
                if (t3 < t0)
                {
                    notPresented++;
                }
            }
            else
            {
                long bytes = GC.GetAllocatedBytesForCurrentThread();
                scene.Build(frame, heavy, shapes, curves, groups, layers, scopes, nested, noText, images, crossFade);
                t1 = Stopwatch.GetTimestamp();
                if (scene.Images is not null)
                {
                    scene.Renderer.Draw(scene.Lists, scene.Clear, scene.Atlas, scene.Images);
                }
                else
                {
                    scene.Renderer.Draw(scene.List, scene.Clear, scene.Atlas);
                }

                t2 = Stopwatch.GetTimestamp();
                bytesBeforePresent = GC.GetAllocatedBytesForCurrentThread() - bytes;
                (frameStart, buildEnd, drawnAt) = (t0, t1, t2);
                probeSent = t2;
                Win32MessageLoop.Dispatcher.PostCallback(probe, null, batched: false);
                nint gpuDone = scene.Renderer.LastFrameDoneEvent;
                if (gpuDone == 0)
                {
                    presentPlain();
                }
                else
                {
                    scene.Frames.RequestPresent(gpuDone, presentPlain);
                }

                return;
            }

            Finish(t0, t1, t2, t3);
        };

        // Every frame is the callback's, as on main: a request of the tree between frames (an activation, the OS's pointer) would
        // replace it and stop the run (TreeScene.SendFrameRequestsTo).
        treeScene?.SendFrameRequestsTo(step);
        scene.Frames.RequestFrame(step);
        using (
            ITimer deadline = TimeProvider.System.CreateTimer(
                _ => Win32MessageLoop.PostFromAnyThread(checkStall, null),
                null,
                TimeSpan.FromSeconds(1),
                TimeSpan.FromSeconds(1)
            )
        )
        {
            _ = Win32MessageLoop.Run();
        }

        Win32MessageLoop.IterationHook = null;
        if (stalled)
        {
            throw new TimeoutException($"No frame ran for {StallLimit.TotalSeconds} s, at frame {frame} of {frames}: the scene's loop stopped.");
        }

        // A scene checks that it measured what it says it measures (bench.mdc): the late resizes run only when a frame after frame
        // 300 waits for its late start, and a run where none did would report no resize and exit 0 (PR #943's review).
        if (lateResizes > 0)
        {
            throw new InvalidOperationException(
                $"--resizes-late {resizesLate}: no loop iteration after frame 300 found the late start waiting, so no late resize ran."
            );
        }

        // Read before the clock goes back to the timer, which forgets the period.
        double derivedPeriod = scene.Frames.DerivedPeriodMilliseconds;
        (long lateWakes, double latestWake) = scene.Frames.LateWakes;

        // The host's window leaves the loop's wait when the scene disposes it.
        if (!tree)
        {
            Scene.StopFrameClock();
        }

        scene.View?.Check(frames);

        // The first frames warm the atlas and the buffers; they are left out.
        double median = interval.Skip(Warm).Order().ElementAt(interval.Count / 2);
        int missed = interval.Skip(Warm).Count(ms => ms > 1.5 * median);
        using var report = new Report(
            wmSize ? "wm-size"
            : heavy == 0 ? "frames"
            : "frames-heavy"
        );
        report.Text("gpu", scene.Renderer.IsWarp ? "warp" : "hardware");
        report.Number("moved", scene.Renderer.IsMoved ? 1 : 0);
        report.Number("move_ms", scene.MoveMilliseconds);
        report.Text("swap_chain", scene.Renderer.IsComposed ? "composition" : "hwnd");
        report.Number("heavy", heavy);
        report.Text("coverage", scene.Coverage.ToString());
        report.Text("shapes", shapes ? "yes" : "no");
        report.Text("cross_fade", crossFade ? "yes" : "no");
        report.Text("curves", curves ? "yes" : "no");
        report.Text("groups", groups ? "yes" : "no");
        report.Text("images", images ? "yes" : "no");
        report.Text("scopes", scopes.Length > 0 ? scopes : "none");
        report.Text("tree", tree ? "yes" : "no");
        report.Text("view", view.Length > 0 ? view : "none asked");
        report.Number("view_moves", scene.View?.Moves ?? 0);
        report.Number("view_attached", scene.View?.Attaches ?? 0);
        report.Number("view_sized", scene.View?.Sizes ?? 0);
        report.Number("resizes", resizes);
        report.Number("resizes_late", resizesLate - lateResizes);
        report.Text("text", noText ? "no" : "yes");
        report.Text("hover", hover ? "yes" : "no");
        report.Text("scroll", scroll ? "yes" : "no");
        report.Text("zoom", zoom ? "yes" : "no");
        report.Text("bars", bars ? "yes" : "no");
        report.Text("list", list.Length > 0 ? list : "none");
        report.Number("avatars", avatars);
        report.Number("nested", nested);
        report.Number("layers", scene.Renderer.LayerCount);
        report.Number("layer_bytes", scene.Renderer.LayerBytes);
        report.Number("layers_refused", scene.Renderer.LayersRefused);
        report.Number("draws", scene.Renderer.LastDrawCount);
        if (!tree)
        {
            report.Number("instances", scene.Renderer.LastInstanceCount);
            report.Number("commands", scene.List.CommandCount);
            report.Number("states", scene.List.StateCount);
            report.Number("frame_bytes", frameBytes);
            if (timesThread)
            {
                report.Series("thread_kcycles", [.. threadCycles.Skip(Warm)]);
                report.Series("present_kcycles", [.. presentCycles.Skip(Warm)]);
                report.Number("kcycles_per_ms", MessagesCost.KilocyclesPerMillisecond());
                report.Values(
                    "late_at",
                    [.. Enumerable.Range(1, interval.Count).Where(i => i > Warm && interval[i - 1] > 1.5 * median).Select(i => (double)i)]
                );
                report.Values("allocated_at", [.. allocatedAt]);
                report.Values("layer_at", [.. layerAt]);
            }
        }

        report.Series("build_ms", [.. build.Skip(Warm)]);
        if (bars)
        {
            report.Series("build_ms_bars", [.. build.Where((_, i) => i >= Warm && barsPhase[i] == 1)]);
            report.Series("build_ms_no_bars", [.. build.Where((_, i) => i >= Warm && barsPhase[i] == 2)]);
        }

        if (avatars > 0)
        {
            report.Series("build_ms_halos", [.. build.Where((_, i) => i >= Warm && avatarPhase[i] == 1)]);
            report.Series("build_ms_no_halos", [.. build.Where((_, i) => i >= Warm && avatarPhase[i] == 2)]);
            report.Series("cpu_frame_ms_halos", [.. cpu.Where((_, i) => i >= Warm && avatarPhase[i] == 1)]);
            report.Series("cpu_frame_ms_no_halos", [.. cpu.Where((_, i) => i >= Warm && avatarPhase[i] == 2)]);
        }

        if (tree)
        {
            report.Series("layout_ms", [.. layout.Skip(Warm)]);
            if (hover)
            {
                report.Series("input_ms", [.. input.Skip(Warm)]);
            }
        }

        report.Series("draw_ms", [.. draw.Skip(Warm)]);
        report.Series("present_ms", [.. present.Skip(Warm)]);
        report.Series("cpu_frame_ms", [.. cpu.Skip(Warm)]);
        report.Series("gpu_ms", [.. gpu.Skip(Warm)]);
        report.Series("present_latency_ms", [.. latency.Skip(Warm)]);
        report.Series("interval_ms", [.. interval.Skip(Warm)]);
        report.Number("missed_frames", missed);
        report.Number("missed_refreshes", displayed.Missed);
        report.Number("refresh_answers", displayed.Answers);

        // Whether the window had the foreground at the end, one of the window states Issue #184 compares against missed frames.
        report.Number(
            "foreground",
            TerraFX.Interop.Windows.Windows.GetForegroundWindow() == (TerraFX.Interop.Windows.HWND)scene.Window.Handle ? 1 : 0
        );
        report.Number("topmost", MonitorChoice.IsTopmost(scene.Window.Handle) ? 1 : 0);

        // The frames run on the wait's timeout, and the signals taken without a frame for presents that did not wait (Issue #679).
        report.Number("frame_clock_timeouts", scene.Frames.ClockTimeouts);
        report.Number("signals_owed", scene.Frames.SignalsOwed);
        report.Number("late_starts", scene.Frames.LateStarts);
        report.Number("late_margin_ms", scene.Frames.LateStartMargin);
        report.Number("waits_after_at_once", scene.Frames.WaitsAfterAtOnce);
        report.Number("derived_period_ms", derivedPeriod);
        report.Number("late_wakes", lateWakes);
        report.Number("latest_wake_ms", latestWake);
        report.Number("frames_measured", interval.Count - Warm);
        report.Number("gpu_waits", scene.Frames.GpuWaits);
        report.Number("gpu_wait_timeouts", scene.Frames.GpuWaitTimeouts);
        report.Number("gpu_end_checks", scene.Frames.GpuEndChecks);
        report.Number("gpu_end_watches", scene.Frames.GpuEndWatches);
        if (!tree)
        {
            report.Series("message_delay_ms", [.. messageDelay.Skip(Warm)]);
        }

        report.Number("gpu_frames_skipped", scene.Renderer.GpuFramesSkipped);

        // What shows that the tree scene drew through the host, and the host's parts that were made (.cursor/rules/bench.mdc, a
        // scene's proof).
        if (treeScene is not null)
        {
            report.Text("host", "yes");
            report.Number("presents", treeScene.Target.Presents);
            report.Number("frames_not_presented", notPresented);
            report.Number("main_builds", treeScene.MainBuilds);
            report.Number("text_input", scene.HostWindow!.TextInput is null ? 0 : 1);
            report.Number("accessibility_tree", scene.Core!.Tree.MainWindow.HasAccessibilityTree ? 1 : 0);
            report.Series("a11y_ms", [.. accessibility.Skip(Warm)]);

            // The two experiments of the measurement (Scene's XYLEMUI_E2E_NO_UIA and XYLEMUI_E2E_NO_OS_POINTER), read back.
            report.Number("uia_provider", scene.Window.Accessibility is null ? 0 : 1);
            report.Number("os_pointer", scene.Window.PointerInputReceived is null ? 0 : 1);
            if (hover)
            {
                report.Number("hover_misses", treeScene.HoverMisses);
                report.Number("hover_on_other_box", treeScene.HoverOnOtherBox);
                report.Number("hover_other_box_index", treeScene.HoverOtherBoxIndex);
                report.Text("hover_targets", $"{treeScene.HoverTargets[0]},{treeScene.HoverTargets[1]}");

                // The size the boxes' places wrap in (TreeScene.Update), which decides which box lies over a target.
                report.Number("layout_width", (int)(scene.Renderer.Width / scene.Window.ScaleFactor));
                report.Number("layout_height", (int)(scene.Renderer.Height / scene.Window.ScaleFactor));
            }
        }

        // The direct path's resizes from the window core's Resize to the Draw, the stage that wm-size times as
        // core_resize_to_draw_ms after the swap chain's resize (Issue #947).
        if (hostResize is null && coreResizes.Count > 0)
        {
            report.Series("core_resize_to_draw_ms", coreResizes);
        }

        hostResize?.Write(report);

        // Each move of --hover changes the hover from one target to the other (bench.mdc, a scene checks each input): main aimed at
        // boxes 0 and 1, and at 798 x 599 half of the moves hovered box 674, which covers box 1's middle (Issue #947). It throws
        // after the report's fields, so that the JSON of a failed run still shows them (PR #1030's review).
        if (hover && treeScene is not null && (treeScene.HoverMisses > 0 || treeScene.HoverOnOtherBox > 0))
        {
            throw new InvalidOperationException(
                $"--hover: {treeScene.HoverMisses} moves left the box under the point unhovered and {treeScene.HoverOnOtherBox} hovered a box other than the target (box {treeScene.HoverOtherBoxIndex})."
            );
        }

        return 0;
    }

    // One resize on the synchronous resize path: through the host's WM_SIZE for `wm-size`, or the window core's Resize, whose time
    // to the Draw goes to coreResizes.
    private static void Resize(TreeScene treeScene, HostResize? hostResize, List<double> coreResizes)
    {
        if (hostResize is null)
        {
            long start = Stopwatch.GetTimestamp();
            treeScene.PresentOnResizePath();
            if (treeScene.Target.DrawStart < start)
            {
                throw new InvalidOperationException("A resize on the window core's Resize drew nothing.");
            }

            coreResizes.Add(Stopwatch.GetElapsedTime(start, treeScene.Target.DrawStart).TotalMilliseconds);
        }
        else
        {
            hostResize.Resize();
        }
    }
}
