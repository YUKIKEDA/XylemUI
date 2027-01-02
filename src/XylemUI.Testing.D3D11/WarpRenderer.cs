using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;
using XylemUI.Text;

namespace XylemUI.Testing.D3D11;

/// <summary>
/// Draws a headless app's frames on WARP, Direct3D 11's software rasterizer, into a texture with no window or swap chain, and reads
/// them back (design §12.3). Glyphs are drawn with DirectWrite, as in an app's window. Give it to
/// <see cref="HeadlessOptions.Renderer"/> as <c>Renderer = () => new WarpRenderer()</c>.
/// </summary>
/// <remarks>
/// WARP gives the same pixels for the same version of Windows; a golden made on another version may differ (design §5.0.3).
/// </remarks>
public sealed class WarpRenderer : HeadlessRenderer
{
    private D3D11Renderer? _renderer;
    private D3D11SharedDevice? _device;
    private TimeProvider? _time;
    private Action? _lost;
    private Action? _recreated;

    /// <summary>
    /// Gets the device the frames are drawn on, which finds a loss and makes the device again (design §5.0.2); made with the first
    /// <see cref="Resize"/>, and shared by the app's windows.
    /// </summary>
    internal D3D11SharedDevice? Device => _device;

    /// <summary>
    /// Gets the renderer; made with the first <see cref="Resize"/>.
    /// </summary>
    internal D3D11Renderer? Renderer => _renderer;

    /// <inheritdoc/>
    internal override IRenderTarget Target =>
        _renderer ?? throw new InvalidOperationException("The renderer is given a size before its target is read.");

    /// <inheritdoc/>
    internal override IGlyphRasterizer CreateRasterizer() => new DirectWriteGlyphRasterizer();

    /// <inheritdoc/>
    internal override void Connect(TimeProvider time, Action lost, Action recreated)
    {
        _time = time;
        _lost = lost;
        _recreated = recreated;
    }

    /// <inheritdoc/>
    internal override void ShareDeviceOf(HeadlessRenderer other)
    {
        if (_renderer is null && other is WarpRenderer warp)
        {
            _device = warp._device;
        }
    }

    /// <inheritdoc/>
    internal override void Resize(int width, int height)
    {
        if (_renderer is null)
        {
            // A picture in a test does not depend on the time: a stop is of no account there.
            _device ??= new D3D11SharedDevice(useWarp: true, _time) { ShaderWait = TimeSpan.Zero };
            _device.RendererLost += OnLost;
            _device.RendererRecreated += OnRecreated;
            _renderer = _device.CreateRenderer(0, width, height, composed: false);
        }
        else
        {
            _renderer.Resize(width, height);
        }
    }

    /// <inheritdoc/>
    internal override Color[] Capture(out int width, out int height)
    {
        D3D11Renderer renderer = _renderer ?? throw new InvalidOperationException("The renderer has drawn no frame.");
        width = renderer.Width;
        height = renderer.Height;
        return renderer.CaptureFrame();
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _renderer?.Dispose();
            _renderer = null;
            if (_device is { } device)
            {
                _device = null;
                device.RendererLost -= OnLost;
                device.RendererRecreated -= OnRecreated;
                if (device.Renderers.Count == 0)
                {
                    device.Dispose();
                }
            }
        }

        base.Dispose(disposing);
    }

    // The device tells of every renderer on it.
    private void OnLost(D3D11Renderer renderer)
    {
        if (ReferenceEquals(renderer, _renderer))
        {
            _lost?.Invoke();
        }
    }

    private void OnRecreated(D3D11Renderer renderer)
    {
        if (ReferenceEquals(renderer, _renderer))
        {
            _recreated?.Invoke();
        }
    }
}
