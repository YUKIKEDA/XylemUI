using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The hover card (row B7's fourth PR, design §13.1, "The dialog and flyout group", "Hover card", "Closing", "a11y") over a headless
// window of 800 × 600: when it opens and closes on the virtual clock, the keyboard's focus, one card a window, how it closes, and the
// focus that enters it. The anchors are 100 × 30 boxes in a row at the top left, and the cards' content 80 × 40 boxes, below the
// anchor. Time moves with Pump, which fires the timers that fall due.
public sealed class HoverCardTests
{
    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    /// <summary>
    /// A card opens 400 ms after the pointer came over its anchor, takes no focus, and is a group to assistive technology; it closes
    /// 500 ms after the pointer left both the anchor and the card, and the pointer coming over the card keeps it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused box elsewhere, and an anchor with a card with the default delays.
    ///
    /// Steps:
    /// - Move onto the anchor; pump 399 ms, read; pump 1 ms, read the card's role and the focus. Move onto the card (below the
    ///   anchor), through the space between, and pump 1,000 ms; read. Move away; pump 499 ms, read; pump 1 ms, read.
    ///
    /// Expected:
    /// - No card at 399 ms; a card at 400 ms, of role Group, the focus still on the box. Still open over the card. Open at 499 ms
    ///   after leaving, closed at 500 ms.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoverCard_OpensAfterTheDelay_AndClosesAfterLeavingBoth()
    {
        Element card = default;
        Element other = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box().Width(100).Height(30).HoverCard(() => card = Box().Width(80).Height(40)),
                Box().Height(200),
                other = Box().Width(50).Height(30).Focusable()
            )
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(other);
        var open = new List<int>();

        app.Pointer.Move(50, 15);
        app.Pump(399 * Ms);
        open.Add(app.Popups.Count);
        app.Pump(Ms);
        open.Add(app.Popups.Count);
        bool group = app.FindByRole(SemanticsRole.Group).Any(g => app.Tree.Nodes.GetRef(card.Node).Parent == g.Node);
        bool focusStayed = app.Tree.MainWindow.Focus.Focused == other.Node;
        (int X, int Y) center = app.CenterOf(card);
        app.Pointer.Move(center.X, center.Y);
        app.Pump(1_000 * Ms);
        open.Add(app.Popups.Count);
        app.Pointer.Move(700, 500);
        app.Pump(499 * Ms);
        open.Add(app.Popups.Count);
        app.Pump(Ms);
        open.Add(app.Popups.Count);

        Assert.Equal([0, 1, 1, 1, 0], open);
        Assert.True(group);
        Assert.True(focusStayed);
    }

    /// <summary>
    /// The keyboard's focus on the anchor opens the card after the delay, and a press's focus does not; Tab then enters the card,
    /// and Esc closes it and gives the focus back to the anchor.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable box first, then a focusable anchor with a card of a focusable box.
    ///
    /// Steps:
    /// - Click the anchor (its focus by the pointer) and move the pointer away; pump 1,000 ms; read. Focus the first box; Tab to
    ///   the anchor; pump 400 ms; read. Tab; read the focus. Esc; settle; read.
    ///
    /// Expected:
    /// - No card after the press. A card after Tab. The focus in the card's box. After Esc: no card, the focus on the anchor.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoverCard_KeyboardFocusOpensIt_TabEntersIt_AndEscGivesTheFocusBack()
    {
        Element first = default;
        Element anchor = default;
        Element inside = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                first = Box().Width(100).Height(30).Focusable(),
                anchor = Box().Width(100).Height(30).Focusable().HoverCard(() => inside = Box().Width(80).Height(40).Focusable())
            )
        );
        _ = app.PumpAndSettle();
        var seen = new List<int>();

        app.Pointer.Click(anchor);
        app.Pointer.Move(700, 500);
        app.Pump(1_000 * Ms);
        seen.Add(app.Popups.Count);
        _ = app.Focus(first);
        _ = app.Keyboard.Press(Key.Tab);
        app.Pump(400 * Ms);
        seen.Add(app.Popups.Count);
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        bool inCard = app.Tree.MainWindow.Focus.Focused == inside.Node;
        app.Pump(1_000 * Ms);
        seen.Add(app.Popups.Count);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        seen.Add(app.Popups.Count);
        app.Pump(1_000 * Ms);
        seen.Add(app.Popups.Count);

        Assert.Equal([0, 1, 1, 0, 0], seen);
        Assert.True(inCard);
        Assert.Equal(anchor.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// One card shows in a window at a time: another anchor's card closes the one open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two anchors side by side, each with a card, with no delays.
    ///
    /// Steps:
    /// - Move onto the first; pump; read. Move onto the second; pump; read which card is open.
    ///
    /// Expected:
    /// - The first card alone, then the second card alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoverCard_OneAWindow_AnotherClosesTheOpenOne()
    {
        var at = new HoverCardOptions { OpenDelay = TimeSpan.Zero, CloseDelay = TimeSpan.FromSeconds(10) };
        Element a = default;
        Element b = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                Box().Width(100).Height(30).HoverCard(() => a = Box().Width(80).Height(40), at),
                Box().Width(100).Height(30).HoverCard(() => b = Box().Width(80).Height(40), at)
            )
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        _ = app.PumpAndSettle();
        bool firstAlone = app.Popups.Count == 1 && app.Tree.Nodes.IsAlive(a.Node);
        app.Pointer.Move(150, 15);
        _ = app.PumpAndSettle();

        Assert.True(firstAlone);
        _ = Assert.Single(app.Popups);
        Assert.True(app.Tree.Nodes.IsAlive(b.Node));
        Assert.False(app.Tree.Nodes.IsAlive(a.Node));
    }

    /// <summary>
    /// A press outside an open card closes it and goes on to the node under it; the window's deactivation closes it too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An anchor with a card with no delays, and a 100 × 30 box far from it whose clicks count.
    ///
    /// Steps:
    /// - Move onto the anchor; settle; click the box; read. Move onto the anchor again; settle; make the window inactive; read.
    ///
    /// Expected:
    /// - No card after the click, and the box counted it; no card after the deactivation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoverCard_OutsidePress_ClosesAndGoesOn_AndDeactivationCloses()
    {
        var at = new HoverCardOptions { OpenDelay = TimeSpan.Zero };
        int clicks = 0;
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box().Width(100).Height(30).HoverCard(() => Box().Width(80).Height(40), at),
                Box().Height(300),
                box = Box().Width(100).Height(30).OnClick(() => clicks++)
            )
        );
        _ = app.PumpAndSettle();
        var seen = new List<int>();

        app.Pointer.Move(50, 15);
        _ = app.PumpAndSettle();
        app.Pointer.Click(box);
        _ = app.PumpAndSettle();
        seen.Add(app.Popups.Count);
        app.Pointer.Move(50, 15);
        _ = app.PumpAndSettle();
        int reopened = app.Popups.Count;
        app.SetActive(false);
        _ = app.PumpAndSettle();
        seen.Add(app.Popups.Count);

        Assert.Equal([0, 0], seen);
        Assert.Equal(1, reopened);
        Assert.Equal(1, clicks);
    }

    /// <summary>
    /// A scroll of a container the anchor is in closes the card.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A container of height 200 that scrolls, holding an anchor with a card with no open delay, above a box of height 970.
    ///
    /// Steps:
    /// - Move onto the anchor; settle; read. Scroll the container by 40; settle; read.
    ///
    /// Expected:
    /// - A card, then none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoverCard_Scroll_Closes()
    {
        var at = new HoverCardOptions { OpenDelay = TimeSpan.Zero };
        Element scroller = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element inner = Column(Box().Width(100).Height(30).HoverCard(() => Box().Width(80).Height(40), at), Box().Width(100).Height(970));
            return scroller = Box(inner).Height(200).Overflow(Overflow.Scroll, Overflow.Scroll);
        });
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        _ = app.PumpAndSettle();
        int opened = app.Popups.Count;
        _ = app.Tree.ScrollStateFor(scroller.Node).SetOffset(new System.Numerics.Vector2(0, 40));
        _ = app.PumpAndSettle();

        Assert.Equal(1, opened);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// The keyboard's focus on the anchor keeps the card when the pointer leaves both, and the pointer over the card keeps it when
    /// the focus is elsewhere; Esc closes it, and it stays closed with the pointer still over the anchor.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable box first, then a focusable anchor with a card of a box of 80 × 40, with the default delays.
    ///
    /// Steps:
    /// - Focus the first box; Tab to the anchor; pump 400 ms; move the pointer away; pump 1,000 ms; read. Click the first box (the
    ///   focus leaves the anchor, and the press outside closes the card); move onto the anchor; pump 400 ms; move onto the card;
    ///   pump 1,000 ms; read. Move onto the anchor; Esc; pump
    ///   1,000 ms; read; settle; read.
    ///
    /// Expected:
    /// - Open, open, closed, closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoverCard_FocusOrPointerKeepsIt_AndEscClosesItForTheHover()
    {
        Element first = default;
        Element anchor = default;
        Element card = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                first = Box().Width(100).Height(30).Focusable(),
                anchor = Box().Width(100).Height(30).Focusable().HoverCard(() => card = Box().Width(80).Height(40))
            )
        );
        _ = app.PumpAndSettle();
        var seen = new List<int>();

        _ = app.Focus(first);
        _ = app.Keyboard.Press(Key.Tab);
        app.Pump(400 * Ms);
        app.Pointer.Move(700, 500);
        app.Pump(1_000 * Ms);
        seen.Add(app.Popups.Count);
        app.Pointer.Click(first);
        (int X, int Y) over = app.CenterOf(anchor);
        app.Pointer.Move(over.X, over.Y);
        app.Pump(400 * Ms);
        (int X, int Y) center = app.CenterOf(card);
        app.Pointer.Move(center.X, center.Y);
        app.Pump(1_000 * Ms);
        seen.Add(app.Popups.Count);
        app.Pointer.Move(over.X, over.Y);
        _ = app.Keyboard.Press(Key.Escape);
        app.Pump(1_000 * Ms);
        seen.Add(app.Popups.Count);
        _ = app.PumpAndSettle();
        seen.Add(app.Popups.Count);

        Assert.Equal([1, 1, 0, 0], seen);
    }

    /// <summary>
    /// A press on the anchor of an open card closes it as a press outside it, and the focus the press moves to the anchor does not
    /// open it again; the pointer leaving the anchor and coming back opens it, and the pointer leaving closes it though the press's
    /// focus stays on the anchor (design §13.1, "Hover card", "Press and focus").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable anchor with a card of a box of 80 × 40, with the default delays.
    ///
    /// Steps:
    /// - Move onto the anchor; pump 400 ms; read. Click the anchor; pump 1,000 ms; read the cards and the focus. Move away; pump
    ///   1,000 ms; move onto the anchor; pump 400 ms; read. Move away; pump 500 ms; read the cards and the focus.
    ///
    /// Expected:
    /// - Open; closed with the focus on the anchor; open again; closed with the focus still on the anchor.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoverCard_PressOnTheAnchorOfAnOpenCard_ClosesIt_UntilThePointerComesBack()
    {
        Element anchor = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            anchor = Box().Width(100).Height(30).Focusable().HoverCard(() => Box().Width(80).Height(40))
        );
        _ = app.PumpAndSettle();
        var seen = new List<int>();

        app.Pointer.Move(50, 15);
        app.Pump(400 * Ms);
        seen.Add(app.Popups.Count);
        app.Pointer.Click(anchor);
        app.Pump(1_000 * Ms);
        seen.Add(app.Popups.Count);
        bool focused = app.Tree.MainWindow.Focus.Focused == anchor.Node;
        app.Pointer.Move(700, 500);
        app.Pump(1_000 * Ms);
        app.Pointer.Move(50, 15);
        app.Pump(400 * Ms);
        seen.Add(app.Popups.Count);
        app.Pointer.Move(700, 500);
        app.Pump(500 * Ms);
        seen.Add(app.Popups.Count);
        focused &= app.Tree.MainWindow.Focus.Focused == anchor.Node;

        Assert.Equal([1, 0, 1, 0], seen);
        Assert.True(focused);
    }

    /// <summary>
    /// A card that closes while the focus is in it, or on the anchor, does not open again on the focus that comes back to the anchor
    /// (design §13.1, "Hover card", "Press and focus": the mark of a card closed near the focus). The window's deactivation closes
    /// the card before that focus comes back, when the window is active again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable box first, then a focusable anchor with a card of a focusable box, with the default delays.
    ///
    /// Steps:
    /// - Two rounds: focus the first box; Tab to the anchor; pump 400 ms; in the second round, Tab into the card. Make the window
    ///   inactive; settle; make it active; pump 1,000 ms; read the cards and the focus.
    ///
    /// Expected:
    /// - No card after either round, and the focus on the anchor.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoverCard_ClosedNearTheFocus_DoesNotOpenAgainOnTheFocusThatComesBack()
    {
        Element first = default;
        Element anchor = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                first = Box().Width(100).Height(30).Focusable(),
                anchor = Box().Width(100).Height(30).Focusable().HoverCard(() => Box().Width(80).Height(40).Focusable())
            )
        );
        _ = app.PumpAndSettle();
        var seen = new List<(int Popups, bool OnAnchor)>();

        foreach (bool intoCard in new[] { false, true })
        {
            _ = app.Focus(first);
            _ = app.Keyboard.Press(Key.Tab);
            app.Pump(400 * Ms);
            if (intoCard)
            {
                _ = app.Keyboard.Press(Key.Tab);
            }

            app.SetActive(false);
            _ = app.PumpAndSettle();
            app.SetActive(true);
            app.Pump(1_000 * Ms);
            seen.Add((app.Popups.Count, app.Tree.MainWindow.Focus.Focused == anchor.Node));
        }

        Assert.Equal([(0, true), (0, true)], seen);
    }

    /// <summary>
    /// The focus that comes back to the anchor with the window opens no card, whether a press or the keyboard moved it there before;
    /// a card the pointer opens then closes as the pointer leaves after a press, and stays after the keyboard's focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable box, then a focusable anchor with a card with the default delays.
    ///
    /// Steps:
    /// - Click the anchor, move the pointer away, and press the left Alt key, as Alt+Tab does; make the window not active, then
    ///   active; pump 1,000 ms; count the cards. Move the pointer onto the anchor; pump 1,000 ms; count; move it away; pump 1,000 ms;
    ///   count.
    /// - Focus the box, press Tab, and before the delay ends make the window not active, then active; the same pumps, moves, and
    ///   counts.
    ///
    /// Expected:
    /// - 0, 1, 0 after the press; 0, 1, 1 after Tab, as the keyboard's focus is on the anchor.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoverCard_WindowReturn_OpensNoCard()
    {
        Element first = default;
        Element anchor = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                first = Box().Width(100).Height(30).Focusable(),
                anchor = Box().Width(100).Height(30).Focusable().HoverCard(() => Box().Width(80).Height(40))
            )
        );
        _ = app.PumpAndSettle();

        app.Pointer.Click(anchor);
        app.Pointer.Move(700, 500);
        _ = app.Keyboard.Press(Key.LeftAlt);
        List<int> pressed = ReturnAndHover();
        _ = app.Focus(first);
        app.Pump(1_000 * Ms);
        _ = app.Keyboard.Press(Key.Tab);
        List<int> tabbed = ReturnAndHover();
        app.SetActive(false);
        _ = app.PumpAndSettle();

        Assert.Equal([0, 1, 0], pressed);
        Assert.Equal([0, 1, 1], tabbed);

        List<int> ReturnAndHover()
        {
            app.SetActive(false);
            app.SetActive(true);
            var seen = new List<int>();
            Count();
            app.Pointer.Move(150, 15);
            Count();
            app.Pointer.Move(700, 500);
            Count();
            return seen;

            void Count()
            {
                app.Pump(1_000 * Ms);
                app.Pump(1_000 * Ms);
                seen.Add(app.Popups.Count);
            }
        }
    }

    /// <summary>
    /// A press on the anchor while the card waits to open stops the wait, and the focus the press moves to the anchor does not
    /// start another (design §13.1, "Hover card", "Press and focus").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable anchor with a card with the default delays.
    ///
    /// Steps:
    /// - Move onto the anchor; pump 200 ms; press and release there; read the focus; pump 1,000 ms; read.
    ///
    /// Expected:
    /// - The focus on the anchor; no card.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoverCard_PressWhileWaiting_StopsTheOpen()
    {
        Element anchor = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            anchor = Box().Width(100).Height(30).Focusable().HoverCard(() => Box().Width(80).Height(40))
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 15);
        app.Pump(200 * Ms);
        app.Pointer.Down();
        app.Pointer.Up();
        bool focused = app.Tree.MainWindow.Focus.Focused == anchor.Node;
        app.Pump(1_000 * Ms);

        Assert.True(focused);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// F6 moves the focus from the anchor into an open card, which takes no focus when it opens.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable anchor with a card of a focusable box, with no open delay.
    ///
    /// Steps:
    /// - Focus the anchor; move onto it; settle; read the focus. F6; settle; read the focus.
    ///
    /// Expected:
    /// - The anchor, then the card's box.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HoverCard_F6_EntersIt()
    {
        var at = new HoverCardOptions { OpenDelay = TimeSpan.Zero };
        Element anchor = default;
        Element inside = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            anchor = Box().Width(100).Height(30).Focusable().HoverCard(() => inside = Box().Width(80).Height(40).Focusable(), at)
        );
        _ = app.PumpAndSettle();

        _ = app.Focus(anchor);
        app.Pointer.Move(50, 15);
        _ = app.PumpAndSettle();
        NodeHandle before = app.Tree.MainWindow.Focus.Focused;
        _ = app.Keyboard.Press(Key.F6);
        _ = app.PumpAndSettle();

        Assert.Equal(anchor.Node, before);
        Assert.Equal(inside.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A delay that ended while the pointer left does not end the next one: a timer's callback that waits for the window's thread
    /// does nothing to a delay that started after it (Issue #1191).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 × 30 anchor with a card that opens after 400 ms, the pointer over it.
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
    public async Task HoverCard_TimerPostedBeforeTheDelayStartedAgain_DoesNotEndIt()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(100).Height(30).HoverCard(() => Box().Width(80).Height(20)));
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

    /// <summary>
    /// The options refuse a negative delay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make options with an open delay of −1 ms, and with a close delay of −1 ms.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException each time.
    /// </remarks>
    [Fact]
    public void HoverCardOptions_NegativeDelays_Throw()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new HoverCardOptions { OpenDelay = -Ms });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new HoverCardOptions { CloseDelay = -Ms });
    }
}
