using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Text;
using static TerraFX.Interop.DirectX.D3D_DRIVER_TYPE;
using static TerraFX.Interop.DirectX.D3D_FEATURE_LEVEL;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// Draws a <see cref="DisplayList"/> into a window with Direct3D 11, through the COM vtables directly (design §5.2).
/// </summary>
/// <remarks>
/// <para>
/// The swap chain is flip-model (<c>FLIP_DISCARD</c>, two buffers) with a frame latency waitable object and a maximum latency of
/// one frame. The platform's message loop waits on <see cref="FrameLatencyWaitableObject"/> together with the message queue,
/// and calls <see cref="Render"/> when it is signaled (design §2.11).
/// </para>
/// <para>
/// A window that shows the OS's Mica material has a composition swap chain instead (design §6.0.2, "Mica の描き方"):
/// premultiplied alpha, <c>FLIP_SEQUENTIAL</c>, stretched, two buffers, the same waitable object, as the content of a
/// DirectComposition visual bound to the window. The frame is cleared with transparency where the tree paints nothing, and the
/// blend state already writes premultiplied alpha, so the back buffer goes to the swap chain as it is.
/// </para>
/// <para>
/// COM references are released here, in order, never by the GC (design §2.9). <see cref="Resize"/> releases the render target
/// view before <c>ResizeBuffers</c> and creates it again after (design §2.11.1). All members belong to the UI thread.
/// </para>
/// <para>
/// The pages of the glyph atlas are the slices of three texture arrays: 8-bit grayscale coverage, RGBA ClearType coverage
/// (design §5.0.3, "ClearType"), and premultiplied BGRA color glyphs ("Color glyphs"). Rectangles, grayscale glyphs, and color
/// glyphs share one blend state, ClearType glyphs have the dual-source one, and the frame is drawn in the display list's order, split into draws only where the blend state changes. Before the
/// instances are written, the atlas's changes are uploaded (design §5.0.3): a page whose id changed is uploaded whole, the other
/// pages only in their dirty regions. Direct3D 11 orders these writes after the draws already issued that read the texture, so no
/// fence is needed (design §5.0.2).
/// </para>
/// <para>
/// The gamma, the contrast, and the order of the subpixels come from <see cref="TextRendering"/>, which the platform reads for
/// the window's monitor; the kind of coverage of each glyph run comes from the display list.
/// </para>
/// <para>
/// Each image of the window's <see cref="TextureCache"/> has a texture of its own, with its mipmaps (design §5.0.4, "Textures").
/// Before the instances are written, the textures of the released images are let go and the queued images are uploaded; an image is
/// drawn with its texture bound, so the draws split at each image, and sampled between its mipmaps (trilinear).
/// </para>
/// </remarks>
public sealed unsafe partial class D3D11Renderer : IDisposable, IRenderTarget
{
    // The rows of one command in the shape buffer, and the kinds QuadShaders' ShapeColor tells apart (row R4). Brushed text's rows
    // have the kind of text, which only the text shaders read.
    private const int ShapeRows = 6;

    // The most bytes of a buffer that grows with a frame, by default (GPUI's MAX_INSTANCE_BUFFER_SIZE, directx_renderer.rs 30).
    private const long MaxBufferBytes = 256L * 1024 * 1024;
    private const float ShapeKind = 1;
    private const float OuterShadowKind = 2;
    private const float InsetShadowKind = 3;
    private const float LineKind = 4;
    private const float FillEllipseKind = 5;
    private const float StrokeEllipseKind = 6;
    private const float ArcKind = 7;
    private const float SectorKind = 8;
    private const float TextKind = 9;

    // The period of a line without dashes: one dash as long as the line, and a gap no frame reaches.
    private const float NoDashGap = 1e9f;

    private const int StateRows = QuadShaders.StateRows;

    // The register of the edges of the paths (QuadShaders' Edges).
    private const uint EdgesRegister = 8;

    // The register of an image's texture, after the state buffer's (QuadShaders' Image).
    private const uint ImageRegister = 7;

    // The bit of a draw's key that tells the stated shaders' draws apart (row R4d), between the pixel shader's and the layer's.
    private const int StatedKey = 1 << 11;

    // And those of the shaders for uneven scales (PixelSpace.Uneven), besides it.
    private const int UnevenKey = 1 << 9;

    // In a path's second row, in place of its gradient: the paint is a layer's texture (WriteLayerPath).
    private const float LayerPaint = -2;

    // A shadow is blurred along the rows of its picture and down the columns.
    private const int BlurPasses = 2;

    // In place of the number of a cell's edges: the quad is outside the path, and its fourth value is its height in cells.
    private const uint OutsidePath = uint.MaxValue;

    // There too: the paint is the picture of a shadow, around the path and not in it (WritePathShadow).
    private const float ShadowPaint = -3;

    // And a hole's: it fades what is drawn before it.
    private const int CutKey = 1 << 10;

    // The layer of the draw of an app's first surface (design §5.0.5), the next ones after it: past every slot of the images, and
    // within the bits a draw's key has for a layer.
    private const int SurfaceLayer = 1 << 17;

    private const uint SwapChainFlags = (uint)DXGI_SWAP_CHAIN_FLAG.DXGI_SWAP_CHAIN_FLAG_FRAME_LATENCY_WAITABLE_OBJECT;
    private const DXGI_FORMAT BackBufferFormat = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM;

    private static readonly Color Opaque = Color.FromRgb(0xFFFFFF);
    private static readonly Vector4 NoClip = new(float.NegativeInfinity, float.NegativeInfinity, float.PositiveInfinity, float.PositiveInfinity);

    // The number of the last upload of the edges of paths, over all the renderers: a path's cells are drawn by any of them.
    private static long _pathUploads;

    // The place the captures' drops are reported at, apart from the draws': a capture that keeps failing while the frames fit is
    // reported once, and a fitting capture clears its own record only.
    private readonly object _captureReports = new();

    // The layers of opacity groups (row R4c). 32 MB holds two layers of a 2,560 x 1,440 window.
    private readonly LayerPool _layers = new(32L << 20);

    // The window the renderer draws into (HWND.NULL offscreen), and whether a composition swap chain was asked for: a renderer made
    // again after a loss makes its swap chain from them (design §5.0.2, "作り直す形").
    private readonly HWND _window;
    private readonly bool _composedAsked;

    // The device, the context, the shaders, the sampler, and the blend states are the D3D11DeviceResources' the renderer borrows, or
    // its own (_owned): it releases them only then. They and the renderer's own objects of the device are made again in the same
    // renderer after a loss (design §5.0.2, "作り直す形"), so none is readonly; while the device is lost, all are null.
    private ID3D11Device* _device;
    private ID3D11DeviceContext* _context;
    private IDXGISwapChain2* _swapChain;
    private ID3D11VertexShader* _vertexShader;
    private ID3D11InputLayout* _inputLayout;
    private ID3D11VertexShader* _statedVertexShader;
    private ID3D11InputLayout* _statedInputLayout;

    // The textures of the glyph atlas, borrowed with the device's other resources (Borrow); null while the device is lost.
    private AtlasTextures? _grayAtlas;
    private AtlasTextures? _rgbAtlas;
    private AtlasTextures? _colorAtlas;

    // D3D11DeviceResources.PixelShaders: one of each kind for each PixelSpace.
    private ID3D11PixelShader*[]? _pixelShaders;
    private ID3D11SamplerState* _trilinear;
    private ID3D11SamplerState* _bordered;
    private ID3D11Buffer* _targetConstants;
    private ID3D11BlendState* _blend;
    private ID3D11BlendState* _clearTypeBlend;
    private ID3D11BlendState* _cutBlend;
    private ID3D11BlendState* _keepBlend;

    // Whether the list being drawn goes under native views in the compositor, so that its groups have holes for them.
    private bool _cutsHoles;
    private HANDLE _frameLatencyWaitable;

    // The window's DirectComposition tree: a Mica window's, and that of a window a native view was put in, which moved to it (design
    // §5.0.6). It outlives a lost device. The swap chain the move replaced stays until the new one's first frame shows.
    private WindowComposition? _composition;
    private Action? _nativeCursorChanged;
    private bool _moved;
    private IDXGISwapChain2* _replacedSwapChain;
    private HANDLE _replacedWaitable;

    // Whether the window could not move on this device, and the native views told so.
    private bool _refusesViews;

    // Whether no picture could be made over the native views on this device, and the popups are drawn under them.
    private bool _refusesPictures;
    private List<INativeView>? _refusedViews;

    // The device's resources the renderer made for itself; null when it borrows a host's.
    private D3D11DeviceResources? _owned;

    // The resources the renderer draws with, its own or borrowed; null while the device is lost.
    private D3D11DeviceResources? _resources;

    // The window's completion marks (design §2.11, "完了の印"): the fence's value of the frame drawn last, whether the frame presented
    // last has a mark, and the manual-reset event set when the GPU has finished it, kept over a loss. A renderer with no swap chain,
    // or on a device that cannot mark, has none.
    private ulong _drawnValue;
    private bool _presentedMarked;
    private HANDLE _doneEvent;

    // The device that makes the renderer again after a loss (design §5.0.2); null for a renderer that owns its device or borrows
    // resources nobody recovers, which throws GpuDeviceLostException as before.
    private D3D11SharedDevice? _shared;

    // Whether the device is lost and the renderer holds nothing of it, until the shared device makes it again (design §5.0.2,
    // "失った後、作り直すまでのレンダラ").
    private bool _lost;

    // Whether frames are measured (StartMeasuringFrames): a renderer made again measures them on its new device.
    private bool _measureFrames;

    private TextRenderingParameters _textRendering = TextRenderingParameters.Default;

    // The groups open while the instances are written, and the layers open while the draws run, with their bounds (row R4c).
    private GroupState[] _groupStates = new GroupState[8];
    private Vector4[] _targetStack = new Vector4[8];
    private int[] _targetLayers = new int[8];
    private DrawRange[] _draws = new DrawRange[16];

    // While the instances are written: the last instance that is a shape or a shadow outside every state and every layer's move,
    // which the next draw of a state can take in (-1 for none), the index of the empty state, and how many such shapes the draws
    // of states took in (AddToStated).
    private int _lone;
    private int _empty;
    private int _joins;

    // The texture an offscreen renderer draws into in place of a swap chain's back buffer (design §12.3, row P02a2); null with a
    // swap chain.
    private ID3D11Texture2D* _offscreen;
    private ID3D11RenderTargetView* _renderTarget;

    // The target of the lists being drawn, outside their layers, and its size: the back buffer, or an image (CaptureInto).
    private ID3D11RenderTargetView* _root;
    private Vector4 _rootSize;

    // Whether the frame's GPU time started: at its first capture, or at its draw.
    private bool _measuring;
    private ID3D11Buffer* _instances;
    private ID3D11Buffer* _stateStream;
    private int _instanceCapacity;

    // Whether the last draw was dropped because a buffer could not hold it, and whether a drop was reported since a frame last fit
    // (design §5.0.2, "インスタンスのバッファの上限").
    private bool _dropped;
    private bool _dropReported;

    // Whether a capture's drop was reported since a capture last fit: the captures report apart from the draws (_captureReports).
    private bool _captureDropReported;
    private bool _droppedCapture;
    private RowBuffer _stateRows;

    // The scopes open while the instances are written (row R4d): whether each is a state, and for a state the state and the text
    // scale outside it.
    private bool[] _scopeIsState = new bool[8];
    private int[] _savedStates = new int[8];

    // Whether each state of the list being written scales x and y differently, or has a clip that does (IsUneven).
    private bool[] _unevenStates = new bool[8];

    // Whether the last frame drew a command of an uneven scale with the shader of even scales, which UnevenShaders was not ready for.
    private bool _drewEven;
    private int[] _savedRecords = new int[8];
    private float[] _savedTextScales = new float[8];
    private RowBuffer _shapeRows;
    private RowBuffer _brushRows;

    // The edges of the cells of a list's paths (row R5).
    private RowBuffer _pathEdges;
    private int[] _brushStarts = new int[16];
    private GpuFrameTimer? _gpuTimer;

    // The draws since the measuring started, the dropped ones too: the developer tools tell a frame's GPU time by its draw, also
    // after a loss, whose new device has a new timer.
    private int _measuredDraws;

    // Whether the state stream is mapped in WriteInstances, so that its finally unmaps only a stream that was.
    private bool _streamMapped;
    private (uint Count, long Qpc)[] _presents = [];

    // The textures of the app's images, which the renderers on the device share, and their array as of the last draw or capture: another
    // renderer may have put them in a longer one since (row IM1).
    private ImageTextures? _imageTextures;
    private ImageTexture[] _images = [];
    private uint _lastReportedPresent;
    private bool _disposed;

    // The copies of the apps' pictures that this renderer's lists draw (design §5.0.5); null until a list draws one.
    private SurfaceViews? _surfaces;

    // The color last given to the opaque window's swap chain as its background (design §2.11.1, "画面に出る時期", row RS1); null
    // before the first frame and without such a swap chain.
    private Color? _background;

