using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The textures of an app's images on a GPU device, one for each slot of their <see cref="TextureCache"/> (design §5.0.4, "Passing
/// them to the renderer"). The renderers of the app's windows share them, so an image that two windows show is uploaded once. The
/// device's resources own them.
/// </summary>
/// <param name="images">The images.</param>
internal sealed unsafe class ImageTextures(TextureCache images) : IDisposable
{
    private ImageTexture[] _textures = new ImageTexture[16];

    /// <summary>
    /// Gets the images the textures are of.
    /// </summary>
    public TextureCache Images => images;

    /// <summary>
    /// Gets the texture of each slot, in an array that <see cref="LetReleasedGo"/> makes as long as the cache's table.
    /// </summary>
    public ImageTexture[] Textures => _textures;

    /// <summary>
    /// Gets or sets the number of textures: the renderer that makes one counts it.
    /// </summary>
    public int Count { get; set; }

    /// <summary>
    /// Gets or sets the number of renderers that draw with them.
    /// </summary>
    public int Renderers { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a texture that a renderer drew into was let go since a frame last ended with a flush.
    /// </summary>
    public bool PicturesReleased { get; set; }

    /// <summary>
    /// Lets go of the textures of the slots released since the last call, unless the slot's image is still the one the texture was made
    /// of.
    /// </summary>
    public void LetReleasedGo()
    {
        if (_textures.Length < images.SlotCount)
        {
            Array.Resize(ref _textures, Math.Max(images.SlotCount, _textures.Length * 2));
        }

        foreach (int slot in images.Released)
        {
            ref ImageTexture texture = ref _textures[slot];
            if (texture.View is not null && texture.Generation != images.GetSlot(slot, out _, out _, out _))
            {
                Release(ref texture);
            }
        }

        images.TakeReleased();
    }

    /// <summary>
    /// Releases the texture of a slot, when it has one.
    /// </summary>
    /// <param name="texture">The texture.</param>
    public void Release(ref ImageTexture texture)
    {
        if (texture.View is null)
        {
            return;
        }

        PicturesReleased |= texture.Target is not null;
        _ = texture.View->Release();
        ComReference.Release((IUnknown*)texture.Target);
        _ = texture.Texture->Release();
        texture = default;
        Count--;
    }

    /// <summary>
    /// Releases every texture; the device goes next.
    /// </summary>
    public void Dispose()
    {
        foreach (ref ImageTexture texture in _textures.AsSpan())
        {
            Release(ref texture);
        }
    }
}

/// <summary>
/// An image's texture, its view, its size, and the generation of the slot's image it was made of (row IM1); the target of an image
/// that a renderer draws into (<see cref="IRenderTarget.CaptureInto"/>), none for a decoded one.
/// </summary>
internal unsafe struct ImageTexture
{
    /// <summary>The texture.</summary>
    public ID3D11Texture2D* Texture;

    /// <summary>The view the shaders read; null for a slot with no texture.</summary>
    public ID3D11ShaderResourceView* View;

    /// <summary>The target a renderer draws into.</summary>
    public ID3D11RenderTargetView* Target;

    /// <summary>The width, in pixels.</summary>
    public int Width;

    /// <summary>The height, in pixels.</summary>
    public int Height;

    /// <summary>The generation of the image.</summary>
    public uint Generation;
}
