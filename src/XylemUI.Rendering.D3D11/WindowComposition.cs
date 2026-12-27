using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The DirectComposition tree of a window (design §5.0.6 and §6.0.2, "Mica の描き方"). Under its root, back to front: a color behind
/// the frame, for a window that is not transparent; the frame, a composition swap chain; the native views, each in a layer of its
/// own; and over a list's native views, the picture of the popups after it, before their own native views. The DirectComposition device is bound to no Direct3D device, so the tree and the native views outlive a lost one: only the
/// swap chains are made again and put back (design §5.0.2, "デバイスの喪失からの復帰").
/// </summary>
internal sealed unsafe class WindowComposition : IDisposable
{
    // The backing is one pixel stretched past every side of the largest window, so no size message has to move it.
    private const float BackingSide = 65_536;

    // The layers over the frame, back to front: the native views, and the pictures over them, which _pictures has too.
    private readonly List<PlacedView> _views = [];
    private readonly List<PictureLayer> _pictures = [];
    private IDCompositionDesktopDevice* _device;
    private IDCompositionTarget* _target;
    private IDCompositionVisual* _root;
    private IDCompositionVisual* _frame;
    private IDCompositionVisual* _backing;
    private IDXGISwapChain2* _backingChain;

    /// <summary>
    /// Gets or sets a value indicating whether no picture over the native views can be made. A test seam, which the product never sets.
    /// </summary>
    internal static bool RefusePictures { get; set; }

    private WindowComposition(IDCompositionDesktopDevice* device)
    {
        _device = device;
    }

    /// <summary>Gets a value indicating whether native views have layers in the tree.</summary>
    public bool HasViews => _views.Count > 0;

    /// <summary>Gets the pictures of the popups over native views, back to front.</summary>
    public IReadOnlyList<PictureLayer> Pictures => _pictures;

    /// <summary>
    /// Gets or sets a value indicating whether a picture was let go since the flag was last taken back: Direct3D frees its buffers with
    /// the context's next flush after the commit.
    /// </summary>
    public bool HasReleasedPicture { get; set; }

    /// <summary>Gets a value indicating whether the tree changed since <see cref="Commit"/> last showed it.</summary>
    public bool IsChanged { get; private set; }

    /// <summary>
    /// Makes the tree of a window, with no picture in it yet.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <returns>The tree; <see langword="null"/> when DirectComposition could not make it, and then nothing of it is left.</returns>
    public static WindowComposition? TryCreate(HWND window)
    {
        IDCompositionDesktopDevice* device;
        if (DCompositionCreateDevice3(null, __uuidof<IDCompositionDesktopDevice>(), (void**)&device) < 0)
        {
            return null;
        }

        var composition = new WindowComposition(device);
        IDCompositionTarget* target;
        if (device->CreateTargetForHwnd(window, BOOL.TRUE, &target) >= 0)
        {
            composition._target = target;
            composition._root = composition.NewVisual();
            composition._frame = composition.NewVisual();
            if (
                composition._root is not null
                && composition._frame is not null
                && composition._root->AddVisual(composition._frame, BOOL.FALSE, null) >= 0
                && target->SetRoot(composition._root) >= 0
            )
            {
                return composition;
            }
        }

        composition.Dispose();
        return null;
    }

