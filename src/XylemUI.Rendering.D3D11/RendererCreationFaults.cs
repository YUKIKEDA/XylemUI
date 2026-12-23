using TerraFX.Interop.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The test hook that makes the next renderers fail after all their objects were made (design §5.0.2, "確かめ方"): a test asks for
/// failures on the hardware's device, on WARP's, or on both, and sees the renderer fall back to WARP or throw. The counts belong
/// to the thread that makes the renderers, so a test on another thread does not see them.
/// </summary>
internal static class RendererCreationFaults
{
    [ThreadStatic]
    private static int _hardware;

    [ThreadStatic]
    private static int _warp;

    /// <summary>
    /// Makes the next renderers made on this thread fail after all their objects were made, the window's swap chain included.
    /// </summary>
    /// <param name="hardware">How many of the next renderers on a hardware device fail.</param>
    /// <param name="warp">How many of the next renderers on a WARP device fail.</param>
    /// <exception cref="ArgumentOutOfRangeException">A count is negative.</exception>
    public static void Fail(int hardware, int warp)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hardware);
        ArgumentOutOfRangeException.ThrowIfNegative(warp);
        (_hardware, _warp) = (hardware, warp);
    }

    /// <summary>
    /// Gets how many failures are still asked for on this thread for a kind of device.
    /// </summary>
    /// <param name="isWarp">Whether the count is WARP's.</param>
    /// <returns>The failures left.</returns>
    public static int Remaining(bool isWarp) => isWarp ? _warp : _hardware;

    /// <summary>
    /// Throws when a failure is still asked for on this kind of device, and counts it.
    /// </summary>
    /// <param name="isWarp">Whether the device is WARP's.</param>
    /// <exception cref="InvalidOperationException">A failure was asked for; <see cref="Exception.HResult"/> is <c>E_FAIL</c>.</exception>
    public static void ThrowIfAsked(bool isWarp)
    {
        ref int left = ref isWarp ? ref _warp : ref _hardware;
        if (left > 0)
        {
            left--;
            HResults.ThrowIfFailed(E.E_FAIL, "Renderer creation (test fault)");
        }
    }
}
