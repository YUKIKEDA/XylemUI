namespace XylemUI.Rendering.D3D11.Tests;

// The third PR of row NV1 (design §5.0.6, "層"): the popups of a window with a native view are drawn over it, into transparent
// pictures, one for each of them and no larger than it needs, which are there only while such a popup is open. The first list of a
// frame is the window's, the others are its popups'.
public sealed unsafe partial class NativeViewTests
{
    private const uint White = 0xFFFFFF;

    /// <summary>
    /// A popup shows over a native view of the window, the view shows through where the popup draws nothing or draws half, and closing
    /// the popup takes its picture away.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window that shows a green frame with a red native view at (20, 20, 60, 60).
    ///
    /// Steps:
    /// - Draw a popup that fills (40, 40, 10, 10) white, (40, 60, 10, 10) with blue at half alpha, and (120, 40, 10, 10) white. Read the
    ///   window in the three, and beside them over the view and over the frame. Draw the frame without the popup.
    ///
    /// Expected:
    /// - White over the view and over the frame, the red and the blue at half over the view (128, 0, 127, within 2), red and green beside
    ///   them; one picture. After it closed, red and green, and no picture. The view was attached once and not detached.
    /// </remarks>
    [Fact]
    public void Popup_ShowsOverANativeView() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);
            DisplayList window = Window(200, 100, list => list.NativeView(view, 20, 20, 60, 60));
            DisplayList popup = Popup(list =>
            {
                list.FillRect(40, 40, 10, 10, Color.FromRgb(White));
                list.FillRect(40, 60, 10, 10, new Color(0, 0, 255, 128));
                list.FillRect(120, 40, 10, 10, Color.FromRgb(White));
            });

            Show(shown, window);
            Assert.True(shown.WaitFor((30, 30, Red), (45, 45, Red), (125, 45, Green)));
            int before = shown.Renderer.PictureCount;
            Show(shown, window, popup);
            bool open = shown.WaitFor((45, 45, White), (125, 45, White), (30, 30, Red), (110, 45, Green));
            uint half = shown.ReadShown()[(65 * 200) + 45];
            int during = shown.Renderer.PictureCount;
            Show(shown, window);
            bool closed = shown.WaitFor((45, 45, Red), (45, 65, Red), (125, 45, Green));

            Assert.Equal((true, true), (open, closed));
            Assert.Equal((0, 1, 0), (before, during, shown.Renderer.PictureCount));
            Assert.InRange((int)(half & 0xFF), 125, 129);
            Assert.InRange((int)(half >> 16), 126, 130);
            Assert.Equal(0u, (half >> 8) & 0xFF);
            Assert.Equal(["attached", "60x60"], view.Calls);
        });

    /// <summary>
    /// A native view in a popup lies between the popup's picture and that of the popups after it, and the pictures follow as the popups
    /// and the views come and go.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window with a green frame that has a red native view at (20, 20, 100, 60), or none; a popup that fills
    ///   (30, 30, 80, 40) white and has a blue native view at (40, 40, 50, 20); and a popup over it that fills (50, 45, 10, 10) green.
    ///
    /// Steps:
    /// - Show the window with both popups; without the last; without the window's view and with both; with no popup; with the window's
    ///   view and both again. After each, read (25, 25), (35, 35), (45, 50), and (55, 50).
    ///
    /// Expected:
    /// - Red, white, blue, green, in two pictures. Red, white, blue, blue, in one. Green, white, blue, green, in one, as the first popup
    ///   is drawn into the window's. Green everywhere, in none. Then as at first.
    /// </remarks>
    [Fact]
    public void ViewInAPopup_LiesUnderThePopupsAfterIt() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var red = new ColorView(red: true);
            using var blue = new ColorView(red: false);
            DisplayList window = Window(200, 100, list => list.NativeView(red, 20, 20, 100, 60));
            DisplayList empty = Window(200, 100, _ => { });
            DisplayList dialog = Popup(list =>
            {
                list.FillRect(30, 30, 80, 40, Color.FromRgb(White));
                list.NativeView(blue, 40, 40, 50, 20);
            });
            DisplayList menu = Popup(list => list.FillRect(50, 45, 10, 10, Picture));

            Check([window, dialog, menu], Red, White, Blue, Green, 2);
            Check([window, dialog], Red, White, Blue, Blue, 1);
            Check([empty, dialog, menu], Green, White, Blue, Green, 1);
            Check([empty], Green, Green, Green, Green, 0);
            Check([window, dialog, menu], Red, White, Blue, Green, 2);

            void Check(DisplayList[] lists, uint window, uint dialog, uint view, uint menu, int pictures)
            {
                Show(shown, lists);
                Assert.True(
                    shown.WaitFor((25, 25, window), (35, 35, dialog), (45, 50, view), (55, 50, menu)),
                    $"{lists.Length} lists, {pictures} pictures"
                );
                Assert.Equal(pictures, shown.Renderer.PictureCount);
            }
        });

    /// <summary>
    /// An open popup over a native view stays over it through a resize of the window and through a lost device.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shared WARP device with a renderer of an opaque window of 200 by 100 pixels, with a red native view at (20, 20, 40, 40) and a
    ///   popup that fills (30, 30, 10, 10) white.
    ///
    /// Steps:
    /// - Make the window and the renderer 300 by 160, and draw with the view and the popup 200 to the right and 90 down. Then lose the
    ///   device, wait until it is made again, and draw the same lists.
    ///
    /// Expected:
    /// - White at (235, 125) and red at (225, 115) after each; one picture.
    /// </remarks>
    [Fact]
    public void Popup_StaysOverTheViewThroughAResizeAndALostDevice() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var device = new D3D11SharedDevice(useWarp: true, time);
            using var shown = new ShownWindow(200, 100, device);
            using var view = new ColorView(red: true);
            Show(
                shown,
                Window(200, 100, list => list.NativeView(view, 20, 20, 40, 40)),
                Popup(list => list.FillRect(30, 30, 10, 10, Color.FromRgb(White)))
            );
            Assert.True(shown.WaitFor((35, 35, White), (25, 25, Red)));

            shown.SetSize(300, 160);
            shown.Renderer.Resize(300, 160);
            DisplayList window = Window(300, 160, list => list.NativeView(view, 220, 110, 40, 40));
            DisplayList popup = Popup(list => list.FillRect(230, 120, 10, 10, Color.FromRgb(White)));
            Show(shown, window, popup);
            bool resized = shown.WaitFor((235, 125, White), (225, 115, Red), (35, 35, Green));

            DeviceLossFaults.RingLossEvent(device);
            device.LossEventSignaled();
            Assert.True(shown.Renderer.IsLost);
            int lost = shown.Renderer.PictureCount;
            time.Advance(D3D11SharedDevice.FirstWait);
            Show(shown, window, popup);
            bool again = shown.WaitFor((235, 125, White), (225, 115, Red), (35, 35, Green));

            Assert.Equal((true, true), (resized, again));
            Assert.Equal((0, 1), (lost, shown.Renderer.PictureCount));
        });

    /// <summary>
    /// Frames with a popup over a native view allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window that shows a frame with a native view and a popup over it.
    ///
    /// Steps:
    /// - Draw the two lists 10 times, then 20 times more while the thread's allocations are counted. After each frame, wait up to 5 s
    ///   until the compositor took it.
    ///
    /// Expected:
    /// - Each frame was taken. No byte is allocated in the 20 frames.
    /// </remarks>
    [Fact]
    public void FramesWithAPopupOverAView_AllocateNothing() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);
            DisplayList[] lists =
            [
                Window(200, 100, list => list.NativeView(view, 20, 20, 40, 40)),
                Popup(list => list.FillRect(30, 30, 10, 10, Color.FromRgb(White))),
            ];
            Show(shown, lists);

            // The new swap chain's object starts signaled once, before any frame.
            Assert.True(shown.WaitUntilTaken());
            Assert.True(shown.WaitUntilTaken());
            for (int i = 0; i < 9; i++)
            {
                Show(shown, lists);
                Assert.True(shown.WaitUntilTaken());
            }

            int taken = 0;
            int rendered = 0;
            int runs = PerformanceAssert.DoesNotAllocate(20, _ =>
            {
                // After a frame that was not taken, no more are rendered: each would wait 5 s.
                if (taken == rendered)
                {
                    Show(shown, lists);
                    rendered++;
                    taken += shown.WaitUntilTaken() ? 1 : 0;
                }
            });
            Assert.Equal(runs, taken);
        });

    /// <summary>
    /// The copy of a frame, which the developer tools' screenshot reads, has the popups over a native view, blended as the window shows
    /// them, and not the view.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window with a green frame, a red native view at (20, 20, 60, 60), and a popup that fills (40, 40, 10, 10) white and
    ///   (40, 60, 10, 10) with blue at half alpha.
    ///
    /// Steps:
    /// - Draw the frame and copy it before the present. Read (30, 30), (45, 45), and (45, 65).
    ///
    /// Expected:
    /// - Green, white, and the green and the blue at half, within 1.
    /// </remarks>
    [Fact]
    public void CapturedFrame_HasThePopupsOverAView() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(200, 100);
            using var view = new ColorView(red: true);
            shown.Renderer.Draw(
                [
                    Window(200, 100, list => list.NativeView(view, 20, 20, 60, 60)),
                    Popup(list =>
                    {
                        list.FillRect(40, 40, 10, 10, Color.FromRgb(White));
                        list.FillRect(40, 60, 10, 10, new Color(0, 0, 255, 128));
                    }),
                ],
                Clear
            );

            Color[] frame = shown.Renderer.CaptureFrame();

            Assert.Equal((Picture, Color.FromRgb(White)), (frame[(30 * 200) + 30], frame[(45 * 200) + 45]));
            Color half = frame[(65 * 200) + 45];
            Assert.Equal((0, 255), (half.R, half.A));
            Assert.InRange(half.G, 126, 128);
            Assert.InRange(half.B, 127, 129);
        });

    /// <summary>
    /// A dialog's backdrop has one color over the whole window, inside the dialog's picture and around it, at each step of a fade, and
    /// the copy of the frame has the same.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 400 by 300 pixels with a green frame and a red native view at (0, 0, 400, 100); a dialog in a group of the
    ///   case's opacity: a backdrop of black at 77 of 255 over the window, and a white body at (150, 120, 100, 60). Its picture covers
    ///   (128, 64) to (256, 192).
    ///
    /// Steps:
    /// - Draw the dialog, copy the frame, and read the window on both sides of each edge of the picture.
    ///
    /// Expected:
    /// - One picture, of 128 by 128 at (128, 64). The two sides of each edge have the same color, which is not the frame's nor the view's,
    ///   in the window and in the copy.
    /// </remarks>
    /// <param name="opacity">The opacity of the dialog's group.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(0.37f)]
    public void Backdrop_IsOneColorAcrossThePicturesEdges(float opacity) =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(400, 300);
            using var view = new ColorView(red: true);
            DisplayList dialog = Popup(list =>
            {
                list.PushOpacity(opacity);
                list.FillRect(0, 0, 400, 300, new Color(0, 0, 0, 77));
                list.FillRect(150, 120, 100, 60, Color.FromRgb(White));
                list.Pop();
            });
            shown.Renderer.Draw([Window(400, 300, list => list.NativeView(view, 0, 0, 400, 100)), dialog], Clear);
            Color[] copy = shown.Renderer.CaptureFrame();
            shown.Renderer.Present();

            Assert.Equal([new System.Numerics.Vector4(128, 64, 128, 128)], shown.Renderer.PictureRegions);
            uint[] screen = [];
            Assert.True(
                SpinWait.SpinUntil(
                    () =>
                    {
                        screen = shown.ReadShown();
                        return (screen[(150 * 400) + 200] & 0xFF) > 0;
                    },
                    TimeSpan.FromSeconds(5)
                )
            );
            uint over = screen[(150 * 400) + 20];
            Assert.NotEqual(Green, over);
            Assert.NotEqual(Red, screen[(80 * 400) + 20]);
            (int, int, int, int)[] edges = [(128, 150, 127, 150), (255, 150, 256, 150), (200, 64, 200, 63), (200, 191, 200, 192)];
            foreach ((int inX, int inY, int outX, int outY) in edges)
            {
                Assert.Equal(screen[(outY * 400) + outX], screen[(inY * 400) + inX]);
                Assert.Equal(copy[(outY * 400) + outX], copy[(inY * 400) + inX]);
            }
        });

    /// <summary>
    /// The picture of a popup follows it: a small move keeps the picture's place, and a far one gives it a new one, with nothing left
    /// where the popup was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 600 by 400 pixels with a red native view over all of it, and a popup that fills 10 by 10 pixels white.
    ///
    /// Steps:
    /// - Draw the popup at (70, 70), (100, 100), and (500, 300). After each, read the picture's place and the window.
    ///
    /// Expected:
    /// - The picture is at (64, 64) with 64 by 64 pixels twice; then it holds (500, 300) to (510, 310). White where the popup is and red
    ///   where it was.
    /// </remarks>
    [Fact]
    public void Picture_FollowsItsPopup() =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(600, 400);
            using var view = new ColorView(red: true);
            DisplayList window = Window(600, 400, list => list.NativeView(view, 0, 0, 600, 400));
            var small = new System.Numerics.Vector4(64, 64, 64, 64);

            Assert.Equal(small, Move(70, 70, 300, 300));
            Assert.Equal(small, Move(100, 100, 75, 75));
            System.Numerics.Vector4 far = Move(500, 300, 105, 105);

            Assert.True(far.X <= 500 && far.Y <= 300 && far.X + far.Z >= 510 && far.Y + far.W >= 310, $"{far}");
            Assert.True(far.Z < 600, $"{far}");

            System.Numerics.Vector4 Move(int x, int y, int wasX, int wasY)
            {
                Show(shown, window, Popup(list => list.FillRect(x, y, 10, 10, Color.FromRgb(White))));
                Assert.True(shown.WaitFor((x + 5, y + 5, White), (wasX, wasY, Red)), $"({x}, {y})");
                return Assert.Single(shown.Renderer.PictureRegions);
            }
        });

    /// <summary>
    /// A path of a popup over a native view is drawn at its place in the popup's picture, which starts at neither 0 nor the path: by
    /// the paths' shaders, and painted on the CPU before they are ready.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 300 by 200 pixels with a red native view over all of it; the paths' shaders ready or not, as the case says.
    ///
    /// Steps:
    /// - Draw a popup with a white triangle whose right angle is at (70, 70) and whose sides are 20 long, and the same moved 40 to the right
    ///   by a transform. Read the window in both triangles and in the half of their boxes they leave.
    ///
    /// Expected:
    /// - White in the triangles, red beside them. The picture holds both and starts right of and below (0, 0).
    /// </remarks>
    /// <param name="isReady">Whether the shaders draw the paths.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Path_ShowsInThePictureOfItsPopup(bool isReady) =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(300, 200);
            using var view = new ColorView(red: true);
            TimeSpan wait = shown.Renderer.PathShaders.Wait;
            shown.Renderer.PathShaders.Wait = isReady ? TimeSpan.Zero : Timeout.InfiniteTimeSpan;
            try
            {
                PathGeometry triangle = new PathBuilder().MoveTo(70, 70).LineTo(90, 70).LineTo(70, 90).Close().Build();
                DisplayList popup = Popup(list =>
                {
                    list.FillPath(triangle, Color.FromRgb(White));
                    list.PushTransform(System.Numerics.Matrix3x2.CreateTranslation(40, 0));
                    list.FillPath(triangle, Color.FromRgb(White));
                    list.Pop();
                });
                Show(shown, Window(300, 200, list => list.NativeView(view, 0, 0, 300, 200)), popup);

                Assert.True(shown.WaitFor((75, 75, White), (87, 87, Red), (115, 75, White), (127, 87, Red)));
                System.Numerics.Vector4 region = Assert.Single(shown.Renderer.PictureRegions);
                Assert.True(region.X is > 0 and <= 70 && region.Y is > 0 and <= 70, $"{region}");
                Assert.True(region.X + region.Z >= 130 && region.Y + region.W >= 90, $"{region}");
            }
            finally
            {
                shown.Renderer.PathShaders.Wait = wait;
            }
        });

    /// <summary>
    /// The shadow of a path in a popup over a native view is drawn where its offset puts it, which is outside the path, and the popup's
    /// picture reaches it: by the paths' shaders, and painted on the CPU before they are ready.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window of 300 by 200 pixels with a red native view over all of it; the paths' shaders ready or not, as the case says.
    ///
    /// Steps:
    /// - Draw a popup with nothing but the white shadow, without blur and moved by (40, 0), of a triangle whose right angle is at (70, 70)
    ///   and whose sides are 20 long. Read the window in the triangle, in the shadow, and in the half of the shadow's box it leaves.
    ///
    /// Expected:
    /// - White in the shadow, red in the other two. The picture holds the shadow and starts right of and below (0, 0).
    /// </remarks>
    /// <param name="isReady">Whether the shaders draw the paths.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PathShadow_ShowsInThePictureOfItsPopup(bool isReady) =>
        ui.Invoke(() =>
        {
            using var shown = new ShownWindow(300, 200);
            using var view = new ColorView(red: true);
            TimeSpan wait = shown.Renderer.PathShaders.Wait;
            shown.Renderer.PathShaders.Wait = isReady ? TimeSpan.Zero : Timeout.InfiniteTimeSpan;
            try
            {
                PathGeometry triangle = new PathBuilder().MoveTo(70, 70).LineTo(90, 70).LineTo(70, 90).Close().Build();
                var shadow = new PathShadow(Color.FromRgb(White), new System.Numerics.Vector2(40, 0), 0);
                DisplayList popup = Popup(list => list.DrawShadow(triangle, shadow));
                Show(shown, Window(300, 200, list => list.NativeView(view, 0, 0, 300, 200)), popup);

                Assert.True(shown.WaitFor((115, 75, White), (75, 75, Red), (127, 87, Red)));
                System.Numerics.Vector4 region = Assert.Single(shown.Renderer.PictureRegions);
                Assert.True(region.X is > 0 and <= 110 && region.Y is > 0 and <= 70, $"{region}");
                Assert.True(region.X + region.Z >= 130 && region.Y + region.W >= 90, $"{region}");
            }
            finally
            {
                shown.Renderer.PathShaders.Wait = wait;
            }
        });

    /// <summary>
    /// When no picture can be made over a native view, the popups are drawn into the window's, under the view, and the failure is
    /// reported once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An opaque window with a red native view at (20, 20, 40, 40) and a popup that fills (30, 30, 100, 10) white, drawn once with its
    ///   picture when the case says so; then the renderer gets no picture.
    ///
    /// Steps:
    /// - Draw the same popup moved to (30, 45), two times.
    ///
    /// Expected:
    /// - White beside the view and red in it; no picture; one report.
    /// </remarks>
    /// <param name="shownBefore">Whether the popup had a picture before.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PictureThatCannotBeMade_LeavesThePopupsUnderTheView(bool shownBefore) =>
        ui.Invoke(() =>
        {
            Action<ErrorReport> previous = ErrorReporting.Handler;
            int reports = 0;
            ErrorReporting.Handler = _ => reports++;
            try
            {
                using var shown = new ShownWindow(200, 100);
                using var view = new ColorView(red: true);
                DisplayList window = Window(200, 100, list => list.NativeView(view, 20, 20, 40, 40));
                if (shownBefore)
                {
                    Show(shown, window, Popup(list => list.FillRect(30, 30, 100, 10, Color.FromRgb(White))));
                    Assert.True(shown.WaitFor((35, 35, White)));
                }

                WindowComposition.RefusePictures = true;
                DisplayList popup = Popup(list => list.FillRect(30, 45, 100, 10, Color.FromRgb(White)));
                Show(shown, window, popup);
                Show(shown, window, popup);
                bool drawn = shown.WaitFor((35, 50, Red), (100, 50, White), (100, 35, Green));

                Assert.True(drawn);
                Assert.Equal((0, 1), (shown.Renderer.PictureCount, reports));
            }
            finally
            {
                WindowComposition.RefusePictures = false;
                ErrorReporting.Handler = previous;
            }
        });

    // A window's list: its green picture, and what the test draws over it.
    private static DisplayList Window(int width, int height, Action<DisplayList> draw)
    {
        var list = new DisplayList();
        list.FillRect(0, 0, width, height, Picture);
        draw(list);
        return list;
    }

    private static DisplayList Popup(Action<DisplayList> draw)
    {
        var list = new DisplayList();
        list.GatherInk();
        draw(list);
        return list;
    }

    private static void Show(ShownWindow shown, params ReadOnlySpan<DisplayList> lists)
    {
        shown.Renderer.Draw(lists, Clear);
        shown.Renderer.Present();
    }
}