    private D3D11Renderer(D3D11DeviceResources? shared, HWND window, int width, int height, bool composed = false)
    {
        _window = window;
        _composedAsked = composed;
        Width = width;
        Height = height;
        if (shared is null)
        {
            // Made while the device is lost: the shared device makes its objects with the others' (design §5.0.2).
            _lost = true;
            return;
        }

        // A failure part way (a swap chain the window already has) releases what was made, so that the window can get a swap chain
        // again.
        try
        {
            Build(shared);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the device is the WARP software rasterizer (no hardware device, or asked for).
    /// </summary>
    public bool IsWarp { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the renderer draws into a composition swap chain with premultiplied alpha, the content of a
    /// DirectComposition visual on the window (design §6.0.2, "Mica の描き方"): asked for and made. <see langword="false"/> for
    /// the opaque swap chain, also when the composition one was asked for and could not be made.
    /// </summary>
    public bool IsComposed { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a native view moved the opaque window to DirectComposition (design §5.0.6), for the benchmarks.
    /// </summary>
    internal bool IsMoved => _moved;

    /// <summary>
    /// Gets the number of pictures drawn over native views in the last frame (design §5.0.6, "層"), for the tests and the benchmarks.
    /// </summary>
    internal int PictureCount => _composition?.Pictures.Count ?? 0;

    /// <summary>
    /// Gets the parts of the window the pictures of the popups over native views cover, back to front: for tests.
    /// </summary>
    internal Vector4[] PictureRegions => _composition is null ? [] : [.. _composition.Pictures.Select(static picture => picture.Region)];

    /// <summary>
    /// Gets or sets a value indicating whether the renderers made from here on refuse a composition swap chain, as if
    /// DirectComposition had failed. A test seam, which the product never sets: for the tests of the opaque window a Mica window
    /// falls back to (design §6.0.2, "寿命").
    /// </summary>
    internal static bool RefuseComposition { get; set; }

    /// <summary>
    /// Gets or sets how text is drawn: the gamma and contrast of the correction and the order of the subpixels (design §5.0.3).
    /// Set it from the window (<c>Win32Window.TextRendering</c>) when the renderer is made and whenever the window's value changes;
    /// until then it is <see cref="TextRenderingParameters.Default"/>. Its <see cref="TextRenderingParameters.Coverage"/> is not
    /// read here: each glyph run carries its own.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    public TextRenderingParameters TextRendering
    {
        // A block body, as the setter's attribute puts it on two lines: SA1504 wants both accessors of one shape.
        get { return _textRendering; }
        [UiThreadOnly]
        set => SetTextRendering(value);
    }

    /// <summary>
    /// Gets the feature level of the device.
    /// </summary>
    internal D3D_FEATURE_LEVEL FeatureLevel { get; private set; }

    /// <summary>
    /// Gets the number of draws of the last <see cref="Draw(ReadOnlySpan{DisplayList}, Color, GlyphAtlas?)"/>, for the tests of where the frame is split.
    /// </summary>
    internal int LastDrawCount { get; private set; }

    /// <summary>
    /// Gets the number of instances the last list of the last draw wrote, for the measurements of how a frame is drawn (row R11).
    /// </summary>
    internal int LastInstanceCount { get; private set; }

    /// <summary>
    /// Gets the number of shapes outside every state that the last list of the last draw drew in a state's draw (row R11,
    /// <c>AddToStated</c>), for the tests of how a frame is drawn.
    /// </summary>
    internal int LastJoinCount { get; private set; }

    /// <summary>
    /// Gets the number of layer textures the renderer holds (row R4c).
    /// </summary>
    internal int LayerCount => _layers.Count;

    /// <summary>
    /// Gets the bytes the layer textures hold.
    /// </summary>
    internal long LayerBytes => _layers.Bytes;

    /// <summary>
    /// Gets the number of layers refused because the pool of layer textures was full; their children took the group's alpha.
    /// </summary>
    internal int LayersRefused => _layers.RefusedCount;

    /// <summary>
    /// Gets or sets the most bytes the layer textures may hold together.
    /// </summary>
    internal long LayerCapacityBytes
    {
        get => _layers.CapacityBytes;
        set => _layers.CapacityBytes = value;
    }

    /// <summary>
    /// Sets the function that makes the layer textures; tests make it fail as a device without memory does.
    /// </summary>
    internal LayerPool.TextureMaker MakeLayerTexture
    {
        set => _layers.MakeTexture = value;
    }

    /// <summary>
    /// Gets the width of the back buffer, in physical pixels.
    /// </summary>
    public int Width { get; private set; }

    /// <summary>
    /// Gets the height of the back buffer, in physical pixels.
    /// </summary>
    public int Height { get; private set; }

    /// <summary>
    /// Gets the swap chain's frame latency waitable object. It is signaled when the swap chain can take the next frame; the
    /// platform waits on it before it renders. The renderer owns and closes it.
    /// </summary>
    public nint FrameLatencyWaitableObject => _frameLatencyWaitable;

    /// <summary>
    /// Gets or sets what runs when a native view moved the window to another swap chain (design §5.0.6): the host gives its frame clock
    /// the new <see cref="FrameLatencyWaitableObject"/>, as the one before is closed when this returns.
    /// </summary>
    internal Action? SwapChainReplaced { get; set; }

    /// <summary>
    /// Gets the refresh rate, in Hz, of the monitor the window was on when the swap chain was made; 60 when it could not be read
    /// or there is no window. The frame clock uses it until it derives the period from the swap chain's statistics.
    /// </summary>
    public double RefreshRate { get; private set; } = 60;

    /// <summary>
    /// Gets the swap chain's background color as the swap chain reports it, or <see langword="null"/> without a swap chain (an
    /// offscreen renderer), for the tests.
    /// </summary>
    internal Color? SwapChainBackground
    {
        get
        {
            if (_swapChain is null)
            {
                return null;
            }

            DXGI_RGBA color;
            HResults.ThrowIfFailed(_swapChain->GetBackgroundColor(&color), "IDXGISwapChain1::GetBackgroundColor");
            return new Color(ToByte(color.r), ToByte(color.g), ToByte(color.b), ToByte(color.a));
        }
    }

    /// <summary>Gets the scaling the swap chain was made with, for the tests; <see langword="null"/> without a swap chain.</summary>
    internal DXGI_SCALING? SwapChainScaling
    {
        get
        {
            if (_swapChain is null)
            {
                return null;
            }

            DXGI_SWAP_CHAIN_DESC1 description;
            HResults.ThrowIfFailed(_swapChain->GetDesc1(&description), "IDXGISwapChain1::GetDesc1");
            return description.Scaling;
        }
    }

    /// <summary>
    /// Gets the swap chain, for the tests of the resize order.
    /// </summary>
    internal IDXGISwapChain2* SwapChain => _swapChain;

    /// <summary>
    /// Gets the render target view, for the tests of the resize; null after a resize that failed.
    /// </summary>
    internal ID3D11RenderTargetView* RenderTargetView => _renderTarget;

    /// <summary>
    /// Gets the instance buffer, for the test of a grow that fails (Issue #1157): a test holds references to it and counts the
    /// renderer's releases.
    /// </summary>
    internal nint InstanceBuffer => (nint)_instances;

    /// <summary>
    /// Gets a value indicating whether frames are measured (see <see cref="StartMeasuringFrames"/>).
    /// </summary>
    internal bool MeasuresFrames => _gpuTimer is not null;

    /// <summary>
    /// Gets the number of frames the GPU timer did not measure because it was still waiting for older ones.
    /// </summary>
    internal int GpuFramesSkipped => _gpuTimer?.Skipped ?? 0;

    /// <summary>
    /// Gets the number of finished frames with no GPU time because the GPU's clock changed in them.
    /// </summary>
    internal int GpuClockChanges => _gpuTimer?.ClockChanges ?? 0;

    /// <summary>
    /// Gets the number of slices of the grayscale atlas texture array, for the tests of the atlas upload; 0 before the first glyph.
    /// </summary>
    internal int AtlasSlices => _grayAtlas?.Slices ?? 0;

    /// <summary>
    /// Gets the number of slices of the ClearType atlas texture array; 0 before the first ClearType glyph.
    /// </summary>
    internal int ClearTypeAtlasSlices => _rgbAtlas?.Slices ?? 0;

    /// <summary>
    /// Gets the number of slices of the color atlas texture array; 0 before the first color glyph.
    /// </summary>
    internal int ColorAtlasSlices => _colorAtlas?.Slices ?? 0;

    /// <summary>
    /// Gets the number of whole pages uploaded so far, of both kinds, for the tests of the atlas upload.
    /// </summary>
    internal int AtlasPageUploads => (_grayAtlas?.PageUploads ?? 0) + (_rgbAtlas?.PageUploads ?? 0) + (_colorAtlas?.PageUploads ?? 0);

    /// <summary>
    /// Gets the number of dirty regions uploaded so far, of both kinds, for the tests of the atlas upload.
    /// </summary>
    internal int AtlasRegionUploads => (_grayAtlas?.RegionUploads ?? 0) + (_rgbAtlas?.RegionUploads ?? 0) + (_colorAtlas?.RegionUploads ?? 0);

    /// <summary>
    /// Gets the number of textures the device holds of the images drawn last, which its renderers share (row IM1).
    /// </summary>
    internal int ImageTextureCount => _imageTextures?.Count ?? 0;

    /// <summary>
    /// Gets the number of images' textures the renderer made: an image that is given new pixels keeps its texture (design §5.0.4,
    /// "Textures").
    /// </summary>
    internal int ImageTexturesMade { get; private set; }

    /// <summary>
    /// Gets the number of images uploaded since the renderer was made (row IM1).
    /// </summary>
    internal int ImageUploads { get; private set; }

    /// <summary>
    /// Gets the number of times a display list was drawn into an image since the renderer was made.
    /// </summary>
    internal int ImageCaptures { get; private set; }

    /// <summary>
    /// Gets the number of frames that ended with a Flush since the renderer was made, as they let go of textures that
    /// <see cref="CaptureInto"/> made.
    /// </summary>
    internal int PictureFlushes { get; private set; }

    /// <summary>
    /// Gets or sets the most bytes each GPU buffer that grows with a frame may hold: the instances, the state stream, and the rows of
    /// the states, the shapes, and the brushes. 256 MB, as GPUI's; the tests set a lower one (design §5.0.2, "インスタンスのバッファの上限").
    /// </summary>
    internal long BufferLimit { get; set; } = MaxBufferBytes;

    /// <summary>
    /// Gets the number of draws and captures that were dropped because a buffer could not hold them.
    /// </summary>
    internal int DroppedFrames { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the last <see cref="Draw(ReadOnlySpan{DisplayList}, Color, GlyphAtlas?, TextureCache?)"/>
    /// drew nothing because a buffer could not hold the frame: <see cref="Present"/> then shows nothing new.
    /// </summary>
    internal bool DroppedLastDraw => _dropped;

    /// <summary>
    /// Gets a value indicating whether the last <see cref="CaptureInto"/> drew nothing because a buffer could not hold the list: the
    /// image keeps the picture it showed.
    /// </summary>
    internal bool DroppedLastCapture => _droppedCapture;

    /// <summary>
    /// Creates a renderer for the client area of <paramref name="window"/>.
    /// </summary>
    /// <param name="window">The window handle (<c>HWND</c>).</param>
    /// <param name="width">The client width, in physical pixels.</param>
    /// <param name="height">The client height, in physical pixels.</param>
    /// <param name="useWarp"><see langword="true"/> to use the WARP software rasterizer even when a GPU is present.</param>
    /// <returns>The renderer.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="InvalidOperationException">Direct3D could not create the device, the swap chain, or the shaders.</exception>
    [UiThreadOnly]
    public static D3D11Renderer Create(nint window, int width, int height, bool useWarp = false) =>
        Create(window, width, height, useWarp, featureLevel10: false, composed: false);

    /// <summary>
    /// Creates a renderer for the client area of <paramref name="window"/>, with a composition swap chain when
    /// <paramref name="composed"/> is set (design §6.0.2, "Mica の描き方"): the window must have been created with
    /// <c>WS_EX_NOREDIRECTIONBITMAP</c>. When DirectComposition cannot make it, the renderer has the opaque swap chain;
    /// <see cref="IsComposed"/> tells which.
    /// </summary>
    /// <param name="window">The window handle (<c>HWND</c>).</param>
    /// <param name="width">The client width, in physical pixels.</param>
    /// <param name="height">The client height, in physical pixels.</param>
    /// <param name="useWarp"><see langword="true"/> to use the WARP software rasterizer even when a GPU is present.</param>
    /// <param name="composed"><see langword="true"/> for a composition swap chain with premultiplied alpha.</param>
    /// <returns>The renderer.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="InvalidOperationException">Direct3D could not create the device, the swap chain, or the shaders.</exception>
    [UiThreadOnly]
    public static D3D11Renderer Create(nint window, int width, int height, bool useWarp, bool composed) =>
        Create(window, width, height, useWarp, featureLevel10: false, composed);

    /// <summary>
    /// Creates a renderer that draws into a texture in place of a window's swap chain (design §12.3, row P02a2): a headless app's, on
    /// WARP, or a benchmark's, on the hardware. <see cref="Present"/> does nothing, <see cref="FrameLatencyWaitableObject"/> is 0, and <see cref="CaptureFrame"/>
    /// reads the frame back.
    /// </summary>
    /// <param name="width">The width, in physical pixels.</param>
    /// <param name="height">The height, in physical pixels.</param>
    /// <param name="useWarp">Whether the device is WARP, not the hardware's.</param>
    /// <returns>The renderer.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or Direct3D could not create the device,
    /// the texture, or the shaders.</exception>
    internal static D3D11Renderer CreateOffscreen(int width, int height, bool useWarp = true) =>
        CreateOffscreen(width, height, useWarp, adapter: null);

    /// <summary>
    /// As <see cref="CreateOffscreen(int, int, bool)"/>, on one of several GPUs: a benchmark's.
    /// </summary>
    /// <param name="width">The width, in physical pixels.</param>
    /// <param name="height">The height, in physical pixels.</param>
    /// <param name="useWarp">Whether the device is WARP, not the hardware's.</param>
    /// <param name="adapter">The GPU, or null for the system's choice.</param>
    /// <returns>The renderer.</returns>
    internal static D3D11Renderer CreateOffscreen(int width, int height, bool useWarp, IDXGIAdapter* adapter)
    {
        UiThread.VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        D3D11DeviceResources resources = D3D11DeviceResources.CreateOn(
            useWarp ? D3D_DRIVER_TYPE_WARP : D3D_DRIVER_TYPE_HARDWARE,
            featureLevel10: false,
            adapter
        );
        try
        {
            return new D3D11Renderer(resources, HWND.NULL, width, height) { _owned = resources };
        }
        catch
        {
            resources.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Creates a renderer, on a device of feature level 10.0 when <paramref name="featureLevel10"/> is set: the lowest level the
    /// renderer supports, for the tests that its shaders and blend states work there.
    /// </summary>
    /// <param name="window">The window handle (<c>HWND</c>).</param>
    /// <param name="width">The client width, in physical pixels.</param>
    /// <param name="height">The client height, in physical pixels.</param>
    /// <param name="useWarp"><see langword="true"/> to use the WARP software rasterizer even when a GPU is present.</param>
    /// <param name="featureLevel10"><see langword="true"/> to ask for feature level 10.0 only.</param>
    /// <param name="composed"><see langword="true"/> for a composition swap chain with premultiplied alpha.</param>
    /// <returns>The renderer.</returns>
    internal static D3D11Renderer Create(nint window, int width, int height, bool useWarp, bool featureLevel10, bool composed)
    {
        D3D11Renderer renderer = CreateFirst(window, width, height, useWarp, featureLevel10, composed, out D3D11DeviceResources resources);
        renderer._owned = resources;
        return renderer;
    }

    /// <summary>
    /// Creates a renderer on a device whose resources it borrows: a window after the first one of a process, which makes no
    /// shader (design §6.0.1, "デバイスの共有の物").
    /// </summary>
    /// <param name="shared">The device's resources; the caller disposes them after the renderer.</param>
    /// <param name="window">The window handle (<c>HWND</c>).</param>
    /// <param name="width">The client width, in physical pixels.</param>
    /// <param name="height">The client height, in physical pixels.</param>
    /// <param name="composed"><see langword="true"/> for a composition swap chain with premultiplied alpha.</param>
    /// <returns>The renderer.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or Direct3D could not create the swap
    /// chain or a buffer on the device: other windows draw on it, so this one does not change to WARP alone.</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    internal static D3D11Renderer Create(D3D11DeviceResources shared, nint window, int width, int height, bool composed)
    {
        UiThread.VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        return new D3D11Renderer(shared, (HWND)window, width, height, composed);
    }

    /// <summary>
    /// Creates a renderer and the device it draws on, on WARP when the hardware's device or anything of the renderer on it cannot
    /// be made. The caller owns the device's resources, and lends them to the renderers of the windows after it.
    /// </summary>
    /// <param name="window">The window handle (<c>HWND</c>).</param>
    /// <param name="width">The client width, in physical pixels.</param>
    /// <param name="height">The client height, in physical pixels.</param>
    /// <param name="useWarp"><see langword="true"/> to use the WARP software rasterizer even when a GPU is present.</param>
    /// <param name="featureLevel10"><see langword="true"/> to ask for feature level 10.0 only.</param>
    /// <param name="composed"><see langword="true"/> for a composition swap chain with premultiplied alpha.</param>
    /// <param name="resources">The device's resources, which the caller disposes after the last renderer that borrows them.</param>
    /// <param name="hardware">Makes the hardware's device, or gives <see langword="null"/> when there is none; <see langword="null"/>
    /// for <see cref="D3D11DeviceResources.TryCreateHardware"/>. A test seam, for the fall-back to WARP on a machine with no GPU.</param>
    /// <returns>The renderer.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or Direct3D could not create the device,
    /// the swap chain, or the shaders, also on WARP.</exception>
    internal static D3D11Renderer CreateFirst(
        nint window,
        int width,
        int height,
        bool useWarp,
        bool featureLevel10,
        bool composed,
        out D3D11DeviceResources resources,
        Func<bool, D3D11DeviceResources?>? hardware = null
    )
    {
        UiThread.VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        // A hardware device first; WARP when there is none (a VM, a remote session), when asked, or when the rest of the renderer
        // (the swap chain, a shader, a state) cannot be made on the hardware's device (design §5.0.2, "作る時の WARP への切り替え").
        // What was made is released first, the hardware's device and the window's swap chain included.
        if (!useWarp)
        {
            D3D11DeviceResources? made = null;
            try
            {
                made = hardware is null ? D3D11DeviceResources.TryCreateHardware(featureLevel10) : hardware(featureLevel10);
                if (made is not null)
                {
                    var renderer = new D3D11Renderer(made, (HWND)window, width, height, composed);
                    resources = made;
                    return renderer;
                }
            }
            catch (Exception e) when (e is InvalidOperationException or GpuDeviceLostException)
            {
                // WARP is tried below.
                made?.Dispose();
            }
        }

        D3D11DeviceResources warp = D3D11DeviceResources.CreateOn(D3D_DRIVER_TYPE_WARP, featureLevel10);
        try
        {
            var renderer = new D3D11Renderer(warp, (HWND)window, width, height, composed);
            resources = warp;
            return renderer;
        }
        catch
        {
            warp.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Makes the renderer's objects again on a device made after a loss (design §5.0.2, "作り直す形", step 2): it borrows the new
    /// resources, then makes its swap chain or texture at its last size, its views, its constants, and its buffers. The atlas's
    /// textures and the images' are made by the next draw. A failure part way releases what was made and leaves the renderer lost.
    /// </summary>
    /// <param name="shared">The new device's resources.</param>
    /// <exception cref="InvalidOperationException">Direct3D could not make an object.</exception>
    /// <exception cref="GpuDeviceLostException">The new device was lost.</exception>
    internal void Rebuild(D3D11DeviceResources shared)
    {
        try
        {
            Build(shared);
            _lost = false;
        }
        catch
        {
            ReleaseDevice();
            throw;
        }
    }

    /// <summary>
    /// Lets go of everything of the lost device (design §5.0.2, "作り直す形", step 1): the targets are unbound, the context's state is
    /// cleared and flushed, so that the window can take a new swap chain, and every object the renderer made is released, in the
    /// order of <see cref="Dispose"/>. The renderer then holds nothing of the device until <see cref="Rebuild"/>. The host takes the
    /// frame clock off the waitable object before, as that is closed here. A second call does nothing more.
    /// </summary>
    internal void ReleaseDevice()
    {
        if (_context is not null)
        {
            _context->OMSetRenderTargets(0, null, null);
            _context->ClearState();
            _context->Flush();
        }

        ReleaseOwn();
        _resources = null;
        _presentedMarked = false;
        _device = null;
        _context = null;
        _vertexShader = null;
        _inputLayout = null;
        _statedVertexShader = null;
        _statedInputLayout = null;
        _stretchedVertexShader = null;
        _pixelShaders = null;
        _trilinear = null;
        _bordered = null;
        _blend = null;
        _clearTypeBlend = null;
        _cutBlend = null;
        _keepBlend = null;
        _grayAtlas = null;
        _rgbAtlas = null;
        _colorAtlas = null;
        _lost = true;
    }

    // Borrowed: the renderer keeps its own copies of the pointers, so a draw reads them as it reads its other fields.
    private void Borrow(D3D11DeviceResources shared)
    {
        _resources = shared;
        _device = shared.Device;
        _context = shared.Context;
        _vertexShader = shared.VertexShader;
        _inputLayout = shared.InputLayout;
        _statedVertexShader = shared.StatedVertexShader;
        _statedInputLayout = shared.StatedInputLayout;
        _stretchedVertexShader = shared.StretchedVertexShader;
        _pixelShaders = shared.PixelShaders;
        _trilinear = shared.Trilinear;
        _bordered = shared.Bordered;
        _blend = shared.Blend;
        _clearTypeBlend = shared.ClearTypeBlend;
        _cutBlend = shared.CutBlend;
        _keepBlend = shared.KeepBlend;
        _grayAtlas = shared.GrayAtlas;
        _rgbAtlas = shared.RgbAtlas;
        _colorAtlas = shared.ColorAtlas;
        IsWarp = shared.IsWarp;
        FeatureLevel = shared.FeatureLevel;
    }

    // The renderer's own objects on the device it borrows, at its size.
    private void Build(D3D11DeviceResources shared)
    {
        Borrow(shared);
        ID3D11Device* device = _device;
        IsComposed = false;
        _refusesViews = false;
        _refusesPictures = false;
        if (_window == HWND.NULL)
        {
            _offscreen = CreateOffscreenTexture(device, Width, Height);
        }
        else
        {
            // A Mica window that cannot have a composition swap chain gets the opaque one, and the host draws the theme's color
            // (design §6.0.2, "寿命"), also when it is made again after a loss (design §5.0.2).
            // A window that moved for a native view stays moved (§5.0.6).
            if (_composedAsked || _moved)
            {
                _swapChain = TryCompose(device, _moved ? DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_IGNORE : DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_PREMULTIPLIED);
            }

            if (_swapChain is null)
            {
                _moved = false;
                _swapChain = CreateSwapChain(device, _window, Width, Height);
            }
            else
            {
                IsComposed = !_moved;
            }

            TakeSwapChainClock();
            RefreshRate = ReadRefreshRate(_window);
        }

        CreateRenderTarget();
        _targetConstants = CreateBuffer(device, 48, D3D11_BIND_FLAG.D3D11_BIND_CONSTANT_BUFFER);
        WriteTargetConstants();
        GrowInstances(256);
        _shapeRows = RowBuffer.Create(device, 64);
        _brushRows = RowBuffer.Create(device, 64);
        _stateRows = RowBuffer.Create(device, StateRows * 8);
        if (_measureFrames)
        {
            _gpuTimer = new GpuFrameTimer(device, _context);
        }

        // The test hook fails here, after every object was made, so that a test sees all of them released, the window's swap
        // chain or composition included (design §5.0.2, "確かめ方").
        RendererCreationFaults.ThrowIfAsked(IsWarp);
    }

    // Releases every object the renderer made on the device, and closes the waitable object; null-safe, so that it works after a
    // constructor that failed part way, a failed resize, and a second time.
    private void ReleaseOwn()
    {
        _gpuTimer?.Dispose();
        _gpuTimer = null;
        _measuring = false;
        _surfaces?.Dispose();
        _surfaces = null;
        LeaveImageTextures();

        ComReference.Release((IUnknown*)_instances);
        _instances = null;
        ComReference.Release((IUnknown*)_stateStream);
        _stateStream = null;
        _instanceCapacity = 0;
        _shapeRows.Dispose();
        _stateRows.Dispose();
        _brushRows.Dispose();
        _pathEdges.Dispose();
        _painted.Dispose();
        ComReference.Release((IUnknown*)_targetConstants);
        _targetConstants = null;
        _layers.Dispose();
        ComReference.Release((IUnknown*)_renderTarget);
        _renderTarget = null;
        if (_frameLatencyWaitable != HANDLE.NULL)
        {
            _ = CloseHandle(_frameLatencyWaitable);
            _frameLatencyWaitable = HANDLE.NULL;
        }

        // The window's DirectComposition tree lets the swap chain go and stays, with its native views, for the renderer made again
        // on the next device (design §5.0.6); Dispose releases it.
        ReleaseReplaced();
        _composition?.ReleaseSwapChains();
        ComReference.Release((IUnknown*)_swapChain);
        _swapChain = null;
        ComReference.Release((IUnknown*)_offscreen);
        _offscreen = null;
        _background = null;
    }

    /// <summary>
    /// Creates a renderer while the device is lost: it holds nothing of a device, and the shared device makes its objects with the
    /// other renderers' (design §5.0.2).
    /// </summary>
    /// <param name="window">The window handle (<c>HWND</c>); 0 offscreen.</param>
    /// <param name="width">The width, in physical pixels.</param>
    /// <param name="height">The height, in physical pixels.</param>
    /// <param name="composed"><see langword="true"/> for a composition swap chain with premultiplied alpha.</param>
    /// <returns>The renderer.</returns>
    internal static D3D11Renderer CreateLost(nint window, int width, int height, bool composed)
    {
        UiThread.VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        return new D3D11Renderer(null, (HWND)window, width, height, composed);
    }

    /// <summary>
    /// Gets or sets the shared device that makes the renderer again after a loss; the shared device sets it when it makes the renderer.
    /// </summary>
    internal D3D11SharedDevice? Shared
    {
        get => _shared;
        set => _shared = value;
    }

    /// <summary>
    /// Gets a value indicating whether the device is lost and the renderer holds nothing of it (design §5.0.2).
    /// </summary>
    internal bool IsLost => _lost;

    /// <summary>
    /// Draws the display list over a cleared back buffer and presents it, synchronized to the display's refresh.
    /// </summary>
    /// <param name="list">The commands of the frame.</param>
    /// <param name="clearColor">The color of the area no command covers.</param>
    /// <param name="atlas">The glyph atlas the glyph runs of <paramref name="list"/> were written from; null when it has none.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="ArgumentException">The list has glyph runs and <paramref name="atlas"/> is null.</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    [UiThreadOnly]
    public void Render(DisplayList list, Color clearColor, GlyphAtlas? atlas = null)
    {
        Draw(list, clearColor, atlas);
        Present();
    }

    /// <summary>
    /// Resizes the back buffers. The render target view is released before <c>ResizeBuffers</c> and created again after, the order
    /// the swap chain requires (design §2.11.1).
    /// </summary>
    /// <param name="width">The new client width, in physical pixels.</param>
    /// <param name="height">The new client height, in physical pixels.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    [UiThreadOnly]
    public void Resize(int width, int height)
    {
        UiThread.VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (width == Width && height == Height && _renderTarget is not null)
        {
            return;
        }

        // A lost renderer keeps the size, which it is made again at (design §5.0.2, "失った後、作り直すまでのレンダラ").
        if (_lost)
        {
            (Width, Height) = (width, height);
            return;
        }

        try
        {
            ResizeBuffers(width, height);
        }
        catch (GpuDeviceLostException lost) when (_shared is not null)
        {
            (Width, Height) = (width, height);
            _shared.DeviceLost(lost);
        }
    }

    private void ResizeBuffers(int width, int height)
    {
        // 1. Every view of a back buffer: unbind it from the context, then release it. ResizeBuffers documents that no view may
        // still be bound; WARP and the hardware tested also accept a bound one (S7), but the contract is the documentation's.
        _context->OMSetRenderTargets(0, null, null);
        ComReference.Release((IUnknown*)_renderTarget);
        _renderTarget = null;

        // 2. ResizeBuffers, keeping the count, the format, and the flags; an offscreen renderer makes its texture again.
        if (_swapChain is null)
        {
            ComReference.Release((IUnknown*)_offscreen);
            _offscreen = null;
            _offscreen = CreateOffscreenTexture(_device, width, height);
        }
        else
        {
            HRESULT result = _swapChain->ResizeBuffers(0, (uint)width, (uint)height, DXGI_FORMAT.DXGI_FORMAT_UNKNOWN, SwapChainFlags);
            HResults.ThrowIfFailed(result, "IDXGISwapChain::ResizeBuffers", RemovedReason(result));
        }

        // 3. The view again, and the constants that depend on the size.
        Width = width;
        Height = height;
        CreateRenderTarget();
        WriteTargetConstants();
    }

    /// <summary>
    /// Releases every COM reference and closes the waitable object. It also works after a failed <see cref="Resize"/> (the
    /// render target view is gone) or a constructor that failed part way.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _shared?.Remove(this);
        if (_context is not null)
        {
            _context->ClearState();
        }

        ReleaseOwn();
        _composition?.Dispose();
        _composition = null;

        // Released, the views, buffers, and swap chains of the flip model are destroyed only when the context next flushes
        // (Microsoft's page of ID3D11DeviceContext::Flush, "Deferred Destruction Issues with Flip Presentation Swap Chains"). The
        // device lives on with the other windows, so the flush is made here; a device of the renderer's own goes next.
        if (_owned is null && _context is not null)
        {
            _context->Flush();
        }

        _owned?.Dispose();
        _resources = null;
        _presentedMarked = false;
        if (_doneEvent != HANDLE.NULL)
        {
            _ = CloseHandle(_doneEvent);
            _doneEvent = HANDLE.NULL;
        }
    }

    /// <inheritdoc/>
    void IRenderTarget.Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) =>
        Draw(lists, clearColor, atlas, images);

    /// <inheritdoc/>
    object? IRenderTarget.TextureDevice => _resources;

    /// <inheritdoc/>
    SurfaceHost? IRenderTarget.SurfaceHost => _lost ? null : SurfaceRelay.For(_device, _shared);

    /// <inheritdoc/>
    bool IRenderTarget.DroppedLastDraw => _dropped;

    /// <inheritdoc/>
    bool IRenderTarget.LayersNativeViews => _window != HWND.NULL && !_refusesViews;

    /// <inheritdoc/>
    bool IRenderTarget.DrewStandIns => _painted.View is not null || _drewEven;

    /// <inheritdoc/>
    bool IRenderTarget.CanReplaceStandIns =>
        _resources is not null && (_painted.View is null || _resources.Paths.IsReady) && (!_drewEven || _resources.Uneven.AreReady);

    /// <inheritdoc/>
    nint IRenderTarget.LastFrameDoneEvent => LastFrameDoneEvent;

    /// <inheritdoc/>
    void IRenderTarget.UseNativeCursor(Action changed)
    {
        _nativeCursorChanged = changed;
        if (_composition is not null)
        {
            _composition.NativeCursorChanged = changed;
        }
    }

    /// <inheritdoc/>
    bool IRenderTarget.DroppedLastCapture => _droppedCapture;

    /// <inheritdoc/>
    void IRenderTarget.CaptureInto(DisplayList list, ImageHandle image, Color clearColor, GlyphAtlas atlas, TextureCache images) =>
        CaptureInto(list, image, clearColor, atlas, images);

    /// <inheritdoc/>
    void IRenderTarget.MeasureGpu(bool measure)
    {
        if (measure)
        {
            StartMeasuringFrames();
        }
        else
        {
            _measureFrames = false;
            _gpuTimer?.Dispose();
            _gpuTimer = null;
        }
    }

    /// <inheritdoc/>
    bool IRenderTarget.TryReadGpu(out int draw, out double milliseconds)
    {
        draw = 0;
        milliseconds = 0;
        return _gpuTimer is not null && _gpuTimer.TryRead(out draw, out milliseconds);
    }

    /// <inheritdoc/>
    Color[]? IRenderTarget.ReadBack(out int width, out int height)
    {
        width = Width;
        height = Height;
        if (_lost)
        {
            return null;
        }

        // A loss found here has the shared device make the renderers again, as one found in a draw does.
        try
        {
            return CaptureFrame();
        }
        catch (GpuDeviceLostException lost) when (_shared is not null)
        {
            _shared.DeviceLost(lost);
            return null;
        }
    }

    /// <summary>
    /// Uploads the atlas's changes, writes the instances of the display list, and records the draw into the back buffer, without
    /// presenting.
    /// </summary>
    /// <param name="list">The commands of the frame.</param>
    /// <param name="clearColor">The color of the area no command covers.</param>
    /// <param name="atlas">
    /// The glyph atlas the glyph runs of <paramref name="list"/> were written from; null when it has none. Its dirty regions are
    /// cleared after the upload, so an atlas is drawn only by renderers that share one device's resources.
    /// </param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="ArgumentException">The list has glyph runs and <paramref name="atlas"/> is null.</exception>
    [UiThreadOnly]
    public void Draw(DisplayList list, Color clearColor, GlyphAtlas? atlas = null)
    {
        ArgumentNullException.ThrowIfNull(list);
        Draw([list], clearColor, atlas);
    }

    /// <summary>
    /// Uploads the atlas's changes once, clears the back buffer, and draws each display list over the ones before it, without
    /// presenting: a window's list and its popups' (design §7.3, "Display lists").
    /// </summary>
    /// <param name="lists">The lists, back to front.</param>
    /// <param name="clearColor">The color of the area no command covers.</param>
    /// <param name="atlas">
    /// The glyph atlas the glyph runs of the lists were written from; null when they have none. Its dirty regions are cleared after
    /// the upload, so an atlas is drawn only by renderers that share one device's resources.
    /// </param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="ArgumentException">A list has glyph runs and <paramref name="atlas"/> is null.</exception>
    [UiThreadOnly]
    public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas? atlas = null) => Draw(lists, clearColor, atlas, null);

    /// <summary>
    /// Uploads the atlas's changes and the queued images once, lets the released images' textures go, clears the back buffer, and
    /// draws each display list over the ones before it, without presenting.
    /// </summary>
    /// <param name="lists">The lists, back to front.</param>
    /// <param name="clearColor">The color of the area no command covers.</param>
    /// <param name="atlas">The glyph atlas the glyph runs of the lists were written from; null when they have none.</param>
    /// <param name="images">
    /// The app's images, which the lists' images point into; null when they have none. Its queues are emptied after the
    /// uploads, whose textures every renderer on the device draws: a cache is drawn by the renderers of one device only.
    /// </param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="ArgumentException">
    /// A list has glyph runs and <paramref name="atlas"/> is null, or images and <paramref name="images"/> is null.
    /// </exception>
    /// <exception cref="GpuDeviceLostException">The device was lost while an image's texture was made.</exception>
    internal void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas? atlas, TextureCache? images)
    {
        UiThread.VerifyAccess();

        // While the device is lost, a frame is dropped (design §5.0.2, "失った後、作り直すまでのレンダラ").
        if (_lost)
        {
            _measuredDraws++;
            return;
        }

        // A loss found in the frame drops it, and the shared device makes the renderers again (design §5.0.2, "見つけ方").
        try
        {
            DrawLists(lists, clearColor, atlas, images);
            if (!_dropped && _swapChain is not null && _resources is not null && _resources.CanMarkDone)
            {
                _drawnValue = _resources.Signal();
            }
        }
        catch (GpuDeviceLostException lost) when (_shared is not null)
        {
            _shared.DeviceLost(lost);
        }

        _measuredDraws++;
    }

    private void DrawLists(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas? atlas, TextureCache? images)
    {
        if (_renderTarget is null)
        {
            ThrowNoRenderTarget();
        }

        bool views = false;
        foreach (DisplayList list in lists)
        {
            ArgumentNullException.ThrowIfNull(list, nameof(lists));
            views |= list.NativeViews.Length > 0;
            if (atlas is null && list.GlyphCount + list.StretchedGlyphCount > 0)
            {
                throw new ArgumentException("The display list has glyph runs; pass the glyph atlas they were written from.", nameof(atlas));
            }

            if (images is null && list.Images.Length > 0)
            {
                throw new ArgumentException("The display list has images; pass the texture cache they are in.", nameof(images));
            }
        }

        if (views && _composition is null && !_refusesViews)
        {
            MoveToComposition();
        }

        _composition?.BeginFrame();

        _dropped = false;
        _drewEven = false;
        if (_painted.View is not null)
        {
            FreePainted();
        }

        foreach (DisplayList list in lists)
        {
            if (list.Paths.Length > 0)
            {
                PreparePaths(list, atlas);
            }
        }

        BeginGpuWork(atlas, images);
        try
        {
            foreach (DisplayList list in lists)
            {
                Reserve(list);
            }
        }
        catch (FrameTooLargeException exception)
        {
            // Nothing is cleared or presented, so the window keeps its last picture; the next frame draws all the lists again.
            _dropped = true;
            _gpuTimer?.End();
            _measuring = false;
            Drop(exception, this, ref _dropReported);
            return;
        }

        Fit(this, ref _dropReported);
        _root = _renderTarget;
        _rootSize = new Vector4(0, 0, Width, Height);
        StartRoot(clearColor);
        SetBackground(clearColor);
        int drawCalls = 0;
        int pictures = 0;
        bool over = false;
        _cutsHoles = views && _composition is not null;
        foreach (DisplayList list in lists)
        {
            if (over && StartPicture(pictures, list))
            {
                pictures++;
            }

            drawCalls += DrawList(list);
            over |= views && list.NativeViews.Length > 0;
        }

        _cutsHoles = false;
        if (pictures > 0)
        {
            StartWindow();
            _composition!.UpdatePictures(_context, pictures);
        }

        LastDrawCount = drawCalls;
        _pathImages?.EndFrame();
        _surfaces?.LetUndrawnGo();
        _gpuTimer?.End();
        _measuring = false;
        if (views || _composition is { HasViews: true })
        {
            PlaceViews(lists, pictures);
        }

        if (_imageTextures is { PicturesReleased: true })
        {
            // The driver keeps the memory of released textures: over 60 openings and closings of a tab overview of 20 tabs it grew to
            // 145 to 525 MB, and with one Flush after each release it stayed at one opening's pictures, 25 to 75 MB (question 9 of the
            // overview, https://github.com/YUKIKEDA/XylemUI/pull/1557#issuecomment-7947158083; docs/benchmarks/b5-tab-overview.md).
            _imageTextures.PicturesReleased = false;
            _context->Flush();
            PictureFlushes++;
        }
    }

    /// <summary>
    /// Draws a display list into the texture of an image that <see cref="TextureCache.Reserve"/> took, made at its first capture with
    /// one level (design §13.1, "タブの一覧": a picture has no mipmaps). The next <see cref="Draw(ReadOnlySpan{DisplayList}, Color, GlyphAtlas?, TextureCache?)"/>
    /// ends the frame's GPU time, which covers the captures before it.
    /// </summary>
    /// <param name="list">The list, at the picture's scale.</param>
    /// <param name="image">The image drawn into.</param>
    /// <param name="clearColor">The color the image is cleared to first.</param>
    /// <param name="atlas">The glyph atlas the list's glyph runs were written from.</param>
    /// <param name="images">The app's images.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost while a texture was made.</exception>
    internal void CaptureInto(DisplayList list, ImageHandle image, Color clearColor, GlyphAtlas atlas, TextureCache images)
    {
        UiThread.VerifyAccess();
        if (_lost)
        {
            return;
        }

        try
        {
            CaptureList(list, image, clearColor, atlas, images);
        }
        catch (GpuDeviceLostException lost) when (_shared is not null)
        {
            _shared.DeviceLost(lost);
        }
    }

    private void CaptureList(DisplayList list, ImageHandle image, Color clearColor, GlyphAtlas atlas, TextureCache images)
    {
        images.GetSize(image, out int width, out int height);
        if (list.Paths.Length > 0)
        {
            PreparePaths(list, atlas);
        }

        BeginGpuWork(atlas, images);
        _droppedCapture = false;
        try
        {
            Reserve(list);
        }
        catch (FrameTooLargeException exception)
        {
            // The image is not cleared: it keeps the picture it showed, and the frame's draw goes on.
            _droppedCapture = true;
            Drop(exception, _captureReports, ref _captureDropReported);
            return;
        }

        Fit(_captureReports, ref _captureDropReported);
        ref ImageTexture texture = ref _images[image.Index];
        if (texture.View is null || texture.Generation != image.Generation)
        {
            _imageTextures!.Release(ref texture);
            texture = CreatePictureTexture(width, height);
            texture.Generation = image.Generation;
            _imageTextures.Count++;
            ImageTexturesMade++;
        }

        _root = texture.Target;
        _rootSize = new Vector4(0, 0, width, height);
        WriteTargetConstants(_rootSize);
        StartRoot(clearColor);
        _capturing = true;
        try
        {
            _ = DrawList(list);
        }
        finally
        {
            _capturing = false;
        }

        // The constants are the back buffer's between frames, and the texture is not left as the target: the frame's list reads it.
        WriteTargetConstants();
        _context->OMSetRenderTargets(0, null, null);
        ImageCaptures++;
    }

    // A draw or a capture that a buffer could not hold: it is reported once until one fits, so that a scene over the limit does not
    // report each frame (design §5.0.2, "インスタンスのバッファの上限").
    private void Drop(FrameTooLargeException exception, object place, ref bool reported)
    {
        DroppedFrames++;
        reported = true;
        ErrorReporting.Report(exception, ExceptionSource.Window, owner: null, target: place);
    }

    // A draw or a capture that every buffer held: its next drop is reported again.
    private static void Fit(object place, ref bool reported)
    {
        if (reported)
        {
            reported = false;
            ErrorReporting.Succeeded(ExceptionSource.Window, place);
        }
    }

    // Before the frame's first GPU work, a capture's or the draw's, the GPU time starts: it covers all of the frame's GPU work that
    // the renderer records: the atlas upload, the instance upload, the clear, and the draw (design §11.3, GPU execution time). Then
    // the atlas's changes and the queued images are uploaded.
    private void BeginGpuWork(GlyphAtlas? atlas, TextureCache? images)
    {
        if (!_measuring)
        {
            _measuring = true;
            _gpuTimer?.Begin(_measuredDraws);

            // Once a frame, for all of its lists and captures: a list of its own frame let the pool release the textures the lists
            // before it had used, to make them again in the next frame (Issue #1189).
            _layers.BeginFrame();
        }

        PathCellBuilder.Shared.BeginFrame();
        if (atlas is not null)
        {
            _grayAtlas!.Upload(_device, _context, atlas);
            _rgbAtlas!.Upload(_device, _context, atlas);
            _colorAtlas!.Upload(_device, _context, atlas);
            atlas.ClearDirtyRegions();
        }

        if (images is not null)
        {
            UpdateImages(images);
        }
    }

    // Makes the root of the lists that follow, the back buffer or an image, the target, and clears it. The constants are its own
    // already: writing them in each frame would be work for nothing.
    private void StartRoot(Color clearColor)
    {
        BindRoot();
        float* clear = stackalloc float[4] { clearColor.R / 255f, clearColor.G / 255f, clearColor.B / 255f, clearColor.A / 255f };
        _context->ClearRenderTargetView(_root, clear);
    }

    private void BindRoot()
    {
        ID3D11RenderTargetView* target = _root;
        _context->OMSetRenderTargets(1, &target, null);
        var viewport = new D3D11_VIEWPORT
        {
            Width = _rootSize.Z,
            Height = _rootSize.W,
            MaxDepth = 1,
        };
        _context->RSSetViewports(1, &viewport);
    }

    // One list over the back buffer, with the apps' pictures it draws taken from the thread that copies them for as long as its
    // draws are recorded (design §5.0.5). Returns the number of draw calls.
    private int DrawList(DisplayList list)
    {
        if (list.Surfaces.Length == 0)
        {
            return DrawCommands(list);
        }

        _surfaces ??= new SurfaceViews(_device);
        try
        {
            _surfaces.Take(list.Surfaces);
            return DrawCommands(list);
        }
        finally
        {
            _surfaces.GiveBack();
        }
    }

    // One list: its instances written, and its draws recorded.
    private int DrawCommands(DisplayList list)
    {
        // The buffers were grown for the list before the target was cleared (Reserve).
        int bound = InstancesOf(list);
        int cells = PathCellsOf(list, out int edgeCount);
        bool paths = cells > 0;
        if (paths)
        {
            bound += cells;
            WritePathEdges(list, edgeCount);
        }

        int draws = bound > 0 ? WriteInstances(list, bound) : 0;
        int drawCalls = 0;
        foreach (DrawRange range in _draws.AsSpan(0, draws))
        {
            drawCalls += range.Op == DrawOp.Draw && range.Count > 0 ? 1 : 0;
        }

        if (draws == 0)
        {
            return 0;
        }

        uint stride = (uint)sizeof(QuadInstance);
        uint offset = 0;
        ID3D11Buffer* instances = _instances;
        ID3D11Buffer* constants = _targetConstants;
        _context->IASetInputLayout(_inputLayout);
        _context->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY.D3D_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
        _context->RSSetState(_resources!.BothSides);
        _context->IASetVertexBuffers(0, 1, &instances, &stride, &offset);
        _context->VSSetShader(_vertexShader, null, 0);
        _context->VSSetConstantBuffers(0, 1, &constants);
        _context->PSSetConstantBuffers(0, 1, &constants);
        ID3D11ShaderResourceView** atlasViews = stackalloc ID3D11ShaderResourceView*[5]
        {
            _grayAtlas!.View,
            _rgbAtlas!.View,
            _colorAtlas!.View,
            _shapeRows.View,
            _brushRows.View,
        };
        _context->PSSetShaderResources(0, 5, atlasViews);
        bool images = list.Images.Length > 0;
        if (images)
        {
            ID3D11SamplerState* sampler = _trilinear;
            _context->PSSetSamplers(0, 1, &sampler);
        }

        if (paths)
        {
            // The vertex shader of paths places the cells by their path's rows.
            ID3D11ShaderResourceView* rows = _shapeRows.View;
            ID3D11ShaderResourceView* edges = _pathEdges.View;
            _context->VSSetShaderResources(3, 1, &rows);
            _context->PSSetShaderResources(EdgesRegister, 1, &edges);
        }

        if (list.PathShadows.Length > 0)
        {
            ID3D11SamplerState* sampler = _bordered;
            _context->PSSetSamplers(1, 1, &sampler);
        }

        if (list.StateCount > 0)
        {
            // The states, for both stages, and the state stream beside the instances (row R4d).
            ID3D11ShaderResourceView* states = _stateRows.View;
            ID3D11Buffer* stream = _stateStream;
            uint streamStride = (uint)sizeof(StateRef);
            _context->VSSetShaderResources(6, 1, &states);
            _context->PSSetShaderResources(6, 1, &states);
            _context->IASetVertexBuffers(1, 1, &stream, &streamStride, &offset);
        }

        var vertexBound = VertexKind.Plain;
        int targets = 0;
        float* transparent = stackalloc float[4];
        foreach (DrawRange draw in _draws.AsSpan(0, draws))
        {
            if (draw.Op == DrawOp.BeginLayer)
            {
                if (targets == _targetLayers.Length)
                {
                    Array.Resize(ref _targetLayers, targets * 2);
                    Array.Resize(ref _targetStack, targets * 2);
                }

                _targetStack[targets] = draw.Bounds;
                _targetLayers[targets++] = draw.Layer;
                SetTarget(_layers.Target(draw.Layer), draw.Bounds);
                _context->ClearRenderTargetView(_layers.Target(draw.Layer), transparent);
                continue;
            }

            if (draw.Op == DrawOp.EndLayer)
            {
                targets--;
                bool root = targets == 0;
                SetTarget(root ? _root : _layers.Target(_targetLayers[targets - 1]), root ? _rootSize : _targetStack[targets - 1]);
                continue;
            }

            if (draw.Count == 0)
            {
                continue;
            }

            if (VertexOf(draw) != vertexBound)
            {
                vertexBound = VertexOf(draw);
                BindVertex(vertexBound);
            }

            ID3D11PixelShader* shader = _pixelShaders![ShaderOf(draw.Pixel, draw.Space)];
            bool clearType = draw.Pixel is PixelKind.ClearType or PixelKind.ClearTypeText;
            _context->PSSetShader(shader, null, 0);
            _context->OMSetBlendState(
                clearType ? _clearTypeBlend
                    : draw.Cut ? _cutBlend
                    : draw.Keep ? _keepBlend
                    : _blend,
                null,
                uint.MaxValue
            );
            if (draw.Pixel is PixelKind.Layer or PixelKind.Blur || (draw.Pixel == PixelKind.Path && draw.Layer >= 0))
            {
                ID3D11ShaderResourceView* layer = _layers.View(draw.Layer);
                _context->PSSetShaderResources(5, 1, &layer);
                _context->DrawInstanced(4, (uint)draw.Count, 0, (uint)draw.Start);
                layer = null;
                _context->PSSetShaderResources(5, 1, &layer);
                continue;
            }

            if (draw.Pixel == PixelKind.Image)
            {
                ID3D11ShaderResourceView* image = draw.Layer >= SurfaceLayer ? _surfaces!.View(draw.Layer - SurfaceLayer) : _images[draw.Layer].View;
                _context->PSSetShaderResources(ImageRegister, 1, &image);
            }

            if (draw.Pixel == PixelKind.Painted && draw.Layer >= 0)
            {
                DrawPainted(list, draw, targets == 0 ? _rootSize : _targetStack[targets - 1]);
                continue;
            }

            _context->DrawInstanced(4, (uint)draw.Count, 0, (uint)draw.Start);
        }

        if (images)
        {
            // The texture is not left bound: the next upload's GenerateMips draws into a texture, and the debug layer warns of a
            // resource bound for reading and writing at once.
            ID3D11ShaderResourceView* none = null;
            _context->PSSetShaderResources(ImageRegister, 1, &none);
        }

        return drawCalls;
    }

    // Makes `target`, whose pixels are those of `bounds` in the frame, the target of the draws that follow (row R4c).
    private void SetTarget(ID3D11RenderTargetView* target, Vector4 bounds)
    {
        _context->OMSetRenderTargets(1, &target, null);
        var viewport = new D3D11_VIEWPORT
        {
            Width = bounds.Z,
            Height = bounds.W,
            MaxDepth = 1,
        };
        _context->RSSetViewports(1, &viewport);
        WriteTargetConstants(bounds);
    }

    /// <summary>
    /// Gets the event the GPU sets when it has finished the frame presented last, for the frame clock to read and to wait on with
    /// the window's messages (design §2.11, "待つ順"); 0 with no mark: an offscreen renderer, a window before its first present or
    /// after a loss, or a device that cannot mark. The renderer closes it.
    /// </summary>
    internal nint LastFrameDoneEvent => _presentedMarked && _resources is not null ? (nint)_doneEvent : 0;

    // After a present: the frame presented is the one the next present waits for (design §2.11, "完了の印"); a window's frame
    // only, on a device that can mark.
    private void MarkPresented()
    {
        if (_resources is null || !_resources.CanMarkDone)
        {
            return;
        }

        if (_doneEvent == HANDLE.NULL)
        {
            _doneEvent = CreateEventW(null, BOOL.TRUE, BOOL.FALSE, null);
            if (_doneEvent == HANDLE.NULL)
            {
                return;
            }
        }

        _resources.SetDoneEvent(_drawnValue, _doneEvent);
        _presentedMarked = true;
    }

    /// <summary>Gets the number of commits of the window's DirectComposition tree, for the tests of when it is committed.</summary>
    internal int CompositionCommits => _composition?.Commits ?? 0;

    /// <summary>
    /// Presents the back buffer, waiting for the display's refresh.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    [UiThreadOnly]
    public void Present() => _ = PresentAndTell();

    /// <inheritdoc/>
    PresentResult IRenderTarget.Present() => PresentAndTell();

    // The present, and what it did (design §2.11, "Present が返す状態"): a loss goes to the shared device as before, and the frame
    // is not counted.
    private PresentResult PresentAndTell()
    {
        UiThread.VerifyAccess();
        try
        {
            return PresentOrDrop();
        }
        finally
        {
            // From here a native view's changed content is committed at once (Issue #2436).
            _composition?.EndFrame();
        }
    }

    private PresentResult PresentOrDrop()
    {
        if (_lost)
        {
            return PresentResult.Lost;
        }

        // An offscreen renderer's frame is in its texture already; nothing shows it. A dropped draw shows nothing new.
        if (_swapChain is null || _dropped)
        {
            return PresentResult.Shown;
        }

        try
        {
            return PresentFrame() == DXGI.DXGI_STATUS_OCCLUDED ? PresentResult.Occluded : PresentResult.Shown;
        }
        catch (GpuDeviceLostException lost) when (_shared is not null)
        {
            _shared.DeviceLost(lost);
            return PresentResult.Lost;
        }
    }

    private HRESULT PresentFrame()
    {
        // The time of the call, only while frames are measured (the frame path makes no call for the measurement otherwise).
        LARGE_INTEGER called = default;
        if (_gpuTimer is not null)
        {
            _ = QueryPerformanceCounter(&called);
        }

        HRESULT result = _swapChain->Present(1, 0);
        HResults.ThrowIfFailed(result, "IDXGISwapChain::Present", RemovedReason(result));
        MarkPresented();
        if (_gpuTimer is not null)
        {
            uint count;
            if (_swapChain->GetLastPresentCount(&count) >= 0)
            {
                _presents[count % (uint)_presents.Length] = (count, called.QuadPart);
            }
        }

        if (_composition is { IsChanged: true })
        {
            ShowComposition();
        }

        return result;
    }

    /// <summary>
    /// Starts measuring frames: the GPU time of each draw (timestamp queries) and the time from each present call to the display
    /// (frame statistics). For the benchmarks (roadmap row M1a); frames are not measured otherwise.
    /// </summary>
    internal void StartMeasuringFrames()
    {
        if (_measureFrames)
        {
            return;
        }

        // Also while the device is lost: the renderer made again makes the timer.
        _measureFrames = true;
        _measuredDraws = 0;
        _presents = new (uint, long)[8];
        if (!_lost)
        {
            _gpuTimer = new GpuFrameTimer(_device, _context);
        }
    }

    /// <summary>
    /// Returns the GPU time of the oldest measured frame that the GPU finished (see <see cref="StartMeasuringFrames"/>).
    /// </summary>
    /// <param name="milliseconds">The time from the frame's first command to its last, on the GPU.</param>
    /// <returns><see langword="false"/> when none is ready, or frames are not measured.</returns>
    internal bool TryReadGpuMilliseconds(out double milliseconds)
    {
        milliseconds = 0;
        return _gpuTimer is not null && _gpuTimer.TryRead(out milliseconds);
    }

    /// <summary>
    /// Reads the last refresh that showed a frame of the swap chain (<c>IDXGISwapChain::GetFrameStatistics</c>), for the frame
    /// clock's late start (design §2.11, "Frames that start late"). It matches the platform's <c>LastRefreshReader</c>.
    /// </summary>
    /// <param name="qpcTime">The performance counter at that refresh (<c>SyncQPCTime</c>).</param>
    /// <param name="refreshCount">The refresh's number (<c>SyncRefreshCount</c>).</param>
    /// <returns><see langword="false"/> with no swap chain, before the first present reached the display, or on an error.</returns>
    public bool TryReadLastRefresh(out long qpcTime, out uint refreshCount)
    {
        qpcTime = 0;
        refreshCount = 0;
        if (_swapChain is null)
        {
            return false;
        }

        DXGI_FRAME_STATISTICS statistics;
        if (_swapChain->GetFrameStatistics(&statistics) < 0 || statistics.SyncQPCTime.QuadPart == 0)
        {
            return false;
        }

        qpcTime = statistics.SyncQPCTime.QuadPart;
        refreshCount = statistics.SyncRefreshCount;
        return true;
    }

    // The current mode's refresh rate of the window's monitor (EnumDisplaySettingsW), or 60.
    private static double ReadRefreshRate(HWND window)
    {
        const uint enumCurrentSettings = unchecked((uint)-1);
        HMONITOR monitor = MonitorFromWindow(window, MONITOR.MONITOR_DEFAULTTONEAREST);
        MONITORINFOEXW info = default;
        info.Base.cbSize = (uint)sizeof(MONITORINFOEXW);
        if (monitor == HMONITOR.NULL || !GetMonitorInfoW(monitor, (MONITORINFO*)&info))
        {
            return 60;
        }

        var mode = new DEVMODEW { dmSize = (ushort)sizeof(DEVMODEW) };
        return EnumDisplaySettingsW((char*)&info.szDevice, enumCurrentSettings, &mode) && mode.dmDisplayFrequency > 1 ? mode.dmDisplayFrequency : 60;
    }

    /// <summary>
    /// Returns, for the last present that reached the display and was not returned before, the time from the present call to
    /// the display's refresh that showed it (frame statistics, <c>SyncQPCTime</c>; see <see cref="StartMeasuringFrames"/>).
    /// </summary>
    /// <param name="milliseconds">The time from the present call to the refresh.</param>
    /// <param name="displayedQpc">The performance counter of that refresh.</param>
    /// <returns><see langword="false"/> when no new present reached the display, frames are not measured, or there is no swap chain.</returns>
    internal bool TryReadPresentLatency(out double milliseconds, out long displayedQpc)
    {
        milliseconds = 0;
        displayedQpc = 0;
        if (_gpuTimer is null || _swapChain is null)
        {
            return false;
        }

        DXGI_FRAME_STATISTICS statistics;
        if (_swapChain->GetFrameStatistics(&statistics) < 0 || statistics.PresentCount == _lastReportedPresent)
        {
            return false;
        }

        (uint count, long qpc) = _presents[statistics.PresentCount % (uint)_presents.Length];
        if (count != statistics.PresentCount)
        {
            return false;
        }

        LARGE_INTEGER frequency;
        _ = QueryPerformanceFrequency(&frequency);
        _lastReportedPresent = count;
        displayedQpc = statistics.SyncQPCTime.QuadPart;
        milliseconds = (displayedQpc - qpc) * 1000.0 / frequency.QuadPart;
        return true;
    }

    /// <summary>
    /// Copies the back buffer to the CPU and returns the color of one pixel. Call it between <see cref="Draw(DisplayList, Color, GlyphAtlas?)"/> and
    /// <see cref="Present"/>: after a flip-model present, the back buffer's content is undefined. It creates a staging texture
    /// and waits for the GPU, so it is for tests and checks, not for every frame.
    /// </summary>
    /// <param name="x">The column, from the left.</param>
    /// <param name="y">The row, from the top.</param>
    /// <returns>The color of the pixel.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The pixel is outside the back buffer.</exception>
    internal Color ReadPixel(int x, int y)
    {
        UiThread.VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);

        // The pixel alone, so that a scene that ends each frame with it does not time a copy of the whole back buffer.
        ID3D11Texture2D* staging = CaptureBackBuffer(new D3D11_BOX(x, y, 0, x + 1, y + 1, 1));
        try
        {
            return ReadCapturedPixel(staging, 0, 0);
        }
        finally
        {
            _ = staging->Release();
        }
    }

    /// <summary>
    /// Records a copy of the back buffer into a new staging texture, without waiting for it; the caller releases it. With
    /// <see cref="ReadCapturedPixel"/> later, a test sees what the draws recorded before the capture produced, even when later
    /// work changed what they read.
    /// </summary>
    /// <param name="part">The part to copy; the whole back buffer when <see langword="null"/>.</param>
    /// <returns>The staging texture, of the part's size.</returns>
    internal ID3D11Texture2D* CaptureBackBuffer(D3D11_BOX? part = null)
    {
        if (_lost)
        {
            throw new InvalidOperationException("The device is lost: the renderer has no frame to read until it is made again.");
        }

        return Capture(BackBuffer(), part);
    }

    // Records a copy of a texture the frame is drawn into, whose reference it releases, into a new staging texture.
    private ID3D11Texture2D* Capture(ID3D11Texture2D* backBuffer, D3D11_BOX? part)
    {
        D3D11_TEXTURE2D_DESC description;
        backBuffer->GetDesc(&description);
        description.Usage = D3D11_USAGE.D3D11_USAGE_STAGING;
        description.BindFlags = 0;
        description.CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ;
        description.MiscFlags = 0;
        D3D11_BOX box = part ?? new D3D11_BOX(0, 0, 0, (int)description.Width, (int)description.Height, 1);
        (description.Width, description.Height) = ((uint)(box.right - box.left), (uint)(box.bottom - box.top));
        try
        {
            ID3D11Texture2D* staging;
            HResults.ThrowIfFailed(_device->CreateTexture2D(&description, null, &staging), "ID3D11Device::CreateTexture2D");
            _context->CopySubresourceRegion((ID3D11Resource*)staging, 0, 0, 0, 0, (ID3D11Resource*)backBuffer, 0, &box);
            return staging;
        }
        finally
        {
            _ = backBuffer->Release();
        }
    }

    /// <summary>
    /// Waits for a capture of <see cref="CaptureBackBuffer"/> and returns the color of one of its pixels.
    /// </summary>
    /// <param name="staging">The capture.</param>
    /// <param name="x">The column, from the left; inside the back buffer.</param>
    /// <param name="y">The row, from the top; inside the back buffer.</param>
    /// <returns>The color of the pixel.</returns>
    internal Color ReadCapturedPixel(ID3D11Texture2D* staging, int x, int y)
    {
        D3D11_MAPPED_SUBRESOURCE mapped;
        HResults.ThrowIfFailed(_context->Map((ID3D11Resource*)staging, 0, D3D11_MAP.D3D11_MAP_READ, 0, &mapped), "ID3D11DeviceContext::Map");
        byte* pixel = (byte*)mapped.pData + (y * mapped.RowPitch) + (x * 4);
        var color = new Color(pixel[2], pixel[1], pixel[0], pixel[3]);
        _context->Unmap((ID3D11Resource*)staging, 0);
        return color;
    }

    /// <summary>
    /// Copies the frame drawn last and waits for it: its colors from the top left, row by row, <see cref="Width"/> a row. For a
    /// headless app's screenshot (design §12.3) and the developer tools'; it allocates the array and waits for the GPU. The popups
    /// drawn over native views are in it, and the native views are not (design §5.0.6).
    /// </summary>
    /// <returns>The colors.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    internal Color[] CaptureFrame()
    {
        UiThread.VerifyAccess();
        Color[] colors = Read(CaptureBackBuffer(), Width, Height);
        for (int i = 0; i < _composition?.Pictures.Count; i++)
        {
            PictureLayer picture = _composition.Pictures[i];
            Vector4 region = picture.Region;
            (int left, int top, int width, int height) = ((int)region.X, (int)region.Y, (int)region.Z, (int)region.W);
            _ = picture.Texture->AddRef();
            Color[] over = Read(Capture(picture.Texture, null), width, height);
            Color around = picture.BackdropPixel is var (x, y) ? over[(y * width) + x] : default;
            for (int at = 0; at < colors.Length; at++)
            {
                (int row, int column) = Math.DivRem(at, Width);
                (row, column) = (row - top, column - left);
                bool inside = column >= 0 && column < width && row >= 0 && row < height;
                colors[at] = Over(inside ? over[(row * width) + column] : around, colors[at]);
            }
        }

        return colors;

        Color[] Read(ID3D11Texture2D* staging, int width, int height)
        {
            try
            {
                return ReadCapturedPixels(staging, width, height);
            }
            finally
            {
                _ = staging->Release();
            }
        }

        // As the compositor blends them: both colors premultiplied.
        static Color Over(Color front, Color back)
        {
            int rest = 255 - front.A;
            return new Color(Blend(front.R, back.R), Blend(front.G, back.G), Blend(front.B, back.B), Blend(front.A, back.A));

            byte Blend(byte front, byte back) => (byte)Math.Min(255, front + (((back * rest) + 127) / 255));
        }
    }

    /// <summary>
    /// Waits for a capture of <see cref="CaptureBackBuffer"/> and returns the colors of its pixels from the top left, row by row, in
    /// one map: for the tests that read a whole frame.
    /// </summary>
    /// <param name="staging">The capture.</param>
    /// <param name="width">The columns to read, from the left; inside the back buffer.</param>
    /// <param name="height">The rows to read, from the top; inside the back buffer.</param>
    /// <returns>The colors, <paramref name="width"/> a row.</returns>
    internal Color[] ReadCapturedPixels(ID3D11Texture2D* staging, int width, int height)
    {
        D3D11_MAPPED_SUBRESOURCE mapped;
        HResults.ThrowIfFailed(_context->Map((ID3D11Resource*)staging, 0, D3D11_MAP.D3D11_MAP_READ, 0, &mapped), "ID3D11DeviceContext::Map");
        var colors = new Color[width * height];
        for (int y = 0; y < height; y++)
        {
            byte* row = (byte*)mapped.pData + (y * mapped.RowPitch);
            for (int x = 0; x < width; x++)
            {
                byte* pixel = row + (x * 4);
                colors[(y * width) + x] = new Color(pixel[2], pixel[1], pixel[0], pixel[3]);
            }
        }

        _context->Unmap((ID3D11Resource*)staging, 0);
        return colors;
    }

    // The opaque window's swap chain shows the area its frame does not cover, while a resize waits for its frame, in its background
    // color: the color behind the tree. It is given only when it changes, and takes effect with the frame's present (design
    // §2.11.1, "画面に出る時期", row RS1). A window that moved to DirectComposition has a layer of that color under its frame. The Mica
    // window's swap chain is cleared transparent and has none.
    private void SetBackground(Color color)
    {
        if (_swapChain is null || IsComposed || _background == color)
        {
            return;
        }

        if (_moved)
        {
            _composition!.SetBacking(_device, _context, color);
            _background = color;
            return;
        }

        var rgba = new DXGI_RGBA(color.R / 255f, color.G / 255f, color.B / 255f, color.A / 255f);
        HRESULT result = _swapChain->SetBackgroundColor(&rgba);
        HResults.ThrowIfFailed(result, "IDXGISwapChain1::SetBackgroundColor", RemovedReason(result));
        _background = color;
    }

    private static byte ToByte(float channel) => (byte)MathF.Round(Math.Clamp(channel, 0, 1) * 255);

    // The opaque window's swap chain is not stretched: a frame drawn for another size shows at its own size from the top left, and
    // the background color fills the rest (design §2.11.1, "画面に出る時期", row RS1).
    private static IDXGISwapChain2* CreateSwapChain(ID3D11Device* device, HWND window, int width, int height)
    {
        IDXGIDevice* dxgiDevice;
        HResults.ThrowIfFailed(device->QueryInterface(__uuidof<IDXGIDevice>(), (void**)&dxgiDevice), "QueryInterface(IDXGIDevice)");
        IDXGIAdapter* adapter = null;
        IDXGIFactory2* factory = null;
        IDXGISwapChain1* swapChain1 = null;
        try
        {
            HResults.ThrowIfFailed(dxgiDevice->GetAdapter(&adapter), "IDXGIDevice::GetAdapter");
            HResults.ThrowIfFailed(adapter->GetParent(__uuidof<IDXGIFactory2>(), (void**)&factory), "IDXGIAdapter::GetParent");
            var description = new DXGI_SWAP_CHAIN_DESC1
            {
                Width = (uint)width,
                Height = (uint)height,
                Format = BackBufferFormat,
                SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
                BufferUsage = DXGI.DXGI_USAGE_RENDER_TARGET_OUTPUT,
                BufferCount = 2,
                Scaling = DXGI_SCALING.DXGI_SCALING_NONE,
                SwapEffect = DXGI_SWAP_EFFECT.DXGI_SWAP_EFFECT_FLIP_DISCARD,
                AlphaMode = DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_UNSPECIFIED,
                Flags = SwapChainFlags,
            };
            HResults.ThrowIfFailed(
                factory->CreateSwapChainForHwnd((IUnknown*)device, window, &description, null, null, &swapChain1),
                "IDXGIFactory2::CreateSwapChainForHwnd"
            );
            _ = factory->MakeWindowAssociation(window, DXGI.DXGI_MWA_NO_ALT_ENTER);
            IDXGISwapChain2* swapChain;
            HResults.ThrowIfFailed(swapChain1->QueryInterface(__uuidof<IDXGISwapChain2>(), (void**)&swapChain), "QueryInterface(IDXGISwapChain2)");
            return swapChain;
        }
        finally
        {
            if (swapChain1 is not null)
            {
                _ = swapChain1->Release();
            }

            if (factory is not null)
            {
                _ = factory->Release();
            }

            if (adapter is not null)
            {
                _ = adapter->Release();
            }

            _ = dxgiDevice->Release();
        }
    }

    // A composition swap chain in the window's DirectComposition tree (design §6.0.2, "スワップチェーン"; GPUI's directx_renderer.rs
    // lines 1017 and 1300 to 1330), made and committed; the tree of a renderer made again is still there. Anything that fails leaves
    // neither and returns null.
    private IDXGISwapChain2* TryCompose(ID3D11Device* device, DXGI_ALPHA_MODE alpha)
    {
        IDXGISwapChain2* swapChain = TryPutInTree(device, alpha);
        if (swapChain is not null)
        {
            _composition!.Commit(wait: false);
        }

        return swapChain;
    }

    // The same, shown only with the next commit.
    private IDXGISwapChain2* TryPutInTree(ID3D11Device* device, DXGI_ALPHA_MODE alpha)
    {
        if (!RefuseComposition)
        {
            _composition ??= WindowComposition.TryCreate(_window);
            if (_composition is not null)
            {
                _composition.NativeCursorChanged = _nativeCursorChanged;
            }

            IDXGISwapChain2* swapChain = _composition is null
                ? null
                : WindowComposition.TryCreateSwapChain(device, Width, Height, alpha, SwapChainFlags);
            if (swapChain is not null)
            {
                if (_composition!.TrySetFrame(swapChain))
                {
                    return swapChain;
                }

                _ = swapChain->Release();
            }
        }

        _composition?.Dispose();
        _composition = null;
        return null;
    }

    // Moves an opaque window to DirectComposition for its first native view (design §5.0.6, "DirectComposition に移す所"): this frame
    // is drawn into a new swap chain, whose alpha the compositor ignores, and the window's own shows until ShowComposition. A window
    // that cannot move draws as before.
    private void MoveToComposition()
    {
        IDXGISwapChain2* swapChain = _window == HWND.NULL ? null : TryPutInTree(_device, DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_IGNORE);
        if (swapChain is null)
        {
            _refusesViews = true;
            return;
        }

        _moved = true;
        _replacedSwapChain = _swapChain;
        _replacedWaitable = _frameLatencyWaitable;
        _swapChain = swapChain;
        TakeSwapChainClock();
        _presents.AsSpan().Clear();
        _lastReportedPresent = 0;
        _background = null;
        _context->OMSetRenderTargets(0, null, null);
        ComReference.Release((IUnknown*)_renderTarget);
        _renderTarget = null;
        CreateRenderTarget();
    }

    private void TakeSwapChainClock()
    {
        _ = _swapChain->SetMaximumFrameLatency(1);
        _frameLatencyWaitable = _swapChain->GetFrameLatencyWaitableObject();
    }

    // Shows what changed in the window's tree with the frame just presented. With the first frame after the move, the compositor has
    // taken the tree before the window's own swap chain goes, and the host's frames wait on the new one's object from here on.
    private void ShowComposition()
    {
        bool replaces = _replacedSwapChain is not null;
        _composition!.Commit(wait: replaces);
        if (replaces)
        {
            SwapChainReplaced?.Invoke();
            ReleaseReplaced();
        }

        if (replaces || _composition.HasReleasedPicture)
        {
            _composition.HasReleasedPicture = false;
            _context->Flush();
        }
    }

    private void ReleaseReplaced()
    {
        ComReference.Release((IUnknown*)_replacedSwapChain);
        _replacedSwapChain = null;
        if (_replacedWaitable != HANDLE.NULL)
        {
            _ = CloseHandle(_replacedWaitable);
            _replacedWaitable = HANDLE.NULL;
        }
    }

    // A list after one with a native view, which is a popup's, is drawn into a transparent picture of its own over the view (design
    // §5.0.6, "層"). Returns whether it is: a window that cannot make one draws it and the lists after it into the window's picture,
    // under the views.
    private bool StartPicture(int index, DisplayList list)
    {
        if (_composition is null || _refusesPictures)
        {
            return false;
        }

        if (_composition.TakePicture(index, _device, list, Width, Height) is not { } picture)
        {
            _refusesPictures = true;
            ErrorReporting.Report(
                new InvalidOperationException("The picture of the popups over a native view could not be made; they are drawn under it."),
                ExceptionSource.Window
            );
            if (index > 0)
            {
                StartWindow();
            }

            return false;
        }

        _root = picture.Target;
        _rootSize = picture.Region;
        WriteTargetConstants(_rootSize);
        StartRoot(default);
        return true;
    }

    // Draws into the window's picture again after a popup's, over what it has. The constants are its own between frames.
    private void StartWindow()
    {
        _root = _renderTarget;
        _rootSize = new Vector4(0, 0, Width, Height);
        WriteTargetConstants();
        BindRoot();
    }

    // Gives the frame's native views their layers, or tells those that were not told before that this window has none.
    private void PlaceViews(ReadOnlySpan<DisplayList> lists, int pictures)
    {
        if (_composition is not null)
        {
            _composition.Place(lists, pictures);
            return;
        }

        _refusedViews ??= [];
        foreach (DisplayList list in lists)
        {
            foreach (ref readonly NativeViewEntry entry in list.NativeViews)
            {
                if (!_refusedViews.Contains(entry.View))
                {
                    _refusedViews.Add(entry.View);
                    entry.View.Refused();
                }
            }
        }
    }

    private static ID3D11Buffer* CreateBuffer(ID3D11Device* device, int bytes, D3D11_BIND_FLAG bind)
    {
        var description = new D3D11_BUFFER_DESC
        {
            ByteWidth = (uint)bytes,
            Usage = D3D11_USAGE.D3D11_USAGE_DYNAMIC,
            BindFlags = (uint)bind,
            CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_WRITE,
        };
        CreationFaults.ThrowIfAsked(FaultedObject.Buffer);
        ID3D11Buffer* buffer;
        HResults.ThrowIfFailed(device->CreateBuffer(&description, null, &buffer), "ID3D11Device::CreateBuffer");
        return buffer;
    }

    private int RemovedReason(HRESULT result) => HResults.IsDeviceLost(result) ? _device->GetDeviceRemovedReason() : 0;

    // The texture the frame is drawn into, with a reference the caller releases: the swap chain's back buffer, or the offscreen
    // texture.
    private ID3D11Texture2D* BackBuffer()
    {
        if (_offscreen is not null)
        {
            _ = _offscreen->AddRef();
            return _offscreen;
        }

        ID3D11Texture2D* backBuffer;
        HResults.ThrowIfFailed(_swapChain->GetBuffer(0, __uuidof<ID3D11Texture2D>(), (void**)&backBuffer), "IDXGISwapChain::GetBuffer");
        return backBuffer;
    }

    private void CreateRenderTarget()
    {
        ID3D11Texture2D* backBuffer = BackBuffer();
        try
        {
            ID3D11RenderTargetView* view;
            HResults.ThrowIfFailed(_device->CreateRenderTargetView((ID3D11Resource*)backBuffer, null, &view), "ID3D11Device::CreateRenderTargetView");
            _renderTarget = view;
        }
        finally
        {
            _ = backBuffer->Release();
        }
    }

    private static ID3D11Texture2D* CreateOffscreenTexture(ID3D11Device* device, int width, int height)
    {
        var description = new D3D11_TEXTURE2D_DESC
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = BackBufferFormat,
            SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
            Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT,
            BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET,
        };
        ID3D11Texture2D* texture;
        HResults.ThrowIfFailed(device->CreateTexture2D(&description, null, &texture), "ID3D11Device::CreateTexture2D (offscreen)");
        return texture;
    }

    private void SetTextRendering(TextRenderingParameters value)
    {
        UiThread.VerifyAccess();
        _textRendering = value;
        if (_lost)
        {
            return;
        }

        try
        {
            WriteTargetConstants();
        }
        catch (GpuDeviceLostException lost) when (_shared is not null)
        {
            _shared.DeviceLost(lost);
        }
    }

    private void WriteTargetConstants() => WriteTargetConstants(new Vector4(0, 0, Width, Height));

    // The constants of a target of the size (bounds.Z, bounds.W): the back buffer, or a layer (row R4c), whose commands were moved
    // into its pixels as they were written; the commands in a state (row R4d) are moved by its origin, (bounds.X, bounds.Y).
    private void WriteTargetConstants(Vector4 bounds)
    {
        D3D11_MAPPED_SUBRESOURCE mapped;
        HResults.ThrowIfFailed(
            _context->Map((ID3D11Resource*)_targetConstants, 0, D3D11_MAP.D3D11_MAP_WRITE_DISCARD, 0, &mapped),
            "ID3D11DeviceContext::Map"
        );
        var constants = (Vector4*)mapped.pData;
        TextRenderingParameters text = _textRendering;
        constants[0] = new Vector4(1f / bounds.Z, 1f / bounds.W, text.GrayscaleContrast, text.ClearTypeContrast);
        constants[1] = TextGamma.RatiosOf(text.Gamma);
        constants[2] = new Vector4(text.IsBgr ? 1 : 0, 0, bounds.X, bounds.Y);
        _context->Unmap((ID3D11Resource*)_targetConstants, 0);
    }

    // The instances go straight into the mapped buffer; WRITE_DISCARD gives a fresh buffer while the GPU still reads the last one:
    // one per rectangle and one per glyph. Returns the number of draws, in _draws: a new one starts where the blend state changes.
    // A list without groups, clips, and transforms takes a copy of the loop specialized for it, in which NativeAOT folds the alpha,
    // the layer's origin, and the states away: with them in the one loop, the Draw stage of frames took 2 us longer and that of
    // frames --curves 9 us (row R4c). A list with groups and no state takes a copy without the states: with them, the Draw stage of
    // frames --groups took about 7 us longer (row R4d).
    // The picture of a popup, which has an origin of its own (design §5.0.6), is written as a layer is.
    private int WriteInstances(DisplayList list, int bound) =>
        list.StateCount > 0 ? WriteInstances<ScopedList>(list, bound)
        : list.GroupCount > 0 || _rootSize.X > 0 || _rootSize.Y > 0 ? WriteInstances<GroupList>(list, bound)
        : WriteInstances<PlainList>(list, bound);

    private int WriteInstances<TMode>(DisplayList list, int bound)
        where TMode : struct, IListMode
    {
        D3D11_MAPPED_SUBRESOURCE mapped;
        HResults.ThrowIfFailed(
            _context->Map((ID3D11Resource*)_instances, 0, D3D11_MAP.D3D11_MAP_WRITE_DISCARD, 0, &mapped),
            "ID3D11DeviceContext::Map"
        );
        try
        {
            var destination = new Span<QuadInstance>(mapped.pData, bound);
            Span<StateRef> stream = TMode.States && list.StateCount > 0 ? MapStream(bound) : default;

            // A state's rows, and those of a copy of it for each layer that starts in it (the children's, without its clips).
            Span<Vector4> stateRows = TMode.States && list.StateCount > 0 ? _stateRows.Map(_context, StateRowsOf(list)) : default;

            // The empty state after the others, for a shape outside every state that a state's draw takes in (AddToStated).
            _empty = StatesOf(list) - 1;
            if (!stateRows.IsEmpty)
            {
                if (_unevenStates.Length <= _empty)
                {
                    Array.Resize(ref _unevenStates, Math.Max(_empty + 1, 2 * _unevenStates.Length));
                }

                WriteEmptyState(stateRows, _empty);
            }

            DisplayListReader reader = list.GetReader();
            Span<Vector4> shapes = list.ShapeCount > 0 ? _shapeRows.Map(_context, list.ShapeCount * ShapeRows) : default;
            if (reader.Brushes.Length > 0)
            {
                WriteBrushes(reader.Brushes, list.BrushRowCount);
            }

            int i = 0;
            int draws = 0;
            int shape = 0;
            int depth = 0;
            int layers = 0;
            float alpha = 1;
            Vector4 target = _rootSize;
            Vector4 move = new(target.X, target.Y, 0, 0);

            // The state of the commands (row R4d): its index in the state buffer, -1 for none, and its text scale. A command in a state
            // is written where it is, which VSStated transforms, so `at` is the move of a command: the layer's origin outside a state,
            // none in one. Inside a clip's layer that the pool refused, the clips past it are left out (`refused`).
            int scopes = 0;
            int state = -1;
            int states = 0;
            int record = -1;
            int refused = 0;
            int floor = 0;
            float textScale = 1;
            Vector4 at = move;

            _lone = -1;
            _joins = 0;
            while (reader.TryNext(out CommandTag tag))
            {
                // The common commands first. Inside a layer, `move` is the layer's origin, which each command subtracts from its
                // positions as it writes them, so that the shaders need no origin (row R4c). The instances and rows are written once:
                // reading them back from the mapped buffers, which are write-combined, cost 120 us a frame for 1,000 rectangles in layers.
                if (tag == CommandTag.FillRect)
                {
                    draws = TMode.States && state >= 0 ? AddToStated(draws, i, PixelKind.Main, stream, state) : AddToDraw(draws, i, PixelKind.Main);
                    FillRectCommand rect = reader.ReadFillRect();
                    Stated<TMode>(stream, i, state, 1);
                    destination[i] = new QuadInstance
                    {
                        Rect = Moved<TMode>(new Vector4(rect.X, rect.Y, rect.Width, rect.Height), at),
                        Color = Faded<TMode>(rect.Color, alpha),
                        Page = QuadInstance.SolidPage,
                        Shape = QuadInstance.NoShape,
                    };
                }
                else if (tag == CommandTag.Shape)
                {
                    ShapeCommand command = reader.ReadShape();
                    if (TMode.Scoped && alpha < 1)
                    {
                        draws =
                            TMode.States && state >= 0 ? AddToStated(draws, i, PixelKind.Faded, stream, state) : AddToDraw(draws, i, PixelKind.Faded);
                    }
                    else if (TMode.States && state >= 0)
                    {
                        draws = AddToStated(draws, i, PixelKind.Main, stream, state);
                    }
                    else
                    {
                        draws = AddToDraw(draws, i, PixelKind.Main);
                        _lone = TMode.States && move == default ? i : _lone;
                    }

                    Stated<TMode>(stream, i, state, 1);
                    destination[i] = WriteShape<TMode>(command, shapes, shape, alpha, at);
                    shape += ShapeRows;
                }
                else if (tag == CommandTag.Shadow)
                {
                    if (TMode.States && state >= 0)
                    {
                        draws = AddToStated(draws, i, PixelKind.Main, stream, state);
                    }
                    else
                    {
                        draws = AddToDraw(draws, i, PixelKind.Main);
                        _lone = TMode.States && move == default ? i : _lone;
                    }

                    Stated<TMode>(stream, i, state, 1);
                    destination[i] = WriteShadow<TMode>(reader.ReadShadow(), shapes, shape, alpha, at);
                    shape += ShapeRows;
                }
                else if (tag == CommandTag.GlyphRun)
                {
                    i = WriteGlyphRun<TMode>(
                        reader.ReadGlyphRun(),
                        destination,
                        i,
                        shapes,
                        ref shape,
                        ref draws,
                        alpha,
                        at,
                        stream,
                        state,
                        textScale
                    );
                    continue;
                }
                else if (tag <= CommandTag.Sector)
                {
                    // Every tag up to Sector left here is a curve. Without groups the command goes straight to WriteCurve: a local
                    // copy of it cost a Memmove per curve (R4c profile of the curves scene).
                    if (TMode.Scoped)
                    {
                        CurveCommand command = Moved(tag, reader.ReadCurve(), at);
                        PixelKind pixel = alpha < 1 && command.Brush >= 0 ? PixelKind.CurveFaded : PixelKind.Curve;
                        draws = TMode.States && state >= 0 ? AddToStated(draws, i, pixel, stream, state) : AddToDraw(draws, i, pixel);
                        Stated<TMode>(stream, i, state, 1);
                        destination[i] = WriteCurve<TMode>(tag, command, shapes, shape, alpha);
                    }
                    else
                    {
                        draws = AddToDraw(draws, i, PixelKind.Curve);
                        destination[i] = WriteCurve<TMode>(tag, reader.ReadCurve(), shapes, shape, alpha);
                    }

                    shape += ShapeRows;
                }
                else if (tag == CommandTag.Image)
                {
                    draws = WriteImage<TMode>(ref reader, destination, i, shapes, shape, draws, alpha, at, stream, state);
                    shape += ShapeRows;
                }
                else if (tag == CommandTag.Path)
                {
                    i = WritePath<TMode>(ref reader, destination, i, shapes, shape, ref draws, alpha, at, stream, state, target);
                    shape += ShapeRows;
                    continue;
                }
                else if (tag == CommandTag.PathShadow)
                {
                    PathShadowCommand shadow = reader.ReadPathShadow();
                    if (shadow.Shape.Form != PathForm.Cells)
                    {
                        // Until the shaders are ready: painted on the CPU, and drawn as a path that is.
                        i = WritePainted<TMode>(
                            shadow.Shape,
                            shadow.Index,
                            shadow.Color,
                            destination,
                            i,
                            shapes,
                            shape,
                            ref draws,
                            alpha,
                            at,
                            stream,
                            state,
                            target
                        );
                        shape += 2 * ShapeRows;
                        continue;
                    }

                    Matrix3x2 transform = Matrix3x2.Identity;
                    Vector4 seen = new(target.X, target.Y, target.X + target.Z, target.Y + target.W);
                    int flat = -1;
                    if (TMode.States && state >= 0)
                    {
                        StateCommand current = reader.GetState(record, out _);
                        transform = current.Transform;
                        seen = PathShadowPainter.Overlap(seen, current.ClipRect);
                        flat = states++;
                        float smaller = 1f / shadow.Shadow.Blur.Step;
                        var picture = new StateCommand(transform * Matrix3x2.CreateScale(smaller), current.TextScale, NoClip, current.Bounds, record);
                        _ = WriteState(stateRows, flat, picture, [], 0);
                    }

                    var place = new ShadowPlace(transform, seen, target, at, flat, state);
                    i = WritePathShadow(shadow, place, list.Scale, destination, i, shapes, shape, ref draws, alpha, stream);
                    shape += 2 * ShapeRows;
                    continue;
                }
                else if (tag == CommandTag.StretchedGlyphs)
                {
                    i = WriteStretched<TMode>(ref reader, destination, i, ref draws, alpha, at, stream, state, textScale);
                    continue;
                }
                else if (TMode.Scoped && tag == CommandTag.PushOpacity)
                {
                    GroupCommand group = reader.ReadGroup();
                    if (depth == _groupStates.Length)
                    {
                        Array.Resize(ref _groupStates, depth * 2);
                    }

                    PushScope(scopes++, isState: false, state, record, textScale);
                    ref GroupState group_ = ref _groupStates[depth++];
                    group_ = new GroupState
                    {
                        SavedAlpha = alpha,
                        Alpha = group.Alpha,
                        SavedTarget = target,
                        Layer = -1,
                        Path = group.Path,
                        Record = reader.LastGroup,
                    };
                    if (!group.Layer)
                    {
                        alpha *= group.Alpha;
                        continue;
                    }

                    // The layer is the group's bounds cut to its target and put on whole pixels outward (design §5.0, "The API of
                    // layers, clips, transforms, and DrawingContext"); none is made when that is empty.
                    float left = MathF.Max(MathF.Floor(group.X), target.X);
                    float top = MathF.Max(MathF.Floor(group.Y), target.Y);
                    float right = MathF.Min(MathF.Ceiling(group.X + group.Width), target.X + target.Z);
                    float bottom = MathF.Min(MathF.Ceiling(group.Y + group.Height), target.Y + target.W);
                    if (group.Path >= 0)
                    {
                        CutToPainted(list.Paths[group.Path], ref left, ref top, ref right, ref bottom);
                    }

                    if (group.Width <= 0 || group.Height <= 0 || right <= left || bottom <= top)
                    {
                        depth--;
                        scopes--;
                        SkipGroup(ref reader);
                        continue;
                    }

                    int layer = _layers.Acquire(_device, (int)(right - left), (int)(bottom - top));
                    if (layer < 0)
                    {
                        // The pool is full: the children take the alpha, as GPUI and Avalonia draw every group. The children of a
                        // clip's layer are drawn with the clips around it, and its own clips are left out; those of a clip to a
                        // path have the box around the path in their state.
                        alpha *= group.Alpha;
                        group_.Refused = group.Clip && group.Path < 0;
                        refused += group_.Refused ? 1 : 0;
                        continue;
                    }

                    group_.Layer = layer;
                    group_.Bounds = new Vector4(left, top, right - left, bottom - top);
                    group_.SavedFloor = floor;
                    floor = depth;

                    // The children are drawn in the state around the group without its clips, which the composite applies to
                    // them as one.
                    if (TMode.States && state >= 0)
                    {
                        StateCommand current = reader.GetState(record, out ReadOnlySpan<ClipCommand> clips);
                        state = WriteState(stateRows, states++, current, clips, floor);
                    }

                    draws = AddOp(draws, i, DrawOp.BeginLayer, layer, group_.Bounds);
                    target = group_.Bounds;
                    alpha = 1;
                    layers++;
                    move = new Vector4(target.X, target.Y, 0, 0);
                    at = TMode.States && state >= 0 ? default : move;
                    continue;
                }
                else if (TMode.States && tag == CommandTag.PushState)
                {
                    StateCommand command = reader.ReadState(out ReadOnlySpan<ClipCommand> clips);
                    PushScope(scopes++, isState: true, state, record, textScale);
                    if (refused == 0)
                    {
                        bool none =
                            command.IsTranslation
                            && command.Transform.Translation == Vector2.Zero
                            && float.IsInfinity(command.ClipRect.X)
                            && float.IsInfinity(command.ClipRect.Y)
                            && float.IsInfinity(command.ClipRect.Z)
                            && float.IsInfinity(command.ClipRect.W)
                            && clips.IsEmpty;
                        state = none ? -1 : WriteState(stateRows, states++, command, clips, floor);
                        record = none ? -1 : command.Index;
                        textScale = command.TextScale;
                        at = TMode.States && state >= 0 ? default : move;
                    }

                    continue;
                }
                else if (TMode.Scoped)
                {
                    reader.ReadPop();
                    scopes--;
                    state = _savedStates[scopes];
                    record = _savedRecords[scopes];
                    textScale = _savedTextScales[scopes];
                    at = TMode.States && state >= 0 ? default : move;
                    if (_scopeIsState[scopes])
                    {
                        continue;
                    }

                    GroupState popped = _groupStates[--depth];
                    alpha = popped.SavedAlpha;
                    target = popped.SavedTarget;
                    refused -= popped.Refused ? 1 : 0;
                    if (popped.Layer < 0)
                    {
                        continue;
                    }

                    if (_cutsHoles && list.Holes.Length > 0)
                    {
                        i = WriteHoles<TMode>(list, reader, popped, destination, i, ref draws, stream, stateRows, ref states, floor);
                    }

                    // The composite, in the pixels of the target outside the layer: in a state, with the clips around the group,
                    // which its children were drawn without, where it is in physical pixels (row R4d).
                    layers--;
                    floor = popped.SavedFloor;
                    move = new Vector4(target.X, target.Y, 0, 0);
                    at = TMode.States && state >= 0 ? default : move;
                    bool hasCells = popped.Path >= 0 && list.Paths[popped.Path].Form == PathForm.Cells;
                    if (popped.Path >= 0 && !hasCells)
                    {
                        i = WriteKept(list, popped, destination, i, shapes, shape, ref draws);
                        shape += ShapeRows;
                    }

                    draws = AddOp(draws, i, DrawOp.EndLayer, popped.Layer, default);
                    if (hasCells)
                    {
                        Vector2 corner = new(popped.Bounds.X - target.X, popped.Bounds.Y - target.Y);
                        i = WriteLayerPath<TMode>(list, popped, destination, i, shapes, shape, ref draws, alpha, at, corner, stream, state);
                        shape += ShapeRows;
                        _layers.Return(popped.Layer);
                        continue;
                    }

                    draws = AddToDraw(
                        draws,
                        i,
                        PixelKind.Layer,
                        popped.Layer,
                        TMode.States && state >= 0 ? SpaceOf(PixelKind.Layer, state) : PixelSpace.Plain
                    );
                    Stated<TMode>(stream, i, state, 0);

                    // The draws after the composite may clear and draw the texture again: a later sibling layer takes it, so
                    // that a frame needs textures for the layers open at once, not for each layer (PR #264's review).
                    _layers.Return(popped.Layer);
                    destination[i++] = new QuadInstance
                    {
                        Rect = popped.Bounds - at,
                        Color = Faded<TMode>(new Color(255, 255, 255, (byte)MathF.Round(255 * popped.Alpha)), alpha),
                        Page = QuadInstance.SolidPage,
                        Shape = QuadInstance.NoShape,
                    };
                    continue;
                }

                i++;
            }

            if (draws > 0 && _draws[draws - 1].Op == DrawOp.Draw)
            {
                ref DrawRange last = ref _draws[draws - 1];
                last.Count = i - last.Start;
            }

            LastInstanceCount = i;
            LastJoinCount = _joins;
            return draws;
        }
        finally
        {
            // Only what was mapped is unmapped: a map that failed, or one not reached after a failure, has nothing to end, and the
            // buffer of a row buffer that failed to grow is gone (Issue #1157).
            _context->Unmap((ID3D11Resource*)_instances, 0);
            _shapeRows.Unmap(_context);
            if (_streamMapped)
            {
                _context->Unmap((ID3D11Resource*)_stateStream, 0);
                _streamMapped = false;
            }

            _stateRows.Unmap(_context);
        }
    }

    // The holes of a group that ends, over all that its layer holds: in the place of each opaque native view in it, the layer is faded by
    // the hole's part (design §5.0.6). Each is a rectangle in the view's state, less the clips around the group, which the composite
    // applies, and less those that cut out, which the view does not take. Returns the next instance.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int WriteHoles<TMode>(
        DisplayList list,
        in DisplayListReader reader,
        in GroupState group,
        Span<QuadInstance> destination,
        int i,
        ref int draws,
        Span<StateRef> stream,
        Span<Vector4> stateRows,
        ref int states,
        int floor
    )
        where TMode : struct, IListMode
    {
        ref readonly GroupRecord record = ref list.Groups[group.Record];
        Span<ClipCommand> kept = stackalloc ClipCommand[DisplayList.MaxRoundedClips];
        foreach (NativeViewHole hole in list.Holes.Slice(record.HoleStart, record.HoleCount))
        {
            ref readonly NativeViewEntry entry = ref list.NativeViews[hole.View];
            bool stated = TMode.States && entry.State >= 0;
            int state = -1;
            if (stated)
            {
                StateCommand command = reader.GetState(entry.State, out ReadOnlySpan<ClipCommand> clips);
                int count = 0;
                foreach (ClipCommand clip in clips)
                {
                    if (!clip.Outside)
                    {
                        kept[count++] = clip;
                    }
                }

                state = WriteState(stateRows, states++, command, kept[..count], floor);
            }

            PixelSpace space = stated ? SpaceOf(PixelKind.Main, state) : PixelSpace.Plain;
            draws = AddRange(
                draws,
                i,
                new DrawRange
                {
                    Start = i,
                    Pixel = PixelKind.Main,
                    Layer = -1,
                    Key = DrawKey(DrawOp.Draw, PixelKind.Main, -1) | CutKey | SpaceKey(space),
                    Space = space,
                    Cut = true,
                }
            );
            Stated<TMode>(stream, i, state, 1);
            Vector4 box = new(entry.Left, entry.Top, entry.Width, entry.Height);
            destination[i++] = new QuadInstance
            {
                Rect = stated ? box : box - new Vector4(group.Bounds.X, group.Bounds.Y, 0, 0),
                Color = new Color(255, 255, 255, (byte)MathF.Round(255 * hole.Cut)).Packed,
                Page = QuadInstance.SolidPage,
                Shape = QuadInstance.NoShape,
            };
        }

        return i;
    }

    // The six rows of a rounded rectangle, as QuadShaders' ShapeColor reads them: the radii, the border's widths, the border's
    // color, the kind with the rows of the fill's and the border's gradients, the rectangle, and nothing.
    private QuadInstance WriteShape<TMode>(in ShapeCommand command, Span<Vector4> rows, int row, float alpha, in Vector4 move)
        where TMode : struct, IListMode
    {
        Vector4 rect = Moved<TMode>(new Vector4(command.X, command.Y, command.Width, command.Height), move);
        BorderWidths widths = command.BorderWidths;
        rows[row] = Radii(command.Radii);
        rows[row + 1] = new Vector4(widths.Left, widths.Top, widths.Right, widths.Bottom);
        rows[row + 2] = Straight(command.BorderColor);
        rows[row + 3] = new Vector4(ShapeKind, BrushRow(command.FillBrush), BrushRow(command.BorderBrush), 0);
        rows[row + 4] = rect;

        // A group's opacity given to its children, which PSFaded multiplies the whole shape by: fading the fill and the border
        // apart would show the fill through an opaque border.
        rows[row + 5] = new Vector4(TMode.Scoped ? alpha : 1, 0, 0, 0);
        return new QuadInstance
        {
            Rect = rect,
            Color = command.Fill.Packed,
            Page = QuadInstance.SolidPage,
            Shape = (uint)row,
        };
    }

    // An image's instance and its rows, as QuadShaders' PSImage reads them: the rectangle, and the corners of the part drawn in the
    // texture's coordinates (0 to 1); returns the draws. Drawing an image the renderer has no texture of (a handle released before
    // the frame) is a bug of the list's writer. Out of WriteInstances' loop: written in it, the image's command made the loop's
    // other commands slower: the shapes scene's Draw stage took 84.0 us against main's 80.0 (the median of 9 runs each), and 75.3
    // against 74.0 once out of it (6 runs each; docs/benchmarks/im1-draw.md).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int WriteImage<TMode>(
        ref DisplayListReader reader,
        Span<QuadInstance> destination,
        int i,
        Span<Vector4> rows,
        int row,
        int draws,
        float alpha,
        Vector4 move,
        Span<StateRef> stream,
        int state
    )
        where TMode : struct, IListMode
    {
        ImageCommand command = reader.ReadImage();
        ImageHandle handle = command.Image;
        int surface = DisplayList.SurfaceOf(handle);
        int layer = surface >= 0 ? SurfaceLayer + surface : handle.Index;
        draws =
            TMode.States && state >= 0 ? AddToStated(draws, i, PixelKind.Image, stream, state, layer) : AddToDraw(draws, i, PixelKind.Image, layer);
        Stated<TMode>(stream, i, state, 1);
        if (surface >= 0)
        {
            WriteSurface<TMode>(command, surface, rows, row, alpha, move, out destination[i]);
            return draws;
        }

        if ((uint)handle.Index >= (uint)_images.Length || _images[handle.Index].View is null || _images[handle.Index].Generation != handle.Generation)
        {
            Invariant.Fail("A display list draws an image the renderer has no texture of.");
        }

        ref readonly ImageTexture texture = ref _images[handle.Index];
        Vector4 rect = Moved<TMode>(new Vector4(command.X, command.Y, command.Width, command.Height), move);
        Vector4 source = command.Source;

        // A part outside the image is a fit computed wrong; the clamp would draw it as the edge stretched (IM1's Grill, Q21). The
        // hundredth of a pixel is room for the float arithmetic of a part computed from a scaled box.
        if (source.X < -0.01f || source.Y < -0.01f || source.X + source.Z > texture.Width + 0.01f || source.Y + source.W > texture.Height + 0.01f)
        {
            Invariant.Fail("A display list draws a part of an image that is outside the image.");
        }

        rows[row] = rect;
        rows[row + 1] = new Vector4(
            source.X / texture.Width,
            source.Y / texture.Height,
            (source.X + source.Z) / texture.Width,
            (source.Y + source.W) / texture.Height
        );
        destination[i] = new QuadInstance
        {
            Rect = rect,
            Color = Faded<TMode>(command.Color, alpha),
            Page = QuadInstance.SolidPage,
            Shape = (uint)row,
        };
        return draws;
    }

    // The picture of an app's surface (design §5.0.5), as an image's instance. One the surface no longer shows (its device was lost,
    // or it was closed, while this list was not built again) has no area.
    private void WriteSurface<TMode>(
        in ImageCommand command,
        int surface,
        Span<Vector4> rows,
        int row,
        float alpha,
        Vector4 move,
        out QuadInstance instance
    )
        where TMode : struct, IListMode
    {
        bool shown = _surfaces!.SizeOf(surface, out int width, out int height);
        Vector4 rect = shown ? Moved<TMode>(new Vector4(command.X, command.Y, command.Width, command.Height), move) : default;
        Vector4 source = command.Source;
        rows[row] = rect;
        rows[row + 1] = shown
            ? new Vector4(source.X / width, source.Y / height, (source.X + source.Z) / width, (source.Y + source.W) / height)
            : default;
        instance = new QuadInstance
        {
            Rect = rect,
            Color = Faded<TMode>(command.Color, alpha),
            Page = QuadInstance.SolidPage,
            Shape = (uint)row,
        };
    }

    // The six rows of a shadow: the radii of the blurred rectangle, the shape's rectangle, nothing, the kind with the sigma, the
    // blurred rectangle, and the shape's radii. An outer shadow's rectangle is the shape's moved and grown by the spread, and its
    // quad is that grown by three sigmas; an inset shadow's is the hole, moved and shrunk, and its quad the shape's (GPUI's
    // paint_drop_shadows and paint_inset_shadows, window.rs lines 4472 to 4535).
    private static QuadInstance WriteShadow<TMode>(in ShadowCommand command, Span<Vector4> rows, int row, float alpha, in Vector4 move)
        where TMode : struct, IListMode
    {
        Vector4 element = Moved<TMode>(new Vector4(command.X, command.Y, command.Width, command.Height), move);
        float spread = command.Inset ? -command.Spread : command.Spread;
        var blurred = new Vector4(
            element.X + command.Offset.X - spread,
            element.Y + command.Offset.Y - spread,
            MathF.Max(0, command.Width + (2 * spread)),
            MathF.Max(0, command.Height + (2 * spread))
        );
        CornerRadii radii = command.Radii;
        rows[row] = new Vector4(
            Grown(radii.TopLeft, spread),
            Grown(radii.TopRight, spread),
            Grown(radii.BottomRight, spread),
            Grown(radii.BottomLeft, spread)
        );
        rows[row + 1] = element;
        rows[row + 2] = default;
        rows[row + 3] = new Vector4(command.Inset ? InsetShadowKind : OuterShadowKind, -1, -1, command.Sigma);
        rows[row + 4] = blurred;
        rows[row + 5] = Radii(radii);
        float margin = 3 * command.Sigma;
        Vector4 quad = command.Inset
            ? element
            : new Vector4(blurred.X - margin, blurred.Y - margin, blurred.Z + (2 * margin), blurred.W + (2 * margin));
        return new QuadInstance
        {
            Rect = quad,
            Color = Faded<TMode>(command.Color, alpha),
            Page = QuadInstance.SolidPage,
            Shape = (uint)row,
        };
    }

    // The six rows of a line, an ellipse, an arc, or a sector, as QuadShaders' CurveColor reads them: the geometry; half the width,
    // the cap, the dash's length, and the dash's period; the dash's offset and the arc's start and sweep; the kind with the row of
    // the gradient and the width (0 for a fill); the gradient's box; and nothing. A line without dashes is one dash as long as the
    // line. The quad is the shape's box grown by the half width, the caps, and a pixel for the antialiasing.
    private QuadInstance WriteCurve<TMode>(CommandTag tag, in CurveCommand command, Span<Vector4> rows, int row, float alpha)
        where TMode : struct, IListMode
    {
        float half = command.Width * 0.5f;
        float kind = tag switch
        {
            CommandTag.Line => LineKind,
            CommandTag.FillEllipse => FillEllipseKind,
            CommandTag.StrokeEllipse => StrokeEllipseKind,
            CommandTag.Arc => ArcKind,
            _ => SectorKind,
        };
        float length =
            tag == CommandTag.Line
                ? Vector2.Distance(new Vector2(command.A, command.B), new Vector2(command.C, command.D))
                : command.SweepAngle * command.C;
        Dash dash = command.Dash ?? new Dash(length, NoDashGap);
        rows[row] = new Vector4(command.A, command.B, command.C, command.D);
        rows[row + 1] = new Vector4(half, (float)command.Cap, dash.On, dash.On + dash.Off);
        rows[row + 2] = new Vector4(dash.Offset, command.StartAngle, command.SweepAngle, length);
        rows[row + 3] = new Vector4(kind, BrushRow(command.Brush), command.Width, 0);
        rows[row + 4] = command.Box;
        rows[row + 5] = default;

        // Square caps reach half the width past an end along the line and as far to the side, so √2 times it from the end.
        float margin = (half * 1.4143f) + 1;
        Vector4 quad =
            tag == CommandTag.Line
                ? new Vector4(
                    MathF.Min(command.A, command.C) - margin,
                    MathF.Min(command.B, command.D) - margin,
                    MathF.Abs(command.C - command.A) + (2 * margin),
                    MathF.Abs(command.D - command.B) + (2 * margin)
                )
                : new Vector4(
                    command.A - command.C - margin,
                    command.B - (tag is CommandTag.FillEllipse or CommandTag.StrokeEllipse ? command.D : command.C) - margin,
                    (2 * command.C) + (2 * margin),
                    (2 * (tag is CommandTag.FillEllipse or CommandTag.StrokeEllipse ? command.D : command.C)) + (2 * margin)
                );

        // Only the faded shader reads a gradient's instance color, so a list without groups writes the color as it is.
        return new QuadInstance
        {
            Rect = quad,
            Color = TMode.Scoped ? Faded<TMode>(command.Brush >= 0 ? Opaque : command.Color, alpha) : command.Color.Packed,
            Page = QuadInstance.SolidPage,
            Shape = (uint)row,
        };
    }

    // A curve less `move` (a layer's origin): a line's two ends, or a center, and the gradient's box. Moving the command before
    // WriteCurve keeps WriteCurve as it was without groups: moving its four values inside it kept them in four more registers,
    // which every call saved and restored (R4c, 25 more instructions and about 3 µs in the curves scene).
    private static CurveCommand Moved(CommandTag tag, in CurveCommand command, Vector4 move) =>
        command with
        {
            A = command.A - move.X,
            B = command.B - move.Y,
            C = tag == CommandTag.Line ? command.C - move.X : command.C,
            D = tag == CommandTag.Line ? command.D - move.Y : command.D,
            Box = command.Box - move,
        };

    // A glyph run's instances and the rows of its gradient, less `move` (a layer's origin, or zero).
    // Returns the next instance. Inlined into the loop as it was before groups: the native compiler kept it as a call, which
    // the R4c profile of the curves scene showed as its own function.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int WriteGlyphRun<TMode>(
        in GlyphRunCommand run,
        Span<QuadInstance> destination,
        int i,
        Span<Vector4> shapes,
        ref int shape,
        ref int draws,
        float alpha,
        Vector4 move,
        Span<StateRef> stream,
        int state,
        float textScale
    )
        where TMode : struct, IListMode
    {
        bool clearType = run.Coverage == GlyphCoverage.Rgb;
        uint paintRow = QuadInstance.NoShape;
        if (run.Brush >= 0)
        {
            paintRow = (uint)shape;
            shapes.Slice(shape, ShapeRows).Clear();
            shapes[shape + 3] = new Vector4(TextKind, BrushRow(run.Brush), 0, 0);
            shapes[shape + 4] = Moved<TMode>(run.Box, move);
            shape += ShapeRows;
        }

        PixelKind pixel =
            run.Brush >= 0
                ? (
                    clearType ? PixelKind.ClearTypeText
                    : TMode.Scoped && alpha < 1 ? PixelKind.TextFaded
                    : PixelKind.Text
                )
                : (clearType ? PixelKind.ClearType : PixelKind.Main);
        draws = TMode.States && state >= 0 ? AddToStated(draws, i, pixel, stream, state) : AddToDraw(draws, i, pixel);
        uint color = Faded<TMode>(run.Color, alpha);
        uint kind = run.Coverage == GlyphCoverage.Color ? QuadInstance.ColorPage : 0;
        float unit = TMode.States && state >= 0 ? 1 / textScale : 1;
        foreach (GlyphInstance glyph in run.Glyphs)
        {
            Stated<TMode>(stream, i, state, textScale);
            destination[i++] = new QuadInstance
            {
                Rect =
                    TMode.States && state >= 0
                        ? new Vector4(glyph.X, glyph.Y, glyph.Width, glyph.Height) * unit
                        : Moved<TMode>(new Vector4(glyph.X, glyph.Y, glyph.Width, glyph.Height), move),
                Color = color,
                AtlasOrigin = (uint)glyph.AtlasX | ((uint)glyph.AtlasY << 16),
                Page = (uint)glyph.Page | kind,
                Shape = paintRow,
            };
        }

        return i;
    }

