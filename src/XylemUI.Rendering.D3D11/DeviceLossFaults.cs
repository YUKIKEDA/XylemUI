using TerraFX.Interop.DirectX;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The test hook that loses the device (design §5.0.2, "確かめ方"): Direct3D 11 has no call that removes a device, so a test makes
/// the next call that <see cref="HResults"/> checks on its thread return a lost device's result, with the reason
/// <c>GetDeviceRemovedReason</c> would give, or rings the shared device's event of a loss as the driver does. The device itself is
/// not touched, and the recovery makes a real new one.
/// </summary>
internal static class DeviceLossFaults
{
    private static int _thread;
    private static int _result;
    private static int _reason;
    private static int _eventReason;
    private static int _eventThread;
    private static int _copies;

    /// <summary>
    /// Gets a value indicating whether a loss is asked for on some thread. <see cref="HResults.ThrowIfFailed"/> reads it on each call,
    /// so it is a plain field: one load and a branch on the frame path.
    /// </summary>
    public static bool Armed { get; private set; }

    /// <summary>
    /// Makes the next call that <see cref="HResults"/> checks on this thread fail as on a lost device.
    /// </summary>
    /// <param name="result">The call's result, such as <c>DXGI_ERROR_DEVICE_REMOVED</c>.</param>
    /// <param name="reason">What <c>GetDeviceRemovedReason</c> gives, such as <c>DXGI_ERROR_DEVICE_HUNG</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="result"/> is not a lost device's.</exception>
    public static void FailNextCall(int result = DXGI.DXGI_ERROR_DEVICE_REMOVED, int reason = DXGI.DXGI_ERROR_DEVICE_REMOVED)
    {
        if (!HResults.IsDeviceLost(result))
        {
            throw new ArgumentException("The result is not one of a lost device.", nameof(result));
        }

        (_thread, _result, _reason) = (Environment.CurrentManagedThreadId, result, reason);
        Armed = true;
    }

    /// <summary>
    /// Rings the event of a loss of <paramref name="device"/>, as the driver does when it removes the device, and gives the reason
    /// the device's check reads on this thread.
    /// </summary>
    /// <param name="device">The shared device.</param>
    /// <param name="reason">What <c>GetDeviceRemovedReason</c> gives.</param>
    public static void RingLossEvent(D3D11SharedDevice device, int reason = DXGI.DXGI_ERROR_DEVICE_REMOVED)
    {
        (_eventThread, _eventReason) = (Environment.CurrentManagedThreadId, reason);
        device.RingLossEventForTest();
    }

    /// <summary>
    /// Makes the next look for pictures to copy, on the thread of the external surfaces, fail as on a lost device
    /// (<see cref="SurfaceRelay"/>): the renderers' device stays.
    /// </summary>
    public static void FailNextCopies() => Volatile.Write(ref _copies, 1);

    /// <summary>
    /// Throws when <see cref="FailNextCopies"/> was called, once.
    /// </summary>
    /// <exception cref="GpuDeviceLostException">The failure was asked for.</exception>
    public static void ThrowIfCopiesAsked()
    {
        if (Volatile.Read(ref _copies) != 0 && Interlocked.Exchange(ref _copies, 0) != 0)
        {
            throw new GpuDeviceLostException("A test lost the device of the external surfaces.");
        }
    }

    /// <summary>
    /// Takes the failure asked for, when it is this thread's.
    /// </summary>
    /// <param name="result">The result the call returns.</param>
    /// <param name="reason">The removed reason.</param>
    /// <returns>Whether one was taken.</returns>
    public static bool TryTake(out int result, out int reason)
    {
        result = 0;
        reason = 0;
        if (!Armed || _thread != Environment.CurrentManagedThreadId)
        {
            return false;
        }

        Armed = false;
        (result, reason) = (_result, _reason);
        return true;
    }

    /// <summary>
    /// Takes the reason of a rung event, when it is this thread's.
    /// </summary>
    /// <param name="reason">The removed reason.</param>
    /// <returns>Whether one was taken.</returns>
    public static bool TryTakeEventReason(out int reason)
    {
        reason = _eventReason;
        if (reason == 0 || _eventThread != Environment.CurrentManagedThreadId)
        {
            return false;
        }

        _eventReason = 0;
        return true;
    }

    /// <summary>
    /// Takes back every failure asked for on this thread.
    /// </summary>
    public static void Reset()
    {
        Volatile.Write(ref _copies, 0);
        if (_thread == Environment.CurrentManagedThreadId)
        {
            Armed = false;
        }

        if (_eventThread == Environment.CurrentManagedThreadId)
        {
            _eventReason = 0;
        }
    }
}
