using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The menus (row P02d, design §13.1, "Menu and Dialog"): a menu opened from a node, its items, its keys, its submenus, and the
// context menu, over a headless window of 800 × 600. The items are boxes of 200 × 30 in a column, so that no test needs text.
public sealed class MenuTests
{
    /// <summary>
    /// A menu opens below its anchor and focuses its first enabled item.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 × 30 anchor at (0, 0) with a closed menu of three items, the first disabled.
    ///
    /// Steps:
    /// - Open the menu and settle.
    ///
    /// Expected:
    /// - One popup; the first item's center at (100, 45), below the anchor; the second item focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Menu_Opens_BelowTheAnchor_FocusingTheFirstEnabledItem()
    {
        var open = Signal.Create(false);
        var items = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(100).Height(30).Menu(open, () => Panel(items, disabled: 0)));

        open.Set(true);
        _ = app.PumpAndSettle();

        _ = Assert.Single(app.Popups);
        Assert.Equal((100, 45), app.CenterOf(items[0]));
        Assert.Equal(items[1].Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// The keys of the table of design §13.1: Up and Down move to the item before and after, round at the ends, past the disabled
    /// items; Home and End move to the first and the last.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open menu of four items, the second disabled; the first focused.
    ///
    /// Steps:
    /// - Down, Down, Down, Up, End, Home; read the focused item after each.
    ///
    /// Expected:
    /// - The third, the fourth, the first, the fourth, the fourth, the first.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuKeys_MoveRoundTheEnabledItems()
    {
        var open = Signal.Create(true);
        var items = new Element[4];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(100).Height(30).Menu(open, () => Panel(items, disabled: 1)));
        _ = app.PumpAndSettle();
        var focused = new List<NodeHandle>();

        foreach (Key key in new[] { Key.Down, Key.Down, Key.Down, Key.Up, Key.End, Key.Home })
        {
            _ = app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
            focused.Add(app.Tree.MainWindow.Focus.Focused);
        }

        Assert.Equal([items[2].Node, items[3].Node, items[0].Node, items[3].Node, items[3].Node, items[0].Node], focused);
    }

    /// <summary>
    /// Enter, Space, and a press choose an item: the menu closes and gives the focus back to the anchor, and then the action runs.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable 100 × 30 anchor, focused, with a menu of two items whose actions record the focused node and the popups open.
    ///
    /// Steps:
    /// - Three times: open the menu and settle; choose the first item with Enter, then Space, then a press of its center; settle.
    ///
    /// Expected:
    /// - Each action ran once, with the anchor focused and no popup open; the signal is false after each.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuItem_Chosen_ClosesTheMenu_ThenRuns()
    {
        var open = Signal.Create(false);
        Element anchor = default;
        Element first = default;
        HeadlessApp? running = null;
        var seen = new List<(NodeHandle Focused, int Popups)>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            anchor = Box()
                .Width(100)
                .Height(30)
                .Focusable()
                .Menu(open, () =>
                    Column(
                        first = MenuItem(Box().Width(200).Height(30), () => seen.Add((running!.Tree.MainWindow.Focus.Focused, running.Popups.Count))),
                        MenuItem(Box().Width(200).Height(30), () => { })
                    )
                )
        );
        running = app;
        _ = app.Focus(anchor);
        var opened = new List<bool>();

        for (int way = 0; way < 3; way++)
        {
            open.Set(true);
            _ = app.PumpAndSettle();
            if (way == 2)
            {
                app.Pointer.Click(first);
            }
            else
            {
                _ = app.Keyboard.Press(way == 0 ? Key.Enter : Key.Space);
            }

            _ = app.PumpAndSettle();
            opened.Add(open.Get());
        }