    /// <summary>
    /// Makes a swap chain for a layer of the tree. Microsoft Learn's page of <c>CreateSwapChainForComposition</c> requires
    /// <c>FLIP_SEQUENTIAL</c> and <c>STRETCH</c>.
    /// </summary>
    /// <param name="device">The Direct3D device.</param>
    /// <param name="width">The width, in physical pixels.</param>
    /// <param name="height">The height, in physical pixels.</param>
    /// <param name="alpha">How the compositor takes the alpha: premultiplied for a transparent layer, ignored for an opaque one.</param>
    /// <param name="flags">The swap chain's flags.</param>
    /// <returns>The swap chain, which the caller releases; <see langword="null"/> when it could not be made.</returns>
    public static IDXGISwapChain2* TryCreateSwapChain(ID3D11Device* device, int width, int height, DXGI_ALPHA_MODE alpha, uint flags)
    {
        IDXGIDevice* dxgiDevice = null;
        IDXGIAdapter* adapter = null;
        IDXGIFactory2* factory = null;
        IDXGISwapChain1* swapChain1 = null;
        try
        {
            if (
                device->QueryInterface(__uuidof<IDXGIDevice>(), (void**)&dxgiDevice) < 0
                || dxgiDevice->GetAdapter(&adapter) < 0
                || adapter->GetParent(__uuidof<IDXGIFactory2>(), (void**)&factory) < 0
            )
            {
                return null;
            }

            var description = new DXGI_SWAP_CHAIN_DESC1
            {
                Width = (uint)width,
                Height = (uint)height,
                Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
                BufferUsage = DXGI.DXGI_USAGE_RENDER_TARGET_OUTPUT,
                BufferCount = 2,
                Scaling = DXGI_SCALING.DXGI_SCALING_STRETCH,
                SwapEffect = DXGI_SWAP_EFFECT.DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL,
                AlphaMode = alpha,
                Flags = flags,
            };
            IDXGISwapChain2* swapChain;
            return
                factory->CreateSwapChainForComposition((IUnknown*)device, &description, null, &swapChain1) >= 0
                && swapChain1->QueryInterface(__uuidof<IDXGISwapChain2>(), (void**)&swapChain) >= 0
                ? swapChain
                : null;
        }
        finally
        {
            ComReference.Release((IUnknown*)swapChain1);
            ComReference.Release((IUnknown*)factory);
            ComReference.Release((IUnknown*)adapter);
            ComReference.Release((IUnknown*)dxgiDevice);
        }
    }

    /// <summary>
    /// Puts the frame's swap chain in the tree. It shows with the next <see cref="Commit"/>.
    /// </summary>
    /// <param name="swapChain">The swap chain.</param>
    /// <returns><see langword="false"/> when DirectComposition refused it.</returns>
    public bool TrySetFrame(IDXGISwapChain2* swapChain)
    {
        IsChanged = true;
        return _frame->SetContent((IUnknown*)swapChain) >= 0;
    }

    /// <summary>
    /// Shows a color where the frame does not cover the window, while a resize waits for its frame: what the background color of an
    /// opaque window's swap chain does (design §2.11.1, "画面に出る時期"), which a composition swap chain does not have.
    /// </summary>
    /// <param name="device">The Direct3D device.</param>
    /// <param name="context">The device's context.</param>
    /// <param name="color">The color, drawn opaque.</param>
    /// <exception cref="InvalidOperationException">Direct3D or DirectComposition could not make the color's layer.</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    public void SetBacking(ID3D11Device* device, ID3D11DeviceContext* context, Color color)
    {
        if (_backingChain is null)
        {
            _backingChain = TryCreateSwapChain(device, 1, 1, DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_IGNORE, 0);
            if (_backingChain is null)
            {
                int removed = device->GetDeviceRemovedReason();
                HResults.ThrowIfFailed(removed < 0 ? removed : E.E_FAIL, "IDXGIFactory2::CreateSwapChainForComposition (backing)", removed);
            }

            if (_backing is null)
            {
                AddBacking();
            }

            HResults.ThrowIfFailed(_backing->SetContent((IUnknown*)_backingChain), "IDCompositionVisual::SetContent (backing)");
            IsChanged = true;
        }

        ID3D11Texture2D* buffer = null;
        ID3D11RenderTargetView* view = null;
        try
        {
            HResults.ThrowIfFailed(_backingChain->GetBuffer(0, __uuidof<ID3D11Texture2D>(), (void**)&buffer), "IDXGISwapChain::GetBuffer (backing)");
            HResults.ThrowIfFailed(
                device->CreateRenderTargetView((ID3D11Resource*)buffer, null, &view),
                "ID3D11Device::CreateRenderTargetView (backing)"
            );
            float* rgba = stackalloc float[] { color.R / 255f, color.G / 255f, color.B / 255f, 1 };
            context->ClearRenderTargetView(view, rgba);
        }
        finally
        {
            ComReference.Release((IUnknown*)view);
            ComReference.Release((IUnknown*)buffer);
        }

        HRESULT result = _backingChain->Present(0, 0);
        HResults.ThrowIfFailed(result, "IDXGISwapChain::Present (backing)", HResults.IsDeviceLost(result) ? device->GetDeviceRemovedReason() : 0);
    }

