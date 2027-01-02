using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The tooltip (row P02d2, design §13.1, "Tooltip") over a headless window of 800 × 600: when it shows and hides on the virtual
// clock, where it goes, that one shows at a time, that it pushes no focus scope and closes no sibling popup, and the long press. The
// anchors are 100 × 30 boxes and the tooltips' content 80 × 20 boxes. Time moves with Pump, which fires the timers that fall due.
public sealed class TooltipTests
{
    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    /// <summary>
    /// A tooltip shows 400 ms after the pointer came over its anchor, 20 px below the pointer, and the pointer's moves meanwhile
    /// carry where it shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 × 30 anchor at (0, 0) with a tooltip.
    ///
    /// Steps:
    /// - Move the pointer to (20, 10), then to (50, 15); pump 399 ms; read the popups; pump 1 ms; read the popups and the content's
    ///   top left.
    ///
    /// Expected:
    /// - None at 399 ms; one at 400 ms, its content at (50, 35).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_ShowsAfterTheDelay_BelowThePointer()
    {
        Element tip = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(100).Height(30).Tooltip(() => tip = Box().Width(80).Height(20)));
        _ = app.PumpAndSettle();

        app.Pointer.Move(20, 10);
        app.Pointer.Move(50, 15);
        app.Pump(399 * Ms);
        int early = app.Popups.Count;
        app.Pump(Ms);

