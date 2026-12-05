using System.Diagnostics;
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
// A sample whose display the statistics do not report within 1 s is lost (lost_samples). Each lost sample is put in one of five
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
internal static unsafe class EventLatency
{
    public static int Run(int samples)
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
                if (waitingForDisplay && scene.Renderer.TryReadPresentLatency(out _, out long refresh))
                {
                    toDisplay.Add(Stopwatch.GetElapsedTime(posted, refresh).TotalMilliseconds);
                    toRead.Add(Stopwatch.GetElapsedTime(posted).TotalMilliseconds);
                    waitingForDisplay = false;
                    _ = shown.Release();
                }
            });
            UiMessage.On<Done>(_ => Win32MessageLoop.Quit());
        });

        var worker = new Thread(() =>
        {
            for (int i = 1; i <= samples; i++)
            {
                Thread.Sleep(50);
                long start = Stopwatch.GetTimestamp();
                dispatcher.Post(new Ping(i, start));
                while (!shown.Wait(1))
                {
                    // A present the frame statistics do not report within 1 s is a lost sample (see the class's comment).
                    if (Stopwatch.GetElapsedTime(start).TotalSeconds > 1)
                    {
                        dispatcher.Post(new Lost());
                        _ = shown.Wait(TimeSpan.FromSeconds(1));
                        break;
                    }

                    dispatcher.Post(new Poll());
                }
            }

            dispatcher.Post(new Done());
        })
        {
            IsBackground = true,
        };
        worker.Start();
        _ = Win32MessageLoop.Run();
        Scope.Dispose(receivers);
        Win32MessageLoop.SetFrameClock(0);

        using var report = new Report("event-latency");
        report.Series("post_to_present_call_ms", toPresent);
        report.Series("post_to_display_ms", toDisplay);
        report.Series("post_to_statistics_read_ms", toRead);
        lostKinds.Write(report);
        return 0;
    }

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

    private sealed record Done : UiMessage;
}