    /// <summary>
    /// Returns a picture over the native views, at the window's size, for the frame being drawn: the one the last frame had, or a new
    /// one. <see cref="Place"/> puts it in the tree.
    /// </summary>
    /// <param name="index">Which picture it is, back to front: the next one after those of the frame so far.</param>
    /// <param name="device">The Direct3D device.</param>
    /// <param name="width">The window's width, in physical pixels.</param>
    /// <param name="height">The window's height, in physical pixels.</param>
    /// <returns>The picture; <see langword="null"/> when it could not be made.</returns>
    /// <exception cref="InvalidOperationException">Direct3D could not resize the picture.</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    public PictureLayer? TakePicture(int index, ID3D11Device* device, int width, int height)
    {
        if (index < _pictures.Count)
        {
            _pictures[index].Resize(width, height);
            return _pictures[index];
        }

        IDCompositionVisual* visual = RefusePictures ? null : NewVisual();
        PictureLayer? picture = visual is null ? null : PictureLayer.TryCreate(device, visual, width, height);
        if (picture is not null)
        {
            _pictures.Add(picture);
        }

        return picture;
    }

    /// <summary>
    /// Presents the pictures over the native views, after the frame's own present.
    /// </summary>
    /// <exception cref="InvalidOperationException">A present failed.</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    public void PresentPictures()
    {
        for (int i = 0; i < _pictures.Count; i++)
        {
            _pictures[i].Present();
        }
    }

    /// <summary>
    /// Gives the native views of a frame their layers, in the order the frame drew them, with the pictures between them, and lets go of
    /// the layers of those it did not draw. What changed shows with the next <see cref="Commit"/>; nothing is allocated when nothing
    /// changed.
    /// </summary>
    /// <param name="lists">The lists of the frame, back to front.</param>
    /// <param name="pictures">How many pictures the frame drew: each starts at the first list after one with a native view.</param>
    /// <exception cref="InvalidOperationException">DirectComposition could not make or place a layer.</exception>
    public void Place(ReadOnlySpan<DisplayList> lists, int pictures)
    {
        int count = 0;
        int placedPictures = 0;
        bool over = false;
        foreach (DisplayList list in lists)
        {
            if (over && placedPictures < pictures)
            {
                PictureLayer picture = _pictures[placedPictures++];
                int at = IndexOf(picture);
                if (at != count)
                {
                    BringPicture(picture, at, count);
                }

                count++;
                over = false;
            }

            over |= list.NativeViews.Length > 0;
            foreach (ref readonly NativeViewEntry entry in list.NativeViews)
            {
                int at = IndexOf(entry.View);
                if (at >= 0 && at < count)
                {
                    // A part drawn twice in a frame has one layer, at its first place.
                    continue;
                }

                if (at != count)
                {
                    Bring(entry.View, at, count);
                }

                PlacedView placed = _views[count++];
                if (placed.Left != entry.Left || placed.Top != entry.Top)
                {
                    HResults.ThrowIfFailed(placed.Layer->SetOffsetX(entry.Left), "IDCompositionVisual::SetOffsetX");
                    HResults.ThrowIfFailed(placed.Layer->SetOffsetY(entry.Top), "IDCompositionVisual::SetOffsetY");
                    (placed.Left, placed.Top) = (entry.Left, entry.Top);
                    IsChanged = true;
                }

                (int Width, int Height) size = ((int)MathF.Round(entry.Width), (int)MathF.Round(entry.Height));
                if (placed.Size != size)
                {
                    placed.Size = size;
                    Tell(entry.View, size, static (view, given) => view.Resized(given.Width, given.Height));
                    IsChanged = true;
                }
            }
        }

        while (_views.Count > count)
        {
            Remove(_views.Count - 1);
        }

        LetPicturesGo(pictures);
    }

