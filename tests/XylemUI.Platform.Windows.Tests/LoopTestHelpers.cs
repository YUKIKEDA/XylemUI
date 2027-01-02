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
// (a file dialog's first folder); such a test gives the time before that point a limit of its own. The loop is one for the process:
// a test that runs beside the UI thread's tests and lets a watchdog expire gives it a wake of its own, or it wakes their loop
// (Issue #2417).
public sealed class LoopWatchdog : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private readonly ManualResetEvent _finished = new(false);
    private readonly AutoResetEvent _restarted = new(false);
    private readonly Thread _thread;
    private readonly Lock _gate = new();
    private volatile bool _expired;
    private long _deadline;
    private bool _disposed;

    public LoopWatchdog()
        : this(Timeout) { }

    // Expires after the first limit, or 5 s after the last Restart. wake runs in place of Win32MessageLoop.Wake.
    public LoopWatchdog(TimeSpan first, Action? wake = null)
    {
        _deadline = Environment.TickCount64 + (long)first.TotalMilliseconds;
        uint uiThread = UiThread.CheckAccess() ? GetCurrentThreadId() : 0;
        _thread = new Thread(() =>
        {
            // A Restart wakes the wait, which then waits again to the new deadline.
            WaitHandle[] handles = [_finished, _restarted];
            long left;
            while ((left = Interlocked.Read(ref _deadline) - Environment.TickCount64) > 0)
            {
                if (WaitHandle.WaitAny(handles, TimeSpan.FromMilliseconds(left)) == 0)
                {
                    return;
                }
            }

            _expired = true;
            if (uiThread != 0)
            {
                _ = PostThreadMessageW(uiThread, WM.WM_NULL, default, default);
            }

            (wake ?? Win32MessageLoop.Wake)();
        })
        {
            IsBackground = true,
        };
        _thread.Start();
    }

    public bool Expired => _expired;

    // Counts the timeout again from now, and wakes the watchdog's wait for it; after it expired, it does nothing. A dialog's thread
    // may call it after the test disposed the watchdog, which it then ignores.
    public void Restart()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _ = Interlocked.Exchange(ref _deadline, Environment.TickCount64 + (long)Timeout.TotalMilliseconds);
            _ = _restarted.Set();
        }
    }

    public void Dispose()
    {
        _ = _finished.Set();
        _thread.Join();
        lock (_gate)
        {
            _disposed = true;
            _finished.Dispose();
            _restarted.Dispose();
        }
    }
}
