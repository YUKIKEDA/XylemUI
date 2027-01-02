using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The DirectComposition tree of a window (design §5.0.6 and §6.0.2, "Mica の描き方"). Under its root, back to front: a color behind
/// the frame, for a window that is not transparent; the frame, a composition swap chain; and the native views, each in a layer of its
/// own. The DirectComposition device is bound to no Direct3D device, so the tree and the native views outlive a lost one: only the
/// swap chains are made again and put back (design §5.0.2, "デバイスの喪失からの復帰"). It is the native views' site: a view that
/// changes its layer's content outside a frame has it committed then, and one that changes it while a frame is under way has it shown
/// with the frame's commit, so that no commit shows the layers before the frame's picture (Issue #2436).
/// </summary>
internal sealed unsafe class WindowComposition : IDisposable, INativeViewSite
{
    // The backing is one pixel stretched past every side of the largest window, so no size message has to move it.
    private const float BackingSide = 65_536;

    // The part of a zoom that is no change: a turn that moves changes the lengths of its matrix's rows by the rounding of its sines. Less
    // than half a pixel at the far edge of a view of 5,000.
    private const float ZoomStep = 1e-4f;

    private readonly List<PlacedView> _views = [];
    private IDCompositionDesktopDevice* _device;
    private IDCompositionTarget* _target;
    private HWND _window;
    private IDCompositionVisual* _root;
    private IDCompositionVisual* _frame;
    private IDCompositionVisual* _backing;
    private IDXGISwapChain2* _backingChain;
    private bool _inFrame;
    private bool _asked;

    private WindowComposition(IDCompositionDesktopDevice* device)
    {
        _device = device;
    }

    /// <summary>Gets a value indicating whether native views have layers in the tree.</summary>
    public bool HasViews => _views.Count > 0;

    /// <summary>Gets a value indicating whether the tree changed since <see cref="Commit"/> last showed it.</summary>
    public bool IsChanged { get; private set; }

    /// <summary>Gets the number of commits so far, for the tests of when the tree is committed.</summary>
    internal int Commits { get; private set; }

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

        var composition = new WindowComposition(device) { _window = window };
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
    /// Gives the native views of a frame their layers, in the order the frame drew them, and lets go of the layers of those it did not
    /// draw. What changed shows with the next <see cref="Commit"/>; nothing is allocated when nothing changed.
    /// </summary>
    /// <param name="lists">The lists of the frame, back to front.</param>
    /// <exception cref="InvalidOperationException">DirectComposition could not make or place a layer.</exception>
    public void Place(ReadOnlySpan<DisplayList> lists)
    {
        int count = 0;
        foreach (DisplayList list in lists)
        {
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
                IsChanged |= placed.Layer.Place(list, entry);
                float zoom = NativeViewLayer.ZoomOf(list, entry);
                if (!(MathF.Abs(placed.Zoom - zoom) <= ZoomStep * zoom))
                {
                    placed.Zoom = zoom;
                    Tell(entry.View, zoom, static (view, given) => view.Zoomed(given));
                }

                (int Width, int Height, float Scale) size = ((int)MathF.Round(entry.Width), (int)MathF.Round(entry.Height), list.Scale);
                if (placed.Size != size)
                {
                    placed.Size = size;
                    Tell(entry.View, size, static (view, given) => view.Resized(given.Width, given.Height, given.Scale));
                    IsChanged = true;
                }
            }
        }

