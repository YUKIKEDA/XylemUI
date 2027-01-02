using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace WebViewSpike;

// A native view of its own over the page, which shows a picture of the page while the page is drawn again (ZoomPage.Switch.cs, the
// method cover). Its transform is set as the page's is, so that both change in one commit of the window's tree.
internal sealed unsafe class CoverView : INativeView
{
    private IDCompositionVisual* _layer;
    private ID3D11Device* _device;
    private ID3D11DeviceContext* _context;
    private IDXGISwapChain1* _chain;

    public bool IsOpaque => false;

    public void Attached(nint layer, INativeViewSite site) => _layer = (IDCompositionVisual*)layer;

    public void Resized(int width, int height) { }

    public void Detached() => _layer = null;

    public void Refused() { }

    // Shows the PNG of a stream at a scale; the window's tree is committed by the caller.
    public string Show(IStream* png, float scale)
    {
        if (_layer == null)
        {
            return "no layer";
        }

        IWICImagingFactory* factory;
        Guid clsid = CLSID.CLSID_WICImagingFactory;
        Com.Check(
            CoCreateInstance(&clsid, null, (uint)CLSCTX.CLSCTX_INPROC_SERVER, __uuidof<IWICImagingFactory>(), (void**)&factory),
            "IWICImagingFactory"
        );
        _ = png->Seek(default, (uint)STREAM_SEEK.STREAM_SEEK_SET, null);
        IWICBitmapDecoder* decoder;
        Com.Check(factory->CreateDecoderFromStream(png, null, WICDecodeOptions.WICDecodeMetadataCacheOnDemand, &decoder), "CreateDecoderFromStream");
        IWICBitmapFrameDecode* frame;
        Com.Check(decoder->GetFrame(0, &frame), "GetFrame");
        IWICBitmapSource* source;
        Guid format = GUID.GUID_WICPixelFormat32bppPBGRA;
        Com.Check(WICConvertBitmapSource(&format, (IWICBitmapSource*)frame, &source), "WICConvertBitmapSource");
        uint width;
        uint height;
        _ = source->GetSize(&width, &height);
        byte[] pixels = new byte[width * height * 4];
        fixed (byte* data = pixels)
        {
            Com.Check(source->CopyPixels(null, width * 4, (uint)pixels.Length, data), "CopyPixels");
            Upload(data, width, height);
        }

        _ = source->Release();
        _ = frame->Release();
        _ = decoder->Release();
        _ = factory->Release();
        var matrix = new D2D_MATRIX_3X2_F { _11 = scale, _22 = scale };
        Com.Check(_layer->SetTransform(&matrix), "SetTransform (cover)");
        Com.Check(_layer->SetContent((IUnknown*)_chain), "SetContent (cover)");
        return $"{width}x{height}";
    }

    // Takes the picture out; the window's tree is committed by the caller.
    public void Hide()
    {
        if (_layer != null)
        {
            _ = _layer->SetContent(null);
        }

        if (_chain != null)
        {
            _ = _chain->Release();
            _chain = null;
        }
    }

    private void Upload(byte* data, uint width, uint height)
    {
        if (_device == null)
        {
            ID3D11Device* device;
            ID3D11DeviceContext* context;
            Com.Check(
                D3D11CreateDevice(
                    null,
                    D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE,
                    HMODULE.NULL,
                    (uint)D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                    null,
                    0,
                    D3D11.D3D11_SDK_VERSION,
                    &device,
                    null,
                    &context
                ),
                "D3D11CreateDevice (cover)"
            );
            _device = device;
            _context = context;
        }

        IDXGIDevice* dxgi;
        IDXGIAdapter* adapter;
        IDXGIFactory2* factory;
        Com.Check(_device->QueryInterface(__uuidof<IDXGIDevice>(), (void**)&dxgi), "IDXGIDevice");
        Com.Check(dxgi->GetAdapter(&adapter), "GetAdapter");
        Com.Check(adapter->GetParent(__uuidof<IDXGIFactory2>(), (void**)&factory), "IDXGIFactory2");
        var description = new DXGI_SWAP_CHAIN_DESC1
        {
            Width = width,
            Height = height,
            Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
            SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
            BufferUsage = DXGI.DXGI_USAGE_RENDER_TARGET_OUTPUT,
            BufferCount = 2,
            Scaling = DXGI_SCALING.DXGI_SCALING_STRETCH,
            SwapEffect = DXGI_SWAP_EFFECT.DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL,
            AlphaMode = DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_IGNORE,
        };
        IDXGISwapChain1* chain;
        Com.Check(factory->CreateSwapChainForComposition((IUnknown*)_device, &description, null, &chain), "CreateSwapChainForComposition (cover)");
        _chain = chain;
        ID3D11Texture2D* buffer;
        Com.Check(chain->GetBuffer(0, __uuidof<ID3D11Texture2D>(), (void**)&buffer), "GetBuffer (cover)");
        _context->UpdateSubresource((ID3D11Resource*)buffer, 0, null, data, width * 4, 0);
        _ = buffer->Release();
        Com.Check(chain->Present(0, 0), "Present (cover)");
        _ = factory->Release();
        _ = adapter->Release();
        _ = dxgi->Release();
    }
}
