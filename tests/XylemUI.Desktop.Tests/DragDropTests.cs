using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// Drag and drop in the app and the explicit capture (row DD1, design §7, "Drag and drop") in a headless app.
public sealed class DragDropTests
{
    /// <summary>
    /// The drag's preview, drawn under the pointer, is hit by nothing: a move over a target after the preview's frame keeps the target,
    /// and the drop reaches it (PR #599's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A source 100 x 30 dragging "a" with a preview 80 x 30; a target 200 x 60 below it that takes strings and logs its drops.
    ///
    /// Steps:
    /// - Press the source 5 px from its top left, so that the preview lies under the pointer; move 10 px; move into the target and
    ///   settle, which draws the preview there; move 1 px within the target; read its drag-over state; release.
    ///
    /// Expected:
    /// - The target keeps the drag-over state, and its log holds "drop a".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_PreviewUnderThePointer_IsHitByNothing()
    {
        var drops = new List<string>();
        Element source = default;
        Element target = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                source = Box()
                    .Width(100)
                    .Height(30)
                    .DragSource(() => "a", new DragSourceOptions { Preview = () => Box().Width(80).Height(30).Background(Color.FromRgb(0x3366CC)) });
                target = Box()
                    .Width(200)
                    .Height(60)
                    .DropTarget(new DropTargetOptions<string> { Drop = (in DragEvent<string> e) => drops.Add($"drop {e.Value}") });
                return Column(source, target);
            },
            new HeadlessOptions { Width = 300, Height = 200 }
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(5, 5);
        app.Pointer.Down();
        app.Pointer.Move(15, 5);
        app.Pointer.Move(50, 60);
        _ = app.PumpAndSettle();
        app.Pointer.Move(51, 60);
        _ = app.PumpAndSettle();
        bool over = Has(app, target, PseudoState.DragOver);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.True(over);
        Assert.Equal(["drop a"], drops);
    }

    /// <summary>
    /// A mouse's press on a drag source starts a drag once it moves past the drag size (4 physical pixels here, Windows' default), not
    /// before; the target gets the enter, the moves, and the drop with the value and the effect; the source's end runs with the
    /// effect; the press gives no click.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A source box 100 x 30 that counts clicks and drags "a", logging its end; a target box 100 x 30 below it that takes strings
    ///   and logs each call with the value and the effect.
    ///
    /// Steps:
    /// - Move to the source's center and press; move 4 px right and read whether a drag runs; 5 px right and read it; move to the
    ///   target's center, then 1 px further; release.
    ///
    /// Expected:
    /// - No drag after 4 px, a drag after 5. The log: "enter a Move", "over a Move", "drop a Move", "ended Move". No click; no drag
    ///   after the release.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_StartsPastTheDragSize_DropsOnTheTarget_AndGivesNoClick()
    {
        var log = new List<string>();
        int clicks = 0;
        Element source = default;
        Element target = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            source = Box()
                .Width(100)
                .Height(30)
                .OnClick(() => clicks++)
                .DragSource(() => "a", new DragSourceOptions { Ended = effect => log.Add($"ended {effect}") });
            target = Box().Width(100).Height(30).DropTarget(Logging(log));
            return Column(source, target);
        });
        _ = app.PumpAndSettle();
        (int x, int y) = app.CenterOf(source);

        app.Pointer.Move(x, y);
        app.Pointer.Down();
        app.Pointer.Move(x + 4, y);
        bool afterFour = app.Input.Dragging;
        app.Pointer.Move(x + 5, y);
        bool afterFive = app.Input.Dragging;
        (int tx, int ty) = app.CenterOf(target);
        app.Pointer.Move(tx, ty);
        app.Pointer.Move(tx + 1, ty);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.False(afterFour);
        Assert.True(afterFive);
        Assert.Equal(["enter a Move", "over a Move", "drop a Move", "ended Move"], log);
        Assert.Equal(0, clicks);
        Assert.False(app.Input.Dragging);
    }

    /// <summary>
    /// The drop target is the innermost node, from the one hit up, that takes the value: one of another type, a disabled one, and one
    /// whose CanDrop is false are passed over for the one around them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A source dragging "a"; an outer target of strings holding four boxes in a row, 50 wide: a target of strings, a target of
    ///   integers, a disabled target of strings, and a target of strings whose CanDrop is false. Each logs its name on a drop.
    ///
    /// Steps:
    /// - Drag from the source to the center of each of the four boxes and release, one drag each.
    ///
    /// Expected:
    /// - "inner", "outer", "outer", "outer".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_TakesTheInnermostTargetThatTakesTheValue()
    {
        var drops = new List<string>();
        Element source = default;
        var boxes = new Element[4];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            source = Box().Width(100).Height(30).DragSource(() => "a");
            boxes[0] = Box().Width(50).Height(30).DropTarget(new DropTargetOptions<string> { Drop = (in DragEvent<string> _) => drops.Add("inner") });
            boxes[1] = Box().Width(50).Height(30).DropTarget(new DropTargetOptions<int> { Drop = (in DragEvent<int> _) => drops.Add("int") });
            boxes[2] = Box()
                .Width(50)
                .Height(30)
                .DropTarget(new DropTargetOptions<string> { Drop = (in DragEvent<string> _) => drops.Add("disabled") })
                .Disabled();
            boxes[3] = Box()
                .Width(50)
                .Height(30)
                .DropTarget(new DropTargetOptions<string> { CanDrop = _ => false, Drop = (in DragEvent<string> _) => drops.Add("refuses") });
            Element outer = Row(boxes).DropTarget(new DropTargetOptions<string> { Drop = (in DragEvent<string> _) => drops.Add("outer") });
            return Column(source, outer);
        });
        _ = app.PumpAndSettle();

        foreach (Element box in boxes)
        {
            DragTo(app, source, box);
        }

        Assert.Equal(["inner", "outer", "outer", "outer"], drops);
    }

    /// <summary>
    /// The effect is chosen from the effects both sides allow by the modifier keys: Control for Copy, Alt for Link, Move with neither;
    /// a change of the modifiers during the drag chooses again; a target that accepts none of the source's effects takes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A source dragging "a" that allows all three effects and logs its end; a target of strings that accepts all three and logs its
    ///   calls; a second source dragging "b" that allows Move alone, and a target beside the first that accepts Copy alone.
    ///
    /// Steps:
    /// - Drag from the first source to the target with Control, then with Alt. Drag again with no modifier, press Control over the
    ///   target, and release. Drag from the second source to the second target and release.
    ///
    /// Expected:
    /// - Drops with Copy and Link; then an over with Copy after the Control's down, and a drop with Copy. The second drag ends with
    ///   None and the second target gets nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_ChoosesTheEffectByTheModifiers_AndBothSides()
    {
        var log = new List<string>();
        Element all = default;
        Element moveOnly = default;
        Element target = default;
        Element copyOnly = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            DragEffects every = DragEffects.Copy | DragEffects.Move | DragEffects.Link;
            all = Box().Width(100).Height(30).DragSource(() => "a", new DragSourceOptions { Allowed = every, Ended = e => log.Add($"ended {e}") });
            moveOnly = Box().Width(100).Height(30).DragSource(() => "b", new DragSourceOptions { Ended = e => log.Add($"ended {e}") });
            target = Box().Width(100).Height(30).DropTarget(Logging(log));
            copyOnly = Box()
                .Width(100)
                .Height(30)
                .DropTarget(new DropTargetOptions<string> { Accepts = DragEffects.Copy, Drop = (in DragEvent<string> e) => log.Add("copy-only") });
            return Column(all, moveOnly, Row(target, copyOnly));
        });
        _ = app.PumpAndSettle();

        DragTo(app, all, target, KeyModifiers.Control);
        DragTo(app, all, target, KeyModifiers.Alt);
        log.Clear();
        Start(app, all);
        (int tx, int ty) = app.CenterOf(target);
        app.Pointer.Move(tx, ty);
        _ = app.Keyboard.Down(Key.LeftCtrl, KeyModifiers.Control);
        app.Pointer.Up(modifiers: KeyModifiers.Control);
        _ = app.Keyboard.Up(Key.LeftCtrl);
        _ = app.PumpAndSettle();
        List<string> modifierChange = [.. log];
        log.Clear();
        DragTo(app, moveOnly, copyOnly);

        Assert.Equal(["enter a Move", "over a Copy", "drop a Copy", "ended Copy"], modifierChange);
        Assert.Equal(["ended None"], log);
    }

    /// <summary>
    /// Esc, the window's deactivation, and a release over no target end the drag with no drop: the target gets a leave, the source its
    /// end with None, the target loses its drag-over state, and the preview closes; Esc is taken by the drag.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A source dragging "a" with a preview, logging its end; a target of strings that logs its calls and has a drag-over look.
    ///
    /// Steps:
    /// - Drag over the target, read the popups, the drag-over state, and <c>CanDispatch</c> of <c>popup::Dismiss</c>, press Esc and
    ///   read whether it was handled, release. Drag over
    ///   the target and deactivate the window, activate it, release. Drag to empty space and release.
    ///
    /// Expected:
    /// - One popup and the drag-over state during the drag, and no popup to dismiss: the preview is none; Esc handled; after each end: no popup, no drag-over state, no drag. The
    ///   log: "enter a Move", "leave a Move", "ended None" twice, then "ended None".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_EscDeactivationAndNoTarget_EndWithNone()
    {
        var log = new List<string>();
        Element source = default;
        Element target = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                source = Box()
                    .Width(100)
                    .Height(30)
                    .DragSource(() => "a", new DragSourceOptions { Preview = () => Box().Width(40).Height(10), Ended = e => log.Add($"ended {e}") });
                target = Box().Width(100).Height(30).DropTarget(Logging(log)).DragOver(new PaintStyle { Background = Color.FromRgb(0x336699) });
                return Column(source, target, Box().Width(100).Height(60));
            },
            new HeadlessOptions { Width = 300, Height = 200 }
        );
        _ = app.PumpAndSettle();
        (int tx, int ty) = app.CenterOf(target);

        Start(app, source);
        app.Pointer.Move(tx, ty);
        _ = app.PumpAndSettle();
        int popups = app.Popups.Count;
        bool over = Has(app, target, PseudoState.DragOver);
        bool canDismiss = source.CanDispatch(new PopupActions.Dismiss());
        bool escHandled = app.Keyboard.Press(Key.Escape);
        app.Pointer.Up();
        _ = app.PumpAndSettle();
        var afterEsc = (app.Popups.Count, Has(app, target, PseudoState.DragOver), app.Input.Dragging);

        Start(app, source);
        app.Pointer.Move(tx, ty);
        app.SetActive(false);
        app.SetActive(true);
        app.Pointer.Up();
        _ = app.PumpAndSettle();
        var afterDeactivation = (app.Popups.Count, Has(app, target, PseudoState.DragOver), app.Input.Dragging);

        Start(app, source);
        app.Pointer.Move(50, 150);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal((1, true, true), (popups, over, escHandled));
        Assert.False(canDismiss);
        Assert.Equal((0, false, false), afterEsc);
        Assert.Equal((0, false, false), afterDeactivation);
        Assert.Equal(["enter a Move", "leave a Move", "ended None", "enter a Move", "leave a Move", "ended None", "ended None"], log);
    }

    /// <summary>
    /// A touch starts a drag after a press held still for 500 ms; a touch that moves past 18 logical pixels first starts none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A source box 100 x 30 dragging "a"; a target of strings below it that logs its drops.
    ///
    /// Steps:
    /// - Touch the source; pump 499 ms and read whether a drag runs; pump 2 ms and read it; move the touch to the target and lift it.
    ///   Touch the source again, move it 19 px, pump 600 ms, read whether a drag runs, lift it.
    ///
    /// Expected:
    /// - No drag at 499 ms, a drag at 501; the target gets "a". No drag after the move past the slop.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_TouchStartsAfterTheLongPress_NotAfterAMove()
    {
        var drops = new List<string>();
        Element source = default;
        Element target = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            source = Box().Width(100).Height(30).DragSource(() => "a");
            target = Box().Width(100).Height(30).DropTarget(new DropTargetOptions<string> { Drop = (in DragEvent<string> e) => drops.Add(e.Value) });
            return Column(source, target);
        });
        _ = app.PumpAndSettle();
        (int x, int y) = app.CenterOf(source);
        (int tx, int ty) = app.CenterOf(target);

        Touch(app, PointerInputKind.Down, x, y);
        app.Pump(TimeSpan.FromMilliseconds(499));
        bool early = app.Input.Dragging;
        app.Pump(TimeSpan.FromMilliseconds(2));
        bool late = app.Input.Dragging;
        Touch(app, PointerInputKind.Move, tx, ty);
        Touch(app, PointerInputKind.Up, tx, ty);
        _ = app.PumpAndSettle();

        Touch(app, PointerInputKind.Down, x, y);
        Touch(app, PointerInputKind.Move, x + 19, y);
        app.Pump(TimeSpan.FromMilliseconds(600));
        bool moved = app.Input.Dragging;
        Touch(app, PointerInputKind.Up, x + 19, y);
        _ = app.PumpAndSettle();

        Assert.Equal((false, true, false), (early, late, moved));
        Assert.Equal(["a"], drops);
    }

    /// <summary>
    /// A touch that starts while the long press of the last one ends waits for its own: a timer's callback that waits for the
    /// window's thread does nothing to a press that started after it (Issue #1191).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A source 100 x 30 dragging "a", pressed by a touch.
    ///
    /// Steps:
    /// - The timer rings on another thread at 500 ms. Before the window's thread runs what it posted, lift the touch and press again.
    ///   Give the thread back, pump 499 ms, read whether a drag runs; pump 1 ms, read it.
    ///
    /// Expected:
    /// - No drag, then a drag.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_TimerPostedBeforeTheNextTouch_DoesNotStartIt()
    {
        Element source = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => source = Box().Width(100).Height(30).DragSource(() => "a"));
        _ = app.PumpAndSettle();
        (int x, int y) = app.CenterOf(source);
        Touch(app, PointerInputKind.Down, x, y);

        RingOnAnotherThread(app, TimeSpan.FromMilliseconds(500));
        Touch(app, PointerInputKind.Up, x, y);
        Touch(app, PointerInputKind.Down, x, y);
        await Task.Yield();
        app.Pump(TimeSpan.FromMilliseconds(499));
        bool early = app.Input.Dragging;
        app.Pump(TimeSpan.FromMilliseconds(1));
        bool late = app.Input.Dragging;
        Touch(app, PointerInputKind.Up, x, y);
        _ = app.PumpAndSettle();

        Assert.Equal((false, true), (early, late));
    }

    // Moves the clock as the system's timer does, on a thread that is not the window's: what is due posts itself to the window's
    // thread, and runs there when the test gives the thread back.
    private static void RingOnAnotherThread(HeadlessApp app, TimeSpan by)
    {
        SynchronizationContext? context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            app.Time.Advance(by);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }
    }

    /// <summary>
    /// A press a node inside the source stops starts no drag (a text field stops its own); a drag that starts takes the capture from
    /// the node pressed, which gets a cancel.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A source 200 x 60 dragging "a", holding a text field and a box 50 x 20 that logs the cancels it gets.
    ///
    /// Steps:
    /// - Press the field and move 20 px; read whether a drag runs; release. Press the box and move 20 px; read whether a drag runs and
    ///   the box's cancels; release.
    ///
    /// Expected:
    /// - No drag from the field; a drag from the box, which got one cancel.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_NotFromAFieldInside_AndTheNodePressedGetsACancel()
    {
        int cancels = 0;
        Element field = default;
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            field = TextField(Signal.Create("text")).Width(100);
            box = Box().Width(50).Height(20).On(PointerEventKind.Cancel, EventPhase.Bubble, (in PointerEvent _) => cancels++);
            return Column(field, box).Width(200).Height(60).DragSource(() => "a");
        });
        _ = app.PumpAndSettle();

        (int fx, int fy) = app.CenterOf(field);
        app.Pointer.Move(fx, fy);
        app.Pointer.Down();
        app.Pointer.Move(fx + 20, fy);
        bool fromField = app.Input.Dragging;
        app.Pointer.Up();
        (int bx, int by) = app.CenterOf(box);
        app.Pointer.Move(bx, by);
        app.Pointer.Down();
        app.Pointer.Move(bx + 20, by);
        bool fromBox = app.Input.Dragging;
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal((false, true, 1), (fromField, fromBox, cancels));
    }

    /// <summary>
    /// A drag that starts inside a selection area ends the area's selection by the press: the area's text under the drag is not
    /// selected while it moves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A selection area holding a source 200 x 30 with the text "abcd", dragging "a", and the text "efgh" below it.
    ///
    /// Steps:
    /// - Press the source's text and move 10 px; move to the second text; read its selection; release.
    ///
    /// Expected:
    /// - A drag runs, and the second text has no selection.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_InsideASelectionArea_EndsTheAreasSelection()
    {
        Element source = default;
        Element below = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                source = Box(Elements.Text("abcd")).Width(200).Height(30).DragSource(() => "a");
                below = Elements.Text("efgh");
                return SelectionArea(Column(source, below));
            },
            new HeadlessOptions { Width = 300, Height = 200 }
        );
        _ = app.PumpAndSettle();

        Start(app, source);
        (int x, int y) = app.CenterOf(below);
        app.Pointer.Move(x + 5, y);
        _ = app.PumpAndSettle();
        bool dragging = app.Input.Dragging;
        bool selected = app.Tree.Nodes.GetRef(below.Node).Text!.Selection is { IsEmpty: false };
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.True(dragging);
        Assert.False(selected);
    }

    /// <summary>
    /// A touch that drags a value does not scroll the container it is in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll view 200 x 150 holding a column 1,000 tall of a source 200 x 30 dragging "a" and a filler.
    ///
    /// Steps:
    /// - Touch the source and hold it 500 ms; move the touch 40 px up and 40 px down, inside the view; read the offset; lift it.
    ///
    /// Expected:
    /// - A drag runs, and the offset is 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_ByTouch_DoesNotScroll()
    {
        Element source = default;
        Element view = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                source = Box().Width(200).Height(30).DragSource(() => "a");
                view = ScrollView(Column(Box().Width(200).Height(60), source, Box().Width(200).Height(910))).Width(200).Height(150);
                return Column(view);
            },
            new HeadlessOptions { Width = 300, Height = 300 }
        );
        _ = app.PumpAndSettle();
        (int x, int y) = app.CenterOf(source);

        Touch(app, PointerInputKind.Down, x, y);
        app.Pump(TimeSpan.FromMilliseconds(501));
        bool dragging = app.Input.Dragging;
        Touch(app, PointerInputKind.Move, x, y - 40);
        Touch(app, PointerInputKind.Move, x, y + 40);
        _ = app.PumpAndSettle();
        float offset = app.Tree.ScrollOffsetOf(view.Node).Y;
        Touch(app, PointerInputKind.Up, x, y + 40);
        _ = app.PumpAndSettle();

        Assert.True(dragging);
        Assert.Equal(0, offset);
    }

    /// <summary>
    /// A handler moves the pointer's capture with <see cref="PointerEvent.Capture"/>: the moves then route from the new node, the old
    /// one gets a cancel, and null releases it; the capture ends with the release.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Box a, whose down moves the capture to box b; box b logs its moves, and on its second move releases the capture; box a logs
    ///   its cancels and moves. Both 50 x 30, side by side.
    ///
    /// Steps:
    /// - Press a; move within a three times; release.
    ///
    /// Expected:
    /// - a got one cancel; b got two moves, and a the third (the capture released goes back to the node hit).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Capture_MovesTheRoute_CancelsTheOld_AndNullReleases()
    {
        var log = new List<string>();
        Element a = default;
        Element b = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            int bMoves = 0;
            b = Box()
                .Width(50)
                .Height(30)
                .On(PointerEventKind.Move, EventPhase.Bubble, (in PointerEvent e) =>
                {
                    log.Add("b move");
                    if (++bMoves == 2)
                    {
                        e.Capture(null);
                    }
                });
            Element captureTo = b;
            a = Box()
                .Width(50)
                .Height(30)
                .On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) => e.Capture(captureTo))
                .On(PointerEventKind.Cancel, EventPhase.Bubble, (in PointerEvent _) => log.Add("a cancel"))
                .On(PointerEventKind.Move, EventPhase.Bubble, (in PointerEvent _) => log.Add("a move"));
            return Row(a, b);
        });
        _ = app.PumpAndSettle();
        (int x, int y) = app.CenterOf(a);

        app.Pointer.Move(x, y);
        log.Clear();
        app.Pointer.Down();
        app.Pointer.Move(x + 1, y);
        app.Pointer.Move(x + 2, y);
        app.Pointer.Move(x + 3, y);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(["a cancel", "b move", "b move", "a move"], log);
    }

    /// <summary>
    /// While the drag's preview is past the bottom of a scroll container last under the pointer, the container scrolls by the
    /// overscroll, at most 20 logical pixels, times 50 a second, and stops when it is back inside.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll view 200 x 100 holding a column 1,000 tall of a source 200 x 30 dragging "a" and a filler. The window is 300 x 300.
    ///
    /// Steps:
    /// - Start a drag; move into the scroll view, then 50 px below it; pump 100 ms in frames of 10 ms; read the offset. Move back
    ///   inside; pump 100 ms; read the offset again; release.
    ///
    /// Expected:
    /// - The first offset about 20 × 50 × 0.09 s (one frame starts the clock): between 80 and 100; the second the same as the first.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_AtTheEdge_ScrollsTheContainer_AndStopsInside()
    {
        Element source = default;
        Element view = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                source = Box().Width(200).Height(30).DragSource(() => "a");
                view = ScrollView(Column(source, Box().Width(200).Height(970))).Width(200).Height(100);
                return Column(view);
            },
            new HeadlessOptions { Width = 300, Height = 300 }
        );
        _ = app.PumpAndSettle();

        Start(app, source);
        app.Pointer.Move(100, 50);
        app.Pointer.Move(100, 150);
        for (int i = 0; i < 10; i++)
        {
            app.Pump(TimeSpan.FromMilliseconds(10));
        }

        float scrolled = app.Tree.ScrollOffsetOf(view.Node).Y;
        app.Pointer.Move(100, 50);
        for (int i = 0; i < 10; i++)
        {
            app.Pump(TimeSpan.FromMilliseconds(10));
        }

        float after = app.Tree.ScrollOffsetOf(view.Node).Y;
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.InRange(scrolled, 80, 100);
        Assert.Equal(scrolled, after);
    }

    /// <summary>
    /// A drag past the right edge of a box that scrolls across scrolls it on that axis alone, at the same speed as down.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 100 x 100 whose width scrolls, holding a row 1,000 wide of a source 30 x 100 dragging "a" and a filler (it scrolls 900).
    ///   The window is 300 x 300.
    ///
    /// Steps:
    /// - Start a drag; move into the box, then 50 px right of it; pump 100 ms in frames of 10 ms; read the offset; release.
    ///
    /// Expected:
    /// - x between 80 and 100 (20 × 50 × 0.09 s, as down), y 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_PastTheRightEdge_ScrollsAcross()
    {
        Element source = default;
        Element view = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                source = Box().Width(30).Height(100).DragSource(() => "a");
                view = Box(Row(source, Box().Width(970).Height(100)).Width(1000)).Overflow(Overflow.Scroll, Overflow.Visible).Width(100).Height(100);
                return Column(view);
            },
            new HeadlessOptions { Width = 300, Height = 300 }
        );
        _ = app.PumpAndSettle();

        Start(app, source);
        app.Pointer.Move(50, 50);
        app.Pointer.Move(150, 50);
        for (int i = 0; i < 10; i++)
        {
            app.Pump(TimeSpan.FromMilliseconds(10));
        }

        Vector2 scrolled = app.Tree.ScrollOffsetOf(view.Node);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.InRange(scrolled.X, 80, 100);
        Assert.Equal(0, scrolled.Y);
    }

    /// <summary>
    /// A drag past a corner of a box that scrolls on both axes scrolls it on both at once, each by its own distance past the edge.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 100 x 100 whose width and height scroll, holding a box 1,000 x 1,000 whose first child is a source 30 x 30 dragging "a"
    ///   (it scrolls 900 on each axis). The window is 300 x 300.
    ///
    /// Steps:
    /// - Start a drag; move into the box, then 50 px right of it and 50 px below it; pump 100 ms in frames of 10 ms; read the offset;
    ///   release.
    ///
    /// Expected:
    /// - x and y both between 80 and 100.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_PastACorner_ScrollsBothAxes()
    {
        Element source = default;
        Element view = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                source = Box().Width(30).Height(30).DragSource(() => "a");
                view = Box(Column(source).Width(1000).Height(1000)).Overflow(Overflow.Scroll, Overflow.Scroll).Width(100).Height(100);
                return Column(view);
            },
            new HeadlessOptions { Width = 300, Height = 300 }
        );
        _ = app.PumpAndSettle();

        Start(app, source);
        app.Pointer.Move(50, 50);
        app.Pointer.Move(150, 150);
        for (int i = 0; i < 10; i++)
        {
            app.Pump(TimeSpan.FromMilliseconds(10));
        }

        Vector2 scrolled = app.Tree.ScrollOffsetOf(view.Node);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.InRange(scrolled.X, 80, 100);
        Assert.InRange(scrolled.Y, 80, 100);
    }

    /// <summary>
    /// A drag past the edges of nested boxes that scroll moves the innermost box under the pointer's last hit alone: at its end it
    /// stops, and the outer box, which could still scroll, is not moved (design §7, "The edge's scroll": not passed to the outer box).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An outer scroll view 200 x 100 holding a column of an inner scroll view 200 x 50 and a filler 200 x 250 (the outer scrolls
    ///   200). The inner one holds a column 500 tall of a filler 470 and a source 200 x 30 dragging "a" (it scrolls 450), scrolled to
    ///   its end, where the source shows. The window is 300 x 300.
    ///
    /// Steps:
    /// - Start a drag on the source; move 50 px below the outer view; pump 100 ms in frames of 10 ms; read both offsets; release.
    ///
    /// Expected:
    /// - The inner offset 450 and the outer 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_PastNestedBoxes_MovesTheInnermostAlone()
    {
        Element source = default;
        Element inner = default;
        Element outer = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                source = Box().Width(200).Height(30).DragSource(() => "a");
                inner = ScrollView(Column(Box().Width(200).Height(470), source)).Width(200).Height(50);
                outer = ScrollView(Column(inner, Box().Width(200).Height(250))).Width(200).Height(100);
                return Column(outer);
            },
            new HeadlessOptions { Width = 300, Height = 300 }
        );
        _ = app.PumpAndSettle();
        app.Tree.ScrollStateFor(inner.Node).ScrollTo(new Vector2(0, 450));
        _ = app.PumpAndSettle();

        Start(app, source);
        app.Pointer.Move(100, 150);
        for (int i = 0; i < 10; i++)
        {
            app.Pump(TimeSpan.FromMilliseconds(10));
        }

        (float Inner, float Outer) scrolled = (app.Tree.ScrollOffsetOf(inner.Node).Y, app.Tree.ScrollOffsetOf(outer.Node).Y);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal((450f, 0f), scrolled);
    }

    /// <summary>
    /// A drag held past the edge scrolls the container to its end and then asks for no more frames, as Flutter's auto-scroller stops
    /// (Issue #1241): the frames settle while the button is still down.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll view 200 x 100 holding a column 1,000 tall of a source 200 x 30 dragging "a" and a filler (it scrolls 900). The
    ///   window is 300 x 300.
    ///
    /// Steps:
    /// - Start a drag; move into the scroll view, then 50 px below it; settle, the button still down; read the offset; release.
    ///
    /// Expected:
    /// - The settle ends (no frame is left after the scroll reached its end), and the offset is 900.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_HeldPastTheEdge_StopsAskingForFrames_AtTheEnd()
    {
        Element source = default;
        Element view = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                source = Box().Width(200).Height(30).DragSource(() => "a");
                view = ScrollView(Column(source, Box().Width(200).Height(970))).Width(200).Height(100);
                return Column(view);
            },
            new HeadlessOptions { Width = 300, Height = 300 }
        );
        _ = app.PumpAndSettle();

        Start(app, source);
        app.Pointer.Move(100, 50);
        app.Pointer.Move(100, 150);
        _ = app.PumpAndSettle();
        float scrolled = app.Tree.ScrollOffsetOf(view.Node).Y;
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(900, scrolled, 0.01f);
    }

    /// <summary>
    /// A drag stopped at the end of a container starts scrolling again when the pointer goes past the other edge (the move starts the
    /// clock again, Issue #1241), and the drag then ends once: the drop reaches the target, the end runs once, and the drag-over state
    /// goes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 300 x 50 above a scroll view 200 x 100 (at y 50) holding a column 1,000 tall of a source 200 x 30 dragging "a" and a
    ///   filler (it scrolls 900). The window's column is a drop target of strings that logs its drops, and the source logs its ends.
    ///   The window is 300 x 300.
    ///
    /// Steps:
    /// - Start a drag; move into the view, then 50 px below it; settle, the button down; read the offset. Move 40 px above the view
    ///   (y 10); pump 100 ms in frames of 10 ms; read the offset. Release; settle; read the log and the target's drag-over state.
    ///
    /// Expected:
    /// - 900; then less than 900 (the scroll started again toward the start); the log "drop a", "ended Move"; no drag-over state.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_StoppedAtTheEnd_StartsAgainPastTheOtherEdge_AndEndsOnce()
    {
        var log = new List<string>();
        Element source = default;
        Element view = default;
        Element root = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                source = Box().Width(200).Height(30).DragSource(() => "a", new DragSourceOptions { Ended = effect => log.Add($"ended {effect}") });
                view = ScrollView(Column(source, Box().Width(200).Height(970))).Width(200).Height(100);
                root = Column(Box().Width(300).Height(50), view)
                    .DropTarget(new DropTargetOptions<string> { Drop = (in DragEvent<string> e) => log.Add($"drop {e.Value}") });
                return root;
            },
            new HeadlessOptions { Width = 300, Height = 300 }
        );
        _ = app.PumpAndSettle();

        Start(app, source);
        app.Pointer.Move(100, 100);
        app.Pointer.Move(100, 200);
        _ = app.PumpAndSettle();
        float atEnd = app.Tree.ScrollOffsetOf(view.Node).Y;
        app.Pointer.Move(100, 10);
        for (int i = 0; i < 10; i++)
        {
            app.Pump(TimeSpan.FromMilliseconds(10));
        }

        float back = app.Tree.ScrollOffsetOf(view.Node).Y;
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(900, atEnd, 0.01f);
        Assert.True(back < 900, $"The scroll did not start again: {back}.");
        Assert.Equal(["drop a", "ended Move"], log);
        Assert.False(Has(app, root, PseudoState.DragOver));
    }

    /// <summary>
    /// A frame at the same time as the one before moves nothing and keeps the edge's scroll going: the next frame moves by the time
    /// since the last frame that moved.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scroll view of the test of the edge's scroll (200 x 100, a column 1,000 tall). The window is 300 x 300.
    ///
    /// Steps:
    /// - Start a drag; move into the view, then 50 px below it (20 past the edge at most); pump 10 ms (the clock starts); pump 0;
    ///   pump 10 ms; read the offset; release.
    ///
    /// Expected:
    /// - 10 (20 × 50 a second × 10 ms): the frame of 0 did not stop the scroll.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_AFrameAtTheSameTime_KeepsTheEdgeScrollGoing()
    {
        Element source = default;
        Element view = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                source = Box().Width(200).Height(30).DragSource(() => "a");
                view = ScrollView(Column(source, Box().Width(200).Height(970))).Width(200).Height(100);
                return Column(view);
            },
            new HeadlessOptions { Width = 300, Height = 300 }
        );
        _ = app.PumpAndSettle();

        Start(app, source);
        app.Pointer.Move(100, 50);
        app.Pointer.Move(100, 150);
        app.Pump(TimeSpan.FromMilliseconds(10));
        app.Pump(TimeSpan.Zero);
        app.Pump(TimeSpan.FromMilliseconds(10));
        float scrolled = app.Tree.ScrollOffsetOf(view.Node).Y;
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(10, scrolled, 0.01f);
    }

    /// <summary>
    /// The drag goes on when its source leaves the tree, and its end still runs; the drop reaches the target.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A source dragging "a" in a Show of a signal, logging its end; a target of strings that logs its drops.
    ///
    /// Steps:
    /// - Start a drag; set the signal false and settle; move to the target; release.
    ///
    /// Expected:
    /// - The log: "drop a", "ended Move".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_GoesOnWhenTheSourceLeaves()
    {
        var log = new List<string>();
        var shown = Signal.Create(true);
        Element source = default;
        Element target = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            target = Box()
                .Width(100)
                .Height(30)
                .DropTarget(new DropTargetOptions<string> { Drop = (in DragEvent<string> e) => log.Add($"drop {e.Value}") });
            return Column(
                target,
                Show(shown, () =>
                    source = Box().Width(100).Height(30).DragSource(() => "a", new DragSourceOptions { Ended = e => log.Add($"ended {e}") })
                )
            );
        });
        _ = app.PumpAndSettle();

        Start(app, source);
        shown.Set(false);
        _ = app.PumpAndSettle();
        (int tx, int ty) = app.CenterOf(target);
        app.Pointer.Move(tx, ty);
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(["drop a", "ended Move"], log);
    }

    /// <summary>
    /// A drag from the OS comes in as a drag of the app (design §7, "Drag and drop", "From the OS"): files reach a target of
    /// <see cref="DroppedFiles"/>, text a target of <see cref="DroppedText"/>, with the enter, the moves, the leave, and the drop; the
    /// effect comes back to the OS: Copy with no key or Control, Move with Shift, Link with Control and Shift, so that a plain drop
    /// never tells the OS's source to remove its data (PR #603's review); while a drag of the app runs, a drag from the OS takes
    /// nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A target of files and a target of text, side by side, 100 x 30, each logging its calls; a source dragging "a".
    ///
    /// Steps:
    /// - Enter with files over the files' target with all three effects allowed; move within it with Shift, then with Control and
    ///   Shift, then with Control; drop with Control. Enter with text over the files' target, move over the text's target, leave.
    ///   Start a drag of the app, and enter with files over the files' target; end it.
    ///
    /// Expected:
    /// - The effects: Copy, Move, Link, Copy, Copy; None, then Copy over the text's target; None while the app's drag runs. The log:
    ///   the files' enter, three overs, and drop with the path; the text's enter and leave with the text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task External_DragFromTheOs_ReachesTheTargets()
    {
        var log = new List<string>();
        Element filesTarget = default;
        Element textTarget = default;
        Element source = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            filesTarget = Box()
                .Width(100)
                .Height(30)
                .DropTarget(
                    new DropTargetOptions<DroppedFiles>
                    {
                        Enter = (in DragEvent<DroppedFiles> e) => log.Add($"files enter {e.Value.Paths[0]}"),
                        Over = (in DragEvent<DroppedFiles> e) => log.Add($"files over {e.Value.Paths[0]}"),
                        Drop = (in DragEvent<DroppedFiles> e) => log.Add($"files drop {e.Value.Paths[0]}"),
                    }
                );
            textTarget = Box()
                .Width(100)
                .Height(30)
                .DropTarget(
                    new DropTargetOptions<DroppedText>
                    {
                        Enter = (in DragEvent<DroppedText> e) => log.Add($"text enter {e.Value.Text}"),
                        Leave = (in DragEvent<DroppedText> e) => log.Add($"text leave {e.Value.Text}"),
                        Drop = (in DragEvent<DroppedText> _) => { },
                    }
                );
            source = Box().Width(100).Height(30).DragSource(() => "a");
            return Column(Row(filesTarget, textTarget), source);
        });
        _ = app.PumpAndSettle();
        (int fx, int fy) = app.CenterOf(filesTarget);
        (int tx, int ty) = app.CenterOf(textTarget);
        DragEffects both = DragEffects.Copy | DragEffects.Move | DragEffects.Link;

        var effects = new List<DragEffects>
        {
            app.Input.DropEnter(new DroppedFiles([@"C:\x"]), fx, fy, both, KeyModifiers.None),
            app.Input.DropOver(fx + 1, fy, KeyModifiers.Shift),
            app.Input.DropOver(fx + 2, fy, KeyModifiers.Control | KeyModifiers.Shift),
            app.Input.DropOver(fx + 3, fy, KeyModifiers.Control),
            app.Input.Drop(fx + 3, fy, KeyModifiers.Control),
            app.Input.DropEnter(new DroppedText("t"), fx, fy, both, KeyModifiers.None),
            app.Input.DropOver(tx, ty, KeyModifiers.None),
        };
        app.Input.DropLeave();
        Start(app, source);
        effects.Add(app.Input.DropEnter(new DroppedFiles([@"C:\x"]), fx, fy, both, KeyModifiers.None));
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(
            [
                DragEffects.Copy,
                DragEffects.Move,
                DragEffects.Link,
                DragEffects.Copy,
                DragEffects.Copy,
                DragEffects.None,
                DragEffects.Copy,
                DragEffects.None,
            ],
            effects
        );
        Assert.Equal(
            [@"files enter C:\x", @"files over C:\x", @"files over C:\x", @"files over C:\x", @"files drop C:\x", "text enter t", "text leave t"],
            log
        );
    }

    /// <summary>
    /// A drag that leaves the window is handed to the OS when its source gives what the value is outside the app: the target gets a
    /// leave, the preview closes, and the source's end runs with the effect the OS's drop chose. A source with nothing for the OS
    /// keeps the drag in the app, and is asked once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A source dragging "a" with a preview, whose External gives one file and logs each call, logging its end; a second source
    ///   whose External gives nothing and counts its calls; a target of strings that logs its calls. The OS's drop chooses Copy.
    ///
    /// Steps:
    /// - Drag the first source over the target, then 10 px left of the window. Drag the second source left of the window, twice;
    ///   read whether its drag runs; release.
    ///
    /// Expected:
    /// - One drag handed to the OS, with the file and Move allowed; the log: "enter", "leave" (nothing is hit outside the window),
    ///   "external", "ended Copy"; no popup and no drag after it. The second drag runs on, and its External was asked once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task External_DragLeavingTheWindow_IsHandedToTheOs()
    {
        var log = new List<string>();
        int asked = 0;
        Element first = default;
        Element second = default;
        Element target = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            first = Box()
                .Width(100)
                .Height(30)
                .DragSource(
                    () => "a",
                    new DragSourceOptions
                    {
                        Preview = () => Box().Width(20).Height(10),
                        External = () =>
                        {
                            log.Add("external");
                            return new ExternalDragData([@"C:\a.txt"], null);
                        },
                        Ended = e => log.Add($"ended {e}"),
                    }
                );
            second = Box()
                .Width(100)
                .Height(30)
                .DragSource(
                    () => "b",
                    new DragSourceOptions
                    {
                        External = () =>
                        {
                            asked++;
                            return null;
                        },
                    }
                );
            target = Box()
                .Width(100)
                .Height(30)
                .DropTarget(
                    new DropTargetOptions<string>
                    {
                        Enter = (in DragEvent<string> _) => log.Add("enter"),
                        Leave = (in DragEvent<string> _) => log.Add("leave"),
                        Drop = (in DragEvent<string> _) => log.Add("drop"),
                    }
                );
            return Column(first, second, target);
        });
        _ = app.PumpAndSettle();
        app.Platform.ExternalEffect = DragEffects.Copy;

        Start(app, first);
        (int tx, int ty) = app.CenterOf(target);
        app.Pointer.Move(tx, ty);
        app.Pointer.Move(-10, ty);
        _ = app.PumpAndSettle();
        var afterFirst = (app.Popups.Count, app.Input.Dragging);

        Start(app, second);
        app.Pointer.Move(-10, 40);
        app.Pointer.Move(-20, 40);
        bool secondRuns = app.Input.Dragging;
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        (ExternalDragData data, DragEffects allowed) = Assert.Single(app.Platform.ExternalDrags);
        Assert.Equal([@"C:\a.txt"], data.Files);
        Assert.Equal(DragEffects.Move, allowed);
        Assert.Equal(["enter", "leave", "external", "ended Copy"], log);
        Assert.Equal((0, false), afterFirst);
        Assert.True(secondRuns);
        Assert.Equal(1, asked);
    }

    /// <summary>
    /// A release at a place that no move went to does what the move and the release do: within the drag size it is a click; past it the
    /// drag starts and drops there; a running drag released outside the window is not handed to the OS (Issue #2279).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A source box 100 x 30 that counts clicks, drags "a", and gives a file to the OS; a target box 100 x 30 below it that logs.
    ///
    /// Steps:
    /// - Press the source's center; release 4 px right. Press it; release at the target's center. Press it; move 10 px right; release at
    ///   (-10, 40), outside the window.
    ///
    /// Expected:
    /// - One click and no log. The target's enter and drop, and the end with Move; no click. The end with None; the OS is given no drag.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_ReleasedWhereNoMoveWent_EndsThere()
    {
        var log = new List<string>();
        Element source = default;
        Element target = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            source = Box()
                .Width(100)
                .Height(30)
                .OnClick(() => log.Add("click"))
                .DragSource(
                    () => "a",
                    new DragSourceOptions { External = () => new ExternalDragData([@"C:\a.txt"], null), Ended = effect => log.Add($"ended {effect}") }
                );
            target = Box().Width(100).Height(30).DropTarget(Logging(log));
            return Column(source, target);
        });
        _ = app.PumpAndSettle();
        app.Platform.ExternalEffect = DragEffects.Copy;
        (int x, int y) = app.CenterOf(source);
        (int tx, int ty) = app.CenterOf(target);

        Press(4);
        Press(tx - x, ty - y);
        Start(app, source);
        ReleaseAt(app, -10, 40);
        _ = app.PumpAndSettle();

        Assert.Equal(["click", "|", "enter a Move", "drop a Move", "ended Move", "|", "ended None"], log);
        Assert.Empty(app.Platform.ExternalDrags);
        Assert.False(app.Input.Dragging);

        void Press(int right, int down = 0)
        {
            app.Pointer.Move(x, y);
            app.Pointer.Down();
            ReleaseAt(app, x + right, y + down);
            _ = app.PumpAndSettle();
            log.Add("|");
        }
    }

    // Releases the left button at a place that no move went to.
    private static void ReleaseAt(HeadlessApp app, int x, int y) =>
        app.Input.Handle(
            new PointerInput(
                PointerInputKind.Up,
                x,
                y,
                PointerButton.Left,
                PointerButtons.None,
                KeyModifiers.None,
                1,
                app.Time.Elapsed,
                PointerType.Mouse
            )
        );

    private static DropTargetOptions<string> Logging(List<string> log) =>
        new()
        {
            Enter = (in DragEvent<string> e) => log.Add($"enter {e.Value} {e.Effect}"),
            Over = (in DragEvent<string> e) => log.Add($"over {e.Value} {e.Effect}"),
            Leave = (in DragEvent<string> e) => log.Add($"leave {e.Value} {e.Effect}"),
            Drop = (in DragEvent<string> e) => log.Add($"drop {e.Value} {e.Effect}"),
        };

    private static bool Has(HeadlessApp app, Element element, PseudoState state) => (app.Tree.Nodes.GetRef(element.Node).Pseudo & state) != 0;

    // Presses the source's center and moves 10 px right, past the drag size.
    private static void Start(HeadlessApp app, Element source, KeyModifiers modifiers = KeyModifiers.None)
    {
        (int x, int y) = app.CenterOf(source);
        app.Pointer.Move(x, y, modifiers);
        app.Pointer.Down(modifiers: modifiers);
        app.Pointer.Move(x + 10, y, modifiers);
        Assert.True(app.Input.Dragging);
    }

    // A whole drag from a source to a target's center, released there.
    private static void DragTo(HeadlessApp app, Element source, Element target, KeyModifiers modifiers = KeyModifiers.None)
    {
        Start(app, source, modifiers);
        (int x, int y) = app.CenterOf(target);
        app.Pointer.Move(x, y, modifiers);
        app.Pointer.Up(modifiers: modifiers);
        _ = app.PumpAndSettle();
    }

    private static void Touch(HeadlessApp app, PointerInputKind kind, int x, int y) =>
        app.Input.Handle(
            new PointerInput(
                kind,
                x,
                y,
                kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                kind == PointerInputKind.Up ? PointerButtons.None : PointerButtons.Left,
                KeyModifiers.None,
                1,
                app.Time.Elapsed,
                PointerType.Touch,
                PointerId: 1
            )
        );
}
