using XylemUI.Rendering.D3D11;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The Direct3D device of the Windows host, one for the process, which the renderers of its windows borrow (design §6.0.1,
/// "デバイス、アトラス、資源"). It is made with the first window's renderer; the windows after it compile no shader. When the device is
/// lost, it is made again once and every window's renderer on it (design §5.0.2, "デバイスの喪失からの復帰"): the loop waits for the
/// driver's event of the loss, and the windows' frames wait until the renderers are made again. On a WARP that the GPU's failure
/// chose, the loop also waits for the system's change of the adapters, and the renderers go back to the GPU.
/// </summary>
internal sealed class Win32Graphics : IDisposable
{
    private readonly D3D11SharedDevice _device;
    private readonly Dictionary<D3D11Renderer, Win32PlatformWindow> _windows = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32Graphics"/> class.
    /// </summary>
    /// <param name="useWarp"><see langword="true"/> to draw with the WARP software rasterizer, for the tests.</param>
    /// <param name="time">The clock of the waits between the tries to make the device again, which rings its timers on the UI
    /// thread; the system's when not given, whose timers post the tries to the loop.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public Win32Graphics(bool useWarp, TimeProvider? time = null)
    {
        UiThread.VerifyAccess();
        _device = new D3D11SharedDevice(useWarp, time, time is null ? Win32MessageLoop.PostFromAnyThread : null)
        {
            RendererLost = renderer => WindowOf(renderer)?.DeviceLost(),
            RendererRecreated = renderer => WindowOf(renderer)?.DeviceRecreated(),
            LossEventChanged = WaitForLoss,
            Ended = Win32MessageLoop.End,
        };
    }

    /// <summary>Gets the shared device, for the tests.</summary>
    internal D3D11SharedDevice Device => _device;

    /// <summary>
    /// Creates the renderer of a window. The first one picks the device: WARP when the hardware's, or the window's renderer on it,
    /// cannot be made. The windows after it draw on the same device, so one whose renderer cannot be made fails, and the windows
    /// already open go on.
    /// </summary>
    /// <param name="owner">The window the renderer draws into, which is told when the device is lost and made again.</param>
    /// <param name="window">The window handle (<c>HWND</c>).</param>
    /// <param name="width">The client width, in physical pixels.</param>
    /// <param name="height">The client height, in physical pixels.</param>
    /// <param name="composed"><see langword="true"/> for a composition swap chain with premultiplied alpha.</param>
    /// <returns>The renderer; the window disposes it before the host disposes this.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or Direct3D could not create the
    /// renderer.</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    [UiThreadOnly]
    public D3D11Renderer CreateRenderer(Win32PlatformWindow owner, nint window, int width, int height, bool composed)
    {
        UiThread.VerifyAccess();
        D3D11Renderer renderer = _device.CreateRenderer(window, width, height, composed);
        _windows[renderer] = owner;
        return renderer;
    }

    /// <summary>
    /// Takes a window's renderer out before the window disposes it.
    /// </summary>
    /// <param name="renderer">The renderer.</param>
    public void Forget(D3D11Renderer renderer) => _ = _windows.Remove(renderer);

    /// <summary>
    /// Releases the device and what it shares. The renderers are disposed before.
    /// </summary>
    public void Dispose()
    {
        Win32FrameClocks clocks = Win32MessageLoop.Clocks;
        clocks.DeviceLossEvent = default;
        clocks.DeviceLossSignaled = null;
        clocks.AdaptersChangedEvent = default;
        clocks.AdaptersChangedSignaled = null;
        _device.Dispose();
    }

    private Win32PlatformWindow? WindowOf(D3D11Renderer renderer) => _windows.TryGetValue(renderer, out Win32PlatformWindow? window) ? window : null;

    // The loop waits for the event of the device made last, and on a WARP the GPU's failure chose, for the change of the adapters.
    private void WaitForLoss()
    {
        Win32FrameClocks clocks = Win32MessageLoop.Clocks;
        clocks.DeviceLossEvent = _device.LossEvent;
        clocks.DeviceLossSignaled = _device.LossEventSignaled;
        clocks.AdaptersChangedEvent = _device.AdaptersChangedEvent;
        clocks.AdaptersChangedSignaled = _device.AdaptersChanged;
    }
}
