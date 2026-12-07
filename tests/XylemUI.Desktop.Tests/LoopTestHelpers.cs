using XylemUI.Platform.Windows;

namespace XylemUI.Desktop.Tests;

// Helpers for tests that run the real Win32 message loop: RunLoop and LoopWatchdog, copied from XylemUI.Rendering.D3D11.Tests
// for the app's window (row V1d). They keep a test from hanging the run (.cursor/rules/testing.mdc).
public static class LoopTestHelpers
{
    // Runs the loop until isDone returns true at an iteration, or the watchdog expires. start runs on the UI thread first.
    // A frame still pending when the loop ends stays pending for the next loop: it is a window's, and its tree holds that it asked
    // for it, so a tree whose frame was dropped would ask for none again. Disposing the window cancels it (WindowCore.Close). The
    // UIA split test lost its keys so on CI: a read's loop ended before the clock ran the frame its setup asked for, and no later
    // change ran a frame (Issue #1132).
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
        }
    }
}

// Wakes the loop and marks the test failed if it is still running after the timeout.
public sealed class LoopWatchdog : IDisposable
{
    private readonly ManualResetEventSlim _finished = new();
    private readonly Thread _thread;
    private volatile bool _expired;

    public LoopWatchdog()
    {
        _thread = new Thread(() =>
        {
            if (!_finished.Wait(TimeSpan.FromSeconds(5)))
            {
                _expired = true;
                Win32MessageLoop.Wake();
            }
        })
        {
            IsBackground = true,
        };
        _thread.Start();
    }

    public bool Expired => _expired;

    public void Dispose()
    {
        _finished.Set();
        _thread.Join();
        _finished.Dispose();
    }
}
