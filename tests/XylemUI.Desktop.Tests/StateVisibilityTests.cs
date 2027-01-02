using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The visibility a look of a state sets in place of the node's own (row G1, design §2.13, "状態の間だけ見せる"), in a headless app:
// a list row's button starts hidden, and its row's group looks show it. The window is 800 × 600 at a scale of 1; each row is a
// 200 × 40 box marked with a state group's key, whose first child is a blue 30 × 20 button at (0, 0) of the row.
public sealed class StateVisibilityTests
{
    private static readonly Color Blue = Color.FromRgb(0x0000FF);
    private static readonly PaintStyle Shown = new() { Visibility = Visibility.Visible };
    private static readonly PaintStyle Unshown = new() { Visibility = Visibility.Hidden };

    /// <summary>
    /// A hidden button that its row's group hovered look shows is shown while the row is hovered, from the change of the state on and
    /// with no layout, and hidden again when the pointer leaves: shown, it is drawn and in the accessibility tree; hidden, it is
    /// neither, and it keeps its place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a row holding a button (hidden, with the group hovered look <c>Visibility = Visible</c>) and a 30 × 20 box after
    ///   the row; the accessibility tree made.
    ///
    /// Steps:
    /// - Settle; read whether the button is hidden, the blue fills, the groups of the accessibility tree, and the rectangles of the
    ///   button and of the box. Move to (150, 20), over the row and not the button; read whether it is hidden and the layout roots;
    ///   settle; read the rest again. Move to (500, 500); read whether it is hidden; settle; read the rest.
    ///
    /// Expected:
    /// - Hidden, no blue, no group. Over the row: shown at once with no layout root; then blue drawn, one group, the same
    ///   rectangles. Out: hidden at once; then no blue, no group, the same rectangles.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GroupHovered_ShowsTheButton_WhileTheRowIsHovered_AndHidesItOnTheLeave()
    {
        var key = new StateGroup();
        Element button = default;
        Element after = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Row(key, button = Button().GroupHovered(key, Shown)), after = Box().Width(30).Height(20))
        );
        _ = app.PumpAndSettle();
        var seen = new List<(bool Blue, int Groups, Rect Button, Rect After)> { Read() };
        bool hiddenAtFirst = Hidden(app, button);

        app.Pointer.Move(150, 20);
        (bool Hidden, int LayoutRoots) entered = (Hidden(app, button), app.Tree.MainWindow.LayoutRoots.Count);
        _ = app.PumpAndSettle();
        seen.Add(Read());
        app.Pointer.Move(500, 500);
        bool left = Hidden(app, button);
        _ = app.PumpAndSettle();
        seen.Add(Read());

        var place = (new Rect(0, 0, 30, 20), new Rect(0, 40, 30, 20));
        Assert.True(hiddenAtFirst);
        Assert.Equal((false, 0), entered);
        Assert.True(left);
        Assert.Equal([(false, 0, place.Item1, place.Item2), (true, 1, place.Item1, place.Item2), (false, 0, place.Item1, place.Item2)], seen);

        (bool, int, Rect, Rect) Read() =>
            (Fills(app).Contains(Blue), app.FindByRole(SemanticsRole.Group).Count, app.Tree.GetRect(button.Node), app.Tree.GetRect(after.Node));
    }

    /// <summary>
    /// A button hidden while no look shows it is not hit: a click on its area reaches the row and gives the button no focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row that counts its clicks, holding a button that counts its clicks, hidden, with the group focus-within look
    ///   <c>Visibility = Visible</c> alone.
    ///
    /// Steps:
    /// - Settle; click (10, 10), over the button's area; settle; read the counts, the focus, and whether the button is hidden.
    ///
    /// Expected:
    /// - The row counts 1 and the button 0; the button is not focused and stays hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Hidden_IsNotHit_AndTakesNoFocusFromThePointer()
    {
        var key = new StateGroup();
        int rowClicks = 0;
        int buttonClicks = 0;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Row(key, button = Button().OnClick(() => buttonClicks++).GroupFocusWithin(key, Shown)).OnClick(() => rowClicks++))
        );
        _ = app.PumpAndSettle();

        app.Pointer.Click(10, 10);
        _ = app.PumpAndSettle();

        Assert.Equal((1, 0), (rowClicks, buttonClicks));
        Assert.NotEqual(button.Node, app.Tree.MainWindow.Focus.Focused);
        Assert.True(Hidden(app, button));
    }

    /// <summary>
    /// A hidden button that its row's group focus-within look shows stays in the order of Tab, both ways: Tab gives it the focus and
    /// shows it before any frame, the next Tab moves on and hides it, and Shift+Tab from the next row's button comes back to it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a focusable box "before", two rows each holding a button (hidden, with the group hovered and focus-within looks
    ///   <c>Visibility = Visible</c>, as the Todo sample's), and a focusable box "after"; each 20 × 20 but the rows.
    ///
    /// Steps:
    /// - Focus "before"; Tab; read the focus and whether the first button is hidden. Settle; Tab; read the focus and whether each
    ///   button is hidden. Settle; Shift+Tab; read the focus and whether each button is hidden. Settle.
    ///
    /// Expected:
    /// - The first button, shown; the second button, the first hidden and the second shown; the first button again, shown, and the
    ///   second hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GroupFocusWithin_KeepsTheHiddenButtonInTheOrderOfTab_BothWays()
    {
        var key = new StateGroup();
        Element before = default;
        Element first = default;
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                before = FocusableBox(),
                Row(key, first = Button().GroupHovered(key, Shown).GroupFocusWithin(key, Shown)),
                Row(key, second = Button().GroupHovered(key, Shown).GroupFocusWithin(key, Shown)),
                FocusableBox()
            )
        );
        _ = app.PumpAndSettle();

        _ = app.Focus(before);
        _ = app.Keyboard.Press(Key.Tab);
        (NodeHandle, bool) toFirst = (app.Tree.MainWindow.Focus.Focused, Hidden(app, first));
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab);
        (NodeHandle, bool, bool) toSecond = (app.Tree.MainWindow.Focus.Focused, Hidden(app, first), Hidden(app, second));
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
        (NodeHandle, bool, bool) back = (app.Tree.MainWindow.Focus.Focused, Hidden(app, first), Hidden(app, second));
        _ = app.PumpAndSettle();

        Assert.Equal((first.Node, false), toFirst);
        Assert.Equal((second.Node, true, false), toSecond);
        Assert.Equal((first.Node, false, true), back);
    }

    /// <summary>
    /// When the window stops being active, the focused button its row's focus-within look shows is hidden with the focus states, and
    /// keeps the focus, as every focused node does (design §7, "The window's activation"); when the window is active again, it takes
    /// the states back and is shown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a focusable box "before" and a row holding a button hidden, with the group focus-within look
    ///   <c>Visibility = Visible</c>.
    ///
    /// Steps:
    /// - Focus "before"; Tab to the button; settle. Make the window inactive; settle; read the focus and whether the button is hidden.
    ///   Make it active again; settle; read them again.
    ///
    /// Expected:
    /// - Inactive: the focus on the button, which is hidden. Active: the focus on the button, which is shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GroupFocusWithin_InactiveWindow_HidesTheButton_AndKeepsItsFocus()
    {
        var key = new StateGroup();
        Element before = default;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(before = FocusableBox(), Row(key, button = Button().GroupFocusWithin(key, Shown)))
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(before);
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        app.SetActive(false);
        _ = app.PumpAndSettle();
        (NodeHandle, bool) inactive = (app.Tree.MainWindow.Focus.Focused, Hidden(app, button));
        app.SetActive(true);
        _ = app.PumpAndSettle();

        Assert.Equal((button.Node, true), inactive);
        Assert.Equal((button.Node, false), (app.Tree.MainWindow.Focus.Focused, Hidden(app, button)));
    }

    /// <summary>
    /// A hidden node that its own focused look shows stays in the order of Tab and is shown while focused; a hidden node that only a
    /// hovered look shows is passed over by Tab, and cannot be given the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a focusable box "before", a row holding a button hidden with the group hovered look
    ///   <c>Visibility = Visible</c> alone, a focusable box "own", hidden, with the focused look <c>Visibility = Visible</c>, and a
    ///   focusable box "after".
    ///
    /// Steps:
    /// - Focus "before"; Tab; read the focus and whether "own" is hidden. Settle; Tab; read the focus and whether "own" is hidden.
    ///   Try to focus the row's button.
    ///
    /// Expected:
    /// - "own", shown; "after", "own" hidden again; the button takes no focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnFocusedLook_KeepsTheNodeInTheOrderOfTab_AndAHoveredLookDoesNot()
    {
        var key = new StateGroup();
        Element before = default;
        Element button = default;
        Element own = default;
        Element after = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                before = FocusableBox(),
                Row(key, button = Button().GroupHovered(key, Shown)),
                own = FocusableBox().Visibility(Visibility.Hidden).Focused(Shown),
                after = FocusableBox()
            )
        );
        _ = app.PumpAndSettle();

        _ = app.Focus(before);
        _ = app.Keyboard.Press(Key.Tab);
        (NodeHandle, bool) toOwn = (app.Tree.MainWindow.Focus.Focused, Hidden(app, own));
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab);
        (NodeHandle, bool) toAfter = (app.Tree.MainWindow.Focus.Focused, Hidden(app, own));
        bool buttonFocused = app.Focus(button);
        _ = app.PumpAndSettle();

        Assert.Equal((own.Node, false), toOwn);
        Assert.Equal((after.Node, true), toAfter);
        Assert.False(buttonFocused);
    }

    /// <summary>
    /// A node's own hovered look cannot show it: hidden, it takes no hit, so the state does not come (design §2.13).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 100 × 100 box, hidden, with the hovered look <c>Visibility = Visible</c>.
    ///
    /// Steps:
    /// - Settle; move to (50, 50); settle; read whether the box is hovered and hidden.
    ///
    /// Expected:
    /// - Not hovered, hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnHoveredLook_CannotShowAHiddenNode()
    {
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(box = Box().Width(100).Height(100).Visibility(Visibility.Hidden).Hovered(Shown))
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(50, 50);
        _ = app.PumpAndSettle();

        Assert.Equal(PseudoState.None, app.Tree.Nodes.GetRef(box.Node).Pseudo & PseudoState.Hovered);
        Assert.True(Hidden(app, box));
    }

    /// <summary>
    /// The look replaces the node's own visibility both ways, and the own value is kept apart: set while the look holds, it does not
    /// show, and it comes back when the look no longer holds.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two rows: the first holds a button whose visibility is a signal at Hidden, with the group hovered look
    ///   <c>Visibility = Visible</c>; the second (at y 40) holds a visible button with the group hovered look
    ///   <c>Visibility = Hidden</c>.
    ///
    /// Steps:
    /// - Move over the first row; set the signal to Visible and read whether the first button is hidden; set it to Hidden and read;
    ///   move over the second row and read both buttons. Set the signal to Visible; move to (500, 500) and read both.
    ///
    /// Expected:
    /// - Over the first row the first button is shown whatever the signal; over the second row the first is hidden (its own value)
    ///   and the second is hidden (its look). Out, with the signal at Visible, both are shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Look_ReplacesTheOwnVisibility_AndTheOwnValueComesBack()
    {
        var key = new StateGroup();
        var visibility = Signal.Create(Visibility.Hidden);
        Element first = default;
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box(first = ButtonShown().Visibility(visibility).GroupHovered(key, Shown)).Width(200).Height(40).StateGroup(key),
                Box(second = ButtonShown().GroupHovered(key, Unshown)).Width(200).Height(40).StateGroup(key)
            )
        );
        _ = app.PumpAndSettle();

        app.Pointer.Move(150, 20);
        visibility.Set(Visibility.Visible);
        bool shownByBoth = Hidden(app, first);
        visibility.Set(Visibility.Hidden);
        bool shownByLook = Hidden(app, first);
        _ = app.PumpAndSettle();
        app.Pointer.Move(150, 60);
        (bool, bool) overSecond = (Hidden(app, first), Hidden(app, second));
        visibility.Set(Visibility.Visible);
        _ = app.PumpAndSettle();
        app.Pointer.Move(500, 500);
        (bool, bool) outside = (Hidden(app, first), Hidden(app, second));
        _ = app.PumpAndSettle();

        Assert.Equal((false, false), (shownByBoth, shownByLook));
        Assert.Equal((true, true), overSecond);
        Assert.Equal((false, false), outside);
    }

    /// <summary>
    /// The looks lie over each other in the order of every look (design §2.13, question 5): of the states that hold, the strongest
    /// look that sets a visibility wins, and the node's own look lies over its group's look of the same state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row holding a button, hidden, with the group looks hovered <c>Visible</c> and pressed <c>Hidden</c>, the group checked
    ///   look <c>Visible</c>, and its own checked look <c>Hidden</c>.
    ///
    /// Steps:
    /// - Set the row's states and the button's, reading whether the button is hidden after each: the row hovered; pressed too; not
    ///   pressed; not hovered and checked; the button checked too.
    ///
    /// Expected:
    /// - Shown, hidden, shown, shown, hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Order_TheStrongestLookWins_AndTheOwnLiesOverTheGroups()
    {
        var key = new StateGroup();
        Element row = default;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(row = Row(key, button = Button().GroupHovered(key, Shown).GroupPressed(key, Unshown).GroupChecked(key, Shown).Checked(Unshown)))
        );
        _ = app.PumpAndSettle();
        UiTree tree = app.Tree;
        var seen = new List<bool>();

        tree.SetPseudoState(row.Node, PseudoState.Hovered, on: true);
        seen.Add(Hidden(app, button));
        tree.SetPseudoState(row.Node, PseudoState.Pressed, on: true);
        seen.Add(Hidden(app, button));
        tree.SetPseudoState(row.Node, PseudoState.Pressed, on: false);
        seen.Add(Hidden(app, button));
        tree.SetPseudoState(row.Node, PseudoState.Hovered, on: false);
        tree.SetPseudoState(row.Node, PseudoState.Checked, on: true);
        seen.Add(Hidden(app, button));
        tree.SetPseudoState(button.Node, PseudoState.Checked, on: true);
        seen.Add(Hidden(app, button));
        _ = app.PumpAndSettle();

        Assert.Equal([false, true, false, false, true], seen);
    }

    /// <summary>
    /// A mark counts the dependents whose group looks set a visibility through every change, and a change of its states walks no
    /// node while the count is 0; a mark taken away or put back changes what the button resolves to at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row m of key k holding a box s, which holds a button a (hidden, group hovered look <c>Visible</c> of k) and a box b with a
    ///   group hovered look of a background of k alone.
    ///
    /// Steps:
    /// - Read m's count; hover m and take the hover away, reading the walks. Then read m's count after each of: clear a's look (and
    ///   hover m and take it away, reading the walks); give it back; take s out; put it back; mark s with k (s's count read too);
    ///   take s's mark away; give a a look of another key j; give it the look of k again. Hover m and read whether a is hidden; take
    ///   m's mark away and read; mark m again and read, with m's count; remove a and read m's count.
    ///
    /// Expected:
    /// - Counts: 1, 0, 1, 0, 1, 0 with s at 1, 1, 0, 1, 1, 0. The hover with a count of 1 walks; with b's look alone it walks no
    ///   node. a is shown while m is hovered, hidden once m's mark is taken away, and shown again when it is back.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Counts_FollowEveryChange_AndACountOfZeroWalksNothing()
    {
        var key = new StateGroup();
        Element m = default;
        Element s = default;
        Element a = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                m = Box(
                        s = Elements.Row(
                            a = Button().GroupHovered(key, Shown),
                            Box().Width(20).Height(20).GroupHovered(key, new PaintStyle { Background = new Paint(Blue) })
                        )
                    )
                    .Width(200)
                    .Height(40)
                    .StateGroup(key)
            )
        );
        _ = app.PumpAndSettle();
        UiTree tree = app.Tree;
        var counts = new List<int> { Shows(m) };

        long walks = tree.ShowWalks;
        tree.SetPseudoState(m.Node, PseudoState.Hovered, on: true);
        long walkedWithOne = tree.ShowWalks - walks;
        tree.SetPseudoState(m.Node, PseudoState.Hovered, on: false);
        tree.SetGroupStyle(a.Node, key, PseudoState.Hovered, null);
        counts.Add(Shows(m));
        walks = tree.ShowWalks;
        tree.SetPseudoState(m.Node, PseudoState.Hovered, on: true);
        tree.SetPseudoState(m.Node, PseudoState.Hovered, on: false);
        long walkedWithNone = tree.ShowWalks - walks;
        tree.SetGroupStyle(a.Node, key, PseudoState.Hovered, Shown);
        counts.Add(Shows(m));
        tree.DetachAfter(m.Node, default, s.Node);
        counts.Add(Shows(m));
        tree.AppendChild(m.Node, s.Node);
        counts.Add(Shows(m));
        tree.SetStateGroup(s.Node, key);
        counts.Add(Shows(m));
        counts.Add(Shows(s));
        tree.SetStateGroup(s.Node, null);
        counts.Add(Shows(m));
        tree.SetGroupStyle(a.Node, new StateGroup(), PseudoState.Hovered, Shown);
        counts.Add(Shows(m));
        tree.SetGroupStyle(a.Node, key, PseudoState.Hovered, Shown);
        counts.Add(Shows(m));
        tree.SetPseudoState(m.Node, PseudoState.Hovered, on: true);
        bool hovered = Hidden(app, a);
        tree.SetStateGroup(m.Node, null);
        bool unmarked = Hidden(app, a);
        tree.SetStateGroup(m.Node, key);
        bool marked = Hidden(app, a);
        counts.Add(Shows(m));
        tree.Remove(a.Node);
        counts.Add(Shows(m));
        _ = app.PumpAndSettle();

        Assert.True(walkedWithOne > 0);
        Assert.Equal(0, walkedWithNone);
        Assert.Equal([1, 0, 1, 0, 1, 0, 1, 1, 0, 1, 1, 0], counts);
        Assert.Equal((false, true, false), (hovered, unmarked, marked));

        int Shows(Element mark) => tree.Nodes.GetRef(mark.Node).Input?.GroupShowDependents ?? 0;
    }

    /// <summary>
    /// A look whose visibility is not a value of <see cref="Visibility"/> is refused, as the node's own visibility is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box in a headless app.
    ///
    /// Steps:
    /// - Give it a group hovered look and a hovered look of <c>Visibility = (Visibility)2</c>.
    ///
    /// Expected:
    /// - <see cref="ArgumentOutOfRangeException"/> both times.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task UndefinedValue_Throws()
    {
        var key = new StateGroup();
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => box = Box().Width(10).Height(10));
        _ = app.PumpAndSettle();
        var wrong = new PaintStyle { Visibility = (Visibility)2 };

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => app.Tree.SetGroupStyle(box.Node, key, PseudoState.Hovered, wrong));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => app.Tree.SetHoveredStyle(box.Node, wrong));
    }

    /// <summary>
    /// Moving the pointer in and out of a row whose button its group hovered look shows allocates nothing in the steady state
    /// (design §2.13, "状態の間だけ見せる", and §11.3, scenario 2), with the accessibility tree made or not: a node shown again takes
    /// the accessibility node kept while it was hidden (design §4.4.1, "隠したノードの節").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of two rows, each holding a button (hidden, with the group hovered and focus-within looks <c>Visible</c>); warmed
    ///   up with 20 iterations. By the case, the accessibility tree made before the warm-up, or not.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: move over the first row on an even index and
    ///   over the second on an odd one; settle.
    ///
    /// Expected:
    /// - 0 bytes in every window, in both cases; after the loop the second row's button is shown and the first's hidden.
    /// </remarks>
    /// <param name="tree">Whether the accessibility tree is made.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SteadyState_HoverOfTheRows_AllocatesNothing(bool tree)
    {
        var key = new StateGroup();
        Element first = default;
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Row(key, first = Button().GroupHovered(key, Shown).GroupFocusWithin(key, Shown)),
                Row(key, second = Button().GroupHovered(key, Shown).GroupFocusWithin(key, Shown))
            )
        );
        _ = app.PumpAndSettle();
        if (tree)
        {
            _ = app.AccessibilityTree();
        }

        void Step(int index)
        {
            app.Pointer.Move(150, index % 2 == 0 ? 20 : 60);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        PerformanceAssert.DoesNotAllocate(1_000, Step);
        Assert.True(Hidden(app, first));
        Assert.False(Hidden(app, second));
    }

    // A 200 × 40 row marked with the key, holding the button.
    private static Element Row(StateGroup key, Element button) => Box(button).Width(200).Height(40).StateGroup(key);

    // A blue 30 × 20 focusable button, hidden: the looks of a test show it.
    private static Element Button() => ButtonShown().Visibility(Visibility.Hidden);

    private static Element ButtonShown() => Box().Width(30).Height(20).Background(new Paint(Blue)).Focusable();

    private static Element FocusableBox() => Box().Width(20).Height(20).Focusable();

    private static bool Hidden(HeadlessApp app, Element element) => app.Tree.Nodes.GetRef(element.Node).Input!.Invisible;

    // The colors of the rectangles the last frame filled.
    private static List<Color> Fills(HeadlessApp app)
    {
        var fills = new List<Color>();
        DisplayListReader reader = app.Frames.List.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.FillRect:
                    fills.Add(reader.ReadFillRect().Color);
                    break;
                case CommandTag.GlyphRun:
                    _ = reader.ReadGlyphRun();
                    break;
                case CommandTag.Shape:
                    _ = reader.ReadShape();
                    break;
                case CommandTag.Pop:
                    reader.ReadPop();
                    break;
                case CommandTag.Shadow:
                    _ = reader.ReadShadow();
                    break;
                case CommandTag.PushOpacity:
                    _ = reader.ReadGroup();
                    break;
                case CommandTag.PushState:
                    _ = reader.ReadState(out _);
                    break;
                default:
                    _ = reader.ReadCurve();
                    break;
            }
        }

        return fills;
    }
}
