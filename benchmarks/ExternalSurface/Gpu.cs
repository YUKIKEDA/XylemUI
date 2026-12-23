using System.Diagnostics;
using System.Text;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace ExternalSurface;

/// <summary>A D3D11 device with the few objects the spike draws with.</summary>
internal sealed unsafe class Gpu
{
    private const string Hlsl = """
        cbuffer C : register(b0) { uint Loops; float Seed; float2 Pad; };
        Texture2D T : register(t0);
        SamplerState S : register(s0);
        struct V { float4 P : SV_Position; float2 U : TEXCOORD0; };
        V Vs(uint i : SV_VertexID) { V o; o.U = float2((i << 1) & 2, i & 2); o.P = float4(o.U * float2(2, -2) + float2(-1, 1), 0, 1); return o; }
        float4 Load(V v) : SV_Target { float x = v.U.x + Seed; [loop] for (uint i = 0; i < Loops; i++) { x = sin(x * 1.7 + v.U.y); } return float4(abs(x), Seed, v.U.x, 1); }
        float4 Show(V v) : SV_Target { return T.Sample(S, v.U); }
        """;

    public readonly ID3D11Device5* Device;
    public readonly ID3D11DeviceContext4* Context;
    private readonly ID3D11VertexShader* _vs;
    private readonly ID3D11PixelShader* _load;
    private readonly ID3D11PixelShader* _show;
    private readonly ID3D11Buffer* _constants;
    private readonly ID3D11SamplerState* _sampler;
    private readonly ID3D11BlendState* _blend;

    public Gpu(IDXGIAdapter* adapter, bool warp)
    {
        ID3D11Device* device;
        ID3D11DeviceContext* context;
        D3D_FEATURE_LEVEL level = D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0;
        D3D_DRIVER_TYPE type =
            adapter != null ? D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_UNKNOWN
            : warp ? D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP
            : D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE;
        Check(
            D3D11CreateDevice(
                adapter,
                type,
                HMODULE.NULL,
                (uint)D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                &level,
                1,
                D3D11.D3D11_SDK_VERSION,
                &device,
                null,
                &context
            ),
            "D3D11CreateDevice"
        );
        ID3D11Device5* device5;
        ID3D11DeviceContext4* context4;
        Check(device->QueryInterface(__uuidof<ID3D11Device5>(), (void**)&device5), "ID3D11Device5");
        Check(context->QueryInterface(__uuidof<ID3D11DeviceContext4>(), (void**)&context4), "ID3D11DeviceContext4");
        Device = device5;
        Context = context4;

        ID3DBlob* vs = Compile("Vs", "vs_5_0");
        ID3DBlob* load = Compile("Load", "ps_5_0");
        ID3DBlob* show = Compile("Show", "ps_5_0");
        ID3D11VertexShader* vertex;
        ID3D11PixelShader* loadShader;
        ID3D11PixelShader* showShader;
        Check(Device->CreateVertexShader(vs->GetBufferPointer(), vs->GetBufferSize(), null, &vertex), "CreateVertexShader");
        Check(Device->CreatePixelShader(load->GetBufferPointer(), load->GetBufferSize(), null, &loadShader), "CreatePixelShader");
        Check(Device->CreatePixelShader(show->GetBufferPointer(), show->GetBufferSize(), null, &showShader), "CreatePixelShader");
        _vs = vertex;
        _load = loadShader;
        _show = showShader;

        var buffer = new D3D11_BUFFER_DESC { ByteWidth = 16, BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_CONSTANT_BUFFER };
        ID3D11Buffer* constants;
        Check(Device->CreateBuffer(&buffer, null, &constants), "CreateBuffer");
        _constants = constants;

        var sampler = new D3D11_SAMPLER_DESC
        {
            Filter = D3D11_FILTER.D3D11_FILTER_MIN_MAG_MIP_LINEAR,
            AddressU = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_CLAMP,
            AddressV = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_CLAMP,
            AddressW = D3D11_TEXTURE_ADDRESS_MODE.D3D11_TEXTURE_ADDRESS_CLAMP,
            ComparisonFunc = D3D11_COMPARISON_FUNC.D3D11_COMPARISON_NEVER,
            MaxLOD = float.MaxValue,
        };
        ID3D11SamplerState* samplerState;
        Check(Device->CreateSamplerState(&sampler, &samplerState), "CreateSamplerState");
        _sampler = samplerState;

        // Premultiplied source over, as the renderer draws an image.
        var blend = new D3D11_BLEND_DESC();
        blend.RenderTarget[0].BlendEnable = BOOL.TRUE;
        blend.RenderTarget[0].SrcBlend = D3D11_BLEND.D3D11_BLEND_ONE;
        blend.RenderTarget[0].DestBlend = D3D11_BLEND.D3D11_BLEND_INV_SRC_ALPHA;
        blend.RenderTarget[0].BlendOp = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD;
        blend.RenderTarget[0].SrcBlendAlpha = D3D11_BLEND.D3D11_BLEND_ONE;
        blend.RenderTarget[0].DestBlendAlpha = D3D11_BLEND.D3D11_BLEND_INV_SRC_ALPHA;
        blend.RenderTarget[0].BlendOpAlpha = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD;
        blend.RenderTarget[0].RenderTargetWriteMask = 15;
        ID3D11BlendState* blendState;
        Check(Device->CreateBlendState(&blend, &blendState), "CreateBlendState");
        _blend = blendState;
    }

