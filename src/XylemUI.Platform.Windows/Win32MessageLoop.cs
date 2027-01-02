using System.ComponentModel;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// Runs the Win32 message loop of the UI thread (design §2.11).
/// </summary>
/// <remarks>
/// While a frame is requested, the loop waits on the message queue and the frame clocks of the windows that asked together with
/// <c>MsgWaitForMultipleObjectsEx</c> (<see cref="Win32FrameClocks"/>), and wakes for whichever comes first. With no frame requested it waits on the message queue
/// alone and uses no CPU. <see cref="Wake"/> wakes it from any thread.
/// </remarks>
public static unsafe class Win32MessageLoop
{
    private const string WakeClassName = "XylemUI.Wake";
    private const uint WmQuit = WM.WM_QUIT;
    private const uint WmNull = WM.WM_NULL;

    private static Win32FrameClocks? _clocks;
    private static Win32FrameScheduler? _frameScheduler;
    private static UiDispatcher? _dispatcher;
    private static nint _wakeWindow;
    private static Exception? _ending;

    /// <summary>
    /// Gets the loop's own frame scheduler, for a caller that opens its window and renderer itself. Its callbacks run inside
    /// <see cref="Run"/>. A window of the Windows host has a scheduler of its own (design §6.0.1, "フレームの段").
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static IFrameScheduler FrameScheduler => GetFrameScheduler();

    /// <summary>
    /// Makes the scheduler of a new window of the host, which the loop waits for until it is disposed.
    /// </summary>
    /// <returns>The scheduler.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="Win32Exception">The system could not make the scheduler's timers.</exception>
    [UiThreadOnly]
    internal static Win32FrameScheduler AddFrameScheduler() => GetClocks().Add();

    /// <summary>
    /// Runs the frame of every window that waits for one: a window's timer calls it while an OS loop that is not the message loop runs (OLE's
    /// <c>DoDragDrop</c>, design §2.11.1).
    /// </summary>
    /// <param name="except">The scheduler of the window whose frames do not run; <see langword="null"/> for none.</param>
    internal static void RunPendingFrames(Win32FrameScheduler? except = null) => _clocks?.RunPendingFrames(except);

    /// <summary>
    /// Uses a swap chain's frame latency waitable object as the clock of <see cref="FrameScheduler"/> (design §2.11), or goes back to the built-in timer.
    /// </summary>
    /// <param name="waitableObject">
    /// The handle a renderer gives (for D3D11, <c>IDXGISwapChain2::GetFrameLatencyWaitableObject</c>); zero for the timer. The
    /// caller keeps owning it and sets zero before closing it.
    /// </param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static void SetFrameClock(nint waitableObject) => GetFrameScheduler().SetFrameClock((HANDLE)waitableObject);

    /// <summary>
    /// Uses a swap chain's frame latency waitable object as the clock of <see cref="FrameScheduler"/>, with a reader of the swap chain's last displayed
    /// refresh: each frame then starts a margin before the next refresh, so that the input that comes meanwhile is in it
    /// (design §2.11, "Frames that start late").
    /// </summary>
    /// <param name="waitableObject">
    /// The handle a renderer gives (for D3D11, <c>IDXGISwapChain2::GetFrameLatencyWaitableObject</c>); zero for the timer. The
    /// caller keeps owning it and sets zero before closing it.
    /// </param>
    /// <param name="lastRefresh">The reader of the swap chain's last displayed refresh.</param>
    /// <param name="refreshRate">The refresh rate of the window's monitor in Hz, used until the period is derived.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static void SetFrameClock(nint waitableObject, LastRefreshReader? lastRefresh, double refreshRate) =>
        GetFrameScheduler().SetFrameClock((HANDLE)waitableObject, lastRefresh, refreshRate);

    /// <summary>
    /// Gets <see cref="FrameScheduler"/> as its own type, for the benchmarks' counts.
    /// </summary>
    internal static Win32FrameScheduler Frames => GetFrameScheduler();

    /// <summary>
    /// Gets the schedulers the loop waits for, for the tests.
    /// </summary>
    internal static Win32FrameClocks Clocks => GetClocks();

    /// <summary>
    /// Gets the UI thread's queue as its own type, for the host: <see cref="Run"/> drains it when it starts and once per iteration,
    /// and installs its synchronization context so that <c>await</c> continuations resume on the UI thread (design §2.12). Workers
    /// post through <see cref="UiDispatcher.Current"/>, which the host sets to this queue.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    internal static UiDispatcher Dispatcher => GetDispatcher();

    /// <summary>
    /// Gets or sets a hook that runs on the UI thread once per loop iteration, after the queued messages are handled and before the
    /// loop waits. Used by tests to observe how often the loop wakes.
    /// </summary>
    internal static Action? IterationHook { get; set; }

    /// <summary>
    /// Gets a value indicating whether the loop's last wait ended because the message queue had input, and not on the frame
    /// clock or a timeout. Read by tests from <see cref="IterationHook"/>: the system wakes the queue for work that
    /// <c>PeekMessageW</c> does inside itself and returns no message for (<c>ShowWindowAsync</c> from another thread), so a
    /// wake with no message is the system's when this is set, and the loop's own when it is not (Issue #126).
    /// </summary>
    internal static bool LastWaitEndedOnInput { get; private set; }

    /// <summary>
    /// Gets the window that <see cref="Wake"/> posts to; zero before the first <see cref="Run"/>. Tests tell a wake by it.
    /// </summary>
    internal static nint WakeWindow => Volatile.Read(ref _wakeWindow);

