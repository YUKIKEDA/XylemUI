using System.Runtime.CompilerServices;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Text;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The texture array of one kind of the glyph atlas's pages, a slice per page, and the id of the page each slice holds. It belongs to
/// the device's resources, and every renderer that borrows them draws from it, so that a glyph one window sent is there for the others
/// (design §6.0.1, "グリフアトラス").
/// </summary>
/// <param name="coverage">The kind.</param>
/// <param name="format">The format of its pixels.</param>
internal sealed unsafe class AtlasTextures(GlyphCoverage coverage, DXGI_FORMAT format)
{
    private ID3D11Texture2D* _texture;
    private int _pageSize;
    private long[] _pageIds = [];

    /// <summary>Gets the view the shaders read; null before the first glyph.</summary>
    public ID3D11ShaderResourceView* View { get; private set; }

    /// <summary>Gets the number of slices.</summary>
    public int Slices { get; private set; }

    /// <summary>Gets the number of whole pages uploaded so far.</summary>
    public int PageUploads { get; private set; }

    /// <summary>Gets the number of regions uploaded so far.</summary>
    public int RegionUploads { get; private set; }

    /// <summary>
    /// Sends the kind's changes since the last upload (design §5.0.3). The array is made again, keeping the slices that are still valid,
    /// when the kind has more pages than slices, or when its extra pages were dropped (so that the GPU memory goes back to MaxPages
    /// pages, design §5.3). The caller clears the atlas's dirty regions once every kind was sent.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="context">Its immediate context.</param>
    /// <param name="atlas">The atlas.</param>
    public void Upload(ID3D11Device* device, ID3D11DeviceContext* context, GlyphAtlas atlas)
    {
        int pages = atlas.GetPageCount(coverage);
        if (pages == 0)
        {
            return;
        }

        int pageSize = atlas.GetPageSize(coverage);
        int slices = Math.Max(pages, atlas.GetMaxPages(coverage));
        if (_texture is null || pageSize != _pageSize || pages > Slices || Slices > slices)
        {
            Resize(device, context, pageSize, _texture is null || pages > Slices ? pages : slices);
        }

        UploadPages(context, atlas, pages);
    }

    /// <summary>Releases the texture and its view.</summary>
    public void Dispose()
    {
        ComReference.Release((IUnknown*)View);
        ComReference.Release((IUnknown*)_texture);
        View = null;
        _texture = null;
    }

    private void UploadPages(ID3D11DeviceContext* context, GlyphAtlas atlas, int pages)
    {
        int rowBytes = _pageSize * GlyphAtlas.BytesPerPixel(coverage);
        int bytesPerPixel = GlyphAtlas.BytesPerPixel(coverage);

        // Whole pages first: a page whose id changed is another page (new, or dropped and added again); its regions are in it.
        ulong wholePages = 0;
        for (int page = 0; page < pages; page++)
        {
            long id = atlas.GetPageId(coverage, page);
            if (_pageIds[page] == id)
            {
                continue;
            }

            fixed (byte* pixels = atlas.GetPagePixels(coverage, page))
            {
                context->UpdateSubresource((ID3D11Resource*)_texture, (uint)page, null, pixels, (uint)rowBytes, 0);
            }

            _pageIds[page] = id;
            wholePages |= page < 64 ? 1UL << page : 0;
            PageUploads++;
        }

        foreach (AtlasRegion region in atlas.DirtyRegions)
        {
            if (region.Coverage != coverage || (region.Page < 64 && (wholePages & (1UL << region.Page)) != 0))
            {
                continue;
            }

            var box = new D3D11_BOX(region.X, region.Y, 0, region.X + region.Width, region.Y + region.Height, 1);
            fixed (byte* pixels = atlas.GetPagePixels(coverage, region.Page))
            {
                byte* first = pixels + ((long)region.Y * rowBytes) + ((long)region.X * bytesPerPixel);
                context->UpdateSubresource((ID3D11Resource*)_texture, (uint)region.Page, &box, first, (uint)rowBytes, 0);
            }

            RegionUploads++;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Resize(ID3D11Device* device, ID3D11DeviceContext* context, int pageSize, int slices)
    {
        var description = new D3D11_TEXTURE2D_DESC
        {
            Width = (uint)pageSize,
            Height = (uint)pageSize,
            MipLevels = 1,
            ArraySize = (uint)slices,
            Format = format,
            SampleDesc = new DXGI_SAMPLE_DESC(1, 0),
            Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT,
            BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE,
        };
        ID3D11Texture2D* texture;
        HResults.ThrowIfFailed(device->CreateTexture2D(&description, null, &texture), "ID3D11Device::CreateTexture2D");
        ID3D11ShaderResourceView* view;
        HRESULT result = device->CreateShaderResourceView((ID3D11Resource*)texture, null, &view);
        if (result < 0)
        {
            _ = texture->Release();
            HResults.ThrowIfFailed(result, "ID3D11Device::CreateShaderResourceView");
        }

        // The slices that stay valid are copied on the GPU; the others are uploaded whole by UploadPages (their id is 0).
        long[] ids = new long[slices];
        if (_texture is not null && pageSize == _pageSize)
        {
            int kept = Math.Min(slices, Slices);
            for (int slice = 0; slice < kept; slice++)
            {
                context->CopySubresourceRegion((ID3D11Resource*)texture, (uint)slice, 0, 0, 0, (ID3D11Resource*)_texture, (uint)slice, null);
            }

            Array.Copy(_pageIds, ids, kept);
        }

        Dispose();
        _texture = texture;
        View = view;
        _pageSize = pageSize;
        Slices = slices;
        _pageIds = ids;
    }
}
