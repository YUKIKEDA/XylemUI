using System.Numerics;
using System.Runtime.CompilerServices;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Text;

namespace XylemUI.Rendering.D3D11.Tests;

// The device that the renderers of a process's windows borrow (row MW1, design §6.0.1, "デバイスの共有の物"): the second compiles
// nothing, each draws its own frame, and one that goes takes nothing of the others' and leaves nothing behind. Offscreen on WARP, but
// for the test of the swap chain, which needs a window.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed unsafe class SharedDeviceTests(UiThreadFixture ui)
{
    private static readonly Color Clear = Color.FromRgb(0x2A2A2A);
    private static readonly Color Red = Color.FromRgb(0xCC2020);
    private static readonly Color Blue = Color.FromRgb(0x2040CC);

    /// <summary>
    /// A second renderer on the device of the first draws with the first one's shaders, also a command in a state and paths.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The resources of a WARP device.
    ///
    /// Steps:
    /// - Create a renderer that borrows them and draw a rectangle and a path inside a clip, and a path outside.
    ///   Create a second one, and draw the same.
    ///
    /// Expected:
    /// - Both renderers hold the resources' pixel shaders, and both drew the rectangle.
    /// </remarks>
    [Fact]
    public void SecondRenderer_OnTheSameDevice_TakesItsShaders() =>
        ui.Invoke(() =>
        {
            using D3D11DeviceResources shared = Resources();
            using var first = D3D11Renderer.Create(shared, 0, 64, 32, composed: false);
            Draw(first, Red, x: 0);

            using var second = D3D11Renderer.Create(shared, 0, 48, 40, composed: false);
            Draw(second, Blue, x: 8);

            Assert.True(ShadersOf(first) == shared.PixelShaders && ShadersOf(second) == shared.PixelShaders);
            Assert.Equal((Red, Clear), (first.ReadPixel(4, 4), first.ReadPixel(40, 4)));
            Assert.Equal((Clear, Blue), (second.ReadPixel(4, 4), second.ReadPixel(12, 4)));
        });

    /// <summary>
    /// Two renderers that draw in turns on one device draw what each draws alone: no target, clip, or blend state of one stays for
    /// the other.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two renderers of different sizes on one WARP device, and one of each size on a device of its own.
    ///
    /// Steps:
    /// - Draw three frames in turns: the first renderer's with a rectangle in a clip and an opacity group, the second's with a plain
    ///   rectangle. Draw the same frames on the renderers of their own devices. Read every frame back.
    ///
    /// Expected:
    /// - The frames are equal, pixel by pixel.
    /// </remarks>
    [Fact]
    public void Renderers_DrawingInTurns_DrawAsEachDoesAlone() =>
        ui.Invoke(() =>
        {
            using D3D11DeviceResources shared = Resources();
            using var first = D3D11Renderer.Create(shared, 0, 64, 32, composed: false);
            using var second = D3D11Renderer.Create(shared, 0, 48, 40, composed: false);
            using var firstAlone = D3D11Renderer.CreateOffscreen(64, 32);
            using var secondAlone = D3D11Renderer.CreateOffscreen(48, 40);
            for (int turn = 0; turn < 3; turn++)
            {
                DisplayList stated = Stated(Red, turn * 4);
                var plain = new DisplayList();
                plain.FillRect(turn, turn, 30, 30, Blue);

                first.Draw(stated, Clear);
                second.Draw(plain, Clear);
                firstAlone.Draw(stated, Clear);
                secondAlone.Draw(plain, Clear);

                Assert.Equal(firstAlone.CaptureFrame(), first.CaptureFrame());
                Assert.Equal(secondAlone.CaptureFrame(), second.CaptureFrame());
            }
        });

    /// <summary>
    /// Disposing a renderer that borrows the device leaves the others drawing, the commands in a state included, and one made after
    /// it too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two renderers on one WARP device that drew nothing yet.
    ///
    /// Steps:
    /// - Dispose the first. Draw a rectangle inside a clip with the second. Create a third on the device and draw with it.
    ///
    /// Expected:
    /// - The second's and the third's frames have the rectangle.
    /// </remarks>
    [Fact]
    public void Dispose_OfABorrower_LeavesTheSharedObjectsToTheOthers() =>
        ui.Invoke(() =>
        {
            using D3D11DeviceResources shared = Resources();
            var first = D3D11Renderer.Create(shared, 0, 64, 32, composed: false);
            using var second = D3D11Renderer.Create(shared, 0, 64, 32, composed: false);
            first.Dispose();
            Draw(second, Red, x: 0);
            using var third = D3D11Renderer.Create(shared, 0, 64, 32, composed: false);
            Draw(third, Blue, x: 0);

            Assert.Equal(Red, second.ReadPixel(4, 4));
            Assert.Equal(Blue, third.ReadPixel(4, 4));
        });

    /// <summary>
    /// Renderers made, drawn with, and disposed one after another on one device leave no object of the device alive: each live
    /// object holds a reference to the device, and the number of those does not grow.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The resources of a WARP device, with every shader made.
    ///
    /// Steps:
    /// - Create an offscreen renderer that borrows them, draw a rectangle in a clip and an opacity group, and dispose it. Read the
    ///   device's reference count. Do the same 20 times more and read it again.
    ///
    /// Expected:
    /// - The two counts are equal.
    /// </remarks>
    [Fact]
    public void OpeningAndClosingManyTimes_LeavesNoObjectAlive() =>
        ui.Invoke(() =>
        {
            using D3D11DeviceResources shared = Resources();
            OpenAndClose(shared);
            uint once = References(shared);
            for (int i = 0; i < 20; i++)
            {
                OpenAndClose(shared);
            }

            Assert.Equal(once, References(shared));
        });

    /// <summary>
    /// A window whose renderer was disposed can get a new swap chain on the same device at once, 20 times: the old one is destroyed
    /// with the renderer, not when the device next flushes (Microsoft's page of <c>ID3D11DeviceContext::Flush</c>, "Deferred
    /// Destruction Issues with Flip Presentation Swap Chains").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window, and the resources of a WARP device.
    ///
    /// Steps:
    /// - 20 times: create a renderer for the window that borrows them, draw, present, and dispose it.
    ///
    /// Expected:
    /// - Every creation succeeds, and the device's reference count is the same after the first and after the last.
    /// </remarks>
    [Fact]
    public void Dispose_DestroysTheSwapChain_SoTheWindowGetsAnotherAtOnce() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("shared device", 200, 100);
            (int width, int height) = window.ClientSize;
            using D3D11DeviceResources shared = Resources();
            uint once = 0;
            for (int i = 0; i < 20; i++)
            {
                using (var renderer = D3D11Renderer.Create(shared, window.Handle, width, height, composed: false))
                {
                    Draw(renderer, Red, x: 0);
                    renderer.Present();
                }

                once = i == 0 ? References(shared) : once;
            }

            Assert.Equal(once, References(shared));
        });

    /// <summary>
    /// The Windows host makes one device for its windows: the second window it opens draws on the first one's, with its
    /// shaders.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host whose windows draw on WARP, with one hidden window.
    ///
    /// Steps:
    /// - Open a second hidden window, and draw rectangles and paths in it.
    ///
    /// Expected:
    /// - The two renderers hold the same device and the same pixel shaders. Each drew.
    /// </remarks>
    [Fact]
    public void WindowsOfAHost_DrawOnOneDevice() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp { UseWarp = true };
            using var firstCore = new WindowCore(new UiTree(), app.Settings, app.Clipboard, null, null, null);
            using IPlatformWindow first = app.OpenWindow(firstCore, Hidden("first"));
            D3D11Renderer firstRenderer = ((Win32PlatformWindow)first).Renderer;
            Draw(firstRenderer, Red, x: 0);

            using var secondCore = new WindowCore(new UiTree(), app.Settings, app.Clipboard, null, null, null);
            using IPlatformWindow second = app.OpenWindow(secondCore, Hidden("second"));
            D3D11Renderer secondRenderer = ((Win32PlatformWindow)second).Renderer;
            Draw(secondRenderer, Blue, x: 0);

            Assert.True(ShadersOf(firstRenderer) == ShadersOf(secondRenderer));
            Assert.NotSame(firstRenderer, secondRenderer);
            Assert.Equal((nint)DeviceOf(firstRenderer), (nint)DeviceOf(secondRenderer));

            static WindowSpec Hidden(string title) =>
                new()
                {
                    Title = title,
                    Width = 200,
                    Height = 100,
                };
        });

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_device")]
    private static extern ref ID3D11Device* DeviceOf(D3D11Renderer renderer);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_pixelShaders")]
    private static extern ref ID3D11PixelShader*[]? ShadersOf(D3D11Renderer renderer);

    /// <summary>
    /// A renderer that cannot be made on a device others use throws, is not made on WARP in place of the device, and leaves no object
    /// of the device alive; the others go on (design §5.0.2, "作る時の WARP への切り替え").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A renderer on the resources of a WARP device; the creation hook makes the next renderer on WARP fail.
    ///
    /// Steps:
    /// - Read the device's reference count, and create a second renderer. Read the count again, draw with the first, and create a
    ///   third.
    ///
    /// Expected:
    /// - The second throws <see cref="InvalidOperationException"/> and the two counts are equal. The first and the third draw.
    /// </remarks>
    [Fact]
    public void Create_ThatFails_LeavesTheOthersAndNoObjectAlive() =>
        ui.Invoke(() =>
        {
            using D3D11DeviceResources shared = Resources();
            OpenAndClose(shared);
            using var first = D3D11Renderer.Create(shared, 0, 64, 32, composed: false);
            uint before = References(shared);
            RendererCreationFaults.Fail(hardware: 0, warp: 1);
            try
            {
                _ = Assert.Throws<InvalidOperationException>(() => D3D11Renderer.Create(shared, 0, 64, 32, composed: false));
            }
            finally
            {
                RendererCreationFaults.Fail(0, 0);
            }

            Assert.Equal(before, References(shared));
            Draw(first, Red, x: 0);
            using var third = D3D11Renderer.Create(shared, 0, 64, 32, composed: false);
            Draw(third, Blue, x: 0);
            Assert.Equal((Red, Blue), (first.ReadPixel(4, 4), third.ReadPixel(4, 4)));
        });

    /// <summary>
    /// Two renderers that borrow the device's resources draw from one set of the glyph atlas's textures (design §6.0.1,
    /// "グリフアトラス"): the glyphs one sent are there for the other, and each draws what it draws alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two renderers on one WARP device, with one atlas and the test font; and one renderer of each size on a device of its own, with
    ///   one atlas each.
    ///
    /// Steps:
    /// - Draw "H日" with the first and then with the second. Draw "HW" with the second, whose "W" is new and whose "H" is at the same
    ///   place (a glyph at another quarter of a pixel is a glyph of its own), and then with the first. Draw the same on the renderers of
    ///   their own devices. Read every frame back.
    ///
    /// Expected:
    /// - The second's first frame sends nothing, the frame with "W" sends one region, and the first's after it nothing.
    /// - The frames are equal to those drawn alone, pixel by pixel.
    /// </remarks>
    [Fact]
    public void Renderers_ShareTheGlyphTextures() =>
        ui.Invoke(() =>
        {
            using D3D11DeviceResources shared = Resources();
            using var first = D3D11Renderer.Create(shared, 0, 120, 60, composed: false);
            using var second = D3D11Renderer.Create(shared, 0, 100, 50, composed: false);
            using var firstAlone = D3D11Renderer.CreateOffscreen(120, 60);
            using var secondAlone = D3D11Renderer.CreateOffscreen(100, 50);
            using var font = new Font(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestSans.ttf")));
            using var shaper = new TextShaper();
            using var rasterizer = new DirectWriteGlyphRasterizer();
            using var atlas = new GlyphAtlas(rasterizer);
            using var firstAtlas = new GlyphAtlas(rasterizer);
            using var secondAtlas = new GlyphAtlas(rasterizer);

            Color[] firstFrame = Draw(first, atlas, "H日");
            (int, int) sent = (first.AtlasPageUploads, first.AtlasRegionUploads);
            Color[] secondFrame = Draw(second, atlas, "H日");
            (int, int) sentBySecond = (second.AtlasPageUploads, second.AtlasRegionUploads);
            Color[] secondNew = Draw(second, atlas, "HW");
            (int, int) sentNew = (second.AtlasPageUploads, second.AtlasRegionUploads);
            Color[] firstNew = Draw(first, atlas, "HW");

            Assert.Equal(sent, sentBySecond);
            Assert.Equal((sent.Item1, sent.Item2 + 1), sentNew);
            Assert.Equal(sentNew, (first.AtlasPageUploads, first.AtlasRegionUploads));
            Assert.Equal(Draw(firstAlone, firstAtlas, "H日"), firstFrame);
            Assert.Equal(Draw(secondAlone, secondAtlas, "H日"), secondFrame);
            Assert.Equal(Draw(secondAlone, secondAtlas, "HW"), secondNew);
            Assert.Equal(Draw(firstAlone, firstAtlas, "HW"), firstNew);
            Assert.NotEqual(secondFrame, secondNew);

            Color[] Draw(D3D11Renderer renderer, GlyphAtlas glyphs, string text)
            {
                glyphs.BeginFrame();
                var list = new DisplayList();
                _ = list.DrawText(shaper.Shape(font, text, TextLanguage.FromTag("ja")), font, 32, glyphs, 10, 40, Red);
                list.ResolveGlyphs(glyphs);
                renderer.Draw(list, Clear, glyphs);
                return renderer.CaptureFrame();
            }
        });

    /// <summary>
    /// The renderers of two windows on one device show the same external surface, whose copies come from a device of their own
    /// (design §5.0.5, "2 つの場所", "裏のスレッドとデバイス"), and leave nothing of them on the shared one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two renderers on the resources of a WARP device, and a surface that both draw at 16 x 16.
    ///
    /// Steps:
    /// - Read the device's reference count before the renderers are made. Give a red picture and draw with both; give a blue one and
    ///   draw with both. Dispose the first renderer, give a red one, and draw with the second. Dispose all and read the count again.
    ///
    /// Expected:
    /// - Each frame has the picture's color where the surface is. The two counts are equal.
    /// </remarks>
    [Fact]
    public void Renderers_OnTheSameDevice_ShowOneExternalSurface() =>
        ui.Invoke(() =>
        {
            using D3D11DeviceResources shared = Resources();
            OpenAndClose(shared);
            uint before = References(shared);
            var first = D3D11Renderer.Create(shared, 0, 64, 32, composed: false);
            var second = D3D11Renderer.Create(shared, 0, 48, 40, composed: false);
            ExternalSurface.AddTarget(second);
            var tree = new UiTree();
            UiWindow.Current = tree.MainWindow;
            ExternalSurface surface = null!;
            ScopeHandle scope = Scope.Create(
                () =>
                {
                    surface = new ExternalSurface();
                    Scope.OnCleanup(surface.Dispose);
                    _ = Elements.ExternalSurfaceView(surface);
                },
                nameof(SharedDeviceTests)
            );
            UiWindow.Current = null;
            var list = new DisplayList();
            list.DrawSurface(8, 8, 16, 16, surface, new Vector4(0, 0, 16, 16));

            // Each window has a cache of its own, whose queues its renderer empties.
            (TextureCache firstImages, TextureCache secondImages) = (new TextureCache(), new TextureCache());

            foreach (Color color in new[] { Red, Blue })
            {
                Give(color);
                first.Draw([list], Clear, null, firstImages);
                second.Draw([list], Clear, null, secondImages);
                Assert.Equal((color, Clear), (first.ReadPixel(12, 12), first.ReadPixel(30, 12)));
                Assert.Equal((color, Clear), (second.ReadPixel(12, 12), second.ReadPixel(30, 12)));
            }

            first.Dispose();
            Give(Red);
            second.Draw([list], Clear, null, secondImages);
            Assert.Equal(Red, second.ReadPixel(12, 12));

            Scope.Dispose(scope);
            ExternalSurface.RemoveTarget(second);
            second.Dispose();
            Assert.Equal(before, References(shared));

            void Give(Color color)
            {
                byte[] pixels = [.. Enumerable.Repeat((byte[])[color.B, color.G, color.R, 255], 16 * 16).SelectMany(static pixel => pixel)];
                _ = surface.UpdatePixels(pixels, 16, 16, 64, ExternalImageFormat.Bgra8);
                ExternalSurface.WaitForCopies();
                Assert.True(ExternalSurface.ShowNewest(tree.Surfaces));
            }
        });

    private static D3D11DeviceResources Resources() => D3D11DeviceResources.CreateOn(D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP, featureLevel10: false);

    private static uint References(D3D11DeviceResources shared)
    {
        _ = shared.Device->AddRef();
        return shared.Device->Release();
    }

    private static void OpenAndClose(D3D11DeviceResources shared)
    {
        using var renderer = D3D11Renderer.Create(shared, 0, 64, 32, composed: false);
        Draw(renderer, Red, x: 0);
        renderer.Present();
    }

    private static void Draw(D3D11Renderer renderer, Color color, float x) => renderer.Draw(Stated(color, x), Clear);

    // A 16 x 16 rectangle at (x, 0) and a path in it, cut by a clip of its size, a group at half the opacity of two rectangles, and a path
    // outside every state: every kind of shader the resources hold for paths.
    private static DisplayList Stated(Color color, float x)
    {
        var list = new DisplayList();
        list.PushClip(x, 0, 16, 16, default);
        list.FillRect(x, 0, 32, 32, color);
        PathGeometry triangle = PathGeometry.Parse("M0 0L6 0L0 6Z");
        list.PushTransform(System.Numerics.Matrix3x2.CreateTranslation(x + 8, 8));
        list.FillPath(triangle, Clear);
        list.Pop();
        list.Pop();
        list.FillPath(triangle, color);
        list.PushOpacity(0.5f);
        list.FillRect(x, 20, 16, 8, color);
        list.FillRect(x + 4, 20, 4, 8, color);
        list.Pop();
        return list;
    }
}
