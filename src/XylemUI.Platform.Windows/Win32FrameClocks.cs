using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The frame schedulers of the windows of one message loop, and the loop's wait for them (design §6.0.1, "フレームの段"). Each window
/// has a <see cref="Win32FrameScheduler"/>, which waits for one object at a time: its swap chain's, or one of its two timers. The
/// loop waits for the objects of the windows that ask for a frame together with the message queue.
/// </summary>
/// <remarks>
/// <para>
/// A window that starts to wait for its swap chain's object gets a deadline,
/// <see cref="Win32FrameScheduler.SwapChainWaitTimeoutMilliseconds"/> later, and the loop's timeout is the time to the earliest one. A
/// wait that ends for any reason runs the frames of the windows whose deadline has passed, so a window whose object stays unsignaled
/// keeps its time while another window's frames end every wait.
/// </para>
/// <para>
/// The system returns the first signaled handle of the array. So that the windows after it are not kept waiting, the loop asks for
/// the other windows' objects without waiting once one was signaled, from the window after the last one served on. Asking takes a
/// signal, so its result goes to that window's scheduler at once.
/// </para>
/// <para>
/// The system takes 63 handles at most, and two are left for the events that tell of a lost device and of a changed adapter (row
/// R1), so at most <see cref="MostWaited"/> windows are waited for at once. The windows left out of a wait are the first of the
/// next one; the wait then lasts <see cref="LeftOutTimeoutMilliseconds"/> at most, and their objects are asked for after it.
/// </para>
/// </remarks>
internal sealed unsafe class Win32FrameClocks
{
    /// <summary>
    /// The most windows waited for at once: <c>MAXIMUM_WAIT_OBJECTS</c> (64), less the one <c>MsgWaitForMultipleObjectsEx</c> keeps
    /// for the message queue and the two events of row R1.
    /// </summary>
    internal const int MostWaited = 61;

    /// <summary>The longest wait that leaves a window out: a frame at 60 Hz.</summary>
    internal const uint LeftOutTimeoutMilliseconds = 16;

    private readonly List<Win32FrameScheduler> _windows = [];

    // What the wait in progress waits for, made once at the largest size: the windows', then the event of a lost device.
    private readonly HANDLE[] _handles = new HANDLE[MostWaited + 2];
    private readonly Win32FrameScheduler?[] _waited = new Win32FrameScheduler?[MostWaited];

    // The index in _windows of the window served last, and the one a wait that must leave windows out starts from.
    private int _lastServed = -1;
    private int _waitFrom;

    /// <summary>
    /// Gets or sets the event the driver sets when it removes the device, which every wait waits for after the windows' objects,
    /// also with no frame asked for, so that a window that draws nothing finds the loss (design §5.0.2, "見つけ方");
    /// <see cref="HANDLE.NULL"/> for none.
    /// </summary>
    internal HANDLE DeviceLossEvent { get; set; }

    /// <summary>Gets or sets what runs when <see cref="DeviceLossEvent"/> was set.</summary>
    internal Action? DeviceLossSignaled { get; set; }

    /// <summary>
    /// Gets or sets the event the system sets when a graphics adapter comes or goes, which every wait waits for after
    /// <see cref="DeviceLossEvent"/> while the process draws on WARP because the GPU failed, so that it goes back to the GPU (design
    /// §5.0.2, "ハードウェアへの戻り"); <see cref="HANDLE.NULL"/> for none.
    /// </summary>
    internal HANDLE AdaptersChangedEvent { get; set; }

    /// <summary>Gets or sets what runs when <see cref="AdaptersChangedEvent"/> was set.</summary>
    internal Action? AdaptersChangedSignaled { get; set; }

    /// <summary>Gets the number of windows the loop knows, those that ask for no frame included.</summary>
    internal int Count => _windows.Count;

    /// <summary>Gets or sets the clock of the deadlines, in <see cref="Stopwatch"/> ticks; the tests set a fake one.</summary>
    internal Func<long> Now { get; set; } = Stopwatch.GetTimestamp;

    /// <summary>
    /// Makes the scheduler of a new window. Disposing it takes it out of the loop's wait and leaves the other windows' as they are.
    /// </summary>
    /// <returns>The scheduler, with its timer as the clock.</returns>
    /// <exception cref="Win32Exception">A timer could not be made.</exception>
    public Win32FrameScheduler Add()
    {
        var window = new Win32FrameScheduler { Clocks = this };
        _windows.Add(window);
        return window;
    }

    /// <summary>
    /// Takes a window's scheduler out of the wait; its disposal calls it.
    /// </summary>
    /// <param name="window">The scheduler.</param>
    internal void Remove(Win32FrameScheduler window)
    {
        int index = _windows.IndexOf(window);
        if (index < 0)
        {
            return;
        }

        _windows.RemoveAt(index);
        if (index <= _lastServed)
        {
            _lastServed--;
        }

        if (index < _waitFrom)
        {
            _waitFrom--;
        }

        Array.Clear(_waited);
    }

