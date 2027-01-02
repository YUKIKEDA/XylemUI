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
    private static readonly Color White = Color.FromRgb(0xFFFFFF);
    private static readonly byte[] FontBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestSans.ttf"));
    private static readonly TextLanguage Japanese = TextLanguage.FromTag("ja");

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
    ///   system backdrop type, the renderer, the text rendering, the frames' clear color, and the surface. Read the swap chain's
    ///   background, draw an empty frame cleared to red, and read it again. Draw a red rectangle at (10, 10, 20, 20) over the
    ///   frames' clear color and read the back buffer at (15, 15) and (60, 40); read the swap chain's scaling.
    ///
    /// Expected:
    /// - The style has <c>WS_EX_NOREDIRECTIONBITMAP</c>; the backdrop type is <c>DWMSBT_MAINWINDOW</c>; UsesMica, IsComposed, and
    ///   the surface's UsesMica are true; the coverage is gray; the clear color is (0, 0, 0, 0).
    /// - The composition swap chain is made with <c>DXGI_SCALING_STRETCH</c>, as it must be, and is given no background color: a
    ///   frame cleared to red leaves its background as it was (design §2.11.1, "画面に出る時期", row RS1).
    /// - The pixel in the rectangle is opaque red; the one outside it is (0, 0, 0, 0).
    /// </remarks>
    [Fact]
    public void MicaWindow_DrawsIntoACompositionSwapChain_AndClearsWithTransparency()
    {
        SkipBeforeMica();
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp { UseWarp = true };
            using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer(), threads: 1);
            using var core = new WindowCore(new UiTree(), app.Settings, app.Clipboard, null, null, null);
            var spec = new WindowSpec
            {
                Title = "Mica",
                Width = 200,
                Height = 100,
                Backdrop = WindowBackdrop.Mica,
            };
            var window = (Win32PlatformWindow)app.OpenWindow(core, spec);
            core.Connect(window, atlas, Background);
            HWND hwnd = window.Window.Hwnd;
            nint exStyle = GetWindowLongPtrW(hwnd, GWL.GWL_EXSTYLE);
            int backdrop = ReadSystemBackdrop(hwnd);

            Color? background = window.Renderer.SwapChainBackground;
            window.Renderer.Draw(new DisplayList(), Red, null);
            Color? backgroundAfterRed = window.Renderer.SwapChainBackground;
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
            Assert.Equal(DXGI_SCALING.DXGI_SCALING_STRETCH, window.Renderer.SwapChainScaling);
            Assert.Equal(background, backgroundAfterRed);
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
            using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer(), threads: 1);
            using var core = new WindowCore(new UiTree(), app.Settings, app.Clipboard, null, null, null);
            var spec = new WindowSpec
            {
                Title = "Solid",
                Width = 200,
                Height = 100,
            };
            var window = (Win32PlatformWindow)app.OpenWindow(core, spec);
            core.Connect(window, atlas, Background);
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
                using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer(), threads: 1);
                using var core = new WindowCore(new UiTree(), app.Settings, app.Clipboard, null, null, null);
                var spec = new WindowSpec
                {
                    Title = "Refused",
                    Width = 200,
                    Height = 100,
                    Backdrop = WindowBackdrop.Mica,
                };
                var window = (Win32PlatformWindow)app.OpenWindow(core, spec);
                core.Connect(window, atlas, Background);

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
    /// A Mica window drawn opaque after its composition swap chain was refused shows what it draws (design §6.0.2, "寿命"): the
    /// window keeps <c>WS_EX_NOREDIRECTIONBITMAP</c>, and DWM shows its opaque flip-model swap chain without a redirection bitmap.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows 11 build 22621 or later; a Windows host whose windows draw on WARP; the renderers refuse a composition swap chain.
    ///
    /// Steps:
    /// - Open a window with Mica, turn off its DWM transitions, and show it. Present a frame filled red, wait for DWM, and read the
    ///   pixel at the middle of the client area as DWM shows it (<c>PrintWindow</c> with <c>PW_RENDERFULLCONTENT</c>, which another
    ///   window on the screen does not cover), up to 60 times until it is red.
    ///
    /// Expected:
    /// - The window still has <c>WS_EX_NOREDIRECTIONBITMAP</c>, and the pixel DWM shows is red.
    /// </remarks>
    [Fact]
    public void MicaWindow_WithoutACompositionSwapChain_IsShownOnTheScreen()
    {
        SkipBeforeMica();
        ui.Invoke(() =>
        {
            D3D11Renderer.RefuseComposition = true;
            try
            {
                using var app = new Win32PlatformApp { UseWarp = true };
                using var core = new WindowCore(new UiTree(), app.Settings, app.Clipboard, null, null, null);
                var spec = new WindowSpec
                {
                    Title = "Shown",
                    Width = 200,
                    Height = 100,
                    Backdrop = WindowBackdrop.Mica,
                };
                var window = (Win32PlatformWindow)app.OpenWindow(core, spec);
                HWND hwnd = window.Window.Hwnd;
                BOOL off = BOOL.TRUE;
                _ = DwmSetWindowAttribute(hwnd, (uint)DWMWINDOWATTRIBUTE.DWMWA_TRANSITIONS_FORCEDISABLED, &off, (uint)sizeof(BOOL));
                _ = ShowWindow(hwnd, SW.SW_SHOWNOACTIVATE);
                (int width, int height) = window.Window.ClientSize;
                var list = new DisplayList();
                list.FillRect(0, 0, width, height, Red);
                COLORREF pixel = default;
                for (int frame = 0; frame < 60 && (uint)pixel != 0x0000FFu; frame++)
                {
                    window.Renderer.Render(list, Red);
                    _ = DwmFlush();
                    pixel = ReadShownPixel(hwnd, width, height);
                }

                Assert.NotEqual(0, GetWindowLongPtrW(hwnd, GWL.GWL_EXSTYLE) & WS.WS_EX_NOREDIRECTIONBITMAP);
                Assert.Equal(0x0000FFu, (uint)pixel);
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
            using var core = new WindowCore(new UiTree(), app.Settings, app.Clipboard, null, null, null);
            using var settings = new Win32PlatformSettings();

            ArgumentOutOfRangeException thrown = Assert.Throws<ArgumentOutOfRangeException>(() =>
                new Win32PlatformWindow(core, settings, "Bad", 200, 100, backdrop: (WindowBackdrop)7)
            );

            Assert.Equal("backdrop", thrown.ParamName);
        });

    /// <summary>
    /// The composition swap chain gets premultiplied colors (design §6.0.2, "色"): a fill at 50 % alpha over the transparent clear
    /// is half its color with half alpha, and grayscale text over it has each channel equal to its alpha.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window made with Mica and a composition renderer on WARP, with grayscale text.
    ///
    /// Steps:
    /// - Draw, over the transparent clear, a red fill at alpha 128 at (10, 10) to (30, 30) and a white "H" at 32 px at (60, 50).
    ///   Read the fill's pixel and the pixels of the glyph's box.
    ///
    /// Expected:
    /// - The fill's pixel is (128, 0, 0, 128), within 1. In the glyph's box, some pixels are covered, and in each covered pixel the
    ///   three channels equal its alpha, within 1; some are covered partly.
    /// </remarks>
    [Fact]
    public void CompositionSwapChain_GetsPremultipliedFillsAndText()
    {
        SkipBeforeMica();
        ui.Invoke(() =>
        {
            using var window = new Win32Window("premultiplied", 200, 100, TitleBarKind.System, mica: true);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true, composed: true);
            renderer.TextRendering = window.TextRendering;
            using var font = new Font(FontBytes);
            using var shaper = new TextShaper();
            using var rasterizer = new DirectWriteGlyphRasterizer();
            var atlas = new GlyphAtlas(rasterizer);
            var list = new DisplayList();
            list.FillRect(10, 10, 20, 20, new Color(0xFF, 0, 0, 128));
            _ = list.DrawText(shaper.Shape(font, "H", Japanese), font, 32, atlas, 60, 50, White, GlyphCoverage.Gray);
            list.ResolveGlyphs(atlas);
            renderer.Draw(list, default, atlas);
            ID3D11Texture2D* capture = renderer.CaptureBackBuffer();
            Color fill;
            int covered = 0;
            int partly = 0;
            var notPremultiplied = new List<Color>();
            try
            {
                fill = renderer.ReadCapturedPixel(capture, 20, 20);
                for (int y = 20; y < 55; y++)
                {
                    for (int x = 60; x < 90; x++)
                    {
                        Color pixel = renderer.ReadCapturedPixel(capture, x, y);
                        if (pixel.A == 0)
                        {
                            continue;
                        }

                        covered++;
                        partly += pixel.A < 255 ? 1 : 0;
                        if (Math.Abs(pixel.R - pixel.A) > 1 || Math.Abs(pixel.G - pixel.A) > 1 || Math.Abs(pixel.B - pixel.A) > 1)
                        {
                            notPremultiplied.Add(pixel);
                        }
                    }
                }
            }
            finally
            {
                _ = capture->Release();
            }

            Assert.Equal(GlyphCoverage.Gray, window.TextRendering.Coverage);
            Assert.InRange(fill.R, 127, 129);
            Assert.Equal((0, 0), (fill.G, fill.B));
            Assert.InRange(fill.A, 127, 129);
            Assert.True(covered > 0, "The glyph covered no pixel.");
            Assert.True(partly > 0, "The glyph covered no pixel partly.");
            Assert.Empty(notPremultiplied);
        });
    }

    /// <summary>
    /// A composition renderer resized draws at the new size (design §6.0.2, "スワップチェーン": <c>FLIP_SEQUENTIAL</c> and
    /// <c>STRETCH</c> buffers made again by <c>ResizeBuffers</c>).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window made with Mica and a composition renderer on WARP at the window's client size.
    ///
    /// Steps:
    /// - Draw and present a frame; resize the renderer to 300 by 160; draw a red fill at (250, 120) to (270, 140) over the
    ///   transparent clear and read its pixel and the pixel at (100, 50).
    ///
    /// Expected:
    /// - The renderer is still composed; red at (260, 130), transparent at (100, 50).
    /// </remarks>
    [Fact]
    public void CompositionRenderer_Resized_DrawsAtTheNewSize()
    {
        SkipBeforeMica();
        ui.Invoke(() =>
        {
            using var window = new Win32Window("resized", 200, 100, TitleBarKind.System, mica: true);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true, composed: true);
            var list = new DisplayList();
            renderer.Render(list, default);

            renderer.Resize(300, 160);
            list.FillRect(250, 120, 20, 20, Red);
            renderer.Draw(list, default, null);
            ID3D11Texture2D* capture = renderer.CaptureBackBuffer();
            Color inside;
            Color outside;
            try
            {
                inside = renderer.ReadCapturedPixel(capture, 260, 130);
                outside = renderer.ReadCapturedPixel(capture, 100, 50);
            }
            finally
            {
                _ = capture->Release();
            }

            Assert.True(renderer.IsComposed);
            Assert.Equal(Red, inside);
            Assert.Equal(default, outside);
        });
    }

    /// <summary>
    /// Mica is chosen apart from the title bar (design §6.0.2, "選び方"): a window with the OS's title bar and one whose tree draws
    /// it both show Mica.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Win32 platform app on WARP.
    ///
    /// Steps:
    /// - Open a window with Mica and the given title bar, and connect a window core.
    ///
    /// Expected:
    /// - The window reports the title bar; it has <c>WS_EX_NOREDIRECTIONBITMAP</c> and <c>DWMSBT_MAINWINDOW</c>; UsesMica and
    ///   IsComposed are true; the clear color is transparent.
    /// </remarks>
    [Theory]
    [InlineData(TitleBarKind.System)]
    [InlineData(TitleBarKind.Custom)]
    public void MicaWindow_WithEitherTitleBar_ShowsMica(TitleBarKind titleBar)
    {
        SkipBeforeMica();
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp { UseWarp = true };
            using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer(), threads: 1);
            using var core = new WindowCore(new UiTree(), app.Settings, app.Clipboard, null, null, null);
            var spec = new WindowSpec
            {
                Title = "Bars",
                Width = 200,
                Height = 100,
                TitleBar = titleBar,
                Backdrop = WindowBackdrop.Mica,
            };
            var window = (Win32PlatformWindow)app.OpenWindow(core, spec);
            core.Connect(window, atlas, Background);
            HWND hwnd = window.Window.Hwnd;

            Assert.Equal(titleBar, window.TitleBar);
            Assert.NotEqual(0, GetWindowLongPtrW(hwnd, GWL.GWL_EXSTYLE) & WS.WS_EX_NOREDIRECTIONBITMAP);
            Assert.Equal((int)DWM_SYSTEMBACKDROP_TYPE.DWMSBT_MAINWINDOW, ReadSystemBackdrop(hwnd));
            Assert.Equal((true, true), (window.UsesMica, window.Renderer.IsComposed));
            Assert.Equal(default, core.Frames.ClearColor);
        });
    }

    /// <summary>
    /// Before build 22621 a Mica window is drawn opaque with the theme's color (design §6.0.2, "使う時"). The build is read through
    /// the host's seam, so the path runs on any test machine.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The host's reader of the system backdrop's support set to answer false.
    ///
    /// Steps:
    /// - Open a window with Mica and connect a window core. Put the reader back.
    ///
    /// Expected:
    /// - No <c>WS_EX_NOREDIRECTIONBITMAP</c>; UsesMica, IsComposed, and the surface's UsesMica are false; the clear color is
    ///   the background.
    /// </remarks>
    [Fact]
    public void MicaWindow_BeforeTheMicaBuild_IsDrawnOpaque() =>
        ui.Invoke(() =>
        {
            delegate* managed<bool> supported = Win32PlatformWindow.SystemBackdropSupported;
            Win32PlatformWindow.SystemBackdropSupported = &No;
            try
            {
                using var app = new Win32PlatformApp { UseWarp = true };
                using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer(), threads: 1);
                using var core = new WindowCore(new UiTree(), app.Settings, app.Clipboard, null, null, null);
                var spec = new WindowSpec
                {
                    Title = "Early",
                    Width = 200,
                    Height = 100,
                    Backdrop = WindowBackdrop.Mica,
                };
                var window = (Win32PlatformWindow)app.OpenWindow(core, spec);
                core.Connect(window, atlas, Background);

                Assert.Equal(0, GetWindowLongPtrW(window.Window.Hwnd, GWL.GWL_EXSTYLE) & WS.WS_EX_NOREDIRECTIONBITMAP);
                Assert.Equal((false, false, false), (window.UsesMica, window.Renderer.IsComposed, core.Surface.UsesMica));
                Assert.Equal(Background, core.Frames.ClearColor);
            }
            finally
            {
                Win32PlatformWindow.SystemBackdropSupported = supported;
            }
        });

    /// <summary>
    /// A system backdrop DWM refuses does not stop the window from opening: it is drawn opaque, as a window made without Mica
    /// (design §6.0.2, "使う時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The window's setter of the system backdrop replaced by one that fails with <c>E_FAIL</c>.
    ///
    /// Steps:
    /// - Open a window with Mica and connect a window core. Put the setter back.
    ///
    /// Expected:
    /// - The window opens; UsesMica, IsComposed, and the surface's UsesMica are false; the clear color is the background.
    /// </remarks>
    [Fact]
    public void MicaWindow_WhenDwmRefusesTheBackdrop_IsDrawnOpaque()
    {
        SkipBeforeMica();
        ui.Invoke(() =>
        {
            delegate* managed<HWND, DWM_SYSTEMBACKDROP_TYPE, HRESULT> setter = Win32Window.BackdropSetter;
            Win32Window.BackdropSetter = &Refuse;
            try
            {
                using var app = new Win32PlatformApp { UseWarp = true };
                using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer(), threads: 1);
                using var core = new WindowCore(new UiTree(), app.Settings, app.Clipboard, null, null, null);
                var spec = new WindowSpec
                {
                    Title = "Refused",
                    Width = 200,
                    Height = 100,
                    Backdrop = WindowBackdrop.Mica,
                };
                var window = (Win32PlatformWindow)app.OpenWindow(core, spec);
                core.Connect(window, atlas, Background);

                Assert.Equal((false, false, false), (window.UsesMica, window.Renderer.IsComposed, core.Surface.UsesMica));
                Assert.Equal(Background, core.Frames.ClearColor);
            }
            finally
            {
                Win32Window.BackdropSetter = setter;
            }
        });
    }

    private static void SkipBeforeMica()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
        {
            Assert.Skip("Windows draws the system backdrop from build 22621 on.");
        }
    }

    private static bool No() => false;

    // The pixel at the middle of the window's client area as DWM shows it, read with PrintWindow's PW_RENDERFULLCONTENT, which
    // takes the window's composed content even where another window covers it on the screen.
    private static COLORREF ReadShownPixel(HWND hwnd, int width, int height)
    {
        HDC windowDc = GetDC(hwnd);
        HDC memory = CreateCompatibleDC(windowDc);
        HBITMAP bitmap = CreateCompatibleBitmap(windowDc, width, height);
        HGDIOBJ previous = SelectObject(memory, bitmap);
        try
        {
            _ = PrintWindow(hwnd, memory, PW_CLIENTONLY | PW_RENDERFULLCONTENT);
            return GetPixel(memory, width / 2, height / 2);
        }
        finally
        {
            _ = SelectObject(memory, previous);
            _ = DeleteObject(bitmap);
            _ = DeleteDC(memory);
            _ = ReleaseDC(hwnd, windowDc);
        }
    }

    private static HRESULT Refuse(HWND hwnd, DWM_SYSTEMBACKDROP_TYPE type) => E.E_FAIL;

    private static int ReadSystemBackdrop(HWND hwnd)
    {
        int value;
        HRESULT result = DwmGetWindowAttribute(hwnd, (uint)DWMWINDOWATTRIBUTE.DWMWA_SYSTEMBACKDROP_TYPE, &value, sizeof(int));
        Assert.True(result >= 0, $"DwmGetWindowAttribute failed: 0x{(int)result:X8}");
        return value;
    }
}
