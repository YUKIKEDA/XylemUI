using XylemUI.Rendering.D3D11;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The Direct3D device of the Windows host, one for the process, which the renderers of its windows borrow (design §6.0.1,
/// "デバイス、アトラス、資源"). It is made with the first window's renderer; the windows after it compile no shader.
/// </summary>
/// <param name="useWarp"><see langword="true"/> to draw with the WARP software rasterizer, for the tests.</param>
internal sealed class Win32Graphics(bool useWarp) : IDisposable
{
    private D3D11DeviceResources? _resources;

    /// <summary>
    /// Creates the renderer of a window. The first one picks the device: WARP when the hardware's, or the window's renderer on it,
    /// cannot be made. The windows after it draw on the same device, so one whose renderer cannot be made fails, and the windows
    /// already open go on.
    /// </summary>
    /// <param name="window">The window handle (<c>HWND</c>).</param>
    /// <param name="width">The client width, in physical pixels.</param>
    /// <param name="height">The client height, in physical pixels.</param>
    /// <param name="composed"><see langword="true"/> for a composition swap chain with premultiplied alpha.</param>
    /// <returns>The renderer; the window disposes it before the host disposes this.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or Direct3D could not create the
    /// renderer.</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    [UiThreadOnly]
    public D3D11Renderer CreateRenderer(nint window, int width, int height, bool composed)
    {
        UiThread.VerifyAccess();
        return _resources is null
            ? D3D11Renderer.CreateFirst(window, width, height, useWarp, featureLevel10: false, composed, out _resources)
            : D3D11Renderer.Create(_resources, window, width, height, composed);
    }

    /// <summary>
    /// Releases the device and what it shares. The renderers are disposed before.
    /// </summary>
    public void Dispose()
    {
        _resources?.Dispose();
        _resources = null;
    }
}
