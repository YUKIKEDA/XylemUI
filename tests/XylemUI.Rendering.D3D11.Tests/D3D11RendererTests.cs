using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11.Tests;

// The D3D11 renderer (S7, design §2.11.1, §5.0.1, §5.2). The pixels are read back from the back buffer before the present, on
// the WARP rasterizer, so the tests do not depend on a GPU or on looking at the screen.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed unsafe class D3D11RendererTests(UiThreadFixture ui)
{
    private static readonly Color Clear = Color.FromRgb(0x2A2A2A);
    private static readonly Color Red = Color.FromRgb(0xCC3333);
    private static readonly Color Blue = Color.FromRgb(0x3366CC);

    /// <summary>
    /// Solid rectangles from a display list are drawn with their colors, edges included, over the clear color.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window whose client area is at least 160 x 100 (the outer size is larger: borders and the title bar), and a
    ///   WARP renderer.
    ///
    /// Steps:
    /// - Draw red (10, 10, 50, 30) and blue (100, 20, 40, 40) over a dark clear color; read pixels back before the present.
    ///
    /// Expected:
    /// - Inside red at (10, 10) and (59, 39); clear at (60, 10) and (9, 10) (the right and left edge are half open).
    /// - Inside blue at (120, 40); clear at (5, 90).
    /// </remarks>
    [Fact]
    public void Draw_FillRects_PixelsHaveTheirColors() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("draw", 400, 300);
            (int width, int height) = window.ClientSize;
            Assert.True(width >= 160 && height >= 100);
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            var list = new DisplayList();
            list.FillRect(10, 10, 50, 30, Red);
            list.FillRect(100, 20, 40, 40, Blue);

            renderer.Draw(list, Clear);

            Assert.True(renderer.IsWarp);
            Assert.Equal(Red, renderer.ReadPixel(10, 10));
            Assert.Equal(Red, renderer.ReadPixel(59, 39));
            Assert.Equal(Clear, renderer.ReadPixel(60, 10));
            Assert.Equal(Clear, renderer.ReadPixel(9, 10));
            Assert.Equal(Blue, renderer.ReadPixel(120, 40));
            Assert.Equal(Clear, renderer.ReadPixel(5, 90));
            renderer.Present();
        });

    /// <summary>
    /// The window's swap chain is made without stretching, and the color each frame is cleared to is given to it as its
    /// background, which shows where a frame drawn for a smaller size does not cover the window while a resize waits for its frame
    /// (design §2.11.1, "画面に出る時期", row RS1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window and a WARP renderer.
    ///
    /// Steps:
    /// - Read the swap chain's scaling. Draw an empty list over a dark clear color and read the swap chain's background; draw it
    ///   again over red and read it again.
    ///
    /// Expected:
    /// - The scaling is <c>DXGI_SCALING_NONE</c>; the background is the dark color, then red.
    /// </remarks>
    [Fact]
    public void Draw_GivesTheClearColorToTheUnscaledSwapChainAsItsBackground() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("background", 400, 300);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            var list = new DisplayList();

            DXGI_SCALING? scaling = renderer.SwapChainScaling;
            renderer.Draw(list, Clear);
            Color? first = renderer.SwapChainBackground;
            renderer.Draw(list, Red);
            Color? second = renderer.SwapChainBackground;

            Assert.Equal(DXGI_SCALING.DXGI_SCALING_NONE, scaling);
            Assert.Equal((Clear, Red), (first, second));
        });

    /// <summary>
    /// Frames whose clear color changes every frame give each color to the swap chain as its background and allocate nothing
    /// (design §2.11.1, "画面に出る時期", row RS1; design §11.3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window and a WARP renderer; an empty display list. Nothing is presented.
    ///
    /// Steps:
    /// - 100 frames in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: draw the list over red at an even index and over the
    ///   dark color at an odd one, so that each frame changes the color from the frame before. Read the swap chain's background.
    ///
    /// Expected:
    /// - No window allocated. The background is the color of the last index, 99: the dark color.
    /// </remarks>
    [Fact]
    public void Draw_ChangingTheClearColorEveryFrame_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("background frames", 400, 300);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            DisplayList[] lists = [new DisplayList()];

            _ = PerformanceAssert.DoesNotAllocate(100, i => renderer.Draw(lists, (i & 1) == 0 ? Red : Clear));

            Assert.Equal(Clear, renderer.SwapChainBackground);
        });

    /// <summary>
    /// Lists drawn in one call are laid over each other, back to front, and only the first is drawn over the clear color: a window's
    /// list and its popup's (design §7.3, "Display lists").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window and a WARP renderer; a list with red (10, 10, 100, 60), and a second list with blue (50, 30, 100, 60).
    ///
    /// Steps:
    /// - Draw both lists in one call over a dark clear color; read pixels back before the present.
    ///
    /// Expected:
    /// - Red at (20, 20), where the second list draws nothing; blue at (60, 40), where both draw; blue at (140, 80), where the
    ///   second alone draws; clear at (200, 120).
    /// </remarks>
    [Fact]
    public void Draw_TwoLists_TheSecondOverTheFirst_WithOneClear() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("two lists", 400, 300);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            var back = new DisplayList();
            back.FillRect(10, 10, 100, 60, Red);
            var front = new DisplayList();
            front.FillRect(50, 30, 100, 60, Blue);

            renderer.Draw([back, front], Clear);

            Assert.Equal(Red, renderer.ReadPixel(20, 20));
            Assert.Equal(Blue, renderer.ReadPixel(60, 40));
            Assert.Equal(Blue, renderer.ReadPixel(140, 80));
            Assert.Equal(Clear, renderer.ReadPixel(200, 120));
            renderer.Present();
        });

    /// <summary>
    /// Reading a pixel outside the back buffer throws instead of reading past the mapped texture.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer whose back buffer is resized to 50 x 40.
    ///
    /// Steps:
    /// - Read (50, 0), (0, 40), and (-1, 0).
    ///
    /// Expected:
    /// - <see cref="ArgumentOutOfRangeException"/> for each; (49, 39) reads.
    /// </remarks>
    [Fact]
    public void ReadPixel_OutsideTheBackBuffer_Throws() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("bounds", 200, 100);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            renderer.Resize(50, 40);
            renderer.Draw(new DisplayList(), Clear);

            Assert.Throws<ArgumentOutOfRangeException>(() => renderer.ReadPixel(50, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => renderer.ReadPixel(0, 40));
            Assert.Throws<ArgumentOutOfRangeException>(() => renderer.ReadPixel(-1, 0));
            Assert.Equal(Clear, renderer.ReadPixel(49, 39));
            renderer.Present();
        });

    /// <summary>
    /// The default device (hardware, or WARP when there is none) draws the same pixels.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window and a renderer created without asking for WARP.
    ///
    /// Steps:
    /// - Draw one blue rectangle; read a pixel inside and one outside.
    ///
    /// Expected:
    /// - Blue inside, the clear color outside; the test output says which device was used.
    /// </remarks>
    [Fact]
    public void Create_DefaultDevice_Draws()
    {
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            using var window = new Win32Window("default", 200, 100);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height);
            var list = new DisplayList();
            list.FillRect(0, 0, 20, 20, Blue);

            renderer.Draw(list, Clear);

            output?.WriteLine($"device={(renderer.IsWarp ? "warp" : "hardware")}");
            Assert.Equal(Blue, renderer.ReadPixel(5, 5));
            Assert.Equal(Clear, renderer.ReadPixel(30, 30));
            renderer.Present();
        });
    }

    /// <summary>
    /// A steady-state frame — write the display list, upload, draw, present — allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer; a display list rewritten each frame with 1,000 rectangles. Warmed up with 20 frames.
    ///
    /// Steps:
    /// - Run 100 frames, measuring the bytes allocated on this thread.
    ///
    /// Expected:
    /// - 0 bytes, and the display list never grew.
    /// </remarks>
    [Fact]
    public void SteadyState_Frame_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("steady", 200, 100);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            var list = new DisplayList();
            for (int i = 0; i < 20; i++)
            {
                Frame(renderer, list, i);
            }

            int growth = list.GrowthCount;

            // The helper hands its unmeasured window negative indices; the shift keeps the frames' coordinates in the warm-up's
            // cycle.
            PerformanceAssert.DoesNotAllocate(100, i => Frame(renderer, list, i + 1_000));
            Assert.Equal(growth, list.GrowthCount);
        });

    /// <summary>
    /// After a resize in the contract's order, the renderer draws at the new size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer for a 200 x 100 client area.
    ///
    /// Steps:
    /// - Resize to 320 x 160; draw a red rectangle at (280, 130, 20, 20); read it back.
    ///
    /// Expected:
    /// - The renderer reports 320 x 160, and (285, 135) is red: the back buffer is the new size.
    /// </remarks>
    [Fact]
    public void Resize_InTheContractOrder_DrawsAtTheNewSize() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("resize", 200, 100);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            var list = new DisplayList();
            list.FillRect(280, 130, 20, 20, Red);

            renderer.Resize(320, 160);
            renderer.Draw(list, Clear);

            Assert.Equal((320, 160), (renderer.Width, renderer.Height));
            Assert.Equal(Red, renderer.ReadPixel(285, 135));
            renderer.Present();
        });

    /// <summary>
    /// A resize right after a draw, before any present, still succeeds: the view the draw bound is unbound and released first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer that has drawn a frame and not presented it (its render target view is bound to the context).
    ///
    /// Steps:
    /// - Resize to 300 x 200; draw a red rectangle at (250, 150, 20, 20); read it back.
    ///
    /// Expected:
    /// - No exception; (255, 155) is red.
    /// </remarks>
    [Fact]
    public void Resize_AfterADrawWithoutPresent_Succeeds() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("bound", 200, 100);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            var list = new DisplayList();
            renderer.Draw(list, Clear);

            renderer.Resize(300, 200);
            list.FillRect(250, 150, 20, 20, Red);
            renderer.Draw(list, Clear);

            Assert.Equal(Red, renderer.ReadPixel(255, 155));
            renderer.Present();
        });

    /// <summary>
    /// A resize to the size the renderer already has does nothing: the render target view is not made again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer.
    ///
    /// Steps:
    /// - Resize to its own width and height.
    ///
    /// Expected:
    /// - The same render target view as before.
    /// </remarks>
    [Fact]
    public void Resize_ToTheSameSize_KeepsTheView() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("same", 200, 100);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            nint before = (nint)renderer.RenderTargetView;

            renderer.Resize(renderer.Width, renderer.Height);

            Assert.Equal(before, (nint)renderer.RenderTargetView);
        });

    /// <summary>
    /// A resize whose ResizeBuffers fails leaves a renderer that refuses to draw and can still be disposed, releasing the swap
    /// chain so the window can get another.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer; the test holds a reference to its back buffer, which makes ResizeBuffers fail.
    ///
    /// Steps:
    /// - Resize; draw; release the held buffer; dispose; create a new renderer for the same window and draw.
    ///
    /// Expected:
    /// - Resize throws <see cref="InvalidOperationException"/> with DXGI_ERROR_INVALID_CALL and keeps the old size.
    /// - Draw throws <see cref="InvalidOperationException"/>. Dispose does not throw. The new renderer draws.
    /// </remarks>
    [Fact]
    public void Resize_ThatFails_LeavesARendererThatCanBeDisposed() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("failed", 200, 100);
            (int width, int height) = window.ClientSize;
            var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            ID3D11Texture2D* held;
            Assert.True(renderer.SwapChain->GetBuffer(0, __uuidof<ID3D11Texture2D>(), (void**)&held) >= 0);

            InvalidOperationException failed = Assert.Throws<InvalidOperationException>(() => renderer.Resize(400, 300));
            Assert.Equal(DXGI.DXGI_ERROR_INVALID_CALL, failed.HResult);
            Assert.Equal((width, height), (renderer.Width, renderer.Height));
            Assert.Throws<InvalidOperationException>(() => renderer.Draw(new DisplayList(), Clear));
            _ = held->Release();
            renderer.Dispose();

            using var again = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            var list = new DisplayList();
            list.FillRect(0, 0, 10, 10, Red);
            again.Draw(list, Clear);
            Assert.Equal(Red, again.ReadPixel(5, 5));
            again.Present();
        });

    /// <summary>
    /// A renderer that cannot be made for a window (the window already has a swap chain) throws without leaving anything
    /// behind that keeps the window from getting a swap chain later.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with a WARP renderer.
    ///
    /// Steps:
    /// - Create a second renderer for the same window; dispose the first; create a third.
    ///
    /// Expected:
    /// - The second throws <see cref="InvalidOperationException"/>; the third is created and draws.
    /// </remarks>
    [Fact]
    public void Create_ForAWindowThatHasASwapChain_ThrowsAndLeavesTheWindowUsable() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("twice", 200, 100);
            (int width, int height) = window.ClientSize;
            var first = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);

            Assert.Throws<InvalidOperationException>(() => D3D11Renderer.Create(window.Handle, width, height, useWarp: true));
            first.Dispose();

            using var third = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            third.Draw(new DisplayList(), Clear);
            Assert.Equal(Clear, third.ReadPixel(1, 1));
            third.Present();
        });

    /// <summary>
    /// A renderer whose objects were all made on the hardware's device, and which then failed, is made again on WARP for the same
    /// window, an opaque one or a Mica one with a composition swap chain, and draws (design §5.0.2, "作る時の WARP への切り替え").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window, opaque or Mica (the Mica case on Windows 11 build 22621 or later). The creation hook makes the next
    ///   renderer on a hardware device fail after all its objects were made: its swap chain, or its composition, and its shaders.
    ///
    /// Steps:
    /// - Create a renderer without asking for WARP, composed for the Mica window; draw one red rectangle; read a pixel inside and
    ///   one outside.
    ///
    /// Expected:
    /// - When the machine has a hardware device, the hook's failure was used. The renderer is WARP's, composed for the Mica window
    ///   and not for the opaque one, red inside and the clear color outside.
    /// </remarks>
    /// <param name="composed">Whether the window is a Mica window with a composition swap chain.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Create_WhenTheRendererFailsOnTheHardware_MakesItOnWarp(bool composed)
    {
        if (composed && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
        {
            Assert.Skip("Windows draws the system backdrop from build 22621 on.");
        }

        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            using var window = new Win32Window("fallback", 200, 100, TitleBarKind.System, mica: composed);
            (int width, int height) = window.ClientSize;
            bool hasHardware = HasHardwareDevice();
            RendererCreationFaults.Fail(hardware: 1, warp: 0);
            try
            {
                using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: false, composed);
                var list = new DisplayList();
                list.FillRect(0, 0, 20, 20, Red);

                renderer.Draw(list, Clear);

                output?.WriteLine($"hardware={hasHardware}");
                Assert.Equal(hasHardware ? 0 : 1, RendererCreationFaults.Remaining(isWarp: false));
                Assert.True(renderer.IsWarp);
                Assert.Equal(composed, renderer.IsComposed);
                Assert.Equal(Red, renderer.ReadPixel(5, 5));
                Assert.Equal(Clear, renderer.ReadPixel(30, 30));
                renderer.Present();
            }
            finally
            {
                RendererCreationFaults.Fail(0, 0);
            }
        });
    }

    /// <summary>
    /// A renderer that can be made neither on the hardware nor on WARP throws, and leaves nothing behind that keeps the window
    /// from getting a swap chain later (design §5.0.2, "作る時の WARP への切り替え").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window. The creation hook makes the next renderer on each kind of device fail after its device was made.
    ///
    /// Steps:
    /// - Create a renderer without asking for WARP; then create another and draw.
    ///
    /// Expected:
    /// - The first throws <see cref="InvalidOperationException"/> with <c>E_FAIL</c>, and no failure is left asked for.
    /// - The second is made and draws.
    /// </remarks>
    [Fact]
    public void Create_WhenTheRendererFailsOnTheHardwareAndOnWarp_ThrowsAndLeavesTheWindowUsable() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("no fallback", 200, 100);
            (int width, int height) = window.ClientSize;
            RendererCreationFaults.Fail(hardware: 1, warp: 1);
            try
            {
                InvalidOperationException failed = Assert.Throws<InvalidOperationException>(() => D3D11Renderer.Create(window.Handle, width, height));

                Assert.Equal(E.E_FAIL, failed.HResult);
                Assert.Equal(0, RendererCreationFaults.Remaining(isWarp: true));
            }
            finally
            {
                RendererCreationFaults.Fail(0, 0);
            }

            using var again = D3D11Renderer.Create(window.Handle, width, height);
            var list = new DisplayList();
            list.FillRect(0, 0, 10, 10, Red);
            again.Draw(list, Clear);
            Assert.Equal(Red, again.ReadPixel(5, 5));
            again.Present();
        });

    /// <summary>
    /// More rectangles than the instance buffer first holds are drawn: the buffer grows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer (its instance buffer starts at 256 rectangles).
    ///
    /// Steps:
    /// - Draw 300 rectangles of 1 x 1 at x = 0..299 on row 0 (the window is wide enough), the last one blue and the others red.
    ///
    /// Expected:
    /// - (299, 0) is blue and (0, 0) is red.
    /// </remarks>
    [Fact]
    public void Draw_MoreRectsThanTheInitialCapacity_DrawsThemAll() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("many", 500, 200);
            (int width, int height) = window.ClientSize;
            Assert.True(width >= 300);
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            var list = new DisplayList();
            for (int i = 0; i < 300; i++)
            {
                list.FillRect(i, 0, 1, 1, i == 299 ? Blue : Red);
            }

            renderer.Draw(list, Clear);

            Assert.Equal(Blue, renderer.ReadPixel(299, 0));
            Assert.Equal(Red, renderer.ReadPixel(0, 0));
            renderer.Present();
        });

    /// <summary>
    /// ResizeBuffers fails while a view of a back buffer is alive, which is why the order is a contract.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer, whose render target view is alive and bound by a draw.
    ///
    /// Steps:
    /// - Call ResizeBuffers on its swap chain directly, without releasing the view.
    ///
    /// Expected:
    /// - DXGI_ERROR_INVALID_CALL.
    /// </remarks>
    [Fact]
    public void ResizeBuffers_WithAViewAlive_Fails() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("view", 200, 100);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            renderer.Draw(new DisplayList(), Clear);

            int result = renderer.SwapChain->ResizeBuffers(
                0,
                400,
                300,
                DXGI_FORMAT.DXGI_FORMAT_UNKNOWN,
                (uint)DXGI_SWAP_CHAIN_FLAG.DXGI_SWAP_CHAIN_FLAG_FRAME_LATENCY_WAITABLE_OBJECT
            );

            Assert.Equal(DXGI.DXGI_ERROR_INVALID_CALL, result);
            renderer.Present();
        });

    /// <summary>
    /// The synchronous render path of WM_SIZE (S4) can resize the swap chain and draw at the new size on the spot.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window with a WARP renderer; its synchronous render resizes the renderer, draws a blue rectangle at the bottom
    ///   right corner, and reads it back.
    ///
    /// Steps:
    /// - Change the window's size with SetWindowPos.
    ///
    /// Expected:
    /// - The render ran with the new client size; the renderer has that size; the corner pixel is blue.
    /// </remarks>
    [Fact]
    public void SynchronousRender_ResizesAndDrawsInsideWmSize() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("sync", 200, 100);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            var list = new DisplayList();
            (int Width, int Height) rendered = default;
            Color corner = default;
            window.SynchronousRender = (_, newWidth, newHeight) =>
            {
                rendered = (newWidth, newHeight);
                renderer.Resize(newWidth, newHeight);
                list.Reset();
                list.FillRect(newWidth - 10, newHeight - 10, 10, 10, Blue);
                renderer.Draw(list, Clear);
                corner = renderer.ReadPixel(newWidth - 1, newHeight - 1);
                renderer.Present();
            };

            Assert.True(SetWindowPos((HWND)window.Handle, HWND.NULL, 0, 0, 360, 240, (uint)(SWP.SWP_NOMOVE | SWP.SWP_NOZORDER | SWP.SWP_NOACTIVATE)));

            Assert.Equal(window.ClientSize, rendered);
            Assert.Equal(rendered, (renderer.Width, renderer.Height));
            Assert.Equal(Blue, corner);
        });

    /// <summary>
    /// A thread that makes a stated shader and fails with an exception that is neither the compiler's nor the device's, as
    /// DllNotFoundException, is still counted: Wait ends and throws it on the waiting thread (Issue #1172). Before, the exception left
    /// the thread unhandled, which ends an app's process; the xUnit runner catches it as a fatal error and goes on, so here the wait
    /// did not end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP device; the stated shaders started with the hook that makes the first pixel shader's thread throw a
    ///   DllNotFoundException.
    ///
    /// Steps:
    /// - Wait for the shaders on another thread, for up to 30 s.
    ///
    /// Expected:
    /// - The wait ends within the time and throws the DllNotFoundException.
    /// </remarks>
    [Fact]
    public void StatedShaders_ThreadThatFailsWithAnyException_EndsTheWait()
    {
        ID3D11Device* device;
        Assert.True(
            DirectX.D3D11CreateDevice(
                null,
                D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP,
                HMODULE.NULL,
                (uint)D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                null,
                0,
                TerraFX.Interop.DirectX.D3D11.D3D11_SDK_VERSION,
                &device,
                null,
                null
            ) >= 0
        );
        try
        {
            var fault = new DllNotFoundException("test fault");
            nint made = (nint)device;
            Exception? thrown = null;
            var waiter = new Thread(() =>
            {
                try
                {
                    D3D11Renderer.StartAndWaitForStatedShaders((ID3D11Device*)made, fault);
                }
                catch (DllNotFoundException exception)
                {
                    thrown = exception;
                }
            })
            {
                IsBackground = true,
            };
            waiter.Start();

            Assert.True(waiter.Join(TimeSpan.FromSeconds(30)), "The wait did not end.");
            Assert.Same(fault, thrown);
        }
        finally
        {
            _ = device->Release();
        }
    }

    private static void Frame(D3D11Renderer renderer, DisplayList list, int frame)
    {
        list.Reset();
        for (int i = 0; i < 1_000; i++)
        {
            list.FillRect(((i * 7) + frame) % 190, i % 90, 10, 10, (i & 1) == 0 ? Red : Blue);
        }

        renderer.Render(list, Clear);
    }

    // Whether the machine makes a hardware device with the renderer's flags: when not, Create goes to WARP before the hook.
    private static bool HasHardwareDevice()
    {
        ID3D11Device* device;
        if (
            DirectX.D3D11CreateDevice(
                null,
                D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE,
                HMODULE.NULL,
                (uint)D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                null,
                0,
                TerraFX.Interop.DirectX.D3D11.D3D11_SDK_VERSION,
                &device,
                null,
                null
            ) < 0
        )
        {
            return false;
        }

        _ = device->Release();
        return true;
    }
}
