using System.Globalization;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The pager control (row B5's seventh PR, design §13.1, "The navigation group", "PagerControl") in its row of page buttons, in a
// headless window of 800 × 600; the select and the number box hold text, which needs HarfBuzz, so their tests are in
// XylemUI.Desktop.Tests (PagerControlFieldTests). Each page button's look is a box 20 × 20 with no text, each place pages are left
// out at a box 10 × 20, and each of the four buttons' content a box 16 × 16. A focusable "editor" box comes before the pager and
// another, "other", after it, in a box that counts the pager's actions and the keys that reach it.
public sealed class PagerControlTests
{
    /// <summary>
    /// The row of page buttons shows every page below 8 pages, and from 8 on leaves out the pages far from the selected one after
    /// the first and before the last; while the number of pages is not known, it shows the first five, or the first and the pages
    /// around the selected one (design §13.1, "PagerControl", Q16; WinUI's UpdateNumberPanel, PagerControl.cpp lines 524 to 680).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The pager in ButtonPanel, its pages and selected page set in turn.
    ///
    /// Steps:
    /// - For each (pages, selected) below, settle and read the row's entries in order.
    ///
    /// Expected:
    /// - (5, 0) "1 2 3 4 5"; (7, 6) "1 2 3 4 5 6 7"; (8, 0) and (8, 3) "1 2 3 4 5 … 8"; (8, 4) "1 … 4 5 6 7 8"; (20, 10)
    ///   "1 … 10 11 12 … 20"; (20, 16) "1 … 16 17 18 19 20"; (20, 15) "1 … 15 16 17 … 20"; (-1, 0) and (-1, 2) "1 2 3 4 5";
    ///   (-1, 5) "1 … 5 6 7"; (0, 0) "".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ButtonPanel_LeavesOutTheFarPages()
    {
        await using Scene scene = await Scene.StartAsync(count: 5);
        (int Pages, int Selected)[] cases = [(5, 0), (7, 6), (8, 0), (8, 3), (8, 4), (20, 10), (20, 16), (20, 15), (-1, 0), (-1, 2), (-1, 5), (0, 0)];
        var seen = new List<string>();
        foreach ((int pages, int selected) in cases)
        {
            scene.Count.Set(pages);
            scene.Selected.Set(selected);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.Entries());
        }

        Assert.Equal(
            [
                "1 2 3 4 5",
                "1 2 3 4 5 6 7",
                "1 2 3 4 5 … 8",
                "1 2 3 4 5 … 8",
                "1 … 4 5 6 7 8",
                "1 … 10 11 12 … 20",
                "1 … 16 17 18 19 20",
                "1 … 15 16 17 … 20",
                "1 2 3 4 5",
                "1 2 3 4 5",
                "1 … 5 6 7",
                string.Empty,
            ],
            seen
        );
    }

    /// <summary>
    /// A press, Enter, and Space on a page button select its page; the look's selected state follows; a page button whose page stays
    /// in the row keeps its node, with its focus, when the row changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 20 pages, the first selected ("1 2 3 4 5 … 20").
    ///
    /// Steps:
    /// - Click page 5's button; read the selection, the row, and page 5's look. Focus page 4's button (index 3); press Enter; read
    ///   the selection and the focus. Focus page 20's button; press Space; read the selection and the row.
    ///
    /// Expected:
    /// - 4, "1 … 4 5 6 … 20", selected; 3, page 4's button still focused, its node the same; 19, "1 … 16 17 18 19 20".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PageButtons_SelectTheirPages_AndKeepTheirNodes()
    {
        await using Scene scene = await Scene.StartAsync(count: 20);
        scene.App.Pointer.Click(scene.Button(4));
        _ = scene.App.PumpAndSettle();
        (int, string, bool) clicked = (scene.Selected.Get(), scene.Entries(), scene.Look(4).IsSelected.Get());
        Element four = scene.Button(3);
        _ = scene.App.Focus(four);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (int, bool, bool) entered = (scene.Selected.Get(), scene.App.Tree.MainWindow.Focus.Focused == four.Node, scene.Button(3).Node == four.Node);
        _ = scene.App.Focus(scene.Button(19));
        _ = scene.App.Keyboard.Press(Key.Space);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((4, "1 … 4 5 6 … 20", true), clicked);
        Assert.Equal((3, true, true), entered);
        Assert.Equal((19, "1 … 16 17 18 19 20"), (scene.Selected.Get(), scene.Entries()));
    }

    /// <summary>
    /// Tab stops once in the row, coming from outside at the selected page's button; the left and the right arrows move only the
    /// focus over the page buttons, past the places pages are left out at, and stop at the ends, where the action goes on to the
    /// ancestors; Shift+Tab leaves the row from the focused button; the arrows with Shift, Home, and End go on to the ancestors
    /// (design §13.1, the table of the keys, Q16: as the pips pager's).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 20 pages, page 2 (index 1) selected ("1 2 3 4 5 … 20"), no edge buttons; the editor focused.
    ///
    /// Steps:
    /// - Tab; Left; Left; Right ×5; Right; Right; Shift+Left; Home; End; Shift+Tab; Tab; read the focus after each; read the
    ///   selection.
    ///
    /// Expected:
    /// - 2, 1, 1, 2, 3, 4, 5, 20, 20, 20, 20, 20, 20, editor, 2; the selection 1. The box got FocusPrevious once at 1 and
    ///   FocusNext twice at 20, and the keys Left (Shift), Home, and End.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_StopOnce_AndTheArrowsPassTheGaps()
    {
        await using Scene scene = await Scene.StartAsync(count: 20, selected: 1, edges: PagerEdgeButton.Hidden);
        _ = scene.App.Focus(scene.Editor);
        var seen = new List<string>();

        void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.FocusedName());
        }

        Press(Key.Tab);
        Press(Key.Left);
        Press(Key.Left);
        for (int i = 0; i < 7; i++)
        {
            Press(Key.Right);
        }

        Press(Key.Left, KeyModifiers.Shift);
        Press(Key.Home);
        Press(Key.End);
        Press(Key.Tab, KeyModifiers.Shift);
        Press(Key.Tab);

        Assert.Equal(["2", "1", "1", "2", "3", "4", "5", "20", "20", "20", "20", "20", "20", "editor", "2"], seen);
        Assert.Equal(1, scene.Selected.Get());
        Assert.Equal(["FocusPrevious", "FocusNext", "FocusNext"], scene.Reached);
        Assert.Equal([Key.Left, Key.Home, Key.End], scene.Keys);
    }

    /// <summary>
    /// The first, previous, next, and last buttons go to their pages; a Visible button is disabled at the end it goes to, a
    /// HiddenOnEdge one is disabled there and has no opacity, and Hidden makes none; while the number of pages is not known, the
    /// next button never stops and the last button is hidden (design §13.1, Q16; WinUI's PagerControl.cpp lines 434 to 522 and
    /// 766 to 807, and PagerControl.xaml lines 29 to 33 and 136 to 140).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10 pages, the first selected, the four buttons Visible; then HiddenOnEdge; then Hidden.
    ///
    /// Steps:
    /// - Visible: read the four buttons' opacity and disabled state; click last; read them and the selection; click previous,
    ///   first, next; read the selection after each. HiddenOnEdge: read the first and the last button's state; click last; read
    ///   them. Make the pages -1 and select page 30; read whether the last button is hidden and the next button's state; click
    ///   next; read the selection. Hidden: count the pager's children.
    ///
    /// Expected:
    /// - Visible: first (1, disabled), previous (1, disabled), next (1, enabled), last (1, enabled); after last: 9, first and
    ///   previous enabled, next and last disabled; then 8, 0, 1. HiddenOnEdge: first (0, disabled), last (1, enabled); after last,
    ///   first (1, enabled), last (0, disabled). Unknown pages: the last button hidden, next (1, enabled), then 31. Hidden: one
    ///   child, the row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EdgeButtons_GoToTheirPages_AndStopAtTheirEnds()
    {
        await using Scene visible = await Scene.StartAsync(count: 10);
        (float, bool)[] start = [.. visible.EdgeButtons.Select(visible.State)];
        visible.App.Pointer.Click(visible.EdgeButtons[3]);
        _ = visible.App.PumpAndSettle();
        (float, bool)[] end = [.. visible.EdgeButtons.Select(visible.State)];
        int last = visible.Selected.Get();
        var steps = new List<int>();
        foreach (int edge in (int[])[1, 0, 2])
        {
            visible.App.Pointer.Click(visible.EdgeButtons[edge]);
            _ = visible.App.PumpAndSettle();
            steps.Add(visible.Selected.Get());
        }

        await using Scene hidden = await Scene.StartAsync(count: 10, edges: PagerEdgeButton.HiddenOnEdge);
        ((float, bool) First, (float, bool) Last) atStart = (hidden.State(hidden.EdgeButtons[0]), hidden.State(hidden.EdgeButtons[3]));
        hidden.App.Pointer.Click(hidden.EdgeButtons[3]);
        _ = hidden.App.PumpAndSettle();
        ((float, bool) First, (float, bool) Last) atEnd = (hidden.State(hidden.EdgeButtons[0]), hidden.State(hidden.EdgeButtons[3]));
        hidden.Count.Set(-1);
        hidden.Selected.Set(30);
        _ = hidden.App.PumpAndSettle();
        bool lastHidden = hidden.App.Tree.Nodes.GetRef(hidden.EdgeButtons[3].Node).Layout.Style.Hidden;
        (float, bool) unknownNext = hidden.State(hidden.EdgeButtons[2]);
        hidden.App.Pointer.Click(hidden.EdgeButtons[2]);
        _ = hidden.App.PumpAndSettle();

        await using Scene none = await Scene.StartAsync(count: 10, edges: PagerEdgeButton.Hidden);

        Assert.Equal([(1f, true), (1f, true), (1f, false), (1f, false)], start);
        Assert.Equal(9, last);
        Assert.Equal([(1f, false), (1f, false), (1f, true), (1f, true)], end);
        Assert.Equal([8, 0, 1], steps);
        Assert.Equal(((0f, true), (1f, false)), atStart);
        Assert.Equal(((1f, false), (0f, true)), atEnd);
        Assert.True(lastHidden);
        Assert.Equal((1f, false), unknownNext);
        Assert.Equal(31, hidden.Selected.Get());
        Assert.Equal(1, Children(none.App.Tree, none.Pager.Node));
    }

    /// <summary>
    /// A selected page past the last goes back to the last, and one below 0 to 0; while the number of pages is not known, no page is
    /// past the last (WinUI's PagerControl.cpp lines 281 to 288 and 313 to 325).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10 pages, page 8 selected.
    ///
    /// Steps:
    /// - Make the pages 5; read the selection. Select -2; read it. Make the pages -1 and select 40; read it.
    ///
    /// Expected:
    /// - 4; 0; 40.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Selection_IsKeptInTheRange()
    {
        await using Scene scene = await Scene.StartAsync(count: 10, selected: 8);
        scene.Count.Set(5);
        _ = scene.App.PumpAndSettle();
        int shrunk = scene.Selected.Get();
        scene.Selected.Set(-2);
        _ = scene.App.PumpAndSettle();
        int raised = scene.Selected.Get();
        scene.Count.Set(-1);
        scene.Selected.Set(40);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((4, 0, 40), (shrunk, raised, scene.Selected.Get()));
    }

    /// <summary>
    /// Assistive technology reads the four buttons as buttons named "First page", "Previous page", "Next page", and "Last page"; the
    /// row as a list named "Pager" with the number of pages, 0 while it is not known; each page button as a list item that can be
    /// selected at its page's place, with no name of the part's; and not the places pages are left out at (design §13.1, the table
    /// of roles, Q16; the table of the strings).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 20 pages, page 2 (index 1) selected.
    ///
    /// Steps:
    /// - Read the four buttons' roles and names, the row's role, name, and count, page 2's and page 20's role, place, states, and
    ///   name, and whether the place left out is in the accessibility tree. Make the pages -1; read the row's count.
    ///
    /// Expected:
    /// - Buttons named as above; List, "Pager", 20; ListItem, 2, selectable and selected, no name; ListItem, 20, selectable, no
    ///   name; the place left out not read. Then 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ReadsTheButtonsAndAListOfPages()
    {
        await using Scene scene = await Scene.StartAsync(count: 20, selected: 1);
        (SemanticsRole, string?)[] buttons =
        [
            .. scene.EdgeButtons.Select(b => (scene.App.AccessibilityOf(b).Role, scene.App.AccessibilityOf(b).Name)),
        ];
        AccessibilityNodeInfo list = scene.App.AccessibilityOf(scene.Panel);
        AccessibilityNodeInfo two = scene.App.AccessibilityOf(scene.Button(1));
        AccessibilityNodeInfo twenty = scene.App.AccessibilityOf(scene.Button(19));
        bool gapRead = !scene.App.Tree.IsAccessibilityExcluded(scene.Gaps.Last(g => scene.App.Tree.Nodes.IsAlive(g.Node)).Node);
        scene.Count.Set(-1);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(
            [
                (SemanticsRole.Button, "First page"),
                (SemanticsRole.Button, "Previous page"),
                (SemanticsRole.Button, "Next page"),
                (SemanticsRole.Button, "Last page"),
            ],
            buttons
        );
        Assert.Equal((SemanticsRole.List, "Pager", 20), (list.Role, list.Name, list.SizeOfSet));
        Assert.Equal(
            (SemanticsRole.ListItem, 2, SemanticsStates.Selectable | SemanticsStates.Selected, (string?)null),
            (two.Role, two.PositionInSet, two.States, two.Name)
        );
        Assert.Equal(
            (SemanticsRole.ListItem, 20, SemanticsStates.Selectable, (string?)null),
            (twenty.Role, twenty.PositionInSet, twenty.States, twenty.Name)
        );
        Assert.False(gapRead);
        Assert.Equal(0, scene.App.AccessibilityOf(scene.Panel).SizeOfSet);
    }

    /// <summary>
    /// The steady frames of the arrows and of a selection in the row of page buttons that keeps the row's shape allocate nothing
    /// (design §13.1, "測ること" 5). A selection that changes the shape makes the buttons of the pages it brings in, and is measured
    /// in the E2E scene "pager" (docs/benchmarks/b5-pager-status.md).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 20 pages, the four buttons Visible; warmed up with 100 rounds of each step.
    ///
    /// Steps:
    /// - In the windows of <c>PerformanceAssert.DoesNotAllocate</c>: with page 3's button focused, 1,000 presses of Right and Left in
    ///   turn, each settled; then 1,000 selections of pages 2 and 3 in turn (both in the shape "1 2 3 4 5 … 20"), each settled.
    ///
    /// Expected:
    /// - No allocation; page 4's button focused after one more Right, and page 3 selected in "1 2 3 4 5 … 20" at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ArrowsAndSelection_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync(count: 20, edges: PagerEdgeButton.Hidden);

        void Arrow(int i)
        {
            _ = scene.App.Keyboard.Press(i % 2 == 0 ? Key.Right : Key.Left);
            _ = scene.App.PumpAndSettle();
        }

        void Select(int i)
        {
            scene.Selected.Set(1 + (i % 2));
            _ = scene.App.PumpAndSettle();
        }

        _ = scene.App.Focus(scene.Button(2));
        for (int i = 0; i < 100; i++)
        {
            Arrow(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Arrow);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();
        string focused = scene.FocusedName();
        _ = scene.App.Focus(scene.Editor);
        for (int i = 0; i < 100; i++)
        {
            Select(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Select);
        Select(1);

        Assert.Equal("4", focused);
        Assert.Equal((2, "1 2 3 4 5 … 20", true), (scene.Selected.Get(), scene.Entries(), scene.Look(2).IsSelected.Get()));
    }

    /// <summary>
    /// The pager refuses null arguments and values that are not of their types, and is made only where a scope is current.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window's root function, then no window.
    ///
    /// Steps:
    /// - In the root function, call PagerControl with a null for each argument, with a display mode of 9, and with a last button
    ///   of 9; outside, call it with the right arguments.
    ///
    /// Expected:
    /// - ArgumentNullException twice, ArgumentOutOfRangeException twice; InvalidOperationException outside.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arguments_AreChecked()
    {
        Signal<int> count = Signal.Create(3);
        Signal<int> selected = Signal.Create(0);
        var thrown = new List<Type>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thrown.Add(Record.Exception(() => PagerControl(null!, selected))!.GetType());
            thrown.Add(Record.Exception(() => PagerControl(count, null!))!.GetType());
            thrown.Add(
                Record.Exception(() => PagerControl(count, selected, new PagerControlOptions { DisplayMode = (PagerDisplayMode)9 }))!.GetType()
            );
            thrown.Add(Record.Exception(() => PagerControl(count, selected, new PagerControlOptions { LastButton = (PagerEdgeButton)9 }))!.GetType());
            return Box();
        });

        Assert.Equal(
            [typeof(ArgumentNullException), typeof(ArgumentNullException), typeof(ArgumentOutOfRangeException), typeof(ArgumentOutOfRangeException)],
            thrown
        );
        _ = Assert.Throws<InvalidOperationException>(() => PagerControl(count, selected));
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

    // A window with the editor, the pager in ButtonPanel, and another focusable box, in a box that counts the pager's actions and
    // the keys.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly PagerEdgeButton _edges;

        private Scene(int count, int selected, PagerEdgeButton edges) =>
            (Count, Selected, _edges) = (Signal.Create(count), Signal.Create(selected), edges);

        public HeadlessApp App { get; private set; } = null!;

        public Signal<int> Count { get; }

        public Signal<int> Selected { get; }

        public Element Editor { get; private set; }

        public Element Other { get; private set; }

        public Element Pager { get; private set; }

        public Element Panel { get; private set; }

        // The first, previous, next, and last buttons, when the scene makes them.
        public Element[] EdgeButtons { get; private set; } = [];

        public List<(Element Node, PageButtonLook Look)> Made { get; } = [];

        public List<Element> Gaps { get; } = [];

        public List<string> Reached { get; } = [];

        public List<Key> Keys { get; } = [];

        public static async Task<Scene> StartAsync(int count, int selected = 0, PagerEdgeButton edges = PagerEdgeButton.Visible)
        {
            var scene = new Scene(count, selected, edges);
            scene.App = await HeadlessApp.StartAsync(scene.Build);
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public Element Button(int page) => Made.Last(m => m.Look.Index == page && App.Tree.Nodes.IsAlive(m.Node.Node)).Node;

        public PageButtonLook Look(int page) => Made.Last(m => m.Look.Index == page && App.Tree.Nodes.IsAlive(m.Node.Node)).Look;

        // The row's entries in order: the pages from 1, and "…" for a place left out.
        public string Entries()
        {
            var entries = new List<string>();
            for (NodeHandle child = App.Tree.Nodes.GetRef(Panel.Node).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
            {
                NodeHandle at = child;
                entries.Add(
                    Made.FirstOrDefault(m => m.Node.Node == at) is { Node.Tree: not null } made
                        ? (made.Look.Index + 1).ToString(CultureInfo.InvariantCulture)
                        : "…"
                );
            }

            return string.Join(' ', entries);
        }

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

            foreach ((Element node, PageButtonLook look) in Made)
            {
                if (node.Node == focused)
                {
                    return (look.Index + 1).ToString(CultureInfo.InvariantCulture);
                }
            }

            return "?";
        }

        private Element Build()
        {
            Editor = Box().Width(60).Height(20).Focusable();
            Other = Box().Width(60).Height(20).Focusable();
            Pager = PagerControl(
                Count,
                Selected,
                new PagerControlOptions
                {
                    DisplayMode = PagerDisplayMode.ButtonPanel,
                    FirstButton = _edges,
                    PreviousButton = _edges,
                    NextButton = _edges,
                    LastButton = _edges,
                    PageButton = look =>
                    {
                        Element made = Box().Width(20).Height(20);
                        Made.Add((made, look));
                        return made;
                    },
                    EllipsisLook = () =>
                    {
                        Element gap = Box().Width(10).Height(20);
                        Gaps.Add(gap);
                        return gap;
                    },
                    FirstIcon = static () => Box().Width(16).Height(16),
                    PreviousIcon = static () => Box().Width(16).Height(16),
                    NextIcon = static () => Box().Width(16).Height(16),
                    LastIcon = static () => Box().Width(16).Height(16),
                }
            );
            UiTree tree = Pager.Tree!;
            var children = new List<Element>();
            for (NodeHandle child = tree.Nodes.GetRef(Pager.Node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
            {
                children.Add(new Element(tree, child));
            }

            if (_edges == PagerEdgeButton.Hidden)
            {
                Panel = children[0];
            }
            else
            {
                Panel = children[2];
                EdgeButtons = [children[0], children[1], children[3], children[4]];
            }

            Element holder = Box(Pager)
                .OnActionsOf<PagerAction>((in ActionEvent<PagerAction> e) => Reached.Add(e.Action.GetType().Name))
                .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) => Keys.Add(e.Key));
            return Column(Editor, Row(holder), Other);
        }
    }
}