    // Reads, and draws nowhere, the rest of a group whose layer lies outside its target, up to its Pop.
    private static void SkipGroup(ref DisplayListReader reader)
    {
        int open = 1;
        while (open > 0 && reader.TryNext(out CommandTag tag))
        {
            open +=
                tag is CommandTag.PushOpacity or CommandTag.PushState ? 1
                : tag == CommandTag.Pop ? -1
                : 0;
            Discard(ref reader, tag);
        }
    }

    // A color with its alpha times a group's opacity that was given to its children (row R4c). A gradient's instance color is
    // opaque white, so that its alpha is that opacity, which the shaders multiply the gradient by. The inlining keeps the
    // list without groups free of a call: the native compiler did not inline it on its own (R4c profile).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Faded<TMode>(Color color, float alpha)
        where TMode : struct, IListMode =>
        !TMode.Scoped || alpha == 1 ? color.Packed : new Color(color.R, color.G, color.B, (byte)MathF.Round(color.A * alpha)).Packed;

    // A position less a layer's origin, in a list with groups.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector4 Moved<TMode>(Vector4 position, Vector4 move)
        where TMode : struct, IListMode => TMode.Scoped ? position - move : position;

    // Reads a command of a layer that lies outside its target, which draws nothing.
    private static void Discard(ref DisplayListReader reader, CommandTag tag)
    {
        switch (tag)
        {
            case CommandTag.FillRect:
                _ = reader.ReadFillRect();
                break;
            case CommandTag.Shape:
                _ = reader.ReadShape();
                break;
            case CommandTag.Shadow:
                _ = reader.ReadShadow();
                break;
            case CommandTag.GlyphRun:
                _ = reader.ReadGlyphRun();
                break;
            case CommandTag.PushOpacity:
                _ = reader.ReadGroup();
                break;
            case CommandTag.Pop:
                reader.ReadPop();
                break;
            case CommandTag.PushState:
                _ = reader.ReadState(out _);
                break;
            case CommandTag.Image:
                _ = reader.ReadImage();
                break;
            case CommandTag.Path:
                _ = reader.ReadPath();
                break;
            case CommandTag.PathShadow:
                _ = reader.ReadPathShadow();
                break;
            case CommandTag.StretchedGlyphs:
                _ = reader.ReadStretchedGlyphs(out _);
                break;
            default:
                _ = reader.ReadCurve();
                break;
        }
    }

