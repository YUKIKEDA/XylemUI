using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The pointer over a native view (row NV1, design §5.0.6, "ポインタ"): which node is hit where the view hides its siblings, what the view is told
// and in which coordinates, that nothing around it gets the input, its cursor, and a drag from outside the app (row WV1). The view records
// what it is given.
[Collection(UiThreadGroup.Name)]
public sealed class NativeViewPointerTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);

    /// <summary>
    /// A point where a view is seen hits the view's node, the view drawn last first, also where a sibling drawn after it has a region; a point
    /// outside the view, or cut off by a clip around it, hits the regions as before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list: view A at (10, 10, 40 x 40); view B at (30, 10, 40 x 40) in a clip (0, 0, 60 x 100); a region R at (0, 0, 100 x 100)
    ///   drawn last.
    ///
    /// Steps:
    /// - Test (20, 20), (40, 20), (65, 20), and (5, 5).
    ///
    /// Expected:
    /// - A; B, which is drawn after A; R, where the clip cuts B off; R, outside both.
    /// </remarks>
    [Fact]
    public void HitTest_ViewsBeforeTheRegionsDrawnOverThem() =>
        ui.Invoke(() =>
        {
            (NodeHandle a, NodeHandle b, NodeHandle region) = Nodes();
            var list = new DisplayList();
            list.Reset();
            list.NativeView(new Recorder(), 10, 10, 40, 40, a);
            list.PushClip(0, 0, 60, 100, default);
            list.NativeView(new Recorder(), 30, 10, 40, 40, b);
            list.Pop();
            list.HitRegion(region, 0, 0, 100, 100, default);

            Assert.Equal([a, b, region, region], [list.HitTest(20, 20), list.HitTest(40, 20), list.HitTest(65, 20), list.HitTest(5, 5)]);
        });

    /// <summary>
    /// A view is hit where the compositor shows it: a clip that cuts out does not open a hole in it, a clip to a path cuts it to
    /// the box around the path, and one with no opacity, in a subtree that takes no pointer, or with no node is passed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Six display lists, each with a region R at (0, 0, 100 x 100) and then a view at (10, 10, 40 x 40): inside a clip that cuts out the
    ///   view's box; inside a clip to a triangle whose box holds the point and which does not; inside one whose box does not hold it either;
    ///   inside an opacity of 0; written while the hits are suppressed; written with no node.
    ///
    /// Steps:
    /// - Test (20, 20) in each.
    ///
    /// Expected:
    /// - The view's node in the first two; R in the others.
    /// </remarks>
    [Fact]
    public void HitTest_ViewThatIsSeen() =>
        ui.Invoke(() =>
        {
            (NodeHandle view, _, NodeHandle region) = Nodes();

            NodeHandle[] hits =
            [
                Hit(list =>
                {
                    list.PushClipOut(10, 10, 40, 40, default);
                    list.NativeView(new Recorder(), 10, 10, 40, 40, view);
                    list.Pop();
                }),
                Hit(list => InTriangle(list, 30)),
                Hit(list => InTriangle(list, 15)),
                Hit(list =>
                {
                    list.PushOpacity(0);
                    list.NativeView(new Recorder(), 10, 10, 40, 40, view);
                    list.Pop();
                }),
                Hit(list =>
                {
                    list.HitsSuppressed = true;
                    list.NativeView(new Recorder(), 10, 10, 40, 40, view);
                }),
                Hit(list => list.NativeView(new Recorder(), 10, 10, 40, 40)),
            ];

            Assert.Equal([view, view, region, region, region, region], hits);

            void InTriangle(DisplayList list, float side)
            {
                list.PushClip(new PathBuilder().MoveTo(0, 0).LineTo(side, 0).LineTo(0, side).Close().Build());
                list.NativeView(new Recorder(), 10, 10, 40, 40, view);
                list.Pop();
            }

            NodeHandle Hit(Action<DisplayList> draw)
            {
                var list = new DisplayList();
                list.Reset();
                list.HitRegion(region, 0, 0, 100, 100, default);
                draw(list);
                return list.HitTest(20, 20);
            }
        });

    /// <summary>
    /// A press, its moves, and its release go to the view, in the box's physical pixels before the transforms around it, and to no bubble handler
    /// of the view's node and its ancestors; their capture handlers run first, and one that stops a press keeps it, and its release, from the view.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Scale 2. A parent at (10, 10, 100 x 80), drawn twice as large from its top left, holds the view's node at (5, 5, 40 x 30). The parent and the
    ///   node log their downs in both phases and their clicks.
    ///
    /// Steps:
    /// - Press at the pixel (60, 50), move to (64, 50), release there. Then have the parent's capture handler stop the down, press and release at
    ///   (60, 50).
    ///
    /// Expected:
    /// - The node is at the pixel 20 + 2 × 10 = 40, so the pixel's center 60.5 is (60.5 − 40) / 2 = 10.25 across and (50.5 − 40) / 2 = 5.25 down. The view
    ///   gets a down and an up with the left button and a move at 12.25. The log has the two capture handlers alone, and no click.
    /// - After the stop the view gets the move to (60, 50) and no down and no up.
    /// </remarks>
    [Fact]
    public void Press_GoesToTheViewInItsBox_AndToNothingAroundIt() =>
        ui.Invoke(() =>
        {
            var scene = new Scene(scale: 2);
            NodeHandle parent = Box(scene.Tree, scene.Root, At(10, 10, 100, 80));
            scene.Tree.SetTransform(parent, Matrix3x2.CreateScale(2) * Matrix3x2.CreateTranslation(50, 40));
            var view = new Recorder();
            NodeHandle node = scene.Place(parent, 5, 5, 40, 30, view);
            var log = new List<string>();
            bool stop = false;
            foreach ((NodeHandle on, string name) in new[] { (parent, "parent"), (node, "node") })
            {
                scene.Tree.AddPointerHandler(on, PointerEventKind.Down, EventPhase.Capture, (in PointerEvent e) =>
                {
                    log.Add(name);
                    if (stop)
                    {
                        e.StopPropagation();
                    }
                });
                scene.Tree.AddPointerHandler(on, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => log.Add(name + " bubble"));
                scene.Tree.AddPointerHandler(on, PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent _) => log.Add(name + " click"));
            }

            scene.Draw();
            Vector2 origin = Vector2.Transform(new Vector2(60.5f, 50.5f), scene.ToBox(node));

            scene.Send(PointerInputKind.Down, 60, 50, PointerButton.Left, PointerButtons.Left);
            scene.Send(PointerInputKind.Move, 64, 50, PointerButton.None, PointerButtons.Left);
            scene.Send(PointerInputKind.Up, 64, 50, PointerButton.Left, PointerButtons.None);
            List<(PointerInputKind, Vector2)> told = view.Take();
            string[] first = [.. log];
            log.Clear();
            stop = true;
            scene.Send(PointerInputKind.Down, 60, 50, PointerButton.Left, PointerButtons.Left);
            scene.Send(PointerInputKind.Up, 60, 50, PointerButton.Left, PointerButtons.None);

            Assert.Equal(new Vector2(10.25f, 5.25f), origin);
            Assert.Equal(
                [
                    (PointerInputKind.Down, origin),
                    (PointerInputKind.Move, origin + new Vector2(2, 0)),
                    (PointerInputKind.Up, origin + new Vector2(2, 0)),
                ],
                told
            );
            Assert.Equal(["parent", "node"], first);
            Assert.Equal(["parent"], log);
            Assert.Empty(view.Take());
        });

    /// <summary>
    /// The view hears that the pointer left once no press holds it, and a press that loses its capture as such.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A view at (10, 10, 40 x 40).
    ///
    /// Steps:
    /// - Move to (20, 20) and to (100, 20). Press the right button at (20, 20), move to (100, 20), release there. Press the left button at
    ///   (20, 20), lose the capture, release; then the mouse leaves the window.
    ///
    /// Expected:
    /// - A move and a leave. A down, the move and the up outside the box, and then the leave. A down, the capture lost, nothing for the release,
    ///   and the leave.
    /// </remarks>
    [Fact]
    public void Leave_WaitsForThePress() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var view = new Recorder();
            _ = scene.Place(scene.Root, 10, 10, 40, 40, view);
            scene.Draw();

            scene.Move(20, 20);
            scene.Move(100, 20);
            PointerInputKind[] hovered = view.Kinds();
            scene.Send(PointerInputKind.Down, 20, 20, PointerButton.Right, PointerButtons.Right);
            scene.Send(PointerInputKind.Move, 100, 20, PointerButton.None, PointerButtons.Right);
            scene.Send(PointerInputKind.Up, 100, 20, PointerButton.Right, PointerButtons.None);
            PointerInputKind[] pressed = view.Kinds();
            scene.Send(PointerInputKind.Down, 20, 20, PointerButton.Left, PointerButtons.Left);
            scene.Send(PointerInputKind.CaptureLost, 0, 0, PointerButton.None, PointerButtons.None);
            scene.Send(PointerInputKind.Up, 20, 20, PointerButton.Left, PointerButtons.None);
            scene.Send(PointerInputKind.Leave, 0, 0, PointerButton.None, PointerButtons.None);
            PointerInputKind[] lost = view.Kinds();

            Assert.Equal([PointerInputKind.Move, PointerInputKind.Leave], hovered);
            Assert.Equal([PointerInputKind.Down, PointerInputKind.Move, PointerInputKind.Up, PointerInputKind.Leave], pressed);
            Assert.Equal([PointerInputKind.Down, PointerInputKind.CaptureLost, PointerInputKind.Leave], lost);
        });

    /// <summary>
    /// A press the view was told of ends for it also when a capture handler around it stops the release or the cancel: it hears that the capture
    /// is lost, and is not left pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A view at (10, 10, 40 x 40) whose parent's capture handlers stop the ups and the cancels.
    ///
    /// Steps:
    /// - Press at (20, 20) and release there. Press again and lose the capture. Move to (100, 20).
    ///
    /// Expected:
    /// - A down and a capture lost, two times; then a leave alone.
    /// </remarks>
    [Fact]
    public void StoppedRelease_EndsThePressOfTheView() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var view = new Recorder();
            _ = scene.Place(scene.Root, 10, 10, 40, 40, view);
            foreach (PointerEventKind kind in new[] { PointerEventKind.Up, PointerEventKind.Cancel })
            {
                scene.Tree.AddPointerHandler(scene.Root, kind, EventPhase.Capture, (in PointerEvent e) => e.StopPropagation());
            }

            scene.Draw();

            scene.Send(PointerInputKind.Down, 20, 20, PointerButton.Left, PointerButtons.Left);
            scene.Send(PointerInputKind.Up, 20, 20, PointerButton.Left, PointerButtons.None);
            PointerInputKind[] released = view.Kinds();
            scene.Send(PointerInputKind.Down, 20, 20, PointerButton.Left, PointerButtons.Left);
            scene.Send(PointerInputKind.CaptureLost, 0, 0, PointerButton.None, PointerButtons.None);
            PointerInputKind[] canceled = view.Kinds();
            scene.Move(100, 20);
            PointerInputKind[] left = view.Kinds();

            Assert.Equal([PointerInputKind.Down, PointerInputKind.CaptureLost], released);
            Assert.Equal([PointerInputKind.Down, PointerInputKind.CaptureLost], canceled);
            Assert.Equal([PointerInputKind.Leave], left);
        });

    /// <summary>
    /// A view that a frame takes from under a pointer at rest hears the leave; one that is no longer drawn during a press keeps the pointer until the
    /// release, where its box was last; and one whose node is removed during a press hears that the press is lost.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A view at (10, 10, 40 x 40) that can stop being drawn.
    ///
    /// Steps:
    /// - Move to (20, 20); draw a frame without the view. Draw it again, press at (20, 20), draw a frame without it, move to (30, 20), and release. Draw
    ///   it again, press, and remove the node; move to (21, 20).
    ///
    /// Expected:
    /// - A move and a leave. A down, a move, an up, and a leave. A down, the capture lost, and a leave.
    /// </remarks>
    [Fact]
    public void ViewThatIsGone_HearsTheEndOfThePointer() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var view = new Recorder();
            NodeHandle node = scene.Place(scene.Root, 10, 10, 40, 40, view);
            scene.Draw();

            scene.Move(20, 20);
            scene.Show(node, view, shown: false);
            PointerInputKind[] atRest = view.Kinds();
            scene.Show(node, view, shown: true);
            scene.Send(PointerInputKind.Down, 20, 20, PointerButton.Left, PointerButtons.Left);
            scene.Show(node, view, shown: false);
            scene.Send(PointerInputKind.Move, 30, 20, PointerButton.None, PointerButtons.Left);
            scene.Send(PointerInputKind.Up, 30, 20, PointerButton.Left, PointerButtons.None);
            PointerInputKind[] pressed = view.Kinds();
            scene.Show(node, view, shown: true);
            scene.Send(PointerInputKind.Down, 20, 20, PointerButton.Left, PointerButtons.Left);
            scene.Tree.Remove(node);
            scene.Move(21, 20);
            PointerInputKind[] removed = view.Kinds();

            Assert.Equal([PointerInputKind.Move, PointerInputKind.Leave], atRest);
            Assert.Equal([PointerInputKind.Down, PointerInputKind.Move, PointerInputKind.Up, PointerInputKind.Leave], pressed);
            Assert.Equal([PointerInputKind.Down, PointerInputKind.CaptureLost, PointerInputKind.Leave], removed);
        });

    /// <summary>
    /// A wheel over a view, and a finger dragged on it, go to the view and scroll nothing around it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll container (0, 0, 200 x 100) with content 1,000 high holds a view at (10, 10, 100 x 60). The platform's wheel turned −240.
    ///
    /// Steps:
    /// - Turn the wheel over the view by 100 logical pixels. Put a finger down at (20, 60), move it up by 40 pixels in two moves, and lift it. Turn the
    ///   wheel at (150, 50), beside the view.
    ///
    /// Expected:
    /// - The view gets the wheel with −240, and the finger's down, moves, up, and leave. The container is at 0 until the last step, and at 100 after it.
    /// </remarks>
    [Fact]
    public void WheelAndFinger_OverTheView_ScrollNothingAroundIt() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle container = Box(scene.Tree, scene.Root, At(0, 0, 200, 100) with { OverflowY = Overflow.Scroll });
            NodeHandle content = Box(scene.Tree, container, new LayoutStyle { Width = Length.Px(200), Height = Length.Px(1_000) });
            var view = new Recorder();
            _ = scene.Place(content, 10, 10, 100, 60, view);
            scene.Draw();
            scene.Platform.WheelDelta = -240;

            scene.Wheel(20, 20, 100);
            int wheel = view.WheelDelta;
            PointerInputKind[] wheeled = view.Kinds();
            scene.Touch(PointerInputKind.Down, 20, 60);
            scene.Touch(PointerInputKind.Move, 20, 40);
            scene.Touch(PointerInputKind.Move, 20, 20);
            scene.Touch(PointerInputKind.Up, 20, 20);
            scene.Touch(PointerInputKind.Leave, 20, 20);
            PointerInputKind[] touched = view.Kinds();
            float before = scene.Tree.ScrollStateFor(container).OffsetValue.Y;
            scene.Wheel(150, 50, 100);
            float after = scene.Tree.ScrollStateFor(container).OffsetValue.Y;

            Assert.Equal(-240, wheel);
            Assert.Equal([PointerInputKind.Wheel], wheeled.Where(kind => kind != PointerInputKind.Leave));
            Assert.Equal([PointerInputKind.Down, PointerInputKind.Move, PointerInputKind.Move, PointerInputKind.Up, PointerInputKind.Leave], touched);
            Assert.Equal((0, 100), (before, after));
        });

    /// <summary>
    /// A popup takes the pointer from a view under it, and a view inside the popup takes it from the popup's own regions.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 200 x 100 window with view A over the whole window; an anchor 10 x 10 at the top left whose popup below is 100 x 60, holds view B on its left
    ///   half, and blocks the pointer.
    ///
    /// Steps:
    /// - Open the popup and run the frame; move to (80, 30), the popup's right half; to (20, 30), its left half; and to (150, 90).
    ///
    /// Expected:
    /// - Nothing for A and B; a move for B alone; a leave for B and a move for A.
    /// </remarks>
    [Fact]
    public void Popup_IsBeforeTheViewUnderIt_AndItsOwnViewFirst() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var under = new Recorder();
            _ = scene.Place(scene.Root, 0, 0, 200, 100, under);
            var inside = new Recorder();
            var open = Signal.Create(false);
            scene.Mount(() =>
                Box()
                    .Width(10)
                    .Height(10)
                    .Popup(
                        open,
                        () =>
                            Box(Box().Width(50).Height(60).Draw((context, box) => context.NativeView(inside, box.X, box.Y, box.Width, box.Height)))
                                .Width(100)
                                .Height(60)
                                .BlocksPointer(),
                        new PopupOptions { Placement = PopupPlacement.Below }
                    )
            );
            open.Set(true);
            scene.Draw();

            scene.Move(80, 30);
            (PointerInputKind[], PointerInputKind[]) right = (under.Kinds(), inside.Kinds());
            scene.Move(20, 30);
            (PointerInputKind[], PointerInputKind[]) left = (under.Kinds(), inside.Kinds());
            scene.Move(150, 90);
            (PointerInputKind[], PointerInputKind[]) beside = (under.Kinds(), inside.Kinds());

            Assert.Empty(right.Item1);
            Assert.Empty(right.Item2);
            Assert.Empty(left.Item1);
            Assert.Equal([PointerInputKind.Move], left.Item2);
            Assert.Equal([PointerInputKind.Move], beside.Item1);
            Assert.Equal([PointerInputKind.Leave], beside.Item2);
        });

    /// <summary>
    /// Over a view that has a cursor of its own the platform shows it, a change of it at once, and the cursor of the nodes again past the view or
    /// when the view has none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A view at (10, 10, 40 x 40) with cursor 7, in a root whose cursor is the hand.
    ///
    /// Steps:
    /// - Move to (20, 20) and (21, 20); change the cursor to 8 and tell the window; move to (100, 20); move back; change the cursor to 0 and tell.
    ///
    /// Expected:
    /// - 7 once, 8, the hand, 8, the hand.
    /// </remarks>
    [Fact]
    public void Cursor_IsTheViewsOwn() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            scene.Tree.SetCursor(scene.Root, CursorKind.Hand);
            var view = new Recorder { Cursor = 7 };
            _ = scene.Place(scene.Root, 10, 10, 40, 40, view);
            scene.Draw();

            scene.Move(20, 20);
            scene.Move(21, 20);
            view.Cursor = 8;
            scene.Tree.MainWindow.NativeCursorChanged!();
            scene.Move(100, 20);
            scene.Move(20, 20);
            view.Cursor = 0;
            scene.Tree.MainWindow.NativeCursorChanged!();

            Assert.Equal(["7", "8", "Hand", "8", "Hand"], scene.Platform.Cursors);
        });

    /// <summary>
    /// A drag from outside the app goes to the view in front at its point, with the OS's data, in the view's box (design §5.0.6,
    /// "OS からのドロップ"): the view hears that it came and left as the point crosses its edge, the effect is one the source allows, and no view
    /// is left with the drag after the drop.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A view at (10, 10, 40 x 40) that answers Copy and Link.
    ///
    /// Steps:
    /// - Give the drag, with data 5 and Copy and Move allowed: over (20, 20) and (21, 20); over (100, 20); over (30, 30); a drop at (30, 30);
    ///   the leave.
    /// - Give a second drag: over (30, 30); a drop at (100, 20), outside the view.
    ///
    /// Expected:
    /// - Copy twice, none, Copy twice, none; Copy, none.
    /// - The view is told: an enter with the data at (10.5, 10.5); a move with no data at (11.5, 10.5); a leave; an enter at (20.5, 20.5); a
    ///   drop with the data there; of the second drag, an enter and a leave, and no drop: a drop outside the view is not the view's.
    /// </remarks>
    [Fact]
    public void OsDrag_GoesToTheViewUnderIt() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var view = new Recorder();
            _ = scene.Place(scene.Root, 10, 10, 40, 40, view);
            scene.Draw();
            const DragEffects Allowed = DragEffects.Copy | DragEffects.Move;

            DragEffects?[] effects =
            [
                scene.Input.DropOnNativeView(NativeViewDropKind.Over, 5, 1, 20, 20, Allowed),
                scene.Input.DropOnNativeView(NativeViewDropKind.Over, 5, 1, 21, 20, Allowed),
                scene.Input.DropOnNativeView(NativeViewDropKind.Over, 5, 1, 100, 20, Allowed),
                scene.Input.DropOnNativeView(NativeViewDropKind.Over, 5, 1, 30, 30, Allowed),
                scene.Input.DropOnNativeView(NativeViewDropKind.Drop, 5, 0, 30, 30, Allowed),
                scene.Input.DropOnNativeView(NativeViewDropKind.Leave, 5, 0, 0, 0, DragEffects.None),
                scene.Input.DropOnNativeView(NativeViewDropKind.Over, 6, 0, 30, 30, Allowed),
                scene.Input.DropOnNativeView(NativeViewDropKind.Drop, 6, 0, 100, 20, Allowed),
            ];

            Assert.Equal([DragEffects.Copy, DragEffects.Copy, null, DragEffects.Copy, DragEffects.Copy, null, DragEffects.Copy, null], effects);
            Assert.Equal(
                [
                    (NativeViewDropKind.Enter, (nint)5, new Vector2(10.5f, 10.5f)),
                    (NativeViewDropKind.Over, 0, new Vector2(11.5f, 10.5f)),
                    (NativeViewDropKind.Leave, 0, Vector2.Zero),
                    (NativeViewDropKind.Enter, 5, new Vector2(20.5f, 20.5f)),
                    (NativeViewDropKind.Drop, 5, new Vector2(20.5f, 20.5f)),
                    (NativeViewDropKind.Enter, 6, new Vector2(20.5f, 20.5f)),
                    (NativeViewDropKind.Leave, 0, Vector2.Zero),
                ],
                view.Drops
            );
        });

    /// <summary>
    /// A view inside a title bar takes its presses: the OS's hit test gives the client area over it, and the platform is told that a view is there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (0, 0, 200 x 40) marked as the title bar holds a view at (10, 10, 40 x 20).
    ///
    /// Steps:
    /// - Ask for the window control area and for a native view at (20, 20) and at (100, 20).
    ///
    /// Expected:
    /// - No area and a view; the title bar and no view.
    /// </remarks>
    [Fact]
    public void TitleBar_DoesNotMoveTheWindowOverTheView() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle bar = Box(scene.Tree, scene.Root, At(0, 0, 200, 40));
            scene.Tree.SetWindowControlArea(bar, WindowControlArea.Drag);
            _ = scene.Place(bar, 10, 10, 40, 20, new Recorder());
            scene.Draw();

            Assert.Null(scene.Input.HitTestWindowControl(20, 20));
            Assert.True(scene.Input.IsOverNativeView(20, 20));
            Assert.Equal(WindowControlArea.Drag, scene.Input.HitTestWindowControl(100, 20));
            Assert.False(scene.Input.IsOverNativeView(100, 20));
        });

    /// <summary>
    /// The inputs over a view allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A view at (10, 10, 40 x 40) that counts its inputs.
    ///
    /// Steps:
    /// - 1,000 times: move over it, press, release, turn the wheel, and move away.
    ///
    /// Expected:
    /// - 0 bytes.
    /// </remarks>
    [Fact]
    public void Inputs_DoNotAllocate() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var view = new Recorder { Keeps = false };
            _ = scene.Place(scene.Root, 10, 10, 40, 40, view);
            scene.Draw();

            _ = PerformanceAssert.DoesNotAllocate(1_000, _ =>
            {
                scene.Move(20, 20);
                scene.Send(PointerInputKind.Down, 20, 20, PointerButton.Left, PointerButtons.Left);
                scene.Send(PointerInputKind.Up, 20, 20, PointerButton.Left, PointerButtons.None);
                scene.Wheel(20, 20, 100);
                scene.Move(100, 20);
            });

            Assert.True(view.Count >= 5_000, $"{view.Count} inputs");
        });

    private static (NodeHandle First, NodeHandle Second, NodeHandle Third) Nodes()
    {
        var tree = new UiTree();
        return (tree.CreateNode(new LayoutStyle()), tree.CreateNode(new LayoutStyle()), tree.CreateNode(new LayoutStyle()));
    }

    private static LayoutStyle At(float x, float y, float width, float height) =>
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

    // A window of 200 x 100 logical pixels, whose views are nodes with a draw function that places the view in the node's box.
    private sealed class Scene
    {
        private readonly float _scale;

        public Scene(float scale = 1)
        {
            _scale = scale;
            Root = Tree.CreateNode(new LayoutStyle { Width = Length.Px(200), Height = Length.Px(100) });
            Frames = new WindowFrames(Tree, Root, new CountingTarget(), new GlyphAtlas(new NoGlyphs()), Scheduler, Gray);
            Input = new WindowInput(Tree, Frames, Platform);
        }

        public UiTree Tree { get; } = new();

        public NodeHandle Root { get; }

        public CountingScheduler Scheduler { get; } = new();

        public FakePlatform Platform { get; } = new();

        public WindowFrames Frames { get; }

        public WindowInput Input { get; }

        public NodeHandle Place(NodeHandle parent, float x, float y, float width, float height, INativeView view)
        {
            NodeHandle node = Box(Tree, parent, At(x, y, width, height));
            Tree.SetDraw(node, DrawOf(view));
            return node;
        }

        public void Mount(Func<Element> element)
        {
            UiWindow.Current = Tree.MainWindow;
            try
            {
                _ = Scope.Create(() => Tree.AppendChild(Root, element().Node));
            }
            finally
            {
                UiWindow.Current = null;
            }
        }

        public void Show(NodeHandle node, INativeView view, bool shown)
        {
            Tree.SetDraw(node, shown ? DrawOf(view) : null);
            Draw();
        }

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

        public Matrix3x2 ToBox(NodeHandle node)
        {
            Assert.NotNull(Frames.FindNativeView(node, out Matrix3x2 toBox));
            return toBox;
        }

        public void Move(int x, int y) => Send(PointerInputKind.Move, x, y, PointerButton.None, PointerButtons.None);

        public void Send(PointerInputKind kind, int x, int y, PointerButton button, PointerButtons buttons) =>
            Input.Handle(new PointerInput(kind, x, y, button, buttons, KeyModifiers.None, 1, TimeSpan.Zero, PointerType.Mouse));

        public void Wheel(int x, int y, float down) =>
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
                    new Vector2(0, down)
                )
            );

        public void Touch(PointerInputKind kind, int x, int y) =>
            Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                    kind is PointerInputKind.Down or PointerInputKind.Move ? PointerButtons.Left : PointerButtons.None,
                    KeyModifiers.None,
                    1,
                    TimeSpan.Zero,
                    PointerType.Touch,
                    PointerId: 1
                )
            );

        private static DrawFunc DrawOf(INativeView view) => (context, box) => context.NativeView(view, box.X, box.Y, box.Width, box.Height);
    }

    private sealed class Recorder : INativeView
    {
        private readonly List<NativeViewPointer> _told = [];

        public bool IsOpaque => true;

        public nint Cursor { get; set; }

        public bool Keeps { get; init; } = true;

        public int Count { get; private set; }

        public int WheelDelta { get; private set; }

        public void Attached(nint layer, INativeViewSite site) { }

        public void Resized(int width, int height) { }

        public void Detached() { }

        public void Refused() { }

        public List<(NativeViewDropKind Kind, nint Data, Vector2 Position)> Drops { get; } = [];

        public DragEffects Drop(in NativeViewDrop drop)
        {
            Drops.Add((drop.Kind, drop.Data, drop.Position));
            return DragEffects.Copy | DragEffects.Link;
        }

        public void Pointer(in NativeViewPointer pointer)
        {
            Count++;
            WheelDelta = pointer.WheelDelta;
            if (Keeps)
            {
                _told.Add(pointer);
            }
        }

        // What it was told since the last call.
        public List<(PointerInputKind Kind, Vector2 Position)> Take()
        {
            List<(PointerInputKind, Vector2)> told = [.. _told.Select(pointer => (pointer.Kind, pointer.Position))];
            _told.Clear();
            return told;
        }

        public PointerInputKind[] Kinds() => [.. Take().Select(told => told.Kind)];
    }

    // Records the cursors shown: a name, or the OS cursor's number.
    private sealed class FakePlatform : IPointerPlatform
    {
        public int WheelDelta { get; set; }

        public List<string> Cursors { get; } = [];

        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) => Cursors.Add(cursor.ToString());

        public void SetNativeCursor(nint cursor) => Cursors.Add(cursor.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}