    /// <summary>
    /// Shows the changes of the tree.
    /// </summary>
    /// <param name="wait">Whether to return only when the compositor took them.</param>
    /// <exception cref="InvalidOperationException">DirectComposition failed.</exception>
    public void Commit(bool wait)
    {
        IsChanged = false;
        HResults.ThrowIfFailed(((IDCompositionDevice2*)_device)->Commit(), "IDCompositionDevice2::Commit");
        if (wait)
        {
            HResults.ThrowIfFailed(((IDCompositionDevice2*)_device)->WaitForCommitCompletion(), "IDCompositionDevice2::WaitForCommitCompletion");
        }
    }

    /// <summary>
    /// Lets go of what is on the Direct3D device: the frame's swap chain, which the caller releases next, the backing's, and the
    /// pictures over the native views, which the next frame makes again. The tree and the native views stay.
    /// </summary>
    public void ReleaseSwapChains()
    {
        for (int i = _views.Count - 1; i >= 0; i--)
        {
            if (_views[i].Picture is not null)
            {
                Remove(i);
            }
        }

        LetPicturesGo(0);
        _ = _frame->SetContent(null);
        if (_backing is not null)
        {
            _ = _backing->SetContent(null);
        }

        _ = ((IDCompositionDevice2*)_device)->Commit();
        ComReference.Release((IUnknown*)_backingChain);
        _backingChain = null;
    }

    /// <summary>
    /// Tells the native views that their layers go, takes the tree off the window, and releases it.
    /// </summary>
    public void Dispose()
    {
        if (_device is null)
        {
            return;
        }

        while (_views.Count > 0)
        {
            Remove(_views.Count - 1);
        }

        LetPicturesGo(0);
        if (_target is not null)
        {
            _ = _target->SetRoot(null);
            _ = ((IDCompositionDevice2*)_device)->Commit();
        }

        ComReference.Release((IUnknown*)_backingChain);
        ComReference.Release((IUnknown*)_backing);
        ComReference.Release((IUnknown*)_frame);
        ComReference.Release((IUnknown*)_root);
        ComReference.Release((IUnknown*)_target);
        ComReference.Release((IUnknown*)_device);
        _backingChain = null;
        _backing = null;
        _frame = null;
        _root = null;
        _target = null;
        _device = null;
    }

    // Runs a part's code: an exception it throws is reported, so that the window still shows its frame.
    private static void Tell<T>(INativeView view, T value, Action<INativeView, T> call)
    {
        try
        {
            call(view, value);
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            ErrorReporting.Report(exception, ExceptionSource.Window);
        }
    }

    private IDCompositionVisual* NewVisual()
    {
        IDCompositionVisual2* visual;
        return ((IDCompositionDevice2*)_device)->CreateVisual(&visual) >= 0 ? (IDCompositionVisual*)visual : null;
    }

    // Adds the backing's visual under the frame. With no reference visual, insertAbove TRUE is below every sibling (Microsoft Learn,
    // IDCompositionVisual::AddVisual, "Remarks").
    private void AddBacking()
    {
        IDCompositionVisual* backing = NewVisual();
        if (backing is null)
        {
            throw new InvalidOperationException("IDCompositionDevice2::CreateVisual failed (backing).");
        }

        var stretch = new D2D_MATRIX_3X2_F
        {
            _11 = BackingSide,
            _22 = BackingSide,
            _31 = -BackingSide / 2,
            _32 = -BackingSide / 2,
        };
        HRESULT result = backing->SetTransform(&stretch);
        if (result >= 0)
        {
            result = backing->SetBitmapInterpolationMode(
                DCOMPOSITION_BITMAP_INTERPOLATION_MODE.DCOMPOSITION_BITMAP_INTERPOLATION_MODE_NEAREST_NEIGHBOR
            );
        }

        if (result >= 0)
        {
            result = _root->AddVisual(backing, BOOL.TRUE, null);
        }

        if (result < 0)
        {
            _ = ((IUnknown*)backing)->Release();
        }

        HResults.ThrowIfFailed(result, "IDCompositionVisual (backing)");
        _backing = backing;
    }