    public static void Check(HRESULT result, string what)
    {
        if (result.FAILED)
        {
            throw new InvalidOperationException($"{what}: 0x{(uint)result.Value:X8}");
        }
    }

    public IDXGIAdapter* Adapter()
    {
        IDXGIDevice* dxgi;
        IDXGIAdapter* adapter;
        Check(Device->QueryInterface(__uuidof<IDXGIDevice>(), (void**)&dxgi), "IDXGIDevice");
        Check(dxgi->GetAdapter(&adapter), "GetAdapter");
        return adapter;
    }

    public ID3D11Texture2D* Texture(
        int width,
        int height,
        uint bind,
        uint misc = 0,
        D3D11_USAGE usage = D3D11_USAGE.D3D11_USAGE_DEFAULT,
        uint cpu = 0
    )
    {
        var description = new D3D11_TEXTURE2D_DESC
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
            SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
            Usage = usage,
            BindFlags = bind,
            CPUAccessFlags = cpu,
            MiscFlags = misc,
        };
        ID3D11Texture2D* texture;
        Check(Device->CreateTexture2D(&description, null, &texture), "CreateTexture2D");
        return texture;
    }

    public ID3D11RenderTargetView* Target(ID3D11Texture2D* texture)
    {
        ID3D11RenderTargetView* view;
        Check(Device->CreateRenderTargetView((ID3D11Resource*)texture, null, &view), "CreateRenderTargetView");
        return view;
    }

    public ID3D11ShaderResourceView* Source(ID3D11Texture2D* texture)
    {
        ID3D11ShaderResourceView* view;
        Check(Device->CreateShaderResourceView((ID3D11Resource*)texture, null, &view), "CreateShaderResourceView");
        return view;
    }

    /// <summary>What the app draws: a shader that covers the texture and loops, which sets how long the GPU takes.</summary>
    public void DrawLoad(ID3D11RenderTargetView* target, int width, int height, uint loops, float seed)
    {
        uint* data = stackalloc uint[4] { loops, BitConverter.SingleToUInt32Bits(seed), 0, 0 };
        Context->UpdateSubresource((ID3D11Resource*)_constants, 0, null, data, 0, 0);
        ID3D11Buffer* constants = _constants;
        Context->PSSetConstantBuffers(0, 1, &constants);
        Begin(target, width, height, _load, null);
        Context->Draw(3, 0);
        ID3D11RenderTargetView* none = null;
        Context->OMSetRenderTargets(1, &none, null);
    }

    /// <summary>What the UI draws for the surface: one premultiplied quad that samples the texture.</summary>
    public void DrawQuad(ID3D11RenderTargetView* target, int width, int height, ID3D11ShaderResourceView* source)
    {
        ID3D11SamplerState* sampler = _sampler;
        Context->PSSetSamplers(0, 1, &sampler);
        Context->PSSetShaderResources(0, 1, &source);
        Begin(target, width, height, _show, _blend);
        Context->Draw(3, 0);
        ID3D11ShaderResourceView* none = null;
        Context->PSSetShaderResources(0, 1, &none);
    }

    public uint Pixel(ID3D11Texture2D* texture, int x, int y)
    {
        ID3D11Texture2D* staging = Texture(1, 1, 0, 0, D3D11_USAGE.D3D11_USAGE_STAGING, (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ);
        var box = new D3D11_BOX((int)x, (int)y, 0, x + 1, y + 1, 1);
        Context->CopySubresourceRegion((ID3D11Resource*)staging, 0, 0, 0, 0, (ID3D11Resource*)texture, 0, &box);
        D3D11_MAPPED_SUBRESOURCE mapped;
        Check(Context->Map((ID3D11Resource*)staging, 0, D3D11_MAP.D3D11_MAP_READ, 0, &mapped), "Map");
        uint pixel = *(uint*)mapped.pData;
        Context->Unmap((ID3D11Resource*)staging, 0);
        _ = staging->Release();
        return pixel;
    }

    public ID3D11Query* Query(D3D11_QUERY kind)
    {
        var description = new D3D11_QUERY_DESC { Query = kind };
        ID3D11Query* query;
        Check(Device->CreateQuery(&description, &query), "CreateQuery");
        return query;
    }

    public bool Done(ID3D11Query* query)
    {
        BOOL done;
        return Context->GetData((ID3D11Asynchronous*)query, &done, (uint)sizeof(BOOL), 0) == S.S_OK && done;
    }

    private void Begin(ID3D11RenderTargetView* target, int width, int height, ID3D11PixelShader* pixel, ID3D11BlendState* blend)
    {
        var viewport = new D3D11_VIEWPORT(0, 0, width, height);
        Context->RSSetViewports(1, &viewport);
        Context->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY.D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        Context->VSSetShader(_vs, null, 0);
        Context->PSSetShader(pixel, null, 0);
        Context->OMSetBlendState(blend, null, uint.MaxValue);
        Context->OMSetRenderTargets(1, &target, null);
    }

    private static ID3DBlob* Compile(string entry, string target)
    {
        byte[] source = Encoding.ASCII.GetBytes(Hlsl);
        ID3DBlob* code;
        ID3DBlob* errors = null;
        fixed (byte* text = source)
        fixed (byte* name = Encoding.ASCII.GetBytes(entry + "\0"))
        fixed (byte* profile = Encoding.ASCII.GetBytes(target + "\0"))
        {
            HRESULT result = D3DCompile(text, (nuint)source.Length, null, null, null, (sbyte*)name, (sbyte*)profile, 0, 0, &code, &errors);
            Check(result, "D3DCompile " + (errors != null ? new string((sbyte*)errors->GetBufferPointer()) : string.Empty));
        }

        return code;
    }
}

