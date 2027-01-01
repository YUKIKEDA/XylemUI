using System.Text;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace ExternalPlot;

/// <summary>
/// The app's own D3D11 code: a device on the adapter XylemUI draws with, two textures of the surface's size shared with it, and a
/// shader that draws the plot. The textures take turns, so that one can be drawn while XylemUI copies the other.
/// </summary>
internal sealed unsafe class PlotRenderer : IDisposable
{
    // The keys of the textures' mutexes: the app draws with the first and hands over with the second.
    private const ulong Mine = 0;
    private const ulong Theirs = 1;

    // The device's last calls on a texture end with its ReleaseSync, which also sends them to the GPU.
    private const string Hlsl = """
        cbuffer C : register(b0) { float4 Range; float4 Size; float4 Curve; float4 Paper; };
        struct V { float4 P : SV_Position; float2 U : TEXCOORD0; };
        V Vs(uint i : SV_VertexID) { V o; o.U = float2((i << 1) & 2, i & 2); o.P = float4(o.U * float2(2, -2) + float2(-1, 1), 0, 1); return o; }
        float Line(float away, float width) { return saturate(width / 2 + 0.5 - away); }
        float4 Ps(V v) : SV_Target
        {
            float2 at = float2(Range.x + v.U.x * Range.z, Range.y + (1 - v.U.y) * Range.w);
            float2 pixel = Range.zw / Size.xy;
            float2 grid = abs(at - round(at / Size.w) * Size.w) / pixel;
            float3 color = lerp(Paper.rgb, 0.35, max(Line(grid.x, 1), Line(grid.y, 1)));
            float slope = (cos(at.x) + 1.5 * cos(3 * at.x + 1)) * pixel.x / pixel.y;
            float away = abs(at.y - sin(at.x) - 0.5 * sin(3 * at.x + 1)) / pixel.y / sqrt(1 + slope * slope);
            return float4(lerp(color, Curve.rgb, Line(away, 2 * Size.z)), 1);
        }
        """;

