using System.Numerics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Rendering.D3D11;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.E2E;

// A native view in the plain scene (design §5.0.6, row NV1; frames --view MODE): a red box of 300 x 200 in a scrolling area of
// 400 x 300 over the scene's rectangles. The window is moved to DirectComposition before the first frame in every mode, so the modes
// differ in the view alone:
// - "none" scrolls the area with no view in it.
// - "rest" has the view in an area that does not scroll.
// - "scroll" scrolls the area by 3 logical pixels each frame, and the view with it.
// - "turn" turns the area by a new angle each frame, with round corners, in a group of opacity 0.5 that draws behind the view: the
//   transform and the clips change each frame, and the window's picture has a hole for the view.
// The report has the frames that gave the view another place than the frame before (view_moves), and how many times the view was given
// a layer and a size (view_attached and view_sized), which the run checks.
internal sealed unsafe class ViewScene : INativeView, IDisposable
{
    private readonly string _mode;
    private readonly D3D11DeviceResources _device = D3D11DeviceResources.TryCreateHardware(featureLevel10: false)
        ?? D3D11DeviceResources.CreateOn(D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP, featureLevel10: false);

    private IDCompositionVisual* _layer;
    private IDXGISwapChain2* _content;
    private (float Left, float Top, Matrix3x2 Transform) _place;

    public ViewScene(string mode)
    {
        if (mode is not ("none" or "rest" or "scroll" or "turn"))
        {
            throw new ArgumentException($"No view scene is called {mode}: none, rest, scroll, or turn.", nameof(mode));
        }

        _mode = mode;
    }

    public bool IsOpaque => true;

    public int Attaches { get; private set; }

    public int Sizes { get; private set; }

    public int Moves { get; private set; }

    public void Draw(DisplayList list, int frame)
    {
        int phase = frame % 120;
        float offset = _mode is "rest" or "turn" ? 0 : 3 * (phase < 60 ? phase : 120 - phase);
        if (_mode == "turn")
        {
            list.PushOpacity(0.5f);
            list.PushTransform(Matrix3x2.CreateRotation(0.01f * phase, new Vector2(300, 250)));
        }

        list.PushClip(100, 100, 400, 300, new CornerRadii(_mode == "turn" ? 12 : 0));
        list.PushTransform(Matrix3x2.CreateTranslation(0, -offset));
        list.FillRect(100, 100, 400, 480, Color.FromRgb(0x404040));
        if (_mode != "none")
        {
            list.NativeView(this, 150, 150, 300, 200);
        }

        list.Pop();
        list.Pop();
        if (_mode == "turn")
        {
            list.Pop();
            list.Pop();
        }

        if (list.NativeViews.Length > 0)
        {
            NativeViewEntry entry = list.NativeViews[0];
            var place = (entry.Left, entry.Top, entry.State < 0 ? Matrix3x2.Identity : list.States[entry.State].Transform);
            Moves += place == _place ? 0 : 1;
            _place = place;
        }
    }

    // A scene checks that it measured what it says it measures (bench.mdc): the first place counts as a move.
    public void Check(int frames)
    {
        (int moves, int attaches) = _mode switch
        {
            "none" => (0, 0),
            "rest" => (1, 1),
            _ => (frames, 1),
        };
        if (Moves != moves || Attaches != attaches || Sizes != attaches)
        {
            throw new InvalidOperationException(
                $"--view {_mode}: {Moves} places, {Attaches} layers, and {Sizes} sizes in {frames} frames, not {moves}, {attaches}, and {attaches}."
            );
        }
    }

    public void Attached(nint layer, INativeViewSite site)
    {
        Attaches++;
        _layer = (IDCompositionVisual*)layer;
    }

    public void Resized(int width, int height, float scale)
    {
        Sizes++;
        ReleaseContent();
        _content = WindowComposition.TryCreateSwapChain(_device.Device, width, height, DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_IGNORE, 0);
        if (_content is null)
        {
            throw new InvalidOperationException("The view's swap chain could not be made.");
        }

        ID3D11Texture2D* buffer;
        ID3D11RenderTargetView* target;
        HResults.ThrowIfFailed(_content->GetBuffer(0, __uuidof<ID3D11Texture2D>(), (void**)&buffer), "IDXGISwapChain::GetBuffer (view)");
        HRESULT made = _device.Device->CreateRenderTargetView((ID3D11Resource*)buffer, null, &target);
        _ = buffer->Release();
        HResults.ThrowIfFailed(made, "ID3D11Device::CreateRenderTargetView (view)");
        float* red = stackalloc float[] { 1, 0, 0, 1 };
        _device.Context->ClearRenderTargetView(target, red);
        _ = target->Release();
        HResults.ThrowIfFailed(_content->Present(0, 0), "IDXGISwapChain::Present (view)");
        HResults.ThrowIfFailed(_layer->SetContent((IUnknown*)_content), "IDCompositionVisual::SetContent (view)");
    }

    public void Detached() => _layer = null;

    public void Refused() => throw new InvalidOperationException("The window could not move to DirectComposition.");

    // After the renderer, whose tree holds the content.
    public void Dispose()
    {
        ReleaseContent();
        _device.Dispose();
    }

    private void ReleaseContent()
    {
        if (_content is not null)
        {
            _ = _content->Release();
            _content = null;
        }
    }
}