        Assert.Equal(0, early);
        _ = Assert.Single(app.Popups);
        Assert.Equal(new Vector2(50, 35), TopLeft(app, tip));
    }

    /// <summary>
    /// A tooltip's handlers on its anchor take no press for the walk of the window's control areas (design §6.0.2, "Tooltip",
    /// decided in PR #1012's question 4): a title with a tooltip in a bar marked Drag still moves the window, and a press on the
    /// anchor still hides the tooltip.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 200 × 30 box marked <see cref="WindowControlArea.Drag"/> that holds a 100 × 30 anchor with a tooltip whose show delay is
    ///   0, and a 100 × 30 box with a press handler.
    ///
    /// Steps:
    /// - Ask the window's control area at (50, 15) and at (150, 15). Move the pointer to (50, 15) and pump 0 ms; press and release
    ///   there, and pump 0 ms.
    ///
    /// Expected:
    /// - Drag at (50, 15), the client area at (150, 15). One popup after the move, none after the press.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_InADragArea_TakesNoPress_AndAPressStillHidesIt()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                    Box().Width(100).Height(30).Tooltip(() => Box().Width(80).Height(20), new TooltipOptions { ShowDelay = TimeSpan.Zero }),
                    Box().Width(100).Height(30).On(PointerEventKind.Down, EventPhase.Bubble, static (in PointerEvent _) => { })
                )
                .Width(200)
                .Height(30)
                .WindowControlArea(WindowControlArea.Drag)
        );
        _ = app.PumpAndSettle();

        WindowControlArea? title = app.Input.HitTestWindowControl(50, 15);
        WindowControlArea? button = app.Input.HitTestWindowControl(150, 15);
        app.Pointer.Move(50, 15);
        app.Pump(TimeSpan.Zero);
        int shown = app.Popups.Count;
        app.Pointer.Click(50, 15);
        app.Pump(TimeSpan.Zero);
        _ = app.PumpAndSettle();

        Assert.Equal(WindowControlArea.Drag, title);
        Assert.Null(button);
        Assert.Equal(1, shown);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// A show delay of 0 shows the tooltip as the pointer comes over the anchor, with no time passing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 × 30 anchor at (0, 0) with a tooltip whose <see cref="TooltipOptions.ShowDelay"/> is 0.
    ///
    /// Steps:
    /// - Move the pointer to (50, 15); pump 0 ms.
    ///
    /// Expected:
    /// - One popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_ShowDelayZero_ShowsAtOnce()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box().Width(100).Height(30).Tooltip(() => Box().Width(80).Height(20), new TooltipOptions { ShowDelay = TimeSpan.Zero })
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pump(TimeSpan.Zero);

        _ = Assert.Single(app.Popups);
    }

    /// <summary>
    /// A tooltip hides 100 ms after the pointer left both its anchor and the tooltip; the pointer can move into the tooltip, and a
    /// tooltip does not hide with time.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 × 30 anchor at (0, 0) with a tooltip, shown with the pointer at (50, 15) (its content at (50, 35) to (130, 55)).
    ///
    /// Steps:
    /// - Pump 10 s. Move to (60, 40), into the tooltip, and pump 200 ms. Move to (300, 300), away from both; pump 99 ms; pump 1 ms.
    ///
    /// Expected:
    /// - Shown after 10 s and inside it; shown 99 ms after leaving; hidden at 100 ms.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_HidesAfterThePointerLeftBoth_AndTheTooltipTakesThePointer()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(100).Height(30).Tooltip(() => Box().Width(80).Height(20)));
        await Shown(app, 50, 15);
        var seen = new List<int>();

        app.Pump(TimeSpan.FromSeconds(10));
        seen.Add(app.Popups.Count);
        app.Pointer.Move(60, 40);
        app.Pump(200 * Ms);
        seen.Add(app.Popups.Count);
        app.Pointer.Move(300, 300);
        app.Pump(99 * Ms);
        seen.Add(app.Popups.Count);
        app.Pump(Ms);
        seen.Add(app.Popups.Count);

        Assert.Equal([1, 1, 1, 0], seen);
    }

    /// <summary>
    /// A press, a wheel over the anchor, and Esc each hide a tooltip at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 × 30 anchor at (0, 0) with a tooltip.
    ///
    /// Steps:
    /// - Three times, show it with the pointer at (50, 15); then press at (50, 15); a wheel at (50, 15); Esc. Pump 0 ms after each.
    ///
    /// Expected:
    /// - No popup after each.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_HidesOnAPress_AWheel_AndEsc()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(100).Height(30).Tooltip(() => Box().Width(80).Height(20)));
        var after = new List<int>();

        foreach (int way in new[] { 0, 1, 2 })
        {
            // Away first, past the 100 ms after a close that would show the next one at once.
            app.Pointer.Move(300, 300);
            app.Pump(200 * Ms);
            await Shown(app, 50, 15);
            if (way == 0)
            {
                app.Pointer.Down();
                app.Pointer.Up();
            }
            else if (way == 1)
            {
                Send(app, PointerInputKind.Wheel, 50, 15, PointerType.Mouse);
            }
            else
            {
                _ = app.Keyboard.Press(Key.Escape);
            }

            app.Pump(TimeSpan.Zero);
            after.Add(app.Popups.Count);
        }

        Assert.Equal([0, 0, 0], after);
    }

    /// <summary>
    /// One tooltip shows at a time: moving from a shown tooltip's anchor to another anchor shows the other at once, and an anchor
    /// entered within 100 ms of a close shows at once too; after that, the full delay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row of two 100 × 30 anchors, A at (0, 0) and B at (100, 0), each with a tooltip.
    ///
    /// Steps:
    /// - Show A's with the pointer at (50, 15). Move to (150, 15) over B; pump 0 ms. Move to (500, 500); pump 100 ms (B's hides);
    ///   move to (50, 15) within 100 ms; pump 0 ms. Move to (500, 500); pump 300 ms; move to (150, 15); pump 0 ms; pump 400 ms.
    ///
    /// Expected:
    /// - Over B: one popup, B's. Back over A within 100 ms: one, A's. After 300 ms away: none at once, B's after 400 ms.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltips_OneAtATime_AndTheNextShowsAtOnce()
    {
        Element a = default;
        Element b = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                Box().Width(100).Height(30).Tooltip(() => a = Box().Width(80).Height(20).TestId("a")),
                Box().Width(100).Height(30).Tooltip(() => b = Box().Width(80).Height(20).TestId("b"))
            )
        );
        await Shown(app, 50, 15);
        var seen = new List<string>();
        string Shown_() => string.Join(",", app.FindAll("a").Count > 0 ? "a" : string.Empty, app.FindAll("b").Count > 0 ? "b" : string.Empty);

        app.Pointer.Move(150, 15);
        app.Pump(TimeSpan.Zero);
        seen.Add(Shown_());
        app.Pointer.Move(500, 500);
        app.Pump(100 * Ms);
        app.Pointer.Move(50, 15);
        app.Pump(TimeSpan.Zero);
        seen.Add(Shown_());
        app.Pointer.Move(500, 500);
        app.Pump(300 * Ms);
        app.Pointer.Move(150, 15);
        app.Pump(TimeSpan.Zero);
        seen.Add(Shown_());
        app.Pump(400 * Ms);
        seen.Add(Shown_());

        Assert.Equal([",b", "a,", ",", ",b"], seen);
    }

    /// <summary>
    /// A placement given puts the tooltip against its anchor, not the pointer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 × 30 anchor at (0, 0) with a tooltip placed <see cref="PopupPlacement.Below"/>.
    ///
    /// Steps:
    /// - Show it with the pointer at (50, 15); read the content's top left.
    ///
    /// Expected:
    /// - (0, 30).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_WithAPlacement_GoesAgainstTheAnchor()
    {
        Element tip = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box().Width(100).Height(30).Tooltip(() => tip = Box().Width(80).Height(20), new TooltipOptions { Placement = PopupPlacement.Below })
        );
        await Shown(app, 50, 15);

        Assert.Equal(new Vector2(0, 30), TopLeft(app, tip));
    }

    /// <summary>
    /// A shown tooltip pushes no focus scope: Tab goes on in the window. It closes no sibling popup when it shows, and a popup that
    /// opens closes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column: a focusable 100 × 30 box, focused, with a tooltip and a closed menu of one item; and a focusable 100 × 30 box below.
    ///   The menu's item has a tooltip and a closed submenu of one item.
    ///
    /// Steps:
    /// - Show the first box's tooltip; press Tab and read the focus. Open the menu (its item focused) and read the popups. Open the
    ///   submenu with Right; show the item's tooltip with the pointer over the item; read the popups.
    ///
    /// Expected:
    /// - Tab focuses the second box. Opening the menu closes the tooltip: one popup. The item's tooltip keeps the submenu: three popups
    ///   (the menu, the submenu, the tooltip).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_PushesNoScope_ClosesNoSibling_AndAnOpeningPopupClosesIt()
    {
        var open = Signal.Create(false);
        Element first = default;
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                first = Box()
                    .Width(100)
                    .Height(30)
                    .Focusable()
                    .Tooltip(() => Box().Width(80).Height(20))
                    .Menu(open, () =>
                        SubmenuItem(Box().Width(200).Height(30), () => MenuItem(Box().Width(200).Height(30), () => { }))
                            .Tooltip(() => Box().Width(80).Height(20))
                    ),
                second = Box().Width(100).Height(30).Focusable()
            )
        );
        _ = app.Focus(first);
        await Shown(app, 50, 15);

        _ = app.Keyboard.Press(Key.Tab);
        bool tabbed = app.Tree.MainWindow.Focus.Focused == second.Node;
        _ = app.Focus(first);
        open.Set(true);
        _ = app.PumpAndSettle();
        int afterMenu = app.Popups.Count;
        _ = app.Keyboard.Press(Key.Right);
        _ = app.PumpAndSettle();

        // The menu's item is at (0, 30) to (200, 60); the pointer stays over it past the delay.
        app.Pointer.Move(100, 45);
        app.Pump(400 * Ms);
        app.Pump(TimeSpan.Zero);

        Assert.True(tabbed);
        Assert.Equal(1, afterMenu);
        Assert.Equal(3, app.Popups.Count);
    }

    /// <summary>
    /// A touch's long press shows the tooltip at once after 500 ms, and the release hides it; a touch that moves past 18 px shows
    /// none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 × 30 anchor at (0, 0) with a tooltip.
    ///
    /// Steps:
    /// - A touch down at (50, 15); pump 499 ms; pump 1 ms; read the popups; release; pump 0 ms. A touch down at (10, 15); move to
    ///   (40, 15); pump 600 ms; release.
    ///
    /// Expected:
    /// - None at 499 ms, one at 500 ms, none after the release. None for the touch that moved.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_LongPress_ShowsUntilTheRelease()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(100).Height(30).Tooltip(() => Box().Width(80).Height(20)));
        _ = app.PumpAndSettle();
        var seen = new List<int>();

        Send(app, PointerInputKind.Down, 50, 15, PointerType.Touch);
        app.Pump(499 * Ms);
        seen.Add(app.Popups.Count);
        app.Pump(Ms);
        seen.Add(app.Popups.Count);
        Send(app, PointerInputKind.Up, 50, 15, PointerType.Touch);
        app.Pump(TimeSpan.Zero);
        seen.Add(app.Popups.Count);
        Send(app, PointerInputKind.Down, 10, 15, PointerType.Touch);
        Send(app, PointerInputKind.Move, 40, 15, PointerType.Touch);
        app.Pump(600 * Ms);
        seen.Add(app.Popups.Count);
        Send(app, PointerInputKind.Up, 40, 15, PointerType.Touch);
        _ = app.PumpAndSettle();

        Assert.Equal([0, 1, 0, 0], seen);
    }

    /// <summary>
    /// A touch's long press of an anchor under a context menu opens the menu alone: the tooltip does not show, whether the menu is on
    /// the anchor or on an ancestor (design §7, "Gestures", decision 16).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 300 × 100 box at (0, 0) with a context menu that counts its openings holds a 100 × 30 anchor at (0, 0) with a tooltip and
    ///   a context menu of its own that counts too, and a 100 × 30 anchor at (0, 40) with a tooltip only.
    ///
    /// Steps:
    /// - For each anchor: a touch down at its middle; pump 600 ms; read the popups and the openings; release; Esc; settle.
    ///
    /// Expected:
    /// - Each long press opens one menu and never shows a tooltip: one popup each time, two openings in all, and no tooltip
    ///   made, also for a moment before the menu opens.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_UnderAContextMenu_GivesTheLongPressToTheMenu()
    {
        int opened = 0;
        int tips = 0;
        Element Tip()
        {
            tips++;
            return Box().Width(80).Height(20);
        }

        Element Panel()
        {
            opened++;
            return MenuItem(Box().Width(200).Height(30), static () => { });
        }

        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Box().Width(100).Height(30).Tooltip(Tip).ContextMenu(Panel), Box().Width(100).Height(30).Margin(0, 10, 0, 0).Tooltip(Tip))
                .Width(300)
                .Height(100)
                .ContextMenu(Panel)
        );
        _ = app.PumpAndSettle();
        var seen = new List<int>();

        foreach (int y in (int[])[15, 55])
        {
            Send(app, PointerInputKind.Down, 50, y, PointerType.Touch);
            app.Pump(600 * Ms);
            seen.Add(app.Popups.Count);
            Send(app, PointerInputKind.Up, 50, y, PointerType.Touch);
            _ = app.Keyboard.Press(Key.Escape);
            _ = app.PumpAndSettle();
        }

        Assert.Equal(("1 1", 2, 0), (string.Join(" ", seen), opened, tips));
    }

    /// <summary>
    /// A touch the window cancels (a scroll that takes it over, a capture lost) is no long press: the tooltip does not show later,
    /// and one the long press showed hides, as on the release.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 × 30 anchor at (0, 0) with a tooltip.
    ///
    /// Steps:
    /// - A touch down at (50, 15); pump 100 ms; the touch loses its capture; pump 600 ms; read the popups. A touch down at (50, 15);
    ///   pump 500 ms; read the popups; the touch loses its capture; pump 0 ms; read the popups.
    ///
    /// Expected:
    /// - None for the touch cancelled early; one at the long press, none after its cancel.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_TouchCancelled_EndsTheLongPress()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(100).Height(30).Tooltip(() => Box().Width(80).Height(20)));
        _ = app.PumpAndSettle();
        var seen = new List<int>();

        Send(app, PointerInputKind.Down, 50, 15, PointerType.Touch);
        app.Pump(100 * Ms);
        Send(app, PointerInputKind.CaptureLost, 50, 15, PointerType.Touch);
        app.Pump(600 * Ms);
        app.Pump(TimeSpan.Zero);
        seen.Add(app.Popups.Count);
        Send(app, PointerInputKind.Down, 50, 15, PointerType.Touch);
        app.Pump(500 * Ms);
        seen.Add(app.Popups.Count);
        Send(app, PointerInputKind.CaptureLost, 50, 15, PointerType.Touch);
        app.Pump(TimeSpan.Zero);
        _ = app.PumpAndSettle();
        seen.Add(app.Popups.Count);

        Assert.Equal([0, 1, 0], seen);
    }

    /// <summary>
    /// A touch's press on a shown tooltip hides it, and starts no long press that would show it again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 × 30 anchor at (0, 0) with a tooltip, shown with the mouse at (50, 15) (its content at (50, 35) to (130, 55)).
    ///
    /// Steps:
    /// - A touch down at (60, 40), on the tooltip; pump 0 ms; pump 600 ms; release.
    ///
    /// Expected:
    /// - No popup after the down, nor 600 ms later.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_TouchPressOnIt_HidesIt_AndShowsItNoMore()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(100).Height(30).Tooltip(() => Box().Width(80).Height(20)));
        await Shown(app, 50, 15);
        var seen = new List<int>();

        Send(app, PointerInputKind.Down, 60, 40, PointerType.Touch);
        app.Pump(TimeSpan.Zero);
        seen.Add(app.Popups.Count);
        app.Pump(600 * Ms);
        seen.Add(app.Popups.Count);
        Send(app, PointerInputKind.Up, 60, 40, PointerType.Touch);
        _ = app.PumpAndSettle();

        Assert.Equal([0, 0], seen);
    }

    /// <summary>
    /// A disabled anchor shows no tooltip.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A disabled 100 × 30 anchor at (0, 0) with a tooltip.
    ///
    /// Steps:
    /// - Move the pointer to (50, 15); pump 1 s.
    ///
    /// Expected:
    /// - No popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_OnADisabledAnchor_DoesNotShow()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box().Width(100).Height(30).Disabled().Tooltip(() => Box().Width(80).Height(20))
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pump(TimeSpan.FromSeconds(1));

        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// A tooltip shows its content in the frame provided under <see cref="Primitive.TooltipFrame"/> where it was declared, and as it
    /// is where none is provided (design §13.1, "Tooltip", "テーマの見た目"; Issue #1302's answer on the parts' tooltips).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of two anchors: one at (0, 0) with a tooltip, with no frame provided; and one at (0, 30) with a tooltip, declared
    ///   inside a frame that puts the content in a box with a padding of 4 and counts its calls.
    ///
    /// Steps:
    /// - Show the first tooltip; read its content's parent and the frame's calls. Move away and wait 1 s; show the second; read its
    ///   content's parent, that parent's parent, and the frame's calls.
    ///
    /// Expected:
    /// - The first content's parent is the tooltip's box (role ToolTip), and the frame was not called. The second content's parent
    ///   is the frame's box, whose parent is the tooltip's box, and the frame was called once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_ShowsTheContentInTheProvidedFrame_AndAsItIsWithoutOne()
    {
        Element plain = default;
        Element framed = default;
        Element frame = default;
        int calls = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box().Width(100).Height(30).Tooltip(() => plain = Box().Width(80).Height(20)),
                TooltipFrame.Provide(
                    content =>
                    {
                        calls++;
                        return frame = Box(content).Padding(4);
                    },
                    () => Box().Width(100).Height(30).Tooltip(() => framed = Box().Width(80).Height(20))
                )
            )
        );

        await Shown(app, 50, 15);
        SemanticsRole plainRole = RoleOf(app, app.Tree.Nodes.GetRef(plain.Node).Parent);
        int plainCalls = calls;
        app.Pointer.Move(300, 300);
        app.Pump(TimeSpan.FromSeconds(1));
        await Shown(app, 50, 45);
        NodeHandle framedParent = app.Tree.Nodes.GetRef(framed.Node).Parent;
        SemanticsRole frameRole = RoleOf(app, app.Tree.Nodes.GetRef(frame.Node).Parent);

        Assert.Equal((SemanticsRole.ToolTip, 0), (plainRole, plainCalls));
        Assert.Equal(frame.Node, framedParent);
        Assert.Equal((SemanticsRole.ToolTip, 1), (frameRole, calls));
    }

    // Moves the pointer to a point over an anchor and waits the delay, so that its tooltip shows.
    private static Task Shown(HeadlessApp app, int x, int y)
    {
        _ = app.PumpAndSettle();
        app.Pointer.Move(x, y);
        app.Pump(400 * Ms);
        app.Pump(TimeSpan.Zero);
        Assert.Single(app.Popups);
        return Task.CompletedTask;
    }

    private static SemanticsRole RoleOf(HeadlessApp app, NodeHandle node) => app.AccessibilityOf(new Element(app.Tree, node)).Role;

    // An input of a kind and a pointer type the headless pointer does not send (a touch, a wheel), at a point.
    private static void Send(HeadlessApp app, PointerInputKind kind, int x, int y, PointerType type)
    {
        // A touch holds the left button from its down to its up.
        bool held = type == PointerType.Touch && kind is PointerInputKind.Down or PointerInputKind.Move;
        app.Input.Handle(
            new PointerInput(
                kind,
                x,
                y,
                kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                held ? PointerButtons.Left : PointerButtons.None,
                KeyModifiers.None,
                kind == PointerInputKind.Down ? 1 : 0,
                app.Time.Elapsed,
                type,
                Delta: kind == PointerInputKind.Wheel ? new Vector2(0, 50) : default
            )
        );
    }

    /// <summary>
    /// A delay that ended while the pointer left does not end the next one: a timer's callback that waits for the window's thread
    /// does nothing to a delay that started after it (Issue #1191).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 × 30 anchor with a tooltip that shows after 400 ms, the pointer over it.
    ///
    /// Steps:
    /// - The timer rings on another thread at 400 ms. Before the window's thread runs what it posted, the pointer leaves the anchor
    ///   and comes back. Give the thread back, pump 399 ms, read the popups; pump 1 ms, read them.
    ///
    /// Expected:
    /// - None, then one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_TimerPostedBeforeTheDelayStartedAgain_DoesNotEndIt()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(100).Height(30).Tooltip(() => Box().Width(80).Height(20)));
        _ = app.PumpAndSettle();
        app.Pointer.Move(50, 15);

        RingOnAnotherThread(app, 400 * Ms);
        Deliver(app, PointerInputKind.Move, 500, 500);
        Deliver(app, PointerInputKind.Move, 50, 15);
        await Task.Yield();
        app.Pump(399 * Ms);
        int early = app.Popups.Count;
        app.Pump(Ms);

        Assert.Equal((0, 1), (early, app.Popups.Count));
    }

    /// <summary>
    /// A callback that comes less than a millisecond before the delay ends ends it: the system's timer counts whole milliseconds, and
    /// one set for the rest would ring at once, again and again (Issue #1191).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 × 30 anchor with a tooltip that shows after 400 ms, the pointer over it.
    ///
    /// Steps:
    /// - The timer rings on another thread at 400 ms. Before the window's thread runs what it posted, the pointer leaves the anchor
    ///   and comes back, and the clock goes on by 399.5 ms. Give the thread back, and read the popups.
    ///
    /// Expected:
    /// - One popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tooltip_CallbackLessThanAMillisecondEarly_EndsTheDelay()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(100).Height(30).Tooltip(() => Box().Width(80).Height(20)));
        _ = app.PumpAndSettle();
        app.Pointer.Move(50, 15);

        RingOnAnotherThread(app, 400 * Ms);
        Deliver(app, PointerInputKind.Move, 500, 500);
        Deliver(app, PointerInputKind.Move, 50, 15);
        RingOnAnotherThread(app, 399.5 * Ms);
        await Task.Yield();
        int seen = app.Popups.Count;
        _ = app.PumpAndSettle();

        Assert.Equal(1, seen);
    }

    // A mouse's input as the system's message queue gives it: the window's loop handles every message there before the work posted to
    // its thread.
    private static void Deliver(HeadlessApp app, PointerInputKind kind, int x, int y) =>
        app.Input.Handle(
            new PointerInput(
                kind,
                x,
                y,
                kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                kind == PointerInputKind.Down ? PointerButtons.Left : PointerButtons.None,
                KeyModifiers.None,
                kind == PointerInputKind.Down ? 1 : 0,
                app.Time.Elapsed,
                PointerType.Mouse
            )
        );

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

    private static Vector2 TopLeft(HeadlessApp app, Element element)
    {
        UiTree tree = app.Tree;
        Rect rect = tree.Nodes.GetRef(element.Node).Layout.Rect;
        var point = new Vector2(rect.X, rect.Y);
        for (NodeHandle parent = tree.Nodes.GetRef(element.Node).Parent; !parent.IsNone; parent = tree.Nodes.GetRef(parent).Parent)
        {
            Rect box = tree.Nodes.GetRef(parent).Layout.Rect;
            point += new Vector2(box.X, box.Y) - tree.ScrollOffsetOf(parent);
        }

        return point;
    }
}
