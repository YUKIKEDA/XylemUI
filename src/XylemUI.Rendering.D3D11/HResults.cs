using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using TerraFX.Interop.DirectX;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// Turns a failed <c>HRESULT</c> into an exception, out of line so that the callers stay small (.cursor/rules/perf.mdc).
/// </summary>
internal static class HResults
{
    /// <summary>
    /// Returns a value indicating whether <paramref name="result"/> means the device is gone, so the renderer cannot go on.
    /// </summary>
    /// <param name="result">The <c>HRESULT</c>.</param>
    /// <returns><see langword="true"/> when the device was removed, reset, or hung, the driver had an internal error, or the
    /// device is not available now (design §5.0.2, "喪失とみなす結果").</returns>
    public static bool IsDeviceLost(int result) =>
        result
            is DXGI.DXGI_ERROR_DEVICE_REMOVED
                or DXGI.DXGI_ERROR_DEVICE_RESET
                or DXGI.DXGI_ERROR_DEVICE_HUNG
                or DXGI.DXGI_ERROR_DRIVER_INTERNAL_ERROR
                or DXGI.DXGI_ERROR_NOT_CURRENTLY_AVAILABLE;

    /// <summary>
    /// Throws for a failed result: <see cref="GpuDeviceLostException"/> when the device is gone, otherwise
    /// <see cref="InvalidOperationException"/> with the result in <see cref="Exception.HResult"/>.
    /// </summary>
    /// <param name="result">The <c>HRESULT</c>; a negative value is a failure.</param>
    /// <param name="operation">The call that returned <paramref name="result"/>, for the exception's message.</param>
    /// <param name="removedReason">The device's removed reason, for <see cref="GpuDeviceLostException.RemovedReason"/>; 0 when it was not asked.</param>
    /// <exception cref="GpuDeviceLostException"><paramref name="result"/> means the device is gone.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="result"/> is any other failure.</exception>
    public static void ThrowIfFailed(int result, string operation, int removedReason = 0)
    {
        // The test hook of a lost device (DeviceLossFaults) is read here: one load and a branch beside the result's.
        if (result < 0 || DeviceLossFaults.Armed)
        {
            Fail(result, operation, removedReason);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackTraceHidden]
    private static void Fail(int result, string operation, int removedReason)
    {
        if (result >= 0 && !DeviceLossFaults.TryTake(out result, out removedReason))
        {
            return;
        }

        Throw(result, operation, removedReason);
    }

    [DoesNotReturn]
    [StackTraceHidden]
    private static void Throw(int result, string operation, int removedReason)
    {
        if (IsDeviceLost(result))
        {
            throw new GpuDeviceLostException(operation, result, removedReason);
        }

        throw new InvalidOperationException($"{operation} failed (0x{result:X8}).") { HResult = result };
    }
}
