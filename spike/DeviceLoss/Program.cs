// The spike of row R1 (Issue #1583). Offscreen only: no window, no swap chain, and RemoveDevice only on a D3D12 device this process
// made. It answers: does ID3D12Device5::RemoveDevice on the D3D12 device under a D3D11On12 device make the D3D11 device lost, does
// GetDeviceRemovedReason report it, does ID3D11Device4::RegisterDeviceRemovedEvent fire, which calls return the loss first, and can a
// new device be made after it, on WARP and on the hardware.
using System.Diagnostics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.D3D_FEATURE_LEVEL;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

unsafe
{
    bool warp = args.Length == 0 || args[0] != "hardware";
    Console.WriteLine($"adapter={(warp ? "warp" : "hardware")}");

    IDXGIFactory6* factory;
    Check(CreateDXGIFactory2(0, __uuidof<IDXGIFactory6>(), (void**)&factory), "CreateDXGIFactory2");
    IDXGIAdapter1* adapter;
    if (warp)
    {
        Check(factory->EnumWarpAdapter(__uuidof<IDXGIAdapter1>(), (void**)&adapter), "EnumWarpAdapter");
    }
    else
    {
        Check(
            factory->EnumAdapterByGpuPreference(
                0,
                DXGI_GPU_PREFERENCE.DXGI_GPU_PREFERENCE_HIGH_PERFORMANCE,
                __uuidof<IDXGIAdapter1>(),
                (void**)&adapter
            ),
            "EnumAdapterByGpuPreference"
        );
    }

    DXGI_ADAPTER_DESC1 desc;
    _ = adapter->GetDesc1(&desc);
    Console.WriteLine($"adapter.name={new string((char*)&desc.Description).TrimEnd('\0')} software={(desc.Flags & (uint)DXGI_ADAPTER_FLAG.DXGI_ADAPTER_FLAG_SOFTWARE) != 0}");

    for (int round = 1; round <= 2; round++)
    {
        Console.WriteLine($"--- round {round}");
        Round(adapter, round);
    }

    _ = adapter->Release();
    _ = factory->Release();
}

static unsafe void Round(IDXGIAdapter1* adapter, int round)
{
    var clock = Stopwatch.StartNew();
    ID3D12Device* device12;
    Check(D3D12CreateDevice((IUnknown*)adapter, D3D_FEATURE_LEVEL_11_0, __uuidof<ID3D12Device>(), (void**)&device12), "D3D12CreateDevice");
    D3D12_COMMAND_QUEUE_DESC queueDesc = default;
    ID3D12CommandQueue* queue;
    Check(device12->CreateCommandQueue(&queueDesc, __uuidof<ID3D12CommandQueue>(), (void**)&queue), "CreateCommandQueue");
    ID3D11Device* device11;
    ID3D11DeviceContext* context;
    D3D_FEATURE_LEVEL level;
    IUnknown* queues = (IUnknown*)queue;
    Check(
        D3D11On12CreateDevice(
            (IUnknown*)device12,
            (uint)D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            null,
            0,
            &queues,
            1,
            0,
            &device11,
            &context,
            &level
        ),
        "D3D11On12CreateDevice"
    );
    Console.WriteLine($"made.ms={clock.Elapsed.TotalMilliseconds:F1} d3d11.featureLevel=0x{(int)level:X}");

    ID3D11Device4* device4;
    Check(device11->QueryInterface(__uuidof<ID3D11Device4>(), (void**)&device4), "QueryInterface(ID3D11Device4)");
    HANDLE removed = CreateEventW(null, FALSE, FALSE, null);
    uint cookie;
    Check(device4->RegisterDeviceRemovedEvent(removed, &cookie), "RegisterDeviceRemovedEvent");

    // A render target, a staging copy, and one draw's worth of work, so that the device has work in flight.
    D3D11_TEXTURE2D_DESC target = default;
    target.Width = 64;
    target.Height = 64;
    target.MipLevels = 1;
    target.ArraySize = 1;
    target.Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM;
    target.SampleDesc.Count = 1;
    target.Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT;
    target.BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET;
    ID3D11Texture2D* texture;
    Check(device11->CreateTexture2D(&target, null, &texture), "CreateTexture2D(target)");
    ID3D11RenderTargetView* view;
    Check(device11->CreateRenderTargetView((ID3D11Resource*)texture, null, &view), "CreateRenderTargetView");
    D3D11_TEXTURE2D_DESC staging = target;
    staging.Usage = D3D11_USAGE.D3D11_USAGE_STAGING;
    staging.BindFlags = 0;
    staging.CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ;
    ID3D11Texture2D* copy;
    Check(device11->CreateTexture2D(&staging, null, &copy), "CreateTexture2D(staging)");

    Console.WriteLine("before.removal:");
    Probe(device11, device12, context, view, texture, copy, removed);

    ID3D12Device5* device5;
    Check(device12->QueryInterface(__uuidof<ID3D12Device5>(), (void**)&device5), "QueryInterface(ID3D12Device5)");
    clock.Restart();
    device5->RemoveDevice();
    Console.WriteLine($"RemoveDevice returned after {clock.Elapsed.TotalMilliseconds:F2} ms");
    Console.WriteLine($"event.at.once={WaitForSingleObject(removed, 0) == WAIT.WAIT_OBJECT_0}");

    Console.WriteLine("after.removal:");
    Probe(device11, device12, context, view, texture, copy, removed);

    clock.Restart();
    uint wait = WaitForSingleObject(removed, 2000);
    Console.WriteLine($"event.wait={(wait == WAIT.WAIT_OBJECT_0 ? "signaled" : wait == WAIT.WAIT_TIMEOUT ? "timeout" : $"0x{wait:X}")} after {clock.Elapsed.TotalMilliseconds:F1} ms");

    device4->UnregisterDeviceRemoved(cookie);
    _ = CloseHandle(removed);
    _ = device5->Release();
    _ = device4->Release();
    _ = copy->Release();
    _ = view->Release();
    _ = texture->Release();
    context->ClearState();
    _ = context->Release();
    uint left11 = device11->Release();
    _ = queue->Release();
    uint left12 = device12->Release();
    Console.WriteLine($"released: d3d11 refs left={left11}, d3d12 refs left={left12}");

    // Can a new device be made on the same adapter after the removal: what recovery does.
    clock.Restart();
    ID3D11Device* plain;
    ID3D11DeviceContext* plainContext;
    HRESULT made = D3D11CreateDevice(
        (IDXGIAdapter*)adapter,
        D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_UNKNOWN,
        HMODULE.NULL,
        (uint)D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
        null,
        0,
        TerraFX.Interop.DirectX.D3D11.D3D11_SDK_VERSION,
        &plain,
        null,
        &plainContext
    );
    Console.WriteLine($"new.d3d11.device=0x{(int)made:X8} after {clock.Elapsed.TotalMilliseconds:F1} ms");
    if (made >= 0)
    {
        Console.WriteLine($"new.d3d11.removedReason=0x{(int)plain->GetDeviceRemovedReason():X8}");
        _ = plainContext->Release();
        _ = plain->Release();
    }
}