/// <summary>The GPU time of a stretch of commands, read later without waiting (timestamp queries).</summary>
internal sealed unsafe class GpuTimer
{
    private const int Slots = 16;
    private readonly Gpu _gpu;
    private readonly nint[] _queries = new nint[Slots * 3];
    private int _first;
    private int _pending;
    private bool _open;

    public GpuTimer(Gpu gpu)
    {
        _gpu = gpu;
        for (int i = 0; i < Slots; i++)
        {
            _queries[i * 3] = (nint)gpu.Query(D3D11_QUERY.D3D11_QUERY_TIMESTAMP_DISJOINT);
            _queries[(i * 3) + 1] = (nint)gpu.Query(D3D11_QUERY.D3D11_QUERY_TIMESTAMP);
            _queries[(i * 3) + 2] = (nint)gpu.Query(D3D11_QUERY.D3D11_QUERY_TIMESTAMP);
        }
    }

    public List<double> Times { get; } = new(4096);

    public void Begin()
    {
        Read();
        _open = _pending < Slots;
        if (_open)
        {
            int slot = (_first + _pending) % Slots * 3;
            _gpu.Context->Begin((ID3D11Asynchronous*)_queries[slot]);
            _gpu.Context->End((ID3D11Asynchronous*)_queries[slot + 1]);
        }
    }

    public void End()
    {
        if (_open)
        {
            int slot = (_first + _pending) % Slots * 3;
            _gpu.Context->End((ID3D11Asynchronous*)_queries[slot + 2]);
            _gpu.Context->End((ID3D11Asynchronous*)_queries[slot]);
            _pending++;
        }
    }