    // CSS's spread radius: a rounded corner grows with the spread (and shrinks with a negative one); a square corner stays square.
    private static float Grown(float radius, float spread) => radius > 0 ? MathF.Max(0, radius + spread) : 0;

    private static Vector4 Radii(in CornerRadii radii) => new(radii.TopLeft, radii.TopRight, radii.BottomRight, radii.BottomLeft);

    private static Vector4 Straight(Color color) => new Vector4(color.R, color.G, color.B, color.A) / 255f;

    private float BrushRow(int brush) => brush < 0 ? -1 : _brushStarts[brush];

    // Each brush's rows, as QuadShaders' GradientColor reads them: the kind, the color space, the number of stops, and the angle
    // in radians; the center and the radius; then each stop's color, premultiplied in the brush's color space, and its offset.
    private void WriteBrushes(ReadOnlySpan<GradientBrush> brushes, int rows)
    {
        if (_brushStarts.Length < brushes.Length)
        {
            Array.Resize(ref _brushStarts, Math.Max(brushes.Length, _brushStarts.Length * 2));
        }

        Span<Vector4> destination = _brushRows.Map(_context, rows);
        int row = 0;
        for (int b = 0; b < brushes.Length; b++)
        {
            GradientBrush brush = brushes[b];
            _brushStarts[b] = row;
            if (brush.Mix is { } mix)
            {
                row = WriteMix(destination, row, mix);
                continue;
            }

            ReadOnlySpan<GradientStop> stops = brush.Stops;
            bool oklab = brush.ColorSpace == GradientColorSpace.Oklab;
            destination[row++] = new Vector4((float)brush.Kind, oklab ? 1 : 0, stops.Length, brush.Angle * (MathF.PI / 180));
            destination[row++] = new Vector4(brush.Center.X, brush.Center.Y, brush.Radius, 1);
            foreach (GradientStop stop in stops)
            {
                destination[row++] = GradientColors.Premultiplied(stop.Color, oklab);
                destination[row++] = new Vector4(stop.Offset, 0, 0, 0);
            }
        }

        _brushRows.Unmap(_context);
    }

