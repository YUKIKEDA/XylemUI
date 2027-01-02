using System.Diagnostics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.D3D_DRIVER_TYPE;
using static TerraFX.Interop.DirectX.D3D11_QUERY;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.DirectX.DXGI_ALPHA_MODE;
using static TerraFX.Interop.DirectX.DXGI_FORMAT;
using static TerraFX.Interop.DirectX.DXGI_MEMORY_SEGMENT_GROUP;
using static TerraFX.Interop.DirectX.DXGI_SCALING;
using static TerraFX.Interop.DirectX.DXGI_SWAP_EFFECT;
using static TerraFX.Interop.Windows.Windows;

namespace NativeViews;

/// <summary>The hardware D3D11 device of the spike, made as XylemUI's renderer makes it (BGRA support, for DirectComposition).</summary>
internal sealed unsafe class Gpu : IDisposable
{
    private readonly ID3D11Query* _disjoint;
    private readonly ID3D11Query* _begin;
    private readonly ID3D11Query* _end;
    private bool _timing;

    public Gpu()
    {
        ID3D11Device* device;
        ID3D11DeviceContext* context;
        D3D_FEATURE_LEVEL level;
        Native.Check(
            D3D11CreateDevice(
                null,
                D3D_DRIVER_TYPE_HARDWARE,
                HMODULE.NULL,
                (uint)D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                null,
                0,
                D3D11.D3D11_SDK_VERSION,
                &device,
                &level,
                &context
            ),
            "D3D11CreateDevice"
        );
        Device = device;
        Context = context;
        ID3D11DeviceContext1* context1;
        Native.Check(context->QueryInterface(__uuidof<ID3D11DeviceContext1>(), (void**)&context1), "ID3D11DeviceContext1");
        Context1 = context1;
        IDXGIDevice* dxgiDevice;
        Native.Check(device->QueryInterface(__uuidof<IDXGIDevice>(), (void**)&dxgiDevice), "IDXGIDevice");
        DxgiDevice = dxgiDevice;
        IDXGIAdapter* adapter;
        Native.Check(dxgiDevice->GetAdapter(&adapter), "GetAdapter");
        IDXGIAdapter3* adapter3;
        Native.Check(adapter->QueryInterface(__uuidof<IDXGIAdapter3>(), (void**)&adapter3), "IDXGIAdapter3");
        Adapter = adapter3;
        IDXGIFactory2* factory;
        Native.Check(adapter->GetParent(__uuidof<IDXGIFactory2>(), (void**)&factory), "IDXGIFactory2");
        Factory = factory;
        adapter->Release();

        ID3D11Query* query;
        var disjoint = new D3D11_QUERY_DESC { Query = D3D11_QUERY_TIMESTAMP_DISJOINT };
        Native.Check(device->CreateQuery(&disjoint, &query), "CreateQuery");
        _disjoint = query;
        var stamp = new D3D11_QUERY_DESC { Query = D3D11_QUERY_TIMESTAMP };
        Native.Check(device->CreateQuery(&stamp, &query), "CreateQuery");
        _begin = query;
        Native.Check(device->CreateQuery(&stamp, &query), "CreateQuery");
        _end = query;
    }

    public ID3D11Device* Device { get; }

    public ID3D11DeviceContext* Context { get; }

    public ID3D11DeviceContext1* Context1 { get; }

    public IDXGIDevice* DxgiDevice { get; }

    public IDXGIAdapter3* Adapter { get; }

    public IDXGIFactory2* Factory { get; }

    /// <summary>The GPU's local memory in use by this process, in bytes (IDXGIAdapter3::QueryVideoMemoryInfo).</summary>
    public long LocalMemory()
    {
        DXGI_QUERY_VIDEO_MEMORY_INFO info;
        return Adapter->QueryVideoMemoryInfo(0, DXGI_MEMORY_SEGMENT_GROUP_LOCAL, &info) < 0 ? -1 : (long)info.CurrentUsage;
    }

    /// <summary>The process's private bytes.</summary>
    public static long PrivateBytes()
    {
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        return process.PrivateMemorySize64;
    }

    /// <summary>Starts timing GPU work (one interval at a time).</summary>
    public void BeginTiming()
    {
        Context->Begin((ID3D11Asynchronous*)_disjoint);
        Context->End((ID3D11Asynchronous*)_begin);
        _timing = true;
    }

    /// <summary>Ends the interval and waits for its GPU time in microseconds, or -1 when the clock was disjoint.</summary>
    public double EndTiming()
    {
        if (!_timing)
        {
            return -1;
        }

        _timing = false;
        Context->End((ID3D11Asynchronous*)_end);
        Context->End((ID3D11Asynchronous*)_disjoint);
        D3D11_QUERY_DATA_TIMESTAMP_DISJOINT data;
        while (
            Context->GetData((ID3D11Asynchronous*)_disjoint, &data, (uint)sizeof(D3D11_QUERY_DATA_TIMESTAMP_DISJOINT), 0) == 1 /* S_FALSE */
        )
        {
            Thread.SpinWait(64);
        }

        ulong begin;
        ulong end;
        while (
            Context->GetData((ID3D11Asynchronous*)_begin, &begin, sizeof(ulong), 0) == 1 /* S_FALSE */
        )
        {
            Thread.SpinWait(64);
        }

        while (
            Context->GetData((ID3D11Asynchronous*)_end, &end, sizeof(ulong), 0) == 1 /* S_FALSE */
        )
        {
            Thread.SpinWait(64);
        }

        return data.Disjoint ? -1 : (end - begin) * 1_000_000.0 / data.Frequency;
    }