    public void Read()
    {
        while (_pending > 0)
        {
            int slot = _first * 3;
            D3D11_QUERY_DATA_TIMESTAMP_DISJOINT disjoint;
            ulong start;
            ulong end;
            if (
                _gpu.Context->GetData((ID3D11Asynchronous*)_queries[slot], &disjoint, (uint)sizeof(D3D11_QUERY_DATA_TIMESTAMP_DISJOINT), 1) != S.S_OK
                || _gpu.Context->GetData((ID3D11Asynchronous*)_queries[slot + 1], &start, 8, 1) != S.S_OK
                || _gpu.Context->GetData((ID3D11Asynchronous*)_queries[slot + 2], &end, 8, 1) != S.S_OK
            )
            {
                return;
            }

            _first = (_first + 1) % Slots;
            _pending--;
            if (!disjoint.Disjoint)
            {
                Times.Add((end - start) * 1000.0 / disjoint.Frequency);
            }
        }
    }
}

/// <summary>One texture of the app's with a keyed mutex, opened on the UI's device through an NT handle.</summary>
internal sealed unsafe class SharedTexture
{
    public readonly ID3D11Texture2D* AppTexture;
    public readonly ID3D11RenderTargetView* AppTarget;
    public readonly IDXGIKeyedMutex* AppMutex;
    public readonly ID3D11Texture2D* UiTexture;
    public readonly ID3D11ShaderResourceView* UiSource;
    public readonly IDXGIKeyedMutex* UiMutex;

    public SharedTexture(Gpu app, Gpu ui, int width, int height)
    {
        AppTexture = app.Texture(
            width,
            height,
            (uint)(D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET | D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE),
            (uint)(D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX | D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_SHARED_NTHANDLE)
        );
        AppTarget = app.Target(AppTexture);
        IDXGIResource1* resource;
        Gpu.Check(AppTexture->QueryInterface(__uuidof<IDXGIResource1>(), (void**)&resource), "IDXGIResource1");
        HANDLE handle;
        Gpu.Check(
            resource->CreateSharedHandle(null, DXGI.DXGI_SHARED_RESOURCE_READ | (uint)DXGI.DXGI_SHARED_RESOURCE_WRITE, null, &handle),
            "CreateSharedHandle"
        );
        _ = resource->Release();
        ID3D11Texture2D* opened;
        HRESULT result = ui.Device->OpenSharedResource1(handle, __uuidof<ID3D11Texture2D>(), (void**)&opened);
        _ = CloseHandle(handle);
        Gpu.Check(result, "OpenSharedResource1");
        UiTexture = opened;
        UiSource = ui.Source(opened);
        IDXGIKeyedMutex* appMutex;
        IDXGIKeyedMutex* uiMutex;
        Gpu.Check(AppTexture->QueryInterface(__uuidof<IDXGIKeyedMutex>(), (void**)&appMutex), "IDXGIKeyedMutex");
        Gpu.Check(UiTexture->QueryInterface(__uuidof<IDXGIKeyedMutex>(), (void**)&uiMutex), "IDXGIKeyedMutex");
        AppMutex = appMutex;
        UiMutex = uiMutex;
    }

    /// <summary>Takes a mutex; false when the time ran out (WAIT_TIMEOUT is a success code).</summary>
    public static bool Take(IDXGIKeyedMutex* mutex, ulong key, uint milliseconds)
    {
        HRESULT result = mutex->AcquireSync(key, milliseconds);
        Gpu.Check(result, "AcquireSync");
        return result.Value == 0;
    }

    public void Release()
    {
        _ = AppMutex->Release();
        _ = UiMutex->Release();
        _ = UiSource->Release();
        _ = UiTexture->Release();
        _ = AppTarget->Release();
        _ = AppTexture->Release();
    }
}

internal static class Numbers
{
    public static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    public static void Spin(double milliseconds)
    {
        long end = Stopwatch.GetTimestamp() + (long)(milliseconds * Stopwatch.Frequency / 1000);
        while (Stopwatch.GetTimestamp() < end)
        {
            Thread.SpinWait(20);
        }
    }

    /// <summary>"name":{"n":…,"p50":…,"p95":…,"max":…} in microseconds.</summary>
    public static string Us(string name, List<double> milliseconds)
    {
        if (milliseconds.Count == 0)
        {
            return $"\"{name}\":null";
        }

        double[] sorted = [.. milliseconds];
        Array.Sort(sorted);
        double At(double p) => Math.Round(sorted[(int)Math.Min(sorted.Length - 1, p * sorted.Length)] * 1000, 1);
        return $"\"{name}\":{{\"n\":{sorted.Length},\"p50\":{At(0.5)},\"p95\":{At(0.95)},\"max\":{At(1)}}}";
    }
}