    // A transition's picture (design §2.14, "グラデーションの混ぜ方"): its gradients one after another, each as a brush's rows with its
    // share in place of 1. Each but the last has 3 added to its kind, for the shader to go on (QuadShaders.hlsl, PaintColor).
    private static int WriteMix(Span<Vector4> destination, int row, GradientMix mix)
    {
        int last = row;
        Vector4 header = default;
        foreach (GradientLayer? layer in mix.Layers)
        {
            if (layer is not { Weight: > 0 })
            {
                continue;
            }

            last = row;
            ReadOnlySpan<GradientRow> stops = layer.Rows;
            float oklab = layer.ColorSpace == GradientColorSpace.Oklab ? 1 : 0;
            header = new Vector4((float)layer.Kind, oklab, stops.Length, layer.Angle * (MathF.PI / 180));
            destination[row++] = header with { X = header.X + 3 };
            destination[row++] = new Vector4(layer.Center.X, layer.Center.Y, layer.Radius, layer.Weight);
            foreach (ref readonly GradientRow stop in stops)
            {
                destination[row++] = stop.Color;
                destination[row++] = new Vector4(stop.Offset, 0, 0, 0);
            }
        }

        // The shares add up to 1, so a picture has at least one gradient. The buffer is only written, never read.
        Debug.Assert(last < row, "A transition's picture has no gradient.");
        destination[last] = header;
        return row;
    }

