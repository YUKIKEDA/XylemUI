using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;

namespace XylemUI.E2E;

// `frames N --tree --windows K` (row MW1, design §6.0.1, "測ること"): K windows of one host, side by side, each with the plain tree
// scene, whose boxes all move in every frame. The windows run on one loop, each paced by its own swap chain, and draw on one device.
// For each window the report has the time from its Scene to the end of its first frame (open_ms) and the shaders compiled meanwhile
// (open_compiles; the first window's go on after its first frame, on threads, so the scene waits for them before the second opens),
// the intervals between its frames, the frames longer than 1.5 of its median, the CPU time of its frames by stage, and the waits that ended on
// their deadline. The stages are those of `frames --tree`: layout_ms and a11y_ms are timed apart, and build_ms, draw_ms, and present_ms
// make up cpu_frame_ms, so that a window's figures compare with that scene's. step_ms is the whole callback, the moves of the boxes
// included. `--windows 1` gives the same figures for one window. loop_bytes is what the UI thread allocated from the frame where every window is warm to the first window's last,
// the loop and every window included.
internal static class SeveralWindows
{
    private const int Warm = 10;

    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    public static int Run(int frames, int count, bool warp)
    {
        UiThread.Initialize();
        var windows = new List<Moving>(count);
        try
        {
            for (int i = 0; i < count; i++)
            {
                if (!SpinWait.SpinUntil(static () => ThreadedShaders.Compiling == 0, TimeSpan.FromMinutes(1)))
                {
                    throw new TimeoutException("A thread still compiles a shader after a minute.");
                }

                int compiles = ShaderCompiler.Compiles;
                long start = Stopwatch.GetTimestamp();
                var scene = new Scene($"XylemUI E2E window {i + 1}", warp, hosted: true, beside: i == 0 ? null : windows[^1].Scene);
                windows.Add(new Moving(scene, frames, windows));
                windows[^1].OpenMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                windows[^1].OpenCompiles = ShaderCompiler.Compiles - compiles;
            }

            foreach (Moving window in windows)
            {
                window.Start();
            }

            bool late = false;
            using (
                ITimer limit = TimeProvider.System.CreateTimer(
                    _ =>
                        Win32MessageLoop.PostFromAnyThread(
                            _ =>
                            {
                                late = true;
                                Win32MessageLoop.Quit(1);
                            },
                            null
                        ),
                    null,
                    Limit,
                    Timeout.InfiniteTimeSpan
                )
            )
            {
                _ = Win32MessageLoop.Run();
            }

            if (late)
            {
                throw new TimeoutException(
                    $"The windows ran {string.Join(", ", windows.Select(w => w.Frames))} of {frames} frames in {Limit.TotalMinutes} min."
                );
            }

            using var report = new Report("frames-windows");
            report.Text("gpu", windows[0].Scene.Renderer.IsWarp ? "warp" : "hardware");
            report.Number("windows", count);
            report.Number("frames_measured", frames - Warm);
            report.Number("loop_bytes", windows[0].Bytes);
            for (int i = 0; i < count; i++)
            {
                Moving window = windows[i];
                string name = $"window{i + 1}_";
                List<double> intervals = [.. window.Intervals.Skip(Warm)];
                double median = intervals.Order().ElementAt(intervals.Count / 2);
                report.Number(name + "open_ms", window.OpenMilliseconds);
                report.Number(name + "open_compiles", window.OpenCompiles);
                report.Series(name + "interval_ms", intervals);
                report.Number(name + "missed_frames", intervals.Count(ms => ms > 1.5 * median));
                report.Series(name + "layout_ms", [.. window.Layout.Skip(Warm)]);
                report.Series(name + "a11y_ms", [.. window.Accessibility.Skip(Warm)]);
                report.Series(name + "build_ms", [.. window.Build.Skip(Warm)]);
                report.Series(name + "draw_ms", [.. window.Draw.Skip(Warm)]);
                report.Series(name + "present_ms", [.. window.Present.Skip(Warm)]);
                report.Series(name + "cpu_frame_ms", [.. window.Cpu.Skip(Warm)]);
                report.Series(name + "step_ms", [.. window.Steps.Skip(Warm)]);
                report.Number(name + "frame_clock_timeouts", window.Scene.Frames.ClockTimeouts);
                report.Number(name + "frames_not_presented", window.NotPresented);
            }

            return 0;
        }
        finally
        {
            // The first scene owns the host, which goes last.
            for (int i = windows.Count - 1; i >= 0; i--)
            {
                windows[i].Dispose();
            }
        }
    }

