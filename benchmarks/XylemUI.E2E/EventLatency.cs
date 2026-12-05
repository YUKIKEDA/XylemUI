using System.Diagnostics;
using System.Globalization;
using TerraFX.Interop.DirectX;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;

namespace XylemUI.E2E;

// The stand-in for input latency until there is an input layer (design §11.3, typing latency; roadmap row M1a): a worker
// posts a message with its time; on the UI thread it sets a signal; an effect that reads the signal requests a frame; the
// frame builds the scene and presents. Measured from the post to the present call, and to the refresh that showed it (frame
// statistics). One sample at a time, 50 ms apart: the next post waits until the last frame reached the display. The frame
// statistics are read on the UI thread when the worker posts a poll message, every millisecond; a frame requested only to poll
// would wait on the swap chain's waitable object without presenting and hold up the next sample (design §2.11).
//
// A sample whose display the statistics do not report within 1 s (150 ms with --presentmon; statistics_wait_ms says which) is lost
// (lost_samples). Each lost sample is put in one of five
// kinds by what the UI thread sees when the worker gives up (row M1c, Issue #947; PR #943 lost 17 to 87 of 100): the frame had
// not presented (lost_not_presented); GetFrameStatistics failed (lost_statistics_failed, with the last HRESULT); the statistics'
// last displayed present is before the sample's (lost_statistics_behind: not displayed yet, or replaced), after it
// (lost_statistics_past: displayed but never read as the last), or the sample's own (lost_statistics_same: the renderer's record
// of the present did not match). The sample's present is the swap chain's GetLastPresentCount after it.
//
// On the measuring machine every lost sample was behind (97 of 100 in the first windowed run of row M1c): the statistics stay on
// an earlier present for 1 s and more (in one run on present 1 through samples 2 to 14), and when they move, they can move
// late. In one sample they reported a refresh 33 ms after the post only 540 ms after it. A DwmFlush before each read, which
// GetFrameStatistics's documentation names for systems with a hardware flip queue, on the worker or on the UI thread, did not
// change the losses (runs of 21 to 95 lost either way). post_to_statistics_read_ms is the time from the post to the poll that
// read the sample's refresh, so that a late report shows beside post_to_display_ms.
//
// With --presentmon <exe>, PresentMon traces this process over the samples, and the display time comes from it (the owner's
// decision on Issue #947, Q1): each sample takes the present whose call started after its post and before the next post, and
// its display is the call's start (CPUStartQPC) plus MsUntilDisplayed (presentmon_post_to_display_ms; a sample without a
// displayed present is presentmon_lost; the samples with no traced present at all are listed in presentmon_untraced_samples,
// counted from 1). The worker then waits 150 ms, not 1 s, for the frame statistics, which are still read
// and counted, and the samples are counted by the present mode PresentMon gives (present_modes) and by whether the statistics
// reported them (statistics_read_by_mode, statistics_lost_by_mode), to see whether the statistics stop in one mode (Q2). For
// the samples that both report, statistics_minus_presentmon_ms is the statistics' refresh less PresentMon's display, with its
// least value (_min), to check that a report of the statistics is the sample's own.
//
// A reading of the statistics is taken only when their last displayed present is the sample's or later: the statistics report
// the last displayed present not reported before, and a report of the sample before, late, would have been put on this one
// (PR #1030's review).
//   event-latency [samples] [--presentmon <exe>]
internal static unsafe class EventLatency
{
    public static int Run(int samples, string? presentMon = null)
    {
        UiThread.Initialize();
        using var scene = new Scene("XylemUI E2E event latency");
        scene.Renderer.StartMeasuringFrames();
        Win32MessageLoop.SetFrameClock(scene.Renderer.FrameLatencyWaitableObject, scene.Renderer.TryReadLastRefresh, scene.Renderer.RefreshRate);
        var toPresent = new List<double>(samples);
        var toDisplay = new List<double>(samples);
        var toRead = new List<double>(samples);
        using var shown = new SemaphoreSlim(0);
        Signal<int> value = Signal.Create(0);
        long posted = 0;
        int frame = 0;
        bool waitingForDisplay = false;
        bool presentedSincePing = false;
        uint samplePresent = 0;
        var lostKinds = new LostKinds();
        var posts = new long[samples];
        var statisticsRead = new bool[samples];
        var statisticsDisplay = new long[samples];
        long tailStart = long.MaxValue;
        int sample = 0;
        TimeSpan statisticsWait = presentMon is null ? TimeSpan.FromSeconds(1) : TimeSpan.FromMilliseconds(150);
        Action step = () =>
        {
            scene.Build(frame++);
            scene.Renderer.Render(scene.List, scene.Clear, scene.Atlas);

            // A callback that presents says so, or the next frame waits on the 16 ms timer in place of the swap chain (design §2.11,
            // docs/benchmarks/q2-frames-clock.md).
            Win32MessageLoop.FrameScheduler.FramePresented();
            toPresent.Add(Stopwatch.GetElapsedTime(posted).TotalMilliseconds);
            waitingForDisplay = true;

            // After the time is taken, so that post_to_present_call_ms keeps what it timed before.
            presentedSincePing = true;
            uint count;
            if (scene.Renderer.SwapChain->GetLastPresentCount(&count) >= 0)
            {
                samplePresent = count;
            }
        };
        using Effect requester = Effect.Create(() =>
        {
            if (value.Get() > 0)
            {
                Win32MessageLoop.FrameScheduler.RequestFrame(step);
            }
        });
        UiDispatcher dispatcher = Win32MessageLoop.Dispatcher;
        ScopeHandle receivers = Scope.Create(() =>
        {
            UiMessage.On<Ping>(ping =>
            {
                posted = ping.Qpc;
                sample = ping.Sequence - 1;
                presentedSincePing = false;
                value.Set(ping.Sequence);
            });
            UiMessage.On<Lost>(message =>
            {
                lostKinds.Note(scene.Renderer, presentedSincePing, samplePresent);
                waitingForDisplay = false;
                _ = shown.Release();
            });
            UiMessage.On<Poll>(message =>
            {
                DXGI_FRAME_STATISTICS current;
                if (
                    waitingForDisplay
                    && scene.Renderer.SwapChain->GetFrameStatistics(&current) >= 0
                    && current.PresentCount >= samplePresent
                    && scene.Renderer.TryReadPresentLatency(out _, out long refresh)
                )
                {
                    statisticsDisplay[sample] = refresh;
                    toDisplay.Add(Stopwatch.GetElapsedTime(posted, refresh).TotalMilliseconds);
                    toRead.Add(Stopwatch.GetElapsedTime(posted).TotalMilliseconds);
                    statisticsRead[sample] = true;
                    waitingForDisplay = false;
                    _ = shown.Release();
                }
            });
            UiMessage.On<Tail>(_ =>
                Win32MessageLoop.FrameScheduler.RequestFrame(() =>
                {
                    scene.Build(frame++);
                    scene.Renderer.Render(scene.List, scene.Clear, scene.Atlas);
                    Win32MessageLoop.FrameScheduler.FramePresented();
                })
            );
            UiMessage.On<Done>(_ => Win32MessageLoop.Quit());
        });

        var worker = new Thread(() =>
        {
            for (int i = 1; i <= samples; i++)
            {
                Thread.Sleep(50);
                long start = Stopwatch.GetTimestamp();
                posts[i - 1] = start;
                dispatcher.Post(new Ping(i, start));
                while (!shown.Wait(1))
                {
                    // A present the frame statistics do not report in time is a lost sample (see the class's comment).
                    if (Stopwatch.GetElapsedTime(start) > statisticsWait)
                    {
                        dispatcher.Post(new Lost());
                        _ = shown.Wait(TimeSpan.FromSeconds(1));
                        break;
                    }

                    dispatcher.Post(new Poll());
                }
            }

            // PresentMon wrote no row for the last two presents of a trace, also with the trace stopped 2 s later (samples 99
            // and 100 of 100, while the frame statistics reported both; row M1c): two presents that are not samples follow them.
            if (presentMon is not null)
            {
                tailStart = Stopwatch.GetTimestamp();
                for (int i = 0; i < 2; i++)
                {
                    Thread.Sleep(50);
                    dispatcher.Post(new Tail());
                }

                Thread.Sleep(200);
            }

            dispatcher.Post(new Done());
        })
        {
            IsBackground = true,
        };

        // The trace starts before the first sample and covers them all: 50 ms, the wait for the statistics, and the frame each.
        string csv = Path.Combine(Path.GetTempPath(), $"xylemui-event-latency-{Environment.ProcessId}.csv");
        string session = $"XylemUIEventLatency{Environment.ProcessId}";
        try
        {
            // The trace is stopped and its process let go in a finally, as InputLatency does: a session left running makes the next
            // trace of its name record nothing (bench.mdc).
            Process? monitor = null;
            try
            {
                if (presentMon is not null)
                {
                    int seconds = 7 + (int)Math.Ceiling(samples * (0.05 + statisticsWait.TotalSeconds + 0.05));
                    monitor = External.StartPresentMon(presentMon, csv, seconds, Environment.ProcessId, session);

                    // PresentMon's "Started recording." cannot be waited for (External.StartPresentMon): the samples start 2 s later,
                    // and no run left the first ones untraced. The wait stays before the message loop runs: with it on the worker,
                    // the message loop running through it, the frame statistics stayed on the window's first present for all 100
                    // samples in each of 4 runs (row M1c, docs/benchmarks/m1c-scenes.md; why is not known).
                    Thread.Sleep(2_000);
                }

                worker.Start();
                _ = Win32MessageLoop.Run();
            }
            finally
            {
                if (monitor is not null)
                {
                    External.StopPresentMon(presentMon!, session, monitor);
                    monitor.Dispose();
                }
            }

            Scope.Dispose(receivers);
            Win32MessageLoop.SetFrameClock(0);

            using var report = new Report("event-latency");
            report.Series("post_to_present_call_ms", toPresent);
            report.Series("post_to_display_ms", toDisplay);
            if (toDisplay.Count > 0)
            {
                report.Number("post_to_display_ms_min", toDisplay.Min());
            }

            report.Series("post_to_statistics_read_ms", toRead);
            report.Number("statistics_wait_ms", statisticsWait.TotalMilliseconds);
            lostKinds.Write(report);
            if (presentMon is not null)
            {
                WritePresentMon(report, csv, posts, tailStart, statisticsRead, statisticsDisplay);
            }
        }
        finally
        {
            File.Delete(csv);
        }

        return 0;
    }