    // The draw of the instance at `start`: the last one when its pixel shader (and, for a composite, its layer) is the same, else
    // a new one that ends the last.
    private int AddToDraw(int draws, int start, PixelKind pixel, int layer = -1, PixelSpace space = PixelSpace.Plain)
    {
        // One comparison a command: the key holds the operation, the pixel shader, its space, and a composite's layer.
        int key = DrawKey(DrawOp.Draw, pixel, layer) | SpaceKey(space);
        if (draws > 0 && _draws[draws - 1].Key == key)
        {
            return draws;
        }

        return AddRange(
            draws,
            start,
            new DrawRange
            {
                Start = start,
                Pixel = pixel,
                Layer = layer,
                Key = key,
                Space = space,
            }
        );
    }

    // The draw of an instance in a state (row R11). When the last draw holds one shape or shadow alone, outside every state and drawn
    // where it is (`_lone`, no layer's move), that draw becomes a state's draw first: its instance is drawn in the empty state as a
    // quad in physical pixels, not grown (VSStated grows no quad of text scale 0) and at the same place, so its pixels are those of
    // the shader outside states, times a clip of 1. It joins the state's draw before it when that is a shape's too. A shape between
    // two scopes, as the badge drawn over an avatar that cuts a circle out, then neither splits the draws of states nor switches
    // to the vertex shader outside states and back: for 1,000 avatars the Draw stage took 1.46 ms with 3,002 draws and takes
    // 1.01 ms with 2,003; for 1,000 image avatars, whose next draw is an image's, the GPU time went from 1.53 to 0.86 ms with the
    // same 2,002 draws (docs/benchmarks/r11-clip-out.md). A longer run outside states keeps its draw, and its pixels the shader
    // outside states.
    private int AddToStated(int draws, int start, PixelKind pixel, Span<StateRef> stream, int state, int layer = -1)
    {
        PixelSpace space = SpaceOf(pixel, state);
        int main = DrawKey(DrawOp.Draw, PixelKind.Main, -1);
        if (_lone == start - 1 && draws > 0)
        {
            ref DrawRange last = ref _draws[draws - 1];
            if (last.Key == main && last.Start == _lone)
            {
                stream[_lone] = new StateRef { State = (uint)_empty, TextScale = 0 };
                _joins++;
                PixelSpace alone = pixel == PixelKind.Main ? space : PixelSpace.Stated;
                if (draws > 1 && _draws[draws - 2].Key == (main | SpaceKey(alone)))
                {
                    draws--;
                }
                else
                {
                    last.Key = main | SpaceKey(alone);
                    last.Space = alone;
                }
            }
        }

        return AddToDraw(draws, start, pixel, layer, space);
    }

