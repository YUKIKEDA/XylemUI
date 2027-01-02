using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// Reads when the GPU finished a frame that was not finished at the end of its callback: a thread pool wait on the frame's event,
/// whose callback stores the counter with one interlocked write (design §2.11, "GPU の時間で決める 2 ms の判定", row R2).
/// </summary>
/// <remarks>
/// <para>
/// The callback runs on a thread of the pool. It stores the counter together with the number of the frame it was armed for, so
/// that the time of an older frame is never read as a newer one's; arming again first takes the wait off the event and waits for
/// a callback that runs (it does nothing but the store, and waits for nothing). A frame costs nothing here when the GPU has
/// finished by the end of its callback: the scheduler arms the wait only otherwise.
/// </para>
/// <para>
/// The first callback on a thread of the pool attaches that thread to the runtime, which makes its <see cref="Thread"/> object
/// once; nothing else is allocated.
/// </para>
/// </remarks>
internal sealed unsafe class GpuDoneWatch : IDisposable
{
    // The counter takes the low 48 bits of the stored value (about 325 days at 10 MHz), the frame's number the high 16.
    private const int FrameShift = 48;
    private const long CounterMask = (1L << FrameShift) - 1;

    private readonly Slot* _slot;
    private PTP_WAIT _wait;
    private bool _armed;
    private ushort _frame;

    /// <summary>
    /// Initializes a new instance of the <see cref="GpuDoneWatch"/> class with its wait object.
    /// </summary>
    /// <exception cref="Win32Exception">The wait object could not be created.</exception>
    public GpuDoneWatch()
    {
        _slot = (Slot*)NativeMemory.AllocZeroed((nuint)sizeof(Slot));
        _wait = CreateThreadpoolWait((delegate* unmanaged<PTP_CALLBACK_INSTANCE, void*, PTP_WAIT, uint, void>)&Done, _slot, null);
        if (_wait == PTP_WAIT.NULL)
        {
            int error = Marshal.GetLastSystemError();
            NativeMemory.Free(_slot);
            throw new Win32Exception(error);
        }
    }

    /// <summary>Gets the number of frames the wait was armed for, for the benchmarks.</summary>
    internal long Armed { get; private set; }

    /// <summary>
    /// Arms the wait on <paramref name="gpuDone"/> for the next frame number, after taking it off the frame before.
    /// </summary>
    /// <param name="gpuDone">The event the GPU sets when it has finished the frame.</param>
    /// <returns>The frame's number, for <see cref="TryRead"/>.</returns>
    public ushort Arm(HANDLE gpuDone)
    {
        Cancel();

        // Never 0, which the stored value of no frame would match.
        _frame = (ushort)(_frame == ushort.MaxValue ? 1 : _frame + 1);
        _slot->Frame = _frame;
        Volatile.Write(ref _slot->Done, 0);
        SetThreadpoolWait(_wait, gpuDone, null);
        _armed = true;
        Armed++;
        return _frame;
    }

    /// <summary>
    /// Reads when the GPU finished frame <paramref name="frame"/>, if the callback has stored it.
    /// </summary>
    /// <param name="frame">The frame's number from <see cref="Arm"/>.</param>
    /// <param name="now">The counter now, read before this call.</param>
    /// <param name="doneAt">The counter when the event was set; <paramref name="now"/> when the callback ran after it was read.</param>
    /// <returns><see langword="true"/> when the frame's time is stored.</returns>
    public bool TryRead(ushort frame, long now, out long doneAt)
    {
        long stored = Volatile.Read(ref _slot->Done);
        if (stored == 0 || (ushort)(stored >> FrameShift) != frame)
        {
            doneAt = 0;
            return false;
        }

        // The low 48 bits of the difference, with their sign: the callback may store its time between the caller's read of now and the
        // read above, so a time a little after now is no wrap of the counter (Issue #2333).
        long since = ((now - stored) << (64 - FrameShift)) >> (64 - FrameShift);
        doneAt = now - Math.Max(since, 0);
        return true;
    }

    /// <summary>
    /// Takes the wait off its event and waits for a callback that runs, so that the event can be closed: before the renderer
    /// closes it (the window's close), and when the device is lost or the swap chain is replaced.
    /// </summary>
    public void Cancel()
    {
        if (!_armed)
        {
            return;
        }

        SetThreadpoolWait(_wait, HANDLE.NULL, null);
        WaitForThreadpoolWaitCallbacks(_wait, BOOL.TRUE);
        _armed = false;
    }

    /// <summary>
    /// Stores what the callback stores, as the callback does; the tests give the counter.
    /// </summary>
    /// <param name="at">The counter.</param>
    internal void Store(long at) => Store(_slot, at);

    /// <summary>
    /// Takes the wait off, closes it, and frees its memory. A second call does nothing.
    /// </summary>
    public void Dispose()
    {
        if (_wait == PTP_WAIT.NULL)
        {
            return;
        }

        Cancel();
        CloseThreadpoolWait(_wait);
        _wait = PTP_WAIT.NULL;
        NativeMemory.Free(_slot);
    }

    private static void Store(Slot* slot, long at) => Interlocked.Exchange(ref slot->Done, ((long)slot->Frame << FrameShift) | (at & CounterMask));

    // Reads the counter and stores it: neither throws, so there is no catch.
    [UnmanagedCallersOnly]
    private static void Done(PTP_CALLBACK_INSTANCE instance, void* context, PTP_WAIT wait, uint result) =>
        Store((Slot*)context, Stopwatch.GetTimestamp());

    // What the callback writes: the frame's number, set before the wait is armed, and the stored value.
    private struct Slot
    {
        public long Done;
        public ushort Frame;
    }
}