    private readonly ExternalSurface _surface;
    private readonly SharedTexture?[] _textures = new SharedTexture?[2];
    private ID3D11Device* _device;
    private ID3D11DeviceContext* _context;
    private ID3D11VertexShader* _vertex;
    private ID3D11PixelShader* _pixel;
    private ID3D11Buffer* _constants;
    private int _width;
    private int _height;
    private int _next;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlotRenderer"/> class for a surface.
    /// </summary>
    /// <param name="surface">The surface the pictures go to.</param>
    public PlotRenderer(ExternalSurface surface)
    {
        _surface = surface;
        try
        {
            MakeDevice(surface.AdapterLuid);
            MakeShaders();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the device is gone, as after the reset of a driver.
    /// </summary>
    public bool IsDeviceLost => _device->GetDeviceRemovedReason() < 0;

    /// <summary>
    /// Draws the plot and gives it to the surface, unless XylemUI has the texture whose turn it is.
    /// </summary>
    /// <param name="range">The range.</param>
    /// <param name="size">The size, in physical pixels.</param>
    /// <returns>Whether it drew.</returns>
    public bool TryDraw(PlotRange range, ExternalSurfaceSize size)
    {
        if (size.Width != _width || size.Height != _height)
        {
            // XylemUI lets an image go only after its last use, so the old textures can be let go at once.
            DropTextures();
            for (int i = 0; i < _textures.Length; i++)
            {
                _textures[i] = new SharedTexture(_device, _surface, size.Width, size.Height);
            }

            (_width, _height) = (size.Width, size.Height);
        }

        SharedTexture texture = _textures[_next]!;
        if (!texture.TryTake(Mine))
        {
            return false;
        }

        _next = (_next + 1) % _textures.Length;
        Draw(texture.Target, range, size);
        texture.Give(Theirs);
        _ = _surface.Update(texture.Image, Theirs, Mine);
        return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        DropTextures();
        Release((IUnknown*)_constants);
        Release((IUnknown*)_pixel);
        Release((IUnknown*)_vertex);
        Release((IUnknown*)_context);
        Release((IUnknown*)_device);
    }

    private static void Release(IUnknown* made)
    {
        if (made is not null)
        {
            _ = made->Release();
        }
    }

    private static void Check(HRESULT result, string call)
    {
        if (result < 0)
        {
            throw new InvalidOperationException($"{call} failed (0x{(int)result:X8}).");
        }
    }

    private static ID3DBlob* Compile(string entry, string profile)
    {
        ID3DBlob* code;
        fixed (
            byte* source = Encoding.ASCII.GetBytes(Hlsl),
                name = Encoding.ASCII.GetBytes(entry + "\0"),
                target = Encoding.ASCII.GetBytes(profile + "\0")
        )
        {
            Check(D3DCompile(source, (nuint)Hlsl.Length, null, null, null, (sbyte*)name, (sbyte*)target, 0, 0, &code, null), "D3DCompile");
        }

        return code;
    }

    private void MakeDevice(long luid)
    {
        IDXGIFactory4* factory;
        Check(CreateDXGIFactory1(__uuidof<IDXGIFactory4>(), (void**)&factory), "CreateDXGIFactory1");
        IDXGIAdapter* adapter = null;
        try
        {
            var id = new LUID { LowPart = (uint)luid, HighPart = (int)(luid >> 32) };
            Check(factory->EnumAdapterByLuid(id, __uuidof<IDXGIAdapter>(), (void**)&adapter), "EnumAdapterByLuid");
            ID3D11Device* device;
            ID3D11DeviceContext* context;
            Check(
                D3D11CreateDevice(
                    adapter,
                    D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_UNKNOWN,
                    HMODULE.NULL,
                    (uint)D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                    null,
                    0,
                    TerraFX.Interop.DirectX.D3D11.D3D11_SDK_VERSION,
                    &device,
                    null,
                    &context
                ),
                "D3D11CreateDevice"
            );
            _device = device;
            _context = context;
        }
        finally
        {
            Release((IUnknown*)adapter);
            Release((IUnknown*)factory);
        }
    }

    private void MakeShaders()
    {
        ID3DBlob* code = Compile("Vs", "vs_5_0");
        ID3D11VertexShader* vertex;
        HRESULT made = _device->CreateVertexShader(code->GetBufferPointer(), code->GetBufferSize(), null, &vertex);
        _ = code->Release();
        Check(made, "CreateVertexShader");
        _vertex = vertex;

        code = Compile("Ps", "ps_5_0");
        ID3D11PixelShader* pixel;
        made = _device->CreatePixelShader(code->GetBufferPointer(), code->GetBufferSize(), null, &pixel);
        _ = code->Release();
        Check(made, "CreatePixelShader");
        _pixel = pixel;

        var description = new D3D11_BUFFER_DESC { ByteWidth = 64, BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_CONSTANT_BUFFER };
        ID3D11Buffer* constants;
        Check(_device->CreateBuffer(&description, null, &constants), "CreateBuffer");
        _constants = constants;
    }

    private void Draw(ID3D11RenderTargetView* target, PlotRange range, ExternalSurfaceSize size)
    {
        // A grid line at each power of ten that leaves between 2 and 20 of them.
        double step = Math.Pow(10, Math.Floor(Math.Log10(range.Width / 2)));
        (Color curve, Color paper) = (ExternalPlotApp.Curve, ExternalPlotApp.Paper);
        float* data = stackalloc float[16]
        {
            (float)range.Left,
            (float)range.Bottom,
            (float)range.Width,
            (float)range.Height,
            size.Width,
            size.Height,
            size.Scale,
            (float)step,
            curve.R / 255f,
            curve.G / 255f,
            curve.B / 255f,
            1,
            paper.R / 255f,
            paper.G / 255f,
            paper.B / 255f,
            1,
        };
        _context->UpdateSubresource((ID3D11Resource*)_constants, 0, null, data, 0, 0);
        ID3D11Buffer* constants = _constants;
        _context->PSSetConstantBuffers(0, 1, &constants);
        var viewport = new D3D11_VIEWPORT(0, 0, size.Width, size.Height);
        _context->RSSetViewports(1, &viewport);
        _context->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY.D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        _context->VSSetShader(_vertex, null, 0);
        _context->PSSetShader(_pixel, null, 0);
        _context->OMSetRenderTargets(1, &target, null);
        _context->Draw(3, 0);
        ID3D11RenderTargetView* none = null;
        _context->OMSetRenderTargets(1, &none, null);
    }

    private void DropTextures()
    {
        for (int i = 0; i < _textures.Length; i++)
        {
            _textures[i]?.Dispose();
            _textures[i] = null;
        }

        (_width, _height) = (0, 0);
    }

    // A texture with a keyed mutex, and XylemUI's image of it.
    private sealed class SharedTexture : IDisposable
    {
        private readonly ID3D11Texture2D* _texture;
        private readonly IDXGIKeyedMutex* _mutex;

        public SharedTexture(ID3D11Device* device, ExternalSurface surface, int width, int height)
        {
            try
            {
                var description = new D3D11_TEXTURE2D_DESC
                {
                    Width = (uint)width,
                    Height = (uint)height,
                    MipLevels = 1,
                    ArraySize = 1,
                    Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                    SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
                    BindFlags = (uint)(D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET | D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE),
                    MiscFlags = (uint)(
                        D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX | D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_SHARED_NTHANDLE
                    ),
                };
                ID3D11Texture2D* texture;
                Check(device->CreateTexture2D(&description, null, &texture), "CreateTexture2D");
                _texture = texture;
                ID3D11RenderTargetView* target;
                Check(device->CreateRenderTargetView((ID3D11Resource*)texture, null, &target), "CreateRenderTargetView");
                Target = target;
                IDXGIKeyedMutex* mutex;
                Check(texture->QueryInterface(__uuidof<IDXGIKeyedMutex>(), (void**)&mutex), "IDXGIKeyedMutex");
                _mutex = mutex;
                Image = Import(texture, surface, width, height);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public ID3D11RenderTargetView* Target { get; }

        public ExternalImage Image { get; } = null!;

        public bool TryTake(ulong key)
        {
            // WAIT_TIMEOUT, a success code, when XylemUI has it.
            HRESULT taken = _mutex->AcquireSync(key, 0);
            Check(taken, "AcquireSync");
            return taken == S.S_OK;
        }

        public void Give(ulong key) => Check(_mutex->ReleaseSync(key), "ReleaseSync");

        public void Dispose()
        {
            Image?.Dispose();
            Release((IUnknown*)_mutex);
            Release((IUnknown*)Target);
            Release((IUnknown*)_texture);
        }

        // XylemUI opens the handle before Import returns, so the app closes it at once.
        private static ExternalImage Import(ID3D11Texture2D* texture, ExternalSurface surface, int width, int height)
        {
            IDXGIResource1* resource;
            Check(texture->QueryInterface(__uuidof<IDXGIResource1>(), (void**)&resource), "IDXGIResource1");
            HANDLE handle;
            HRESULT shared = resource->CreateSharedHandle(
                null,
                DXGI.DXGI_SHARED_RESOURCE_READ | (uint)DXGI.DXGI_SHARED_RESOURCE_WRITE,
                null,
                &handle
            );
            _ = resource->Release();
            Check(shared, "CreateSharedHandle");
            try
            {
                return surface.Import(ExternalImageHandle.FromNtHandle(handle), width, height, ExternalImageFormat.Bgra8);
            }
            finally
            {
                _ = CloseHandle(handle);
            }
        }
    }
}