    private PixelSpace SpaceOf(PixelKind pixel, int state) => _unevenStates[state] ? UnevenOrStandIn(pixel) : PixelSpace.Stated;

    // Until the driver is done with the shader, the command is drawn with the one of even scales, which smooths the edges by the transform's
    // mean scale: the draw does not stop, and the window draws again when the shader is ready. A captured list stays as it is.
    private PixelSpace UnevenOrStandIn(PixelKind pixel)
    {
        if (_resources!.Uneven.IsReady(pixel))
        {
            return PixelSpace.Uneven;
        }

        _drewEven |= !_capturing;
        return PixelSpace.Stated;
    }

    private static int SpaceKey(PixelSpace space) =>
        space switch
        {
            PixelSpace.Plain => 0,
            PixelSpace.Stated => StatedKey,
            _ => StatedKey | UnevenKey,
        };

    private static int ShaderOf(PixelKind pixel, PixelSpace space) => (int)pixel + ((int)space * QuadShaderBytecode.PixelKinds);

    // Whether a transform scales more along one direction than along another, by more than a thousandth of the scale: it is then not
    // a turn or a mirror image with one scale, whose two axes are as long as each other and at a right angle.
    private static bool IsUneven(in Matrix3x2 m)
    {
        float turned = MathF.Abs(m.M11 - m.M22) + MathF.Abs(m.M12 + m.M21);
        float mirrored = MathF.Abs(m.M11 + m.M22) + MathF.Abs(m.M12 - m.M21);
        return MathF.Min(turned, mirrored) > 1e-3f * (MathF.Abs(m.M11) + MathF.Abs(m.M12));
    }

    // The empty state: no transform, no rectangle, no clip; a span of 1.
    private static void WriteEmptyState(Span<Vector4> rows, int index)
    {
        int row = index * StateRows;
        rows[row] = new Vector4(1, 0, 0, 1);
        rows[row + 1] = new Vector4(0, 0, 1, 0);
        rows[row + 2] = new Vector4(float.NegativeInfinity, float.NegativeInfinity, float.PositiveInfinity, float.PositiveInfinity);
    }

    private static int DrawKey(DrawOp op, PixelKind pixel, int layer) => (int)op | ((int)pixel << 4) | ((layer + 1) << 12);

    // The state of the instance `i`, and its text scale (0 for a composite in physical pixels), for the stated vertex shader.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Stated<TMode>(Span<StateRef> stream, int i, int state, float textScale)
        where TMode : struct, IListMode
    {
        if (TMode.States && state >= 0)
        {
            stream[i] = new StateRef { State = (uint)state, TextScale = textScale };
        }
    }

    // A scope of the list being written, and the state (its slot and its record) and the text scale outside it.
    private void PushScope(int scope, bool isState, int state, int record, float textScale)
    {
        if (scope == _scopeIsState.Length)
        {
            Array.Resize(ref _scopeIsState, scope * 2);
            Array.Resize(ref _savedStates, scope * 2);
            Array.Resize(ref _savedRecords, scope * 2);
            Array.Resize(ref _savedTextScales, scope * 2);
        }

        _scopeIsState[scope] = isState;
        _savedStates[scope] = state;
        _savedRecords[scope] = record;
        _savedTextScales[scope] = textScale;
    }

    // The state stream, mapped for the instances.
    private Span<StateRef> MapStream(int bound)
    {
        D3D11_MAPPED_SUBRESOURCE mapped;
        HResults.ThrowIfFailed(
            _context->Map((ID3D11Resource*)_stateStream, 0, D3D11_MAP.D3D11_MAP_WRITE_DISCARD, 0, &mapped),
            "ID3D11DeviceContext::Map"
        );
        _streamMapped = true;
        return new Span<StateRef>(mapped.pData, bound);
    }

    // The rows of the state `index`, as VSStated and BeginState read them; returns the index. Inside a layer, the clips around its
    // group (fewer groups than `floor`) are left out: the layer's composite applies them, once to the children as one.
    private int WriteState(Span<Vector4> rows, int index, in StateCommand state, ReadOnlySpan<ClipCommand> clips, int floor)
    {
        Matrix3x2 m = state.Transform;
        int row = index * StateRows;
        int count = 0;
        bool uneven = IsUneven(m);
        foreach (ClipCommand clip in clips)
        {
            count += clip.Groups >= floor ? 1 : 0;
        }

        rows[row] = new Vector4(m.M11, m.M12, m.M21, m.M22);
        rows[row + 1] = new Vector4(m.M31, m.M32, MathF.Sqrt(MathF.Abs(m.GetDeterminant())), count);
        rows[row + 2] = state.ClipRect;
        row += 3;
        foreach (ClipCommand clip in clips)
        {
            if (clip.Groups < floor)
            {
                continue;
            }

            Matrix3x2 inverse = clip.Inverse;
            uneven |= IsUneven(inverse);
            rows[row] = new Vector4(inverse.M11, inverse.M12, inverse.M21, inverse.M22);
            rows[row + 1] = new Vector4(inverse.M31, inverse.M32, clip.Scale, 0);
            rows[row + 2] = new Vector4(clip.X, clip.Y, clip.Width, clip.Height);
            rows[row + 3] = Radii(clip.Radii);
            row += 4;
        }

        _unevenStates[index] = uneven;
        return index;
    }

    // The start or the end of a layer at the instance `start`, ending the draw before it.
    private int AddOp(int draws, int start, DrawOp op, int layer, Vector4 bounds) =>
        AddRange(
            draws,
            start,
            new DrawRange
            {
                Start = start,
                Op = op,
                Layer = layer,
                Bounds = bounds,
                Key = DrawKey(op, PixelKind.Main, layer),
            }
        );

    private int AddRange(int draws, int start, DrawRange range)
    {
        if (draws > 0 && _draws[draws - 1].Op == DrawOp.Draw)
        {
            ref DrawRange last = ref _draws[draws - 1];
            last.Count = start - last.Start;
        }

        if (draws == _draws.Length)
        {
            GrowDraws();
        }

        _draws[draws] = range;
        return draws + 1;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void GrowDraws() => Array.Resize(ref _draws, _draws.Length * 2);

    // The textures of the app's images, before the frame's draws (design §5.0.4, "Passing them to the renderer"): a released slot's
    // texture is let go, then each queued image is uploaded. The renderers of the app's windows draw on one context, so the first that
    // draws does it for the others.
    private void UpdateImages(TextureCache images)
    {
        ImageTextures textures = ReferenceEquals(_imageTextures?.Images, images) ? _imageTextures! : TakeImageTextures(images);
        textures.LetReleasedGo();
        _images = textures.Textures;
        foreach (int slot in images.PendingUploads)
        {
            uint generation = images.GetSlot(slot, out int width, out int height, out byte[]? pixels);
            if (generation == 0 || pixels is null)
            {
                // Released before its upload.
                continue;
            }

            ref ImageTexture texture = ref _images[slot];
            if (texture.View is not null && texture.Generation == generation)
            {
                // The same image with new pixels, an animation's next frame: written into its texture, whose mipmaps are made
                // again (design §5.0.4, "Textures").
                fixed (byte* data = pixels)
                {
                    _context->UpdateSubresource((ID3D11Resource*)texture.Texture, 0, null, data, (uint)(width * 4), 0);
                }

                _context->GenerateMips(texture.View);
                ImageUploads++;
                continue;
            }

            textures.Release(ref texture);
            texture = CreateImageTexture(width, height, pixels);
            texture.Generation = generation;
            textures.Count++;
            ImageTexturesMade++;
            ImageUploads++;
        }

        images.TakeUploads();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private ImageTextures TakeImageTextures(TextureCache images)
    {
        LeaveImageTextures();
        return _imageTextures = _resources!.TakeImageTextures(images);
    }

    // What the images' owner released goes with the window that showed it last; the textures of the images the cache keeps stay on the
    // device for the other windows, and for the next one that opens (design §2.7, "別の窓へ移す時").
    private void LeaveImageTextures()
    {
        if (_imageTextures is not { } textures)
        {
            return;
        }

        _imageTextures = null;
        _images = [];
        textures.LetReleasedGo();
        _resources!.LeaveImageTextures(textures);
    }

    // An image's texture with its mipmaps: the pixels go to the top level, and GenerateMips makes the others, which needs a texture
    // the GPU can draw into (D3D11_RESOURCE_MISC_GENERATE_MIPS with the render target's binding, every level, MipLevels 0).
    private ImageTexture CreateImageTexture(int width, int height, byte[] pixels)
    {
        var description = new D3D11_TEXTURE2D_DESC
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 0,
            ArraySize = 1,
            Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
            SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
            Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT,
            BindFlags = (uint)(D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET),
            MiscFlags = (uint)D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_GENERATE_MIPS,
        };
        ID3D11Texture2D* texture;
        HRESULT result = _device->CreateTexture2D(&description, null, &texture);
        HResults.ThrowIfFailed(result, "ID3D11Device::CreateTexture2D", RemovedReason(result));
        ID3D11ShaderResourceView* view;
        result = _device->CreateShaderResourceView((ID3D11Resource*)texture, null, &view);
        if (result < 0)
        {
            _ = texture->Release();
            HResults.ThrowIfFailed(result, "ID3D11Device::CreateShaderResourceView", RemovedReason(result));
        }

        fixed (byte* data = pixels)
        {
            _context->UpdateSubresource((ID3D11Resource*)texture, 0, null, data, (uint)(width * 4), 0);
        }

        _context->GenerateMips(view);
        return new ImageTexture
        {
            Texture = texture,
            View = view,
            Width = width,
            Height = height,
        };
    }

    // The texture of an image the renderer draws into: one level, which the list draws scaled (design §13.1, "タブの一覧").
    private ImageTexture CreatePictureTexture(int width, int height)
    {
        var description = new D3D11_TEXTURE2D_DESC
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
            SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
            Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT,
            BindFlags = (uint)(D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET),
        };
        var made = new ImageTexture { Width = width, Height = height };
        HRESULT result = _device->CreateTexture2D(&description, null, &made.Texture);
        HResults.ThrowIfFailed(result, "ID3D11Device::CreateTexture2D", RemovedReason(result));
        result = _device->CreateRenderTargetView((ID3D11Resource*)made.Texture, null, &made.Target);
        string call = "ID3D11Device::CreateRenderTargetView";
        if (result >= 0)
        {
            call = "ID3D11Device::CreateShaderResourceView";
            result = _device->CreateShaderResourceView((ID3D11Resource*)made.Texture, null, &made.View);
        }

        if (result < 0)
        {
            ComReference.Release((IUnknown*)made.Target);
            _ = made.Texture->Release();
            HResults.ThrowIfFailed(result, call, RemovedReason(result));
        }

        return made;
    }