    /// <summary>
    /// Waits for a message or for the frame clock of a window that asks for a frame, and runs the frames that are due.
    /// </summary>
    /// <returns><see langword="true"/> when the wait ended because the message queue has input.</returns>
    /// <exception cref="Win32Exception">The system could not wait.</exception>
    public bool Wait()
    {
        int count = Gather(out uint timeout, out bool leftOut);
        HANDLE lossEvent = DeviceLossEvent;
        HANDLE adaptersEvent = AdaptersChangedEvent;
        int waited = count;
        int lossAt = -1;
        int adaptersAt = -1;
        if (lossEvent != HANDLE.NULL)
        {
            lossAt = waited;
            _handles[waited++] = lossEvent;
        }

        if (adaptersEvent != HANDLE.NULL)
        {
            adaptersAt = waited;
            _handles[waited++] = adaptersEvent;
        }

        uint result;
        fixed (HANDLE* handles = _handles)
        {
            result = MsgWaitForMultipleObjectsEx(
                (uint)waited,
                waited == 0 ? null : handles,
                timeout,
                (uint)QS.QS_ALLINPUT,
                (uint)MWMO.MWMO_INPUTAVAILABLE
            );
        }

        if (result == WAIT.WAIT_FAILED)
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }

        if (lossAt >= 0 && result == WAIT.WAIT_OBJECT_0 + (uint)lossAt)
        {
            DeviceLossSignaled?.Invoke();
            return false;
        }

        if (adaptersAt >= 0 && result == WAIT.WAIT_OBJECT_0 + (uint)adaptersAt)
        {
            AdaptersChangedSignaled?.Invoke();
            return false;
        }

        Serve(result, count, leftOut);

        // WAIT_OBJECT_0 + waited means input is available; the loop's next iteration handles it.
        return result == WAIT.WAIT_OBJECT_0 + (uint)waited;
    }

    /// <summary>
    /// Runs the frame of every window that waits for one, with no wait taken for it: a window's timer while an OS loop runs (OLE's
    /// <c>DoDragDrop</c>, or the size and move loop and the menu loop of another window, design §2.11.1). It takes the signals the
    /// windows' objects already hold, so that a long loop does not leave more behind than the objects hold.
    /// </summary>
    /// <param name="except">The scheduler of the window the OS loop is of, whose frames wait for the loop's end; <see langword="null"/>
    /// to run every window's.</param>
    public void RunPendingFrames(Win32FrameScheduler? except = null)
    {
        // A frame may close windows, whose schedulers leave the list; one that this skips runs at the timer's next tick.
        for (int i = 0; i < _windows.Count; i++)
        {
            Win32FrameScheduler window = _windows[i];
            if (window != except && window.HasPendingFrame)
            {
                window.TakeOwedSignals();
                window.RunFrame();
            }
        }
    }

    // Fills the array of what to wait for from the windows that ask for a frame, and gives the timeout: until the earliest deadline.
    private int Gather(out uint timeout, out bool leftOut)
    {
        timeout = INFINITE;
        leftOut = false;
        ReadOnlySpan<Win32FrameScheduler> windows = CollectionsMarshal.AsSpan(_windows);
        long now = 0;
        long earliest = long.MaxValue;
        int count = 0;
        int next = _waitFrom;
        for (int step = 0; step < windows.Length; step++)
        {
            int index = _waitFrom + step;
            index -= index >= windows.Length ? windows.Length : 0;
            Win32FrameScheduler window = windows[index];
            if (!window.HasPendingFrame)
            {
                continue;
            }

            now = now == 0 ? Now() : now;
            earliest = Math.Min(earliest, window.StartWait(now));
            if (count == MostWaited)
            {
                if (!leftOut)
                {
                    (leftOut, next) = (true, index);
                }

                continue;
            }

            _handles[count] = window.WaitHandle;
            _waited[count++] = window;
        }

        // Without a window left out, every wait starts from the first: the order does not matter then.
        _waitFrom = leftOut ? next : 0;
        if (earliest != long.MaxValue)
        {
            // Rounded up, so that a wait that ran to its end is past the deadline.
            double milliseconds = Math.Ceiling((earliest - now) * 1000.0 / Stopwatch.Frequency);
            timeout = milliseconds > 0 ? (uint)milliseconds : 0;
        }

        if (leftOut)
        {
            timeout = Math.Min(timeout, LeftOutTimeoutMilliseconds);
        }

        return count;
    }

    // Gives the wait's result to the window it is for, then runs what else is due (see the remarks). A frame may close a window or
    // open one: the list is read again at each step, and a window skipped for it keeps its signal for the next wait.
    private void Serve(uint result, int count, bool leftOut)
    {
        int from = _lastServed + 1;
        Win32FrameScheduler? signaled = null;
        if (result < WAIT.WAIT_OBJECT_0 + (uint)count)
        {
            signaled = _waited[(int)(result - WAIT.WAIT_OBJECT_0)]!;
            _lastServed = _windows.IndexOf(signaled);
            signaled.RunFrame(WAIT.WAIT_OBJECT_0);
        }

        // One window, and its object was signaled or it has none due: nothing else to ask for.
        if (_windows.Count == 0 || (signaled is not null && _windows.Count == 1))
        {
            return;
        }

        int windows = _windows.Count;
        for (int step = 0; step < windows && step < _windows.Count; step++)
        {
            int index = (from + step) % _windows.Count;
            Win32FrameScheduler window = _windows[index];
            if (window == signaled || !window.HasPendingFrame)
            {
                continue;
            }

            bool late = window.WaitDeadline != 0 && Now() >= window.WaitDeadline;
            if (!late && signaled is null && !leftOut)
            {
                continue;
            }

            uint own = WaitForSingleObject(window.WaitHandle, 0);
            if (own == WAIT.WAIT_OBJECT_0 || late)
            {
                _lastServed = index;
                window.RunFrame(own == WAIT.WAIT_OBJECT_0 ? WAIT.WAIT_OBJECT_0 : WAIT.WAIT_TIMEOUT);
            }
        }
    }
}
