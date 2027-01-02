using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The texture a path painted for one draw goes through while the paths' shaders are not ready (design §5.0, "The first path"). Each path is
/// written over the one before it, between their draws: the context runs both in the order they are recorded.
/// </summary>
/// <remarks>
/// It is an array of one slice, so that the shader of the images in the atlas reads it too.
/// </remarks>
internal unsafe struct PaintedTexture : IDisposable
{
    private ID3D11Texture2D* _texture;
    private int _width;
    private int _height;

    /// <summary>Gets the view, or null before the first path and after <see cref="Dispose"/>.</summary>
    public ID3D11ShaderResourceView* View { get; private set; }

    /// <summary>
    /// Writes a painted path to the top left of the texture, which grows when it is too small.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="context">The immediate context.</param>
    /// <param name="pixels">The coverage of the pixels, row by row.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <exception cref="InvalidOperationException">Direct3D could not make the texture; the old one is released.</exception>
    public void Write(ID3D11Device* device, ID3D11DeviceContext* context, ReadOnlySpan<byte> pixels, int width, int height)
    {
        if (width > _width || height > _height)
        {
            int grownWidth = Math.Max(width, _width);
            int grownHeight = Math.Max(height, _height);
            Dispose();
            Make(device, grownWidth, grownHeight);
        }

        var box = new D3D11_BOX(0, 0, 0, width, height, 1);
        fixed (byte* first = pixels)
        {
            context->UpdateSubresource((ID3D11Resource*)_texture, 0, &box, first, (uint)width, 0);
        }
    }

    /// <summary>
    /// Releases the texture and its view.
    /// </summary>
    public void Dispose()
    {
        ComReference.Release((IUnknown*)View);
        ComReference.Release((IUnknown*)_texture);
        View = null;
        _texture = null;
        _width = 0;
        _height = 0;
    }

    private void Make(ID3D11Device* device, int width, int height)
    {
        var description = new D3D11_TEXTURE2D_DESC
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = DXGI_FORMAT.DXGI_FORMAT_R8_UNORM,
            SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
            Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT,
            BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE,
        };
        ID3D11Texture2D* texture;
        HResults.ThrowIfFailed(device->CreateTexture2D(&description, null, &texture), "ID3D11Device::CreateTexture2D");

        // An array, as the atlas's: a view with no description of a texture of one slice is not one.
        var viewed = new D3D11_SHADER_RESOURCE_VIEW_DESC
        {
            Format = description.Format,
            ViewDimension = D3D_SRV_DIMENSION.D3D_SRV_DIMENSION_TEXTURE2DARRAY,
        };
        viewed.Texture2DArray.MipLevels = 1;
        viewed.Texture2DArray.ArraySize = 1;
        ID3D11ShaderResourceView* view;
        HRESULT result = device->CreateShaderResourceView((ID3D11Resource*)texture, &viewed, &view);
        if (result < 0)
        {
            _ = texture->Release();
            HResults.ThrowIfFailed(result, "ID3D11Device::CreateShaderResourceView");
        }

        _texture = texture;
        View = view;
        _width = width;
        _height = height;
    }
}