    [DoesNotReturn]
    [StackTraceHidden]
    private static void ThrowNoRenderTarget() =>
        throw new InvalidOperationException("The renderer has no render target since a resize failed; dispose it and create another.");

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void GrowInstances(int needed)
    {
        long bytes = (long)needed * sizeof(QuadInstance);
        if (bytes > BufferLimit)
        {
            throw new FrameTooLargeException("instance", bytes, BufferLimit);
        }

        // The state stream has an entry per instance and is smaller, so the instances' limit bounds both. The new buffers are made
        // before the old ones are let go: a failure to make one (out of memory, a device lost) releases only what it made and keeps
        // the fields as they were, so no buffer is released twice (Issue #1157).
        int capacity = (int)Math.Min(Math.Max(needed, (long)_instanceCapacity * 2), BufferLimit / sizeof(QuadInstance));
        ID3D11Buffer* instances = null;
        try
        {
            instances = CreateBuffer(_device, capacity * sizeof(QuadInstance), D3D11_BIND_FLAG.D3D11_BIND_VERTEX_BUFFER);
            ID3D11Buffer* stream = CreateBuffer(_device, capacity * sizeof(StateRef), D3D11_BIND_FLAG.D3D11_BIND_VERTEX_BUFFER);
            ComReference.Release((IUnknown*)_instances);
            ComReference.Release((IUnknown*)_stateStream);
            _instances = instances;
            _stateStream = stream;
            _instanceCapacity = capacity;
        }
        catch (InvalidOperationException exception) when (exception.HResult == E.E_OUTOFMEMORY)
        {
            // The old buffers stay, so the next frame that fits draws, and a larger one tries to grow again.
            ComReference.Release((IUnknown*)instances);
            throw new FrameTooLargeException("instance", (long)capacity * sizeof(QuadInstance), exception);
        }
        catch
        {
            ComReference.Release((IUnknown*)instances);
            throw;
        }
    }

    // Grows every buffer a list writes before the target is cleared: one that cannot grow leaves the target as it was and no buffer
    // mapped. A run of glyphs is one command and one instance per glyph, so the commands and the glyphs bound the instances.
    private void Reserve(DisplayList list)
    {
        int bound = InstancesOf(list);
        if (list.Paths.Length > 0)
        {
            bound += ReservePaths(list);
        }

        if (bound > _instanceCapacity)
        {
            GrowInstances(bound);
        }

        if (list.StateCount > 0)
        {
            _stateRows.Reserve(_device, StateRowsOf(list), BufferLimit, "state");
        }

        if (list.ShapeCount > 0)
        {
            _shapeRows.Reserve(_device, list.ShapeCount * ShapeRows, BufferLimit, "shape");
        }

        if (list.BrushRowCount > 0)
        {
            _brushRows.Reserve(_device, list.BrushRowCount, BufferLimit, "brush");
        }
    }

    // Gives the paths of a list their cells and returns the number of them, an instance each.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int ReservePaths(DisplayList list)
    {
        PathCellBuilder builder = PathCellBuilder.Shared;
        builder.Prepare(list);
        if (builder.CellCount > 0)
        {
            _pathEdges.Reserve(_device, Math.Max(builder.EdgeCount, 64), BufferLimit, "path");
        }

        return builder.CellCount;
    }

    // The number of cells of a list's paths, each an instance; ReservePaths gave them.
    private static int PathCellsOf(DisplayList list, out int edges)
    {
        int count = 0;
        edges = 0;
        foreach (ref readonly PathRecord record in list.Paths)
        {
            count += record.MostQuads;
            edges += record.Cells is null ? 0 : record.Cells.Edges.Length;
        }

        return count;
    }

    // Writes the edges of a list's paths, those of a path drawn many times once.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void WritePathEdges(DisplayList list, int bound)
    {
        long upload = ++_pathUploads;
        Span<Vector4> rows = _pathEdges.Map(_context, bound);
        int used = 0;
        foreach (ref readonly PathRecord record in list.Paths)
        {
            if (record.Cells is { } cells && cells.Upload != upload)
            {
                cells.Upload = upload;
                cells.UploadStart = used;
                cells.Edges.CopyTo(rows[used..]);
                used += cells.Edges.Length;
            }
        }

        _pathEdges.Unmap(_context);
    }

    // The instances of a path, one a cell, and its three rows, as QuadShaders' VSPath and PSPath read them. Returns the next instance.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int WritePath<TMode>(
        ref DisplayListReader reader,
        Span<QuadInstance> destination,
        int i,
        Span<Vector4> rows,
        int row,
        ref int draws,
        float alpha,
        Vector4 move,
        Span<StateRef> stream,
        int state,
        in Vector4 target
    )
        where TMode : struct, IListMode
    {
        PathCommand command = reader.ReadPath();
        ref readonly PathRecord record = ref command.Record;
        if (record.Form != PathForm.Cells)
        {
            return WritePainted<TMode>(
                record,
                command.Index,
                command.Color,
                destination,
                i,
                rows,
                row,
                ref draws,
                alpha,
                move,
                stream,
                state,
                target
            );
        }

        if (record.Cells is not { } cells || cells.Cells.IsEmpty)
        {
            return i;
        }

        draws = TMode.States && state >= 0 ? AddToStated(draws, i, PixelKind.Path, stream, state) : AddToDraw(draws, i, PixelKind.Path);
        rows[row] = PathPlace(record, cells, command.Scale, move);
        rows[row + 1] = new Vector4(BrushRow(record.Brush), 0, 0, 0);
        rows[row + 2] = record.Box - new Vector4(move.X, move.Y, 0, 0);
        uint color = Faded<TMode>(record.Brush >= 0 ? Opaque : command.Color, alpha);
        return WriteCells<TMode>(cells, color, destination, i, row, stream, state);
    }

    // The composite of a layer cut to a path (row R5): the path's cells, whose pixels take the layer's texel times the path's coverage.
    // `corner` is the layer's top left in the target.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int WriteLayerPath<TMode>(
        DisplayList list,
        in GroupState group,
        Span<QuadInstance> destination,
        int i,
        Span<Vector4> rows,
        int row,
        ref int draws,
        float alpha,
        Vector4 move,
        Vector2 corner,
        Span<StateRef> stream,
        int state
    )
        where TMode : struct, IListMode
    {
        ref readonly PathRecord record = ref list.Paths[group.Path];
        PathCells cells = record.Cells!;
        draws = AddToDraw(draws, i, PixelKind.Path, group.Layer, TMode.States && state >= 0 ? SpaceOf(PixelKind.Path, state) : PixelSpace.Plain);
        rows[row] = PathPlace(record, cells, list.Scale, move);
        rows[row + 1] = new Vector4(LayerPaint, corner.X, corner.Y, 0);
        rows[row + 2] = default;
        uint color = Faded<TMode>(new Color(255, 255, 255, (byte)MathF.Round(255 * group.Alpha)), alpha);
        return WriteCells<TMode>(cells, color, destination, i, row, stream, state);
    }

    // The shadow of a path (design §5.0, "How the shadow of a path is drawn"): the shape is drawn into a layer, which is blurred along its
    // rows into a second one and down its columns into a third, whose pixels Blur.Step physical ones wide; and the last is drawn around
    // the shape and not in it. The layers hold what shows in the target. Returns the next instance.
    // One body serves every list, written as the scoped list's: a list without states or groups gives no state (-1) and an alpha of 1, and
    // a copy for each kind of list was about 10 KB more in every app.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int WritePathShadow(
        in PathShadowCommand command,
        in ShadowPlace place,
        float scale,
        Span<QuadInstance> destination,
        int i,
        Span<Vector4> rows,
        int row,
        ref int draws,
        float alpha,
        Span<StateRef> stream
    )
    {
        ref readonly PathRecord shape = ref command.Shape;
        ref readonly PathRecord cast = ref command.Cast;
        PathBlur blur = command.Shadow.Blur;
        if (shape.Cells is not { Cells.IsEmpty: false } cells || cast.Cells is not { Cells.IsEmpty: false } castCells)
        {
            return i;
        }

        // What shows of the shadow, and the part of the shape that reaches it, with a pixel around each for the smoothed edges and for the
        // four pixels that are read when the picture is stretched. Both are on whole pixels of the picture.
        float smaller = 1f / blur.Step;
        Vector4 box = PathShadowPainter.BoxOf(cast, scale, place.Transform);
        Vector4 shown = PathShadowPainter.Overlap(place.Seen, box + new Vector4(-blur.Reach - Vector2.One, blur.Reach.X + 1, blur.Reach.Y + 1));
        shown = PathShadowPainter.Outward(shown * smaller, 1, 1);
        int across = PathBlur.Taps(blur.Across, out float acrossRate);
        int down = PathBlur.Taps(blur.Down, out float downRate);
        float aside = (down + 1) * MathF.Abs(blur.Shear);
        Vector4 drawn = PathShadowPainter.Overlap(
            PathShadowPainter.Outward(box * smaller, 1, 1),
            PathShadowPainter.Outward(shown, across + aside + 1, down + 1)
        );
        if (PathShadowPainter.IsEmpty(shown) || PathShadowPainter.IsEmpty(drawn) || !float.IsFinite(Vector4.Dot(drawn, Vector4.One)))
        {
            return i;
        }

        bool blurred = across > 0 || down > 0;
        Vector4 between = PathShadowPainter.Outward(new Vector4(shown.X, drawn.Y, shown.Z, drawn.W), aside, 0);
        int picture = Acquire(drawn);
        int first = blurred && picture >= 0 ? Acquire(between) : -1;
        int last = blurred && first >= 0 ? Acquire(shown) : -1;
        if (picture < 0 || (blurred && last < 0))
        {
            // The pool is full: the shadow is left out.
            Return(picture);
            Return(first);
            return i;
        }

        bool stated = place.State >= 0;
        draws = AddOp(draws, i, DrawOp.BeginLayer, picture, Sized(drawn));
        draws = AddToDraw(draws, i, PixelKind.Path, space: stated ? SpaceOf(PixelKind.Path, place.PictureState) : PixelSpace.Plain);
        rows[row] = PathPlace(cast, castCells, scale, default);
        if (!stated)
        {
            rows[row] = new Vector4((rows[row].X * smaller) - drawn.X, (rows[row].Y * smaller) - drawn.Y, rows[row].Z * smaller, rows[row].W);
        }

        rows[row + 1] = new Vector4(-1, 0, 0, 0);
        rows[row + 2] = default;
        i = WriteCells<ScopedList>(castCells, Opaque.Packed, destination, i, row, stream, place.PictureState);
        draws = AddOp(draws, i, DrawOp.EndLayer, picture, default);
        row += 3;
        Vector4 held = drawn;
        if (blurred)
        {
            var along = new Vector4(1, 0, acrossRate, across);
            i = WriteBlur(along, drawn, picture, between, first, destination, i, rows, row, ref draws);
            along = new Vector4(blur.Shear, 1, downRate, down);
            i = WriteBlur(along, between, first, shown, last, destination, i, rows, row + 2, ref draws);
            row += 4;
            held = shown;
            Return(picture);
            Return(first);
            picture = last;
        }

        draws = AddToDraw(draws, i, PixelKind.Path, picture, stated ? SpaceOf(PixelKind.Path, place.State) : PixelSpace.Plain);
        Vector2 texel = _layers.Texel(picture);
        rows[row] = PathPlace(shape, cells, scale, place.Move);
        Vector2 corner = new Vector2((place.Target.X * smaller) - held.X, (place.Target.Y * smaller) - held.Y) * texel;
        rows[row + 1] = new Vector4(ShadowPaint, corner.X, corner.Y, 0);
        rows[row + 2] = new Vector4(texel * smaller, 0, 0);
        i = WriteAround(command, scale, Faded<ScopedList>(command.Color, alpha), destination, i, row, stream, place.State);
        Return(picture);
        return i;

        int Acquire(Vector4 bounds) => _layers.Acquire(_device, (int)(bounds.Z - bounds.X), (int)(bounds.W - bounds.Y));

        void Return(int layer)
        {
            if (layer >= 0)
            {
                _layers.Return(layer);
            }
        }
    }

    // One pass of a blur, as QuadShaders' PSBlur reads it: from the layer `source`, whose corners are `from`, into `layer`.
    private int WriteBlur(
        Vector4 along,
        Vector4 from,
        int source,
        Vector4 to,
        int layer,
        Span<QuadInstance> destination,
        int i,
        Span<Vector4> rows,
        int row,
        ref int draws
    )
    {
        draws = AddOp(draws, i, DrawOp.BeginLayer, layer, Sized(to));
        draws = AddToDraw(draws, i, PixelKind.Blur, source);
        rows[row] = along;
        rows[row + 1] = new Vector4(to.X - from.X, to.Y - from.Y, _layers.Texel(source).X, _layers.Texel(source).Y);
        destination[i++] = new QuadInstance
        {
            Rect = new Vector4(0, 0, to.Z - to.X, to.W - to.Y),
            Color = Opaque.Packed,
            Page = QuadInstance.SolidPage,
            Shape = (uint)row,
        };
        draws = AddOp(draws, i, DrawOp.EndLayer, layer, default);
        return i;
    }

    // The quads of a shadow around its shape: the shape's cells with edges, the spaces between the cells of each row, and what the shadow
    // reaches above and below them. The cells the shape covers whole are left out. They share their corners as a path's cells do.
    private static int WriteAround(
        in PathShadowCommand command,
        float scale,
        uint color,
        Span<QuadInstance> destination,
        int i,
        int row,
        Span<StateRef> stream,
        int state
    )
    {
        PathCells cells = command.Shape.Cells!;
        float unit = scale / cells.Scale;
        Vector2 low = (((command.Shadow.Low - command.Shape.Offset) / unit) - cells.Origin) / PathCells.Size;
        Vector2 high = (((command.Shadow.High - command.Shape.Offset) / unit) - cells.Origin) / PathCells.Size;
        float left = MathF.Min(low.X, 0);
        float right = MathF.Max(high.X, cells.Columns);
        if (low.Y < 0)
        {
            Add(ref i, destination, stream, left, low.Y, right - left, -low.Y);
        }

        ReadOnlySpan<PathCell> all = cells.Cells;
        int next = 0;
        for (int line = 0; line < cells.Rows; line++)
        {
            float at = left;
            for (; next < all.Length && all[next].Row == line; next++)
            {
                ref readonly PathCell cell = ref all[next];
                if (cell.Column > at)
                {
                    Add(ref i, destination, stream, at, line, cell.Column - at, 1);
                }

                at = cell.Column + cell.Columns;
                if (cell.Count > 0)
                {
                    Stated<ScopedList>(stream, i, state, 1);
                    destination[i++] = CellQuad(cells, cell, 0, PathCells.Size, color, row);
                }
            }

            if (right > at)
            {
                Add(ref i, destination, stream, at, line, right - at, 1);
            }
        }

        if (high.Y > cells.Rows)
        {
            Add(ref i, destination, stream, left, cells.Rows, right - left, high.Y - cells.Rows);
        }

        return i;

        void Add(ref int index, Span<QuadInstance> quads, Span<StateRef> states, float column, float line, float columns, float lines)
        {
            Stated<ScopedList>(states, index, state, 1);
            quads[index++] = new QuadInstance
            {
                Rect = new Vector4(column, line, columns, lines),
                Color = color,
                Page = OutsidePath,
                Shape = (uint)row,
            };
        }
    }

    private static Vector4 Sized(Vector4 box) => new(box.X, box.Y, box.Z - box.X, box.W - box.Y);

    // Where a path's cells are, how large their unit is, and how the inside is told (1 EvenOdd, 2 not smoothed).
    private static Vector4 PathPlace(in PathRecord record, PathCells cells, float scale, Vector4 move)
    {
        float unit = scale / cells.Scale;
        Vector2 origin = record.Offset + (cells.Origin * unit) - new Vector2(move.X, move.Y);
        int rule = (record.FillRule == FillRule.EvenOdd && !record.IsStroke ? 1 : 0) + (record.IsAliased ? 2 : 0);
        return new Vector4(origin, unit, rule);
    }

    private static int WriteCells<TMode>(
        PathCells cells,
        uint color,
        Span<QuadInstance> destination,
        int i,
        int row,
        Span<StateRef> stream,
        int state
    )
        where TMode : struct, IListMode
    {
        foreach (ref readonly PathCell cell in cells.Cells)
        {
            Stated<TMode>(stream, i, state, 1);
            destination[i++] = CellQuad(cells, cell, cell.Top, cell.Bottom, color, row);
        }

        return i;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static QuadInstance CellQuad(PathCells cells, in PathCell cell, int top, int bottom, uint color, int row) =>
        new()
        {
            // A cell with edges is a column wide, and has its height there instead. Eighths are exact, so the whole height ends at the next row's top.
            Rect = new Vector4(
                cell.Column,
                cell.Row + ((float)top / PathCells.Size),
                cell.Count > 0 ? (float)(bottom - top) / PathCells.Size : cell.Columns,
                cell.Backdrop
            ),
            Color = color,
            AtlasOrigin = (uint)(cells.UploadStart + cell.Start),
            Page = (uint)cell.Count,
            Shape = (uint)row,
        };

    // The states a list may write: its own, a copy of one for each layer that starts in it, each hole, and each shadow's picture, and the
    // empty one after them.
    private static int StatesOf(DisplayList list) => list.StateCount + list.GroupCount + list.Holes.Length + list.PathShadows.Length + 1;

    private static int StateRowsOf(DisplayList list) => StatesOf(list) * StateRows;

    // Where a shadow is drawn: the transform to physical pixels; the corners of what shows; the target, and the move of the commands into
    // it; and the states, or -1, its picture is drawn in and it is drawn in itself.
    private readonly struct ShadowPlace(Matrix3x2 transform, Vector4 seen, Vector4 target, Vector4 move, int pictureState, int state)
    {
        public readonly Matrix3x2 Transform = transform;
        public readonly Vector4 Seen = seen;
        public readonly Vector4 Target = target;
        public readonly Vector4 Move = move;
        public readonly int PictureState = pictureState;
        public readonly int State = state;
    }

    // The most instances a list writes: one a command, a glyph, a hole, and a pass of a shadow's blur.
    private static int InstancesOf(DisplayList list) =>
        list.CommandCount + list.GlyphCount + list.StretchedGlyphCount + list.Holes.Length + (list.PathShadows.Length * BlurPasses);

    // A range of the instance buffer drawn with one pixel shader and one blend state; or the start of a layer, which makes the
    // layer's texture the target, or its end, which makes its parent the target again (row R4c). A composite's draw names its layer.
    private struct DrawRange
    {
        public int Start;
        public int Count;
        public PixelKind Pixel;
        public DrawOp Op;
        public int Layer;
        public Vector4 Bounds;
        public int Key;
        public PixelSpace Space;
        public bool Cut;
        public bool Keep;

        public readonly bool Stated => Space != PixelSpace.Plain;
    }

    /// <summary>
    /// Whether the list being written has opacity groups, clips, or transforms: the instance loop and the writes are specialized for
    /// each (rows R4c and R4d).
    /// </summary>
    private interface IListMode
    {
        /// <summary>
        /// Gets a value indicating whether the list has opacity groups, clips, or transforms.
        /// </summary>
        static abstract bool Scoped { get; }

        /// <summary>
        /// Gets a value indicating whether the list has clips or transforms, which start states.
        /// </summary>
        static abstract bool States { get; }
    }

    // A list with no scope: no alpha, no layer, no state.
    private readonly struct PlainList : IListMode
    {
        public static bool Scoped => false;

        public static bool States => false;
    }

    // A list with opacity groups and no clip or transform.
    private readonly struct GroupList : IListMode
    {
        public static bool Scoped => true;

        public static bool States => false;
    }

    // A list with clips or transforms, and groups or not.
    private readonly struct ScopedList : IListMode
    {
        public static bool Scoped => true;

        public static bool States => true;
    }

    // What a DrawRange does.
    private enum DrawOp : byte
    {
        Draw,
        BeginLayer,
        EndLayer,
    }

    // An opacity group open while the instances are written: the alpha outside it, its own alpha, the target outside it, and its
    // layer (-1 when its alpha is given to its children).
    private struct GroupState
    {
        public float SavedAlpha;
        public float Alpha;
        public Vector4 SavedTarget;
        public int Layer;
        public Vector4 Bounds;
        public int Path;
        public bool Refused;
        public int SavedFloor;
        public int Record;
    }

    // A command's state and text scale, in the second vertex buffer beside its instance (row R4d).
    [StructLayout(LayoutKind.Sequential)]
    private struct StateRef
    {
        public uint State;
        public float TextScale;
    }
}