// Each call the renderer makes in a frame, in the order a frame makes them, with its result.
static unsafe void Probe(
    ID3D11Device* device11,
    ID3D12Device* device12,
    ID3D11DeviceContext* context,
    ID3D11RenderTargetView* view,
    ID3D11Texture2D* texture,
    ID3D11Texture2D* copy,
    HANDLE removed
)
{
    float* color = stackalloc float[4] { 0, 0.5f, 1, 1 };
    context->OMSetRenderTargets(1, &view, null);
    context->ClearRenderTargetView(view, color);
    context->CopyResource((ID3D11Resource*)copy, (ID3D11Resource*)texture);
    context->Flush();
    Console.WriteLine($"  after.flush.event={WaitForSingleObject(removed, 0) == WAIT.WAIT_OBJECT_0}");

    D3D11_MAPPED_SUBRESOURCE mapped;
    HRESULT map = context->Map((ID3D11Resource*)copy, 0, D3D11_MAP.D3D11_MAP_READ, 0, &mapped);
    Console.WriteLine($"  Map(staging)=0x{(int)map:X8}");
    if (map >= 0)
    {
        Console.WriteLine($"  pixel=0x{*(uint*)mapped.pData:X8}");
        context->Unmap((ID3D11Resource*)copy, 0);
    }

    D3D11_BUFFER_DESC buffer = default;
    buffer.ByteWidth = 256;
    buffer.Usage = D3D11_USAGE.D3D11_USAGE_DYNAMIC;
    buffer.BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_VERTEX_BUFFER;
    buffer.CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_WRITE;
    ID3D11Buffer* made;
    HRESULT create = device11->CreateBuffer(&buffer, null, &made);
    Console.WriteLine($"  CreateBuffer=0x{(int)create:X8}");
    if (create >= 0)
    {
        HRESULT write = context->Map((ID3D11Resource*)made, 0, D3D11_MAP.D3D11_MAP_WRITE_DISCARD, 0, &mapped);
        Console.WriteLine($"  Map(WRITE_DISCARD)=0x{(int)write:X8}");
        if (write >= 0)
        {
            context->Unmap((ID3D11Resource*)made, 0);
        }

        _ = made->Release();
    }

    Console.WriteLine($"  d3d11.GetDeviceRemovedReason=0x{(int)device11->GetDeviceRemovedReason():X8}");
    Console.WriteLine($"  d3d12.GetDeviceRemovedReason=0x{(int)device12->GetDeviceRemovedReason():X8}");
}

static void Check(HRESULT result, string call)
{
    if (result < 0)
    {
        throw new InvalidOperationException($"{call} failed (0x{(int)result:X8}).");
    }
}
