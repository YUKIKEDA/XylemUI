using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// A picture the renderer draws over native views (design §5.0.6, "層"): a transparent swap chain of the window's size in a visual of
/// its own, for the popups after a list with a native view.
/// </summary>
internal sealed unsafe class PictureLayer : IDisposable
{
    private readonly ID3D11Device* _device;
    private IDXGISwapChain2* _swapChain;
    private (int Width, int Height) _size;

    // Takes the references.
    private PictureLayer(ID3D11Device* device, IDCompositionVisual* visual, IDXGISwapChain2* swapChain, int width, int height)
    {
        _device = device;
        Visual = visual;
        _swapChain = swapChain;
        _size = (width, height);
    }

    /// <summary>Gets the visual that shows the picture.</summary>
    public IDCompositionVisual* Visual { get; private set; }

    /// <summary>Gets the view of the buffer the next frame is drawn into.</summary>
    public ID3D11RenderTargetView* Target { get; private set; }

    /// <summary>
    /// Makes a picture, which nothing shows yet.
    /// </summary>
    /// <param name="device">The Direct3D device, which the picture does not own.</param>
    /// <param name="visual">A visual with no content; the picture releases it, also when it is not made.</param>
    /// <param name="width">The width, in physical pixels.</param>
    /// <param name="height">The height, in physical pixels.</param>
    /// <returns>The picture; <see langword="null"/> when it could not be made.</returns>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    public static PictureLayer? TryCreate(ID3D11Device* device, IDCompositionVisual* visual, int width, int height)
    {
        IDXGISwapChain2* swapChain = WindowComposition.TryCreateSwapChain(device, width, height, DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_PREMULTIPLIED, 0);
        var picture = new PictureLayer(device, visual, swapChain, width, height);
        if (swapChain is not null && visual->SetContent((IUnknown*)swapChain) >= 0 && picture.TryCreateTarget() >= 0)
        {
            return picture;
        }

        picture.Dispose();
        int removed = device->GetDeviceRemovedReason();
        HResults.ThrowIfFailed(removed, "IDXGIFactory2::CreateSwapChainForComposition (popups)", removed);
        return null;
    }

    /// <summary>
    /// Gives the picture the window's size; does nothing when it has it. Its buffer must not be bound to the context.
    /// </summary>
    /// <param name="width">The width, in physical pixels.</param>
    /// <param name="height">The height, in physical pixels.</param>
    /// <exception cref="InvalidOperationException">Direct3D could not make the buffers.</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    public void Resize(int width, int height)
    {
        if (_size == (width, height))
        {
            return;
        }

        ComReference.Release((IUnknown*)Target);
        Target = null;
        Check(_swapChain->ResizeBuffers(0, (uint)width, (uint)height, DXGI_FORMAT.DXGI_FORMAT_UNKNOWN, 0), "IDXGISwapChain::ResizeBuffers (popups)");
        Check(TryCreateTarget(), "ID3D11Device::CreateRenderTargetView (popups)");
        _size = (width, height);
    }

    /// <summary>
    /// Presents what was drawn. It takes the place of a frame the compositor has not shown yet, so that the picture does not stay
    /// behind the window's own, whose object is the one the frame clock waits on.
    /// </summary>
    /// <exception cref="InvalidOperationException">The present failed.</exception>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    public void Present() => Check(_swapChain->Present(0, 0), "IDXGISwapChain::Present (popups)");

    /// <summary>
    /// Returns the texture the frame is drawn into, with a reference the caller releases.
    /// </summary>
    /// <returns>The texture.</returns>
    /// <exception cref="InvalidOperationException">The swap chain gave none.</exception>
    public ID3D11Texture2D* Buffer()
    {
        ID3D11Texture2D* buffer;
        Check(_swapChain->GetBuffer(0, __uuidof<ID3D11Texture2D>(), (void**)&buffer), "IDXGISwapChain::GetBuffer (popups)");
        return buffer;
    }

    /// <summary>
    /// Releases the picture. The compositor shows it until the tree's next commit; the caller takes the visual out before.
    /// </summary>
    public void Dispose()
    {
        ComReference.Release((IUnknown*)Target);
        Target = null;
        if (Visual is not null)
        {
            _ = Visual->SetContent(null);
            _ = ((IUnknown*)Visual)->Release();
            Visual = null;
        }

        ComReference.Release((IUnknown*)_swapChain);
        _swapChain = null;
    }

    private HRESULT TryCreateTarget()
    {
        ID3D11Texture2D* buffer = null;
        ID3D11RenderTargetView* view = null;
        HRESULT result = _swapChain->GetBuffer(0, __uuidof<ID3D11Texture2D>(), (void**)&buffer);
        if (result >= 0)
        {
            result = _device->CreateRenderTargetView((ID3D11Resource*)buffer, null, &view);
            _ = buffer->Release();
        }

        Target = view;
        return result;
    }

    private void Check(HRESULT result, string call) =>
        HResults.ThrowIfFailed(result, call, HResults.IsDeviceLost(result) ? _device->GetDeviceRemovedReason() : 0);
}
