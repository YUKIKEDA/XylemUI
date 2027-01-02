using System.Numerics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The picture of one popup over native views (design §5.0.6, "ポップアップの層の持ち方"): a transparent texture of the size of what the
/// popup draws, and the DirectComposition surface that shows it. What a surface is given shows with the tree's next commit, so the
/// picture, its place, and the backdrop around it change in one frame of the compositor, which a swap chain's present does not
/// promise (Microsoft Learn, "Basic concepts (DirectComposition)", "Transactional composition").
/// </summary>
/// <remarks>
/// A dialog's backdrop is one color wherever the dialog draws nothing. There, four visuals around the picture stretch a surface of
/// one pixel, which is copied from the picture's edge, so that both have the same color at every step of a fade.
/// </remarks>
internal sealed unsafe class PictureLayer : IDisposable
{
    // The sides lie on a grid, so that a popup that grows or moves a little keeps its surface; one that leaves it gets this much
    // room on each side.
    private const float Grid = 64;
    private const float Room = 2 * Grid;

    // A surface this many times larger than what it shows is made smaller, unless it has no more pixels than this.
    private const float MostWaste = 4;
    private const float SmallArea = 512 * 512;
    private const int Bands = 4;

    private readonly ID3D11Device* _device;
    private readonly IDCompositionSurfaceFactory* _factory;
    private readonly WindowComposition _composition;
    private readonly IDCompositionVisual*[] _bands = new IDCompositionVisual*[Bands];
    private IDCompositionVisual* _content;
    private ID3D11Texture2D* _texture;
    private IDCompositionSurface* _surface;
    private IDCompositionSurface* _bandSurface;
    private (int Width, int Height) _window;
    private bool _hasBackdrop;

    // Takes the visual's reference.
    private PictureLayer(ID3D11Device* device, IDCompositionSurfaceFactory* factory, WindowComposition composition, IDCompositionVisual* visual)
    {
        _device = device;
        _factory = factory;
        _composition = composition;
        Visual = visual;
    }

    /// <summary>Gets the visual that shows the picture and the backdrop around it.</summary>
    public IDCompositionVisual* Visual { get; private set; }

    /// <summary>Gets the view of the texture the popup is drawn into.</summary>
    public ID3D11RenderTargetView* Target { get; private set; }

    /// <summary>Gets the texture the popup is drawn into, for a copy of the frame.</summary>
    public ID3D11Texture2D* Texture => _texture;

    /// <summary>Gets the part of the window the picture covers, in physical pixels: left, top, width, and height.</summary>
    public Vector4 Region { get; private set; }

    /// <summary>
    /// Gets the pixel of the picture whose color is the backdrop's, from the picture's top left; <see langword="null"/> when there is
    /// no backdrop around the picture.
    /// </summary>
    public (int X, int Y)? BackdropPixel
    {
        get
        {
            if (!_hasBackdrop)
            {
                return null;
            }

            // The region reaches a pixel past what the popup draws on every side but those at the window's edge.
            return Region.X > 0 || Region.Y > 0 ? (0, 0)
                : Region.Z < _window.Width ? ((int)Region.Z - 1, 0)
                : Region.W < _window.Height ? (0, (int)Region.W - 1)
                : null;
        }
    }