    /// <summary>
    /// Dispatches messages and frame callbacks until <see cref="Quit"/> is called.
    /// </summary>
    /// <returns>The exit code passed to <see cref="Quit"/>.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="Win32Exception">The system could not make the loop's wake window, or could not wait for messages.</exception>
    [UiThreadOnly]
    public static int Run()
    {
        UiThread.VerifyAccess();
        EnsureWakeWindow();
        Win32FrameClocks clocks = GetClocks();
        UiDispatcher dispatcher = GetDispatcher();
        SynchronizationContext? previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(dispatcher.SynchronizationContext);

        // The host opens the queue when it is made. A loop run with no host after one was disposed, as the benchmarks and the tests
        // do, drains the queue too: it is open for as long as the loop runs.
        bool wasClosed = dispatcher.IsClosed;
        dispatcher.Open();
        int exitCode;
        try
        {
            exitCode = RunLoop(clocks, dispatcher);
        }
        finally
        {
            if (wasClosed)
            {
                dispatcher.Close();
            }

            SynchronizationContext.SetSynchronizationContext(previousContext);
        }

        // The device could not be made again after a loss (design §5.0.2, "作り直しの時と回数", 4): the run ends with its exception.
        if (_ending is { } ending)
        {
            _ending = null;
            ExceptionDispatchInfo.Throw(ending);
        }

        return exitCode;
    }

    /// <summary>
    /// Makes <see cref="Run"/> end by throwing <paramref name="exception"/>, once the messages already in the queue are handled.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    internal static void End(Exception exception)
    {
        UiThread.VerifyAccess();
        _ending ??= exception;
        PostQuitMessage(1);
    }

    private static int RunLoop(Win32FrameClocks clocks, UiDispatcher dispatcher)
    {
        MSG message;
        while (true)
        {
            while (PeekMessageW(&message, HWND.NULL, 0, 0, (uint)PM.PM_REMOVE))
            {
                if (message.message == WmQuit)
                {
                    return (int)message.wParam;
                }

                // A key down goes to its window before it is translated: a stopped key makes no WM_CHAR (design §4.9).
                if (Win32Window.DeliverKeyBeforeTranslate(&message))
                {
                    continue;
                }

                _ = TranslateMessage(&message);
                Win32Window.ForgetAltCode(&message);
                _ = DispatchMessageW(&message);
            }

            // Runs on the first iteration too, before the first wait: work posted before the loop started (when Wake still did
            // nothing) is not lost.
            _ = dispatcher.Drain();

            IterationHook?.Invoke();

            LastWaitEndedOnInput = clocks.Wait();
        }
    }

    /// <summary>
    /// Makes <see cref="Run"/> return once the messages already in the queue are handled.
    /// </summary>
    /// <param name="exitCode">The value <see cref="Run"/> returns.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static void Quit(int exitCode = 0)
    {
        UiThread.VerifyAccess();
        PostQuitMessage(exitCode);
    }

    /// <summary>
    /// Wakes the UI thread if it is waiting. Safe to call from any thread. Does nothing before the loop has started.
    /// </summary>
    public static void Wake()
    {
        nint window = Volatile.Read(ref _wakeWindow);
        if (window != 0)
        {
            _ = PostMessageW((HWND)window, WmNull, default, default);
        }
    }

    /// <summary>
    /// Queues a callback on the UI thread's queue from any thread: what the OS calls on a thread of its own posts through it, as
    /// WinUI's handler of <c>AutoHideScrollBarsChanged</c> posts to its dispatcher (design §2.12). Does nothing before the UI thread
    /// has made its queue, which the host does when it is made.
    /// </summary>
    /// <param name="callback">The callback, run on the UI thread in a batch of its own.</param>
    /// <param name="state">The object passed to <paramref name="callback"/>.</param>
    internal static void PostFromAnyThread(SendOrPostCallback callback, object? state) =>
        Volatile.Read(ref _dispatcher)?.PostCallback(callback, state);

    private static UiDispatcher GetDispatcher()
    {
        UiThread.VerifyAccess();
        if (_dispatcher is null)
        {
            // Written whole before another thread can read it (PostFromAnyThread).
            Volatile.Write(ref _dispatcher, new UiDispatcher(Wake));
        }

        return _dispatcher;
    }

    private static Win32FrameClocks GetClocks()
    {
        UiThread.VerifyAccess();
        return _clocks ??= new Win32FrameClocks();
    }

    private static Win32FrameScheduler GetFrameScheduler()
    {
        UiThread.VerifyAccess();
        return _frameScheduler ??= GetClocks().Add();
    }

    /// <summary>
    /// Makes the window that <paramref name="slot"/> keeps with <paramref name="create"/> when the slot holds none. A window that
    /// could not be made throws and leaves the slot empty, so the next call tries again. <see cref="Run"/> calls it with the wake
    /// window's slot; the tests call it with a slot of their own.
    /// </summary>
    /// <param name="slot">The window kept, as a handle's value; 0 for none.</param>
    /// <param name="create">Makes the window; gives <see cref="HWND.NULL"/> and the system's error code when it could not.</param>
    /// <exception cref="Win32Exception">The window could not be made; the system's error code is in
    /// <see cref="Win32Exception.NativeErrorCode"/>.</exception>
    internal static void EnsureWindow(ref nint slot, Func<(HWND Window, int Error)> create)
    {
        if (Volatile.Read(ref slot) != 0)
        {
            return;
        }

        (HWND window, int error) = create();
        if (window == HWND.NULL)
        {
            throw new Win32Exception(error);
        }

        Volatile.Write(ref slot, (nint)window);
    }

    // A message-only window receives the wake messages. Unlike PostThreadMessage, a message posted to a window is not discarded
    // while a modal loop (a resize drag, a message box) runs. A run that could not make it throws, and the next run tries again.
    private static void EnsureWakeWindow() => EnsureWindow(ref _wakeWindow, static () => (MessageWindow.Create(WakeClassName, out int error), error));
}
