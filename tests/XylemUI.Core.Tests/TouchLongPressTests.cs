using XylemUI.Testing;
using XylemUI.Text;
using static XylemUI.Tests.FrameDoubles;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The long press of a touch or a pen (row I2, design §7, "Gestures"): 500 ms held within 18 logical pixels gives the node pressed a
// LongPress; the press then clicks nothing, and its moves and release give LongPressMove and LongPressEnd with the offset from the
// press. The mouse gives none. The inputs are made as the Win32 window gives them: physical pixels, a number per pointer.
[Collection(UiThreadGroup.Name)]
public sealed class TouchLongPressTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);

    /// <summary>
    /// A touch held still for 500 ms gives a LongPress at the press's point, and its release no click; a touch released before
    /// gives a click and no long press.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box at (10, 10, 50 x 50) logs its long presses with their point and its clicks.
    ///
    /// Steps:
    /// - Touch it at (20, 20); advance 499 ms; read the log; advance 1 ms; read the log; lift the touch at (22, 21).
    /// - Touch it again; advance 300 ms; lift it; advance 500 ms.
    ///
    /// Expected:
    /// - Nothing at 499 ms; "long 20 20" at 500 ms, and nothing more at the release.
    /// - "click" for the second touch, and no long press after its release.
    /// </remarks>
    [Fact]
    public void TouchHeldStill_LongPressesAt500Ms_AndClicksNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(10, 10, 50, 50);
            var log = new List<string>();
            scene.Tree.AddPointerHandler(box, PointerEventKind.LongPress, EventPhase.Bubble, (in PointerEvent e) =>
                log.Add($"long {e.Position.X} {e.Position.Y}")
            );
            scene.Tree.AddPointerHandler(box, PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) => log.Add("click"));
            scene.Draw();

            scene.Down(PointerType.Touch, 20, 20);
            scene.Time.Advance(TimeSpan.FromMilliseconds(499));
            string before = string.Join(", ", log);
            scene.Time.Advance(TimeSpan.FromMilliseconds(1));
            string at = string.Join(", ", log);
            scene.Up(PointerType.Touch, 22, 21);
            string released = string.Join(", ", log);
            log.Clear();

            scene.Down(PointerType.Touch, 20, 20);
            scene.Time.Advance(TimeSpan.FromMilliseconds(300));
            scene.Up(PointerType.Touch, 20, 20);
            scene.Time.Advance(TimeSpan.FromMilliseconds(500));

            Assert.Equal((string.Empty, "long 20 20", "long 20 20", "click"), (before, at, released, string.Join(", ", log)));
        });

    /// <summary>
    /// A touch that moves past 18 logical pixels before the 500 ms gives no long press; one that moves less still does. A pen long
    /// presses as a touch does, and the mouse never.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - At a scale of 2, a box at (10, 10, 80 x 80) logs its long presses with the pointer's type.
    ///
    /// Steps:
    /// - Touch it at (40, 40) and move to (77, 40), 18.5 logical pixels; advance 600 ms; lift.
    /// - Touch it at (40, 40) and move to (76, 40), 18; advance 600 ms; lift.
    /// - Press the pen at (40, 40); advance 600 ms; lift. Press the mouse's left button at (40, 40); advance 600 ms; release.
    ///
    /// Expected:
    /// - "long Touch" for the second touch, then "long Pen"; nothing for the first touch and the mouse.
    /// </remarks>
    [Fact]
    public void MovePastTheSlop_GivesNoLongPress_NorDoesTheMouse() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(scale: 2);
            NodeHandle box = scene.Place(10, 10, 80, 80);
            var log = new List<string>();
            scene.Tree.AddPointerHandler(box, PointerEventKind.LongPress, EventPhase.Bubble, (in PointerEvent e) => log.Add($"long {e.PointerType}"));
            scene.Draw();

            foreach (
                (PointerType type, int toX) in new[]
                {
                    (PointerType.Touch, 77),
                    (PointerType.Touch, 76),
                    (PointerType.Pen, 40),
                    (PointerType.Mouse, 40),
                }
            )
            {
                scene.Down(type, 40, 40);
                scene.Move(type, toX, 40);
                scene.Time.Advance(TimeSpan.FromMilliseconds(600));
                scene.Up(type, toX, 40);
            }

            Assert.Equal(["long Touch", "long Pen"], log);
        });

    /// <summary>
    /// After a long press, the touch's moves give LongPressMove and its release LongPressEnd, with the offset from the press in
    /// logical pixels, also past the slop, and each move is also an ordinary Move (Issue #1803, the owner's answer); a lost capture
    /// ends it with no LongPressEnd.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - At a scale of 2, a box at (10, 10, 80 x 80) logs its long presses, their moves, and their ends with the offset, and counts
    ///   its ordinary moves.
    ///
    /// Steps:
    /// - Touch it at (40, 40); advance 500 ms; move to (100, 40), then to (100, 70); lift at (100, 70).
    /// - Touch it at (40, 40); advance 500 ms; the capture is lost; lift the touch.
    /// - Touch it at (40, 40); advance 300 ms; the capture is lost; advance 500 ms.
    ///
    /// Expected:
    /// - "long", "move 30 0", "move 30 15", "end 30 15"; then "long" and nothing more: no end after the lost capture, and no
    ///   long press for the press whose capture was lost first. Two ordinary moves.
    /// </remarks>
    [Fact]
    public void MovesAfterALongPress_GiveTheOffset_UntilTheRelease() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(scale: 2);
            NodeHandle box = scene.Place(10, 10, 80, 80);
            var log = new List<string>();
            int plain = 0;
            scene.Tree.AddPointerHandler(box, PointerEventKind.Move, EventPhase.Bubble, (in PointerEvent e) => plain++);
            scene.Tree.AddPointerHandler(box, PointerEventKind.LongPress, EventPhase.Bubble, (in PointerEvent e) => log.Add("long"));
            scene.Tree.AddPointerHandler(box, PointerEventKind.LongPressMove, EventPhase.Bubble, (in PointerEvent e) =>
                log.Add($"move {e.LongPressOffset.X} {e.LongPressOffset.Y}")
            );
            scene.Tree.AddPointerHandler(box, PointerEventKind.LongPressEnd, EventPhase.Bubble, (in PointerEvent e) =>
                log.Add($"end {e.LongPressOffset.X} {e.LongPressOffset.Y}")
            );
            scene.Draw();

            scene.Down(PointerType.Touch, 40, 40);
            scene.Time.Advance(TimeSpan.FromMilliseconds(500));
            scene.Move(PointerType.Touch, 100, 40);
            scene.Move(PointerType.Touch, 100, 70);
            scene.Up(PointerType.Touch, 100, 70);

            scene.Down(PointerType.Touch, 40, 40);
            scene.Time.Advance(TimeSpan.FromMilliseconds(500));
            scene.Send(Scene.Make(PointerInputKind.CaptureLost, PointerType.Touch, 40, 40, PointerButton.None, PointerButtons.None));
            scene.Up(PointerType.Touch, 40, 40);

            scene.Down(PointerType.Touch, 40, 40);
            scene.Time.Advance(TimeSpan.FromMilliseconds(300));
            scene.Send(Scene.Make(PointerInputKind.CaptureLost, PointerType.Touch, 40, 40, PointerButton.None, PointerButtons.None));
            scene.Time.Advance(TimeSpan.FromMilliseconds(500));

            Assert.Equal(("long, move 30 0, move 30 15, end 30 15, long", 2), (string.Join(", ", log), plain));
        });

    /// <summary>
    /// A touch held for longer than 500 ms over a node that neither it nor an ancestor handles a long press of is no long press: its
    /// release clicks (design §7, "Gestures").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box at (10, 10, 50 x 50) logs its clicks; nothing handles a long press.
    ///
    /// Steps:
    /// - Touch it at (20, 20); advance 800 ms; lift the touch there. Touch it again, advance 800 ms, and lift a pen's press there.
    ///
    /// Expected:
    /// - "click" twice.
    /// </remarks>
    [Fact]
    public void SlowTap_WithNoLongPressHandler_StillClicks() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(10, 10, 50, 50);
            var log = new List<string>();
            scene.Tree.AddPointerHandler(box, PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) => log.Add("click"));
            scene.Draw();

            foreach (PointerType type in new[] { PointerType.Touch, PointerType.Pen })
            {
                scene.Down(type, 20, 20);
                scene.Time.Advance(TimeSpan.FromMilliseconds(800));
                scene.Up(type, 20, 20);
            }

            Assert.Equal(["click", "click"], log);
        });

    /// <summary>
    /// A touch's press, move, and release under a handler of a long press, with a long press or without, allocate nothing once the
    /// first press made the timer (design §7, "Gestures", "認識器の費用").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box at (10, 10, 50 x 50) counts its long presses, their moves and ends, and its clicks.
    ///
    /// Steps:
    /// - Warm up: touch it, advance 500 ms, move, lift; touch it and lift.
    /// - Count the bytes over 10 rounds of: touch at (20, 20), move to (22, 21), lift; then touch, advance 500 ms, move to (40, 40),
    ///   lift.
    ///
    /// Expected:
    /// - 0 bytes; 10 clicks and 10 long presses, each with one move and one end.
    /// </remarks>
    [Fact]
    public void PressMoveAndRelease_UnderALongPress_AllocateNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(10, 10, 50, 50);
            int clicks = 0;
            int longs = 0;
            int moves = 0;
            int ends = 0;
            scene.Tree.AddPointerHandler(box, PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) => clicks++);
            scene.Tree.AddPointerHandler(box, PointerEventKind.LongPress, EventPhase.Bubble, (in PointerEvent e) => longs++);
            scene.Tree.AddPointerHandler(box, PointerEventKind.LongPressMove, EventPhase.Bubble, (in PointerEvent e) => moves++);
            scene.Tree.AddPointerHandler(box, PointerEventKind.LongPressEnd, EventPhase.Bubble, (in PointerEvent e) => ends++);
            scene.Draw();

            void Round()
            {
                scene.Down(PointerType.Touch, 20, 20);
                scene.Move(PointerType.Touch, 22, 21);
                scene.Up(PointerType.Touch, 22, 21);
                scene.Down(PointerType.Touch, 20, 20);
                scene.Time.Advance(TimeSpan.FromMilliseconds(500));
                scene.Move(PointerType.Touch, 40, 40);
                scene.Up(PointerType.Touch, 40, 40);
            }

            Round();
            (clicks, longs, moves, ends) = (0, 0, 0, 0);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10; i++)
            {
                Round();
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal((0L, 10, 10, 10, 10), (allocated, clicks, longs, moves, ends));
        });

    // A window of 200 x 100 logical pixels whose root holds the boxes placed in it, with a clock the test advances.
    private sealed class Scene
    {
        private readonly float _scale;

        public Scene(float scale = 1)
        {
            _scale = scale;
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

        public static PointerInput Make(PointerInputKind kind, PointerType type, int x, int y, PointerButton button, PointerButtons buttons) =>
            new(
                kind,
                x,
                y,
                button,
                buttons,
                KeyModifiers.None,
                kind is PointerInputKind.Down or PointerInputKind.Up ? 1 : 0,
                TimeSpan.Zero,
                type,
                PointerId: type == PointerType.Mouse ? 0 : 1,
                IsPrimary: true,
                Pressure: buttons == 0 || type == PointerType.Mouse ? 0 : 0.5f
            );

        public NodeHandle Place(float x, float y, float width, float height) =>
            Box(
                Tree,
                Root,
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

        public void Draw() => Frames.Resize(new Size(200, 100), _scale);

        public void Down(PointerType type, int x, int y) => Send(Make(PointerInputKind.Down, type, x, y, PointerButton.Left, PointerButtons.Left));

        public void Move(PointerType type, int x, int y) => Send(Make(PointerInputKind.Move, type, x, y, PointerButton.None, PointerButtons.Left));

        public void Up(PointerType type, int x, int y) => Send(Make(PointerInputKind.Up, type, x, y, PointerButton.Left, PointerButtons.None));

        public void Send(in PointerInput input) => Input.Handle(input);
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
