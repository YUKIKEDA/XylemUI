using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The paths' shaders of a device, made with the first path that is drawn on it (design §5.0, "The first path"). The call that makes them
/// returns at once, and the driver goes on with them: a draw that needs them before that waits for it, by up to half a second on an
/// integrated GPU. So they are ready only a while after the call.
/// </summary>
/// <remarks>
/// The driver tells nobody when it is done, and drawing a pixel to find out stops as a draw does. The time is about twice the longest that
/// still showed a stop on a PC with a Core i7-1065G7.
/// </remarks>
internal sealed unsafe class PathShaders : IDisposable
{
    private ID3D11InputLayout* _inputLayout;
    private ID3D11InputLayout* _statedInputLayout;
    private long _made;

    /// <summary>
    /// Gets or sets the clock the wait is measured on; another one for tests, set before the first path.
    /// </summary>
    internal TimeProvider Time { get; set; } = TimeProvider.System;

    /// <summary>
    /// Gets or sets how long the driver is given; none for a headless app, whose pictures do not depend on the time, and below zero for never.
    /// </summary>
    internal TimeSpan Wait { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets a value indicating whether the shaders are made.</summary>
    public bool IsMade => VertexShader is not null;

    /// <summary>Gets a value indicating whether the shaders draw without a stop.</summary>
    public bool IsReady => IsMade && Wait >= TimeSpan.Zero && Time.GetElapsedTime(_made) >= Wait;

    /// <summary>Gets the vertex shader of the paths outside every state (row R5).</summary>
    public ID3D11VertexShader* VertexShader { get; private set; }

    /// <summary>Gets the input layout of <see cref="VertexShader"/>.</summary>
    public ID3D11InputLayout* InputLayout => _inputLayout;

    /// <summary>Gets the vertex shader of the paths inside a clip or a transform.</summary>
    public ID3D11VertexShader* StatedVertexShader { get; private set; }

    /// <summary>Gets the input layout of <see cref="StatedVertexShader"/>, with the state stream.</summary>
    public ID3D11InputLayout* StatedInputLayout => _statedInputLayout;

    /// <summary>
    /// Makes the shaders, if they are not made. After a failure the next call tries again.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="pixelShaders">The device's pixel shaders, which take the two of <see cref="PixelKind.Path"/> and the shadows' blur.</param>
    /// <exception cref="InvalidOperationException">Direct3D could not make a shader or an input layout; nothing made is kept.</exception>
    public void Make(ID3D11Device* device, ID3D11PixelShader*[] pixelShaders)
    {
        if (IsMade)
        {
            return;
        }

        ID3D11PixelShader* pixel = null;
        ID3D11PixelShader* statedPixel = null;
        ID3D11PixelShader* blur = null;
        try
        {
            pixel = QuadShaders.CreatePixelShader(device, PixelKind.Path, PixelSpace.Plain);
            statedPixel = QuadShaders.CreatePixelShader(device, PixelKind.Path, PixelSpace.Stated);
            blur = QuadShaders.CreatePixelShader(device, PixelKind.Blur, PixelSpace.Plain);
            StatedVertexShader = QuadShaders.CreateStatedVertexShader(device, QuadShaderBytecode.StatedPathVertex, out _statedInputLayout);
            VertexShader = QuadShaders.CreateVertexShader(device, QuadShaderBytecode.PathVertex, out _inputLayout);
        }
        catch
        {
            ComReference.Release((IUnknown*)pixel);
            ComReference.Release((IUnknown*)statedPixel);
            ComReference.Release((IUnknown*)blur);
            Dispose();
            throw;
        }

        // The device's resources release them with the other pixel shaders.
        pixelShaders[(int)PixelKind.Path] = pixel;
        pixelShaders[(int)PixelKind.Path + QuadShaderBytecode.PixelKinds] = statedPixel;
        pixelShaders[(int)PixelKind.Blur] = blur;
        _made = Time.GetTimestamp();
    }

    /// <summary>
    /// Releases the vertex shaders and the input layouts.
    /// </summary>
    public void Dispose()
    {
        ComReference.Release((IUnknown*)_statedInputLayout);
        ComReference.Release((IUnknown*)StatedVertexShader);
        ComReference.Release((IUnknown*)_inputLayout);
        ComReference.Release((IUnknown*)VertexShader);
        _statedInputLayout = null;
        StatedVertexShader = null;
        _inputLayout = null;
        VertexShader = null;
    }
}