    /// <summary>
    /// Makes a picture, which nothing shows yet.
    /// </summary>
    /// <param name="device">The Direct3D device, which the picture does not own.</param>
    /// <param name="factory">What makes the surfaces of the device, which the picture does not own.</param>
    /// <param name="composition">The tree, which makes the visuals and lets go of the surfaces replaced.</param>
    /// <param name="ink">What the popup draws: left, top, right, and bottom, in physical pixels.</param>
    /// <param name="hasBackdrop">Whether a backdrop of one color covers the window under it.</param>
    /// <param name="width">The window's width, in physical pixels.</param>
    /// <param name="height">The window's height, in physical pixels.</param>
    /// <returns>The picture; <see langword="null"/> when it could not be made.</returns>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    public static PictureLayer? TryCreate(
        ID3D11Device* device,
        IDCompositionSurfaceFactory* factory,
        WindowComposition composition,
        in Vector4 ink,
        bool hasBackdrop,
        int width,
        int height
    )
    {
        var picture = new PictureLayer(device, factory, composition, composition.NewVisual());
        picture._content = composition.NewVisual();
        if (
            picture.Visual is not null
            && picture._content is not null
            && picture.Visual->AddVisual(picture._content, BOOL.FALSE, null) >= 0
            && picture.TryFit(ink, hasBackdrop, width, height)
        )
        {
            return picture;
        }

        picture.Dispose();
        int removed = device->GetDeviceRemovedReason();
        HResults.ThrowIfFailed(removed, "IDCompositionSurfaceFactory::CreateSurface (popups)", removed);
        return null;
    }

    /// <summary>
    /// Gives the picture the place and the size for what the popup draws now; keeps its surface while that holds it. The texture must
    /// not be bound to the context.
    /// </summary>
    /// <param name="ink">What the popup draws: left, top, right, and bottom, in physical pixels.</param>
    /// <param name="hasBackdrop">Whether a backdrop of one color covers the window under it.</param>
    /// <param name="width">The window's width, in physical pixels.</param>
    /// <param name="height">The window's height, in physical pixels.</param>
    /// <returns><see langword="false"/> when Direct3D or DirectComposition refused it; the picture is then only good to dispose.</returns>
    public bool TryFit(in Vector4 ink, bool hasBackdrop, int width, int height)
    {
        bool resized = _window != (width, height);
        _window = (width, height);
        Vector4 least = Around(ink, 0);
        bool holds =
            _surface is not null
            && least.X >= Region.X
            && least.Y >= Region.Y
            && least.X + least.Z <= Region.X + Region.Z
            && least.Y + least.W <= Region.Y + Region.W
            && Region.X + Region.Z <= width
            && Region.Y + Region.W <= height;
        bool wastes = Region.Z * Region.W > MathF.Max(MostWaste * least.Z * least.W, SmallArea);
        bool remakes = !holds || wastes;
        if (remakes && !TryMake(_surface is null || holds ? least : Around(ink, Room)))
        {
            return false;
        }

        if (hasBackdrop == _hasBackdrop && !remakes && !resized)
        {
            return true;
        }

        _hasBackdrop = hasBackdrop;
        return TryPlaceBands();
    }

    /// <summary>
    /// Gives the surfaces what was drawn. It shows with the tree's next commit.
    /// </summary>
    /// <param name="context">The device's context.</param>
    /// <exception cref="InvalidOperationException">DirectComposition refused it.</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    public void Update(ID3D11DeviceContext* context)
    {
        Copy(context, _surface, null);
        if (BackdropPixel is var (x, y))
        {
            var pixel = new D3D11_BOX(x, y, 0, x + 1, y + 1, 1);
            Copy(context, _bandSurface, &pixel);
        }
    }

    /// <summary>
    /// Lets go of the picture. The compositor shows it until the tree's next commit; the caller takes the visual out before.
    /// </summary>
    public void Dispose()
    {
        ReleaseTexture();
        if (Visual is not null)
        {
            _ = Visual->RemoveAllVisuals();
        }

        for (int i = 0; i < Bands; i++)
        {
            ComReference.Release((IUnknown*)_bands[i]);
            _bands[i] = null;
        }

        ComReference.Release((IUnknown*)_content);
        ComReference.Release((IUnknown*)Visual);
        _composition.Retire((IUnknown*)_surface);
        _composition.Retire((IUnknown*)_bandSurface);
        _content = Visual = null;
        _surface = _bandSurface = null;
    }

    // The part of the window for what is drawn, with room around it: a pixel for the edges of curves, then out to the grid.
    private Vector4 Around(in Vector4 ink, float room)
    {
        if (ink.Z <= ink.X || ink.W <= ink.Y)
        {
            return new Vector4(0, 0, MathF.Min(Grid, _window.Width), MathF.Min(Grid, _window.Height));
        }

        float left = Math.Clamp(MathF.Floor((ink.X - room - 1) / Grid) * Grid, 0, _window.Width - 1);
        float top = Math.Clamp(MathF.Floor((ink.Y - room - 1) / Grid) * Grid, 0, _window.Height - 1);
        float right = Math.Clamp(MathF.Ceiling((ink.Z + room + 1) / Grid) * Grid, left + 1, _window.Width);
        float bottom = Math.Clamp(MathF.Ceiling((ink.W + room + 1) / Grid) * Grid, top + 1, _window.Height);
        return new Vector4(left, top, right - left, bottom - top);
    }

    private bool TryMake(in Vector4 region)
    {
        ReleaseTexture();
        _composition.Retire((IUnknown*)_surface);
        _surface = null;
        Region = region;
        var description = new D3D11_TEXTURE2D_DESC
        {
            Width = (uint)region.Z,
            Height = (uint)region.W,
            MipLevels = 1,
            ArraySize = 1,
            Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
            SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
            BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET,
        };
        ID3D11Texture2D* texture;
        if (_device->CreateTexture2D(&description, null, &texture) < 0)
        {
            return false;
        }

        _texture = texture;
        ID3D11RenderTargetView* target;
        if (_device->CreateRenderTargetView((ID3D11Resource*)texture, null, &target) < 0)
        {
            return false;
        }

        Target = target;
        _surface = NewSurface((uint)region.Z, (uint)region.W);
        return _surface is not null
            && _content->SetContent((IUnknown*)_surface) >= 0
            && _content->SetOffsetX(region.X) >= 0
            && _content->SetOffsetY(region.Y) >= 0;
    }

    // The backdrop above, below, left, and right of the picture, with no gap and no overlap; a side with none has no area.
    private bool TryPlaceBands()
    {
        if (_hasBackdrop && _bandSurface is null && !TryMakeBands())
        {
            return false;
        }

        if (_bandSurface is null)
        {
            return true;
        }

        float right = Region.X + Region.Z;
        float bottom = Region.Y + Region.W;
        return TryPlace(0, 0, 0, _window.Width, Region.Y)
            && TryPlace(1, 0, bottom, _window.Width, _window.Height - bottom)
            && TryPlace(2, 0, Region.Y, Region.X, Region.W)
            && TryPlace(3, right, Region.Y, _window.Width - right, Region.W);

        bool TryPlace(int band, float x, float y, float width, float height)
        {
            var stretch = new D2D_MATRIX_3X2_F
            {
                _11 = _hasBackdrop ? width : 0,
                _22 = _hasBackdrop ? height : 0,
                _31 = x,
                _32 = y,
            };
            return _bands[band]->SetTransform(&stretch) >= 0;
        }
    }

    private bool TryMakeBands()
    {
        _bandSurface = NewSurface(1, 1);
        if (_bandSurface is null)
        {
            return false;
        }

        for (int i = 0; i < Bands; i++)
        {
            IDCompositionVisual* band = _composition.NewVisual();
            _bands[i] = band;
            if (
                band is null
                || band->SetContent((IUnknown*)_bandSurface) < 0
                || band->SetBorderMode(DCOMPOSITION_BORDER_MODE.DCOMPOSITION_BORDER_MODE_HARD) < 0
                || band->SetBitmapInterpolationMode(DCOMPOSITION_BITMAP_INTERPOLATION_MODE.DCOMPOSITION_BITMAP_INTERPOLATION_MODE_NEAREST_NEIGHBOR)
                    < 0
                || Visual->AddVisual(band, BOOL.FALSE, null) < 0
            )
            {
                return false;
            }
        }

        return true;
    }

    private IDCompositionSurface* NewSurface(uint width, uint height)
    {
        IDCompositionSurface* surface;
        return
            _factory->CreateSurface(width, height, DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM, DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_PREMULTIPLIED, &surface)
            >= 0
            ? surface
            : null;
    }

    // Copies the texture, or a box of it, over a whole surface. BeginDraw gives a part of a texture that other surfaces may share, and
    // where that part starts; none of it keeps what the surface showed (Microsoft Learn, IDCompositionSurface::BeginDraw, "Remarks").
    private void Copy(ID3D11DeviceContext* context, IDCompositionSurface* surface, D3D11_BOX* box)
    {
        POINT offset;
        ID3D11Texture2D* shown;
        Check(surface->BeginDraw(null, __uuidof<ID3D11Texture2D>(), (void**)&shown, &offset), "IDCompositionSurface::BeginDraw");
        context->CopySubresourceRegion((ID3D11Resource*)shown, 0, (uint)offset.x, (uint)offset.y, 0, (ID3D11Resource*)_texture, 0, box);
        _ = shown->Release();
        Check(surface->EndDraw(), "IDCompositionSurface::EndDraw");
    }

    private void ReleaseTexture()
    {
        ComReference.Release((IUnknown*)Target);
        ComReference.Release((IUnknown*)_texture);
        Target = null;
        _texture = null;
    }

    private void Check(HRESULT result, string call) =>
        HResults.ThrowIfFailed(result, call, HResults.IsDeviceLost(result) ? _device->GetDeviceRemovedReason() : 0);
}