    // Gives each sample the present PresentMon traced between its post and the next one (the last, up to the presents that follow
    // the samples), and writes the display times and the counts by present mode.
    private static void WritePresentMon(Report report, string csv, long[] posts, long tailStart, bool[] statisticsRead, long[] statisticsDisplay)
    {
        var display = new double?[posts.Length];
        var mode = new string?[posts.Length];
        var displayQpc = new long[posts.Length];
        int rows = 0;
        foreach (Dictionary<string, string> row in External.Rows(csv, Environment.ProcessId))
        {
            rows++;
            if (!row.TryGetValue("CPUStartQPC", out string? startCell))
            {
                throw new InvalidOperationException($"PresentMon's trace has no CPUStartQPC column: {string.Join(", ", row.Keys)}.");
            }

            long start = long.Parse(startCell, CultureInfo.InvariantCulture);
            int index = Array.FindLastIndex(posts, post => post != 0 && post <= start);
            if (index < 0 || start >= tailStart || mode[index] is not null)
            {
                continue;
            }

            mode[index] = row["PresentMode"];
            if (double.TryParse(row["MsUntilDisplayed"], NumberStyles.Float, CultureInfo.InvariantCulture, out double untilDisplayed))
            {
                display[index] = Stopwatch.GetElapsedTime(posts[index], start).TotalMilliseconds + untilDisplayed;
                displayQpc[index] = start + (long)(untilDisplayed * Stopwatch.Frequency / 1000);
            }
        }

        if (rows == 0)
        {
            throw new InvalidOperationException("PresentMon traced no present of this process.");
        }

        var toDisplay = new List<double>(posts.Length);
        var modes = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var read = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var lost = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var untraced = new List<int>();
        var differences = new List<double>();
        for (int i = 0; i < posts.Length; i++)
        {
            if (display[i] is double value)
            {
                toDisplay.Add(value);
            }

            if (mode[i] is null)
            {
                untraced.Add(i + 1);
            }

            if (statisticsRead[i] && displayQpc[i] != 0)
            {
                differences.Add(Stopwatch.GetElapsedTime(displayQpc[i], statisticsDisplay[i]).TotalMilliseconds);
            }

            string key = mode[i] ?? "none";
            modes[key] = modes.GetValueOrDefault(key) + 1;
            SortedDictionary<string, int> kind = statisticsRead[i] ? read : lost;
            kind[key] = kind.GetValueOrDefault(key) + 1;
        }

        report.Series("presentmon_post_to_display_ms", toDisplay);
        report.Number("presentmon_lost", posts.Length - toDisplay.Count);
        report.Text("presentmon_untraced_samples", string.Join(",", untraced.Select(index => index.ToString(CultureInfo.InvariantCulture))));
        report.Text("present_modes", Counts(modes));
        report.Series("statistics_minus_presentmon_ms", differences);
        if (differences.Count > 0)
        {
            report.Number("statistics_minus_presentmon_ms_min", differences.Min());
        }

        report.Text("statistics_read_by_mode", Counts(read));
        report.Text("statistics_lost_by_mode", Counts(lost));
    }

