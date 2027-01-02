using System.Numerics;
using XylemUI.Testing;
using XylemUI.Text;
using static XylemUI.Tests.FrameDoubles;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The zoom of a scroll container (row I2, design §7, "Gestures", the box's zoom): the factor in its scroll state, the range of the
// zoomed content, the content smaller than the viewport in its middle, the draw and the hit test of the scaled content, a pinch
// that zooms about the touches' center, the wheel with Ctrl about the pointer, and the keys' table of factors. The window is
// 200 x 100 at a scale of 1, so that physical and logical pixels are the same; the container fills it, and its content is
// 400 x 400 with a 20 x 20 item at (100, 40).
[Collection(UiThreadGroup.Name)]
public sealed class ScrollZoomTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);

    /// <summary>
    /// <see cref="ScrollState.ZoomTo"/> with no center keeps the middle of the viewport: the content is drawn twice as large, the
    /// range is the zoomed content's less the viewport, and a click hits the item where it is drawn.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The container zooms from 0.5 to 4.
    ///
    /// Steps:
    /// - Zoom to 2; draw. Click at (105, 25), just above where the item is drawn, then at (110, 40).
    ///
    /// Expected:
    /// - The factor 2, the position (100, 50), and the range (600, 700). The item's box in the window is (100, 30, 40, 40); one
    ///   click, the second.
    /// </remarks>
    [Fact]
    public void ZoomTo_DrawsTheContentScaled_AndHitsWhereItIsDrawn() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(zooms: true);
            int clicks = 0;
            scene.Tree.AddPointerHandler(scene.Item, PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) => clicks++);

            scene.State.ZoomTo(2);
            scene.Draw();
            scene.Click(105, 25);
            int above = clicks;
            scene.Click(110, 40);

            Assert.Equal(
                "2 100 50 600 700",
                $"{scene.State.ZoomValue} {scene.State.OffsetValue.X} {scene.State.OffsetValue.Y} {scene.State.MaxOffsetValue.X} {scene.State.MaxOffsetValue.Y}"
            );
            Assert.Equal(new Rect(100, 30, 40, 40), scene.Tree.WindowBoxOf(scene.Item));
            Assert.Equal("0 1", $"{above} {clicks}");
        });

    /// <summary>
    /// Content zoomed out to less than the viewport on an axis stays in the middle of that axis (decision 18), with no range there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The container zooms from 0.25 to 4.
    ///
    /// Steps:
    /// - Zoom to 0.25; draw.
    ///
    /// Expected:
    /// - The content is 100 x 100: 50 from the left in the 200 wide viewport, and at the top of the 100 high one. The range is
    ///   (0, 0), and the item's box is (75, 10, 5, 5).
    /// </remarks>
    [Fact]
    public void ZoomedOutContent_StaysInTheMiddle() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(zooms: true, minimum: 0.25f);

            scene.State.ZoomTo(0.25f);
            scene.Draw();

            Assert.Equal(Vector2.Zero, scene.State.MaxOffsetValue);
            Assert.Equal(new Rect(75, 10, 5, 5), scene.Tree.WindowBoxOf(scene.Item));
        });

    /// <summary>
    /// A pinch on the container zooms it by the pinch's scale, the point of the content under the touches' center at the start
    /// staying under the center as it moves (decision 12).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The container zooms from 0.5 to 4.
    ///
    /// Steps:
    /// - Touches 1 and 2 press at (50, 50) and (150, 50). Touch 2 moves to (170, 50), which starts the pinch at 1.2 about (110, 50).
    /// - Touch 1 moves to (30, 50): the scale 1.4, the center (100, 50).
    ///
    /// Expected:
    /// - After the start, the factor 1.2 and the position (22, 10): the content's (110, 50) at (110, 50). After the move, 1.4 and
    ///   (54, 20): the content's (110, 50) at (100, 50).
    /// </remarks>
    [Fact]
    public void Pinch_ZoomsAboutTheCenter_AndTheContentFollowsIt() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(zooms: true);
            scene.Draw();

            scene.Touch(PointerInputKind.Down, 1, 50, 50);
            scene.Touch(PointerInputKind.Down, 2, 150, 50);
            scene.Touch(PointerInputKind.Move, 2, 170, 50);
            string start = scene.Zoom();
            scene.Touch(PointerInputKind.Move, 1, 30, 50);

            Assert.Equal("1.2 22 10, 1.4 54 20", $"{start}, {scene.Zoom()}");
        });

    /// <summary>
    /// A touchpad's pinch zooms the box under the pan about the cursor moved by the pan, as a touches' pinch does, and the box gets
    /// a pinch's events with the touchpad's scale and no turn, between the pan's start and end (decisions 4 and 12; design §7,
    /// "Gestures", "Touchpad pinch").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The container zooms from 0.5 to 4; its pan and pinch events are logged.
    ///
    /// Steps:
    /// - A pan starts at (110, 50) and moves by (0, −5), under the slop. The pinch starts there at 1.2 at 10 ms, moves to (100, 50)
    ///   at 1.4 at 20 ms, and ends there 200 ms later; the pan ends.
    ///
    /// Expected:
    /// - After the start, the factor 1.2 and the position (22, 10); after the move, 1.4 and (54, 20), as the touches' pinch of
    ///   <see cref="Pinch_ZoomsAboutTheCenter_AndTheContentFollowsIt"/>; the factor does not flow after the late end.
    /// - The log: the pan's start and update, the pinch's start at 1.2, update at 1.4, and end at 1.4, each turned 0, and the pan's
    ///   end; all of the touchpad.
    /// </remarks>
    [Fact]
    public void TouchpadPinch_ZoomsAboutTheCursorMovedByThePan_WithAPinchsEvents() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(zooms: true);
            List<string> log = scene.LogGestures();
            scene.Draw();

            scene.Touchpad(PointerInputKind.PanStart, 110, 50, default);
            scene.Touchpad(PointerInputKind.PanUpdate, 110, 50, new Vector2(0, -5), 5);
            scene.Touchpad(PointerInputKind.PinchStart, 110, 50, new Vector2(1.2f, 0), 10);
            string start = scene.Zoom();
            scene.Touchpad(PointerInputKind.PinchUpdate, 100, 50, new Vector2(1.4f, 0), 20);
            scene.Touchpad(PointerInputKind.PinchEnd, 100, 50, new Vector2(1.4f, 0), 220);
            scene.Touchpad(PointerInputKind.PanEnd, 110, 50, default, 220);
            scene.RunFrames();

            Assert.Equal("1.2 22 10, 1.4 54 20", $"{start}, {scene.Zoom()}");
            Assert.Equal(
                [
                    "panstart 1 0 Touchpad",
                    "panupdate 1 0 Touchpad",
                    "pinchstart 1.2 0 Touchpad",
                    "pinchupdate 1.4 0 Touchpad",
                    "pinchend 1.4 0 Touchpad",
                    "panend 1 0 Touchpad",
                ],
                log
            );
        });

    /// <summary>
    /// The first threshold passed decides a touchpad's pinch as a touches' (decisions 1 and 12): a pan the box that zooms took
    /// gives way to the pinch with no fling; a pan a box that does not zoom took goes on scrolling it with the pinch's moves, and
    /// no pinch event comes; a pan nothing took gives a pinch's events on a box that does not zoom, and its factor stays 1.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A container that zooms from 0.5 to 4, and two scenes whose containers do not zoom; their events are logged.
    ///
    /// Steps:
    /// - On the first: a pan at (110, 50) by (0, −20) every 8 ms to 32 ms, fast enough to fling, which takes it at the first; the
    ///   pinch starts at 1.2 at 36 ms and ends at 40 ms, and the pan ends; frames run.
    /// - On the second: the same pan; the pinch starts at 1.2, moves to (110, 45) at 1.4, and ends; the pan ends at 300 ms.
    /// - On the third: a pan by (0, −5); the pinch starts at 1.2 and ends; the pan ends.
    ///
    /// Expected:
    /// - The first: the factor 1.2 and the position (22, 82) after the pinch's start (the content's (110, 110) under (110, 50)),
    ///   the same after the frames: the pan's end flings nothing, since the pinch ended its drag.
    /// - The second: the factor 1 and the position (0, 15); its log has three pan updates and no pinch event.
    /// - The third: the factor 1; its log has the pinch's start and end.
    /// </remarks>
    [Fact]
    public void TouchpadPinch_TheFirstThresholdDecides() =>
        ui.Invoke(() =>
        {
            var zooms = new Scene(zooms: true);
            zooms.Draw();
            zooms.Touchpad(PointerInputKind.PanStart, 110, 50, default);
            for (int ms = 8; ms <= 32; ms += 8)
            {
                zooms.Touchpad(PointerInputKind.PanUpdate, 110, 50, new Vector2(0, -20), ms);
            }

            zooms.Touchpad(PointerInputKind.PinchStart, 110, 50, new Vector2(1.2f, 0), 36);
            string pinched = zooms.Zoom();
            zooms.Touchpad(PointerInputKind.PinchEnd, 110, 50, new Vector2(1.2f, 0), 40);
            zooms.Touchpad(PointerInputKind.PanEnd, 110, 50, default, 40);
            zooms.RunFrames();

            var scrolls = new Scene(zooms: false);
            List<string> scrolled = scrolls.LogGestures();
            scrolls.Draw();
            Taken(scrolls);
            scrolls.Touchpad(PointerInputKind.PinchStart, 110, 50, new Vector2(1.2f, 0), 40);
            scrolls.Touchpad(PointerInputKind.PinchUpdate, 110, 45, new Vector2(1.4f, 0), 48);
            scrolls.Touchpad(PointerInputKind.PinchEnd, 110, 45, new Vector2(1.4f, 0), 300);
            scrolls.Touchpad(PointerInputKind.PanEnd, 110, 50, default, 300);

            var free = new Scene(zooms: false);
            List<string> freed = free.LogGestures();
            free.Draw();
            free.Touchpad(PointerInputKind.PanStart, 110, 50, default);
            free.Touchpad(PointerInputKind.PanUpdate, 110, 50, new Vector2(0, -5), 16);
            free.Touchpad(PointerInputKind.PinchStart, 110, 50, new Vector2(1.2f, 0), 32);
            free.Touchpad(PointerInputKind.PinchEnd, 110, 50, new Vector2(1.2f, 0), 40);
            free.Touchpad(PointerInputKind.PanEnd, 110, 50, default, 40);

            Assert.Equal(("1.2 22 82", "1.2 22 82"), (pinched, zooms.Zoom()));
            Assert.Equal("1 0 15", scrolls.Zoom());
            Assert.Equal(3, scrolled.Count(static e => e.StartsWith("panupdate", StringComparison.Ordinal)));
            Assert.DoesNotContain(scrolled, static e => e.StartsWith("pinch", StringComparison.Ordinal));
            Assert.Equal(1, free.State.ZoomValue);
            Assert.Equal(
                ["pinchstart 1.2 0 Touchpad", "pinchend 1.2 0 Touchpad"],
                freed.Where(static e => e.StartsWith("pinch", StringComparison.Ordinal))
            );

            static void Taken(Scene scene)
            {
                scene.Touchpad(PointerInputKind.PanStart, 110, 50, default);
                scene.Touchpad(PointerInputKind.PanUpdate, 110, 50, new Vector2(0, -30), 16);
                scene.Touchpad(PointerInputKind.PanUpdate, 110, 50, new Vector2(0, -10), 32);
            }
        });

    /// <summary>
    /// A touchpad's pan that starts inside the box whose factor flows stops the flow, as a touch's press does (Flutter's
    /// <c>_onScaleStart</c>, <c>interactive_viewer.dart</c> line 712).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The container zooms from 0.5 to 4.
    ///
    /// Steps:
    /// - The touches' pinch of <see cref="PinchReleasedAtSpeed_LetsTheFactorFlowOn"/> ends at speed; one frame runs; a touchpad's
    ///   pan starts at (110, 50); frames run.
    ///
    /// Expected:
    /// - The factor after the frames is the one after the first frame.
    /// </remarks>
    [Fact]
    public void TouchpadPan_StopsTheFactorsFlow() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(zooms: true);
            scene.Draw();
            scene.Pinch();
            scene.Touch(PointerInputKind.Up, 2, 190, 50, 30);
            scene.Time.Advance(TimeSpan.FromMilliseconds(16));
            scene.Scheduler.Run();
            float flowing = scene.State.ZoomValue;
            scene.Touchpad(PointerInputKind.PanStart, 110, 50, default, 50);
            scene.RunFrames();

            Assert.Equal(flowing, scene.State.ZoomValue);
        });

    /// <summary>
    /// The wheel with Ctrl over the container zooms it by e^(-Δy / 200) about the pointer, and scrolls nothing (decision 6); the
    /// wheel without Ctrl scrolls; a container that does not zoom scrolls with Ctrl too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A container that zooms from 0.5 to 4, and another scene whose container does not zoom.
    ///
    /// Steps:
    /// - Over the first, a wheel of -200 ln 2 with Ctrl at (40, 20); then a wheel of 30 without Ctrl.
    /// - Over the second, a wheel of 30 with Ctrl.
    ///
    /// Expected:
    /// - The first: the factor 2 and the position (40, 20) after the first wheel, then (40, 50). The second: the factor 1 and the
    ///   position (0, 30).
    /// </remarks>
    [Fact]
    public void CtrlWheel_ZoomsAboutThePointer_OnlyABoxThatZooms() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(zooms: true);
            scene.Draw();
            var plain = new Scene(zooms: false);
            plain.Draw();

            scene.Wheel(40, 20, -200 * MathF.Log(2), KeyModifiers.Control);
            string zoomed = scene.Zoom();
            scene.Wheel(40, 20, 30, KeyModifiers.None);
            plain.Wheel(40, 20, 30, KeyModifiers.Control);

            Assert.Equal("2 40 20, 2 40 50, 1 0 30", $"{zoomed}, {scene.Zoom()}, {plain.Zoom()}");
        });

    /// <summary>
    /// The keys' steps go through Chromium's table about the middle of the viewport: in from 1 to 1.1 and 1.25, in from a factor
    /// between two steps to the one above (decision 22), out to the one below; past the table's last step in the range, to the end of
    /// the range; reset to 1.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The container zooms from 0.5 to 1.2.
    ///
    /// Steps:
    /// - Zoom in twice. Zoom to 0.6; out; in. Reset; out three times.
    ///
    /// Expected:
    /// - "1.1 1.2 | 0.5 0.67 | 1 0.9 0.8 0.75".
    /// </remarks>
    [Fact]
    public void Keys_StepThroughTheTable_AndStopAtTheRange() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(zooms: true, maximum: 1.2f);
            scene.Draw();
            var log = new List<string>();
            void Step(int direction)
            {
                _ = scene.Input.ZoomFrom(scene.Item, direction);
                log.Add($"{scene.State.ZoomValue:0.##}");
            }

            Step(1);
            Step(1);
            log.Add("|");
            scene.State.ZoomTo(0.6f);
            Step(-1);
            Step(1);
            log.Add("|");
            Step(0);
            Step(-1);
            Step(-1);
            Step(-1);

            Assert.Equal("1.1 1.2 | 0.5 0.67 | 1 0.9 0.8 0.75", string.Join(" ", log));
        });

    /// <summary>
    /// A container that does not zoom keeps the factor 1 when the app zooms it; the factors are checked.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A container that does not zoom, and its element.
    ///
    /// Steps:
    /// - Zoom to 2. Zoom to 0; give the element the factors 0 to 1, 2 to 1, and 1 to infinity.
    ///
    /// Expected:
    /// - The factor 1; each of the four throws <see cref="ArgumentOutOfRangeException"/>.
    /// </remarks>
    [Fact]
    public void BoxThatDoesNotZoom_KeepsTheFactor1_AndTheFactorsAreChecked() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(zooms: false);
            scene.Draw();
            var box = new Element(scene.Tree, scene.Container);

            scene.State.ZoomTo(2);

            Assert.Equal(1f, scene.State.ZoomValue);
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => scene.State.ZoomTo(0));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => box.Zoom(0, 1));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => box.Zoom(2, 1));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => box.Zoom(1, float.PositiveInfinity));
        });

    /// <summary>
    /// After a pinch released at speed, the factor flows on with Flutter's friction through Curves.decelerate about the last center
    /// (decision 14), frame by frame, and ends at its time; a pinch released slower than 0.1 a second leaves the factor.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The container zooms from 0.5 to 4.
    ///
    /// Steps:
    /// - Touches 1 and 2 press at (50, 50) and (150, 50). Touch 2 moves to (170, 50) at 10 ms, touch 1 to (30, 50) at 20 ms, touch
    ///   2 to (190, 50) at 30 ms: the scale 1.2, 1.4, 1.6, 20 a second. Touch 2 lifts at 30 ms. Frames of 16 ms run while one is
    ///   asked for.
    /// - A second scene: the same pinch, then 200 ms later touch 2 lifts.
    ///
    /// Expected:
    /// - From 1.6 to 1.6 + 2 (0.0027^T - 1) / ln 0.0027, T = ln(0.1 / 20) / ln(1.35e-7), about 1.8915: at each frame, the start
    ///   plus the distance times 1 - (1 - t / T)^2; the frames end at T. The content's point under (110, 50) stays there.
    /// - The second keeps 1.6 over the frames that run after it.
    /// </remarks>
    [Fact]
    public void PinchReleasedAtSpeed_LetsTheFactorFlowOn() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(zooms: true);
            scene.Draw();
            scene.Pinch();
            Vector2 point = scene.State.ContentPointAt(new Vector2(110, 50));
            scene.Touch(PointerInputKind.Up, 2, 190, 50, 30);

            double seconds = Math.Log(0.1 / 20) / Math.Log(1.35e-7);
            double end = 1.6 + (2 * (Math.Pow(0.0027, seconds) - 1) / Math.Log(0.0027));
            TimeSpan first = scene.Time.Elapsed + TimeSpan.FromMilliseconds(16);
            int frames = 0;
            while (scene.Scheduler.Pending)
            {
                scene.Time.Advance(TimeSpan.FromMilliseconds(16));
                scene.Scheduler.Run();
                double t = Math.Min(1, (scene.Time.Elapsed - first).TotalSeconds / seconds);
                Assert.Equal(1.6 + ((end - 1.6) * (1 - ((1 - t) * (1 - t)))), scene.State.ZoomValue, 3);
                frames++;
                Assert.InRange(frames, 1, 100);
            }

            var slow = new Scene(zooms: true);
            slow.Draw();
            slow.Pinch();
            slow.Touch(PointerInputKind.Up, 2, 190, 50, 230);
            for (int i = 0; i < 20 && slow.Scheduler.Pending; i++)
            {
                slow.Time.Advance(TimeSpan.FromMilliseconds(16));
                slow.Scheduler.Run();
            }

            Assert.Equal(end, scene.State.ZoomValue, 3);
            Assert.True((scene.Time.Elapsed - first).TotalSeconds >= seconds);
            Assert.Equal(point.X, scene.State.ContentPointAt(new Vector2(110, 50)).X, 2);
            Assert.Equal(1.6f, slow.State.ZoomValue, 3);
        });

    /// <summary>
    /// A virtualized list refuses a box that zooms, and a box with a virtualized list refuses to zoom: the list makes its rows for
    /// the viewport at a factor of 1.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with a current scope.
    ///
    /// Steps:
    /// - Make a box that scrolls, zoom it from 0.5 to 4, and fill it with a virtualized list. Fill a second box with a list, and zoom
    ///   it.
    ///
    /// Expected:
    /// - Each throws <see cref="NotSupportedException"/>.
    /// </remarks>
    [Fact]
    public void VirtualList_AndZoom_RefuseEachOther() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([0, 1, 2]);
            Exception? listOnZoom = null;
            Exception? zoomOnList = null;
            UiWindow.Current = tree.MainWindow;
            try
            {
                ScopeHandle scope = Scope.Create(() =>
                {
                    Element zoomed = Elements.Box().Width(200).Height(100).Overflow(Overflow.Visible, Overflow.Scroll).Zoom(0.5f, 4);
                    listOnZoom = Record.Exception(() => zoomed.VirtualFor(items, static i => i, _ => Elements.Box().Height(20)));
                    Element list = Elements
                        .Box()
                        .Width(200)
                        .Height(100)
                        .Overflow(Overflow.Visible, Overflow.Scroll)
                        .VirtualFor(items, static i => i, _ => Elements.Box().Height(20));
                    zoomOnList = Record.Exception(() => list.Zoom(0.5f, 4));
                });
                Scope.Dispose(scope);
            }
            finally
            {
                UiWindow.Current = null;
            }

            _ = Assert.IsType<NotSupportedException>(listOnZoom);
            _ = Assert.IsType<NotSupportedException>(zoomOnList);
        });

    /// <summary>
    /// A box that scrolls only vertically moves horizontally too while its zoomed content overflows it across: the wheel across, a
    /// touch's drag, and the keys move it, and not at a factor of 1 (owner's answer on PR #1917).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The container scrolls only vertically, and zooms from 0.5 to 4; its content is 200 x 400, as wide as it.
    ///
    /// Steps:
    /// - Zoom to 2 about the start. A wheel of 30 across. A touch presses at (100, 50), moves to (80, 50) and (60, 50), and lifts.
    ///   A step of a line right from the item. Zoom back to 1 about the start; a wheel of 30 across.
    ///
    /// Expected:
    /// - The range across 200. The position across 30 after the wheel, more after the drag, more again after the key; the position
    ///   down 0 all along. At 1, the position across 0, and the wheel leaves it there.
    /// </remarks>
    [Fact]
    public void ZoomedContent_MovesAcross_InABoxThatScrollsOnlyDown() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(zooms: true, vertical: true);
            scene.Draw();
            scene.State.ZoomTo(2, Vector2.Zero);
            float range = scene.State.MaxOffsetValue.X;

            scene.Wheel(50, 50, new Vector2(30, 0));
            float wheeled = scene.State.OffsetValue.X;
            scene.Touch(PointerInputKind.Down, 1, 100, 50);
            scene.Touch(PointerInputKind.Move, 1, 80, 50, 10);
            scene.Touch(PointerInputKind.Move, 1, 60, 50, 20);
            scene.Touch(PointerInputKind.Up, 1, 60, 50, 500);
            float dragged = scene.State.OffsetValue.X;
            _ = scene.Input.ScrollFrom(scene.Item, ScrollStep.LineRight);
            float keyed = scene.State.OffsetValue.X;
            float down = scene.State.OffsetValue.Y;
            scene.State.ZoomTo(1, Vector2.Zero);
            scene.Wheel(50, 50, new Vector2(30, 0));

            Assert.Equal((200f, 30f, 0f), (range, wheeled, down));
            Assert.True(dragged > wheeled, $"The drag left the position across at {dragged}.");
            Assert.True(keyed > dragged, $"The key left the position across at {keyed}.");
            Assert.Equal(0f, scene.State.OffsetValue.X);
        });

    private sealed class Scene
    {
        public Scene(bool zooms, float minimum = 0.5f, float maximum = 4, bool vertical = false)
        {
            Tree = new UiTree();
            Root = Tree.CreateNode(new LayoutStyle());
            Container = Box(
                Tree,
                Root,
                new LayoutStyle
                {
                    Width = Length.Px(200),
                    Height = Length.Px(100),
                    OverflowX = vertical ? Overflow.Visible : Overflow.Scroll,
                    OverflowY = Overflow.Scroll,
                }
            );
            NodeHandle content = Box(
                Tree,
                Container,
                new LayoutStyle
                {
                    Width = Length.Px(vertical ? 200 : 400),
                    Height = Length.Px(400),
                    MinWidth = Length.Px(vertical ? 200 : 400),
                }
            );
            Item = Box(
                Tree,
                content,
                new LayoutStyle
                {
                    Position = Position.Absolute,
                    Inset = new EdgeInsets<LengthPercentageAuto>(
                        LengthPercentageAuto.Px(100),
                        LengthPercentageAuto.Px(40),
                        LengthPercentageAuto.Auto,
                        LengthPercentageAuto.Auto
                    ),
                    Width = Length.Px(20),
                    Height = Length.Px(20),
                }
            );
            State = Tree.ScrollStateFor(Container);
            if (zooms)
            {
                Tree.SetZoom(Container, minimum, maximum);
            }

            Frames = new WindowFrames(Tree, Root, new CountingTarget(), new GlyphAtlas(new NoGlyphs()), Scheduler, Gray, time: Time);
            Input = new WindowInput(Tree, Frames, new NoPlatform());
        }

        public UiTree Tree { get; }

        public NodeHandle Root { get; }

        public NodeHandle Container { get; }

        public NodeHandle Item { get; }

        public ScrollState State { get; }

        public TestTime Time { get; } = new();

        public CountingScheduler Scheduler { get; } = new();

        public WindowFrames Frames { get; }

        public WindowInput Input { get; }

        public void Draw() => Frames.Resize(new Size(200, 100), 1);

        public string Zoom() => $"{State.ZoomValue:0.##} {State.OffsetValue.X:0.##} {State.OffsetValue.Y:0.##}";

        public void Click(int x, int y)
        {
            Input.Handle(
                new PointerInput(
                    PointerInputKind.Down,
                    x,
                    y,
                    PointerButton.Left,
                    PointerButtons.Left,
                    KeyModifiers.None,
                    1,
                    TimeSpan.Zero,
                    PointerType.Mouse,
                    default
                )
            );
            Input.Handle(
                new PointerInput(
                    PointerInputKind.Up,
                    x,
                    y,
                    PointerButton.Left,
                    PointerButtons.None,
                    KeyModifiers.None,
                    1,
                    TimeSpan.Zero,
                    PointerType.Mouse,
                    default
                )
            );
        }

        public void Wheel(int x, int y, float delta, KeyModifiers modifiers) =>
            Input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    modifiers,
                    0,
                    TimeSpan.Zero,
                    PointerType.Mouse,
                    new Vector2(0, delta)
                )
            );

        public void Wheel(int x, int y, Vector2 delta) =>
            Input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    TimeSpan.Zero,
                    PointerType.Mouse,
                    delta
                )
            );

        public void Touchpad(PointerInputKind kind, int x, int y, Vector2 delta, int milliseconds = 0) =>
            Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    TimeSpan.FromMilliseconds(milliseconds),
                    PointerType.Touchpad,
                    Delta: delta,
                    PointerId: 3
                )
            );

        // The container's pan and pinch events in the bubble, each with its kind, its scale, and its turn.
        public List<string> LogGestures()
        {
            var log = new List<string>();
            foreach (
                PointerEventKind kind in new[]
                {
                    PointerEventKind.PanStart,
                    PointerEventKind.PanUpdate,
                    PointerEventKind.PanEnd,
                    PointerEventKind.PinchStart,
                    PointerEventKind.PinchUpdate,
                    PointerEventKind.PinchEnd,
                }
            )
            {
                Tree.AddPointerHandler(Container, kind, EventPhase.Bubble, (in PointerEvent e) =>
                    log.Add($"{e.Kind.ToString().ToLowerInvariant()} {e.PinchScale:0.##} {e.PinchRotation:0.##} {e.PointerType}")
                );
            }

            return log;
        }

        public void RunFrames()
        {
            for (int i = 0; i < 20 && Scheduler.Pending; i++)
            {
                Time.Advance(TimeSpan.FromMilliseconds(16));
                Scheduler.Run();
            }
        }

        // Touches 1 and 2 press at (50, 50) and (150, 50); 2 moves to (170, 50) at 10 ms, 1 to (30, 50) at 20 ms, 2 to (190, 50) at
        // 30 ms: the scale 1.2, 1.4, and 1.6.
        public void Pinch()
        {
            Touch(PointerInputKind.Down, 1, 50, 50);
            Touch(PointerInputKind.Down, 2, 150, 50);
            Touch(PointerInputKind.Move, 2, 170, 50, 10);
            Touch(PointerInputKind.Move, 1, 30, 50, 20);
            Touch(PointerInputKind.Move, 2, 190, 50, 30);
        }

        public void Touch(PointerInputKind kind, int id, int x, int y, int milliseconds = 0) =>
            Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                    kind == PointerInputKind.Up ? PointerButtons.None : PointerButtons.Left,
                    KeyModifiers.None,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? 1 : 0,
                    TimeSpan.FromMilliseconds(milliseconds),
                    PointerType.Touch,
                    PointerId: id,
                    IsPrimary: id == 1,
                    Pressure: kind == PointerInputKind.Up ? 0 : 0.5f
                )
            );
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
