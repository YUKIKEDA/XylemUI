using System.Numerics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static TerraFX.Interop.DirectX.D3D_DRIVER_TYPE;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11.Tests;

// Row NV1's first implementation PR (design §5.0.6, "行 NV1 の作り"): a window moves to DirectComposition with the first frame that
// has a native view and shows the view over its picture; the move changes no pixel of the picture; the view follows its box, stays
// through a resize and a lost device, and is told what happens to it. The view is a layer of one color, on a device of its own as a
// web view's is. What a window shows is read with PrintWindow, as in MicaWindowTests.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed unsafe partial class NativeViewTests(UiThreadFixture ui)
{
    private const uint Red = 0x0000FF;
    private const uint Green = 0x00FF00;
    private const uint Blue = 0xFF0000;
    private static readonly Color Clear = Color.FromRgb(0x0000FF);
    private static readonly Color Picture = Color.FromRgb(0x00FF00);
    private static readonly byte[] FontBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestSans.ttf"));

    /// <summary>
    /// A native view shows over the window's picture inside its box, follows the box, and goes when a frame does not draw it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 200 by 100 pixels that shows a green frame, and a red native view.
    ///
    /// Steps:
    /// - Draw the green frame with the view at (20, 20, 40, 40); the same with the view at (100, 20, 60, 40); the same without the
    ///   view. After each, read the window's pixels at (30, 30) and (130, 30).
    ///
    /// Expected:
    /// - Red and green, green and red, green and green. The view was attached once, sized 40 by 40 and 60 by 40, and detached once.
    ///   The renderer is not the transparent one of a Mica window.
    /// </remarks>
    [Fact]
    public void NativeView_ShowsOverThePictureInItsBox() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);

            shown.Render(list => { });
            bool before = shown.WaitFor((30, 30, Green), (130, 30, Green));
            shown.Render(list => list.NativeView(view, 20, 20, 40, 40));
            bool placed = shown.WaitFor((30, 30, Red), (130, 30, Green));
            shown.Render(list => list.NativeView(view, 100, 20, 60, 40));
            bool moved = shown.WaitFor((30, 30, Green), (130, 30, Red));
            shown.Render(list => { });
            bool removed = shown.WaitFor((30, 30, Green), (130, 30, Green));

            Assert.Equal((true, true, true, true), (before, placed, moved, removed));
            Assert.Equal(["attached", "40x40", "60x40", "detached"], view.Calls);
            Assert.False(shown.Renderer.IsComposed);
        });

    /// <summary>
    /// Native views lie over each other in the order the frame draws them, also when that order changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window that shows a green frame; a red native view and a blue one.
    ///
    /// Steps:
    /// - Draw the red view and then the blue one over it, both at (20, 20, 40, 40); then the blue one first. Read (30, 30) after each.
    ///
    /// Expected:
    /// - Blue, then red. Neither view was attached again.
    /// </remarks>
    [Fact]
    public void NativeViews_LieInTheOrderTheyAreDrawn() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var red = new ColorView(red: true);
            using var blue = new ColorView(red: false);

            shown.Render(list =>
            {
                list.NativeView(red, 20, 20, 40, 40);
                list.NativeView(blue, 20, 20, 40, 40);
            });
            bool blueOver = shown.WaitFor((30, 30, Blue));
            shown.Render(list =>
            {
                list.NativeView(blue, 20, 20, 40, 40);
                list.NativeView(red, 20, 20, 40, 40);
            });
            bool redOver = shown.WaitFor((30, 30, Red));

            Assert.Equal((true, true), (blueOver, redOver));
            Assert.Equal(["attached", "40x40"], red.Calls);
            Assert.Equal(["attached", "40x40"], blue.Calls);
        });

    /// <summary>
    /// A transform and the clips around a native view move, turn, and cut it as they do a rectangle, and leave it when they go.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 200 by 100 pixels that shows a green frame, and a red native view with the box (0, 0, 40, 40).
    ///
    /// Steps:
    /// - Draw the view moved by (100, 30), turned by 45 degrees about its center and scaled by 1.5 (a diamond about (120, 50) that
    ///   reaches 42 pixels to each side); the same in a clip of (100, 0, 20, 100); at (0, 0) in a circle of radius 20; in that circle,
    ///   in a circle of radius 20 about (40, 20), and in one about (20, 40), one more than a state holds; and with no scope.
    ///
    /// Expected:
    /// - The diamond has its corners and not those of its bounds. The clip leaves its left half. The circle has its center and not the
    ///   box's corners. The three circles leave the pixels in all of them. With no scope the whole box shows. The view was told one
    ///   size and attached once.
    /// </remarks>
    [Fact]
    public void NativeView_TakesTheTransformAndTheClipsAroundIt() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);
            Matrix3x2 turned =
                Matrix3x2.CreateTranslation(-20, -20)
                * Matrix3x2.CreateScale(1.5f)
                * Matrix3x2.CreateRotation(MathF.PI / 4)
                * Matrix3x2.CreateTranslation(120, 50);

            shown.Render(list =>
            {
                list.PushTransform(turned);
                list.NativeView(view, 0, 0, 40, 40);
                list.Pop();
            });
            bool turnedShows = shown.WaitFor((120, 50, Red), (82, 50, Red), (158, 50, Red), (120, 12, Red), (90, 20, Green), (150, 80, Green));
            shown.Render(list =>
            {
                list.PushClip(100, 0, 20, 100, default);
                list.PushTransform(turned);
                list.NativeView(view, 0, 0, 40, 40);
                list.PopTo(0);
            });
            bool clipped = shown.WaitFor((110, 50, Red), (90, 50, Green), (130, 50, Green));
            shown.Render(list =>
            {
                list.PushClip(0, 0, 40, 40, new CornerRadii(20));
                list.NativeView(view, 0, 0, 40, 40);
                list.Pop();
            });
            bool round = shown.WaitFor((20, 20, Red), (2, 20, Red), (2, 2, Green), (37, 37, Green));
            shown.Render(list =>
            {
                list.PushClip(0, 0, 40, 40, new CornerRadii(20));
                list.PushClip(20, 0, 40, 40, new CornerRadii(20));
                list.PushClip(0, 20, 40, 40, new CornerRadii(20));
                list.NativeView(view, 0, 0, 40, 40);
                list.PopTo(0);
            });
            bool nested = shown.WaitFor((28, 28, Red), (10, 20, Green), (20, 10, Green), (30, 8, Green), (8, 30, Green));
            shown.Render(list => list.NativeView(view, 0, 0, 40, 40));
            bool whole = shown.WaitFor((1, 1, Red), (38, 38, Red), (10, 20, Red), (41, 41, Green));

            Assert.Equal((true, true, true, true, true), (turnedShows, clipped, round, nested, whole));
            Assert.Equal(["attached", "40x40"], view.Calls);
        });

    /// <summary>
    /// A native view is told its zoom when it changes, and one that draws itself larger than its box is shrunk back to its place and cut
    /// at the box's edges, in the frame under way and between frames (design §5.0.6, "拡大").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 200 by 100 pixels that shows a green frame, and a red native view with the box (0, 0, 20, 20).
    ///
    /// Steps:
    /// - Draw the view scaled by 2 and by 3 and moved to (40, 20). Between frames, the view paints itself 3 times larger than its box, and
    ///   10 pixels larger than that, and says so to its site. Draw it turned by 90 degrees at the same zoom, and with no transform.
    ///
    /// Expected:
    /// - The view is told 2, 3, and 1, its size once, and nothing for the turn. It shows in (40, 20, 60, 60) before and after it paints
    ///   itself, with green right past the edges; in (40, 20, 60, 60) turned; and in its box.
    /// </remarks>
    [Fact]
    public void AViewDrawnLargerThanItsBox_StaysInItsPlace() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);
            (int, int, uint)[] placed = [(41, 21, Red), (98, 78, Red), (38, 50, Green), (102, 50, Green), (70, 18, Green), (70, 82, Green)];
            Draw(Matrix3x2.CreateScale(2) * Matrix3x2.CreateTranslation(40, 20));
            Draw(Matrix3x2.CreateScale(3) * Matrix3x2.CreateTranslation(40, 20));
            bool stretched = shown.WaitFor(placed);

            view.Paint(isRed: true, width: 70, height: 70);
            view.Site!.SetContentScale(view, 3);
            bool redrawn = shown.WaitFor(placed);
            Draw(Matrix3x2.CreateScale(3) * Matrix3x2.CreateRotation(MathF.PI / 2) * Matrix3x2.CreateTranslation(100, 20));
            bool turned = shown.WaitFor(placed);
            shown.Render(list => list.NativeView(view, 0, 0, 20, 20));
            bool plain = shown.WaitFor((1, 1, Red), (18, 18, Red), (22, 10, Green), (10, 22, Green), (70, 50, Green));

            Assert.Equal((true, true, true, true), (stretched, redrawn, turned, plain));
            Assert.Equal([2f, 3, 1], view.Zooms);
            Assert.Equal(["attached", "20x20"], view.Calls);

            void Draw(Matrix3x2 transform) =>
                shown.Render(list =>
                {
                    list.PushTransform(transform);
                    list.NativeView(view, 0, 0, 20, 20);
                    list.Pop();
                });
        });

    /// <summary>
    /// A native view is told the window's scale with its size, and again when only the scale changes (design §5.0.6, "拡大").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 200 by 100 pixels, and a native view.
    ///
    /// Steps:
    /// - Draw the view at 40 by 40 logical pixels in a frame at 100 %, two times; at the same size at 125 %; and at 32 by 32 at 125 % and
    ///   at 40 by 40 at 100 %, which are 40 by 40 pixels both.
    ///
    /// Expected:
    /// - The view is told 40 by 40 at 1, 50 by 50 at 1.25, 40 by 40 at 1.25, and 40 by 40 at 1.
    /// </remarks>
    [Fact]
    public void NativeView_IsToldTheWindowsScale() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);
            foreach ((float scale, float side) in (ReadOnlySpan<(float, float)>)[(1, 40), (1, 40), (1.25f, 40), (1.25f, 32), (1, 40)])
            {
                shown.Scale = scale;
                shown.Render(list => list.NativeView(view, 0, 0, side, side));
            }

            Assert.Equal(["attached", "40x40", "50x50", "40x40", "40x40"], view.Calls);
            Assert.Equal([1f, 1.25f, 1.25f, 1], view.Scales);
        });

    /// <summary>
    /// An opacity group with a native view and a rectangle behind it is blended as one: the rectangle does not show through the view.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 200 by 100 pixels that shows a green frame; a red native view with the box (20, 20, 40, 40).
    ///
    /// Steps:
    /// - Draw, in a group of opacity 0.5, a blue rectangle at (0, 0, 80, 80) and the view. Then a blue one in a group of 0.5 and, in a
    ///   group of 0.5 inside it, a black one and the view. Then the first with a view that says it is not opaque. Then with no group.
    ///
    /// Expected:
    /// - In the view: half red and half green; a quarter red, a quarter blue, and half green; half red, a quarter blue, and a quarter
    ///   green, as its own opacity alone gives; red. Beside it in the first: half blue and half green.
    /// </remarks>
    [Fact]
    public void OpacityGroup_BlendsANativeViewAndWhatIsBehindItAsOne() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);
            using var clear = new ColorView(red: true) { IsOpaque = false };

            shown.Render(list =>
            {
                list.PushOpacity(0.5f);
                list.FillRect(0, 0, 80, 80, Clear);
                list.NativeView(view, 20, 20, 40, 40);
                list.Pop();
            });
            bool one = shown.WaitFor((30, 30, 0x008080u), (10, 10, 0x808000u), (100, 30, Green));
            shown.Render(list =>
            {
                list.PushOpacity(0.5f);
                list.FillRect(0, 0, 80, 80, Clear);
                list.PushOpacity(0.5f);
                list.FillRect(0, 0, 80, 80, Color.FromRgb(0x000000));
                list.NativeView(view, 20, 20, 40, 40);
                list.PopTo(0);
            });
            bool nested = shown.WaitFor((30, 30, 0x408040u), (10, 10, 0x408000u));
            shown.Render(list =>
            {
                list.PushOpacity(0.5f);
                list.FillRect(0, 0, 80, 80, Clear);
                list.NativeView(clear, 20, 20, 40, 40);
                list.Pop();
            });
            bool alone = shown.WaitFor((30, 30, 0x404080u), (10, 10, 0x808000u));
            shown.Render(list =>
            {
                list.FillRect(0, 0, 80, 80, Clear);
                list.NativeView(view, 20, 20, 40, 40);
            });
            bool full = shown.WaitFor((30, 30, Red), (10, 10, Blue));

            Assert.Equal((true, true, true, true), (one, nested, alone, full));
        });

    /// <summary>
    /// A native view in a clip that cuts out is shown whole, and an opacity group around them makes its room for the whole view.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 200 by 100 pixels that shows a green frame; a red native view with the box (20, 20, 40, 40).
    ///
    /// Steps:
    /// - Cut the circle of radius 10 about (40, 40) out, and draw in it a blue rectangle at (0, 0, 80, 80) and the view. Then draw, in
    ///   a group of opacity 0.5, the blue rectangle, and the view in the same clip.
    ///
    /// Expected:
    /// - The view is red in the circle and beside it. In the group it is half red and half green in the circle and beside it, with no
    ///   blue in either.
    /// </remarks>
    [Fact]
    public void ClipOut_ShowsANativeViewWhole() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);

            shown.Render(list =>
            {
                list.PushClipOut(30, 30, 20, 20, new CornerRadii(10));
                list.FillRect(0, 0, 80, 80, Clear);
                list.NativeView(view, 20, 20, 40, 40);
                list.Pop();
            });
            bool whole = shown.WaitFor((40, 40, Red), (24, 24, Red), (10, 10, Blue));
            shown.Render(list =>
            {
                list.PushOpacity(0.5f);
                list.FillRect(0, 0, 80, 80, Clear);
                list.PushClipOut(30, 30, 20, 20, new CornerRadii(10));
                list.NativeView(view, 20, 20, 40, 40);
                list.PopTo(0);
            });
            bool faded = shown.WaitFor((40, 40, 0x008080u), (24, 24, 0x008080u), (10, 10, 0x808000u));

            Assert.Equal((true, true), (whole, faded));
        });

    /// <summary>
    /// The room that an opacity group makes for a native view has the transform and the clips around the view, inside the group and
    /// around it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 200 by 100 pixels that shows a green frame; a red native view with the box (0, 0, 40, 40).
    ///
    /// Steps:
    /// - Draw, in a group of opacity 0.5, a blue rectangle at (60, 0, 120, 100) and the view turned by 45 degrees and scaled by 1.5
    ///   about (120, 50) (a diamond that reaches 42 pixels to each side). Then the view at (100, 20) in a circle of radius 20, in the
    ///   group. Then the first with the turn around the group, and the rectangle at (-10, -10, 60, 60) in it.
    ///
    /// Expected:
    /// - In the diamond, near its corners too, half red and half green; between it and the corners of its bounds, half blue and half
    ///   green. The circle has the same two inside it and at its box's corner. With the turn around the group, the diamond is the same
    ///   and the rectangle's edge around it is half blue and half green.
    /// </remarks>
    [Fact]
    public void OpacityGroup_MakesRoomForATurnedAndAClippedView() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);
            const uint Faded = 0x008080;
            const uint Beside = 0x808000;
            Matrix3x2 turned =
                Matrix3x2.CreateTranslation(-20, -20)
                * Matrix3x2.CreateScale(1.5f)
                * Matrix3x2.CreateRotation(MathF.PI / 4)
                * Matrix3x2.CreateTranslation(120, 50);

            shown.Render(list =>
            {
                list.PushOpacity(0.5f);
                list.FillRect(60, 0, 120, 100, Clear);
                list.PushTransform(turned);
                list.NativeView(view, 0, 0, 40, 40);
                list.PopTo(0);
            });
            bool inside = shown.WaitFor((120, 50, Faded), (82, 50, Faded), (120, 12, Faded), (90, 20, Beside), (150, 80, Beside), (20, 50, Green));
            shown.Render(list =>
            {
                list.PushOpacity(0.5f);
                list.FillRect(60, 0, 120, 100, Clear);
                list.PushClip(100, 20, 40, 40, new CornerRadii(20));
                list.NativeView(view, 100, 20, 40, 40);
                list.PopTo(0);
            });
            bool round = shown.WaitFor((120, 40, Faded), (102, 40, Faded), (102, 22, Beside), (137, 57, Beside));
            shown.Render(list =>
            {
                list.PushTransform(turned);
                list.PushOpacity(0.5f);
                list.FillRect(-10, -10, 60, 60, Clear);
                list.NativeView(view, 0, 0, 40, 40);
                list.PopTo(0);
            });
            bool around = shown.WaitFor((120, 50, Faded), (82, 50, Faded), (120, 12, Faded), (68, 50, Beside), (95, 25, Beside));

            Assert.Equal((true, true, true), (inside, round, around));
        });

    /// <summary>
    /// The move to DirectComposition changes no pixel of the window's picture, the subpixels of ClearType text included.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window that shows a green frame with a line of black ClearType text on white. The text rendering is set to
    ///   RGB subpixels, whatever the machine's setting is.
    ///
    /// Steps:
    /// - Read all the pixels the window shows. Draw the same frame with a native view in the bottom right corner, wait until it shows,
    ///   and read them again.
    ///
    /// Expected:
    /// - Outside the view's box the pixels are equal, and some of them have a red that differs from their blue, which text drawn in
    ///   gray on white has not.
    /// </remarks>
    [Fact]
    public void MovingToDirectComposition_ChangesNoPixelOfThePicture() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);
            using var font = new Font(FontBytes);
            using var shaper = new TextShaper();
            using var rasterizer = new DirectWriteGlyphRasterizer();
            shown.Atlas = new GlyphAtlas(rasterizer);
            shown.Renderer.TextRendering = new(GlyphCoverage.Rgb, false, Gamma: 1.8f, GrayscaleContrast: 1.0f, ClearTypeContrast: 0.5f);
            shown.Render(Text);
            Assert.True(shown.WaitFor((190, 90, Green)));
            uint[] before = shown.ReadShown();
            shown.Render(list =>
            {
                Text(list);
                list.NativeView(view, 180, 80, 20, 20);
            });
            Assert.True(shown.WaitFor((190, 90, Red)));
            uint[] after = shown.ReadShown();

            int colored = 0;
            for (int y = 0; y < 100; y++)
            {
                for (int x = 0; x < 200; x++)
                {
                    if (x < 180 || y < 80)
                    {
                        uint pixel = before[(y * 200) + x];
                        colored += (pixel & 0xFF) != (pixel >> 16) ? 1 : 0;
                        Assert.True(pixel == after[(y * 200) + x], $"({x}, {y}) was {pixel:X6} and is {after[(y * 200) + x]:X6}.");
                    }
                }
            }

            Assert.True(colored > 20, $"{colored} pixels have the subpixels of ClearType.");

            // On the green of the frame, black text has neither red nor blue, however it is drawn.
            void Text(DisplayList list)
            {
                list.FillRect(0, 0, 180, 80, Color.FromRgb(0xFFFFFF));
                _ = list.DrawText(
                    shaper.Shape(font, "HWMil", TextLanguage.FromTag("en")),
                    font,
                    32,
                    shown.Atlas!,
                    10,
                    50,
                    Color.FromRgb(0),
                    GlyphCoverage.Rgb
                );
            }
        });

    /// <summary>
    /// A window that moved shows its frames at a new size, and the color behind its tree where the last frame does not reach.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 200 by 100 pixels with a green frame, a clear color of blue, and a native view.
    ///
    /// Steps:
    /// - Make the window 300 by 160 and read (30, 80) and (250, 130) before any frame. Resize the renderer, draw the green frame at the
    ///   new size with the view at (200, 100, 40, 40), and read (220, 120) and (280, 150).
    ///
    /// Expected:
    /// - Green and blue; then red and green.
    /// </remarks>
    [Fact]
    public void ResizedWindow_ShowsTheClearColorAndThenTheNewFrame() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);
            shown.Render(list => list.NativeView(view, 20, 20, 40, 40));
            Assert.True(shown.WaitFor((30, 30, Red), (30, 80, Green)));

            shown.SetSize(300, 160);
            bool waiting = shown.WaitFor((30, 80, Green), (250, 130, Blue));
            shown.Renderer.Resize(300, 160);
            shown.Render(list => list.NativeView(view, 200, 100, 40, 40));
            bool drawn = shown.WaitFor((220, 120, Red), (280, 150, Green));

            Assert.Equal((true, true), (waiting, drawn));
        });

    /// <summary>
    /// A native view stays in its layer when the window's Direct3D device is lost, and shows with the renderer made again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shared WARP device with a renderer of an opaque window that moved for a native view.
    ///
    /// Steps:
    /// - Lose the device, wait until it is made again, and draw the frame again. Then draw it with the view in another place.
    ///
    /// Expected:
    /// - The renderer is on a new device; the window shows the frame and the view, also in the new place; the view was attached once and
    ///   not detached.
    /// </remarks>
    [Fact]
    public void LostDevice_KeepsTheNativeView() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var device = new D3D11SharedDevice(useWarp: true, time);
            using var shown = new ShownWindow(200, 100, device);
            using var view = new ColorView(red: true);
            shown.Render(list => list.NativeView(view, 20, 20, 40, 40));
            Assert.True(shown.WaitFor((30, 30, Red), (130, 30, Green)));

            DeviceLossFaults.RingLossEvent(device);
            device.LossEventSignaled();
            Assert.True(shown.Renderer.IsLost);
            time.Advance(D3D11SharedDevice.FirstWait);
            Assert.False(shown.Renderer.IsLost);
            shown.Render(list => list.NativeView(view, 20, 20, 40, 40));
            bool again = shown.WaitFor((30, 30, Red), (130, 30, Green));
            shown.Render(list => list.NativeView(view, 120, 20, 40, 40));
            bool moved = shown.WaitFor((30, 30, Green), (130, 30, Red));

            Assert.Equal((true, true), (again, moved));
            Assert.Equal(["attached", "40x40"], view.Calls);
            Assert.False(shown.Renderer.IsComposed);
        });

    /// <summary>
    /// A Mica window, which DirectComposition shows from the start, takes a native view without another swap chain.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows 11 build 22621 or later; a Mica window that shows a green frame.
    ///
    /// Steps:
    /// - Read the frame's waitable object. Draw the frame with a red native view at (20, 20, 40, 40).
    ///
    /// Expected:
    /// - The window shows the view over its picture; the renderer is composed as before, with the same waitable object.
    /// </remarks>
    [Fact]
    public void MicaWindow_TakesANativeViewWithoutMoving()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
        {
            Assert.Skip("Windows draws the system backdrop from build 22621 on.");
        }

        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100, mica: true);
            using var view = new ColorView(red: true);
            shown.Render(list => { });
            Assert.True(shown.WaitFor((30, 30, Green)));
            nint clock = shown.Renderer.FrameLatencyWaitableObject;

            shown.Render(list => list.NativeView(view, 20, 20, 40, 40));
            bool placed = shown.WaitFor((30, 30, Red), (130, 30, Green));

            Assert.True(placed);
            Assert.True(shown.Renderer.IsComposed);
            Assert.Equal(clock, shown.Renderer.FrameLatencyWaitableObject);
        });
    }

    /// <summary>
    /// A window that cannot move goes on as before: it shows its picture, and the native view is told once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window whose renderer refuses a composition swap chain.
    ///
    /// Steps:
    /// - Draw a green frame with a native view, two times.
    ///
    /// Expected:
    /// - The window shows the frame where the view would be; the view was refused once and nothing else.
    /// </remarks>
    [Fact]
    public void WindowThatCannotMove_ShowsItsPicture() =>
        ui.Invoke(() =>
        {
            D3D11Renderer.RefuseComposition = true;
            try
            {
                using var shown = new ShownWindow(200, 100);
                using var view = new ColorView(red: true);

                shown.Render(list => list.NativeView(view, 20, 20, 40, 40));
                shown.Render(list => list.NativeView(view, 20, 20, 40, 40));
                bool picture = shown.WaitFor((30, 30, Green));

                Assert.True(picture);
                Assert.Equal(["refused"], view.Calls);
            }
            finally
            {
                D3D11Renderer.RefuseComposition = false;
            }
        });

    /// <summary>
    /// The host's frames wait on the new swap chain after the move, and closing the window detaches the view.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Win32 platform app on WARP with an opaque window.
    ///
    /// Steps:
    /// - Read the waitable object of the window's renderer. Draw and present a frame with a native view. Read it again, and the handle
    ///   the window's frame scheduler waits on. Dispose the window, and then the app, as the host does.
    ///
    /// Expected:
    /// - The object is another one, and the scheduler waits on it. The view is detached.
    /// </remarks>
    [Fact]
    public void PlatformWindow_WaitsOnTheNewSwapChain() =>
        ui.Invoke(() =>
        {
            using var view = new ColorView(red: true);
            using (var app = new Win32PlatformApp { UseWarp = true })
            {
                using var core = new WindowCore(null, app.Settings, app.Clipboard, null, null, null);
                var spec = new WindowSpec
                {
                    Title = "Moves",
                    Width = 200,
                    Height = 100,
                };
                using var window = (Win32PlatformWindow)app.OpenWindow(core, spec);
                nint before = window.Renderer.FrameLatencyWaitableObject;
                var list = new DisplayList();
                list.NativeView(view, 20, 20, 40, 40);
                window.Renderer.Render(list, Clear);

                nint after = window.Renderer.FrameLatencyWaitableObject;
                Assert.NotEqual(before, after);
                Assert.Equal(after, (nint)window.Window.Frames!.WaitHandle);
            }

            Assert.Equal(["attached", "40x40", "detached"], view.Calls);
        });

    /// <summary>
    /// A frame that waits for the GPU when a native view replaces the window's swap chain is not presented, as it was drawn for the
    /// swap chain before: the window asks for a frame that draws everything again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Win32 platform app on WARP with a hidden opaque window that shows an empty box, no frame asked for, and an event that is
    ///   not set, for the GPU's end of the frame before.
    ///
    /// Steps:
    /// - Ask the window's scheduler for a present that waits for the event. Draw and present a frame with a native view with the
    ///   renderer. Set the event.
    ///
    /// Expected:
    /// - Before the frame, the present waits. After it, none waits and the present did not run; a frame is asked for, and the
    ///   scheduler waits on the new swap chain's object.
    /// </remarks>
    [Fact]
    public void PlatformWindow_DropsTheWaitingPresent_WhenTheSwapChainIsReplaced() =>
        RunMounted(
            (core, window, gpu) =>
            {
                Win32FrameScheduler frames = window.Window.Frames!;
                nint before = window.Renderer.FrameLatencyWaitableObject;
                int presents = 0;
                frames.RequestPresent((nint)gpu, () => presents++);
                Assert.True(frames.IsPresentWaiting);
                using var view = new ColorView(red: true);
                var list = new DisplayList();
                list.NativeView(view, 20, 20, 40, 40);

                window.Renderer.Render(list, Clear);
                _ = SetEvent(gpu);

                Assert.Equal((false, 0, true), (frames.IsPresentWaiting, presents, frames.HasPendingFrame));
                Assert.NotEqual(before, window.Renderer.FrameLatencyWaitableObject);
                Assert.Equal(window.Renderer.FrameLatencyWaitableObject, (nint)frames.WaitHandle);
                core.Dispose();
            }
        );

    /// <summary>
    /// When the size changes while the first frame with a native view waits for the GPU, that frame is not presented; the frame of
    /// the new size is, and it moves the window to the new swap chain.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Win32 platform app on WARP with a hidden opaque window that shows an empty box, no frame asked for, and an event that is
    ///   not set, for the GPU's end of the frame before.
    ///
    /// Steps:
    /// - Draw a frame with a native view with the renderer, and ask the window's scheduler for its present, which waits for the
    ///   event. Wait up to 5 s for the GPU's end of the box's frame. Resize the window to 360 x 240 with <c>SetWindowPos</c>, which
    ///   sends <c>WM_SIZE</c> before it returns. Set the event.
    ///
    /// Expected:
    /// - Before the resize, the present waits. After it, none waits and that present did not run; the window presented one frame.
    /// - The renderer has the window's new size, and the scheduler's clock is the new swap chain's object.
    /// </remarks>
    [Fact]
    public void PlatformWindow_DropsTheWaitingPresentOfTheMove_WhenTheSizeChanges() =>
        RunMounted(
            (core, window, gpu) =>
            {
                Win32FrameScheduler frames = window.Window.Frames!;
                nint before = window.Renderer.FrameLatencyWaitableObject;
                using var view = new ColorView(red: true);
                var list = new DisplayList();
                list.NativeView(view, 20, 20, 40, 40);
                window.Renderer.Draw(list, Clear);
                int presents = 0;
                frames.RequestPresent((nint)gpu, () => presents++);
                Assert.True(frames.IsPresentWaiting);
                int shown = core.Frames.PresentCount;

                // The resize waits at most 100 ms for the GPU's end of the mounted frame: it has finished here.
                Assert.Equal(WAIT.WAIT_OBJECT_0, WaitForSingleObject((HANDLE)window.Renderer.LastFrameDoneEvent, 5_000));

                const uint flags = SWP.SWP_NOMOVE | SWP.SWP_NOZORDER | SWP.SWP_NOACTIVATE;
                Assert.True(SetWindowPos(window.Window.Hwnd, HWND.NULL, 0, 0, 360, 240, flags));
                _ = SetEvent(gpu);

                Assert.Equal((false, 0, shown + 1), (frames.IsPresentWaiting, presents, core.Frames.PresentCount));
                Assert.Equal(window.ClientSize, (window.Renderer.Width, window.Renderer.Height));
                Assert.NotEqual(before, window.Renderer.FrameLatencyWaitableObject);
                Assert.Equal(window.Renderer.FrameLatencyWaitableObject, (nint)frames.WaitHandle);
                core.Dispose();
            }
        );

    /// <summary>
    /// Frames that draw a native view allocate nothing, whether it stays or its transform, its clip, and its opacity move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window that shows and moved for a native view, and a list that draws the view, in the same place or over a rectangle
    ///   in an opacity group, a turn with a zoom, and a rounded clip that differ from frame to frame. The window shows because the
    ///   compositor may take no frame of a hidden one, and a present that waits for it then does not return (Issue #1809).
    ///
    /// Steps:
    /// - Render the list 10 times, then 20 times more while the thread's allocations are counted. After each frame, wait up to 5 s
    ///   until the compositor took it.
    ///
    /// Expected:
    /// - Each frame was taken. No byte is allocated in the 20 frames.
    /// </remarks>
    /// <param name="moves">Whether the scopes around the view move.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FramesWithANativeView_AllocateNothing(bool moves) =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);
            var list = new DisplayList();
            int frame = 0;
            Render();

            // The new swap chain's object starts signaled once, before any frame.
            Assert.True(shown.WaitUntilTaken());
            Assert.True(shown.WaitUntilTaken());
            for (int i = 0; i < 9; i++)
            {
                Render();
                Assert.True(shown.WaitUntilTaken());
            }

            int taken = 0;
            PerformanceAssert.EndBackgroundGc();
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20 && taken == i; i++)
            {
                Render();
                taken += shown.WaitUntilTaken() ? 1 : 0;
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.Equal((20, 0L), (taken, allocated));

            void Render()
            {
                list.Reset();
                if (moves)
                {
                    frame++;
                    list.PushOpacity(0.5f + (frame * 0.01f));
                    list.FillRect(0, 0, 80, 80, Picture);
                    list.PushTransform(Matrix3x2.CreateScale(1 + (frame * 0.01f)) * Matrix3x2.CreateRotation(frame * 0.01f));
                    list.PushClip(frame, 10, 60, 60, new CornerRadii(8));
                }

                list.NativeView(view, 20, 20, 40, 40);
                list.PopTo(0);
                shown.Renderer.Render(list, Clear);
            }
        });

    /// <summary>
    /// A renderer without a window refuses a native view, once, and draws the rest.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer on WARP.
    ///
    /// Steps:
    /// - Draw a green rectangle and a native view over it, two times. Read the pixel under the view.
    ///
    /// Expected:
    /// - Green, and the view was refused once.
    /// </remarks>
    [Fact]
    public void OffscreenRenderer_RefusesANativeView() =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(64, 32);
            using var view = new ColorView(red: true);
            var list = new DisplayList();
            list.FillRect(0, 0, 64, 32, Picture);
            list.NativeView(view, 8, 8, 16, 16);

            renderer.Render(list, Clear);
            renderer.Render(list, Clear);

            Assert.Equal(Picture, renderer.ReadPixel(12, 12));
            Assert.Equal(["refused"], view.Calls);
        });

    /// <summary>
    /// A native view's notice that its cursor changed reaches what the renderer was given for it, whether it was given before the
    /// window's composition was made or after (design §5.0.6, "カーソル").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 200 by 100 pixels; its renderer is given a first counter before it draws.
    ///
    /// Steps:
    /// - Show a frame with a native view; the view tells its site that its cursor changed. Give the renderer a second counter; the
    ///   view tells it again.
    ///
    /// Expected:
    /// - The first counter is 1, the second is 1.
    /// </remarks>
    [Fact]
    public void CursorChanged_CallsWhatTheRendererWasGiven() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);
            int first = 0;
            int second = 0;
            ((IRenderTarget)shown.Renderer).UseNativeCursor(() => first++);
            shown.Render(list => list.NativeView(view, 20, 20, 40, 40));

            view.Site!.CursorChanged();
            ((IRenderTarget)shown.Renderer).UseNativeCursor(() => second++);
            view.Site!.CursorChanged();

            Assert.Equal((1, 1), (first, second));
        });

    /// <summary>
    /// A native view that puts new content in its layer between frames, as a web view does when its browser is ready, has it shown with
    /// no other frame (Issue #2436).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 200 by 100 pixels that shows a green frame with a red native view at (20, 20, 40, 40).
    ///
    /// Steps:
    /// - With no frame after it, give the view's layer a blue swap chain and tell the window; read (30, 30).
    ///
    /// Expected:
    /// - Blue, after one commit of the window's tree.
    /// </remarks>
    [Fact]
    public void ContentChangedBetweenFrames_ShowsWithNoOtherFrame() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);
            shown.Render(list => list.NativeView(view, 20, 20, 40, 40));
            bool red = shown.WaitFor((30, 30, Red));
            int commits = shown.Renderer.CompositionCommits;

            view.Paint(isRed: false);
            view.Site!.ContentChanged();
            bool blue = shown.WaitFor((30, 30, Blue));

            Assert.Equal((true, true, commits + 1), (red, blue, shown.Renderer.CompositionCommits));
        });

    /// <summary>
    /// A native view that changes its layer's content while a frame is under way has it shown by the frame's own commit, after the
    /// present, and not before the frame's picture (Issue #2436).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 200 by 100 pixels that shows a green frame with a red native view at (20, 20, 40, 40).
    ///
    /// Steps:
    /// - Draw the same frame without presenting it; give the view's layer a blue swap chain and tell the window; count the commits;
    ///   present the frame; read (30, 30).
    ///
    /// Expected:
    /// - No commit before the present, one with it, and blue.
    /// </remarks>
    [Fact]
    public void ContentChangedInAFrame_ShowsWithTheFramesCommit() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);
            shown.Render(list => list.NativeView(view, 20, 20, 40, 40));
            bool red = shown.WaitFor((30, 30, Red));
            int commits = shown.Renderer.CompositionCommits;

            shown.Draw(list => list.NativeView(view, 20, 20, 40, 40));
            view.Paint(isRed: false);
            view.Site!.ContentChanged();
            int beforePresent = shown.Renderer.CompositionCommits;
            shown.Renderer.Present();
            bool blue = shown.WaitFor((30, 30, Blue));

            Assert.Equal((true, commits, commits + 1, true), (red, beforePresent, shown.Renderer.CompositionCommits, blue));
        });

    /// <summary>
    /// A native view that changes its layer's content while a frame is under way has it shown when the frame is dropped for its size,
    /// which presents and commits nothing (Issue #2436).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 200 by 100 pixels that shows a green frame with a red native view at (20, 20, 40, 40); a buffer limit that
    ///   the next frame's 300 rectangles pass; the report of the dropped frame taken by the test.
    ///
    /// Steps:
    /// - Draw the frame of 300 rectangles; give the view's layer a blue swap chain and tell the window; count the commits; present;
    ///   read (30, 30).
    ///
    /// Expected:
    /// - The draw was dropped and reported once, no commit before the present, one with it, and blue.
    /// </remarks>
    [Fact]
    public void ContentChangedInADroppedFrame_ShowsWithThePresent() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);
            shown.Render(list => list.NativeView(view, 20, 20, 40, 40));
            bool red = shown.WaitFor((30, 30, Red));
            int commits = shown.Renderer.CompositionCommits;
            shown.Renderer.BufferLimit = 256 * 32;
            Action<ErrorReport> previous = ErrorReporting.Handler;
            var reports = new List<Type>();
            ErrorReporting.Handler = report => reports.Add(report.Exception.GetType());
            try
            {
                shown.Draw(list =>
                {
                    for (int i = 0; i < 300; i++)
                    {
                        list.FillRect(i % 200, 0, 1, 1, Picture);
                    }

                    list.NativeView(view, 20, 20, 40, 40);
                });
                bool dropped = shown.Renderer.DroppedLastDraw;
                view.Paint(isRed: false);
                view.Site!.ContentChanged();
                int beforePresent = shown.Renderer.CompositionCommits;
                shown.Renderer.Present();
                bool blue = shown.WaitFor((30, 30, Blue));

                Assert.Equal((true, true, commits, commits + 1, true), (red, dropped, beforePresent, shown.Renderer.CompositionCommits, blue));
                Assert.Equal([typeof(FrameTooLargeException)], reports);
            }
            finally
            {
                ErrorReporting.Handler = previous;
            }
        });

    // A core mounted with a box in a hidden window of the host's path on WARP, with no frame asked for, and an event that is not set. The
    // test disposes the core, which closes the window, before its native view goes. A test presents once on each swap chain: the
    // compositor may take no frame of a hidden window, and a second present may then not return (Issue #1809).
    private void RunMounted(Action<WindowCore, Win32PlatformWindow, HANDLE> test) =>
        ui.Invoke(() =>
        {
            HANDLE gpu = CreateEventW(null, BOOL.TRUE, BOOL.FALSE, null);
            Assert.NotEqual(HANDLE.NULL, gpu);
            try
            {
                using var app = new Win32PlatformApp { UseWarp = true };
                using var atlas = new GlyphAtlas(app.CreateRasterizer, threads: 1);
                using var core = new WindowCore(null, app.Settings, app.Clipboard, null, null, null);
                var spec = new WindowSpec
                {
                    Title = "Waits",
                    Width = 200,
                    Height = 100,
                };
                var window = (Win32PlatformWindow)app.OpenWindow(core, spec);
                core.Connect(window, atlas, Clear);
                window.Attach();
                (int width, int height) = window.ClientSize;
                float scale = window.ScaleFactor;
                core.Mount(Elements.Box, null, default, "NativeViewTests", new Size(width / scale, height / scale), scale);
                window.Window.Frames!.CancelFrame();
                Assert.False(window.Window.Frames.HasPendingFrame);
                test(core, window, gpu);
            }
            finally
            {
                _ = CloseHandle(gpu);
            }
        });

    // A window shown without activation, at an exact client size, whose every frame is filled green.
    private sealed class ShownWindow : IDisposable
    {
        private readonly Win32Window _window;
        private readonly DisplayList _list = new();
        private int _width;
        private int _height;

        public ShownWindow(int width, int height, D3D11SharedDevice? device = null, bool mica = false)
        {
            _window = new Win32Window("native view", width, height, TitleBarKind.System, mica);
            BOOL off = BOOL.TRUE;
            _ = DwmSetWindowAttribute(_window.Hwnd, (uint)DWMWINDOWATTRIBUTE.DWMWA_TRANSITIONS_FORCEDISABLED, &off, (uint)sizeof(BOOL));
            SetSize(width, height);
            _ = ShowWindow(_window.Hwnd, SW.SW_SHOWNOACTIVATE);
            Renderer = device?.CreateRenderer(_window.Handle, width, height, composed: mica)
                ?? D3D11Renderer.Create(_window.Handle, width, height, useWarp: true, composed: mica);
            Renderer.TextRendering = _window.TextRendering;
        }

        public D3D11Renderer Renderer { get; }

        public GlyphAtlas? Atlas { get; set; }

        // The scale of the frames, as a window on a display of that scale has.
        public float Scale { get; set; } = 1;

        public void Render(Action<DisplayList> draw)
        {
            Draw(draw);
            Renderer.Present();
        }

        // A frame drawn and not presented.
        public void Draw(Action<DisplayList> draw)
        {
            _list.Reset(Scale);
            _list.FillRect(0, 0, _width, _height, Picture);
            draw(_list);
            if (Atlas is not null)
            {
                _list.ResolveGlyphs(Atlas);
            }

            Renderer.Draw(_list, Clear, Atlas);
        }

        // The client area gets the size whatever the window's frame takes.
        public void SetSize(int width, int height)
        {
            RECT outer;
            RECT client;
            _ = GetWindowRect(_window.Hwnd, &outer);
            _ = GetClientRect(_window.Hwnd, &client);
            int wide = outer.right - outer.left - client.right + width;
            int high = outer.bottom - outer.top - client.bottom + height;
            _ = SetWindowPos(_window.Hwnd, HWND.NULL, 0, 0, wide, high, SWP.SWP_NOMOVE | SWP.SWP_NOZORDER | SWP.SWP_NOACTIVATE);
            Assert.Equal((width, height), _window.ClientSize);
            (_width, _height) = (width, height);
        }

        // Whether the compositor took a frame of the swap chain within 5 s: one signal of the swap chain's object.
        public bool WaitUntilTaken() => WaitForSingleObject((HANDLE)Renderer.FrameLatencyWaitableObject, 5_000) == WAIT.WAIT_OBJECT_0;

        // Whether the window comes to show these colors (0x00BBGGRR) within 60 compositions.
        public bool WaitFor(params ReadOnlySpan<(int X, int Y, uint Color)> expected)
        {
            for (int i = 0; i < 60; i++)
            {
                _ = DwmFlush();
                uint[] pixels = ReadShown();
                bool all = true;
                foreach ((int x, int y, uint color) in expected)
                {
                    all &= IsNear(pixels[(y * _width) + x], color);
                }

                if (all)
                {
                    return true;
                }
            }

            return false;
        }

        // The same color, or, for one that a blend makes, at most 3 of 255 away in each channel.
        private static bool IsNear(uint shown, uint expected)
        {
            if (expected is Red or Green or Blue)
            {
                return shown == expected;
            }

            for (int shift = 0; shift < 24; shift += 8)
            {
                if (Math.Abs((int)((shown >> shift) & 0xFF) - (int)((expected >> shift) & 0xFF)) > 3)
                {
                    return false;
                }
            }

            return true;
        }

        public uint[] ReadShown()
        {
            HWND hwnd = _window.Hwnd;
            HDC windowDc = GetDC(hwnd);
            HDC memory = CreateCompatibleDC(windowDc);
            HBITMAP bitmap = CreateCompatibleBitmap(windowDc, _width, _height);
            HGDIOBJ previous = SelectObject(memory, bitmap);
            try
            {
                _ = PrintWindow(hwnd, memory, PW_CLIENTONLY | PW_RENDERFULLCONTENT);
                uint[] pixels = new uint[_width * _height];
                for (int i = 0; i < pixels.Length; i++)
                {
                    pixels[i] = (uint)GetPixel(memory, i % _width, i / _width);
                }

                return pixels;
            }
            finally
            {
                _ = SelectObject(memory, previous);
                _ = DeleteObject(bitmap);
                _ = DeleteDC(memory);
                _ = ReleaseDC(hwnd, windowDc);
            }
        }

        public void Dispose()
        {
            Renderer.Dispose();
            _window.Dispose();
        }
    }

    // A native view of one color, which writes down what it is told. Its swap chain is on a device of its own.
    private sealed class ColorView(bool red) : INativeView, IDisposable
    {
        private bool _red = red;
        private int _width;
        private int _height;

        public bool IsOpaque { get; init; } = true;

        private readonly D3D11DeviceResources _device = D3D11DeviceResources.CreateOn(D3D_DRIVER_TYPE_WARP, featureLevel10: false);
        private IDCompositionVisual* _layer;
        private IDXGISwapChain2* _content;

        public List<string> Calls { get; } = [];

        public INativeViewSite? Site { get; private set; }

        public void Attached(nint layer, INativeViewSite site)
        {
            Calls.Add("attached");
            _layer = (IDCompositionVisual*)layer;
            Site = site;
        }

        public List<float> Zooms { get; } = new(64);

        public List<float> Scales { get; } = [];

        public void Zoomed(float zoom) => Zooms.Add(zoom);

        public void Resized(int width, int height, float scale)
        {
            Calls.Add($"{width}x{height}");
            Scales.Add(scale);
            (_width, _height) = (width, height);
            Paint(_red);
        }

        public void Paint(bool isRed) => Paint(isRed, _width, _height);

        // Puts a new swap chain of the color in the layer.
        public void Paint(bool isRed, int width, int height)
        {
            _red = isRed;
            ReleaseContent();
            _content = WindowComposition.TryCreateSwapChain(_device.Device, width, height, DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_IGNORE, 0);
            Assert.True(_content is not null, "The view's swap chain could not be made.");
            ID3D11Texture2D* buffer;
            ID3D11RenderTargetView* target;
            Check(_content->GetBuffer(0, __uuidof<ID3D11Texture2D>(), (void**)&buffer));
            Check(_device.Device->CreateRenderTargetView((ID3D11Resource*)buffer, null, &target));
            float* color = stackalloc float[] { _red ? 1 : 0, 0, _red ? 0 : 1, 1 };
            _device.Context->ClearRenderTargetView(target, color);
            _ = target->Release();
            _ = buffer->Release();
            Check(_content->Present(0, 0));
            Check(_layer->SetContent((IUnknown*)_content));
        }

        public void Detached()
        {
            Calls.Add("detached");
            _layer = null;
            Site = null;
        }

        public void Refused() => Calls.Add("refused");

        public void Dispose()
        {
            ReleaseContent();
            _device.Dispose();
        }

        private static void Check(HRESULT result) => Assert.True(result >= 0, $"0x{(int)result:X8}");

        private void ReleaseContent()
        {
            if (_content is not null)
            {
                _ = _content->Release();
                _content = null;
            }
        }
    }
}
