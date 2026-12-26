using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// Helpers for tests that run the real Win32 message loop (S3, S5). They keep a test from hanging the run and from leaking wakes
// into the next test (.cursor/rules/testing.mdc).
public static class LoopTestHelpers
{
    // Runs the loop until isDone returns true at an iteration, or the watchdog expires. start runs on the UI thread first.
    public static void RunLoop(LoopWatchdog watchdog, Func<bool> isDone, Action start)
    {
        Win32MessageLoop.IterationHook = () =>
        {
            if (watchdog.Expired || isDone())
            {
                Win32MessageLoop.Quit();
            }
        };

        try
        {
            start();
            _ = Win32MessageLoop.Run();
        }
        finally
        {
            Win32MessageLoop.IterationHook = null;
            Win32MessageLoop.FrameScheduler.CancelFrame();
        }
    }
}

// Wakes the loop at a fixed interval on its own thread until disposed. Dispose joins the thread, so a test that uses it
// leaves no wake behind for the next test.
public sealed class WakeTicker : IDisposable
{
    private readonly ManualResetEventSlim _stop = new();
    private readonly Thread _thread;

    public WakeTicker(TimeSpan interval)
    {
        _thread = new Thread(() =>
        {
            while (!_stop.Wait(interval))
            {
                Win32MessageLoop.Wake();
            }
        })
        {
            IsBackground = true,
        };
        _thread.Start();
    }

    public void Dispose()
    {
        _stop.Set();
        _thread.Join();
        _stop.Dispose();
    }
}

// Wakes the loop and marks the test failed if it is still running after the timeout. It wakes the loop in two ways: a thread
// message to the UI thread, which does not go through Win32MessageLoop.Wake, so that a test of Wake fails by its assertion when
// Wake does nothing, instead of hanging (PR #926's review); and Win32MessageLoop.Wake, whose message to a window a modal loop
// (a resize drag, DoDragDrop) does not drop as it may drop a thread message. A watchdog made off the UI thread has no thread to
// post to and uses Wake alone. Restart counts the timeout again from the call, for a test whose limit starts at a point the OS sets
// (a file dialog's first folder); such a test gives the time before that point a limit of its own.
public sealed class LoopWatchdog : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private readonly ManualResetEventSlim _finished = new();
    private readonly Thread _thread;
    private volatile bool _expired;
    private long _deadline;

    public LoopWatchdog()
        : this(Timeout) { }

    // Expires after the first limit, or 5 s after the last Restart.
    public LoopWatchdog(TimeSpan first)
    {
        _deadline = Environment.TickCount64 + (long)first.TotalMilliseconds;
        uint uiThread = UiThread.CheckAccess() ? GetCurrentThreadId() : 0;
        _thread = new Thread(() =>
        {
            long left;
            while ((left = Interlocked.Read(ref _deadline) - Environment.TickCount64) > 0)
            {
                if (_finished.Wait(TimeSpan.FromMilliseconds(left)))
                {
                    return;
                }
            }

            _expired = true;
            if (uiThread != 0)
            {
                _ = PostThreadMessageW(uiThread, WM.WM_NULL, default, default);
            }

            Win32MessageLoop.Wake();
        })
        {
            IsBackground = true,
        };
        _thread.Start();
    }

    public bool Expired => _expired;

    // Counts the timeout again from now; after it expired, it does nothing.
    public void Restart() => Interlocked.Exchange(ref _deadline, Environment.TickCount64 + (long)Timeout.TotalMilliseconds);

    public void Dispose()
    {
        _finished.Set();
        _thread.Join();
        _finished.Dispose();
    }
}
