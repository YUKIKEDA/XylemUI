using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11.Tests;

// Row TB1's fourth implementation PR (design §6.0.2, "Mica の描き方"): a window opened with Mica has no redirection bitmap, asks
// DWM for the system backdrop, draws grayscale text into a composition swap chain with premultiplied alpha, and clears with
// transparency; the core and the theme read it from the surface. A swap chain that cannot be made leaves the window opaque.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed unsafe class MicaWindowTests(UiThreadFixture ui)
{
    private static readonly Color Background = Color.FromRgb(0xFFFFFF);
    private static readonly Color Red = Color.FromRgb(0xFF0000);

    /// <summary>
    /// A window opened with <see cref="WindowBackdrop.Mica"/> shows the OS's material: it has <c>WS_EX_NOREDIRECTIONBITMAP</c>, DWM's
    /// system backdrop is the main window's, its renderer has a composition swap chain, its text is grayscale, and the core clears
    /// with transparency and tells the surface. A frame's pixels where nothing is drawn have alpha 0 in the back buffer (design
    /// §6.0.2, "確かめ方", Mica windows).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows 11 build 22621 or later; a Windows host whose windows draw on WARP, and a window core.
    ///
    /// Steps:
    /// - Open a hidden window with Mica and connect the core with a white background. Read the window's extended style, DWM's
    ///   system backdrop type, the renderer, the text rendering, the frames' clear color, and the surface. Draw a red rectangle at
    ///   (10, 10, 20, 20) over the frames' clear color and read the back buffer at (15, 15) and (60, 40).
    ///
    /// Expected:
    /// - The style has <c>WS_EX_NOREDIRECTIONBITMAP</c>; the backdrop type is <c>DWMSBT_MAINWINDOW</c>; UsesMica, IsComposed, and
    ///   the surface's UsesMica are true; the coverage is gray; the clear color is (0, 0, 0, 0).
    /// - The pixel in the rectangle is opaque red; the one outside it is (0, 0, 0, 0).
    /// </remarks>
    [Fact]
    public void MicaWindow_DrawsIntoACompositionSwapChain_AndClearsWithTransparency()
    {
        SkipBeforeMica();
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp { UseWarp = true };
            using var core = new WindowCore(null, app.Settings, app.Clipboard, null, null);
            var window = (Win32PlatformWindow)app.OpenWindow(core, "Mica", 200, 100, TitleBarKind.System, WindowBackdrop.Mica);
            core.Connect(window, new GlyphAtlas(static () => new DirectWriteGlyphRasterizer(), threads: 1), Background);
            HWND hwnd = window.Window.Hwnd;
            nint exStyle = GetWindowLongPtrW(hwnd, GWL.GWL_EXSTYLE);
            int backdrop = ReadSystemBackdrop(hwnd);

            var list = new DisplayList();
            list.FillRect(10, 10, 20, 20, Red);
            window.Renderer.Draw(list, core.Frames.ClearColor, null);
            ID3D11Texture2D* capture = window.Renderer.CaptureBackBuffer();
            Color inside;
            Color outside;
            try
            {
                inside = window.Renderer.ReadCapturedPixel(capture, 15, 15);
                outside = window.Renderer.ReadCapturedPixel(capture, 60, 40);
            }
            finally
            {
                _ = capture->Release();
            }

            Assert.NotEqual(0, exStyle & WS.WS_EX_NOREDIRECTIONBITMAP);
            Assert.Equal((int)DWM_SYSTEMBACKDROP_TYPE.DWMSBT_MAINWINDOW, backdrop);
            Assert.Equal((true, true, true), (window.UsesMica, window.Renderer.IsComposed, core.Surface.UsesMica));
            Assert.Equal(GlyphCoverage.Gray, window.Window.TextRendering.Coverage);
            Assert.Equal(default, core.Frames.ClearColor);
            Assert.Equal(Red, inside);
            Assert.Equal(default, outside);
        });
    }

    /// <summary>
    /// A window opened with <see cref="WindowBackdrop.Solid"/> stays as it was: the redirection bitmap, no system backdrop, the opaque
    /// swap chain, and the background as the clear color (design §6.0.2, "Mica の描き方": the other windows keep the flip model's
    /// opaque swap chain).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host whose windows draw on WARP, and a window core.
    ///
    /// Steps:
    /// - Open a hidden window with Solid and connect the core with a white background. Read the same values as the Mica test.
    ///
    /// Expected:
    /// - No <c>WS_EX_NOREDIRECTIONBITMAP</c>; UsesMica, IsComposed, and the surface's UsesMica are false; the clear color is white.
    /// </remarks>
    [Fact]
    public void SolidWindow_KeepsTheOpaqueSwapChain() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp { UseWarp = true };
            using var core = new WindowCore(null, app.Settings, app.Clipboard, null, null);
            var window = (Win32PlatformWindow)app.OpenWindow(core, "Solid", 200, 100, TitleBarKind.System, WindowBackdrop.Solid);
            core.Connect(window, new GlyphAtlas(static () => new DirectWriteGlyphRasterizer(), threads: 1), Background);
            nint exStyle = GetWindowLongPtrW(window.Window.Hwnd, GWL.GWL_EXSTYLE);

            Assert.Equal(0, exStyle & WS.WS_EX_NOREDIRECTIONBITMAP);
            Assert.Equal((false, false, false), (window.UsesMica, window.Renderer.IsComposed, core.Surface.UsesMica));
            Assert.Equal(Background, core.Frames.ClearColor);
        });

    /// <summary>
    /// A Mica window whose composition swap chain cannot be made is drawn opaque with the theme's color (design §6.0.2, "寿命"): the
    /// renderer has the opaque swap chain, DWM draws no system backdrop, and the window reports no Mica, so the core clears with
    /// the background.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows 11 build 22621 or later; a Windows host whose windows draw on WARP; the renderers refuse a composition swap chain.
    ///
    /// Steps:
    /// - Open a hidden window with Mica, connect a core with a white background, and read the values.
    ///
    /// Expected:
    /// - IsComposed, UsesMica, and the surface's UsesMica are false; the backdrop type is <c>DWMSBT_NONE</c>; the clear color is
    ///   white.
    /// </remarks>
    [Fact]
    public void MicaWindow_WithoutACompositionSwapChain_IsDrawnOpaque()
    {
        SkipBeforeMica();
        ui.Invoke(() =>
        {
            D3D11Renderer.RefuseComposition = true;
            try
            {
                using var app = new Win32PlatformApp { UseWarp = true };
                using var core = new WindowCore(null, app.Settings, app.Clipboard, null, null);
                var window = (Win32PlatformWindow)app.OpenWindow(core, "Refused", 200, 100, TitleBarKind.System, WindowBackdrop.Mica);
                core.Connect(window, new GlyphAtlas(static () => new DirectWriteGlyphRasterizer(), threads: 1), Background);

                Assert.Equal((false, false, false), (window.Renderer.IsComposed, window.UsesMica, core.Surface.UsesMica));
                Assert.Equal((int)DWM_SYSTEMBACKDROP_TYPE.DWMSBT_NONE, ReadSystemBackdrop(window.Window.Hwnd));
                Assert.Equal(Background, core.Frames.ClearColor);
            }
            finally
            {
                D3D11Renderer.RefuseComposition = false;
            }
        });
    }

    /// <summary>
    /// A renderer made again for a Mica window gets a composition swap chain again: the renderer that is disposed lets its
    /// DirectComposition target go before the next binds a new one to the window (design §6.0.2, "デバイスの喪失").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows 11 build 22621 or later; a hidden Mica window.
    ///
    /// Steps:
    /// - Make a composed renderer on WARP for the window, draw and present a frame, dispose it; make another and do the same.
    ///
    /// Expected:
    /// - Both renderers are composed, and nothing throws.
    /// </remarks>
    [Fact]
    public void CompositionRenderer_MadeAgainForTheWindow_IsComposed()
    {
        SkipBeforeMica();
        ui.Invoke(() =>
        {
            using var window = new Win32Window("again", 200, 100, TitleBarKind.System, mica: true);
            (int width, int height) = window.ClientSize;
            var list = new DisplayList();
            list.FillRect(10, 10, 20, 20, Red);
            bool first;
            using (var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true, composed: true))
            {
                renderer.Render(list, default);
                first = renderer.IsComposed;
            }

            using var again = D3D11Renderer.Create(window.Handle, width, height, useWarp: true, composed: true);
            again.Render(list, default);

            Assert.Equal((true, true), (first, again.IsComposed));
        });
    }

    /// <summary>
    /// A backdrop that is none of the values of <see cref="WindowBackdrop"/> is refused before a native window is made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host whose windows draw on WARP, and a window core.
    ///
    /// Steps:
    /// - Make a platform window with the backdrop 7.
    ///
    /// Expected:
    /// - <see cref="ArgumentOutOfRangeException"/> for the parameter "backdrop".
    /// </remarks>
    [Fact]
    public void PlatformWindow_RefusesABackdropOutOfRange() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp { UseWarp = true };
            using var core = new WindowCore(null, app.Settings, app.Clipboard, null, null);

            ArgumentOutOfRangeException thrown = Assert.Throws<ArgumentOutOfRangeException>(() =>
                new Win32PlatformWindow(core, new Win32PlatformSettings(), "Bad", 200, 100, useWarp: true, backdrop: (WindowBackdrop)7)
            );

            Assert.Equal("backdrop", thrown.ParamName);
        });

    private static void SkipBeforeMica()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
        {
            Assert.Skip("Windows draws the system backdrop from build 22621 on.");
        }
    }

    private static int ReadSystemBackdrop(HWND hwnd)
    {
        int value;
        HRESULT result = DwmGetWindowAttribute(hwnd, (uint)DWMWINDOWATTRIBUTE.DWMWA_SYSTEMBACKDROP_TYPE, &value, sizeof(int));
        Assert.True(result >= 0, $"DwmGetWindowAttribute failed: 0x{(int)result:X8}");
        return value;
    }
}