        while (_views.Count > count)
        {
            Remove(_views.Count - 1);
        }
    }

    /// <summary>
    /// Tells the tree that a frame is under way: from its drawing to its present, a native view's changed content waits for the frame's
    /// commit (<see cref="INativeViewSite.ContentChanged"/>).
    /// </summary>
    public void BeginFrame() => _inFrame = true;

    /// <summary>
    /// Tells the tree that the frame was presented, or shows nothing: a native view's changed content is committed at once again. A
    /// view that asked while the frame was under way is committed now when the frame did not commit, as one dropped for its size does
    /// not: nothing of that frame is placed, so the commit shows only what the views changed.
    /// </summary>
    /// <exception cref="InvalidOperationException">DirectComposition failed.</exception>
    public void EndFrame()
    {
        _inFrame = false;
        if (_asked && _device is not null)
        {
            Commit(wait: false);
        }
    }

    /// <summary>
    /// Gets or sets what the window's native views call when their cursor changes (<see cref="IRenderTarget.UseNativeCursor"/>).
    /// </summary>
    internal Action? NativeCursorChanged { get; set; }

    /// <inheritdoc/>
    nint INativeViewSite.Window => _window;

    /// <inheritdoc/>
    void INativeViewSite.CursorChanged()
    {
        UiThread.VerifyAccess();
        if (_device is not null)
        {
            NativeCursorChanged?.Invoke();
        }
    }

    /// <inheritdoc/>
    void INativeViewSite.ContentChanged()
    {
        UiThread.VerifyAccess();
        if (_device is null)
        {
            return;
        }

        if (_inFrame)
        {
            IsChanged = true;
            _asked = true;
            return;
        }

        Commit(wait: false);
    }

    /// <inheritdoc/>
    void INativeViewSite.SetContentScale(INativeView view, float scale)
    {
        UiThread.VerifyAccess();
        if (_device is not null && IndexOf(view) is >= 0 and int at && _views[at].Layer.SetContentScale(scale))
        {
            ((INativeViewSite)this).ContentChanged();
        }
    }

    /// <summary>
    /// Shows the changes of the tree.
    /// </summary>
    /// <param name="wait">Whether to return only when the compositor took them.</param>
    /// <exception cref="InvalidOperationException">DirectComposition failed.</exception>
    public void Commit(bool wait)
    {
        IsChanged = false;
        _asked = false;
        Commits++;
        HResults.ThrowIfFailed(((IDCompositionDevice2*)_device)->Commit(), "IDCompositionDevice2::Commit");
        if (wait)
        {
            HResults.ThrowIfFailed(((IDCompositionDevice2*)_device)->WaitForCommitCompletion(), "IDCompositionDevice2::WaitForCommitCompletion");
        }
    }

    /// <summary>
    /// Lets go of what is on the Direct3D device: the frame's swap chain, which the caller releases next, and the backing's. The tree
    /// and the native views stay.
    /// </summary>
    public void ReleaseSwapChains()
    {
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

    private int IndexOf(INativeView view)
    {
        for (int i = 0; i < _views.Count; i++)
        {
            if (ReferenceEquals(_views[i].View, view))
            {
                return i;
            }
        }

        return -1;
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
            HResults.ThrowIfFailed(_root->RemoveVisual(placed.Layer.Outer), "IDCompositionVisual::RemoveVisual");
        }
        else
        {
            placed = new PlacedView(view, NativeViewLayer.Create((IDCompositionDevice2*)_device));
        }

        IDCompositionVisual* below = to == 0 ? _frame : _views[to - 1].Layer.Outer;
        _views.Insert(to, placed);
        IsChanged = true;
        HResults.ThrowIfFailed(_root->AddVisual(placed.Layer.Outer, BOOL.TRUE, below), "IDCompositionVisual::AddVisual");
        if (from < 0)
        {
            Tell(view, (Layer: (nint)placed.Layer.Content, Site: this), static (part, given) => part.Attached(given.Layer, given.Site));
        }
    }

    private void Remove(int at)
    {
        PlacedView placed = _views[at];
        _views.RemoveAt(at);
        IsChanged = true;
        Tell(placed.View, 0, static (view, _) => view.Detached());
        _ = _root->RemoveVisual(placed.Layer.Outer);
        placed.Layer.Dispose();
    }

    // A native view with its layer, and the size and the zoom it was told.
    private sealed class PlacedView(INativeView view, NativeViewLayer layer)
    {
        public INativeView View { get; } = view;

        public NativeViewLayer Layer { get; } = layer;

        public (int Width, int Height, float Scale) Size { get; set; } = (-1, -1, 0);

        public float Zoom { get; set; } = float.NaN;
    }
}