        Assert.Equal([(anchor.Node, 0), (anchor.Node, 0), (anchor.Node, 0)], seen);
        Assert.Equal([false, false, false], opened);
    }

    /// <summary>
    /// A disabled item is not chosen by a press, and the menu stays open; Esc then closes it and gives the focus back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable anchor, focused, with an open menu of two items, the first disabled, whose actions count.
    ///
    /// Steps:
    /// - Press the first item's center and settle; press Esc and settle.
    ///
    /// Expected:
    /// - After the press: no action ran, one popup. After Esc: no popup, the signal false, the anchor focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuItem_Disabled_IsNotChosen_AndEscCloses()
    {
        var open = Signal.Create(false);
        Element anchor = default;
        Element first = default;
        int chosen = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            anchor = Box()
                .Width(100)
                .Height(30)
                .Focusable()
                .Menu(open, () =>
                    Column(
                        first = MenuItem(Box().Width(200).Height(30), () => chosen++, enabled: false),
                        MenuItem(Box().Width(200).Height(30), () => chosen++)
                    )
                )
        );
        _ = app.Focus(anchor);
        open.Set(true);
        _ = app.PumpAndSettle();

        app.Pointer.Click(first);
        _ = app.PumpAndSettle();
        int afterPress = app.Popups.Count;
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal(0, chosen);
        Assert.Equal(1, afterPress);
        Assert.Empty(app.Popups);
        Assert.False(open.Get());
        Assert.Equal(anchor.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A menu with no item that can be chosen takes the keys all the same: none acts on its anchor or goes on to the nodes behind,
    /// and Esc closes it and gives the focus back (Issue #1191).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable 100 × 30 anchor whose clicks count, focused, in a node that counts the downs of keys that come to it; its menu
    ///   holds two items that are not enabled, or none.
    ///
    /// Steps:
    /// - Open the menu. Down, Up, Home, End, Enter, Space; settle; read the counts and the popups. Esc; read the popups and the focus.
    ///
    /// Expected:
    /// - No click and no down behind; one popup. After Esc, no popup and the anchor focused.
    /// </remarks>
    /// <param name="items">How many items there are, none enabled.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task Menu_WithNothingToChoose_KeepsTheKeys(int items)
    {
        var open = Signal.Create(false);
        Element anchor = default;
        int clicks = 0;
        int behind = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                    anchor = Box()
                        .Width(100)
                        .Height(30)
                        .Focusable()
                        .OnClick(() => clicks++)
                        .Menu(open, () =>
                            Column([.. Enumerable.Range(0, items).Select(_ => MenuItem(Box().Width(200).Height(30), () => clicks++, enabled: false))])
                        )
                )
                .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent _) => behind++)
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(anchor));
        open.Set(true);
        _ = app.PumpAndSettle();

        foreach (Key key in new[] { Key.Down, Key.Up, Key.Home, Key.End, Key.Enter, Key.Space })
        {
            _ = app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
        }

        (int Clicks, int Behind, int Popups) opened = (clicks, behind, app.Popups.Count);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal((0, 0, 1), opened);
        Assert.Equal((0, anchor.Node), (app.Popups.Count, app.Tree.MainWindow.Focus.Focused));
    }

    /// <summary>
    /// A menu whose panel throws shows the error node, as any popup does (design §2.2.2, "未処理の例外の行き先"): the exception is
    /// reported, the app goes on, the focus is in the menu, and Esc closes it and gives the focus back. The same for a panel that
    /// throws at once and for one that opened well before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable 100 × 30 anchor, focused; its context menu's panel throws when it is made for the first or for the second time, and
    ///   has one item otherwise.
    ///
    /// Steps:
    /// - As often as the panel is made: Shift+F10; settle. At the last time read the reports, the popups, and the focused node; Esc; settle.
    ///
    /// Expected:
    /// - One report, of Build, with the panel's exception; one popup, with the focus in it, not on the anchor. After Esc, no popup and the anchor focused.
    /// </remarks>
    /// <param name="throwsAt">Which making of the panel throws.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Menu_WhosePanelThrows_IsReported_AndCloses(int throwsAt)
    {
        Element anchor = default;
        int made = 0;
        var thrown = new InvalidOperationException("The panel failed.");
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                anchor = Box()
                    .Width(100)
                    .Height(30)
                    .Focusable()
                    .ContextMenu(() => ++made == throwsAt ? throw thrown : Column(MenuItem(Box().Width(200).Height(30), static () => { })))
            )
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(anchor));
        for (int i = 1; i < throwsAt; i++)
        {
            _ = app.Keyboard.Press(Key.F10, KeyModifiers.Shift);
            _ = app.PumpAndSettle();
            _ = app.Keyboard.Press(Key.Escape);
            _ = app.PumpAndSettle();
        }

        _ = app.Keyboard.Press(Key.F10, KeyModifiers.Shift);
        _ = app.PumpAndSettle();
        ErrorReport report = Assert.Single(app.TakeExceptions());
        int popups = app.Popups.Count;
        NodeHandle focused = app.Tree.MainWindow.Focus.Focused;
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal((thrown, ExceptionSource.Build), (report.Exception, report.Source));
        Assert.Equal((1, true), (popups, !focused.IsNone && focused != anchor.Node));
        Assert.Equal((0, anchor.Node), (app.Popups.Count, app.Tree.MainWindow.Focus.Focused));
    }

    /// <summary>
    /// The keys of a submenu: Right opens it to the right of its item and focuses its first item; Left closes it and gives the focus
    /// back to the item; Enter opens it again, and Esc closes the submenu alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open menu at (0, 30) of a submenu item over an item; the submenu holds two items. The submenu item is focused.
    ///
    /// Steps:
    /// - Right; Left; Enter; Esc; settle after each, and read the popups and the focused node.
    ///
    /// Expected:
    /// - Right: two popups, the submenu's first item centered at (300, 45), focused. Left: one popup, the submenu item focused. Enter:
    ///   two popups, the submenu's first item focused. Esc: one popup, the submenu item focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SubmenuKeys_RightOpensAndFocuses_LeftAndEscCloseItAlone()
    {
        var open = Signal.Create(true);
        Element submenu = default;
        var inner = new Element[2];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(100)
                .Height(30)
                .Menu(open, () =>
                    Column(
                        submenu = SubmenuItem(Box().Width(200).Height(30), () => Panel(inner, disabled: -1)),
                        MenuItem(Box().Width(200).Height(30), () => { })
                    )
                )
        );
        _ = app.PumpAndSettle();

        // The submenu makes its items each time it opens: the focused node is named against the items open then.
        var seen = new List<(int Popups, string Focused)>();
        (int X, int Y) innerCenter = default;

        foreach (Key key in new[] { Key.Right, Key.Left, Key.Enter, Key.Escape })
        {
            _ = app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
            NodeHandle focused = app.Tree.MainWindow.Focus.Focused;
            seen.Add(
                (
                    app.Popups.Count,
                    focused == submenu.Node ? "submenu item"
                    : focused == inner[0].Node ? "first inner"
                    : "other"
                )
            );
            if (key == Key.Right)
            {
                innerCenter = app.CenterOf(inner[0]);
            }
        }

        Assert.Equal((300, 45), innerCenter);
        Assert.Equal([(2, "first inner"), (1, "submenu item"), (2, "first inner"), (1, "submenu item")], seen);
    }

    /// <summary>
    /// The pointer opens a submenu when it comes over its item, without moving the focus into it; it closes when the pointer comes
    /// over another item of the menu; an item chosen in it closes both menus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable anchor, focused, with an open menu at (0, 30) of a submenu item over an item; the submenu holds two items, whose
    ///   first counts.
    ///
    /// Steps:
    /// - Move the pointer over the submenu item; then over the item below it; then back over the submenu item, and press the
    ///   submenu's first item. Settle after each.
    ///
    /// Expected:
    /// - Over the submenu item: two popups, the submenu item focused. Over the item below: one popup, that item focused. After the
    ///   press: no popup, the action ran once, the anchor focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Submenu_PointerOpensIt_ASiblingClosesIt_AChoiceClosesBoth()
    {
        var open = Signal.Create(false);
        Element anchor = default;
        Element submenu = default;
        Element below = default;
        Element innerFirst = default;
        int chosen = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            anchor = Box()
                .Width(100)
                .Height(30)
                .Focusable()
                .Menu(open, () =>
                    Column(
                        submenu = SubmenuItem(Box().Width(200).Height(30), () =>
                            Column(
                                innerFirst = MenuItem(Box().Width(200).Height(30), () => chosen++),
                                MenuItem(Box().Width(200).Height(30), () => { })
                            )
                        ),
                        below = MenuItem(Box().Width(200).Height(30), () => { })
                    )
                )
        );
        _ = app.Focus(anchor);
        open.Set(true);
        _ = app.PumpAndSettle();

        app.Pointer.Move(100, 45);
        _ = app.PumpAndSettle();
        (int Popups, NodeHandle Focused) over = (app.Popups.Count, app.Tree.MainWindow.Focus.Focused);
        app.Pointer.Move(100, 75);
        _ = app.PumpAndSettle();
        (int Popups, NodeHandle Focused) sibling = (app.Popups.Count, app.Tree.MainWindow.Focus.Focused);
        app.Pointer.Move(100, 45);
        _ = app.PumpAndSettle();
        app.Pointer.Click(innerFirst);
        _ = app.PumpAndSettle();

        Assert.Equal((2, submenu.Node), over);
        Assert.Equal((1, below.Node), sibling);
        Assert.Empty(app.Popups);
        Assert.Equal(1, chosen);
        Assert.Equal(anchor.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A context menu opens at the pointer on the right button's up over its node, and below the node on Shift+F10 and on the up of
    /// the application key while the node has the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column: a 100 px spacer, then a focusable 300 × 50 target at (0, 100) with a context menu of one item.
    ///
    /// Steps:
    /// - Click the right button at (50, 110), settle, and read the item's center; Esc. Focus the target; press Shift+F10, settle, read
    ///   the center; Esc. Press the application key, settle, read the center.
    ///
    /// Expected:
    /// - At the pointer: (150, 125). Below the target: (100, 165), twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ContextMenu_OpensAtThePointer_AndBelowTheNodeFromTheKeys()
    {
        Element target = default;
        Element item = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box().Height(100),
                target = Box().Width(300).Height(50).Focusable().ContextMenu(() => item = MenuItem(Box().Width(200).Height(30), () => { }))
            )
        );
        var centers = new List<(int X, int Y)>();

        app.Pointer.Click(50, 110, PointerButton.Right);
        _ = app.PumpAndSettle();
        centers.Add(app.CenterOf(item));
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.Focus(target);
        _ = app.Keyboard.Press(Key.F10, KeyModifiers.Shift);
        _ = app.PumpAndSettle();
        centers.Add(app.CenterOf(item));
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.Keyboard.Press(Key.Apps);
        _ = app.PumpAndSettle();
        centers.Add(app.CenterOf(item));

        Assert.Equal([(150, 125), (100, 165), (100, 165)], centers);
    }

    /// <summary>
    /// A touch's long press of a context menu's node opens the menu at the press's point, and that touch, slid onto an item and
    /// lifted, chooses nothing (Issue #1803, the owner's answer); a touch lifted before the 500 ms opens nothing (design §7,
    /// "Gestures", decision 5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column: a 100 px spacer, then a 300 × 50 target at (0, 100) with a context menu of one item that counts its choices; the
    ///   target also counts the ends of its long presses.
    ///
    /// Steps:
    /// - Touch the target at (50, 110); advance 300 ms; lift the touch; settle; count the menus opened.
    /// - Touch it at (50, 110); advance 500 ms; settle; read the item's center; slide the touch onto the item; lift it there; settle.
    ///
    /// Expected:
    /// - No menu after the short touch. After the long press, one menu, with the item's center at (150, 125), no choice, and no end
    ///   of the long press: the menu took the finger.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ContextMenu_OpensOnATouchsLongPress_AndItsReleaseChoosesNothing()
    {
        Element item = default;
        int opened = 0;
        int chosen = 0;
        int ends = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box().Height(100),
                Box()
                    .Width(300)
                    .Height(50)
                    .On(PointerEventKind.LongPressEnd, EventPhase.Bubble, (in PointerEvent e) => ends++)
                    .ContextMenu(() =>
                    {
                        opened++;
                        return item = MenuItem(Box().Width(200).Height(30), () => chosen++);
                    })
            )
        );
        _ = app.PumpAndSettle();

        Touch(app, PointerInputKind.Down, 50, 110);
        app.Time.Advance(TimeSpan.FromMilliseconds(300));
        Touch(app, PointerInputKind.Up, 50, 110);
        _ = app.PumpAndSettle();
        int afterShort = opened;

        Touch(app, PointerInputKind.Down, 50, 110);
        app.Time.Advance(TimeSpan.FromMilliseconds(500));
        _ = app.PumpAndSettle();
        (int X, int Y) center = app.CenterOf(item);
        Touch(app, PointerInputKind.Move, center.X, center.Y);
        Touch(app, PointerInputKind.Up, center.X, center.Y);
        _ = app.PumpAndSettle();

        Assert.Equal((0, 1, (150, 125), 0, 0), (afterShort, opened, center, chosen, ends));
    }

    /// <summary>
    /// A touch held on a hold button inside a context menu's node keeps the press for the button: the menu does not open at 500 ms,
    /// and the button acts at its delay (design §7, "Gestures", decision 17).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 300 × 50 box at (0, 0) with a context menu that counts its openings holds a 100 × 40 hold button at (0, 0) of 3000 ms that
    ///   counts its acts.
    ///
    /// Steps:
    /// - Touch the button at (20, 20); advance 600 ms; settle; read the count of menus; advance 2500 ms; settle; lift the touch.
    ///
    /// Expected:
    /// - No menu at 600 ms, none after, and one act.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ContextMenu_AroundAHoldButton_LeavesTheTouchsHoldToTheButton()
    {
        int opened = 0;
        int acted = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box(HoldButton(Box().Width(100).Height(40), () => acted++))
                .Width(300)
                .Height(50)
                .ContextMenu(() =>
                {
                    opened++;
                    return MenuItem(Box().Width(200).Height(30), static () => { });
                })
        );
        _ = app.PumpAndSettle();

        Touch(app, PointerInputKind.Down, 20, 20);
        app.Time.Advance(TimeSpan.FromMilliseconds(600));
        _ = app.PumpAndSettle();
        int atLongPress = opened;
        app.Time.Advance(TimeSpan.FromMilliseconds(2500));
        _ = app.PumpAndSettle();
        Touch(app, PointerInputKind.Up, 20, 20);
        _ = app.PumpAndSettle();

        Assert.Equal((0, 0, 1), (atLongPress, opened, acted));
    }

    /// <summary>
    /// A touch held on a drag source with a context menu starts the drag at 500 ms; held still 500 ms more, it cancels the drag and
    /// opens the menu. A touch that moves once the drag runs keeps the drag (design §7, "Gestures", decision 13).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 300 × 50 drag source at (0, 0) with a context menu that counts its openings.
    ///
    /// Steps:
    /// - Touch it at (50, 25); advance 500 ms; read whether a drag runs; advance 500 ms; settle; read whether a drag runs and the
    ///   menus; lift the touch; Esc; settle.
    /// - Touch it at (50, 25); advance 500 ms; move the touch to (100, 25); advance 600 ms; settle; read whether a drag runs and the
    ///   menus; lift the touch; settle.
    ///
    /// Expected:
    /// - A drag at 500 ms; at 1,000 ms no drag and one menu. Then a drag after the move and still one menu.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ContextMenu_OnADragSource_OpensHalfASecondAfterTheDragStarts()
    {
        int opened = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(300)
                .Height(50)
                .DragSource(static () => 1)
                .ContextMenu(() =>
                {
                    opened++;
                    return MenuItem(Box().Width(200).Height(30), static () => { });
                })
        );
        _ = app.PumpAndSettle();

        Touch(app, PointerInputKind.Down, 50, 25);
        app.Time.Advance(TimeSpan.FromMilliseconds(500));
        bool dragAtHalf = app.Input.Dragging;
        app.Time.Advance(TimeSpan.FromMilliseconds(500));
        _ = app.PumpAndSettle();
        (bool Drag, int Menus) atOne = (app.Input.Dragging, opened);
        Touch(app, PointerInputKind.Up, 50, 25);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Touch(app, PointerInputKind.Down, 50, 25);
        app.Time.Advance(TimeSpan.FromMilliseconds(500));
        Touch(app, PointerInputKind.Move, 100, 25);
        app.Time.Advance(TimeSpan.FromMilliseconds(600));
        _ = app.PumpAndSettle();
        (bool Drag, int Menus) moved = (app.Input.Dragging, opened);
        Touch(app, PointerInputKind.Up, 100, 25);
        _ = app.PumpAndSettle();

        Assert.Equal((true, (false, 1), (true, 1)), (dragAtHalf, atOne, moved));
    }

    /// <summary>
    /// A context menu asked for again while it is open closes and opens once more at the new place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column: a 100 px spacer, then a focusable 300 × 50 target at (0, 100) with a context menu of one item.
    ///
    /// Steps:
    /// - Click the right button at (50, 110) and settle; with the menu open and its item focused, press Shift+F10 (the key goes on
    ///   from the menu to the target) and settle.
    ///
    /// Expected:
    /// - One popup each time; the item's center at (150, 125), then at (100, 165), below the target.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ContextMenu_AskedForWhileOpen_OpensAgainAtTheNewPlace()
    {
        Element item = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box().Height(100),
                Box().Width(300).Height(50).Focusable().ContextMenu(() => item = MenuItem(Box().Width(200).Height(30), () => { }))
            )
        );
        var seen = new List<(int Popups, (int X, int Y) Center)>();

        app.Pointer.Click(50, 110, PointerButton.Right);
        _ = app.PumpAndSettle();
        seen.Add((app.Popups.Count, app.CenterOf(item)));
        _ = app.Keyboard.Press(Key.F10, KeyModifiers.Shift);
        _ = app.PumpAndSettle();
        seen.Add((app.Popups.Count, app.CenterOf(item)));

        Assert.Equal([(1, (150, 125)), (1, (100, 165))], seen);
    }

    /// <summary>
    /// The keys that open a submenu open already focus its own first item: a submenu open from it closes first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open menu at (0, 30) of a submenu item; its submenu, to the right at (200, 30), holds a submenu item over an item, and
    ///   that one's submenu holds one item.
    ///
    /// Steps:
    /// - Move the pointer over the first submenu item (100, 45), then over the second (300, 45), then back over the first; press
    ///   Enter; settle after each.
    ///
    /// Expected:
    /// - Before Enter: three popups, the first submenu item focused. After Enter: two popups, the second submenu item focused (the
    ///   first item of the first submenu).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SubmenuOpen_KeysFocusItsOwnFirstItem_PastASubmenuOfIt()
    {
        var open = Signal.Create(true);
        Element first = default;
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(100)
                .Height(30)
                .Menu(open, () =>
                    first = SubmenuItem(Box().Width(200).Height(30), () =>
                        Column(
                            second = SubmenuItem(Box().Width(200).Height(30), () => MenuItem(Box().Width(200).Height(30), () => { })),
                            MenuItem(Box().Width(200).Height(30), () => { })
                        )
                    )
                )
        );
        _ = app.PumpAndSettle();

        foreach ((int x, int y) in new[] { (100, 45), (300, 45), (100, 45) })
        {
            app.Pointer.Move(x, y);
            _ = app.PumpAndSettle();
        }

        (int Popups, bool FirstFocused) before = (app.Popups.Count, app.Tree.MainWindow.Focus.Focused == first.Node);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        Assert.Equal((3, true), before);
        Assert.Equal(2, app.Popups.Count);
        Assert.Equal(second.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// While a menu is open, a hover that moves between its items and the keys that move the focus between them neither lay out the
    /// window's tree nor build its display list (design §7.3, "Checks").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open menu of three items, each with a hovered and a focused look; settled.
    ///
    /// Steps:
    /// - Read the window's builds; move the pointer over the second item and the third; press Down and Up; settle after each.
    ///
    /// Expected:
    /// - The window's builds are the same; the focus moved (the third item after the moves, then the first and the third).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuMoves_DoNotBuildTheWindowsList()
    {
        var open = Signal.Create(true);
        var items = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box().Width(100).Height(30).Menu(open, () => Panel(items, disabled: -1, looks: true))
        );
        _ = app.PumpAndSettle();
        int builds = app.Frames.MainBuilds;
        var focused = new List<NodeHandle>();

        app.Pointer.Move(100, 75);
        _ = app.PumpAndSettle();
        app.Pointer.Move(100, 105);
        _ = app.PumpAndSettle();
        focused.Add(app.Tree.MainWindow.Focus.Focused);
        foreach (Key key in new[] { Key.Down, Key.Up })
        {
            _ = app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
            focused.Add(app.Tree.MainWindow.Focus.Focused);
        }

        Assert.Equal(builds, app.Frames.MainBuilds);
        Assert.Equal([items[2].Node, items[0].Node, items[2].Node], focused);
    }

    /// <summary>
    /// With a menu open, the frames of a hover that moves between its items and of the keys that move the focus between them allocate
    /// nothing (design §7.3, "Checks").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open menu of three items, each with a hovered and a focused look; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: move the pointer over the first item or the
    ///   second by the iteration's number, press Down, and settle.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_HoverAndKeysInAMenu_AllocateNothing()
    {
        var open = Signal.Create(true);
        var items = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box().Width(100).Height(30).Menu(open, () => Panel(items, disabled: -1, looks: true))
        );
        _ = app.PumpAndSettle();

        void Step(int i)
        {
            app.Pointer.Move(100, 45 + (30 * (i & 1)));
            _ = app.Keyboard.Press(Key.Down);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// Each item of a menu tells assistive technology its place among the items that show, and the menu their number: a separator and
    /// a hidden item are not counted, a disabled one is, and the places follow the items (design §4.4.1, "Level, place, and count";
    /// Issue #1623).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open menu of an item, a separator, a check item that a signal hides, a disabled item, a radio item, an item with a
    ///   submenu, and an item that a signal puts in, which is out at first.
    ///
    /// Steps:
    /// - Read the menu's count and the items' places; hide the check item, settle, and read them; put the last item in, settle, and
    ///   read them; show the check item, settle, and read them.
    ///
    /// Expected:
    /// - 5 and 1 to 5; 4 and 1 to 4; 5 and 1 to 5; 6 and 1 to 6. The separator has no place.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_TheItemsPlaces_AreAmongTheItemsThatShow()
    {
        var shown = Signal.Create(Visibility.Visible);
        var last = Signal.Create(false);
        Element menu = default;
        Element separator = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(100)
                .Height(30)
                .Menu(Signal.Create(true), () =>
                    menu = Column(
                        MenuItem(Look(), static () => { }),
                        separator = MenuSeparator(),
                        MenuCheckboxItem(Signal.Create(true), Look()).Visibility(shown),
                        MenuItem(Look(), static () => { }, enabled: false),
                        MenuRadioItem(Signal.Create(1), 1, Look()),
                        SubmenuItem(Look(), () => Column(MenuItem(Look(), static () => { }))),
                        Show(last, () => MenuItem(Look(), static () => { }))
                    )
                )
        );
        _ = app.PumpAndSettle();

        (int Count, int[] Places) Read()
        {
            _ = app.PumpAndSettle();
            SemanticsRole[] roles = [SemanticsRole.MenuItem, SemanticsRole.MenuItemCheckBox, SemanticsRole.MenuItemRadio];
            int[] places = [.. roles.SelectMany(role => app.FindByRole(role)).Select(item => app.AccessibilityOf(item).PositionInSet).Order()];
            return (app.AccessibilityOf(menu).SizeOfSet, places);
        }

        (int Count, int[] Places) all = Read();
        shown.Set(Visibility.Hidden);
        (int Count, int[] Places) without = Read();
        last.Set(true);
        (int Count, int[] Places) added = Read();
        shown.Set(Visibility.Visible);
        (int Count, int[] Places) back = Read();

        Assert.Equal([5, 4, 5, 6], new[] { all.Count, without.Count, added.Count, back.Count });
        Assert.Equal([1, 2, 3, 4, 5], all.Places);
        Assert.Equal([1, 2, 3, 4], without.Places);
        Assert.Equal([1, 2, 3, 4, 5], added.Places);
        Assert.Equal([1, 2, 3, 4, 5, 6], back.Places);
        Assert.Equal(0, app.AccessibilityOf(separator).PositionInSet);
    }

    private static Element Look() => Box().Width(200).Height(30);

    // A column of menu items of 200 × 30, the one at disabled not enabled; with looks, each has a hovered and a focused background.
    internal static Element Panel(Element[] items, int disabled, bool looks = false)
    {
        for (int i = 0; i < items.Length; i++)
        {
            Element box = Box().Width(200).Height(30);
            Element item = MenuItem(box, () => { }, enabled: i != disabled);
            if (looks)
            {
                item = item.Hovered(new PaintStyle { Background = new Paint(Color.FromRgb(0xdddddd)) })
                    .Focused(new PaintStyle { Background = new Paint(Color.FromRgb(0xbbbbbb)) });
            }

            items[i] = item;
        }

        return Column(items);
    }

    // A touch of number 1 at a point of the window, in its own pixels.
    private static void Touch(HeadlessApp app, PointerInputKind kind, int x, int y) =>
        app.Input.Handle(
            new PointerInput(
                kind,
                x,
                y,
                kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                kind is PointerInputKind.Down or PointerInputKind.Move ? PointerButtons.Left : PointerButtons.None,
                KeyModifiers.None,
                kind == PointerInputKind.Move ? 0 : 1,
                app.Time.Elapsed,
                PointerType.Touch,
                PointerId: 1,
                IsPrimary: true,
                Pressure: kind == PointerInputKind.Up ? 0 : 0.5f
            )
        );
}
