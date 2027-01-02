using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Text;
using static TerraFX.Interop.DirectX.D3D_DRIVER_TYPE;
using static TerraFX.Interop.DirectX.D3D_FEATURE_LEVEL;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// A Direct3D 11 device, its immediate context, the objects of the device that do not change once made (the shaders, the sampler, and
/// the blend states, design §6.0.1, "デバイスの共有の物"), and the textures of the glyph atlas ("グリフアトラス"). The renderers of the
/// windows of a process borrow one, so the second window makes no shader and sends no glyph the first one sent.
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
    private readonly uint _lossCookie;

    // The textures of each cache of images that the renderers on the device draw: one for an app.
    private readonly List<ImageTextures> _imageTextures = [];

    // The GPU's completion marks (design §2.11, "GPU の完了を待つ形"): one fence of the device, whose value each mark advances, or
    // IDXGIDevice2::EnqueueSetEvent on a device with no fence. Both null on neither.
    private readonly ID3D11Fence* _fence;
    private readonly ID3D11DeviceContext4* _context4;
    private readonly IDXGIDevice2* _dxgiDevice;
    private ulong _fenceValue;
    private bool _disposed;

    private D3D11DeviceResources(ID3D11Device* device, ID3D11DeviceContext* context, bool isWarp)
    {
        Device = device;
        Context = context;
        IsWarp = isWarp;
        Uneven = new UnevenShaders(device, PixelShaders);
        FeatureLevel = device->GetFeatureLevel();

        // A failure part way (a shader that cannot be made) releases what was made, so that the device is not leaked.
        try
        {
            VertexShader = QuadShaders.CreateVertexShader(device, QuadShaderBytecode.Vertex, out _inputLayout);
            StatedVertexShader = QuadShaders.CreateStatedVertexShader(device, QuadShaderBytecode.StatedVertex, out _statedInputLayout);
            StretchedVertexShader = QuadShaders.CreateStretchedVertexShader(device);
            for (int i = 0; i < PixelShaders.Length; i++)
            {
                // The paths' are made with the first path (PathShaders), and those of uneven scales with theirs (UnevenShaders).
                var kind = (PixelKind)(i % QuadShaderBytecode.PixelKinds);
                var space = (PixelSpace)(i / QuadShaderBytecode.PixelKinds);
                if (kind is not (PixelKind.Path or PixelKind.Blur) && space != PixelSpace.Uneven)
                {
                    PixelShaders[i] = QuadShaders.CreatePixelShader(device, kind, space);
                }
            }

            Trilinear = CreateTrilinearSampler(device);
            Bordered = CreateBorderedSampler(device);
            Blend = CreateBlendState(device, D3D11_BLEND.D3D11_BLEND_ONE);
            ClearTypeBlend = CreateClearTypeBlendState(device);
            CutBlend = CreateBlendState(device, D3D11_BLEND.D3D11_BLEND_ZERO);
            KeepBlend = CreateBlendState(device, D3D11_BLEND.D3D11_BLEND_ZERO, D3D11_BLEND.D3D11_BLEND_SRC_ALPHA);
            BothSides = CreateRasterizerState(device);
            LossEvent = RegisterLossEvent(device, out _lossCookie);
            _fence = FenceRefused ? null : CreateFence(device, context, out _context4);
            if (_fence is null)
            {
                IDXGIDevice2* dxgiDevice;
                _dxgiDevice = device->QueryInterface(__uuidof<IDXGIDevice2>(), (void**)&dxgiDevice) >= 0 ? dxgiDevice : null;
            }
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

    /// <summary>Gets the paths' shaders, which the first path makes (row R5).</summary>
    public PathShaders Paths { get; } = new();

    /// <summary>Gets what makes the pixel shaders for uneven scales, when the first command needs them.</summary>
    public UnevenShaders Uneven { get; }

    /// <summary>
    /// Gets the vertex shader of stretched glyphs outside every state (row T14); it reads the instances through <see cref="InputLayout"/>.
    /// </summary>
    public ID3D11VertexShader* StretchedVertexShader { get; }

    /// <summary>
    /// Gets the pixel shader of each <see cref="PixelKind"/> outside every state, and after them, in the same order, those of the
    /// commands in a state and those of the states that scale unevenly (<see cref="PixelSpace"/>). The first two of
    /// <see cref="PixelKind.Path"/> are null until <see cref="Paths"/> made them, and one of an uneven state until
    /// the first draw that needs it.
    /// </summary>
    public ID3D11PixelShader*[] PixelShaders { get; } = new ID3D11PixelShader*[3 * QuadShaderBytecode.PixelKinds];

    /// <summary>Gets the sampler of the images.</summary>
    public ID3D11SamplerState* Trilinear { get; }

    /// <summary>Gets the sampler of the shadows' layers: nothing is outside one.</summary>
    public ID3D11SamplerState* Bordered { get; }

    /// <summary>Gets the blend state of every draw but the ClearType glyphs'.</summary>
    public ID3D11BlendState* Blend { get; }

    /// <summary>Gets the blend state of the ClearType glyphs' draws.</summary>
    public ID3D11BlendState* ClearTypeBlend { get; }

    /// <summary>Gets the blend state that only fades the target, by the source's alpha: the hole of a native view (design §5.0.6).</summary>
    public ID3D11BlendState* CutBlend { get; }

    /// <summary>Gets the blend state that keeps only the part of the target the source covers: a clip to a painted path (row R5).</summary>
    public ID3D11BlendState* KeepBlend { get; }

    /// <summary>
    /// Gets the rasterizer state of every draw, which draws both sides of a quad: a transform that mirrors turns a quad's corners the
    /// other way around, and Direct3D's default state draws nothing of such a quad.
    /// </summary>
    public ID3D11RasterizerState* BothSides { get; }

    /// <summary>Gets the textures of the atlas's grayscale pages.</summary>
    public AtlasTextures GrayAtlas { get; } = new(GlyphCoverage.Gray, DXGI_FORMAT.DXGI_FORMAT_R8_UNORM);

    /// <summary>Gets the textures of the atlas's ClearType pages.</summary>
    public AtlasTextures RgbAtlas { get; } = new(GlyphCoverage.Rgb, DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM);

    /// <summary>Gets the textures of the atlas's pages of color glyphs.</summary>
    public AtlasTextures ColorAtlas { get; } = new(GlyphCoverage.Color, DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM);

    /// <summary>
    /// Gets the auto-reset event the driver sets when it removes the device; <see cref="HANDLE.NULL"/> when the device takes none.
    /// The resources close it.
    /// </summary>
    public HANDLE LossEvent { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the devices made from here on make no fence, as a driver that cannot: a test seam,
    /// which the product never sets, for the tests of <c>EnqueueSetEvent</c> in its place.
    /// </summary>
    internal static bool FenceRefused { get; set; }

    /// <summary>Gets a value indicating whether the device marks with its fence, not with <c>EnqueueSetEvent</c>.</summary>
    public bool HasFence => _fence is not null;

    /// <summary>
    /// Gets a value indicating whether the device can tell when the GPU finished a frame's commands (<see cref="SetDoneEvent"/>). A
    /// device with neither a fence nor <c>EnqueueSetEvent</c> cannot, and its frames are presented as they are drawn.
    /// </summary>
    public bool CanMarkDone => _fence is not null || _dxgiDevice is not null;

    /// <summary>
    /// Places the completion mark after the commands sent so far, a frame's, and flushes them to the GPU, so that it starts them
    /// while the UI thread waits for the frame before (design §2.11, "完了の印"): the fence's next value, one sequence for the device.
    /// </summary>
    /// <returns>The mark's value, which <see cref="SetDoneEvent"/> takes; 0 with no fence.</returns>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    public ulong Signal()
    {
        ulong value = 0;
        if (_fence is not null)
        {
            value = ++_fenceValue;
            HRESULT signaled = _context4->Signal(_fence, value);
            HResults.ThrowIfFailed(signaled, "ID3D11DeviceContext4::Signal", RemovedReason(signaled));
        }

        Context->Flush();
        return value;
    }

    /// <summary>
    /// Makes <paramref name="done"/> be set when the GPU has finished the frame of a mark, once the frame is presented: the fence's
    /// <c>SetEventOnCompletion</c> with the mark's value, or <c>EnqueueSetEvent</c> on a device with no fence, which is set when
    /// every command sent so far has finished (design §2.11, "フェンスの無いデバイス"). The event is reset first; it must be a
    /// manual-reset event of the caller's.
    /// </summary>
    /// <param name="value">The value <see cref="Signal"/> returned for the frame.</param>
    /// <param name="done">The event.</param>
    /// <exception cref="InvalidOperationException">The device cannot mark (<see cref="CanMarkDone"/>).</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    public void SetDoneEvent(ulong value, HANDLE done)
    {
        _ = ResetEvent(done);
        if (_fence is not null)
        {
            HRESULT set = _fence->SetEventOnCompletion(value, done);
            HResults.ThrowIfFailed(set, "ID3D11Fence::SetEventOnCompletion", RemovedReason(set));
            return;
        }

        if (_dxgiDevice is null)
        {
            throw new InvalidOperationException("The device has neither a fence nor EnqueueSetEvent.");
        }

        HRESULT enqueued = _dxgiDevice->EnqueueSetEvent(done);
        HResults.ThrowIfFailed(enqueued, "IDXGIDevice2::EnqueueSetEvent", RemovedReason(enqueued));
    }

    /// <summary>
    /// Returns why the device was removed (<c>GetDeviceRemovedReason</c>): <c>S_OK</c> while it is not.
    /// </summary>
    /// <returns>The reason.</returns>
    public int RemovedReason() => Device->GetDeviceRemovedReason();

    // The reason of a call's result that says the device was lost; 0 for another result.
    private int RemovedReason(HRESULT result) => HResults.IsDeviceLost(result) ? RemovedReason() : 0;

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
    /// Gives a renderer the textures of a cache's images, which it shares with the device's other renderers.
    /// </summary>
    /// <param name="images">The images.</param>
    /// <returns>The textures; the renderer gives them back (<see cref="LeaveImageTextures"/>).</returns>
    public ImageTextures TakeImageTextures(TextureCache images)
    {
        foreach (ImageTextures textures in _imageTextures)
        {
            if (ReferenceEquals(textures.Images, images))
            {
                textures.Renderers++;
                return textures;
            }
        }

        var made = new ImageTextures(images) { Renderers = 1 };
        _imageTextures.Add(made);
        return made;
    }

    /// <summary>
    /// Takes back the textures a renderer drew with. They stay, for the next window of the app, while one of them is an image's that
    /// lives.
    /// </summary>
    /// <param name="textures">The textures.</param>
    public void LeaveImageTextures(ImageTextures textures)
    {
        if (--textures.Renderers == 0 && textures.Count == 0)
        {
            _ = _imageTextures.Remove(textures);
        }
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

        foreach (ImageTextures textures in _imageTextures)
        {
            textures.Dispose();
        }

        _imageTextures.Clear();
        GrayAtlas.Dispose();
        RgbAtlas.Dispose();
        ColorAtlas.Dispose();
        ComReference.Release((IUnknown*)_dxgiDevice);
        ComReference.Release((IUnknown*)_fence);
        ComReference.Release((IUnknown*)_context4);
        ComReference.Release((IUnknown*)BothSides);
        ComReference.Release((IUnknown*)KeepBlend);
        ComReference.Release((IUnknown*)CutBlend);
        ComReference.Release((IUnknown*)ClearTypeBlend);
        ComReference.Release((IUnknown*)Blend);
        ComReference.Release((IUnknown*)Trilinear);
        ComReference.Release((IUnknown*)Bordered);
        foreach (ID3D11PixelShader* shader in PixelShaders)
        {
            ComReference.Release((IUnknown*)shader);
        }

        Paths.Dispose();
        ComReference.Release((IUnknown*)StretchedVertexShader);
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

    // The device's fence (ID3D11Device5::CreateFence and ID3D11DeviceContext4::Signal), or null with its context when the device has
    // none: WARP and the hardware on this machine made one (row R2's spike, benchmarks/XylemUI.E2E/GpuFenceCost.cs).
    private static ID3D11Fence* CreateFence(ID3D11Device* device, ID3D11DeviceContext* context, out ID3D11DeviceContext4* context4)
    {
        context4 = null;
        ID3D11Device5* device5;
        if (device->QueryInterface(__uuidof<ID3D11Device5>(), (void**)&device5) < 0)
        {
            return null;
        }

        try
        {
            ID3D11DeviceContext4* signaling;
            if (context->QueryInterface(__uuidof<ID3D11DeviceContext4>(), (void**)&signaling) < 0)
            {
                return null;
            }

            ID3D11Fence* fence;
            if (device5->CreateFence(0, D3D11_FENCE_FLAG.D3D11_FENCE_FLAG_NONE, __uuidof<ID3D11Fence>(), (void**)&fence) < 0)
            {
                _ = signaling->Release();
                return null;
            }

            context4 = signaling;
            return fence;
        }
        finally
        {
            _ = device5->Release();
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

    // Direct3D's default state (ID3D11Device::CreateRasterizerState) but for the culling.
    private static ID3D11RasterizerState* CreateRasterizerState(ID3D11Device* device)
    {
        var description = new D3D11_RASTERIZER_DESC
        {
            FillMode = D3D11_FILL_MODE.D3D11_FILL_SOLID,
            CullMode = D3D11_CULL_MODE.D3D11_CULL_NONE,
            DepthClipEnable = true,
        };
        ID3D11RasterizerState* state;
        HResults.ThrowIfFailed(device->CreateRasterizerState(&description, &state), "ID3D11Device::CreateRasterizerState");
        return state;
    }

    // Premultiplied "over", with a source of ONE: the pixel shader multiplies the color by its alpha (the color's alpha times a glyph's
    // coverage). With a source of ZERO, the target loses the part the source would have covered, and with a
    // destination of SRC_ALPHA too it keeps that part alone.
    private static ID3D11BlendState* CreateBlendState(
        ID3D11Device* device,
        D3D11_BLEND source,
        D3D11_BLEND destination = D3D11_BLEND.D3D11_BLEND_INV_SRC_ALPHA
    )
    {
        var description = default(D3D11_BLEND_DESC);
        description.RenderTarget[0] = new D3D11_RENDER_TARGET_BLEND_DESC
        {
            BlendEnable = true,
            SrcBlend = source,
            DestBlend = destination,
            BlendOp = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD,
            SrcBlendAlpha = source,
            DestBlendAlpha = destination,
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
