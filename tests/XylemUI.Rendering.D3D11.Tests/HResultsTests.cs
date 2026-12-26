using TerraFX.Interop.DirectX;

namespace XylemUI.Rendering.D3D11.Tests;

// How a failed HRESULT becomes an exception (S7). Losing the device cannot be caused on demand, so the mapping is tested on the
// codes themselves; the recovery is tested in DeviceRecoveryTests, through the hook of DeviceLossFaults.
public sealed class HResultsTests
{
    /// <summary>
    /// The five codes of a lost device become <see cref="GpuDeviceLostException"/> with the code and the reason (design §5.0.2,
    /// "喪失とみなす結果").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - ThrowIfFailed with DEVICE_REMOVED, DEVICE_RESET, DEVICE_HUNG, DRIVER_INTERNAL_ERROR, and NOT_CURRENTLY_AVAILABLE, and a
    ///   removed reason of DEVICE_HUNG.
    ///
    /// Expected:
    /// - <see cref="GpuDeviceLostException"/> each time, with the code in HResult and the reason in RemovedReason.
    /// </remarks>
    [Theory]
    [InlineData(DXGI.DXGI_ERROR_DEVICE_REMOVED)]
    [InlineData(DXGI.DXGI_ERROR_DEVICE_RESET)]
    [InlineData(DXGI.DXGI_ERROR_DEVICE_HUNG)]
    [InlineData(DXGI.DXGI_ERROR_DRIVER_INTERNAL_ERROR)]
    [InlineData(DXGI.DXGI_ERROR_NOT_CURRENTLY_AVAILABLE)]
    public void DeviceLostCodes_ThrowGpuDeviceLostException(int code)
    {
        GpuDeviceLostException lost = Assert.Throws<GpuDeviceLostException>(() =>
            HResults.ThrowIfFailed(code, "Present", DXGI.DXGI_ERROR_DEVICE_HUNG)
        );

        Assert.Equal(code, lost.HResult);
        Assert.Equal(DXGI.DXGI_ERROR_DEVICE_HUNG, lost.RemovedReason);
    }

    /// <summary>
    /// Another failure becomes <see cref="InvalidOperationException"/> with the code; success and positive status codes do not
    /// throw.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - ThrowIfFailed with DXGI_ERROR_INVALID_CALL, with S_OK, and with DXGI_STATUS_OCCLUDED.
    ///
    /// Expected:
    /// - <see cref="InvalidOperationException"/> with the code for the first; nothing for the others.
    /// </remarks>
    [Fact]
    public void OtherResults_ThrowOnlyWhenFailed()
    {
        InvalidOperationException failed = Assert.Throws<InvalidOperationException>(() =>
            HResults.ThrowIfFailed(DXGI.DXGI_ERROR_INVALID_CALL, "ResizeBuffers")
        );
        Assert.Equal(DXGI.DXGI_ERROR_INVALID_CALL, failed.HResult);

        HResults.ThrowIfFailed(0, "Draw");
        HResults.ThrowIfFailed(DXGI.DXGI_STATUS_OCCLUDED, "Present");
    }
}
