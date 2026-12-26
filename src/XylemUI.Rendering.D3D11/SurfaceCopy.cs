using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// A copy of an app's picture on the relay's device (design §5.0.5, "UI のフレームを守る写し"): a texture shared with the renderers'
/// devices, whose keyed mutex, always of key 0, orders the relay's writing after the renderers' reading on the GPU.
/// </summary>
internal sealed unsafe class SurfaceCopy : SurfacePicture
{
    private ID3D11Texture2D* _texture;
    private IDXGIKeyedMutex* _mutex;
    private bool _released;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurfaceCopy"/> class.
    /// </summary>
    /// <param name="device">The relay's device.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="format">The format.</param>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    /// <exception cref="InvalidOperationException">The texture could not be made.</exception>
    public SurfaceCopy(ID3D11Device* device, int width, int height, ExternalImageFormat format)
        : base(width, height)
    {
        Format = format;
        var description = new D3D11_TEXTURE2D_DESC
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = SurfaceRelay.DxgiFormat(format),
            SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
            Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT,
            BindFlags = (uint)(D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET),
            MiscFlags = (uint)D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX,
        };
        ID3D11Texture2D* texture;
        HResults.ThrowIfFailed(device->CreateTexture2D(&description, null, &texture), "ID3D11Device::CreateTexture2D");
        _texture = texture;
        IDXGIResource* resource = null;
        try
        {
            IDXGIKeyedMutex* mutex;
            HResults.ThrowIfFailed(texture->QueryInterface(__uuidof<IDXGIKeyedMutex>(), (void**)&mutex), "QueryInterface(IDXGIKeyedMutex)");
            _mutex = mutex;
            HResults.ThrowIfFailed(texture->QueryInterface(__uuidof<IDXGIResource>(), (void**)&resource), "QueryInterface(IDXGIResource)");
            HANDLE handle;
            HResults.ThrowIfFailed(resource->GetSharedHandle(&handle), "IDXGIResource::GetSharedHandle");
            Handle = handle;
        }
        catch
        {
            Release();
            throw;
        }
        finally
        {
            if (resource is not null)
            {
                _ = resource->Release();
            }
        }
    }

    /// <summary>
    /// Gets the format.
    /// </summary>
    public ExternalImageFormat Format { get; }

    /// <summary>
    /// Gets the handle the renderers open it with, valid until <see cref="Release"/>.
    /// </summary>
    public HANDLE Handle { get; }

    /// <summary>
    /// Gets the texture on the relay's device.
    /// </summary>
    public ID3D11Resource* Texture => (ID3D11Resource*)_texture;

    /// <summary>
    /// Gets a value indicating whether the relay released it: no surface shows it any more. Any thread reads it.
    /// </summary>
    public bool IsReleased => Volatile.Read(ref _released);

    /// <summary>
    /// Takes the mutex for the relay's writing. No renderer draws the copy now, so it is free.
    /// </summary>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    public void Take() => SurfaceViews.Take(_mutex);

    /// <summary>
    /// Gives the mutex back after the commands of the writing.
    /// </summary>
    /// <exception cref="GpuDeviceLostException">The device was lost.</exception>
    public void GiveBack() => HResults.ThrowIfFailed(_mutex->ReleaseSync(0), "IDXGIKeyedMutex::ReleaseSync");

    /// <summary>
    /// Releases the texture on the relay's device; a renderer that opened it keeps it until it lets it go.
    /// </summary>
    public void Release()
    {
        Volatile.Write(ref _released, true);
        if (_mutex is not null)
        {
            _ = _mutex->Release();
            _mutex = null;
        }

        if (_texture is not null)
        {
            _ = _texture->Release();
            _texture = null;
        }
    }
}