    // The place of the layer of a native view, or of a picture; -1 for none.
    private int IndexOf(object content)
    {
        for (int i = 0; i < _views.Count; i++)
        {
            if (ReferenceEquals(_views[i].Content, content))
            {
                return i;
            }
        }

        return -1;
    }

    // Puts a picture at a place of the order: right above the last native view before it.
    private void BringPicture(PictureLayer picture, int from, int to)
    {
        PlacedView placed;
        if (from >= 0)
        {
            placed = _views[from];
            _views.RemoveAt(from);
            HResults.ThrowIfFailed(_root->RemoveVisual(placed.Layer), "IDCompositionVisual::RemoveVisual (popups)");
        }
        else
        {
            placed = new PlacedView(picture, picture.Visual);
        }

        IDCompositionVisual* below = _views[to - 1].Layer;
        _views.Insert(to, placed);
        IsChanged = true;
        HResults.ThrowIfFailed(_root->AddVisual(placed.Layer, BOOL.TRUE, below), "IDCompositionVisual::AddVisual (popups)");
    }

    // Releases the pictures from an index on, which are in no place of the order any more.
    private void LetPicturesGo(int from)
    {
        for (int i = _pictures.Count - 1; i >= from; i--)
        {
            _pictures[i].Dispose();
            _pictures.RemoveAt(i);
            HasReleasedPicture = true;
        }
    }

    // Puts a part at a place of the order: the layer of a part the last frame drew elsewhere moves (`from` is where), and a new part
    // gets one. It goes right above the part before it, or above the frame.
    private void Bring(INativeView view, int from, int to)
    {
        PlacedView placed;
        if (from >= 0)
        {
            placed = _views[from];
            _views.RemoveAt(from);
            HResults.ThrowIfFailed(_root->RemoveVisual(placed.Layer), "IDCompositionVisual::RemoveVisual");
        }
        else
        {
            IDCompositionVisual* layer = NewVisual();
            if (layer is null)
            {
                throw new InvalidOperationException("IDCompositionDevice2::CreateVisual failed (native view).");
            }

            placed = new PlacedView(view, layer);
        }

        IDCompositionVisual* below = to == 0 ? _frame : _views[to - 1].Layer;
        _views.Insert(to, placed);
        IsChanged = true;
        HResults.ThrowIfFailed(_root->AddVisual(placed.Layer, BOOL.TRUE, below), "IDCompositionVisual::AddVisual");
        if (from < 0)
        {
            Tell(view, (nint)placed.Layer, static (part, layer) => part.Attached(layer));
        }
    }

    private void Remove(int at)
    {
        PlacedView placed = _views[at];
        _views.RemoveAt(at);
        IsChanged = true;
        if (placed.View is not { } view)
        {
            _ = _root->RemoveVisual(placed.Layer);
            return;
        }

        Tell(view, 0, static (part, _) => part.Detached());
        _ = _root->RemoveVisual(placed.Layer);
        _ = ((IUnknown*)placed.Layer)->Release();
    }

    // A native view with its layer, and the place and the size it has now; or a picture, which releases its layer itself.
    private sealed class PlacedView(object content, IDCompositionVisual* layer)
    {
        public object Content { get; } = content;

        public INativeView? View => Content as INativeView;

        public PictureLayer? Picture => Content as PictureLayer;

        public IDCompositionVisual* Layer { get; } = layer;

        public float Left { get; set; }

        public float Top { get; set; }

        public (int Width, int Height) Size { get; set; } = (-1, -1);
    }
}