    // One window: its scene moves in each frame, until every window ran its frames.
    private sealed class Moving : IDisposable
    {
        private readonly TreeScene _tree;
        private readonly Action _step;
        private readonly int _count;
        private readonly List<Moving> _all;
        private long _last;
        private long _bytesAtStart;

        public Moving(Scene scene, int count, List<Moving> all)
        {
            Scene = scene;
            _count = count;
            _all = all;
            Intervals = new List<double>(count);
            Layout = new List<double>(count);
            Accessibility = new List<double>(count);
            Build = new List<double>(count);
            Draw = new List<double>(count);
            Present = new List<double>(count);
            Cpu = new List<double>(count);
            Steps = new List<double>(count);
            _tree = new TreeScene(scene, noText: false);
            _step = Step;
            _tree.SendFrameRequestsTo(_step);
        }

        public Scene Scene { get; }

        public List<double> Intervals { get; }

        public List<double> Layout { get; }

        public List<double> Accessibility { get; }

        public List<double> Build { get; }

        public List<double> Draw { get; }

        public List<double> Present { get; }

        public List<double> Cpu { get; }

        public List<double> Steps { get; }

        public double OpenMilliseconds { get; set; }

        public int OpenCompiles { get; set; }

        public int Frames { get; private set; }

        public int NotPresented { get; private set; }

        public long Bytes { get; private set; }

        public void Start() => Scene.Frames.RequestFrame(_step);

        public void Dispose()
        {
            _tree.Dispose();
            Scene.Dispose();
        }

        private void Step()
        {
            long start = Stopwatch.GetTimestamp();
            if (_bytesAtStart == 0 && IsWarm())
            {
                _bytesAtStart = GC.GetAllocatedBytesForCurrentThread();
            }

            // A window that has its frames goes on moving until the others have theirs, and keeps no more figures: every interval is
            // measured beside windows that move.
            if (Frames < _count)
            {
                if (_last != 0)
                {
                    Intervals.Add(Stopwatch.GetElapsedTime(_last, start).TotalMilliseconds);
                }

                _last = start;
            }

            double layout = _tree.Update(Frames);
            double accessibility = _tree.UpdateAccessibility();
            long frame = Stopwatch.GetTimestamp();
            _tree.RunFrame();
            if (Frames < _count)
            {
                Steps.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                Layout.Add(layout);
                Accessibility.Add(accessibility);
                TreeScene.TimingTarget target = _tree.Target;
                Build.Add(Stopwatch.GetElapsedTime(frame, target.DrawStart).TotalMilliseconds);
                Draw.Add(Stopwatch.GetElapsedTime(target.DrawStart, target.DrawEnd).TotalMilliseconds);
                Present.Add(Stopwatch.GetElapsedTime(target.DrawEnd, target.PresentEnd).TotalMilliseconds);
                Cpu.Add(Stopwatch.GetElapsedTime(frame, target.PresentEnd).TotalMilliseconds);
                NotPresented += _tree.Target.PresentEnd < start ? 1 : 0;
                if (Frames == _count - 1)
                {
                    Bytes = GC.GetAllocatedBytesForCurrentThread() - _bytesAtStart;
                }
            }

            Frames++;
            if (IsDone())
            {
                Win32MessageLoop.Quit();
                return;
            }

            Scene.Frames.RequestFrame(_step);
        }

        private bool IsWarm()
        {
            foreach (Moving window in _all)
            {
                if (window.Frames < Warm)
                {
                    return false;
                }
            }

            return true;
        }

        private bool IsDone()
        {
            foreach (Moving window in _all)
            {
                if (window.Frames < _count)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