    private static string Counts(SortedDictionary<string, int> counts) => string.Join("; ", counts.Select(pair => $"{pair.Key}: {pair.Value}"));

    // The kinds of the lost samples (see the class's comment).
    private sealed class LostKinds
    {
        private int _notPresented;
        private int _failed;
        private int _behind;
        private int _past;
        private int _same;
        private int _lastFailure;

        public void Note(D3D11Renderer renderer, bool presented, uint samplePresent)
        {
            if (!presented)
            {
                _notPresented++;
                return;
            }

            DXGI_FRAME_STATISTICS statistics;
            int result = renderer.SwapChain->GetFrameStatistics(&statistics);
            if (result < 0)
            {
                _failed++;
                _lastFailure = result;
            }
            else if (statistics.PresentCount < samplePresent)
            {
                _behind++;
            }
            else if (statistics.PresentCount > samplePresent)
            {
                _past++;
            }
            else
            {
                _same++;
            }
        }

        public void Write(Report report)
        {
            report.Number("lost_samples", _notPresented + _failed + _behind + _past + _same);
            report.Number("lost_not_presented", _notPresented);
            report.Number("lost_statistics_failed", _failed);
            report.Text("lost_statistics_hresult", _failed == 0 ? "none" : $"0x{(uint)_lastFailure:X8}");
            report.Number("lost_statistics_behind", _behind);
            report.Number("lost_statistics_past", _past);
            report.Number("lost_statistics_same", _same);
        }
    }

    private sealed record Ping(int Sequence, long Qpc) : UiMessage;

    private sealed record Poll : UiMessage;

    private sealed record Lost : UiMessage;

    private sealed record Tail : UiMessage;

    private sealed record Done : UiMessage;
}
