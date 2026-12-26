using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.D3D_DRIVER_TYPE;
using static TerraFX.Interop.DirectX.D3D_FEATURE_LEVEL;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// A Direct3D 11 device, its immediate context, and the objects of the device that do not change once made: the shaders, the sampler,
/// and the blend states (design §6.0.1, "デバイスの共有の物"). The renderers of the windows of a process borrow one, so the second
/// window makes no shader.
/// </summary>
/// <remarks>
/// It belongs to the UI thread, which alone uses the immediate context. The owner disposes it after the last renderer that borrows
/// it. It binds an event to the device that the driver sets when it removes the device (<c>RegisterDeviceRemovedEvent</c>, design
/// §5.0.2, "見つけ方"): the loop waits for it, so that a window that draws nothing finds the loss too.
/// </remarks>
internal sealed unsafe class D3D11DeviceResources : IDisposable
{
    private readonly ID3D11InputLayout* _inputLayout;
    private readonly ID3D11InputLayout* _statedInputLayout;
    private readonly ID3D11InputLayout* _pathInputLayout;
    private readonly ID3D11InputLayout* _statedPathInputLayout;
    private readonly uint _lossCookie;
    private bool _disposed;

    private D3D11DeviceResources(ID3D11Device* device, ID3D11DeviceContext* context, bool isWarp)
    {
        Device = device;
        Context = context;
        IsWarp = isWarp;
        FeatureLevel = device->GetFeatureLevel();

        // A failure part way (a shader that cannot be made) releases what was made, so that the device is not leaked.
        try
        {
            VertexShader = QuadShaders.CreateVertexShader(device, QuadShaderBytecode.Vertex, out _inputLayout);
            StatedVertexShader = QuadShaders.CreateStatedVertexShader(device, QuadShaderBytecode.StatedVertex, out _statedInputLayout);
            PathVertexShader = QuadShaders.CreateVertexShader(device, QuadShaderBytecode.PathVertex, out _pathInputLayout);
            StatedPathVertexShader = QuadShaders.CreateStatedVertexShader(device, QuadShaderBytecode.StatedPathVertex, out _statedPathInputLayout);
            for (int i = 0; i < PixelShaders.Length; i++)
            {
                PixelShaders[i] = QuadShaders.CreatePixelShader(
                    device,
                    (PixelKind)(i % QuadShaderBytecode.PixelKinds),
                    stated: i >= QuadShaderBytecode.PixelKinds
                );
            }

            Trilinear = CreateTrilinearSampler(device);
            Bordered = CreateBorderedSampler(device);
            Blend = CreateBlendState(device);
            ClearTypeBlend = CreateClearTypeBlendState(device);
            LossEvent = RegisterLossEvent(device, out _lossCookie);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Gets a value indicating whether the device is the WARP software rasterizer.</summary>
    public bool IsWarp { get; }

    /// <summary>Gets the feature level of the device.</summary>
    public D3D_FEATURE_LEVEL FeatureLevel { get; }

    /// <summary>Gets the device.</summary>
    public ID3D11Device* Device { get; }

    /// <summary>Gets the immediate context.</summary>
    public ID3D11DeviceContext* Context { get; }

    /// <summary>Gets the vertex shader of the commands outside every state.</summary>
    public ID3D11VertexShader* VertexShader { get; }

    /// <summary>Gets the input layout of <see cref="VertexShader"/>.</summary>
    public ID3D11InputLayout* InputLayout => _inputLayout;

    /// <summary>Gets the vertex shader of the commands inside a clip or a transform (row R4d).</summary>
    public ID3D11VertexShader* StatedVertexShader { get; }

    /// <summary>Gets the input layout of <see cref="StatedVertexShader"/>, with the state stream.</summary>
    public ID3D11InputLayout* StatedInputLayout => _statedInputLayout;

    /// <summary>Gets the vertex shader of the paths outside every state (row R5).</summary>
    public ID3D11VertexShader* PathVertexShader { get; }

    /// <summary>Gets the input layout of <see cref="PathVertexShader"/>.</summary>
    public ID3D11InputLayout* PathInputLayout => _pathInputLayout;

    /// <summary>Gets the vertex shader of the paths inside a clip or a transform.</summary>
    public ID3D11VertexShader* StatedPathVertexShader { get; }

    /// <summary>Gets the input layout of <see cref="StatedPathVertexShader"/>, with the state stream.</summary>
    public ID3D11InputLayout* StatedPathInputLayout => _statedPathInputLayout;

    /// <summary>
    /// Gets the pixel shader of each <see cref="PixelKind"/> outside every state, and after them, in the same order, those of the
    /// commands in a state.
    /// </summary>
    public ID3D11PixelShader*[] PixelShaders { get; } = new ID3D11PixelShader*[2 * QuadShaderBytecode.PixelKinds];

    /// <summary>Gets the sampler of the images.</summary>
    public ID3D11SamplerState* Trilinear { get; }

    /// <summary>Gets the sampler of the shadows' layers: nothing is outside one.</summary>
    public ID3D11SamplerState* Bordered { get; }

    /// <summary>Gets the blend state of every draw but the ClearType glyphs'.</summary>
    public ID3D11BlendState* Blend { get; }

    /// <summary>Gets the blend state of the ClearType glyphs' draws.</summary>
    public ID3D11BlendState* ClearTypeBlend { get; }

    /// <summary>
    /// Gets the auto-reset event the driver sets when it removes the device; <see cref="HANDLE.NULL"/> when the device takes none.
    /// The resources close it.
    /// </summary>
    public HANDLE LossEvent { get; }

    /// <summary>
    /// Returns why the device was removed (<c>GetDeviceRemovedReason</c>): <c>S_OK</c> while it is not.
    /// </summary>
    /// <returns>The reason.</returns>
    public int RemovedReason() => Device->GetDeviceRemovedReason();

    /// <summary>
    /// Creates a hardware device and its objects.
    /// </summary>
    /// <param name="featureLevel10"><see langword="true"/> to ask for feature level 10.0 only, for the tests.</param>
    /// <returns>The device's resources, or <see langword="null"/> when there is no hardware device.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or Direct3D could not create the
    /// shaders or the states.</exception>
    public static D3D11DeviceResources? TryCreateHardware(bool featureLevel10)
    {
        UiThread.VerifyAccess();
        return TryCreateDevice(D3D_DRIVER_TYPE_HARDWARE, featureLevel10, out ID3D11Device* device, out ID3D11DeviceContext* context) >= 0
            ? new D3D11DeviceResources(device, context, isWarp: false)
            : null;
    }

    /// <summary>
    /// Creates a device of one kind and its objects.
    /// </summary>
    /// <param name="driver">The hardware's driver type or WARP's.</param>
    /// <param name="featureLevel10"><see langword="true"/> to ask for feature level 10.0 only, for the tests.</param>
    /// <param name="adapter">The GPU, for a benchmark on one of several; null for the system's choice.</param>
    /// <returns>The device's resources.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or Direct3D could not create the device
    /// or the shaders.</exception>
    public static D3D11DeviceResources CreateOn(D3D_DRIVER_TYPE driver, bool featureLevel10, IDXGIAdapter* adapter = null)
    {
        UiThread.VerifyAccess();
        bool warp = driver == D3D_DRIVER_TYPE_WARP;
        HResults.ThrowIfFailed(
            TryCreateDevice(driver, featureLevel10, out ID3D11Device* device, out ID3D11DeviceContext* context, adapter),
            warp ? "D3D11CreateDevice (WARP)" : "D3D11CreateDevice (hardware)"
        );
        return new D3D11DeviceResources(device, context, warp);
    }

    /// <summary>
    /// Creates a WARP device that tells itself apart as the hardware's (<see cref="IsWarp"/> is <see langword="false"/>): a test seam,
    /// for the tests of the recovery on a hardware device on a machine whose hardware device may be WARP or absent.
    /// </summary>
    /// <param name="featureLevel10"><see langword="true"/> to ask for feature level 10.0 only.</param>
    /// <returns>The device's resources.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or Direct3D could not create the device
    /// or the shaders.</exception>
    internal static D3D11DeviceResources CreateWarpAsHardware(bool featureLevel10)
    {
        UiThread.VerifyAccess();
        HResults.ThrowIfFailed(
            TryCreateDevice(D3D_DRIVER_TYPE_WARP, featureLevel10, out ID3D11Device* device, out ID3D11DeviceContext* context),
            "D3D11CreateDevice (WARP as the hardware)"
        );
        return new D3D11DeviceResources(device, context, isWarp: false);
    }

    /// <summary>
    /// Releases the objects, the context, and the device.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (LossEvent != HANDLE.NULL)
        {
            ID3D11Device4* device4;
            if (Device->QueryInterface(__uuidof<ID3D11Device4>(), (void**)&device4) >= 0)
            {
                device4->UnregisterDeviceRemoved(_lossCookie);
                _ = device4->Release();
            }

            _ = CloseHandle(LossEvent);
        }

        ComReference.Release((IUnknown*)ClearTypeBlend);
        ComReference.Release((IUnknown*)Blend);
        ComReference.Release((IUnknown*)Trilinear);
        ComReference.Release((IUnknown*)Bordered);
        foreach (ID3D11PixelShader* shader in PixelShaders)
        {
            ComReference.Release((IUnknown*)shader);
        }

        ComReference.Release((IUnknown*)_statedPathInputLayout);
        ComReference.Release((IUnknown*)StatedPathVertexShader);
        ComReference.Release((IUnknown*)_pathInputLayout);
        ComReference.Release((IUnknown*)PathVertexShader);
        ComReference.Release((IUnknown*)_statedInputLayout);
        ComReference.Release((IUnknown*)StatedVertexShader);
        ComReference.Release((IUnknown*)_inputLayout);
        ComReference.Release((IUnknown*)VertexShader);
        ComReference.Release((IUnknown*)Context);
        ComReference.Release((IUnknown*)Device);
    }

    // The event of the device's removal (ID3D11Device4, which every Windows 11 has, design §1). A device that takes none is found
    // lost by the results of its calls alone.
    private static HANDLE RegisterLossEvent(ID3D11Device* device, out uint cookie)
    {
        cookie = 0;
        ID3D11Device4* device4;
        if (device->QueryInterface(__uuidof<ID3D11Device4>(), (void**)&device4) < 0)
        {
            return HANDLE.NULL;
        }

        try
        {
            HANDLE lost = CreateEventW(null, BOOL.FALSE, BOOL.FALSE, null);
            if (lost == HANDLE.NULL)
            {
                return HANDLE.NULL;
            }

            uint registered;
            if (device4->RegisterDeviceRemovedEvent(lost, &registered) < 0)
            {
                _ = CloseHandle(lost);
                return HANDLE.NULL;
            }

            cookie = registered;
            return lost;
        }
        finally
        {
            _ = device4->Release();
        }
    }

    private static HRESULT TryCreateDevice(
        D3D_DRIVER_TYPE driver,
        bool featureLevel10,
        out ID3D11Device* device,
        out ID3D11DeviceContext* context,
        IDXGIAdapter* adapter = null
    )
    {
        D3D_FEATURE_LEVEL* levels = stackalloc D3D_FEATURE_LEVEL[] { D3D_FEATURE_LEVEL_11_0, D3D_FEATURE_LEVEL_10_1, D3D_FEATURE_LEVEL_10_0 };
        uint levelCount = 3;
        if (featureLevel10)
        {
            levels[0] = D3D_FEATURE_LEVEL_10_0;
            levelCount = 1;
        }

        uint flags = (uint)D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT;
        ID3D11Device* createdDevice;
        ID3D11DeviceContext* createdContext;
        HRESULT result = D3D11CreateDevice(
            adapter,
            adapter is null ? driver : D3D_DRIVER_TYPE_UNKNOWN,
            HMODULE.NULL,
            flags,
            levels,
            levelCount,
            TerraFX.Interop.DirectX.D3D11.D3D11_SDK_VERSION,
            &createdDevice,
            null,
            &createdContext
        );
        device = result >= 0 ? createdDevice : null;
        context = result >= 0 ? createdContext : null;
        return result;
    }

    // Premultiplied "over": the pixel shader multiplies the color by its alpha (the color's alpha times a glyph's coverage).
    private static ID3D11BlendState* CreateBlendState(ID3D11Device* device)
    {
        var description = default(D3D11_BLEND_DESC);
        description.RenderTarget[0] = new D3D11_RENDER_TARGET_BLEND_DESC
        {
            BlendEnable = true,
            SrcBlend = D3D11_BLEND.D3D11_BLEND_ONE,
            DestBlend = D3D11_BLEND.D3D11_BLEND_INV_SRC_ALPHA,
            BlendOp = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD,
            SrcBlendAlpha = D3D11_BLEND.D3D11_BLEND_ONE,
            DestBlendAlpha = D3D11_BLEND.D3D11_BLEND_INV_SRC_ALPHA,
            BlendOpAlpha = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD,
            RenderTargetWriteMask = (byte)D3D11_COLOR_WRITE_ENABLE.D3D11_COLOR_WRITE_ENABLE_ALL,
        };
        ID3D11BlendState* blend;
        HResults.ThrowIfFailed(device->CreateBlendState(&description, &blend), "ID3D11Device::CreateBlendState");
        return blend;
    }

    // Dual-source: each channel of the target takes the color by its own alpha, the shader's second output (GPUI's
    // create_blend_state_for_subpixel_rendering, directx_renderer.rs, lines 1513 to 1530). The target's alpha is not written.
    private static ID3D11BlendState* CreateClearTypeBlendState(ID3D11Device* device)
    {
        var description = default(D3D11_BLEND_DESC);
        description.RenderTarget[0] = new D3D11_RENDER_TARGET_BLEND_DESC
        {
            BlendEnable = true,
            SrcBlend = D3D11_BLEND.D3D11_BLEND_SRC1_COLOR,
            DestBlend = D3D11_BLEND.D3D11_BLEND_INV_SRC1_COLOR,
            BlendOp = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD,
            SrcBlendAlpha = D3D11_BLEND.D3D11_BLEND_ONE,
            DestBlendAlpha = D3D11_BLEND.D3D11_BLEND_ZERO,
            BlendOpAlpha = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD,
            RenderTargetWriteMask = (byte)(
                D3D11_COLOR_WRITE_ENABLE.D3D11_COLOR_WRITE_ENABLE_ALL & ~D3D11_COLOR_WRITE_ENABLE.D3D11_COLOR_WRITE_ENABLE_ALPHA
            ),
        };
        ID3D11BlendState* blend;
        HResults.ThrowIfFailed(device->CreateBlendState(&description, &blend), "ID3D11Device::CreateBlendState");
        return blend;
    }

    // Linear between the texels and between the two nearest mipmaps (Flutter's default quality, design §5.0.4, "Textures"), with
    // the edges clamped: a texel past the image's edge is the edge's.
    private static ID3D11SamplerState* CreateTrilinearSampler(ID3D11Device* device)
    {
        var description = new D3D11_SAMPLER_DESC
        {
            Filter = D3D11_FILTER.D3D11_FILTER_MIN_MAG_MIP_LINEAR,
            AddressU = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_CLAMP,
            AddressV = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_CLAMP,
            AddressW = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_CLAMP,
            ComparisonFunc = D3D11_COMPARISON_FUNC.D3D11_COMPARISON_NEVER,
            MaxLOD = float.MaxValue,
        };
        ID3D11SamplerState* sampler;
        HResults.ThrowIfFailed(device->CreateSamplerState(&description, &sampler), "ID3D11Device::CreateSamplerState");
        return sampler;
    }

    // Linear between the texels, with nothing past the texture's edge: the blur of a shadow reads past its layer.
    private static ID3D11SamplerState* CreateBorderedSampler(ID3D11Device* device)
    {
        var description = new D3D11_SAMPLER_DESC
        {
            Filter = D3D11_FILTER.D3D11_FILTER_MIN_MAG_LINEAR_MIP_POINT,
            AddressU = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_BORDER,
            AddressV = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_BORDER,
            AddressW = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_BORDER,
            ComparisonFunc = D3D11_COMPARISON_FUNC.D3D11_COMPARISON_NEVER,
            MaxLOD = float.MaxValue,
        };
        ID3D11SamplerState* sampler;
        HResults.ThrowIfFailed(device->CreateSamplerState(&description, &sampler), "ID3D11Device::CreateSamplerState");
        return sampler;
    }
}
