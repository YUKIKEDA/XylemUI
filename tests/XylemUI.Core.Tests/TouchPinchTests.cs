using XylemUI.Testing;
using XylemUI.Text;
using static XylemUI.Tests.FrameDoubles;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The pinch of two touches or more (row I2, design §7, "Gestures"): the first threshold passed decides between a pinch and a scroll;
// a pinch goes to the deepest node both touches pressed, whose presses get a cancel and no click, and its scale and its turn are
// counted from its start. The inputs are made as the Win32 window gives them: physical pixels, a number per touch.
[Collection(UiThreadGroup.Name)]
public sealed class TouchPinchTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);

    /// <summary>
    /// Two touches on two boxes whose spread grows by 5 % start a pinch on the boxes' parent: each box gets a cancel and no click,
    /// and the scale is the spread over the spread at the start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A parent at (0, 0, 200 x 100) holds box A at (10, 10, 50 x 50) and box B at (110, 10, 50 x 50). The parent logs its pinch
    ///   events with their scale and point; the boxes log their cancels and clicks.
    ///
    /// Steps:
    /// - Touch 1 presses A at (30, 30), touch 2 presses B at (130, 30): a spread of 50.
    /// - Touch 2 moves to (150, 30): a spread of 60, 18 % more, its center 10 from the start.
    /// - Touch 1 moves to (10, 30): a spread of 70. Lift touch 2, then touch 1.
    ///
    /// Expected:
    /// - "cancel A, cancel B, start 1.2 at 90 30, update 1.4 at 80 30, end 1.4 at 80 30", and no click.
    /// </remarks>
    [Fact]
    public void TwoTouchesThatSpread_PinchTheirCommonParent_AndCancelTheirPresses() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle parent = scene.Place(scene.Root, 0, 0, 200, 100);
            NodeHandle a = scene.Place(parent, 10, 10, 50, 50);
            NodeHandle b = scene.Place(parent, 110, 10, 50, 50);
            var log = new List<string>();
            scene.LogPinch(parent, log);
            foreach ((NodeHandle box, string name) in new[] { (a, "A"), (b, "B") })
            {
                scene.Tree.AddPointerHandler(box, PointerEventKind.Cancel, EventPhase.Bubble, (in PointerEvent e) => log.Add($"cancel {name}"));
                scene.Tree.AddPointerHandler(box, PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) => log.Add($"click {name}"));
            }

            scene.Draw();

            scene.Down(1, 30, 30);
            scene.Down(2, 130, 30);
            scene.Move(2, 150, 30);
            scene.Move(1, 10, 30);
            scene.Up(2, 150, 30);
            scene.Up(1, 10, 30);

            Assert.Equal("cancel A, cancel B, start 1.2 at 90 30, update 1.4 at 80 30, end 1.4 at 80 30", string.Join(", ", log));
        });

    /// <summary>
    /// A pinch starts only under a node that takes one: with no handler of a pinch's events and no box that zooms on the route, two
    /// touches that spread keep their presses; a handler on an ancestor, or an ancestor that zooms, starts the pinch and cancels
    /// both presses.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three scenes, each a parent at (0, 0, 200 x 100) inside a holder of the same size, with box A at (10, 10, 50 x 50) and box
    ///   B at (110, 10, 50 x 50) that log their cancels and ups. In the first nothing else; in the second the holder logs its pinch
    ///   events; in the third the parent zooms from 0.5 to 4.
    ///
    /// Steps:
    /// - In each: touch 1 presses A at (30, 30), touch 2 presses B at (130, 30), touch 2 moves to (150, 30), a spread 20 % larger;
    ///   lift touch 2, then touch 1.
    ///
    /// Expected:
    /// - The first: "up B, up A", with no cancel.
    /// - The second: "cancel A, cancel B, start 1.2, end 1.2, up A": the up of touch 1, left alone after the pinch, goes on to
    ///   the node it holds (decision 20).
    /// - The third: "cancel A, cancel B, up A", and the parent's factor is 1.2.
    /// </remarks>
    [Fact]
    public void PinchStarts_OnlyUnderANodeThatTakesIt() =>
        ui.Invoke(() =>
        {
            Assert.Equal("up B, up A", Run(handled: false, zooms: false, out _));
            Assert.Equal("cancel A, cancel B, start 1.2, end 1.2, up A", Run(handled: true, zooms: false, out _));
            Assert.Equal("cancel A, cancel B, up A", Run(handled: false, zooms: true, out float zoom));
            Assert.Equal(1.2f, zoom, 3);

            static string Run(bool handled, bool zooms, out float zoom)
            {
                var scene = new Scene();
                NodeHandle holder = scene.Place(scene.Root, 0, 0, 200, 100);
                NodeHandle parent = scene.Place(holder, 0, 0, 200, 100);
                NodeHandle a = scene.Place(parent, 10, 10, 50, 50);
                NodeHandle b = scene.Place(parent, 110, 10, 50, 50);
                var log = new List<string>();
                if (handled)
                {
                    scene.LogPinch(holder, log, withPoint: false);
                }

                if (zooms)
                {
                    scene.Tree.SetZoom(parent, 0.5f, 4);
                }

                foreach ((NodeHandle box, string name) in new[] { (a, "A"), (b, "B") })
                {
                    scene.Tree.AddPointerHandler(box, PointerEventKind.Cancel, EventPhase.Bubble, (in PointerEvent e) => log.Add($"cancel {name}"));
                    scene.Tree.AddPointerHandler(box, PointerEventKind.Up, EventPhase.Bubble, (in PointerEvent e) => log.Add($"up {name}"));
                }

                scene.Draw();
                scene.Down(1, 30, 30);
                scene.Down(2, 130, 30);
                scene.Move(2, 150, 30);
                scene.Up(2, 150, 30);
                scene.Up(1, 30, 30);
                zoom = zooms ? scene.Tree.ScrollStateFor(parent).ZoomValue : 1;
                return string.Join(", ", log);
            }
        });

    /// <summary>
    /// A pinch whose touches are down to one ends, and the touch left goes on as a scroll of the scroll container under it
    /// (design §7, "Gestures", decision 20).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll container at (0, 0, 200 x 100) with content 1,000 high; the container logs its pinch events.
    ///
    /// Steps:
    /// - Touches 1 and 2 press at (50, 80) and (150, 80); touch 2 moves to (170, 80), which starts a pinch; touch 1 moves to
    ///   (50, 40). Lift touch 2.
    /// - Touch 1 moves up to (50, 30), within the slop of 18 from where it was when the pinch ended; to (50, 10), past it; then to
    ///   (50, 0).
    ///
    /// Expected:
    /// - "start 1.2, update 1.265, end 1.265", and the container scrolled 10 down: the scroll starts where the touch passed the
    ///   slop counted from (50, 40), not from where it went down.
    /// </remarks>
    [Fact]
    public void PinchDownToOneTouch_Ends_AndTheTouchLeftScrolls() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle container = Box(
                scene.Tree,
                scene.Root,
                new LayoutStyle
                {
                    Width = Length.Px(200),
                    Height = Length.Px(100),
                    OverflowY = Overflow.Scroll,
                }
            );
            _ = Box(scene.Tree, container, new LayoutStyle { Width = Length.Px(200), Height = Length.Px(1_000) });
            ScrollState state = scene.Tree.ScrollStateFor(container);
            var log = new List<string>();
            scene.LogPinch(container, log, withPoint: false);
            scene.Draw();

            scene.Down(1, 50, 80);
            scene.Down(2, 150, 80);
            scene.Move(2, 170, 80);
            scene.Move(1, 50, 40);
            scene.Up(2, 170, 80);
            scene.Move(1, 50, 30);
            scene.Move(1, 50, 10);
            scene.Move(1, 50, 0);

            Assert.Equal("start 1.2, update 1.265, end 1.265", string.Join(", ", log));
            Assert.Equal(10f, state.OffsetValue.Y);
        });

    /// <summary>
    /// Two touches whose center moves past 18 logical pixels before their spread changes give no pinch, also when they spread
    /// after; their presses are not cancelled by a pinch.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box at (0, 0, 200 x 100) logs its pinch events and its cancels.
    ///
    /// Steps:
    /// - Touches 1 and 2 press at (40, 50) and (140, 50). Ten times, each moves 2 to the right, one after the other: the spread
    ///   stays within 2 % of 50, and the center moves 20.
    /// - Touch 2 moves to (190, 50), spreading them by 25. Lift both.
    ///
    /// Expected:
    /// - Nothing in the log.
    /// </remarks>
    [Fact]
    public void CenterThatMovesFirst_GivesNoPinch() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 0, 0, 200, 100);
            var log = new List<string>();
            scene.LogPinch(box, log);
            scene.Tree.AddPointerHandler(box, PointerEventKind.Cancel, EventPhase.Bubble, (in PointerEvent e) => log.Add("cancel"));
            scene.Draw();

            scene.Down(1, 40, 50);
            scene.Down(2, 140, 50);
            for (int step = 1; step <= 10; step++)
            {
                scene.Move(1, 40 + (2 * step), 50);
                scene.Move(2, 140 + (2 * step), 50);
            }

            scene.Move(2, 190, 50);
            scene.Up(2, 190, 50);
            scene.Up(1, 60, 50);

            Assert.Empty(log);
        });

    /// <summary>
    /// A pinch turns with the line from its first touch to its second, in degrees, clockwise positive on the screen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box at (0, 0, 200 x 100) logs its pinch events with their scale and turn.
    ///
    /// Steps:
    /// - Touches 1 and 2 press at (50, 50) and (150, 50). Touch 2 moves to (160, 50): the pinch starts, with no turn.
    /// - Touch 2 moves to (145, 105): the line from touch 1 turns down, clockwise, by atan(55 / 95), about 30.07 degrees.
    ///
    /// Expected:
    /// - "start 1.1 0", then "update 1.1 30.07": the spread is half of 109.77, over 50.
    /// </remarks>
    [Fact]
    public void PinchTurn_IsInDegrees_ClockwisePositive() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 0, 0, 200, 100);
            var log = new List<string>();
            scene.Tree.AddPointerHandler(box, PointerEventKind.PinchStart, EventPhase.Bubble, (in PointerEvent e) =>
                log.Add($"start {e.PinchScale:0.##} {e.PinchRotation:0.##}")
            );
            scene.Tree.AddPointerHandler(box, PointerEventKind.PinchUpdate, EventPhase.Bubble, (in PointerEvent e) =>
                log.Add($"update {e.PinchScale:0.##} {e.PinchRotation:0.##}")
            );
            scene.Draw();

            scene.Down(1, 50, 50);
            scene.Down(2, 150, 50);
            scene.Move(2, 160, 50);
            scene.Move(2, 145, 105);

            Assert.Equal("start 1.1 0, update 1.1 30.07", string.Join(", ", log));
        });

    /// <summary>
    /// A touch that comes or goes during a pinch starts its spread again from where the touches are: the scale so far is kept, and
    /// no start or end is sent again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box at (0, 0, 200 x 100) logs its pinch events with their scale.
    ///
    /// Steps:
    /// - Touches 1 and 2 press at (50, 50) and (150, 50); touch 2 moves to (160, 50): the pinch starts at a scale of 1.1.
    /// - Touch 3 presses at (105, 90), and moves to (105, 98).
    /// - Touch 3 lifts at (105, 98); touch 2 moves to (171, 50); touch 2 lifts.
    ///
    /// Expected:
    /// - The start at 1.1; touch 3's move counts from the spread of the three touches at its press, times 1.1; after touch 3 lifts,
    ///   touch 2's move counts from the spread of the two touches then, times the scale kept; one end, at the last scale.
    /// </remarks>
    [Fact]
    public void TouchThatComesOrGoes_KeepsTheScale_AndSendsNoNewStart() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 0, 0, 200, 100);
            var log = new List<string>();
            scene.LogPinch(box, log, withPoint: false);
            scene.Draw();

            scene.Down(1, 50, 50);
            scene.Down(2, 150, 50);
            scene.Move(2, 160, 50);
            scene.Down(3, 105, 90);
            scene.Move(3, 105, 98);
            scene.Up(3, 105, 98);
            scene.Move(2, 171, 50);
            scene.Up(2, 171, 50);

            // Three touches at (50, 50), (160, 50), and (105, 90): the center (105, 63.33), the spread 49.82; touch 3 at 98 makes it
            // (105, 66), 53.67, and the scale 1.1 × 53.67 / 49.82. Touches 1 and 2 at (50, 50) and (160, 50) then spread 55; touch 2 at
            // 171 makes it 60.5, the scale 1.185 × 1.1.
            float three = Spread((50, 50), (160, 50), (105, 90));
            float threeMoved = Spread((50, 50), (160, 50), (105, 98));
            float kept = 1.1f * threeMoved / three;
            float last = kept * 60.5f / 55;
            Assert.Equal($"start 1.1, update {kept:0.###}, update {last:0.###}, end {last:0.###}", string.Join(", ", log));
        });

    /// <summary>
    /// A long press waiting when a second touch presses still comes at 500 ms; a pinch that starts before ends it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box at (0, 0, 200 x 100) logs its long presses and its pinch starts.
    ///
    /// Steps:
    /// - Touches 1 and 2 press at (50, 50) and (150, 50), and hold still for 500 ms; lift both.
    /// - Touches 1 and 2 press again; after 100 ms touch 2 moves to (160, 50); hold for 500 ms more; lift both.
    ///
    /// Expected:
    /// - "long" for the first two touches; "pinch" and no long press for the second two.
    /// </remarks>
    [Fact]
    public void SecondTouch_LeavesTheLongPress_UntilAPinchStarts() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 0, 0, 200, 100);
            var log = new List<string>();
            scene.Tree.AddPointerHandler(box, PointerEventKind.LongPress, EventPhase.Bubble, (in PointerEvent e) => log.Add("long"));
            scene.Tree.AddPointerHandler(box, PointerEventKind.PinchStart, EventPhase.Bubble, (in PointerEvent e) => log.Add("pinch"));
            scene.Draw();

            scene.Down(1, 50, 50);
            scene.Down(2, 150, 50);
            scene.Time.Advance(TimeSpan.FromMilliseconds(500));
            scene.Up(2, 150, 50);
            scene.Up(1, 50, 50);
            string still = string.Join(", ", log);
            log.Clear();

            scene.Down(1, 50, 50);
            scene.Down(2, 150, 50);
            scene.Time.Advance(TimeSpan.FromMilliseconds(100));
            scene.Move(2, 160, 50);
            scene.Time.Advance(TimeSpan.FromMilliseconds(500));
            scene.Up(2, 160, 50);
            scene.Up(1, 50, 50);

            Assert.Equal(("long", "pinch"), (still, string.Join(", ", log)));
        });

    private static float Spread(params (float X, float Y)[] points)
    {
        float cx = points.Average(p => p.X);
        float cy = points.Average(p => p.Y);
        return points.Average(p => MathF.Sqrt(((p.X - cx) * (p.X - cx)) + ((p.Y - cy) * (p.Y - cy))));
    }

    // A window of 200 x 100 logical pixels at a scale of 1, with a clock the test advances; each touch has its number.
    private sealed class Scene
    {
        public Scene()
        {
            Tree = new UiTree();
            Root = Tree.CreateNode(new LayoutStyle());
            Frames = new WindowFrames(Tree, Root, new CountingTarget(), new GlyphAtlas(new NoGlyphs()), new CountingScheduler(), Gray, time: Time);
            Input = new WindowInput(Tree, Frames, new NoPlatform());
        }

        public UiTree Tree { get; }

        public NodeHandle Root { get; }

        public TestTime Time { get; } = new();

        public WindowFrames Frames { get; }

        public WindowInput Input { get; }

        public NodeHandle Place(NodeHandle parent, float x, float y, float width, float height) =>
            Box(
                Tree,
                parent,
                new LayoutStyle
                {
                    Position = Position.Absolute,
                    Inset = new EdgeInsets<LengthPercentageAuto>(
                        LengthPercentageAuto.Px(x),
                        LengthPercentageAuto.Px(y),
                        LengthPercentageAuto.Auto,
                        LengthPercentageAuto.Auto
                    ),
                    Width = Length.Px(width),
                    Height = Length.Px(height),
                }
            );

        public void LogPinch(NodeHandle node, List<string> log, bool withPoint = true)
        {
            foreach (
                (PointerEventKind kind, string name) in new[]
                {
                    (PointerEventKind.PinchStart, "start"),
                    (PointerEventKind.PinchUpdate, "update"),
                    (PointerEventKind.PinchEnd, "end"),
                }
            )
            {
                Tree.AddPointerHandler(node, kind, EventPhase.Bubble, (in PointerEvent e) =>
                    log.Add(withPoint ? $"{name} {e.PinchScale:0.###} at {e.Position.X} {e.Position.Y}" : $"{name} {e.PinchScale:0.###}")
                );
            }
        }

        public void Draw() => Frames.Resize(new Size(200, 100), 1);

        public void Down(int id, int x, int y) => Input.Handle(Make(PointerInputKind.Down, id, x, y, PointerButton.Left, PointerButtons.Left));

        public void Move(int id, int x, int y) => Input.Handle(Make(PointerInputKind.Move, id, x, y, PointerButton.None, PointerButtons.Left));

        public void Up(int id, int x, int y) => Input.Handle(Make(PointerInputKind.Up, id, x, y, PointerButton.Left, PointerButtons.None));

        private static PointerInput Make(PointerInputKind kind, int id, int x, int y, PointerButton button, PointerButtons buttons) =>
            new(
                kind,
                x,
                y,
                button,
                buttons,
                KeyModifiers.None,
                kind is PointerInputKind.Down or PointerInputKind.Up ? 1 : 0,
                TimeSpan.Zero,
                PointerType.Touch,
                PointerId: id,
                IsPrimary: id == 1,
                Pressure: buttons == 0 ? 0 : 0.5f
            );
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
