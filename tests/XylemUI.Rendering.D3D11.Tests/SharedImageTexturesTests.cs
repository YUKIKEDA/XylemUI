using System.Numerics;
using TerraFX.Interop.DirectX;

namespace XylemUI.Rendering.D3D11.Tests;

// The textures of the images that the renderers on one device share (design §2.7, "別の窓へ移す時"; row RP1), on WARP offscreen.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed unsafe class SharedImageTexturesTests(UiThreadFixture ui)
{
    private static readonly Color Clear = Color.FromRgb(0x2A2A2A);

    /// <summary>
    /// An image that one renderer uploaded is drawn by another on the same device with no upload, also after the first is gone, and
    /// its next pixels go into the same texture. What was released goes with the last renderer, and the rest with the device.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two offscreen renderers on one device; an image of 32 x 32, and a second cache of images of its own.
    ///
    /// Steps:
    /// - Draw the image with each, and the second cache's image with the second renderer in between. Dispose the first; rewrite the
    ///   image and draw it. Dispose the second renderer, make a third, and draw the image; release the image and dispose the third.
    ///
    /// Expected:
    /// - Only the first renderer makes a texture of the image, and the frames equal those of a renderer that draws alone. The second
    ///   renderer uploads the rewritten pixels and makes no texture; the third uploads nothing. After the release the device's
    ///   references are those of before.
    /// </remarks>
    [Fact]
    public void Images_AreUploadedOnce_AndOutliveTheRendererThatUploadedThem() =>
        ui.Invoke(() =>
        {
            using D3D11DeviceResources shared = D3D11DeviceResources.CreateOn(D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP, featureLevel10: false);
            uint before = References(shared);
            Color[][] alone = DrawnAlone(shared);
            Assert.Equal(before, References(shared));
            Assert.NotEqual(alone[0], alone[1]);

            var images = new TextureCache();
            ImageHandle still = images.Add(32, 32, Pixels(0));
            var first = D3D11Renderer.Create(shared, 0, 64, 64, composed: false);
            var second = D3D11Renderer.Create(shared, 0, 64, 64, composed: false);
            first.Draw([List(still)], Clear, null, images);
            second.Draw([List(still)], Clear, null, images);
            Assert.Equal(alone[0], second.CaptureFrame());
            Assert.Equal((1, 1, 0, 0), (first.ImageUploads, first.ImageTexturesMade, second.ImageUploads, second.ImageTexturesMade));

            var others = new TextureCache();
            ImageHandle other = others.Add(32, 32, Pixels(1));
            second.Draw([List(other)], Clear, null, others);
            Assert.Equal(alone[1], second.CaptureFrame());
            others.Release(other);

            first.Dispose();
            images.Rewrite(still, Pixels(1));
            second.Draw([List(still)], Clear, null, images);
            Assert.Equal(alone[1], second.CaptureFrame());
            Assert.Equal((2, 1), (second.ImageUploads, second.ImageTexturesMade));

            second.Dispose();
            var third = D3D11Renderer.Create(shared, 0, 64, 64, composed: false);
            third.Draw([List(still)], Clear, null, images);
            Assert.Equal(alone[1], third.CaptureFrame());
            Assert.Equal((0, 1), (third.ImageUploads, third.ImageTextureCount));

            images.Release(still);
            third.Dispose();
            Assert.Equal(before, References(shared));
        });

    // The frames of a renderer that draws its own image with each of the two pixels.
    private static Color[][] DrawnAlone(D3D11DeviceResources shared)
    {
        var images = new TextureCache();
        ImageHandle image = images.Add(32, 32, Pixels(0));
        using var renderer = D3D11Renderer.Create(shared, 0, 64, 64, composed: false);
        renderer.Draw([List(image)], Clear, null, images);
        Color[] first = renderer.CaptureFrame();
        images.Rewrite(image, Pixels(1));
        renderer.Draw([List(image)], Clear, null, images);
        Color[] second = renderer.CaptureFrame();
        images.Release(image);
        return [first, second];
    }

    private static DisplayList List(ImageHandle image)
    {
        var list = new DisplayList();
        list.DrawImage(4, 4, 32, 32, image, new Vector4(0, 0, 32, 32));
        list.DrawImage(44, 4, 8, 8, image, new Vector4(0, 0, 32, 32));
        return list;
    }

    private static byte[] Pixels(int seed)
    {
        byte[] pixels = new byte[32 * 32 * 4];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (i & 3) == 3 ? (byte)255 : (byte)((i * 7) + (seed * 90));
        }

        return pixels;
    }

    private static uint References(D3D11DeviceResources shared)
    {
        _ = shared.Device->AddRef();
        return shared.Device->Release();
    }
}