    public void Dispose()
    {
        _end->Release();
        _begin->Release();
        _disjoint->Release();
        Factory->Release();
        Adapter->Release();
        DxgiDevice->Release();
        Context1->Release();
        Context->Release();
        Device->Release();
    }
}

/// <summary>
/// A swap chain the spike fills with solid colors and rectangles (ClearView: no shader is needed for what the capture
/// checks). Either on the window (CreateSwapChainForHwnd, flip discard, opaque, as XylemUI's opaque windows) or for
/// DirectComposition (CreateSwapChainForComposition, premultiplied, as XylemUI's Mica windows).
/// </summary>
internal sealed unsafe class SwapChain : IDisposable
{
    private readonly Gpu _gpu;
    private IDXGISwapChain1* _swapChain;
    private ID3D11RenderTargetView* _view;
    private HANDLE _waitable;

    private SwapChain(Gpu gpu, IDXGISwapChain1* swapChain)
    {
        _gpu = gpu;
        _swapChain = swapChain;
        ID3D11Texture2D* buffer;
        Native.Check(swapChain->GetBuffer(0, __uuidof<ID3D11Texture2D>(), (void**)&buffer), "GetBuffer");
        ID3D11RenderTargetView* view;
        Native.Check(gpu.Device->CreateRenderTargetView((ID3D11Resource*)buffer, null, &view), "CreateRenderTargetView");
        buffer->Release();
        _view = view;
    }

    /// <summary>The swap chain, for IDCompositionVisual::SetContent.</summary>
    public IUnknown* Content => (IUnknown*)_swapChain;

    public static SwapChain ForWindow(Gpu gpu, HWND window, int width, int height)
    {
        var description = Description(width, height, DXGI_SWAP_EFFECT_FLIP_DISCARD, DXGI_ALPHA_MODE_UNSPECIFIED);
        IDXGISwapChain1* swapChain;
        Native.Check(
            gpu.Factory->CreateSwapChainForHwnd((IUnknown*)gpu.Device, window, &description, null, null, &swapChain),
            "CreateSwapChainForHwnd"
        );
        return new SwapChain(gpu, swapChain);
    }

    public static SwapChain ForComposition(Gpu gpu, int width, int height, bool waitable = false)
    {
        var description = Description(width, height, DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL, DXGI_ALPHA_MODE_PREMULTIPLIED);
        description.Flags = waitable ? (uint)DXGI_SWAP_CHAIN_FLAG.DXGI_SWAP_CHAIN_FLAG_FRAME_LATENCY_WAITABLE_OBJECT : 0;
        IDXGISwapChain1* swapChain;
        Native.Check(
            gpu.Factory->CreateSwapChainForComposition((IUnknown*)gpu.Device, &description, null, &swapChain),
            "CreateSwapChainForComposition"
        );
        var made = new SwapChain(gpu, swapChain);
        if (waitable)
        {
            IDXGISwapChain2* second;
            Native.Check(swapChain->QueryInterface(__uuidof<IDXGISwapChain2>(), (void**)&second), "IDXGISwapChain2");
            Native.Check(second->SetMaximumFrameLatency(1), "SetMaximumFrameLatency");
            made._waitable = second->GetFrameLatencyWaitableObject();
            second->Release();
        }

        return made;
    }

    /// <summary>Waits until the compositor is ready for a frame, for a swap chain made waitable.</summary>
    public void WaitForFrame() => _ = WaitForSingleObjectEx(_waitable, 1_000, BOOL.TRUE);

    /// <summary>Fills the whole buffer with a color, premultiplied (r, g, b already times a).</summary>
    public void Clear(float r, float g, float b, float a)
    {
        var color = stackalloc float[4] { r, g, b, a };
        _gpu.Context->ClearRenderTargetView(_view, color);
    }

    /// <summary>Fills a rectangle with a color, premultiplied.</summary>
    public void Fill(int left, int top, int right, int bottom, float r, float g, float b, float a)
    {
        var color = stackalloc float[4] { r, g, b, a };
        var rect = new RECT
        {
            left = left,
            top = top,
            right = right,
            bottom = bottom,
        };
        _gpu.Context1->ClearView((ID3D11View*)_view, color, &rect, 1);
    }

    /// <summary>Presents with the vertical blank (sync interval 1), as XylemUI's renderer does; returns the QPC time after it.</summary>
    public long Present()
    {
        Native.Check(_swapChain->Present(1, 0), "Present");
        return Stopwatch.GetTimestamp();
    }

    public void Dispose()
    {
        if (_swapChain == null)
        {
            return;
        }

        if (_waitable != HANDLE.NULL)
        {
            CloseHandle(_waitable);
            _waitable = HANDLE.NULL;
        }

        _gpu.Context->OMSetRenderTargets(0, null, null);
        _view->Release();
        _view = null;
        _gpu.Context->Flush();
        _swapChain->Release();
        _swapChain = null;
    }

    private static DXGI_SWAP_CHAIN_DESC1 Description(int width, int height, DXGI_SWAP_EFFECT effect, DXGI_ALPHA_MODE alpha) =>
        new()
        {
            Width = (uint)width,
            Height = (uint)height,
            Format = DXGI_FORMAT_B8G8R8A8_UNORM,
            SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
            BufferUsage = DXGI.DXGI_USAGE_RENDER_TARGET_OUTPUT,
            BufferCount = 2,
            Scaling = DXGI_SCALING_STRETCH,
            SwapEffect = effect,
            AlphaMode = alpha,
        };
}
