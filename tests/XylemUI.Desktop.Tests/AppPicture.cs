using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// An app's own D3D11 device and one shared texture on it, as an app that draws for an <see cref="ExternalSurface"/> makes them.
/// </summary>
internal sealed unsafe class AppPicture : IDisposable
{
    private readonly ID3D11Device* _device;
    private readonly ID3D11DeviceContext* _context;
    private readonly ID3D11Texture2D* _texture;
    private readonly IDXGIKeyedMutex* _mutex;
    private readonly bool _nt;
    private readonly ExternalImageFormat _format;

    /// <summary>
    /// Initializes a new instance of the <see cref="AppPicture"/> class on the adapter XylemUI draws with.
    /// </summary>
    /// <param name="luid">The adapter.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="format">The format.</param>
    /// <param name="nt">Whether the texture is shared by an NT handle.</param>
    /// <param name="mutex">Whether it has a keyed mutex.</param>
    public AppPicture(long luid, int width, int height, ExternalImageFormat format = ExternalImageFormat.Bgra8, bool nt = true, bool mutex = true)
    {
        (Width, Height, _nt, _format) = (width, height, nt, format);
        IDXGIFactory4* factory;
        Check(CreateDXGIFactory1(__uuidof<IDXGIFactory4>(), (void**)&factory));
        IDXGIAdapter* adapter;
        var id = new LUID { LowPart = (uint)luid, HighPart = (int)(luid >> 32) };
        Check(factory->EnumAdapterByLuid(id, __uuidof<IDXGIAdapter>(), (void**)&adapter));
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
            )
        );
        _ = adapter->Release();
        _ = factory->Release();
        _device = device;
        _context = context;
        D3D11_RESOURCE_MISC_FLAG shared = mutex
            ? D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX
            : D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_SHARED;
        var description = new D3D11_TEXTURE2D_DESC
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = format == ExternalImageFormat.Rgba8 ? DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM : DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
            SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
            Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT,
            BindFlags = (uint)(D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET | D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE),
            MiscFlags = (uint)shared | (nt ? (uint)D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_SHARED_NTHANDLE : 0),
        };
        ID3D11Texture2D* texture;
        Check(device->CreateTexture2D(&description, null, &texture));
        _texture = texture;
        if (mutex)
        {
            IDXGIKeyedMutex* keyed;
            Check(texture->QueryInterface(__uuidof<IDXGIKeyedMutex>(), (void**)&keyed));
            _mutex = keyed;
        }
    }

    /// <summary>
    /// Gets the width.
    /// </summary>
    public int Width { get; }

    /// <summary>
    /// Gets the height.
    /// </summary>
    public int Height { get; }

    /// <summary>
    /// Shares the texture with a surface and closes the handle at once, where it is one that is closed.
    /// </summary>
    /// <param name="surface">The surface.</param>
    /// <param name="width">The width told; the texture's when 0.</param>
    /// <param name="format">The format told; the texture's when null.</param>
    /// <returns>The image.</returns>
    public ExternalImage ImportInto(ExternalSurface surface, int width = 0, ExternalImageFormat? format = null)
    {
        width = width == 0 ? Width : width;
        if (!_nt)
        {
            IDXGIResource* resource;
            Check(_texture->QueryInterface(__uuidof<IDXGIResource>(), (void**)&resource));
            HANDLE shared;
            Check(resource->GetSharedHandle(&shared));
            _ = resource->Release();
            return surface.Import(ExternalImageHandle.FromSharedHandle(shared), width, Height, format ?? _format);
        }

        IDXGIResource1* resource1;
        Check(_texture->QueryInterface(__uuidof<IDXGIResource1>(), (void**)&resource1));
        HANDLE handle;
        Check(resource1->CreateSharedHandle(null, DXGI.DXGI_SHARED_RESOURCE_READ | (uint)DXGI.DXGI_SHARED_RESOURCE_WRITE, null, &handle));
        _ = resource1->Release();
        try
        {
            return surface.Import(ExternalImageHandle.FromNtHandle(handle), width, Height, format ?? _format);
        }
        finally
        {
            _ = CloseHandle(handle);
        }
    }

    /// <summary>
    /// Takes the mutex.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>Whether it was free with that key now.</returns>
    public bool Take(ulong key)
    {
        HRESULT result = _mutex->AcquireSync(key, 0);
        Check(result);
        return result == S.S_OK;
    }

    /// <summary>
    /// Gives the mutex back.
    /// </summary>
    /// <param name="key">The key.</param>
    public void Give(ulong key) => Check(_mutex->ReleaseSync(key));

    /// <summary>
    /// Writes the picture's pixels, with the mutex taken.
    /// </summary>
    /// <param name="pixels">The rows with no gap, 4 bytes a pixel in the texture's format.</param>
    public void Draw(ReadOnlySpan<byte> pixels)
    {
        fixed (byte* data = pixels)
        {
            _context->UpdateSubresource((ID3D11Resource*)_texture, 0, null, data, (uint)(Width * 4), 0);
        }
    }

    /// <summary>
    /// Draws a picture as an app does: takes key 0, draws, and gives key 1.
    /// </summary>
    /// <param name="pixels">The pixels.</param>
    public void DrawFrame(ReadOnlySpan<byte> pixels)
    {
        Assert.True(Take(0));
        Draw(pixels);
        Give(1);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_mutex is not null)
        {
            _ = _mutex->Release();
        }

        _ = _texture->Release();
        _context->ClearState();
        _context->Flush();
        _ = _context->Release();
        _ = _device->Release();
    }

    private static void Check(HRESULT result)
    {
        if (result < 0)
        {
            throw new InvalidOperationException($"The app's D3D11 call failed (0x{(int)result:X8}).");
        }
    }
}
