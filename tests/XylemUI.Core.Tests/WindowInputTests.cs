using System.Numerics;
using XylemUI.Text;
using static XylemUI.Tests.FrameDoubles;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The pointer's input of a window (row V1c, design §7, "Pointer input"): the routes, the capture, clicks, the hover and the
// pseudo-states, the cursor, and what the hit regions of the draw stage make of them. The inputs are made as Win32 gives them:
// integer client coordinates in physical pixels.
[Collection(UiThreadGroup.Name)]
public sealed class WindowInputTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);
    private static readonly Color Red = Color.FromRgb(0xCC3333);

    /// <summary>
    /// A routed event goes down the capture phase from the root to the node hit, then up the bubble phase, and a handler that
    /// stops it ends both phases.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A parent box (0, 0, 100 x 100) holds a child box (10, 10, 50 x 50); each has a down handler in both phases that logs.
    ///
    /// Steps:
    /// - Press the left button at (20, 20); release. Then have the child's capture handler stop the event, and press again.
    ///
    /// Expected:
    /// - The first press logs parent capture, child capture, child bubble, parent bubble. The second logs parent capture and
    ///   child capture only.
    /// </remarks>
    [Fact]
    public void Route_CaptureThenBubble_StopPropagationEndsBothPhases() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle parent = scene.Place(scene.Root, 0, 0, 100, 100);
            NodeHandle child = scene.Place(parent, 10, 10, 50, 50);
            var log = new List<string>();
            bool stop = false;
            scene.Tree.AddPointerHandler(parent, PointerEventKind.Down, EventPhase.Capture, (in PointerEvent _) => log.Add("parent capture"));
            scene.Tree.AddPointerHandler(parent, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => log.Add("parent bubble"));
            scene.Tree.AddPointerHandler(child, PointerEventKind.Down, EventPhase.Capture, (in PointerEvent e) =>
            {
                log.Add("child capture");
                if (stop)
                {
                    e.StopPropagation();
                }
            });
            scene.Tree.AddPointerHandler(child, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => log.Add("child bubble"));
            scene.Draw();

            scene.Press(20, 20);
            scene.Release(20, 20);
            Assert.Equal(["parent capture", "child capture", "child bubble", "parent bubble"], log);
            log.Clear();
            stop = true;
            scene.Press(20, 20);
            Assert.Equal(["parent capture", "child capture"], log);
        });

    /// <summary>
    /// A release away from the pointer's last place moves the pointer there first, once, with the buttons it held; one at the last
    /// place, and one of a button that was not pressed, move nothing (Issue #2279).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) logs its moves, ups, and clicks with the place and the buttons.
    ///
    /// Steps:
    /// - Press at (20, 20); release there. Press at (20, 20); release at (40, 30). Press at (20, 20); lose the capture; release at
    ///   (20, 20). Release at (30, 30), with nothing pressed. Press at (30, 30); release at (35, 30); press there; release at (150, 80),
    ///   outside the box.
    ///
    /// Expected:
    /// - An up and a click; a move to (40, 30) with the left button, an up, and a click; an up alone; an up alone. A move, an up,
    ///   and a click at (35, 30); a move and an up at (150, 80), and no click.
    /// </remarks>
    [Fact]
    public void Release_AwayFromTheLastMove_MovesThereFirst() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            var log = new List<string>();
            foreach (PointerEventKind kind in (PointerEventKind[])[PointerEventKind.Move, PointerEventKind.Up, PointerEventKind.Click])
            {
                scene.Tree.AddPointerHandler(box, kind, EventPhase.Bubble, (in PointerEvent e) =>
                    log.Add($"{kind} {e.Position.X},{e.Position.Y} {e.Buttons}")
                );
            }

            scene.Draw();

            scene.Press(20, 20);
            scene.Release(20, 20);
            scene.Press(20, 20);
            scene.Release(40, 30);
            scene.Move(20, 20);
            log.Add("lost");
            scene.Press(20, 20);
            scene.Send(PointerInputKind.CaptureLost, 20, 20, PointerButton.None, PointerButtons.None);
            scene.Release(20, 20);
            scene.Release(20, 20);
            scene.Release(30, 30);
            scene.Press(30, 30);
            scene.Release(35, 30);
            scene.Press(35, 30);
            scene.Release(150, 80);

            Assert.Equal(
                [
                    "Up 20,20 None",
                    "Click 20,20 None",
                    "Move 40,30 Left",
                    "Up 40,30 None",
                    "Click 40,30 None",
                    "Move 20,20 None",
                    "lost",
                    "Up 20,20 None",
                    "Up 20,20 None",
                    "Up 30,30 None",
                    "Move 35,30 Left",
                    "Up 35,30 None",
                    "Click 35,30 None",
                    "Move 150,80 Left",
                    "Up 150,80 None",
                ],
                log
            );
        });

    /// <summary>
    /// The release of a press whose capture was lost moves nothing, wherever it is and whatever moves came since; the next press's
    /// release moves again (Issue #2279).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) logs its moves, ups, clicks, and cancels with the place and the buttons.
    ///
    /// Steps:
    /// - Press at (20, 20); lose the capture; release at (40, 30). Press at (20, 20); lose the capture; move to (30, 30) with the button
    ///   held; release at (40, 30). Press at (20, 20); release at (40, 30).
    ///
    /// Expected:
    /// - A cancel and an up alone. A cancel, the move to (30, 30), and an up alone. A move to (40, 30), an up, and a click.
    /// </remarks>
    [Fact]
    public void Release_AfterTheCaptureIsLost_MovesNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            var log = new List<string>();
            PointerEventKind[] kinds = [PointerEventKind.Move, PointerEventKind.Up, PointerEventKind.Click, PointerEventKind.Cancel];
            foreach (PointerEventKind kind in kinds)
            {
                scene.Tree.AddPointerHandler(box, kind, EventPhase.Bubble, (in PointerEvent e) =>
                    log.Add(kind == PointerEventKind.Cancel ? "Cancel" : $"{kind} {e.Position.X},{e.Position.Y} {e.Buttons}")
                );
            }

            scene.Draw();

            scene.Press(20, 20);
            scene.Send(PointerInputKind.CaptureLost, 0, 0, PointerButton.None, PointerButtons.None);
            scene.Release(40, 30);
            scene.Press(20, 20);
            scene.Send(PointerInputKind.CaptureLost, 0, 0, PointerButton.None, PointerButtons.None);
            scene.Move(30, 30, PointerButtons.Left);
            scene.Release(40, 30);
            scene.Press(20, 20);
            scene.Release(40, 30);

            Assert.Equal(
                ["Cancel", "Up 40,30 None", "Cancel", "Move 30,30 Left", "Up 40,30 None", "Move 40,30 Left", "Up 40,30 None", "Click 40,30 None"],
                log
            );
        });

    /// <summary>
    /// The move that a double press's release makes has no click count, as a move of the OS has none; the release and the click keep
    /// theirs (Issue #2279).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) logs its moves, ups, and clicks with the place and the click count.
    ///
    /// Steps:
    /// - Press at (20, 20) and release there, count 1; press at (20, 20), count 2; release at (22, 20), count 2.
    ///
    /// Expected:
    /// - An up and a click of 1; a move to (22, 20) of 0; an up and a click of 2.
    /// </remarks>
    [Fact]
    public void Release_OfADoublePressElsewhere_MovesWithNoClickCount() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            var log = new List<string>();
            foreach (PointerEventKind kind in (PointerEventKind[])[PointerEventKind.Move, PointerEventKind.Up, PointerEventKind.Click])
            {
                scene.Tree.AddPointerHandler(box, kind, EventPhase.Bubble, (in PointerEvent e) =>
                    log.Add($"{kind} {e.Position.X},{e.Position.Y} {e.ClickCount}")
                );
            }

            scene.Draw();

            Send(PointerInputKind.Down, 20, 1);
            Send(PointerInputKind.Up, 20, 1);
            Send(PointerInputKind.Down, 20, 2);
            Send(PointerInputKind.Up, 22, 2);

            Assert.Equal(["Up 20,20 1", "Click 20,20 1", "Move 22,20 0", "Up 22,20 2", "Click 22,20 2"], log);

            void Send(PointerInputKind kind, int x, int count) =>
                scene.Input.Handle(
                    new PointerInput(
                        kind,
                        x,
                        20,
                        PointerButton.Left,
                        kind == PointerInputKind.Down ? PointerButtons.Left : PointerButtons.None,
                        KeyModifiers.None,
                        count,
                        TimeSpan.Zero,
                        PointerType.Mouse
                    )
                );
        });

    /// <summary>
    /// A press captures the pointer to the node hit: the moves and the release outside it still go to it, and the capture is
    /// released with the last button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) logs its move and up events; the window is 200 x 100.
    ///
    /// Steps:
    /// - Press the left button at (20, 20); move to (150, 90) and to (-30, 5), outside the box and the window; release at (-30, 5).
    ///
    /// Expected:
    /// - The box gets both moves and the up, at the positions given; the platform captured once and released once, after the up.
    /// </remarks>
    [Fact]
    public void Capture_MovesAndReleaseOutside_GoToThePressedNode() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            var log = new List<string>();
            scene.Tree.AddPointerHandler(box, PointerEventKind.Move, EventPhase.Bubble, (in PointerEvent e) => log.Add($"move {e.Position}"));
            scene.Tree.AddPointerHandler(box, PointerEventKind.Up, EventPhase.Bubble, (in PointerEvent e) =>
                log.Add($"up {e.Position} {scene.Platform.Releases}")
            );
            scene.Draw();

            scene.Press(20, 20);
            Assert.Equal(1, scene.Platform.Captures);
            scene.Move(150, 90, PointerButtons.Left);
            scene.Move(-30, 5, PointerButtons.Left);
            scene.Release(-30, 5);

            Assert.Equal([$"move {new Vector2(150, 90)}", $"move {new Vector2(-30, 5)}", $"up {new Vector2(-30, 5)} 0"], log);
            Assert.Equal(1, scene.Platform.Releases);
            Assert.True(scene.Input.Capture.IsNone);
        });

    /// <summary>
    /// A click goes to the node the left button went down on when the release is over it or one of its descendants, and bubbles;
    /// a release elsewhere, and the right button, make none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A parent box (0, 0, 100 x 100) with a click handler; inside it a button box (10, 10, 50 x 50) with a click handler and a
    ///   child box (20, 20, 10 x 10) with a down handler, so that it writes a hit region; a sibling box (120, 10, 50 x 50) with a
    ///   down handler.
    ///
    /// Steps:
    /// - Press at (15, 15) on the button, release at (35, 35) on its child. Press on the button, release at (130, 20) on the
    ///   sibling. Press and release the right button on the button.
    ///
    /// Expected:
    /// - Only the first makes a click: the button's handler, then the parent's.
    /// </remarks>
    [Fact]
    public void Click_ReleaseOverThePressedNodeOrADescendant_Bubbles() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle parent = scene.Place(scene.Root, 0, 0, 100, 100);
            NodeHandle button = scene.Place(parent, 10, 10, 50, 50);
            NodeHandle inner = scene.Place(button, 10, 10, 10, 10);
            NodeHandle sibling = scene.Place(scene.Root, 120, 10, 50, 50);
            var log = new List<string>();
            scene.Tree.AddPointerHandler(parent, PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) => log.Add("parent"));
            scene.Tree.AddPointerHandler(button, PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) => log.Add("button"));
            scene.Tree.AddPointerHandler(inner, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => { });
            scene.Tree.AddPointerHandler(sibling, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => { });
            scene.Draw();

            scene.Press(15, 15);
            scene.Release(35, 35);
            Assert.Equal(["button", "parent"], log);
            log.Clear();
            scene.Press(15, 15);
            scene.Release(130, 20);
            scene.Press(15, 15, PointerButton.Right);
            scene.Release(15, 15, PointerButton.Right);
            Assert.Empty(log);
        });

    /// <summary>
    /// When another window takes the capture, the pressed node gets a cancel, its pressed state ends, and no click follows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) with cancel and click handlers.
    ///
    /// Steps:
    /// - Press at (20, 20); report the capture lost; release at (20, 20).
    ///
    /// Expected:
    /// - One cancel and no click; the box is not pressed after the loss, and the window released no capture of its own.
    /// </remarks>
    [Fact]
    public void CaptureLost_SendsCancel_AndNoClick() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            var log = new List<string>();
            scene.Tree.AddPointerHandler(box, PointerEventKind.Cancel, EventPhase.Bubble, (in PointerEvent _) => log.Add("cancel"));
            scene.Tree.AddPointerHandler(box, PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent _) => log.Add("click"));
            scene.Draw();

            scene.Press(20, 20);
            Assert.True(scene.Has(box, PseudoState.Pressed));
            scene.Send(PointerInputKind.CaptureLost, 0, 0, PointerButton.None, PointerButtons.Left);
            Assert.False(scene.Has(box, PseudoState.Pressed));
            scene.Release(20, 20);

            Assert.Equal(["cancel"], log);
            Assert.Equal(0, scene.Platform.Releases);
        });

    /// <summary>
    /// A captured node that is removed while the button is down drops the capture quietly: the release reaches no handler and
    /// throws nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) with an up handler that logs.
    ///
    /// Steps:
    /// - Press at (20, 20); free the box's slot in the arena (no removal API exists before row V1d); release at (20, 20).
    ///
    /// Expected:
    /// - Nothing is logged, and the window's capture is released.
    /// </remarks>
    [Fact]
    public void Capture_NodeRemoved_IsReleasedQuietly() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            var log = new List<string>();
            scene.Tree.AddPointerHandler(box, PointerEventKind.Up, EventPhase.Bubble, (in PointerEvent _) => log.Add("up"));
            scene.Draw();

            scene.Press(20, 20);
            scene.Tree.Nodes.Free(box);
            scene.Release(20, 20);

            Assert.Empty(log);
            Assert.Equal(1, scene.Platform.Releases);
            Assert.True(scene.Input.Capture.IsNone);
        });

    /// <summary>
    /// A node that gives the capture up while the button is down (<c>PointerEvent.Capture(null)</c>) leaves the window's capture of
    /// the mouse to the release: it still ends when every button is up (design §7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) whose down handler releases the capture; the window is 200 x 100.
    ///
    /// Steps:
    /// - Press the left button at (20, 20); read the capture and the platform's captures and releases. Move to (150, 90); release
    ///   there.
    ///
    /// Expected:
    /// - No node holds the capture after the press, and the window still holds it: the platform captured once and released none.
    /// - After the release, it released once.
    /// </remarks>
    [Fact]
    public void Capture_ReleasedByItsNodeDuringThePress_EndsAtTheRelease() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            scene.Tree.AddPointerHandler(box, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) => e.Capture(null));
            scene.Draw();

            scene.Press(20, 20);
            (bool, int, int) pressed = (scene.Input.Capture.IsNone, scene.Platform.Captures, scene.Platform.Releases);
            scene.Move(150, 90, PointerButtons.Left);
            scene.Release(150, 90);

            Assert.Equal((true, 1, 0), pressed);
            Assert.Equal(1, scene.Platform.Releases);
        });

    /// <summary>
    /// A node that captures the mouse with no button down takes the window's capture too, as Avalonia's <c>Pointer.Capture</c> does; it
    /// is given back when the node gives the capture up, or at the release of the next press.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) whose move handler captures the mouse, or gives the capture up while a flag is set.
    ///
    /// Steps:
    /// - Move to (20, 20); read the capture and the platform's captures and releases. Set the flag and move; read them. Clear the
    ///   flag and move; press and release the left button; read them.
    ///
    /// Expected:
    /// - The box, 1 and 0; no node, 1 and 1; no node, 2 and 2.
    /// </remarks>
    [Fact]
    public void Capture_WithNoButtonDown_TakesTheWindowsCapture() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            bool give = false;
            scene.Tree.AddPointerHandler(box, PointerEventKind.Move, EventPhase.Bubble, (in PointerEvent e) =>
                e.Capture(give ? null : new Element(scene.Tree, box))
            );
            scene.Draw();

            scene.Move(20, 20);
            Assert.Equal((box, 1, 0), State());
            give = true;
            scene.Move(21, 20);
            Assert.Equal((default, 1, 1), State());
            give = false;
            scene.Move(22, 20);
            scene.Press(22, 20);
            scene.Release(22, 20);
            Assert.Equal((default, 2, 2), State());

            (NodeHandle, int, int) State() => (scene.Input.Capture, scene.Platform.Captures, scene.Platform.Releases);
        });

    /// <summary>
    /// The hover and the cursor follow the explicit capture at once, as they follow its end at the release.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two boxes side by side, (10, 10, 50 x 50) and (100, 10, 50 x 50) with the hand cursor; the first's move handler gives the
    ///   capture up once the mouse is past x = 90.
    ///
    /// Steps:
    /// - Press at (20, 20); move to (120, 20) with the button down, and read the second box's hover and the cursor.
    ///
    /// Expected:
    /// - The second box is hovered, and the cursor is the hand.
    /// </remarks>
    [Fact]
    public void Capture_GivenUpOverAnotherNode_HoversItAtOnce() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle first = scene.Place(scene.Root, 10, 10, 50, 50);
            NodeHandle second = scene.Place(scene.Root, 100, 10, 50, 50);
            scene.Tree.SetCursor(second, CursorKind.Hand);
            scene.Tree.AddPointerHandler(first, PointerEventKind.Move, EventPhase.Bubble, (in PointerEvent e) =>
            {
                if (e.Position.X > 90)
                {
                    e.Capture(null);
                }
            });
            scene.Draw();

            scene.Press(20, 20);
            scene.Move(120, 20, PointerButtons.Left);

            Assert.True(scene.Has(second, PseudoState.Hovered));
            Assert.Equal(CursorKind.Hand, scene.Input.Cursor);
        });

    /// <summary>
    /// The window's capture of the mouse is taken once: a second button pressed after the node gave the capture up, while the window
    /// still holds it, does not take it again, and the release of every button gives it back once (design §7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) whose down handler releases the capture; the window is 200 x 100.
    ///
    /// Steps:
    /// - Press the left button at (20, 20); press the right button there with the left still down; read the platform's captures
    ///   and releases. Release the right button with the left still down; read the releases. Release the left button.
    ///
    /// Expected:
    /// - After the two presses, the platform captured once and released none; after the right button's release, still none.
    /// - After the left button's release, it released once.
    /// </remarks>
    [Fact]
    public void Capture_ASecondPressAfterItsNodeGaveItUp_TakesNothingAgain() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            scene.Tree.AddPointerHandler(box, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) => e.Capture(null));
            scene.Draw();

            scene.Press(20, 20);
            scene.Send(PointerInputKind.Down, 20, 20, PointerButton.Right, PointerButtons.Left | PointerButtons.Right);
            (int, int) pressed = (scene.Platform.Captures, scene.Platform.Releases);
            scene.Send(PointerInputKind.Up, 20, 20, PointerButton.Right, PointerButtons.Left);
            int rightUp = scene.Platform.Releases;
            scene.Release(20, 20);

            Assert.Equal((1, 0), pressed);
            Assert.Equal(0, rightUp);
            Assert.Equal(1, scene.Platform.Releases);
        });

    /// <summary>
    /// The window's capture of the mouse is released once: an up or a capture lost that comes after the release gives nothing back
    /// again (design §7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) with a down handler; the window is 200 x 100.
    ///
    /// Steps:
    /// - Press the left button at (20, 20); release there; release there again; report the capture lost.
    ///
    /// Expected:
    /// - The platform captured once and released once.
    /// </remarks>
    [Fact]
    public void Capture_AnUpOrACaptureLostAfterTheRelease_ReleasesNothingAgain() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            scene.Tree.AddPointerHandler(box, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => { });
            scene.Draw();

            scene.Press(20, 20);
            scene.Release(20, 20);
            scene.Release(20, 20);
            scene.Send(PointerInputKind.CaptureLost, 0, 0, PointerButton.None, PointerButtons.None);

            Assert.Equal((1, 1), (scene.Platform.Captures, scene.Platform.Releases));
        });

    /// <summary>
    /// Moving between nodes sends the leaves of the nodes left, innermost first, then the enters of the nodes entered, outermost
    /// first; the nodes both chains share get neither.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A parent box (0, 0, 100 x 100) holds a child box (10, 10, 50 x 50); a sibling box (120, 10, 50 x 50) holds its own child
    ///   (130, 20, 10 x 10). Each logs its enter and leave; the root logs its own.
    ///
    /// Steps:
    /// - Move to (20, 20); to (25, 25); to (135, 25); leave the window.
    ///
    /// Expected:
    /// - Enter root, parent, child; nothing; leave child, parent, enter sibling, its child; leave its child, sibling, root.
    /// </remarks>
    [Fact]
    public void Hover_MoveBetweenNodes_LeavesInnerFirstThenEntersOuterFirst() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle parent = scene.Place(scene.Root, 0, 0, 100, 100);
            NodeHandle child = scene.Place(parent, 10, 10, 50, 50);
            NodeHandle sibling = scene.Place(scene.Root, 120, 10, 50, 50);
            NodeHandle inner = scene.Place(sibling, 10, 10, 10, 10);
            var log = new List<string>();
            foreach (
                (NodeHandle node, string name) in new[]
                {
                    (scene.Root, "root"),
                    (parent, "parent"),
                    (child, "child"),
                    (sibling, "sibling"),
                    (inner, "inner"),
                }
            )
            {
                scene.Tree.AddPointerHandler(node, PointerEventKind.Enter, EventPhase.Bubble, (in PointerEvent e) => log.Add($"enter {name}"));
                scene.Tree.AddPointerHandler(node, PointerEventKind.Leave, EventPhase.Bubble, (in PointerEvent e) => log.Add($"leave {name}"));
            }

            scene.Draw();
            scene.Move(20, 20);
            Assert.Equal(["enter root", "enter parent", "enter child"], log);
            log.Clear();
            scene.Move(25, 25);
            Assert.Empty(log);
            scene.Move(135, 25);
            Assert.Equal(["leave child", "leave parent", "enter sibling", "enter inner"], log);
            log.Clear();
            scene.Send(PointerInputKind.Leave, 0, 0, PointerButton.None, PointerButtons.None);
            Assert.Equal(["leave inner", "leave sibling", "leave root"], log);
        });

    /// <summary>
    /// The hovered state is on the node hit and its ancestors, the pressed state on the pressed node and its ancestors until the
    /// release, even outside; a change marks only the nodes with a look for that state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A parent box (0, 0, 100 x 100) with a down handler and no state looks; inside it a button box (10, 10, 50 x 50) with a
    ///   hovered and a pressed background.
    ///
    /// Steps:
    /// - Move to (20, 20); press; move to (150, 50), outside both; release there.
    ///
    /// Expected:
    /// - After the move both are hovered and only the button is in the paint updates. After the press both are pressed. Outside,
    ///   neither is hovered (the hover follows the capture's node only over it) and both stay pressed. After the release neither is
    ///   pressed.
    /// </remarks>
    [Fact]
    public void PseudoStates_HoverAndPress_MarkOnlyTheNodesWithALook() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle parent = scene.Place(scene.Root, 0, 0, 100, 100);
            NodeHandle button = scene.Place(parent, 10, 10, 50, 50);
            scene.Tree.AddPointerHandler(parent, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => { });
            scene.Tree.SetHoveredStyle(button, new PaintStyle { Background = Red });
            scene.Tree.SetPressedStyle(button, new PaintStyle { Background = Gray });
            scene.Draw();

            scene.Move(20, 20);
            Assert.True(scene.Has(button, PseudoState.Hovered) && scene.Has(parent, PseudoState.Hovered));
            Assert.Equal([button], scene.Tree.MainWindow.PaintUpdates);
            scene.Draw();
            scene.Press(20, 20);
            Assert.True(scene.Has(button, PseudoState.Pressed) && scene.Has(parent, PseudoState.Pressed));
            scene.Move(150, 50, PointerButtons.Left);
            Assert.False(scene.Has(button, PseudoState.Hovered) || scene.Has(parent, PseudoState.Hovered));
            Assert.True(scene.Has(button, PseudoState.Pressed) && scene.Has(parent, PseudoState.Pressed));
            scene.Release(150, 50);
            Assert.False(scene.Has(button, PseudoState.Pressed) || scene.Has(parent, PseudoState.Pressed));
        });

    /// <summary>
    /// The cursor is the first one set from the node hit up to the root, from the capture's node while it holds the capture, and the
    /// arrow where none is set.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A parent box (0, 0, 100 x 100) with the hand cursor holds a child box (10, 10, 50 x 50) with a down handler and no cursor;
    ///   a sibling box (120, 10, 50 x 50) with the text cursor.
    ///
    /// Steps:
    /// - Move to (20, 20); to (130, 20); to (190, 90), over nothing. Press at (20, 20) and move to (130, 20) with the button down.
    ///
    /// Expected:
    /// - Hand, text, arrow; hand on the press, and still hand over the sibling while the child holds the capture.
    /// </remarks>
    [Fact]
    public void Cursor_NearestSetFromTheNodeHit_CaptureFirst() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle parent = scene.Place(scene.Root, 0, 0, 100, 100);
            NodeHandle child = scene.Place(parent, 10, 10, 50, 50);
            NodeHandle sibling = scene.Place(scene.Root, 120, 10, 50, 50);
            scene.Tree.SetCursor(parent, CursorKind.Hand);
            scene.Tree.AddPointerHandler(child, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => { });
            scene.Tree.SetCursor(sibling, CursorKind.IBeam);
            scene.Draw();

            scene.Move(20, 20);
            scene.Move(130, 20);
            scene.Move(190, 90);
            scene.Press(20, 20);
            scene.Move(130, 20, PointerButtons.Left);

            Assert.Equal([CursorKind.Hand, CursorKind.IBeam, CursorKind.Arrow, CursorKind.Hand], scene.Platform.Cursors);
        });

    /// <summary>
    /// A handler that throws hands its exception to ErrorReporting, and the next handler of the route is
    /// called.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A parent box holds a child box; the child's down handler throws, the parent's logs.
    ///
    /// Steps:
    /// - Press on the child.
    ///
    /// Expected:
    /// - The exception is reported once, and the parent's handler runs.
    /// </remarks>
    [Fact]
    public void Handler_Throws_IsReportedAndTheRouteGoesOn() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle parent = scene.Place(scene.Root, 0, 0, 100, 100);
            NodeHandle child = scene.Place(parent, 10, 10, 50, 50);
            var log = new List<string>();
            scene.Tree.AddPointerHandler(child, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) =>
                throw new InvalidOperationException("thrown")
            );
            scene.Tree.AddPointerHandler(parent, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => log.Add("parent"));
            scene.Draw();
            var reported = new List<Exception>();
            try
            {
                scene.Press(20, 20);
            }
            finally
            {
                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
            }

            Assert.Equal("thrown", Assert.Single(reported).Message);
            Assert.Equal(["parent"], log);
        });

    /// <summary>
    /// After a frame that moved a node from under a pointer that did not move, the window's frames test the pointer again: the node
    /// gets its leave and loses its hovered state, and the node now under the pointer enters.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) and another (100, 10, 50 x 50) log their enters and leaves. The pointer moved to (20, 20).
    ///
    /// Steps:
    /// - Move the first box to (100, 60) and the second to (10, 10) by their styles; run the frame the tree asks for.
    ///
    /// Expected:
    /// - The frame logs the first box's leave, then the second's enter; the second is hovered.
    /// </remarks>
    [Fact]
    public void Rehit_NodesMovedUnderAStillPointer_SendsLeaveAndEnter() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle first = scene.Place(scene.Root, 10, 10, 50, 50);
            NodeHandle second = scene.Place(scene.Root, 100, 10, 50, 50);
            var log = new List<string>();
            foreach ((NodeHandle node, string name) in new[] { (first, "first"), (second, "second") })
            {
                scene.Tree.AddPointerHandler(node, PointerEventKind.Enter, EventPhase.Bubble, (in PointerEvent e) => log.Add($"enter {name}"));
                scene.Tree.AddPointerHandler(node, PointerEventKind.Leave, EventPhase.Bubble, (in PointerEvent e) => log.Add($"leave {name}"));
            }

            scene.Draw();
            scene.Move(20, 20);
            log.Clear();
            scene.Tree.SetStyle(first, Scene.At(100, 60, 50, 50));
            scene.Tree.SetStyle(second, Scene.At(10, 10, 50, 50));
            scene.Scheduler.Run();

            Assert.Equal(["leave first", "enter second"], log);
            Assert.True(scene.Has(second, PseudoState.Hovered));
        });

    /// <summary>
    /// A leave handler that runs a frame at once (a window's synchronous resize) does not have the frame's rehit change the hover
    /// while the leaves and enters are sent: the rehit waits for them, then tests the pointer's position again (PR #327's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box A (10, 10, 50 x 50) and a box B (100, 10, 50 x 50), each with a hovered background, log their enters and leaves.
    ///   A's leave handler swaps the two boxes' places by their styles and runs the frames' resize, which draws and rehits before it
    ///   returns. The pointer moved to (20, 20), over A.
    ///
    /// Steps:
    /// - Move to (110, 20), over B.
    ///
    /// Expected:
    /// - Leave A, enter B; then, from the waiting rehit, A is under the pointer again: leave B, enter A. Each once; A is hovered and
    ///   B is not.
    /// </remarks>
    [Fact]
    public void Rehit_FromALeaveHandler_WaitsForTheChangeBeingSent() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle a = scene.Place(scene.Root, 10, 10, 50, 50);
            NodeHandle b = scene.Place(scene.Root, 100, 10, 50, 50);
            var log = new List<string>();
            bool swapped = false;
            foreach ((NodeHandle node, string name) in new[] { (a, "A"), (b, "B") })
            {
                scene.Tree.SetHoveredStyle(node, new PaintStyle { Background = Red });
                scene.Tree.AddPointerHandler(node, PointerEventKind.Enter, EventPhase.Bubble, (in PointerEvent e) => log.Add($"enter {name}"));
                scene.Tree.AddPointerHandler(node, PointerEventKind.Leave, EventPhase.Bubble, (in PointerEvent e) =>
                {
                    log.Add($"leave {name}");
                    if (name == "A" && !swapped)
                    {
                        swapped = true;
                        scene.Tree.SetStyle(a, Scene.At(100, 10, 50, 50));
                        scene.Tree.SetStyle(b, Scene.At(10, 10, 50, 50));
                        scene.Frames.Resize(new Size(200, 100), 1);
                    }
                });
            }

            scene.Draw();
            scene.Move(20, 20);
            log.Clear();
            scene.Move(110, 20);

            Assert.Equal(["leave A", "enter B", "leave B", "enter A"], log);
            Assert.True(scene.Has(a, PseudoState.Hovered));
            Assert.False(scene.Has(b, PseudoState.Hovered));
        });

    /// <summary>
    /// A leave of the window that comes while enters and leaves are sent (a handler that pumps messages) waits for them, then empties
    /// the hover: each node gets one leave, and none stays hovered (Issue #329).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box A (10, 10, 50 x 50) and a box B (100, 10, 50 x 50) log their enters and leaves. A's leave handler hands the input a
    ///   leave of the window, as a message pumped inside it would. The pointer moved to (20, 20), over A.
    ///
    /// Steps:
    /// - Move to (110, 20), over B.
    ///
    /// Expected:
    /// - Leave A, enter B, then, from the waiting leave of the window, leave B. Neither box is hovered.
    /// </remarks>
    [Fact]
    public void WindowLeave_FromALeaveHandler_WaitsForTheChangeBeingSent() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle a = scene.Place(scene.Root, 10, 10, 50, 50);
            NodeHandle b = scene.Place(scene.Root, 100, 10, 50, 50);
            var log = new List<string>();
            bool left = false;
            foreach ((NodeHandle node, string name) in new[] { (a, "A"), (b, "B") })
            {
                scene.Tree.AddPointerHandler(node, PointerEventKind.Enter, EventPhase.Bubble, (in PointerEvent e) => log.Add($"enter {name}"));
                scene.Tree.AddPointerHandler(node, PointerEventKind.Leave, EventPhase.Bubble, (in PointerEvent e) =>
                {
                    log.Add($"leave {name}");
                    if (name == "A" && !left)
                    {
                        left = true;
                        scene.Send(PointerInputKind.Leave, 0, 0, PointerButton.None, PointerButtons.None);
                    }
                });
            }

            scene.Draw();
            scene.Move(20, 20);
            log.Clear();
            scene.Move(110, 20);

            Assert.Equal(["leave A", "enter B", "leave B"], log);
            Assert.False(scene.Has(a, PseudoState.Hovered));
            Assert.False(scene.Has(b, PseudoState.Hovered));
        });

    /// <summary>
    /// A handler's local position is in its own node's coordinates before the node's transform, from the top left of its border
    /// box, in logical pixels, at a window scale that is not 1; the window position is the physical one over the scale.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - At a scale of 2, a box (20, 10, 40 x 20) scaled by 2 about its center (40, 20) holds a child at (5, 5) of it, 10 x 10
    ///   (25, 15 to 35, 25 before the scale); both have a down handler.
    ///
    /// Steps:
    /// - Press at the physical point (40, 40): logical (20, 20), which the scale about (40, 20) moves back to (30, 20).
    ///
    /// Expected:
    /// - The child is the target, and both handlers get the position (20, 20). The child's local position is (5, 5), (30, 20) less
    ///   its top left; the box's is (10, 10).
    /// </remarks>
    [Fact]
    public void LocalPosition_InsideATransformAtScaleTwo_IsInTheNodesCoordinates() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(scale: 2);
            NodeHandle box = scene.Place(scene.Root, 20, 10, 40, 20);
            NodeHandle child = scene.Place(box, 5, 5, 10, 10);
            scene.Tree.SetTransform(box, Matrix3x2.CreateScale(2));
            var seen = new List<(NodeHandle Node, Vector2 Position, Vector2 Local, NodeHandle Target)>();
            foreach (NodeHandle node in new[] { box, child })
            {
                scene.Tree.AddPointerHandler(node, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) =>
                    seen.Add((e.CurrentNode, e.Position, e.LocalPosition, e.TargetNode))
                );
            }

            scene.Draw();
            scene.Press(40, 40);

            Assert.Equal(2, seen.Count);
            Assert.Equal((child, new Vector2(20, 20), new Vector2(5, 5), child), seen[0]);
            Assert.Equal((box, new Vector2(20, 20), new Vector2(10, 10), child), seen[1]);
        });

    /// <summary>
    /// A node that blocks the pointer with no handler hides the node behind it, and the event goes to its own ancestors; without
    /// the block the node behind gets it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A back box (10, 10, 50 x 50) with a down handler; after it, in front, an overlay box (0, 0, 100 x 100) with no handler,
    ///   under a holder box (0, 0, 100 x 100) with a down handler.
    ///
    /// Steps:
    /// - Press at (20, 20). Set the overlay to block the pointer, draw, and press again.
    ///
    /// Expected:
    /// - First the back box gets the down and the holder none; then the holder gets it and the back box none.
    /// </remarks>
    [Fact]
    public void BlocksPointer_NoHandler_HidesTheNodeBehindAndRoutesToItsAncestors() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle back = scene.Place(scene.Root, 10, 10, 50, 50);
            NodeHandle holder = scene.Place(scene.Root, 0, 0, 100, 100);
            NodeHandle overlay = scene.Place(holder, 0, 0, 100, 100);
            var log = new List<string>();
            scene.Tree.AddPointerHandler(back, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => log.Add("back"));
            scene.Tree.AddPointerHandler(holder, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => log.Add("holder"));

            // The holder writes its own hit region, in front of the back box: the press would reach it without the overlay. A
            // holder whose region is behind the back box shows the overlay's block alone.
            scene.Tree.SetStyle(holder, Scene.At(0, 0, 5, 5));
            scene.Draw();
            scene.Press(20, 20);
            scene.Release(20, 20);
            scene.Tree.SetBlocksPointer(overlay, true);
            scene.Draw();
            scene.Press(20, 20);

            Assert.Equal(["back", "holder"], log);
        });

    /// <summary>
    /// A subtree of opacity 0 draws nothing and is still hit, as Flutter and Avalonia hit it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) with a background, opacity 0, and a down handler.
    ///
    /// Steps:
    /// - Draw; read the display list; press at (20, 20).
    ///
    /// Expected:
    /// - The list holds no command and one hit region, and the box gets the down.
    /// </remarks>
    [Fact]
    public void OpacityZero_DrawsNothing_AndIsHit() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            scene.Tree.SetBackground(box, new Paint(Red));
            scene.Tree.SetOpacity(box, 0);
            int downs = 0;
            scene.Tree.AddPointerHandler(box, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => downs++);
            scene.Draw();

            Assert.Equal(0, scene.Frames.List.CommandCount);
            Assert.Equal(1, scene.Frames.List.HitEntries.Length);
            scene.Press(20, 20);
            Assert.Equal(1, downs);
        });

    /// <summary>
    /// The steady state of the pointer allocates nothing: moving in and out of a node with a hovered look (its enter, its leave, and
    /// the frames that draw it), pressing and releasing on it (a click), and the frames' rehit; the node is a state group's mark, its
    /// child takes the group's hovered and pressed looks (design §11.3, scenario 2, from row P02d5), and a hidden button in it is
    /// shown by the group's hovered look (row G1, design §2.13, "状態の間だけ見せる").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) with a hovered background and enter, leave, and click handlers that count, marked with a state
    ///   group's key; in it a child (30, 30, 20 x 20) with group hovered and pressed backgrounds of the key, and a focusable button
    ///   (0, 30, 20 x 20), hidden, with the group hovered look <c>Visibility = Visible</c>; warmed up with the same iterations until
    ///   one allocates nothing.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: move in, run the frame asked for, press, release, move
    ///   out, run the frame. The release is 5 pixels from the press.
    ///
    /// Expected:
    /// - 0 bytes in every window; the iterations count one enter, one leave, one click, and two presents each; the button is
    ///   hidden after the last move out.
    /// </remarks>
    [Fact]
    public void SteadyState_HoverPressAndRehit_AllocateNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            scene.Tree.SetHoveredStyle(box, new PaintStyle { Background = Red });
            int enters = 0;
            int leaves = 0;
            int clicks = 0;
            scene.Tree.AddPointerHandler(box, PointerEventKind.Enter, EventPhase.Bubble, (in PointerEvent _) => enters++);
            scene.Tree.AddPointerHandler(box, PointerEventKind.Leave, EventPhase.Bubble, (in PointerEvent _) => leaves++);
            scene.Tree.AddPointerHandler(box, PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent _) => clicks++);
            var key = new StateGroup();
            scene.Tree.SetStateGroup(box, key);
            NodeHandle child = scene.Place(box, 30, 30, 20, 20);
            scene.Tree.SetGroupStyle(child, key, PseudoState.Hovered, new PaintStyle { Background = Gray });
            scene.Tree.SetGroupStyle(child, key, PseudoState.Pressed, new PaintStyle { Background = Red });
            NodeHandle button = scene.Place(box, 0, 30, 20, 20);
            scene.Tree.SetFocusable(button, true);
            scene.Tree.SetVisibility(button, Visibility.Hidden);
            scene.Tree.SetGroupStyle(button, key, PseudoState.Hovered, new PaintStyle { Visibility = Visibility.Visible });
            scene.Draw();

            void Iteration(int index)
            {
                scene.Move(20, 20);
                scene.Scheduler.Run();
                scene.Press(20, 20);
                scene.Release(25, 20);
                scene.Move(150, 80);
                scene.Scheduler.Run();
            }

            for (int i = 0; i < 20; i++)
            {
                Iteration(i);
            }

            int before = scene.Frames.PresentCount;
            (enters, leaves, clicks) = (0, 0, 0);
            int runs = PerformanceAssert.DoesNotAllocate(1_000, Iteration);

            // The helper runs 100 unmeasured iterations before the 1,000, and a window again when a background GC overlapped it.
            Assert.Equal((runs, runs, runs), (enters, leaves, clicks));
            Assert.Equal(before + (2 * runs), scene.Frames.PresentCount);
            NodeInput mark = scene.Tree.Nodes.GetRef(box).Input!;
            Assert.Equal((2, 1), (mark.GroupDependents, mark.GroupShowDependents));
            Assert.True(scene.Tree.Nodes.GetRef(button).Input!.Invisible);
        });

    /// <summary>
    /// A node holds its input and its pseudo-states without growing past 592 bytes, and the state looks live apart from the box's
    /// look, so that a node with a background alone pays for neither (PR #319's review); the focus looks live apart from the hovered
    /// and pressed ones (row K1a), and the open look apart from the state looks (row P02d4). P02f added 16 bytes to 576: a grid
    /// item's lines in its style (four lines of two bytes each) and the relative shift a baseline leaves out. R11 added 8 bytes to
    /// the box look: the reference to the node's cut-out (<c>Element.ClipOut</c>). Row Q32 moved the box's shadow and a <c>Show</c>'s
    /// presence into the rare look, which a node with one of them alone makes (Issue #1384: each row of a list has a box look).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The types as built.
    ///
    /// Steps:
    /// - Read <c>Unsafe.SizeOf</c> of <see cref="UiNode"/>, <see cref="PaintStyle"/>, and <see cref="HandlerEntry"/>; allocate one <see cref="NodeVisual"/>, one <see cref="NodeRareLook"/>, one
    ///   <see cref="PseudoStyles"/>, one <see cref="FocusStyles"/>, one <see cref="RareStyles"/>, one <see cref="NodeInput"/>,
    ///   one <see cref="GroupStyles"/> of a key made before, and one <see cref="TextLeaf"/>, and read what each allocated.
    /// - The bytes are counted with GC.GetAllocatedBytesForCurrentThread, not PerformanceAssert: each count is the size of one
    ///   object made once, not a steady state that allocates nothing.
    /// - Before each object is allocated, end a background GC in progress (<see cref="PerformanceAssert.EndBackgroundGc"/>).
    ///
    /// Expected:
    /// - The node is at most 592 bytes, a style at most 80 (row T14 packed its paints: 96 before), a box look at most 168 (208 before row Q32
    ///   moved its shadow and presence out; 192 before the cut-out's reference, row R11, and 200 before the drawn size's, row R14,
    ///   which holds the text's shadows too, row T14), its rare look at most 80,
    ///   the state looks at most 296 (344 before row T14; with the disabled look, row K1b, and the reference to the open look, row
    ///   P02d4), and the focus looks at most 328. The rare looks are at
    ///   most 432 (with the checked look, row B1: 224 before; with the selected look's 104 bytes, row B4, design §2.13: 328
    ///   before), and a node's input at most 128 (with the marks of Tab stops and of the focus while disabled, row B1: 112 before;
    ///   the window control's mark, row TB1, fits the padding; the state group's key, row P02d5: 120 before, its count fits the
    ///   padding; the count of the group looks that set a visibility, row G1, fits the bytes six marks gave up when they were packed
    ///   in one byte). The state looks did not grow with row P02d5's group looks' reference and mark: the pressed and the disabled
    ///   looks keep their marks apart from their values; row G1's visibility fits the padding of a style's plain fields, and its two
    ///   marks that of the state looks. A node's group looks are at most 248. A pointer handler's entry is at most 32
    ///   bytes: the passive mark of row TB1 fits beside its kind and phase. A text leaf is at most 144, and one made with no shadows has
    ///   no record of a selection and shadows (row T14).
    /// </remarks>
    [Fact]
    public void Sizes_NodeAndLooks_StayWithinTheirBounds()
    {
        Assert.InRange(System.Runtime.CompilerServices.Unsafe.SizeOf<UiNode>(), 0, 592);
        Assert.InRange(System.Runtime.CompilerServices.Unsafe.SizeOf<PaintStyle>(), 0, 80);
        Assert.InRange(System.Runtime.CompilerServices.Unsafe.SizeOf<PointerInput>(), 0, 64);
        Assert.InRange(System.Runtime.CompilerServices.Unsafe.SizeOf<HandlerEntry>(), 0, 32);
        Assert.InRange(Allocated(static () => new NodeVisual()), 0, 168);
        Assert.InRange(Allocated(static () => new NodeRareLook()), 0, 80);
        Assert.InRange(Allocated(static () => new PseudoStyles()), 0, 296);
        Assert.InRange(Allocated(static () => new FocusStyles()), 0, 328);

        // The selected look (design §2.13, row B4) adds its PaintStyle? of 104 bytes to the 328 of the rare looks.
        Assert.InRange(Allocated(static () => new RareStyles()), 0, 432);
        Assert.InRange(Allocated(static () => new NodeInput()), 0, 128);

        // A node's group looks (row P02d5): the key's reference, two styles, and the references to the rare and the focus ones.
        var key = new StateGroup();
        Assert.InRange(Allocated(() => new GroupStyles(key)), 0, 248);

        // The leaf without shadows makes no record for them (design §4.8, row T14).
        TextStyle style = Elements.DefaultTextStyle(default);
        Assert.InRange(Allocated(() => new TextLeaf(in style)), 0, 144);
        Assert.Null(new TextLeaf(in style).Selection);
    }

    /// <summary>
    /// Removing a node's last handler of a kind leaves the shared empty array and allocates nothing (Issue #1506): a new array of
    /// length 0 took 24 bytes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A node's input part; a pointer handler and a text input handler added and removed once to warm the path, then added again.
    ///
    /// Steps:
    /// - End a background GC in progress (<see cref="PerformanceAssert.EndBackgroundGc"/>); read the thread's allocated bytes;
    ///   remove the pointer handler and the text input handler; read them again.
    ///
    /// Expected:
    /// - Both removals return true, 0 bytes, and both arrays are the shared empty array.
    /// </remarks>
    [Fact]
    public void Remove_TheLastHandler_AllocatesNothing()
    {
        var input = new NodeInput();
        PointerHandler pointer = static (in PointerEvent e) => { };
        TextInputHandler text = static (in TextInputEvent e) => { };
        input.Add(new HandlerEntry(PointerEventKind.Down, EventPhase.Bubble, pointer, default));
        input.Add(new TextHandlerEntry(EventPhase.Bubble, text, default));
        _ = input.Remove(PointerEventKind.Down, EventPhase.Bubble, pointer);
        _ = input.Remove(EventPhase.Bubble, text);
        input.Add(new HandlerEntry(PointerEventKind.Down, EventPhase.Bubble, pointer, default));
        input.Add(new TextHandlerEntry(EventPhase.Bubble, text, default));

        PerformanceAssert.EndBackgroundGc();
        long before = GC.GetAllocatedBytesForCurrentThread();
        bool removedPointer = input.Remove(PointerEventKind.Down, EventPhase.Bubble, pointer);
        bool removedText = input.Remove(EventPhase.Bubble, text);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(removedPointer);
        Assert.True(removedText);
        Assert.Equal(0, bytes);
        Assert.Same(Array.Empty<HandlerEntry>(), input.Handlers);
        Assert.Same(Array.Empty<TextHandlerEntry>(), input.TextHandlers);
    }

    private static long Allocated(Func<object> make)
    {
        _ = make();
        PerformanceAssert.EndBackgroundGc();
        long before = GC.GetAllocatedBytesForCurrentThread();
        object made = make();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(made);
        return bytes;
    }

    // A window of 200 x 100 logical pixels whose root holds the boxes placed in it, with its frames and input.
    private sealed class Scene
    {
        private readonly float _scale;

        public Scene(float scale = 1)
        {
            _scale = scale;
            Tree = new UiTree();
            Root = Tree.CreateNode(new LayoutStyle());
            Atlas = new GlyphAtlas(new NoGlyphs());
            Frames = new WindowFrames(Tree, Root, Target, Atlas, Scheduler, Gray);
            Input = new WindowInput(Tree, Frames, Platform);
        }

        public UiTree Tree { get; }

        public NodeHandle Root { get; }

        public GlyphAtlas Atlas { get; }

        public CountingTarget Target { get; } = new();

        public CountingScheduler Scheduler { get; } = new();

        public FakePlatform Platform { get; } = new();

        public WindowFrames Frames { get; }

        public WindowInput Input { get; }

        public static LayoutStyle At(float x, float y, float width, float height) =>
            new()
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
            };

        // A box at (x, y) of the parent's box, of the size given.
        public NodeHandle Place(NodeHandle parent, float x, float y, float width, float height) => Box(Tree, parent, At(x, y, width, height));

        // Lays out and draws: the first time by the resize, then by the frame the tree asked for.
        public void Draw()
        {
            if (Frames.PresentCount == 0)
            {
                Frames.Resize(new Size(200, 100), _scale);
            }
            else
            {
                Scheduler.Run();
            }
        }

        public bool Has(NodeHandle node, PseudoState state) => (Tree.Nodes.GetRef(node).Pseudo & state) != 0;

        public void Move(int x, int y, PointerButtons buttons = PointerButtons.None) =>
            Send(PointerInputKind.Move, x, y, PointerButton.None, buttons);

        public void Press(int x, int y, PointerButton button = PointerButton.Left) => Send(PointerInputKind.Down, x, y, button, Mask(button));

        public void Release(int x, int y, PointerButton button = PointerButton.Left) => Send(PointerInputKind.Up, x, y, button, PointerButtons.None);

        public void Send(PointerInputKind kind, int x, int y, PointerButton button, PointerButtons buttons) =>
            Input.Handle(new PointerInput(kind, x, y, button, buttons, KeyModifiers.None, 1, TimeSpan.Zero, PointerType.Mouse));

        private static PointerButtons Mask(PointerButton button) =>
            button switch
            {
                PointerButton.Left => PointerButtons.Left,
                PointerButton.Right => PointerButtons.Right,
                _ => PointerButtons.Middle,
            };
    }

    // Records what the input asked of the window.
    private sealed class FakePlatform : IPointerPlatform
    {
        public int Captures { get; private set; }

        public int Releases { get; private set; }

        public List<CursorKind> Cursors { get; } = [];

        public void Capture() => Captures++;

        public void ReleaseCapture() => Releases++;

        public void SetCursor(CursorKind cursor) => Cursors.Add(cursor);
    }
}
