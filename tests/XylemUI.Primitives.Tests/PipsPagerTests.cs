using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The pips pager (row B5's seventh PR, design §13.1, "The navigation group", "PipsPager") in a headless window of 800 × 600. Unless a
// test says otherwise, it has 10 pages, the first selected, and shows 5 pips. Each pip's look is a box 10 × 10, 20 wide while it is
// selected, with no text, as a text needs HarfBuzz, which this project does not load on Linux and macOS; each button's content is a
// box 16 × 16. A focusable "editor" box comes before the pager and another, "other", after it, in a box that counts the pager's
// actions and the keys that reach it.
public sealed class PipsPagerTests
{
    /// <summary>
    /// A press, Enter, and Space on a pip select its page; the look's selected state follows the selection.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10 pages, the first selected.
    ///
    /// Steps:
    /// - Click pip 3; read the selection and pip 3's and pip 0's looks. Focus pip 1; press Enter; read the selection. Focus pip 4;
    ///   press Space; read the selection.
    ///
    /// Expected:
    /// - 3, pip 3 selected and pip 0 not; then 1; then 4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressEnterAndSpace_SelectThePipsPage()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.App.Pointer.Click(scene.Pip(3));
        _ = scene.App.PumpAndSettle();
        (int, bool, bool) clicked = (scene.Selected.Get(), scene.Look(3).IsSelected.Get(), scene.Look(0).IsSelected.Get());
        _ = scene.App.Focus(scene.Pip(1));
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        int entered = scene.Selected.Get();
        _ = scene.App.Focus(scene.Pip(4));
        _ = scene.App.Keyboard.Press(Key.Space);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((3, true, false), clicked);
        Assert.Equal(1, entered);
        Assert.Equal(4, scene.Selected.Get());
    }

    /// <summary>
    /// Tab stops once in the row, coming from outside at the selected pip; the left and the right arrows move only the focus and stop
    /// at the ends, where the action goes on to the ancestors; Shift+Tab leaves from the focused pip, and Tab comes back to the
    /// selected pip (design §13.1, the table of the keys, Q15; WinUI's PipsPager.cpp lines 160 to 190 and 589 to 610).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 4 pages, page 1 selected; the editor focused.
    ///
    /// Steps:
    /// - Tab; Right; Right; Right; Left; Left; Left; Left; Shift+Tab; Tab; Tab; read the focus after each; read the selection.
    ///
    /// Expected:
    /// - 1, 2, 3, 3, 2, 1, 0, 0, editor, 1, other; the selection 1. The box got FocusNext at 3 and FocusPrevious at 0, and nothing
    ///   else.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_StopOnce_AndTheArrowsMoveTheFocusOnly()
    {
        await using Scene scene = await Scene.StartAsync(count: 4, selected: 1);
        _ = scene.App.Focus(scene.Editor);
        var seen = new List<string>();

        void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.FocusedName());
        }

        Press(Key.Tab);
        foreach (Key key in (Key[])[Key.Right, Key.Right, Key.Right, Key.Left, Key.Left, Key.Left, Key.Left])
        {
            Press(key);
        }

        Press(Key.Tab, KeyModifiers.Shift);
        Press(Key.Tab);
        Press(Key.Tab);

        Assert.Equal(["1", "2", "3", "3", "2", "1", "0", "0", "editor", "1", "other"], seen);
        Assert.Equal(1, scene.Selected.Get());
        Assert.Equal(["FocusNext", "FocusPrevious"], scene.Reached);
    }

    /// <summary>
    /// The arrows with Shift, Home, End, and the arrows across the row are not the pager's: the key goes on to the ancestors and the
    /// focus stays (design §13.1, "測ること", the keys with Shift; the table of the keys, "左右（縦は上下）").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10 pages; pip 2 focused. Then a vertical pager, pip 2 focused.
    ///
    /// Steps:
    /// - Shift+Left; Shift+Right; Home; End; Up; Down; read the focus after each. In the vertical pager: Down; Up; Left; Right;
    ///   Shift+Down; read the focus after each.
    ///
    /// Expected:
    /// - 2 each time; the box got the six keys and no action. In the vertical pager: 3, 2, 2, 2, 2; the box got Left, Right, and
    ///   Shift+Down, and no action.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_NotAlongTheRow_GoOnToTheAncestors()
    {
        await using Scene horizontal = await Scene.StartAsync();
        string[] across = Presses(
            horizontal,
            [
                (Key.Left, KeyModifiers.Shift),
                (Key.Right, KeyModifiers.Shift),
                (Key.Home, KeyModifiers.None),
                (Key.End, KeyModifiers.None),
                (Key.Up, KeyModifiers.None),
                (Key.Down, KeyModifiers.None),
            ]
        );
        await using Scene vertical = await Scene.StartAsync(vertical: true);
        string[] down = Presses(
            vertical,
            [
                (Key.Down, KeyModifiers.None),
                (Key.Up, KeyModifiers.None),
                (Key.Left, KeyModifiers.None),
                (Key.Right, KeyModifiers.None),
                (Key.Down, KeyModifiers.Shift),
            ]
        );

        Assert.Equal(["2", "2", "2", "2", "2", "2"], across);
        Assert.Equal([Key.Left, Key.Right, Key.Home, Key.End, Key.Up, Key.Down], horizontal.Keys);
        Assert.Empty(horizontal.Reached);
        Assert.Equal(["3", "2", "2", "2", "2"], down);
        Assert.Equal([Key.Left, Key.Right, Key.Down], vertical.Keys);
        Assert.Empty(vertical.Reached);

        static string[] Presses(Scene scene, (Key Key, KeyModifiers Modifiers)[] presses)
        {
            _ = scene.App.Focus(scene.Pip(2));
            _ = scene.App.PumpAndSettle();
            var seen = new List<string>();
            foreach ((Key key, KeyModifiers modifiers) in presses)
            {
                _ = scene.App.Keyboard.Press(key, modifiers);
                _ = scene.App.PumpAndSettle();
                seen.Add(scene.FocusedName());
            }

            return [.. seen];
        }
    }

    /// <summary>
    /// With more pages than MaxVisiblePips, the row shows that many pips with the selected one in their middle, those of the end at
    /// the ends, and moves to take in the focused pip while it lies outside them; with no more pages than that, it shows them all
    /// (design §13.1, "PipsPager", PR #1262's question 1; WinUI's ScrollToCenterOfViewport, Avalonia's ScrollToSelectedPip).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10 pages, 5 shown; pips 10 wide, the selected one 20.
    ///
    /// Steps:
    /// - Read the width of the box that clips the row and where the row lies in it, with page 0, 5, and 9 selected. Select page 0;
    ///   Tab into the row from the editor; press Right five times; read them again. Make the pages 4; read them again.
    ///
    /// Expected:
    /// - Page 0: 60 wide, the row at 0. Page 5: 60, the row at -30 (pips 3 to 7). Page 9: 60, at -50 (pips 5 to 9). Focus on pip 5
    ///   with page 0 selected: 50, at -20 (pips 1 to 5). 4 pages: 50 wide (all), at 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ManyPages_ShowMaxVisiblePips_AroundTheSelectedPip()
    {
        await using Scene scene = await Scene.StartAsync();
        var seen = new List<(float, float)>();
        foreach (int page in (int[])[0, 5, 9])
        {
            scene.Selected.Set(page);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.Window());
        }

        scene.Selected.Set(0);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Editor);
        _ = scene.App.Keyboard.Press(Key.Tab);
        for (int i = 0; i < 5; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Right);
            _ = scene.App.PumpAndSettle();
        }

        seen.Add(scene.Window());
        scene.Count.Set(4);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.Window());

        Assert.Equal([(60, 0), (60, -30), (60, -50), (50, -20), (50, 0)], seen);
    }

    /// <summary>
    /// The buttons go to the page before and after; at an end they are disabled and keep their place with no opacity, unless Wrap
    /// goes round, when they go to the other end; with one page Wrap does not go round (design §13.1, Q15; WinUI's
    /// OnPreviousButtonClicked and OnNextButtonClicked, PipsPager.cpp lines 522 to 565, and UpdateIndividualNavigationButtonVisualState,
    /// lines 192 to 220).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 3 pages, page 0 selected, both buttons Visible; then the same with Wrap.
    ///
    /// Steps:
    /// - Without Wrap: read the previous button's opacity and disabled state; click next twice; read the selection and the next
    ///   button's state. With Wrap: read the previous button's state; click it; read the selection; click next; read it. Make the
    ///   pages 1; read the next button's state.
    ///
    /// Expected:
    /// - Without Wrap: previous (0, disabled); 2, next (0, disabled), and the width it takes unchanged. With Wrap: previous (1,
    ///   enabled); 2; 0. One page: next (0, disabled).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Buttons_StepThePages_AndStopOrWrapAtTheEnds()
    {
        await using Scene plain = await Scene.StartAsync(count: 3, previous: PagerButtonVisibility.Visible, next: PagerButtonVisibility.Visible);
        (float, bool) firstPrevious = plain.State(plain.Previous);
        float width = plain.App.Tree.GetRect(plain.Next.Node).Width;
        plain.App.Pointer.Click(plain.Next);
        _ = plain.App.PumpAndSettle();
        plain.App.Pointer.Click(plain.Next);
        _ = plain.App.PumpAndSettle();
        int last = plain.Selected.Get();
        (float, bool) lastNext = plain.State(plain.Next);
        float hiddenWidth = plain.App.Tree.GetRect(plain.Next.Node).Width;

        await using Scene wrap = await Scene.StartAsync(
            count: 3,
            previous: PagerButtonVisibility.Visible,
            next: PagerButtonVisibility.Visible,
            wrap: true
        );
        (float, bool) wrapPrevious = wrap.State(wrap.Previous);
        wrap.App.Pointer.Click(wrap.Previous);
        _ = wrap.App.PumpAndSettle();
        int round = wrap.Selected.Get();
        wrap.App.Pointer.Click(wrap.Next);
        _ = wrap.App.PumpAndSettle();
        int back = wrap.Selected.Get();
        wrap.Count.Set(1);
        _ = wrap.App.PumpAndSettle();

        Assert.Equal((0f, true), firstPrevious);
        Assert.Equal(2, last);
        Assert.Equal((0f, true), lastNext);
        Assert.Equal(width, hiddenWidth);
        Assert.Equal((1f, false), wrapPrevious);
        Assert.Equal(2, round);
        Assert.Equal(0, back);
        Assert.Equal((0f, true), wrap.State(wrap.Next));
    }

    /// <summary>
    /// A button of VisibleOnPointerOver has no opacity until the pointer is over the pager or the keyboard moves the focus into it,
    /// and loses it again when both leave; Collapsed makes no button (WinUI's OnPointerEntered and OnGotFocus, PipsPager.cpp lines
    /// 566 to 640).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10 pages, page 2 selected, both buttons VisibleOnPointerOver; the editor focused, the pointer away. Then a pager with the
    ///   defaults.
    ///
    /// Steps:
    /// - Read the next button's opacity; move the pointer over a pip; read it; move the pointer away; read it; press Tab; read the
    ///   focus and the opacity; press Shift+Tab; read it. Count the children of the default pager's box.
    ///
    /// Expected:
    /// - 0, 1, 0, then the previous button focused (it keeps its place and takes the focus with no opacity) and 1, then 0. The
    ///   default pager's box holds only the clip of the row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task VisibleOnPointerOver_ShowsWithThePointerOrTheKeyboard()
    {
        await using Scene scene = await Scene.StartAsync(
            selected: 2,
            previous: PagerButtonVisibility.VisibleOnPointerOver,
            next: PagerButtonVisibility.VisibleOnPointerOver
        );
        _ = scene.App.Focus(scene.Editor);
        scene.App.Pointer.Move(790, 590);
        _ = scene.App.PumpAndSettle();
        var seen = new List<float> { scene.State(scene.Next).Opacity };
        Rect pip = scene.App.AccessibilityOf(scene.Pip(3)).Bounds;
        scene.App.Pointer.Move((int)(pip.X + 2), (int)(pip.Y + 2));
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.State(scene.Next).Opacity);
        scene.App.Pointer.Move(790, 590);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.State(scene.Next).Opacity);
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();
        bool previousShown = scene.FocusedName() == "previous";
        seen.Add(scene.State(scene.Next).Opacity);
        _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.State(scene.Next).Opacity);

        await using Scene plain = await Scene.StartAsync();
        int children = Children(plain.App.Tree, plain.Pager.Node);

        Assert.Equal([0f, 1f, 0f, 1f, 0f], seen);
        Assert.True(previousShown, "Tab from the editor goes to the previous button, which keeps its place with no opacity.");
        Assert.Equal(1, children);
    }

    /// <summary>
    /// A selected page past the last goes back to the last, and one below 0 to 0; a number of pages below 0 counts as 0; the pips
    /// are found by their pages, so a pip that stays keeps its node (WinUI's PipsPager.cpp lines 400 to 430; Avalonia's
    /// OnNumberOfPagesChanged, PipsPager.cs lines 361 to 368).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10 pages, page 8 selected.
    ///
    /// Steps:
    /// - Keep pip 2's node. Make the pages 5; read the selection, the number of pips, and whether pip 2's node is the same. Select
    ///   -3; read the selection. Make the pages -1; read the number of pips and the selection.
    ///
    /// Expected:
    /// - 4, 5 pips, the same node; 0; 0 pips, 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Selection_IsKeptInTheRange_AndPipsKeepTheirNodes()
    {
        await using Scene scene = await Scene.StartAsync(selected: 8);
        NodeHandle two = scene.Pip(2).Node;
        scene.Count.Set(5);
        _ = scene.App.PumpAndSettle();
        (int, int, bool) shrunk = (scene.Selected.Get(), scene.PipCount(), scene.Pip(2).Node == two);
        scene.Selected.Set(-3);
        _ = scene.App.PumpAndSettle();
        int raised = scene.Selected.Get();
        scene.Count.Set(-1);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((4, 5, true), shrunk);
        Assert.Equal(0, raised);
        Assert.Equal((0, 0), (scene.PipCount(), scene.Selected.Get()));
    }

    /// <summary>
    /// Assistive technology reads the row as a list named "Pager", with the number of pages and its direction, each pip as a list
    /// item that can be selected, at its place, named "Page" and its number, the selected one selected, and the buttons as buttons
    /// named "Previous page" and "Next page" (design §13.1, the table of roles, Q15 and Q28; the table of the strings).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10 pages, page 2 selected, both buttons Visible; then a vertical pager.
    ///
    /// Steps:
    /// - Read the row's role, name, count, and direction; pips 2's and 3's role, name, place, and states; the buttons' roles and
    ///   names. Select page 3; read pip 2's and 3's selected states. Read the vertical pager's direction.
    ///
    /// Expected:
    /// - List, "Pager", 10, Horizontal; ListItem, "Page 3", 3, selectable and selected; ListItem, "Page 4", 4, selectable only;
    ///   Button "Previous page", Button "Next page". Then 2 not selected and 3 selected. Vertical.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ReadsAListOfSelectablePips()
    {
        await using Scene scene = await Scene.StartAsync(selected: 2, previous: PagerButtonVisibility.Visible, next: PagerButtonVisibility.Visible);
        AccessibilityNodeInfo band = scene.App.AccessibilityOf(scene.Band);
        AccessibilityNodeInfo two = scene.App.AccessibilityOf(scene.Pip(2));
        AccessibilityNodeInfo three = scene.App.AccessibilityOf(scene.Pip(3));
        AccessibilityNodeInfo previous = scene.App.AccessibilityOf(scene.Previous);
        AccessibilityNodeInfo next = scene.App.AccessibilityOf(scene.Next);
        scene.Selected.Set(3);
        _ = scene.App.PumpAndSettle();
        (bool, bool) moved = (Selected(scene.App.AccessibilityOf(scene.Pip(2))), Selected(scene.App.AccessibilityOf(scene.Pip(3))));
        await using Scene vertical = await Scene.StartAsync(vertical: true);

        Assert.Equal((SemanticsRole.List, "Pager", 10, SemanticsOrientation.Horizontal), (band.Role, band.Name, band.SizeOfSet, band.Orientation));
        Assert.Equal(
            (SemanticsRole.ListItem, "Page 3", 3, SemanticsStates.Selectable | SemanticsStates.Selected),
            (two.Role, two.Name, two.PositionInSet, two.States)
        );
        Assert.Equal((SemanticsRole.ListItem, "Page 4", 4, SemanticsStates.Selectable), (three.Role, three.Name, three.PositionInSet, three.States));
        Assert.Equal((SemanticsRole.Button, "Previous page"), (previous.Role, previous.Name));
        Assert.Equal((SemanticsRole.Button, "Next page"), (next.Role, next.Name));
        Assert.Equal((false, true), moved);
        Assert.Equal(SemanticsOrientation.Vertical, vertical.App.AccessibilityOf(vertical.Band).Orientation);

        static bool Selected(AccessibilityNodeInfo info) => (info.States & SemanticsStates.Selected) != 0;
    }

    /// <summary>
    /// The steady frames of the arrows and of a selection allocate nothing (design §13.1, "測ること" 5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10 pages, 5 shown, both buttons Visible; warmed up with 100 rounds of each step.
    ///
    /// Steps:
    /// - In the windows of <c>PerformanceAssert.DoesNotAllocate</c>: with pip 4 focused, 1,000 presses of Right and Left in turn,
    ///   each settled; then 1,000 selections of pages 4 and 5 in turn, which move the row, each settled.
    ///
    /// Expected:
    /// - No allocation; pip 5 focused after one more Right, and the row at -30 after page 5 is selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ArrowsAndSelection_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync(previous: PagerButtonVisibility.Visible, next: PagerButtonVisibility.Visible);
        _ = scene.App.Focus(scene.Pip(4));
        _ = scene.App.PumpAndSettle();

        void Arrow(int i)
        {
            _ = scene.App.Keyboard.Press(i % 2 == 0 ? Key.Right : Key.Left);
            _ = scene.App.PumpAndSettle();
        }

        void Select(int i)
        {
            scene.Selected.Set(4 + (i % 2));
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Arrow(i);
            Select(i);
        }

        _ = scene.App.Focus(scene.Pip(4));
        _ = scene.App.PumpAndSettle();
        _ = PerformanceAssert.DoesNotAllocate(1_000, Arrow);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();
        string focused = scene.FocusedName();
        _ = scene.App.Focus(scene.Editor);
        _ = PerformanceAssert.DoesNotAllocate(1_000, Select);
        Select(1);

        Assert.Equal("5", focused);
        Assert.Equal(-30, scene.Window().Offset);
    }

    /// <summary>
    /// The pager refuses null arguments, a number of pips shown below 1, a direction other than the two, a button visibility that is
    /// not a value of its type, and is made only where a scope is current.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No window, then a window's root function.
    ///
    /// Steps:
    /// - Make options with MaxVisiblePips 0 and with Orientation None; in the root function, call PipsPager with a null for each
    ///   argument and with a previous button of 7; outside, call it with the right arguments.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException for the options; ArgumentNullException for each null; ArgumentOutOfRangeException for 7;
    ///   InvalidOperationException outside.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arguments_AreChecked()
    {
        Signal<int> count = Signal.Create(3);
        Signal<int> selected = Signal.Create(0);
        Func<PipLook, Element> look = static _ => Box();
        var thrown = new List<Type>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thrown.Add(Record.Exception(() => PipsPager(null!, selected, look))!.GetType());
            thrown.Add(Record.Exception(() => PipsPager(count, null!, look))!.GetType());
            thrown.Add(Record.Exception(() => PipsPager(count, selected, null!))!.GetType());
            thrown.Add(
                Record
                    .Exception(() => PipsPager(count, selected, look, new PipsPagerOptions { PreviousButton = (PagerButtonVisibility)7 }))!
                    .GetType()
            );
            return Box();
        });

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new PipsPagerOptions { MaxVisiblePips = 0 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new PipsPagerOptions { Orientation = SemanticsOrientation.None });
        Assert.Equal(
            [typeof(ArgumentNullException), typeof(ArgumentNullException), typeof(ArgumentNullException), typeof(ArgumentOutOfRangeException)],
            thrown
        );
        _ = Assert.Throws<InvalidOperationException>(() => PipsPager(count, selected, look));
    }

    private static int Children(UiTree tree, NodeHandle node)
    {
        int count = 0;
        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            count++;
        }

        return count;
    }

    // A window with the editor, the pager, and another focusable box, in a box that counts the pager's actions and the keys.
    /// <summary>
    /// A pager focused by a press, whose window stops being active after a key and is active again, does not show its buttons: the focus
    /// that comes back with the window is not the keyboard's (design §7, "The window's activation").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10 pages, page 2 selected, both buttons VisibleOnPointerOver.
    ///
    /// Steps:
    /// - Click pip 3, move the pointer away, and press the left Alt key, as Alt+Tab does; read the next button's opacity. Make the
    ///   window not active, then active; read it. Focus the editor and press Tab; make the window not active, then active; read it.
    ///
    /// Expected:
    /// - 0, 0, then 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WindowReturn_AfterAPressAndAKey_DoesNotShowTheButtons()
    {
        await using Scene scene = await Scene.StartAsync(
            selected: 2,
            previous: PagerButtonVisibility.VisibleOnPointerOver,
            next: PagerButtonVisibility.VisibleOnPointerOver
        );
        scene.App.Pointer.Click(scene.Pip(3));
        scene.App.Pointer.Move(790, 590);
        _ = scene.App.Keyboard.Press(Key.LeftAlt);
        _ = scene.App.PumpAndSettle();
        var seen = new List<float> { scene.State(scene.Next).Opacity };

        LeaveAndReturn();
        _ = scene.App.Focus(scene.Editor);
        _ = scene.App.Keyboard.Press(Key.Tab);
        LeaveAndReturn();

        Assert.Equal([0f, 0f, 1f], seen);

        void LeaveAndReturn()
        {
            scene.App.SetActive(false);
            scene.App.SetActive(true);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.State(scene.Next).Opacity);
        }
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly PipsPagerOptions _options;

        private Scene(int count, int selected, PipsPagerOptions options) =>
            (Count, Selected, _options) = (Signal.Create(count), Signal.Create(selected), options);

        public HeadlessApp App { get; private set; } = null!;

        public Signal<int> Count { get; }

        public Signal<int> Selected { get; }

        public Element Editor { get; private set; }

        public Element Other { get; private set; }

        public Element Pager { get; private set; }

        public Element Band { get; private set; }

        public Element Previous { get; private set; }

        public Element Next { get; private set; }

        // Every look made, by its page; the newest for a page last.
        public List<(Element Node, PipLook Look)> Made { get; } = [];

        public List<string> Reached { get; } = [];

        public List<Key> Keys { get; } = [];

        public static async Task<Scene> StartAsync(
            int count = 10,
            int selected = 0,
            bool vertical = false,
            bool wrap = false,
            PagerButtonVisibility previous = PagerButtonVisibility.Collapsed,
            PagerButtonVisibility next = PagerButtonVisibility.Collapsed
        )
        {
            var options = new PipsPagerOptions
            {
                Orientation = vertical ? SemanticsOrientation.Vertical : SemanticsOrientation.Horizontal,
                Wrap = wrap,
                PreviousButton = previous,
                NextButton = next,
                PreviousIcon = static () => Box().Width(16).Height(16),
                NextIcon = static () => Box().Width(16).Height(16),
            };
            var scene = new Scene(count, selected, options);
            scene.App = await HeadlessApp.StartAsync(scene.Build);
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public Element Pip(int page) => Made.Last(m => m.Look.Index == page && App.Tree.Nodes.IsAlive(m.Node.Node)).Node;

        public PipLook Look(int page) => Made.Last(m => m.Look.Index == page && App.Tree.Nodes.IsAlive(m.Node.Node)).Look;

        public int PipCount() => Children(App.Tree, Band.Node);

        // The width (or height) of the box that clips the row, and where the row lies in it.
        public (float Length, float Offset) Window()
        {
            NodeHandle clip = App.Tree.Nodes.GetRef(Band.Node).Parent;
            Rect box = App.Tree.GetRect(clip);
            Rect row = App.Tree.GetRect(Band.Node);
            return _options.Orientation == SemanticsOrientation.Vertical ? (box.Height, row.Y) : (box.Width, row.X);
        }

        // A button's opacity and whether it is disabled.
        public (float Opacity, bool Disabled) State(Element button) =>
            (App.Tree.Nodes.GetRef(button.Node).Visual?.Opacity ?? 1, App.AccessibilityOf(button).IsDisabled);

        public string FocusedName()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            if (focused == Editor.Node)
            {
                return "editor";
            }

            if (focused == Other.Node)
            {
                return "other";
            }

            if (!Previous.Node.IsNone && focused == Previous.Node)
            {
                return "previous";
            }

            if (!Next.Node.IsNone && focused == Next.Node)
            {
                return "next";
            }

            foreach ((Element node, PipLook look) in Made)
            {
                if (node.Node == focused)
                {
                    return look.Index.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
            }

            return "?";
        }

        private Element Build()
        {
            Editor = Box().Width(60).Height(20).Focusable();
            Other = Box().Width(60).Height(20).Focusable();
            Pager = PipsPager(
                Count,
                Selected,
                look =>
                {
                    Element made = Box().Height(10);

                    // The width is set on the tree, not with Width, whose style function is a closure made each call.
                    UiTree at = made.Tree!;
                    NodeHandle node = made.Node;
                    _ = Effect.Create(() =>
                        at.SetStyle(node, at.Nodes.GetRef(node).Layout.Style with { Width = Length.Px(look.IsSelected.Get() ? 20 : 10) })
                    );
                    Made.Add((made, look));
                    return made;
                },
                _options
            );
            UiTree tree = Pager.Tree!;
            NodeHandle first = tree.Nodes.GetRef(Pager.Node).FirstChild;
            NodeHandle clip = _options.PreviousButton == PagerButtonVisibility.Collapsed ? first : tree.Nodes.GetRef(first).NextSibling;
            if (_options.PreviousButton != PagerButtonVisibility.Collapsed)
            {
                Previous = new Element(tree, first);
            }

            if (_options.NextButton != PagerButtonVisibility.Collapsed)
            {
                Next = new Element(tree, tree.Nodes.GetRef(clip).NextSibling);
            }

            Band = new Element(tree, tree.Nodes.GetRef(clip).FirstChild);
            Element holder = Box(Pager)
                .OnActionsOf<PagerAction>((in ActionEvent<PagerAction> e) => Reached.Add(e.Action.GetType().Name))
                .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) => Keys.Add(e.Key));
            return Column(Editor, Row(holder), Other);
        }
    }
}
