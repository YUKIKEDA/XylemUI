using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The popups that take no focus (row PP1's first implementation PR, design §7.3, "The three kinds of popup"): PopupShowMode.Transient
// closes nothing and is closed by no other popup, closes on the four light-dismiss occasions only with IsLightDismissEnabled, is passed
// over by Esc without the focus, follows its anchor in the order of Tab, pushes its scope when the focus enters, is reached by F6,
// goes behind the top modal popup when its anchor is outside it, and leaves its anchor without Open. A popup of Attached keeps open on a
// press in the node it is placed against. The window is 800 × 600.
public sealed partial class PopupTests
{
    private static readonly PopupOptions TransientBelow = new() { ShowMode = PopupShowMode.Transient };

    private static readonly PopupOptions TransientRight = new() { ShowMode = PopupShowMode.Transient, Placement = PopupPlacement.Right };

    /// <summary>
    /// A popup of Transient opens without moving the focus and closes no other popup, and a standard popup that opens later closes
    /// its own sibling but not the popup of Transient.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a focusable node X and three 100 × 30 anchors: the first with a standard popup of a focusable box M, the second
    ///   with a standard popup, and the third with a popup of Transient of a focusable box; all placed to the right.
    ///
    /// Steps:
    /// - Focus X; open the first and settle; focus M; open the third and settle; read the popups, the focus, and the first's signal.
    ///   Open the second and settle; read them again.
    ///
    /// Expected:
    /// - After the third opens: two popups, M still focused, the first's signal true. After the second opens: two popups (the second
    ///   and the third), the first's signal false and the third's true.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transient_OpensWithoutTheFocus_ClosesNoSibling_AndNoSiblingClosesIt()
    {
        var menu = Signal.Create(false);
        var sibling = Signal.Create(false);
        var transient = Signal.Create(false);
        PopupOptions right = new() { Placement = PopupPlacement.Right };
        Element x = default;
        Element m = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                x = Box().Width(100).Height(30).Focusable(),
                Box().Width(100).Height(30).Popup(menu, () => m = Box().Width(100).Height(30).Focusable(), right),
                Box().Width(100).Height(30).Popup(sibling, () => Box().Width(100).Height(30), right),
                Box().Width(100).Height(30).Popup(transient, () => Box().Width(100).Height(30).Focusable(), TransientRight)
            )
        );
        Assert.True(app.Focus(x));
        menu.Set(true);
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(m));

        transient.Set(true);
        _ = app.PumpAndSettle();
        (int, bool, bool) afterTransient = (app.Popups.Count, app.Tree.MainWindow.Focus.Focused == m.Node, menu.Get());
        sibling.Set(true);
        _ = app.PumpAndSettle();

        Assert.Equal((2, true, true), afterTransient);
        Assert.Equal(2, app.Popups.Count);
        Assert.False(menu.Get());
        Assert.True(transient.Get());
    }

    /// <summary>
    /// A popup of Transient that opens leaves a tooltip shown, and a standard popup that opens closes the tooltip and leaves the
    /// popup of Transient open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a 100 × 30 box with a tooltip shown at once, a 100 × 30 anchor with a popup of Transient, and a 100 × 30 anchor
    ///   with a standard popup, both placed to the right.
    ///
    /// Steps:
    /// - Move the pointer onto the box and pump; open the popup of Transient and settle; read the popups. Open the standard popup and
    ///   settle; read them again.
    ///
    /// Expected:
    /// - Two popups (the tooltip and the popup of Transient), then two again (the popup of Transient and the standard one), with the
    ///   popup of Transient's signal true.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transient_LeavesATooltipShown_AndAStandardPopupClosesOnlyTheTooltip()
    {
        var transient = Signal.Create(false);
        var standard = Signal.Create(false);
        Element transientContent = default;
        Element standardContent = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Primitive.Tooltip(Box().Width(100).Height(30), () => Box().Width(40).Height(20), new TooltipOptions { ShowDelay = TimeSpan.Zero }),
                Box().Width(100).Height(30).Popup(transient, () => transientContent = Box().Width(100).Height(30), TransientRight),
                Box()
                    .Width(100)
                    .Height(30)
                    .Popup(standard, () => standardContent = Box().Width(100).Height(30), new PopupOptions { Placement = PopupPlacement.Right })
            )
        );
        _ = app.PumpAndSettle();
        app.Pointer.Move(50, 15);
        app.Pump(TimeSpan.Zero);
        int withTooltip = app.Popups.Count;

        transient.Set(true);
        _ = app.PumpAndSettle();
        int afterTransient = app.Popups.Count;
        standard.Set(true);
        _ = app.PumpAndSettle();

        Assert.Equal(1, withTooltip);
        Assert.Equal(2, afterTransient);
        Assert.Equal([RootOf(app, transientContent), RootOf(app, standardContent)], app.Popups.Select(static p => p.Node));
        Assert.True(transient.Get());
    }

    /// <summary>
    /// A popup of Transient closes with its parent popup, when its anchor leaves the tree, and when its signal turns false.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 × 30 anchor with a standard popup whose content is a 100 × 30 anchor with a popup of Transient; a Show of a 100 × 30
    ///   anchor with a popup of Transient; a 100 × 30 anchor with a popup of Transient. All three popups of Transient start open.
    ///
    /// Steps:
    /// - Open the standard popup and settle; close it and settle; hide the Show and settle; write false to the last one's signal and
    ///   settle. Read the popups after each.
    ///
    /// Expected:
    /// - 4, then 2 (the parent and its child gone, the child's signal false), then 1, then 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transient_ClosesWithItsParent_ItsAnchor_AndItsSignal()
    {
        var parent = Signal.Create(false);
        var child = Signal.Create(true);
        var shown = Signal.Create(true);
        var inShow = Signal.Create(true);
        var last = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box()
                    .Width(100)
                    .Height(30)
                    .Popup(
                        parent,
                        () => Box().Width(100).Height(30).Popup(child, () => Box().Width(50).Height(30), TransientRight),
                        new PopupOptions { Placement = PopupPlacement.Right }
                    ),
                Show(shown, () => Box().Width(100).Height(30).Popup(inShow, () => Box().Width(50).Height(30), TransientRight)),
                Box().Width(100).Height(30).Popup(last, () => Box().Width(50).Height(30), TransientRight)
            )
        );
        _ = app.PumpAndSettle();
        parent.Set(true);
        _ = app.PumpAndSettle();
        int open = app.Popups.Count;

        parent.Set(false);
        _ = app.PumpAndSettle();
        (int, bool) afterParent = (app.Popups.Count, child.Get());
        shown.Set(false);
        _ = app.PumpAndSettle();
        int afterAnchor = app.Popups.Count;
        last.Set(false);
        _ = app.PumpAndSettle();

        Assert.Equal(4, open);
        Assert.Equal((2, false), afterParent);
        Assert.Equal(1, afterAnchor);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// A popup of Transient closes on a press outside it, on Esc, when the window stops being active, and when its anchor's scroll
    /// container scrolls exactly when its light dismiss is on, whatever <see cref="PopupOptions.DismissOnOutsidePress"/> says; the
    /// press goes on to the node under it either way, and one that stays open follows its anchor's scroll.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column: a 200 px tall scroll container of a 100 × 30 anchor and 1,000 px more, the anchor with a popup of Transient of a
    ///   50 × 50 box; under it, a 300 × 100 node that counts clicks. Cases: light dismiss off with DismissOnOutsidePress null and
    ///   true; on with it null and false.
    ///
    /// Steps:
    /// - Activate the window and settle. Click (150, 250), on the counting node; settle; read whether it is open, then open it
    ///   again. Press Esc and do the same; deactivate and activate the window and do the same; read the content's y, scroll the
    ///   container by 10 and settle, and read whether it is open and the content's y.
    ///
    /// Expected:
    /// - It stays open after each of the four exactly when light dismiss is off; the counting node counts the click; one that stays
    ///   open after the scroll is 10 px higher.
    /// </remarks>
    /// <param name="lightDismiss">Whether light dismiss is on.</param>
    /// <param name="dismissOnOutsidePress">What <see cref="PopupOptions.DismissOnOutsidePress"/> says.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, null)]
    [InlineData(false, true)]
    [InlineData(true, null)]
    [InlineData(true, false)]
    public async Task Transient_LightDismiss_ClosesOnThePressEscDeactivationAndScroll_ExactlyWhenOn(bool lightDismiss, bool? dismissOnOutsidePress)
    {
        var open = Signal.Create(true);
        var options = new PopupOptions
        {
            ShowMode = PopupShowMode.Transient,
            IsLightDismissEnabled = lightDismiss,
            DismissOnOutsidePress = dismissOnOutsidePress,
        };
        int clicks = 0;
        Element scroller = default;
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element inner = Column(Box().Width(100).Height(30).Popup(open, () => content = Box().Width(50).Height(50), options), Box().Height(1_000));
            scroller = Box(inner).Height(200).Overflow(Overflow.Scroll, Overflow.Scroll);
            return Column(scroller, Box().Width(300).Height(100).OnClick(() => clicks++));
        });
        app.SetActive(true);
        _ = app.PumpAndSettle();
        var stayed = new List<bool>();
        void Read()
        {
            _ = app.PumpAndSettle();
            stayed.Add(open.Get() && app.Popups.Count == 1);
            open.Set(true);
            _ = app.PumpAndSettle();
        }

        app.Pointer.Click(150, 250);
        Read();
        _ = app.Keyboard.Press(Key.Escape);
        Read();
        app.SetActive(false);
        app.SetActive(true);
        Read();
        int before = app.CenterOf(content).Y;
        _ = app.Tree.ScrollStateFor(scroller.Node).SetOffset(new Vector2(0, 10));
        _ = app.PumpAndSettle();
        bool afterScroll = open.Get() && app.Popups.Count == 1;
        int after = afterScroll ? app.CenterOf(content).Y : before - 10;

        Assert.Equal([!lightDismiss, !lightDismiss, !lightDismiss], stayed);
        Assert.Equal(!lightDismiss, afterScroll);
        Assert.Equal(1, clicks);
        Assert.Equal(before - 10, after);
    }

    /// <summary>
    /// Esc passes over a popup of Transient without light dismiss that does not hold the focus and closes the standard popup behind
    /// it; with that popup alone open, Esc is not handled and cannot be dispatched.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a focusable node X, a 100 × 30 anchor with a standard popup of a focusable box S, and a 100 × 30 anchor with a
    ///   popup of Transient of a 50 × 30 box, both placed to the right.
    ///
    /// Steps:
    /// - Focus X; open the standard popup and settle; focus S; open the popup of Transient and settle (it is in front); read whether
    ///   Esc can be dispatched; press Esc and settle; read the popups, the signals, and the focus; read whether Esc can be dispatched;
    ///   press Esc.
    ///
    /// Expected:
    /// - Esc can be dispatched; it closes the standard popup (its signal false), the popup of Transient stays, and X has the focus
    ///   again. Then Esc cannot be dispatched, and the second press is not handled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Escape_PassesOverATransientWithoutTheFocus_AndClosesTheStandardPopupBehind()
    {
        var standard = Signal.Create(false);
        var transient = Signal.Create(false);
        Element x = default;
        Element s = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                x = Box().Width(100).Height(30).Focusable(),
                Box()
                    .Width(100)
                    .Height(30)
                    .Popup(standard, () => s = Box().Width(100).Height(30).Focusable(), new PopupOptions { Placement = PopupPlacement.Right }),
                Box().Width(100).Height(30).Popup(transient, () => Box().Width(50).Height(30), TransientRight)
            )
        );
        Assert.True(app.Focus(x));
        standard.Set(true);
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(s));
        transient.Set(true);
        _ = app.PumpAndSettle();
        bool couldDismiss = x.CanDispatch(new PopupActions.Dismiss());

        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        (int, bool, bool, bool) afterEscape = (app.Popups.Count, standard.Get(), transient.Get(), app.Tree.MainWindow.Focus.Focused == x.Node);
        bool canDismiss = x.CanDispatch(new PopupActions.Dismiss());
        bool handled = app.Keyboard.Press(Key.Escape);

        Assert.True(couldDismiss);
        Assert.Equal((1, false, true, true), afterEscape);
        Assert.False(canDismiss);
        Assert.False(handled);
    }

    /// <summary>
    /// Esc with the focus in a popup of Transient gives the focus back to the node it came from: without light dismiss the popup stays
    /// open, with it the popup closes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a focusable node X and a 100 × 30 anchor with a popup of Transient of a focusable box K; light dismiss off and
    ///   on.
    ///
    /// Steps:
    /// - Focus X; open the popup and settle; read whether its scope is pushed and, through a computation, whether Esc can be
    ///   dispatched from X; focus K; read both again; press Esc and settle.
    ///
    /// Expected:
    /// - No scope before K has the focus, a scope after; Esc can be dispatched before exactly when light dismiss is on, and after
    ///   K has the focus either way; after it, X has the focus, no scope is left, and the
    ///   popup is open exactly when light dismiss is off.
    /// </remarks>
    /// <param name="lightDismiss">Whether light dismiss is on.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Escape_InATransient_GivesTheFocusBack_AndClosesItOnlyWithLightDismiss(bool lightDismiss)
    {
        var open = Signal.Create(false);
        Element x = default;
        Element k = default;
        Computed<bool>? dismiss = null;
        var options = new PopupOptions { ShowMode = PopupShowMode.Transient, IsLightDismissEnabled = lightDismiss };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            x = Box().Width(100).Height(30).Focusable();
            dismiss = Computed.Create(() => x.CanDispatch(new PopupActions.Dismiss(), x));
            return Column(x, Box().Width(100).Height(30).Popup(open, () => k = Box().Width(50).Height(30).Focusable(), options));
        });
        Assert.True(app.Focus(x));
        open.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle root = app.Popups[0].Node;
        bool scopeBefore = app.Tree.MainWindow.Focus.HasScope(root);
        bool canDismissBefore = dismiss!.Get();
        Assert.True(app.Focus(k));
        bool scopeIn = app.Tree.MainWindow.Focus.HasScope(root);
        bool canDismiss = dismiss.Get();

        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.False(scopeBefore);
        Assert.Equal(lightDismiss, canDismissBefore);
        Assert.True(scopeIn);
        Assert.True(canDismiss);
        Assert.Equal(x.Node, app.Tree.MainWindow.Focus.Focused);
        Assert.False(app.Tree.MainWindow.Focus.HasScope(root));
        Assert.Equal(!lightDismiss, open.Get());
        Assert.Equal(lightDismiss ? 0 : 1, app.Popups.Count);
    }

    /// <summary>
    /// Tab puts the content of each open popup of Transient after its anchor's subtree, two popups on one anchor in the order of
    /// their layers; inside one, Tab goes round its scope, and Esc gives the focus back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of focusable nodes A, an anchor that is focusable and holds a focusable node C, and B. The anchor has two popups of
    ///   Transient: the first of a column of focusable P1a and P1b, the second, placed to the right, of a focusable P2.
    ///
    /// Steps:
    /// - With both closed: focus A, press Tab three times. Open the first, then the second, and settle; focus A and press Tab five
    ///   times; press Esc. Focus B and press Shift+Tab, then Shift+Tab again; press Esc.
    ///
    /// Expected:
    /// - Closed: the anchor, C, B. Open: the anchor, C, P1a, P1b, then P1a again (round the first's scope); Esc gives the focus to C.
    ///   From B, Shift+Tab goes to P2, the last node of the later layer, and again stays in P2's scope; Esc gives the focus to B.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_PutsTransientsAfterTheirAnchorsSubtree_InLayerOrder_AndGoesRoundInside()
    {
        var first = Signal.Create(false);
        var second = Signal.Create(false);
        Element a = default;
        Element anchor = default;
        Element c = default;
        Element b = default;
        Element p1a = default;
        Element p1b = default;
        Element p2 = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            c = Box().Width(50).Height(20).Focusable();
            anchor = Box(c).Width(100).Height(30).Focusable();
            _ = anchor
                .Popup(
                    first,
                    () => Column(p1a = Box().Width(50).Height(20).Focusable(), p1b = Box().Width(50).Height(20).Focusable()),
                    TransientBelow
                )
                .Popup(second, () => p2 = Box().Width(50).Height(20).Focusable(), TransientRight);
            return Column(a = Box().Width(100).Height(30).Focusable(), anchor, b = Box().Width(100).Height(30).Focusable());
        });
        var steps = new List<NodeHandle>();
        void Tab(KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = app.Keyboard.Press(Key.Tab, modifiers);
            steps.Add(app.Tree.MainWindow.Focus.Focused);
        }

        Assert.True(app.Focus(a));
        Tab();
        Tab();
        Tab();
        first.Set(true);
        second.Set(true);
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(a));
        Tab();
        Tab();
        Tab();
        Tab();
        Tab();
        _ = app.Keyboard.Press(Key.Escape);
        steps.Add(app.Tree.MainWindow.Focus.Focused);
        Assert.True(app.Focus(b));
        Tab(KeyModifiers.Shift);
        Tab(KeyModifiers.Shift);
        _ = app.Keyboard.Press(Key.Escape);
        steps.Add(app.Tree.MainWindow.Focus.Focused);
        _ = app.PumpAndSettle();

        Assert.Equal([anchor.Node, c.Node, b.Node, anchor.Node, c.Node, p1a.Node, p1b.Node, p1a.Node, c.Node, p2.Node, p2.Node, b.Node], steps);
    }

    /// <summary>
    /// A press and <see cref="ElementExtensions.Focus"/> that give a node in a popup of Transient the focus push its scope; a press
    /// outside pops it with the popup open; closing the popup gives the focus back to the node the focus came from, also when that
    /// node is in another popup of Transient.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of focusable 100 × 30 nodes X and Y and a 100 × 30 anchor with a popup of Transient, placed to the right, of a
    ///   column of focusable 50 × 30 nodes K1 and K2; under it, a 100 × 30 anchor with a popup of Transient, placed below it, of a
    ///   focusable 50 × 30 node L.
    ///
    /// Steps:
    /// - Focus X; open the popup and settle; click K1; read the scope; press Tab twice. Click Y; read the scope and the popups. Focus
    ///   K2; read the scope; open the second popup and settle; click L; close the second popup and settle, and read the focus; close
    ///   the first popup and settle.
    ///
    /// Expected:
    /// - The click gives K1 the focus and pushes the scope; Tab goes to K2 and back to K1. The click of Y gives it the focus and pops
    ///   the scope, one popup still open. Focusing K2 pushes the scope again. Closing the second popup gives the focus back to K2,
    ///   which L took it from; closing the first gives it to Y.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transient_FocusThatEnters_PushesItsScope_LeavingPopsIt_AndClosingGivesTheFocusBack()
    {
        var open = Signal.Create(false);
        var second = Signal.Create(false);
        Element x = default;
        Element y = default;
        Element k1 = default;
        Element k2 = default;
        Element l = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                x = Box().Width(100).Height(30).Focusable(),
                y = Box().Width(100).Height(30).Focusable(),
                Box()
                    .Width(100)
                    .Height(30)
                    .Popup(
                        open,
                        () => Column(k1 = Box().Width(50).Height(30).Focusable(), k2 = Box().Width(50).Height(30).Focusable()),
                        TransientRight
                    ),
                Box().Width(100).Height(30).Popup(second, () => l = Box().Width(50).Height(30).Focusable(), TransientBelow)
            )
        );
        Assert.True(app.Focus(x));
        open.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle root = app.Popups[0].Node;

        app.Pointer.Click(k1);
        (bool, bool) afterPress = (app.Tree.MainWindow.Focus.Focused == k1.Node, app.Tree.MainWindow.Focus.HasScope(root));
        _ = app.Keyboard.Press(Key.Tab);
        bool onK2 = app.Tree.MainWindow.Focus.Focused == k2.Node;
        _ = app.Keyboard.Press(Key.Tab);
        bool backOnK1 = app.Tree.MainWindow.Focus.Focused == k1.Node;
        app.Pointer.Click(y);
        (bool, bool, int) afterY = (app.Tree.MainWindow.Focus.Focused == y.Node, app.Tree.MainWindow.Focus.HasScope(root), app.Popups.Count);
        Assert.True(app.Focus(k2));
        bool scopeAgain = app.Tree.MainWindow.Focus.HasScope(root);
        second.Set(true);
        _ = app.PumpAndSettle();
        app.Pointer.Click(l);
        second.Set(false);
        _ = app.PumpAndSettle();
        NodeHandle afterSecond = app.Tree.MainWindow.Focus.Focused;
        open.Set(false);
        _ = app.PumpAndSettle();

        Assert.Equal((true, true), afterPress);
        Assert.True(onK2);
        Assert.True(backOnK1);
        Assert.Equal((true, false, 1), afterY);
        Assert.True(scopeAgain);
        Assert.Equal(k2.Node, afterSecond);
        Assert.Equal(y.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// F6 and Shift+F6 move the focus to the first node of the front popup of Transient that has one, and back to the node it came
    /// from; while a modal popup is open, only a popup of Transient anchored in it counts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a focusable node X; an anchor with a popup of Transient of a column of a focusable K1; an anchor with a popup of
    ///   Transient of a box that takes no focus, placed to the right; an anchor with a modal popup that fills the window, of a column
    ///   of a focusable M and an anchor with a popup of Transient, placed to the right, of a focusable K3.
    ///
    /// Steps:
    /// - Focus X; read whether F6's action can be dispatched. Open the first two (the second in front) and settle; press F6, F6,
    ///   Shift+F6, Shift+F6, reading the focus after each. Open the modal popup and settle; focus M; press F6 and read whether it was
    ///   handled. Open the third popup of Transient and settle; press F6 twice, reading the focus after each.
    ///
    /// Expected:
    /// - Not dispatchable before. Then K1, X, K1, X. In the modal popup, F6 is not handled and M keeps the focus; with the third
    ///   open, K3, then M.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task F6_TogglesBetweenTheFrontTransientWithANode_AndTheNodeBefore_CountingOnlyTheModalsOwn()
    {
        var first = Signal.Create(false);
        var empty = Signal.Create(false);
        var modal = Signal.Create(false);
        var inModal = Signal.Create(false);
        Element x = default;
        Element k1 = default;
        Element m = default;
        Element k3 = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                x = Box().Width(100).Height(30).Focusable(),
                Box().Width(100).Height(30).Popup(first, () => Column(k1 = Box().Width(50).Height(30).Focusable()), TransientRight),
                Box().Width(100).Height(30).Popup(empty, () => Box().Width(50).Height(30), TransientRight),
                Box()
                    .Width(100)
                    .Height(30)
                    .Popup(
                        modal,
                        () =>
                            Column(
                                m = Box().Width(100).Height(30).Focusable(),
                                Box().Width(100).Height(30).Popup(inModal, () => k3 = Box().Width(50).Height(30).Focusable(), TransientRight)
                            ),
                        new PopupOptions { IsModal = true, Placement = PopupPlacement.Fill }
                    )
            )
        );
        Assert.True(app.Focus(x));
        bool before = x.CanDispatch(new PopupActions.ToggleFocus());
        first.Set(true);
        empty.Set(true);
        _ = app.PumpAndSettle();
        var steps = new List<NodeHandle>();
        void Press(KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = app.Keyboard.Press(Key.F6, modifiers);
            steps.Add(app.Tree.MainWindow.Focus.Focused);
        }

        Press();
        Press();
        Press(KeyModifiers.Shift);
        Press(KeyModifiers.Shift);
        modal.Set(true);
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(m));
        bool handledInModal = app.Keyboard.Press(Key.F6);
        steps.Add(app.Tree.MainWindow.Focus.Focused);
        inModal.Set(true);
        _ = app.PumpAndSettle();
        Press();
        Press();
        _ = app.PumpAndSettle();

        Assert.False(before);
        Assert.False(handledInModal);
        Assert.Equal([k1.Node, x.Node, k1.Node, x.Node, m.Node, k3.Node, m.Node], steps);
    }

    /// <summary>
    /// A popup of Transient whose anchor is outside the top modal popup goes right behind it, where the modal popup keeps the pointer
    /// from it, and a second such popup goes behind it too, after the first; one anchored in the modal popup goes in front and closes
    /// with it; after the modal popup closes, the two outside keep the order they opened in and take the pointer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of three 100 × 30 anchors: A, with a popup of Transient below it of a 100 × 30 box that counts clicks (at y 30 to
    ///   60); one with a modal popup that fills the window, holding a 100 × 30 anchor I at its top left with a popup of Transient,
    ///   placed to the right, of a 100 × 30 box that counts clicks; and B, with a popup of Transient placed to the right of a
    ///   100 × 30 box.
    ///
    /// Steps:
    /// - Open the modal popup and settle; open A's popup and settle; read the order of the popups; click (50, 45). Open I's popup and
    ///   settle; read the order; click (150, 15). Open B's popup and settle; read the order. Close the modal popup and settle; read
    ///   the order; click (50, 45).
    ///
    /// Expected:
    /// - A's popup, then the modal one; A's box counts nothing. Then A's, the modal, I's; I's box counts 1. Then A's, B's, the modal,
    ///   I's. Then A's and B's, with I's content gone; A's box counts 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transient_AnchoredOutsideTheTopModal_GoesBehindIt_AndInsideItInFront()
    {
        var modal = Signal.Create(false);
        var outside = Signal.Create(false);
        var inside = Signal.Create(false);
        var second = Signal.Create(false);
        int outsideClicks = 0;
        int insideClicks = 0;
        Element outsideContent = default;
        Element insideContent = default;
        Element secondContent = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box()
                    .Width(100)
                    .Height(30)
                    .Popup(outside, () => outsideContent = Box().Width(100).Height(30).OnClick(() => outsideClicks++), TransientBelow),
                Box()
                    .Width(100)
                    .Height(30)
                    .Popup(
                        modal,
                        () =>
                            Box(
                                Box()
                                    .Width(100)
                                    .Height(30)
                                    .Popup(inside, () => insideContent = Box().Width(100).Height(30).OnClick(() => insideClicks++), TransientRight)
                            ),
                        new PopupOptions { IsModal = true, Placement = PopupPlacement.Fill }
                    ),
                Box().Width(100).Height(30).Popup(second, () => secondContent = Box().Width(100).Height(30), TransientRight)
            )
        );
        modal.Set(true);
        _ = app.PumpAndSettle();
        outside.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle[] behind = [.. app.Popups.Select(static p => p.Node)];
        app.Pointer.Click(50, 45);
        int blocked = outsideClicks;
        inside.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle[] withInside = [.. app.Popups.Select(static p => p.Node)];
        app.Pointer.Click(150, 15);
        NodeHandle insideRoot = RootOf(app, insideContent);
        second.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle[] withSecond = [.. app.Popups.Select(static p => p.Node)];
        NodeHandle outsideRoot = RootOf(app, outsideContent);
        NodeHandle secondRoot = RootOf(app, secondContent);
        NodeHandle modalRoot = behind[1];
        modal.Set(false);
        _ = app.PumpAndSettle();
        NodeHandle[] afterModal = [.. app.Popups.Select(static p => p.Node)];
        app.Pointer.Click(50, 45);
        _ = app.PumpAndSettle();

        Assert.Equal(outsideRoot, behind[0]);
        Assert.Equal(0, blocked);
        Assert.Equal([outsideRoot, modalRoot, insideRoot], withInside);
        Assert.Equal(1, insideClicks);
        Assert.Equal([outsideRoot, secondRoot, modalRoot, insideRoot], withSecond);
        Assert.Equal([outsideRoot, secondRoot], afterModal);
        Assert.False(app.Tree.Nodes.IsAlive(insideContent.Node));
        Assert.Equal(1, outsideClicks);
    }

    /// <summary>
    /// The anchor of an open popup of Transient gets no Open pseudo-state and is not expandable to assistive technology, unlike the
    /// anchor of a standard popup; an anchor whose standard popup closes loses Open while a popup of Transient stays open from it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of two 100 × 30 anchors with open popups: the first with a standard one placed to the right and one of Transient
    ///   placed below it, the second with one of Transient placed to the right.
    ///
    /// Steps:
    /// - Settle; read each anchor's Open pseudo-state and whether the tree takes it for a popup's anchor. Close the standard popup
    ///   and settle; read the first anchor's Open pseudo-state and the popups.
    ///
    /// Expected:
    /// - The first anchor is Open and a popup's anchor; the second is neither. Then the first is not Open, with two popups open.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transient_AnchorIsNotOpen_AndNotExpandable()
    {
        var open = Signal.Create(true);
        var standardOpen = Signal.Create(true);
        Element standard = default;
        Element transient = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                standard = Box()
                    .Width(100)
                    .Height(30)
                    .Popup(standardOpen, () => Box().Width(50).Height(30), new PopupOptions { Placement = PopupPlacement.Right })
                    .Popup(open, () => Box().Width(50).Height(30), TransientBelow),
                transient = Box().Width(100).Height(30).Popup(open, () => Box().Width(50).Height(30), TransientRight)
            )
        );
        _ = app.PumpAndSettle();
        UiTree tree = app.Tree;

        PseudoState standardBefore = tree.Nodes.GetRef(standard.Node).Pseudo & PseudoState.Open;
        int before = app.Popups.Count;
        standardOpen.Set(false);
        _ = app.PumpAndSettle();

        Assert.Equal(3, before);
        Assert.Equal(PseudoState.Open, standardBefore);
        Assert.True(tree.IsPopupAnchor(standard.Node));
        Assert.Equal(PseudoState.None, tree.Nodes.GetRef(transient.Node).Pseudo & PseudoState.Open);
        Assert.False(tree.IsPopupAnchor(transient.Node));
        Assert.Equal(PseudoState.None, tree.Nodes.GetRef(standard.Node).Pseudo & PseudoState.Open);
        Assert.Equal(2, app.Popups.Count);
    }

    /// <summary>
    /// A modal popup that is not of the standard kind throws <see cref="ArgumentException"/> when it is made, and a modal standard
    /// popup does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose root function makes two popups on two boxes, catching what each throws: one with IsModal and ShowMode
    ///   Transient, one with IsModal alone.
    ///
    /// Steps:
    /// - Start the app.
    ///
    /// Expected:
    /// - The first throws <see cref="ArgumentException"/> naming the parameter <c>options</c>; the second throws nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Popup_ModalOfTransient_Throws_ModalStandardDoesNot()
    {
        var open = Signal.Create(false);
        Exception? transient = null;
        Exception? standard = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            transient = Record.Exception(() =>
                Box().Popup(open, () => Box(), new PopupOptions { IsModal = true, ShowMode = PopupShowMode.Transient })
            );
            standard = Record.Exception(() => Box().Popup(open, () => Box(), new PopupOptions { IsModal = true }));
            return Box();
        });

        ArgumentException thrown = Assert.IsType<ArgumentException>(transient);
        Assert.Equal("options", thrown.ParamName);
        Assert.Null(standard);
    }

    /// <summary>
    /// With a popup of Transient open, the frames of Tab into it, Esc out of it, F6 into it, and F6 out of it allocate nothing (design
    /// §7.3, "The three kinds of popup", what to measure 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a focusable node X with a focused look and an anchor with an open popup of Transient of a column of two focusable
    ///   boxes with a focused look; X focused; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: press Tab, Esc, F6, and F6, settling after each.
    ///
    /// Expected:
    /// - 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_TabEscAndF6IntoAndOutOfATransient_AllocateNothing()
    {
        var open = Signal.Create(true);
        var look = new PaintStyle { Background = new Paint(Color.FromRgb(0x336699)) };
        Element x = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                x = Box().Width(100).Height(30).Focusable().Focused(look),
                Box()
                    .Width(100)
                    .Height(30)
                    .Popup(
                        open,
                        () => Column(Box().Width(50).Height(30).Focusable().Focused(look), Box().Width(50).Height(30).Focusable().Focused(look)),
                        TransientRight
                    )
            )
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(x));
        void Step(int index)
        {
            _ = app.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
            _ = app.Keyboard.Press(Key.Escape);
            _ = app.PumpAndSettle();
            _ = app.Keyboard.Press(Key.F6);
            _ = app.PumpAndSettle();
            _ = app.Keyboard.Press(Key.F6);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        Assert.Equal(x.Node, app.Tree.MainWindow.Focus.Focused);
        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// When the focused node in a popup of Transient stops taking the focus, the popup's scope goes with the focus: the next Tab
    /// starts in the window again, not in the popup.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of focusable 100 × 30 nodes X and Y and a 100 × 30 anchor with a popup of Transient, placed to the right, of a
    ///   focusable 50 × 30 node K that a signal disables.
    ///
    /// Steps:
    /// - Focus X; open the popup and settle; F6; read the focus and the scope. Disable K and settle; read the focus and the scope;
    ///   press Tab and settle.
    ///
    /// Expected:
    /// - F6 gives K the focus and pushes the scope; disabling K empties the focus and pops the scope, the popup still open; Tab then
    ///   gives the focus to X, the first node of the window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transient_FocusedNodeLost_PopsItsScope_AndTabStartsInTheWindow()
    {
        var open = Signal.Create(false);
        var disabled = Signal.Create(false);
        Element x = default;
        Element k = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                x = Box().Width(100).Height(30).Focusable(),
                Box().Width(100).Height(30).Focusable(),
                Box().Width(100).Height(30).Popup(open, () => k = Box().Width(50).Height(30).Focusable().Disabled(disabled), TransientRight)
            )
        );
        Assert.True(app.Focus(x));
        open.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle root = app.Popups[0].Node;
        _ = app.Keyboard.Press(Key.F6);
        (bool, bool) afterF6 = (app.Tree.MainWindow.Focus.Focused == k.Node, app.Tree.MainWindow.Focus.HasScope(root));
        disabled.Set(true);
        _ = app.PumpAndSettle();
        (bool, bool, int) afterLoss = (app.Tree.MainWindow.Focus.Focused.IsNone, app.Tree.MainWindow.Focus.HasScope(root), app.Popups.Count);
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        Assert.Equal((true, true), afterF6);
        Assert.Equal((true, false, 1), afterLoss);
        Assert.Equal(x.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// Whether Tab can be dispatched, read by a computation, follows the focus into a popup of Transient: the scope the focus enters
    /// is the one Tab moves in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a focusable 100 × 30 node X and a 100 × 30 anchor with an open popup of Transient, placed to the right, of a
    ///   50 × 30 node K that takes the focus and is no stop of Tab.
    ///
    /// Steps:
    /// - Focus X and settle; read, through a computation, whether Tab can be dispatched from X; click K; read it again; press Esc and
    ///   settle; read it again.
    ///
    /// Expected:
    /// - Yes while X has the focus; no while K has it, as its popup has no stop of Tab; yes again after Esc gives the focus back to X.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_CanRun_FollowsTheFocusIntoAndOutOfATransient()
    {
        var open = Signal.Create(true);
        Element x = default;
        Element k = default;
        Computed<bool>? tab = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            x = Box().Width(100).Height(30).Focusable();
            tab = Computed.Create(() => x.CanDispatch(new FocusActions.Next(), x));
            return Column(
                x,
                Box().Width(100).Height(30).Popup(open, () => k = Box().Width(50).Height(30).Focusable().TabStop(false), TransientRight)
            );
        });
        Assert.True(app.Focus(x));
        _ = app.PumpAndSettle();
        var steps = new List<bool> { tab!.Get() };
        app.Pointer.Click(k);
        steps.Add(tab.Get());
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        steps.Add(tab.Get());

        Assert.Equal([true, false, true], steps);
        Assert.Equal(x.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// With light dismiss on, a press in a popup of Transient leaves it open, and a press on its anchor closes it: only the
    /// candidate list (kind 2) takes its anchor for inside (design §7.3, "Closing").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a 100 × 30 anchor with a popup of Transient with light dismiss on, placed to the right, of a 50 × 30 box.
    ///
    /// Steps:
    /// - Open it and settle; click the box and settle; read whether it is open; click the anchor and settle.
    ///
    /// Expected:
    /// - Open after the press in it; closed after the press on the anchor.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transient_LightDismiss_PressInsideKeepsIt_PressOnTheAnchorClosesIt()
    {
        var open = Signal.Create(true);
        Element anchor = default;
        Element content = default;
        var options = new PopupOptions
        {
            ShowMode = PopupShowMode.Transient,
            IsLightDismissEnabled = true,
            Placement = PopupPlacement.Right,
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(anchor = Box().Width(100).Height(30).Popup(open, () => content = Box().Width(50).Height(30), options))
        );
        _ = app.PumpAndSettle();
        app.Pointer.Click(content);
        _ = app.PumpAndSettle();
        bool afterInside = open.Get() && app.Popups.Count == 1;
        app.Pointer.Click(anchor);
        _ = app.PumpAndSettle();

        Assert.True(afterInside);
        Assert.False(open.Get());
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// The order of Tab in a standard popup's scope takes in a popup of Transient anchored in it, after its anchor; Tab then goes
    /// round inside the popup of Transient, Esc gives the focus back to the anchor, and Shift+Tab goes round inside the standard
    /// popup.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 × 30 box with an open standard popup, placed to the right, of a column of focusable 100 × 30 nodes S1, A, and S2; A
    ///   anchors an open popup of Transient, placed below it, of a focusable 50 × 30 node K.
    ///
    /// Steps:
    /// - Focus S1; press Tab three times, Esc, and Shift+Tab twice, reading the focus after each.
    ///
    /// Expected:
    /// - A, K, K, A, S1, S2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_InAStandardPopupsScope_TakesInATransientAnchoredInIt()
    {
        var open = Signal.Create(true);
        var transient = Signal.Create(true);
        Element s1 = default;
        Element a = default;
        Element s2 = default;
        Element k = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box()
                    .Width(100)
                    .Height(30)
                    .Popup(
                        open,
                        () =>
                        {
                            s1 = Box().Width(100).Height(30).Focusable();
                            a = Box()
                                .Width(100)
                                .Height(30)
                                .Focusable()
                                .Popup(transient, () => k = Box().Width(50).Height(30).Focusable(), TransientBelow);
                            s2 = Box().Width(100).Height(30).Focusable();
                            return Column(s1, a, s2);
                        },
                        new PopupOptions { Placement = PopupPlacement.Right }
                    )
            )
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(s1));
        var steps = new List<NodeHandle>();
        (Key Key, KeyModifiers Modifiers)[] keys =
        [
            (Key.Tab, KeyModifiers.None),
            (Key.Tab, KeyModifiers.None),
            (Key.Tab, KeyModifiers.None),
            (Key.Escape, KeyModifiers.None),
            (Key.Tab, KeyModifiers.Shift),
            (Key.Tab, KeyModifiers.Shift),
        ];
        foreach ((Key key, KeyModifiers modifiers) in keys)
        {
            _ = app.Keyboard.Press(key, modifiers);
            _ = app.PumpAndSettle();
            steps.Add(app.Tree.MainWindow.Focus.Focused);
        }

        Assert.Equal([a.Node, k.Node, k.Node, a.Node, s1.Node, s2.Node], steps);
    }

    /// <summary>
    /// A popup of Transient anchored in another one: the focus that enters the inner one keeps the outer one's scope and pushes its
    /// own, and Esc gives the focus back a step at a time, to the outer popup's node and then to the window's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a focusable 100 × 30 node X and a 100 × 30 anchor with an open popup of Transient, placed to the right, of a
    ///   focusable 100 × 30 node A1; A1 anchors an open popup of Transient, placed below it, of a focusable 50 × 30 node B1. Light
    ///   dismiss is off.
    ///
    /// Steps:
    /// - Focus X; click A1; click B1; read the focus and both scopes; press Esc and settle; read them; press Esc and settle; read
    ///   them.
    ///
    /// Expected:
    /// - B1 with both scopes; A1 with the outer scope alone; X with neither; both popups open throughout.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transient_InAnotherTransient_KeepsTheOuterScope_AndEscGivesTheFocusBackAStepAtATime()
    {
        var open = Signal.Create(true);
        Element x = default;
        Element a1 = default;
        Element b1 = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                x = Box().Width(100).Height(30).Focusable(),
                Box()
                    .Width(100)
                    .Height(30)
                    .Popup(
                        open,
                        () =>
                            a1 = Box()
                                .Width(100)
                                .Height(30)
                                .Focusable()
                                .Popup(open, () => b1 = Box().Width(50).Height(30).Focusable(), TransientBelow),
                        TransientRight
                    )
            )
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(x));
        app.Pointer.Click(a1);
        app.Pointer.Click(b1);
        NodeHandle outer = RootOf(app, a1);
        NodeHandle inner = RootOf(app, b1);
        var steps = new List<(NodeHandle Focused, bool Outer, bool Inner, int Popups)>();
        void Read() =>
            steps.Add(
                (
                    app.Tree.MainWindow.Focus.Focused,
                    app.Tree.MainWindow.Focus.HasScope(outer),
                    app.Tree.MainWindow.Focus.HasScope(inner),
                    app.Popups.Count
                )
            );

        Read();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        Read();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        Read();

        Assert.Equal([(b1.Node, true, true, 2), (a1.Node, true, false, 2), (x.Node, false, false, 2)], steps);
    }

    // The root of the popup a node of its content is in.
    private static NodeHandle RootOf(HeadlessApp app, Element content)
    {
        NodeHandle at = content.Node;
        while (!app.Tree.Nodes.GetRef(at).Parent.IsNone)
        {
            at = app.Tree.Nodes.GetRef(at).Parent;
        }

        return at;
    }

    /// <summary>
    /// An open popup of Transient that turns standard (as a command bar flyout does once its list opens) counts as standard from then
    /// on: it holds a focus scope while the focus is outside it, and the press outside it that closes it no longer reaches the node
    /// under it; one that stays Transient passes that press on. A popup that turned does not turn again, and its next opening is of
    /// Transient again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a focusable node X, a 100 × 30 anchor with a popup of Transient with light dismiss of a 50 × 30 focusable box,
    ///   placed to the right, and a 300 × 100 node that counts its clicks.
    ///
    /// Steps:
    /// - Focus X; open the popup and settle; turn it standard with options placed to the right that consume the outside press; read whether it turned,
    ///   whether it turns again, whether the focus has a scope for its root, and the count of popups of Transient; click the counting
    ///   node and settle; read whether it is open and the clicks. Open it again and settle; read whether it is of Transient and has no
    ///   scope; click the counting node; read the same.
    ///
    /// Expected:
    /// - It turned, does not turn again, has a scope, and no popup of Transient is left; the click closes it and is not counted. The
    ///   next opening is of Transient with no scope; the click closes it and is counted once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transient_TurnedStandardWhileOpen_TakesAScopeAndConsumesTheOutsidePress()
    {
        var open = Signal.Create(false);
        var options = new PopupOptions
        {
            ShowMode = PopupShowMode.Transient,
            IsLightDismissEnabled = true,
            Placement = PopupPlacement.Right,
        };
        int clicks = 0;
        Element x = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                x = Box().Width(100).Height(30).Focusable(),
                Box().Width(100).Height(30).Popup(open, () => Box().Width(50).Height(30).Focusable(), options),
                Box().Width(300).Height(100).OnClick(() => clicks++)
            )
        );
        app.SetActive(true);
        Assert.True(app.Focus(x));
        open.Set(true);
        _ = app.PumpAndSettle();
        PopupHandle popup = app.Tree.MainWindow.Popups.Opened[0];
        var standard = new PopupOptions { Placement = PopupPlacement.Right, ConsumeOutsidePress = true };
        bool turned = popup.Block.ShowStandard(standard);
        bool again = popup.Block.ShowStandard(standard);
        (bool, int) scope = (app.Tree.MainWindow.Focus.HasScope(popup.Root), app.Tree.MainWindow.Popups.TransientCount);
        app.Pointer.Click(150, 110);
        _ = app.PumpAndSettle();
        (bool, int) afterTurned = (open.Get(), clicks);

        open.Set(true);
        _ = app.PumpAndSettle();
        PopupHandle next = app.Tree.MainWindow.Popups.Opened[0];
        (bool, bool) reopened = (next.Options.IsTransientShow, app.Tree.MainWindow.Focus.HasScope(next.Root));
        app.Pointer.Click(150, 110);
        _ = app.PumpAndSettle();

        Assert.Equal((true, false), (turned, again));
        Assert.Equal((true, 0), scope);
        Assert.Equal((false, 0), afterTurned);
        Assert.Equal((true, false), reopened);
        Assert.Equal((false, 1), (open.Get(), clicks));
    }

    /// <summary>
    /// A popup of Transient that the focus is in, turned standard while open (design §7.3, "From kind 1 to standard";
    /// OverlayPopupHost.ShowStandard): the scope the focus opened in it becomes a standard one, F6 has no popup of Transient left
    /// to go to, and closing it gives the focus back to the node it came from and leaves no scope of Transient counted.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a focusable node X, a 100 × 30 anchor with a popup of Transient with light dismiss of a 50 × 30 focusable box
    ///   B, placed to the right, and a 300 × 100 node that counts its clicks.
    ///
    /// Steps:
    /// - Focus X; open the popup and settle; focus B; read whether F6 can move the focus. Turn it standard with options placed to
    ///   the right that consume the outside press; read whether it turned, whether the focus has a scope for its root, the count of
    ///   popups of Transient, whether F6 can move the focus, and the focus. Click the counting node and settle; read whether it is
    ///   open, the clicks, the focus, and whether F6 can move the focus. Open it again and settle; focus B, then X; read whether the
    ///   focus has a scope for its root (the count of scopes of Transient decides whether the focus that leaves pops it).
    ///
    /// Expected:
    /// - Before: F6 can move it. After turning: turned, a scope, none of Transient, F6 cannot move it, B focused. After the click:
    ///   closed, no click counted, X focused, F6 cannot move it. The next opening: no scope once the focus left it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transient_TurnedStandardWithTheFocusInside_KeepsItsScopeAndGivesTheFocusBack()
    {
        var open = Signal.Create(false);
        var options = new PopupOptions
        {
            ShowMode = PopupShowMode.Transient,
            IsLightDismissEnabled = true,
            Placement = PopupPlacement.Right,
        };
        int clicks = 0;
        Element x = default;
        Element b = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                x = Box().Width(100).Height(30).Focusable(),
                Box().Width(100).Height(30).Popup(open, () => b = Box().Width(50).Height(30).Focusable(), options),
                Box().Width(300).Height(100).OnClick(() => clicks++)
            )
        );
        app.SetActive(true);
        Assert.True(app.Focus(x));
        open.Set(true);
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(b));
        _ = app.PumpAndSettle();
        bool before = app.Tree.MainWindow.Focus.CanToggleTransientFocus();
        PopupHandle popup = app.Tree.MainWindow.Popups.Opened[0];
        bool turned = popup.Block.ShowStandard(new PopupOptions { Placement = PopupPlacement.Right, ConsumeOutsidePress = true });
        (bool, bool, int, bool, bool) after = (
            turned,
            app.Tree.MainWindow.Focus.HasScope(popup.Root),
            app.Tree.MainWindow.Popups.TransientCount,
            app.Tree.MainWindow.Focus.CanToggleTransientFocus(),
            app.Tree.MainWindow.Focus.Focused == b.Node
        );
        app.Pointer.Click(150, 110);
        _ = app.PumpAndSettle();
        (bool, int, bool, bool) closed = (
            open.Get(),
            clicks,
            app.Tree.MainWindow.Focus.Focused == x.Node,
            app.Tree.MainWindow.Focus.CanToggleTransientFocus()
        );

        open.Set(true);
        _ = app.PumpAndSettle();
        PopupHandle next = app.Tree.MainWindow.Popups.Opened[0];
        Assert.True(app.Focus(b));
        Assert.True(app.Focus(x));
        _ = app.PumpAndSettle();

        Assert.True(before);
        Assert.Equal((true, true, 0, false, true), after);
        Assert.Equal((false, 0, true, false), closed);
        Assert.False(app.Tree.MainWindow.Focus.HasScope(next.Root));
    }

    /// <summary>
    /// A press in the node an attached popup is placed against, outside its anchor, is inside the popup and leaves it open, as the
    /// press of an editable combo box's button does (design §7.3, "Closing" of "The three kinds of popup"); with that node gone, or
    /// with none given, the same press is outside and closes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row of a focusable 50 × 30 anchor and, beside it, a 50 × 30 box with a click handler that keeps the focus on a press and
    ///   shows while a signal holds; the anchor's popup of Attached, of a 100 × 30 box below. Cases: the popup placed against the box beside the anchor
    ///   ("live"), against that box after it is gone ("dead"), and against nothing ("none").
    ///
    /// Steps:
    /// - Focus the anchor; open the popup and settle. For "dead", hide the box beside the anchor and settle, and read whether its node
    ///   lives. Press and release at (75, 15), where that box is or was; settle; read whether the popup is open and the focus.
    ///
    /// Expected:
    /// - "live": still open, one popup, the focus on the anchor. "dead" (the box's node no longer lives) and "none": closed, no
    ///   popup.
    /// </remarks>
    /// <param name="target">Which node the popup is placed against.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("live")]
    [InlineData("dead")]
    [InlineData("none")]
    public async Task Attached_PressInThePlacementTarget_KeepsItOpen_OnlyWhileTheTargetLives(string target)
    {
        var open = Signal.Create(false);
        var shows = Signal.Create(true);
        Element anchor = default;
        Element beside = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element side = Show(shows, () => beside = Box().Width(50).Height(30).KeepsFocusOnPress().OnClick(static () => { }));
            anchor = Box().Width(50).Height(30).Focusable();
            var options = new PopupOptions { ShowMode = PopupShowMode.Attached, PlacementTarget = target == "none" ? default : beside.Node };
            _ = anchor.Popup(open, () => Box().Width(100).Height(30), options);
            return Row(anchor, side);
        });
        Assert.True(app.Focus(anchor));
        open.Set(true);
        _ = app.PumpAndSettle();
        if (target == "dead")
        {
            shows.Set(false);
            _ = app.PumpAndSettle();
            Assert.False(app.Tree.Nodes.IsAlive(beside.Node));
        }

        app.Pointer.Click(75, 15);
        _ = app.PumpAndSettle();

        bool live = target == "live";
        Assert.Equal((live, live ? 1 : 0), (open.Get(), app.Popups.Count));
        if (live)
        {
            Assert.Equal(anchor.Node, app.Tree.MainWindow.Focus.Focused);
        }
    }
}
