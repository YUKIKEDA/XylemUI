using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The dock in one window (row DK3, Issue #2181, design §13.1, "ドッキング"), headless: where the parts lie, the keys of the design's
// table, the focus, closing, the tools folded to an edge, the zoom, the sizes, and what a panel's content keeps. The dock is 800 × 600 at
// (0, 0); a tab is 40 × 20, a folded tool's button 30 × 20, and the lines between the groups have no width. A panel's content is two
// focusable boxes of 50 × 20, "x" over "y". The panels: "d…" are documents, "t…" tools (left by default), "b…" tools that go only to the
// bottom and the documents' area, "l…" tools locked to the left (no close, no move, no fold), and "n…" documents that cannot be
// closed or moved.
public sealed partial class DockTests
{
    private static readonly string[] PanelsOfTheAreas = ["t1", "t2", "t3", "t4", "d1"];

    /// <summary>
    /// The left and the right edge are as high as the dock and take the corners; the top and the bottom edge lie between them, and the
    /// documents take the rest. The edges have the sizes of the layout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document and a tool at each edge.
    ///
    /// Steps:
    /// - Show the dock; then make it 1,000 × 700.
    ///
    /// Expected:
    /// - Left 300 × 600 at 0, right 300 × 600 at 500, top 200 × 200 at (300, 0), bottom 200 × 200 at (300, 400), documents 200 × 200
    ///   at (300, 200). In the larger dock the edges keep their 300 and 200, and the documents have the other 400 × 300.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Edges_TakeTheirPixels_AndTheSidesTakeTheCorners()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1")
                .Open("t1", DockTarget.Edge(DockSide.Left))
                .Open("t2", DockTarget.Edge(DockSide.Top))
                .Open("t3", DockTarget.Edge(DockSide.Right))
                .Open("t4", DockTarget.Edge(DockSide.Bottom))
        );

        Rect[] before = [.. PanelsOfTheAreas.Select(scene.GroupBox)];
        scene.Resize(1000, 700);
        Rect[] after = [.. PanelsOfTheAreas.Select(scene.GroupBox)];

        Assert.Equal([new(0, 0, 300, 600), new(300, 0, 200, 200), new(500, 0, 300, 600), new(300, 400, 200, 200), new(300, 200, 200, 200)], before);
        Assert.Equal([new(0, 0, 300, 700), new(300, 0, 400, 200), new(700, 0, 300, 700), new(300, 500, 400, 200), new(300, 200, 400, 300)], after);
    }

    /// <summary>
    /// A split gives its groups their shares, and a split inside a split lies in its share.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1", "d2" right of it, and "d3" under "d2".
    ///
    /// Steps:
    /// - Show the dock.
    ///
    /// Expected:
    /// - "d1" is the left half; "d2" and "d3" are the halves of the right one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Splits_GiveTheGroupsTheirShares()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1").Open("d2", DockTarget.Split("d1", DockSide.Right)).Open("d3", DockTarget.Split("d2", DockSide.Bottom))
        );

        Assert.Equal(new Rect(0, 0, 400, 600), scene.GroupBox("d1"));
        Assert.Equal(new Rect(400, 0, 400, 300), scene.GroupBox("d2"));
        Assert.Equal(new Rect(400, 300, 400, 300), scene.GroupBox("d3"));
    }

    /// <summary>
    /// The documents' area and the edges are regions with their names, a group is a tab list with its panels, and an edge with nothing in
    /// it is not there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document and a tool at each edge.
    ///
    /// Steps:
    /// - Read the regions; close the tool at the top; read them again.
    ///
    /// Expected:
    /// - Documents, Left, Top, Right, and Bottom; then the same without Top. Each group has a tab and a tab panel.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Areas_AreNamedRegions()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1")
                .Open("t1", DockTarget.Edge(DockSide.Left))
                .Open("t2", DockTarget.Edge(DockSide.Top))
                .Open("t3", DockTarget.Edge(DockSide.Right))
                .Open("t4", DockTarget.Edge(DockSide.Bottom))
        );

        string?[] before = scene.Regions();
        int tabs = scene.App.FindByRole(SemanticsRole.TabItem).Count;
        int panels = scene.App.FindByRole(SemanticsRole.TabPanel).Count;
        scene.Change(l => l.Close("t2"));

        Assert.Equal(["Bottom", "Documents", "Left", "Right", "Top"], before);
        Assert.Equal((5, 5), (tabs, panels));
        Assert.Equal(["Bottom", "Documents", "Left", "Right"], scene.Regions());
    }

    /// <summary>
    /// Control+W and Control+F4 close the selected tab: a document asks the app, which may close it or not, a tool is hidden without
    /// asking, and a panel that cannot be closed leaves the key to the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1", "d2", and "n1", a tool "t1" at the left, and a dock whose app writes down the documents it is asked for.
    ///
    /// Steps:
    /// - With the focus in "d2", Ctrl+W; in "d1", Ctrl+F4; in "t1", Ctrl+W; in "n1", Ctrl+W and Ctrl+F4.
    ///
    /// Expected:
    /// - The app was asked for "d2" and "d1", which are still there; "t1" is in <c>Hidden</c>; the dock's ancestor took both keys of
    ///   "n1".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CloseKeys_AskForADocument_AndHideATool()
    {
        var asked = new List<string>();
        await using Scene scene = await Scene.StartAsync(
            l => l.Open("d1").Open("d2").Open("n1").Open("t1", DockTarget.Edge(DockSide.Left)),
            new DockOptions { CloseRequested = asked.Add }
        );

        scene.FocusIn("d2");
        _ = scene.Press(Key.W, KeyModifiers.Control);
        scene.FocusIn("d1");
        _ = scene.Press(Key.F4, KeyModifiers.Control);
        scene.FocusIn("t1");
        _ = scene.Press(Key.W, KeyModifiers.Control);
        scene.FocusIn("n1");
        _ = scene.Press(Key.W, KeyModifiers.Control);
        _ = scene.Press(Key.F4, KeyModifiers.Control);

        Assert.Equal(["d2", "d1"], asked);
        Assert.Equal(["d1", "d2", "n1"], Assert.IsType<DockGroup>(scene.Now.Documents).Panels.Order());
        Assert.Equal("t1", Assert.Single(scene.Now.Hidden).Id);
        Assert.Equal(2, scene.PassedOn);
    }

    /// <summary>
    /// With no <see cref="DockOptions.CloseRequested"/>, the dock closes the document. The tab used before it is selected and takes the
    /// focus, not the next one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1", "d2", "d3" in one group, used in the order d1, d3, d2, with the focus in "d2".
    ///
    /// Steps:
    /// - Ctrl+W twice.
    ///
    /// Expected:
    /// - "d3" is selected with the focus in it, then "d1".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Close_SelectsTheTabUsedBefore()
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("d2").Open("d3").Select("d1").Select("d3").Select("d2"));
        scene.FocusIn("d2");

        _ = scene.Press(Key.W, KeyModifiers.Control);
        string first = scene.Focused();
        _ = scene.Press(Key.W, KeyModifiers.Control);

        Assert.Equal("d3.x", first);
        Assert.Equal("d1.x", scene.Focused());
        Assert.Equal(["d1"], Assert.IsType<DockGroup>(scene.Now.Documents).Panels);
    }

    /// <summary>
    /// A group goes away with its last tab, its neighbor takes the room, and the focus goes to the group that had it before, where it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1", "d2", and "d3" side by side; the focus was in "d3", then on "d1"'s "y", then in "d2".
    ///
    /// Steps:
    /// - Ctrl+W.
    ///
    /// Expected:
    /// - The focus is on "d1"'s "y", and "d1" and "d3" share the dock.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LastTabClosed_RemovesTheGroup_AndTheFocusGoesBack()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1").Open("d2", DockTarget.Split("d1", DockSide.Right)).Open("d3", DockTarget.Split("d2", DockSide.Right))
        );
        scene.FocusIn("d3");
        _ = scene.App.Focus(scene.Y["d1"]);
        _ = scene.App.PumpAndSettle();
        scene.FocusIn("d2");

        _ = scene.Press(Key.W, KeyModifiers.Control);

        Assert.Equal("d1.y", scene.Focused());
        Assert.Equal(2, Assert.IsType<DockSplit>(scene.Now.Documents).Children.Count);
        Assert.Equal(800, scene.GroupBox("d1").Width + scene.GroupBox("d3").Width, 2);
    }

    /// <summary>
    /// The documents' area stays with no document in it, and shows <see cref="DockOptions.Empty"/>, or nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dock with one document and an empty content; a dock with one document and none.
    ///
    /// Steps:
    /// - Close the document of each; open one in the first again.
    ///
    /// Expected:
    /// - The first shows the empty content over the whole dock, then the document in its place; the second has no tab.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoDocument_ShowsTheEmptyContent()
    {
        Element? empty = null;
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1"), new DockOptions { Empty = () => (empty = Box()).Value });
        await using Scene bare = await Scene.StartAsync(l => l.Open("d1"));

        scene.Change(l => l.Close("d1"));
        bare.Change(l => l.Close("d1"));
        Rect shown = scene.App.Tree.WindowBoxOf(empty!.Value.Node);
        int bareTabs = bare.App.FindByRole(SemanticsRole.TabItem).Count;
        scene.Change(l => l.Open("d2"));

        Assert.Equal(new Rect(0, 0, 800, 600), shown);
        Assert.Equal(0, bareTabs);
        Assert.False(scene.App.Tree.Nodes.IsAlive(empty.Value.Node));
        Assert.Equal(new Rect(0, 0, 800, 600), scene.GroupBox("d2"));
    }

    /// <summary>
    /// Alt+1 to Alt+9 select a tab of the group that has the focus by its number, and Alt+0 the last one; a number with no tab does
    /// nothing. The focus goes to the new content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" to "d3" in one group, "d4" in a group right of it, with the focus in "d3".
    ///
    /// Steps:
    /// - Alt+1; Alt+2; Alt+0; Alt+4.
    ///
    /// Expected:
    /// - The focus is in d1, d2, d3, and d3 again; "d4"'s group did not change; no key went on to the ancestors.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AltDigits_SelectTheTabsOfTheGroup()
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("d2").Open("d3").Open("d4", DockTarget.Split("d3", DockSide.Right)));
        scene.FocusIn("d3");
        var seen = new List<string>();

        foreach (Key key in (Key[])[Key.D1, Key.D2, Key.D0, Key.D4])
        {
            _ = scene.Press(key, KeyModifiers.Alt);
            seen.Add(scene.Focused());
        }

        Assert.Equal(["d1.x", "d2.x", "d3.x", "d3.x"], seen);
        Assert.Equal("d3", scene.GroupOf("d3").Selected);
        Assert.Equal(["d4"], scene.GroupOf("d4").Panels);
        Assert.Equal(0, scene.PassedOn);
    }

    /// <summary>
    /// F6 goes through the documents' groups, then the left, the top, the right, and the bottom edge, round the end, and Shift+F6 the
    /// other way; it goes to where the focus was in each group, and passes over an edge with nothing but folded tools and an empty one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" and "d2" side by side, "t1" left, "t2" folded to the top, nothing at the right, "b1" at the bottom; the focus
    ///   was on "b1"'s "y", and is in "d1".
    ///
    /// Steps:
    /// - F6 four times, then Shift+F6 twice.
    ///
    /// Expected:
    /// - d2.x, t1.x, b1.y, d1.x; then b1.y, t1.x.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task F6_GoesThroughTheGroupsInOrder_ToWhereTheFocusWas()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1")
                .Open("d2", DockTarget.Split("d1", DockSide.Right))
                .Open("t1", DockTarget.Edge(DockSide.Left))
                .Open("t2", DockTarget.Edge(DockSide.Top))
                .AutoHide("t2", true)
                .Open("b1", DockTarget.Edge(DockSide.Bottom))
        );
        _ = scene.App.Focus(scene.Y["b1"]);
        scene.FocusIn("d1");
        var seen = new List<string>();

        foreach (KeyModifiers modifiers in (KeyModifiers[])[default, default, default, default, KeyModifiers.Shift, KeyModifiers.Shift])
        {
            _ = scene.Press(Key.F6, modifiers);
            seen.Add(scene.Focused());
        }

        Assert.Equal(["d2.x", "t1.x", "b1.y", "d1.x", "b1.y", "t1.x"], seen);
    }

    /// <summary>
    /// F6 in a dock goes into an open popup that takes no focus before it goes on to the next group, as it does with no dock.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" and "d2" side by side, a transient popup with a focusable box open over the dock, and the focus in "d1".
    ///
    /// Steps:
    /// - F6; then close the popup, focus "d1", and F6.
    ///
    /// Expected:
    /// - The box of the popup has the focus; then "d2" has it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task F6_GoesIntoAnOpenPopupFirst()
    {
        Signal<bool> open = Signal.Create(true);
        Element? inside = null;
        await using Scene scene = await Scene.StartAsync(
            l => l.Open("d1").Open("d2", DockTarget.Split("d1", DockSide.Right)),
            around: dock =>
                dock.Popup(
                    open,
                    () => (inside = Box().Width(50).Height(20).Focusable()).Value,
                    new PopupOptions { ShowMode = PopupShowMode.Transient }
                )
        );
        scene.FocusIn("d1");

        _ = scene.Press(Key.F6);
        bool entered = scene.App.Tree.Focus.Focused == inside!.Value.Node;
        open.Set(false);
        _ = scene.App.PumpAndSettle();
        scene.FocusIn("d1");
        _ = scene.Press(Key.F6);

        Assert.True(entered);
        Assert.Equal("d2.x", scene.Focused());
    }

    /// <summary>
    /// Control+Alt and an arrow move the tab to the group on that side, right of its selected tab, with the focus; with no group there,
    /// to a new group on that side of its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" and "d2" in one group, "d3" right of it, and the focus on "d2"'s "y".
    ///
    /// Steps:
    /// - Ctrl+Alt+Right; Ctrl+Alt+Left; Ctrl+Alt+Down.
    ///
    /// Expected:
    /// - "d2" is right of "d3" in its group; right of "d1" in its group; alone in a new group under "d1". The focus is on its "y"
    ///   each time, and its content was made once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ControlAltArrows_MoveTheTab_ToTheNeighbor_ElseToANewGroup()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1").Open("d3", DockTarget.Split("d1", DockSide.Right)).Open("d2", DockTarget.Tabs("d1"))
        );
        scene.FocusIn("d2");
        _ = scene.App.Focus(scene.Y["d2"]);
        const KeyModifiers Both = KeyModifiers.Control | KeyModifiers.Alt;

        _ = scene.Press(Key.Right, Both);
        (string Panels, string Focused) right = (string.Join(',', scene.GroupOf("d2").Panels), scene.Focused());
        _ = scene.Press(Key.Left, Both);
        (string Panels, string Focused) left = (string.Join(',', scene.GroupOf("d2").Panels), scene.Focused());
        _ = scene.Press(Key.Down, Both);

        Assert.Equal(("d3,d2", "d2.y"), right);
        Assert.Equal(("d1,d2", "d2.y"), left);
        Assert.Equal(("d2", "d2.y"), (string.Join(',', scene.GroupOf("d2").Panels), scene.Focused()));
        Assert.Equal(new Rect(0, 300, 400, 300), scene.GroupBox("d2"));
        Assert.Equal(1, scene.Made["d2"]);
    }

    /// <summary>
    /// A group that may not hold the panel is no neighbor: a document next to the tools of an edge goes to a new group of the documents.
    /// A tool goes from the edge to the documents, and a tool that may not be at an edge does not go there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" and "d2" in one group, with a tool "t1" at the left; and the same with a tool "b1" in the documents.
    ///
    /// Steps:
    /// - Ctrl+Alt+Left with the focus in "d2"; Ctrl+Alt+Right with it in "t1"; in the second dock, Ctrl+Alt+Left with it in "b1".
    ///
    /// Expected:
    /// - "d2" has a group of its own in the documents, left of "d1"; "t1" is in "d2"'s group; "b1" has a group of its own in the
    ///   documents.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ControlAltArrows_PassOverAGroupThatMayNotHoldThePanel()
    {
        const KeyModifiers Both = KeyModifiers.Control | KeyModifiers.Alt;
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("d2").Open("t1", DockTarget.Edge(DockSide.Left)));
        scene.FocusIn("d2");
        _ = scene.Press(Key.Left, Both);
        DockSplit split = Assert.IsType<DockSplit>(scene.Now.Documents);
        scene.FocusIn("t1");
        _ = scene.Press(Key.Right, Both);

        await using Scene tool = await Scene.StartAsync(l => l.Open("d1").Open("b1").Open("t1", DockTarget.Edge(DockSide.Left)));
        tool.FocusIn("b1");
        _ = tool.Press(Key.Left, Both);

        Assert.Equal(["d2", "d1"], split.Children.Select(c => Assert.IsType<DockGroup>(c).Selected));
        Assert.Equal(["d2", "t1"], scene.GroupOf("t1").Panels);
        Assert.Null(scene.Now.Left.Content);
        Assert.Equal(["b1"], tool.GroupOf("b1").Panels);
        Assert.Equal(["t1"], Assert.IsType<DockGroup>(tool.Now.Left.Content).Panels);
    }

    /// <summary>
    /// A key for something the panel may not do changes nothing and goes on to the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "n1" (no close, no move) and "d1" in one group, and a tool "l1" (no close, no move, no fold) at the left.
    ///
    /// Steps:
    /// - With the focus in "n1": Ctrl+Alt+Right, Ctrl+Shift+PageDown, ToggleAutoHide. In "l1": Ctrl+Alt+Right, ToggleAutoHide. In a dock
    ///   with "d1" alone: Ctrl+Alt+Right and F6.
    ///
    /// Expected:
    /// - The ancestors took 5 and 2; the layouts are the same objects as before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RestrictedKeys_GoOnToTheAncestors()
    {
        const KeyModifiers Both = KeyModifiers.Control | KeyModifiers.Alt;
        await using Scene scene = await Scene.StartAsync(l => l.Open("n1").Open("d1").Open("l1", DockTarget.Edge(DockSide.Left)));
        await using Scene alone = await Scene.StartAsync(l => l.Open("d1"));

        scene.FocusIn("n1");
        DockLayout before = scene.Now;
        _ = scene.Press(Key.Right, Both);
        _ = scene.Press(Key.PageDown, KeyModifiers.Control | KeyModifiers.Shift);
        scene.Do(new DockActions.ToggleAutoHide());
        scene.FocusIn("l1");
        _ = scene.Press(Key.Right, Both);
        scene.Do(new DockActions.ToggleAutoHide());
        alone.FocusIn("d1");
        DockLayout aloneBefore = alone.Now;
        _ = alone.Press(Key.Right, Both);
        _ = alone.Press(Key.F6);

        Assert.Equal(5, scene.PassedOn);
        Assert.Same(before, scene.Now);
        Assert.Equal(2, alone.PassedOn);
        Assert.Same(aloneBefore, alone.Now);
    }

    /// <summary>
    /// Control+Shift+Page Up and Page Down move the tab inside its strip, and the layout takes the new order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1", "d2", "d3" in one group, with the focus in "d1".
    ///
    /// Steps:
    /// - Ctrl+Shift+PageDown twice, then Ctrl+Shift+PageUp.
    ///
    /// Expected:
    /// - d2, d1, d3; d2, d3, d1; d2, d1, d3. "d1" stays selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MoveKeysOfTheTabs_ReorderTheGroup()
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("d2").Open("d3").Select("d1"));
        scene.FocusIn("d1");
        var seen = new List<string>();

        foreach (Key key in (Key[])[Key.PageDown, Key.PageDown, Key.PageUp])
        {
            _ = scene.Press(key, KeyModifiers.Control | KeyModifiers.Shift);
            seen.Add(string.Join(',', scene.GroupOf("d1").Panels) + " " + scene.GroupOf("d1").Selected);
        }

        Assert.Equal(["d2,d1,d3 d1", "d2,d3,d1 d1", "d2,d1,d3 d1"], seen);
    }

    /// <summary>
    /// A press on a tab selects it in the layout, and the group of the documents that had the focus last is where the next document opens.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" and "d2" in one group, "d3" right of it.
    ///
    /// Steps:
    /// - Click the tab "d1"; open "d4" with no place; focus "d3"; open "d5" with no place.
    ///
    /// Expected:
    /// - "d1" is selected, and "d4" opens right of it; "d5" opens in "d3"'s group.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TabPressed_IsSelected_AndTheNextDocumentOpensInTheGroupUsedLast()
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("d2").Open("d3", DockTarget.Split("d2", DockSide.Right)));

        scene.App.Pointer.Click(scene.Tabs["d1"]);
        _ = scene.App.PumpAndSettle();
        string selected = scene.GroupOf("d1").Selected;
        scene.Change(l => l.Open("d4"));
        scene.FocusIn("d3");
        scene.Change(l => l.Open("d5"));

        Assert.Equal("d1", selected);
        Assert.Equal(["d1", "d4", "d2"], scene.GroupOf("d4").Panels);
        Assert.Equal(["d3", "d5"], scene.GroupOf("d5").Panels);
    }

    /// <summary>
    /// A panel's content is made once, when it is first shown, and is the same node wherever the panel goes, also while it is closed as a
    /// tool; it goes away when the panel leaves the layout, and is made again when the panel comes back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" and "d2" in one group, and a tool "t1" at the left.
    ///
    /// Steps:
    /// - Read what was made. Move "t1" to the documents, to the bottom, fold it, put it back, close it, and show it. Close "d2" and
    ///   open it again.
    ///
    /// Expected:
    /// - "d1" was not made while "d2" was in front of it; "t1" was made once and is the same live node; "d2" was made twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Content_IsMadeOnce_AndGoesWithThePanel()
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("d2").Open("t1", DockTarget.Edge(DockSide.Left)));
        Element content = scene.X["t1"];
        bool hiddenMade = scene.Made.ContainsKey("d1");

        scene.Change(l => l.Move("t1", DockTarget.Documents));
        scene.Change(l => l.Move("t1", DockTarget.Edge(DockSide.Bottom)));
        scene.Change(l => l.AutoHide("t1", true));
        scene.Change(l => l.AutoHide("t1", false));
        scene.Change(l => l.Close("t1"));
        scene.Change(l => l.Show("t1"));
        scene.Change(l => l.Select("d2"));
        Element old = scene.X["d2"];
        scene.Change(l => l.Close("d2"));
        bool gone = !scene.App.Tree.Nodes.IsAlive(old.Node);
        scene.Change(l => l.Open("d2"));

        Assert.False(hiddenMade);
        Assert.Equal(1, scene.Made["t1"]);
        Assert.True(scene.App.Tree.Nodes.IsAlive(content.Node));
        Assert.Equal(new Rect(0, 420, 50, 20), scene.App.Tree.WindowBoxOf(content.Node));
        Assert.True(gone);
        Assert.Equal(2, scene.Made["d2"]);
    }

    /// <summary>
    /// A split takes a third group of its direction on each side of each of its groups, and gives it up again; the groups it had keep
    /// their panels' content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1" and "d2" side by side, or "d2" under "d1".
    ///
    /// Steps:
    /// - Open "d3" at a side of "d1" or of "d2", in the direction of the split; close it.
    ///
    /// Expected:
    /// - The three groups fill the dock one after the other, in the order of the case; then "d1" and "d2" do. Each panel's content
    ///   was made once.
    /// </remarks>
    /// <param name="beside">The panel "d3" opens beside.</param>
    /// <param name="side">The side.</param>
    /// <param name="order">The panels from the left, or from the top.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("d1", DockSide.Left, "d3,d1,d2")]
    [InlineData("d1", DockSide.Right, "d1,d3,d2")]
    [InlineData("d2", DockSide.Left, "d1,d3,d2")]
    [InlineData("d2", DockSide.Right, "d1,d2,d3")]
    [InlineData("d1", DockSide.Top, "d3,d1,d2")]
    [InlineData("d1", DockSide.Bottom, "d1,d3,d2")]
    [InlineData("d2", DockSide.Top, "d1,d3,d2")]
    [InlineData("d2", DockSide.Bottom, "d1,d2,d3")]
    public async Task Split_TakesAThirdGroup_AndGivesItUp(string beside, DockSide side, string order)
    {
        bool across = side is DockSide.Left or DockSide.Right;
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1").Open("d2", DockTarget.Split("d1", across ? DockSide.Right : DockSide.Bottom))
        );

        scene.Change(l => l.Open("d3", DockTarget.Split(beside, side)));
        Rect[] three = [.. order.Split(',').Select(scene.GroupBox)];
        scene.Change(l => l.Close("d3"));
        Rect[] two = [scene.GroupBox("d1"), scene.GroupBox("d2")];

        foreach (Rect[] boxes in (Rect[][])[three, two])
        {
            float end = 0;
            foreach (Rect box in boxes)
            {
                Assert.Equal(end, across ? box.X : box.Y, 0.5f);
                Assert.True((across ? box.Width : box.Height) > 0);
                end += across ? box.Width : box.Height;
            }

            Assert.Equal(across ? 800 : 600, end, 0.5f);
        }

        Assert.Equal((1, 1, 1), (scene.Made["d1"], scene.Made["d2"], scene.Made["d3"]));
    }

    /// <summary>
    /// The other groups keep their nodes and are not built again when a panel moves between groups or a group is split.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" and "d2" in one group, "d3" right of it.
    ///
    /// Steps:
    /// - Move "d2" under "d3"; move it back.
    ///
    /// Expected:
    /// - The tabs of "d1" and "d3" are the nodes they were.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Move_KeepsTheOtherGroups()
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("d2").Open("d3", DockTarget.Split("d2", DockSide.Right)));
        (Element d1, Element d3) = (scene.Tabs["d1"], scene.Tabs["d3"]);

        scene.Change(l => l.Move("d2", DockTarget.Split("d3", DockSide.Bottom)));
        bool split = scene.App.Tree.Nodes.IsAlive(d1.Node) && scene.App.Tree.Nodes.IsAlive(d3.Node);
        Rect under = scene.GroupBox("d2");
        scene.Change(l => l.Move("d2", DockTarget.Tabs("d1")));

        Assert.True(split);
        Assert.Equal(new Rect(400, 300, 400, 300), under);
        Assert.True(scene.App.Tree.Nodes.IsAlive(d1.Node) && scene.App.Tree.Nodes.IsAlive(d3.Node));
        Assert.Equal((d1, d3), (scene.Tabs["d1"], scene.Tabs["d3"]));
    }

    /// <summary>
    /// A panel whose definition is gone when the dock shows a layout leaves the layout, and an empty group with it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" and "d2" side by side, a tool "t1" folded to the left, and one closed, "t2".
    ///
    /// Steps:
    /// - The app forgets "d2", "t1", and "t2"; it opens "d3" in "d1"'s group.
    ///
    /// Expected:
    /// - The layout's documents are one group of "d1" and "d3", with no folded and no closed tool.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PanelWithNoDefinition_LeavesTheLayout()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1")
                .Open("d2", DockTarget.Split("d1", DockSide.Right))
                .Open("t1", DockTarget.Edge(DockSide.Left))
                .AutoHide("t1", true)
                .Open("t2", DockTarget.Edge(DockSide.Left))
                .Close("t2")
        );

        scene.Forgotten.UnionWith(["d2", "t1", "t2"]);
        scene.Change(l => l.Open("d3", DockTarget.Tabs("d1")));

        Assert.Equal(["d1", "d3"], Assert.IsType<DockGroup>(scene.Now.Documents).Panels);
        Assert.Empty(scene.Now.Left.AutoHidden);
        Assert.Empty(scene.Now.Hidden);
    }

    /// <summary>
    /// The button of a folded tool slides the tool out over the content, at the size of its edge, with the focus in it. The pointer that
    /// leaves it does not slide it in; a press outside it does, and the focus goes back to the button unless the press takes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document "d1" and a tool "t1" folded to the left.
    ///
    /// Steps:
    /// - Click the button; move the pointer over it, then over the document; press on the document's empty space; click the button and press on
    ///   the document's "x".
    ///
    /// Expected:
    /// - The tool is 300 × 600 at x 30, over the document, which keeps its 770; the focus is in the tool, still after the pointer left;
    ///   the button is expandable, and expanded while the tool is out. After the first press it is folded with the focus on the button,
    ///   and after the second with the focus on "x".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FoldedTool_SlidesOut_AndAPressOutsideSlidesItIn()
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("t1", DockTarget.Edge(DockSide.Left)).AutoHide("t1", true));
        Element button = scene.Folded["t1"];
        bool? folded = scene.IsExpanded(button);

        scene.App.Pointer.Click(button);
        _ = scene.App.PumpAndSettle();
        (Rect Tool, Rect Document, string Focused, bool? Expanded) @out = (
            scene.SlidBox("t1"),
            scene.GroupBox("d1"),
            scene.Focused(),
            scene.IsExpanded(button)
        );
        scene.App.Pointer.Move(200, 300);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(600, 300);
        _ = scene.App.PumpAndSettle();
        bool stays = scene.IsShown("t1");
        scene.App.Pointer.Down();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        (bool Shown, string Focused) pressed = (scene.IsShown("t1"), scene.Focused());

        // With its left at 30, the document's boxes are under the tool: the second press goes to a document at the right.
        scene.Change(l => l.Open("d2", DockTarget.Split("d1", DockSide.Right)));
        scene.App.Pointer.Click(button);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.X["d2"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(new Rect(30, 0, 300, 600), @out.Tool);
        Assert.Equal(new Rect(30, 0, 770, 600), @out.Document);
        Assert.Equal("t1.x", @out.Focused);
        Assert.Equal((false, true), (folded, @out.Expanded));
        Assert.True(stays);
        Assert.Equal((false, "fold t1"), pressed);
        Assert.Equal((false, "d2.x"), (scene.IsShown("t1"), scene.Focused()));
    }

    /// <summary>
    /// Escape slides the tool back in and gives the focus to its button; the button slides it in too; another tool's button puts that
    /// tool in its place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tools "t1" and "t2" folded to the left, "t3" to the bottom, and "t4" to the right.
    ///
    /// Steps:
    /// - Click "t1"; Escape. Click "t1"; click "t1". Click "t1"; click "t2"; click "t4". Escape; click "t3".
    ///
    /// Expected:
    /// - Folded with the focus on the button, twice; then only "t2" is out with the focus in it, then only "t4", 300 wide at
    ///   the right beside its button. "t3" is 200 high at the bottom above its button, between the names of the two sides.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EscapeOrTheButton_SlidesTheToolIn_AndAnotherTakesItsPlace()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1")
                .Open("t1", DockTarget.Edge(DockSide.Left))
                .Open("t2", DockTarget.Edge(DockSide.Left))
                .Open("t3", DockTarget.Edge(DockSide.Bottom))
                .Open("t4", DockTarget.Edge(DockSide.Right))
                .AutoHide("t1", true)
                .AutoHide("t2", true)
                .AutoHide("t3", true)
                .AutoHide("t4", true)
        );
        void Click(string id)
        {
            scene.App.Pointer.Click(scene.Folded[id]);
            _ = scene.App.PumpAndSettle();
        }

        Click("t1");
        _ = scene.Press(Key.Escape);
        (bool, string) escaped = (scene.IsShown("t1"), scene.Focused());
        Click("t1");
        Click("t1");
        (bool, string) clicked = (scene.IsShown("t1"), scene.Focused());
        Click("t1");
        Click("t2");
        (bool, bool, string) second = (scene.IsShown("t1"), scene.IsShown("t2"), scene.Focused());
        Click("t4");
        (bool, bool, string) third = (scene.IsShown("t2"), scene.IsShown("t4"), scene.Focused());
        Rect right = scene.SlidBox("t4");
        _ = scene.Press(Key.Escape);
        Click("t3");

        Assert.Equal((false, "fold t1"), escaped);
        Assert.Equal((false, "fold t1"), clicked);
        Assert.Equal((false, true, "t2.x"), second);
        Assert.Equal((false, true, "t4.x"), third);
        Assert.Equal(new Rect(470, 0, 300, 600), right);
        Assert.Equal((false, true, "t3.x"), (scene.IsShown("t4"), scene.IsShown("t3"), scene.Focused()));
        Assert.Equal(new Rect(30, 380, 740, 200), scene.SlidBox("t3"));
    }

    /// <summary>
    /// A folded tool the app opens, shows, or selects slides out, each time it is asked, with the focus left where it is; from a tool
    /// that was out, the focus goes on into the one that takes its place. An old layout set again brings nothing out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document "d1" with the focus, and tools "t1" and "t2" folded to the left.
    ///
    /// Steps:
    /// - Open "t1", show it, and select it, with Escape after each. Select it and move the focus to "d1"'s "y" in the same update, then
    ///   Escape. Click the button of "t1" and select "t2". Escape; set the layout that selected "t1" again; put a tool "t3" at the left
    ///   and fold it in one update.
    ///
    /// Expected:
    /// - "t1" is out with the focus in "d1" each time, and folded after each Escape. Then "t2" is out with the focus in it. The old
    ///   layout and the new tool leave all three folded.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FoldedTool_ChosenByTheApp_SlidesOut()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1")
                .Open("t1", DockTarget.Edge(DockSide.Left))
                .Open("t2", DockTarget.Edge(DockSide.Left))
                .AutoHide("t1", true)
                .AutoHide("t2", true)
        );
        bool atStart = scene.IsShown("t1") || scene.IsShown("t2");
        scene.FocusIn("d1");
        var shown = new List<(bool, string, bool)>();
        foreach (Func<DockLayout, DockLayout> choose in (Func<DockLayout, DockLayout>[])[l => l.Open("t1"), l => l.Show("t1"), l => l.Select("t1")])
        {
            scene.Change(choose);
            (bool isOut, string focused) = (scene.IsShown("t1"), scene.Focused());
            _ = scene.Press(Key.Escape);
            shown.Add((isOut, focused, scene.IsShown("t1")));
        }

        DockLayout old = scene.Now;
        scene.Layout.Set(scene.Now.Select("t1"));
        Assert.True(scene.App.Focus(scene.Y["d1"]));
        _ = scene.App.PumpAndSettle();
        (bool, string) moved = (scene.IsShown("t1"), scene.Focused());
        _ = scene.Press(Key.Escape);

        scene.App.Pointer.Click(scene.Folded["t1"]);
        _ = scene.App.PumpAndSettle();
        scene.Change(l => l.Select("t2"));
        (bool, bool, string) replaced = (scene.IsShown("t1"), scene.IsShown("t2"), scene.Focused());
        _ = scene.Press(Key.Escape);

        scene.Change(_ => old);
        scene.Change(l => l.Open("t3", DockTarget.Edge(DockSide.Left)).AutoHide("t3", true));

        Assert.False(atStart);
        Assert.Equal([(true, "d1.x", false), (true, "d1.x", false), (true, "d1.x", false)], shown);
        Assert.Equal((true, "d1.y"), moved);
        Assert.Equal((false, true, "t2.x"), replaced);
        Assert.Equal(["t1", "t2", "t3"], scene.Now.Left.AutoHidden);
        Assert.False(scene.IsShown("t1") || scene.IsShown("t2") || scene.IsShown("t3"));
    }

    /// <summary>
    /// A folded tool the layout selects before the dock is made is out from the first frame, and a press outside slides it in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A layout with a document "d1" and a tool "t1", folded to the left and then selected.
    ///
    /// Steps:
    /// - Show the dock; press on the document beside the tool.
    ///
    /// Expected:
    /// - "t1" is out over "d1"; then it is folded.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FoldedTool_SelectedAtTheStart_IsOut()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1").Open("t1", DockTarget.Edge(DockSide.Left)).AutoHide("t1", true).Select("t1")
        );

        Assert.Equal(new Rect(30, 0, 300, 600), scene.SlidBox("t1"));
        Assert.True(scene.IsShown("t1"));

        scene.App.Pointer.Click(600, 300);
        _ = scene.App.PumpAndSettle();

        Assert.False(scene.IsShown("t1"));
    }

    /// <summary>
    /// The band at the inner side of the tool slid out changes the edge's size, down to the panel's least size: a drag is written to the
    /// layout at its release, a splitter's keys at once, and Escape gives a drag up.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tool "t1" folded to the left and slid out, 300 wide at x 30, so its band is around x 326.
    ///
    /// Steps:
    /// - Press the band, move by 50, and read; release; press, move by -1000, release; press, move by 40, Escape. Then Right with the
    ///   focus on the band.
    ///
    /// Expected:
    /// - The tool is 350 wide while the layout still has 300, then 350; 100; 100 again; 110.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SlidTool_IsResizedByItsInnerSide()
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("t1", DockTarget.Edge(DockSide.Left)).AutoHide("t1", true));
        scene.App.Pointer.Click(scene.Folded["t1"]);
        _ = scene.App.PumpAndSettle();
        void Drag(int from, int to, bool release = true)
        {
            scene.App.Pointer.Move(from, 300);
            scene.App.Pointer.Down();
            scene.App.Pointer.Move(to, 300);
            _ = scene.App.PumpAndSettle();
            if (release)
            {
                scene.App.Pointer.Up();
                _ = scene.App.PumpAndSettle();
            }
        }

        Drag(326, 376, release: false);
        (float, double) during = (scene.SlidBox("t1").Width, scene.Now.Left.Size);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        (float, double) after = (scene.SlidBox("t1").Width, scene.Now.Left.Size);
        Drag(376, -624);
        double least = scene.Now.Left.Size;
        Drag(126, 166, release: false);
        _ = scene.Press(Key.Escape);
        double given = scene.Now.Left.Size;
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        _ = scene.Press(Key.Right);

        Assert.Equal((350f, 300.0), during);
        Assert.Equal((350f, 350.0), after);
        Assert.Equal((100.0, 100.0), (least, given));
        Assert.Equal((110.0, 110f), (scene.Now.Left.Size, scene.SlidBox("t1").Width));
    }

    /// <summary>
    /// <see cref="DockActions.ToggleAutoHide"/> folds a tool to its edge, from the documents to its default edge, and puts the tool slid out
    /// back; the focus goes to the group that had it before, and stays in a tool put back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document "d1" with the focus, then a tool "t1" at the bottom.
    ///
    /// Steps:
    /// - Toggle with the focus in "t1"; click its button; toggle again; move the tool to the documents and toggle.
    ///
    /// Expected:
    /// - Folded to the bottom with the focus in "d1"; back at the bottom with the focus in "t1"; folded to the left, its default.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToggleAutoHide_FoldsATool_AndPutsItBack()
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("t1", DockTarget.Edge(DockSide.Bottom)));
        scene.FocusIn("d1");
        scene.FocusIn("t1");

        scene.Do(new DockActions.ToggleAutoHide());
        (string, string) folded = (Assert.Single(scene.Now.Bottom.AutoHidden), scene.Focused());
        scene.App.Pointer.Click(scene.Folded["t1"]);
        _ = scene.App.PumpAndSettle();
        scene.Do(new DockActions.ToggleAutoHide());
        (bool, string) back = (scene.Now.Bottom.Content is DockGroup, scene.Focused());
        scene.Change(l => l.Move("t1", DockTarget.Documents));
        scene.FocusIn("t1");
        scene.Do(new DockActions.ToggleAutoHide());

        Assert.Equal(("t1", "d1.x"), folded);
        Assert.Equal((true, "t1.x"), back);
        Assert.Equal(["t1"], scene.Now.Left.AutoHidden);
        Assert.Equal(1, scene.Made["t1"]);
    }

    /// <summary>
    /// A group fills the dock while <see cref="DockOptions.Zoomed"/> names one of its panels, written by the app or by
    /// <see cref="DockActions.ToggleZoom"/>. The other groups are hidden and come back as they were, with no content made again and the
    /// focus where it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document "d1", "d2" right of it, and tools at the left and folded to the bottom; the focus on "d1"'s "y".
    ///
    /// Steps:
    /// - Write "d1"; write null; toggle; toggle.
    ///
    /// Expected:
    /// - "d1" has 800 × 600 and "d2" and the button take no part; "d1" has its old box, with "d2" shown; the signal has "d1", then
    ///   null. The focus is on "d1"'s "y" throughout, and each content was made once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Zoomed_FillsTheDock_AndGivesTheGroupBack()
    {
        Signal<string?> zoomed = Signal.Create<string?>(null);
        await using Scene scene = await Scene.StartAsync(
            l =>
                l.Open("d1")
                    .Open("d2", DockTarget.Split("d1", DockSide.Right))
                    .Open("t1", DockTarget.Edge(DockSide.Left))
                    .Open("t2", DockTarget.Edge(DockSide.Bottom))
                    .AutoHide("t2", true),
            new DockOptions { Zoomed = zoomed }
        );
        _ = scene.App.Focus(scene.Y["d1"]);
        _ = scene.App.PumpAndSettle();
        Rect before = scene.GroupBox("d1");

        zoomed.Set("d1");
        _ = scene.App.PumpAndSettle();
        (Rect, bool, string) zoom = (scene.GroupBox("d1"), scene.App.Tree.Focus.CanFocus(scene.X["d2"].Node), scene.Focused());
        zoomed.Set(null);
        _ = scene.App.PumpAndSettle();
        (Rect, bool, string) back = (scene.GroupBox("d1"), scene.App.Tree.Focus.CanFocus(scene.X["d2"].Node), scene.Focused());
        scene.Do(new DockActions.ToggleZoom());
        string? on = zoomed.Peek();
        scene.Do(new DockActions.ToggleZoom());

        Assert.Equal((new Rect(0, 0, 800, 600), false, "d1.y"), zoom);
        Assert.Equal((before, true, "d1.y"), back);
        Assert.Equal("d1", on);
        Assert.Null(zoomed.Peek());
        Assert.Equal("d1.y", scene.Focused());
        Assert.All(scene.Made.Values, static n => Assert.Equal(1, n));
    }

    /// <summary>
    /// The zoom ends when its panel leaves its group, when a panel of a hidden group is selected or opened, and at F6, which goes on to the
    /// next group. Closing a hidden panel, and selecting a tab of the zoomed group, leave it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" and "d2" in one group, "d3" and "d4" right of it, a tool "t1" at the left, and a tool "t2" folded to the bottom.
    ///
    /// Steps:
    /// - Zoom "d2" before each: close "d2"; select "d3"; open "d5" in "d3"'s group; F6; close "d4" while it is selected; select "d1".
    ///   Zoom "d1" before each: select "t1", the only tab of its group; open "t2"; select "t1" and zoom "d1" in one update. Then write an
    ///   ID that no group has.
    ///
    /// Expected:
    /// - null, null, null, null with the focus in the group after "d2"'s, "d1" zoomed still, "d1" zoomed still. Then null;
    ///   null with "t2" slid out; "d1", which the app wrote with the choice; null.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Zoom_EndsWhenItWouldHideWhatIsChosen()
    {
        Signal<string?> zoomed = Signal.Create<string?>(null);
        await using Scene scene = await Scene.StartAsync(
            l =>
                l.Open("d1")
                    .Open("d2")
                    .Open("d3", DockTarget.Split("d2", DockSide.Right))
                    .Open("d4", DockTarget.Tabs("d3"))
                    .Open("t1", DockTarget.Edge(DockSide.Left))
                    .Open("t2", DockTarget.Edge(DockSide.Bottom))
                    .AutoHide("t2", true),
            new DockOptions { Zoomed = zoomed }
        );
        void Zoom(string id)
        {
            scene.FocusIn(id);
            zoomed.Set(id);
            _ = scene.App.PumpAndSettle();
            Assert.Equal(id, zoomed.Peek());
        }

        Zoom("d2");
        scene.Change(l => l.Close("d2"));
        Assert.Null(zoomed.Peek());

        Zoom("d1");
        scene.Change(l => l.Select("d3"));
        Assert.Null(zoomed.Peek());

        Zoom("d1");
        scene.Change(l => l.Open("d5", DockTarget.Tabs("d3")));
        Assert.Null(zoomed.Peek());

        Zoom("d1");
        _ = scene.Press(Key.F6);
        Assert.Null(zoomed.Peek());
        Assert.Equal("d5.x", scene.Focused());

        scene.Change(l => l.Select("d4").Open("d2", DockTarget.Tabs("d1")));
        Zoom("d1");
        scene.Change(l => l.Close("d4"));
        Assert.Equal("d1", zoomed.Peek());
        scene.Change(l => l.Select("d2"));
        Assert.Equal("d1", zoomed.Peek());

        Zoom("d1");
        scene.Change(l => l.Select("t1"));
        Assert.Null(zoomed.Peek());

        Zoom("d1");
        scene.Change(l => l.Open("t2"));
        Assert.Null(zoomed.Peek());
        Assert.True(scene.IsShown("t2"));

        scene.Layout.Set(scene.Now.Select("t1"));
        zoomed.Set("d1");
        _ = scene.App.PumpAndSettle();
        Assert.Equal("d1", zoomed.Peek());

        zoomed.Set("t9");
        _ = scene.App.PumpAndSettle();
        Assert.Null(zoomed.Peek());
    }

    /// <summary>
    /// A drag of a line writes the layout once, at the release: the shares of a split, which add up to 1, and the size of an edge. A line
    /// stops at the least size of the panels on its side.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" and "d2" side by side, 250 wide each, and a tool "t1" at the left, 300 wide; the least size is 100.
    ///
    /// Steps:
    /// - Drag the line at 550 by 50, reading the count of layouts during the drag; drag the line at 300 by -60, then by -500.
    ///
    /// Expected:
    /// - No layout during the drag, one after it, with the shares 0.6 and 0.4; the left edge is 240, then 100, and the shares stay.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Lines_WriteTheSizesAtTheRelease()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1").Open("d2", DockTarget.Split("d1", DockSide.Right)).Open("t1", DockTarget.Edge(DockSide.Left))
        );
        int written = 0;
        _ = scene.Layout.Get();
        ScopeHandle watch = scene.Watch(() => written++);
        int start = written;

        scene.App.Pointer.Move(550, 300);
        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(580, 300);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(600, 300);
        _ = scene.App.PumpAndSettle();
        (int, float) during = (written - start, scene.GroupBox("d1").Width);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        int after = written - start;
        IReadOnlyList<double> shares = Assert.IsType<DockSplit>(scene.Now.Documents).Sizes;
        scene.Drag(300, 240);
        double left = scene.Now.Left.Size;
        scene.Drag(240, -260);
        Scope.Dispose(watch);

        Assert.Equal((0, 300f), during);
        Assert.Equal(1, after);
        Assert.Equal((0.6, 0.4), (Math.Round(shares[0], 6), Math.Round(shares[1], 6)));
        Assert.Equal(240, left, 3);
        Assert.Equal(100, scene.Now.Left.Size, 3);
        Assert.Equal(0.6, Assert.IsType<DockSplit>(scene.Now.Documents).Sizes[0], 6);
    }

    /// <summary>
    /// A drag of a line between two groups allocates nothing in a steady state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" and "d2" side by side; a press on the line, warmed up by 200 moves.
    ///
    /// Steps:
    /// - 1,000 moves by 10 and back, each with its frame.
    ///
    /// Expected:
    /// - No bytes allocated, and every move changed the width.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DragOfALine_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("d2", DockTarget.Split("d1", DockSide.Right)));
        NodeHandle d1 = scene.GroupNode("d1");
        int changed = 0;
        void Move(int i)
        {
            float before = scene.App.Tree.GetRect(d1).Width;
            scene.App.Pointer.Move((i & 1) == 0 ? 410 : 400, 300);
            _ = scene.App.PumpAndSettle();
            changed += scene.App.Tree.GetRect(d1).Width != before ? 1 : 0;
        }

        scene.App.Pointer.Move(400, 300);
        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();
        for (int i = 0; i < 200; i++)
        {
            Move(i);
        }

        changed = 0;
        int moves = PerformanceAssert.DoesNotAllocate(1_000, Move);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(moves, changed);
    }

    /// <summary>
    /// A layout that floats a panel is shown without it, and the panel comes back with the content it had.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" and "d2" in one group.
    ///
    /// Steps:
    /// - Float "d2"; move it back.
    ///
    /// Expected:
    /// - Only "d1" is shown; then "d2" is, made once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FloatingPanel_IsNotShown_AndKeepsItsContent()
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("d2"));

        scene.Change(l => l.Float("d2"));
        bool shown = scene.IsShown("d2");
        scene.Change(l => l.Move("d2", DockTarget.Documents));

        Assert.False(shown);
        Assert.True(scene.IsShown("d2"));
        Assert.Equal(1, scene.Made["d2"]);
    }

    // A dock of 800 × 600 at (0, 0) in a box that counts the actions the dock leaves, with the looks and the contents kept by panel.
    private sealed class Scene : IAsyncDisposable
    {
        private Element _box;
        private Element _face;

        public HeadlessApp App { get; private set; } = null!;

        public Signal<DockLayout> Layout { get; private set; } = null!;

        public DockLayout Now => Layout.Peek();

        private int _read;

        public int PassedOn { get; private set; }

        public HashSet<string> Forgotten { get; } = [];

        public Dictionary<string, int> Made { get; } = [];

        public Dictionary<string, Element> Tabs { get; } = [];

        public Dictionary<string, Element> Folded { get; } = [];

        public Dictionary<string, Element> X { get; } = [];

        public Dictionary<string, Element> Y { get; } = [];

        private Dictionary<string, IReadOnlySignal<string>> Titles { get; } = [];

        public static async Task<Scene> StartAsync(
            Func<DockLayout, DockLayout> layout,
            DockOptions? options = null,
            Func<Element, Element>? around = null
        )
        {
            var scene = new Scene();
            scene.Layout = Signal.Create(layout(DockLayout.Create(scene.Define)));
            string NameOf(DockPanelLook look) => look.Title.Get();
            var dress = new DockDress(
                group => new DockGroupDress(look => scene.Tabs[NameOf(group.PanelOf(look.Item.Get()))] = Box().Width(40).Height(20)),
                (panel, _, _) => scene.Folded[NameOf(panel)] = Box().Width(30).Height(20),
                dropFace: () => scene._face = Box()
            );
            scene.App = await HeadlessApp.StartAsync(
                () =>
                {
                    Element dock = ThemedDock(scene.Layout, options, dress).FlexGrow(1).MinWidth(0);
                    scene._box = Row(around?.Invoke(dock) ?? dock)
                        .Width(800)
                        .Height(600)
                        .OnActionsOf<DockAction>(
                            (in ActionEvent<DockAction> e) =>
                            {
                                scene.PassedOn++;
                                e.Propagate();
                            }
                        )
                        .OnActionsOf<TabsAction>((in ActionEvent<TabsAction> _) => scene.PassedOn++);
                    return Column(scene._box).AlignItems(AlignItems.Start);
                },
                new HeadlessOptions { Width = 1000, Height = 700 }
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public void Change(Func<DockLayout, DockLayout> change)
        {
            Layout.Set(change(Layout.Peek()));
            _ = App.PumpAndSettle();
        }

        public ScopeHandle Watch(Action changed) =>
            Scope.Create(() =>
                Effect.Create(() =>
                {
                    _ = Layout.Get();
                    changed();
                })
            );

        public void Resize(float width, float height)
        {
            _ = _box.Width(width).Height(height);
            _ = App.PumpAndSettle();
        }

        public bool Press(Key key, KeyModifiers modifiers = default)
        {
            bool handled = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
            return handled;
        }

        // Dispatches an action from the focused node, as a menu does.
        public void Do(IAction action)
        {
            _ = App.Tree.Actions.Dispatch(App.Tree.Focus.Focused, action);
            _ = App.PumpAndSettle();
        }

        // Selects a panel and puts the focus on its "x".
        public void FocusIn(string id)
        {
            if (GroupOf(id).Selected != id)
            {
                Change(l => l.Select(id));
            }

            Assert.True(App.Focus(X[id]), id);
            _ = App.PumpAndSettle();
        }

        public void Drag(int from, int to)
        {
            App.Pointer.Move(from, 300);
            App.Pointer.Down();
            _ = App.PumpAndSettle();
            App.Pointer.Move(to, 300);
            _ = App.PumpAndSettle();
            App.Pointer.Up();
            _ = App.PumpAndSettle();
        }

        // Presses a panel's tab and drags it to a point, with the button still down.
        public void DragTab(string id, int x, int y)
        {
            Element shown = Tabs[id];
            Rect tab = App.Tree.WindowBoxOf(shown.Node);
            App.Pointer.Move((int)tab.X + 5, (int)tab.Y + 5);
            App.Pointer.Down();
            App.Pointer.Move((int)tab.X + 20, (int)tab.Y + 5);
            _ = App.PumpAndSettle();

            // The drag's picture of the tab is made by the same function, and is gone after the drag.
            Tabs[id] = shown;
            Hover(x, y);
        }

        public void Hover(int x, int y)
        {
            App.Pointer.Move(x, y);
            _ = App.PumpAndSettle();
        }

        public void Drop()
        {
            App.Pointer.Up();
            _ = App.PumpAndSettle();
        }

        // The face that shows where the drop puts the tab, or null while none does.
        public Rect? Face() => App.Tree.WrittenStyleOf(_face.Node).Hidden ? null : App.Tree.WindowBoxOf(_face.Node);

        // The layout in short: "|" splits left and right, "/" top and bottom, and the edges with a panel follow the documents.
        public string Shape()
        {
            DockLayout now = Now;
            static string Of(DockNode node) =>
                node switch
                {
                    DockGroup group => string.Join(',', group.Panels),
                    DockSplit split => $"({string.Join(split.Axis == SemanticsOrientation.Horizontal ? '|' : '/', split.Children.Select(Of))})",
                    _ => "?",
                };
            return Of(now.Documents)
                + string.Concat(
                    new[] { ("left", now.Left), ("top", now.Top), ("right", now.Right), ("bottom", now.Bottom) }.Select(e =>
                        (e.Item2.Content is { } content ? $" {e.Item1}:{Of(content)}" : string.Empty)
                        + (e.Item2.AutoHidden.Count > 0 ? $" {e.Item1}!{string.Join(',', e.Item2.AutoHidden)}" : string.Empty)
                    )
                );
        }

        // Opens the menu of a tab or a folded name with the right button, and returns its items (Items).
        public string[] OpenMenu(Element target)
        {
            App.Pointer.Click(target, PointerButton.Right);
            _ = App.PumpAndSettle();
            return Items();
        }

        // The items of the open menus: the name, "-" before a disabled one, and "+" before a checked one.
        public string[] Items() =>
            [
                .. MenuNodes()
                    .Select(n =>
                        (n.Info.IsDisabled ? "-" : string.Empty) + ((n.Info.States & SemanticsStates.Checked) != 0 ? "+" : string.Empty) + n.Info.Name
                    ),
            ];

        // Chooses an item of an open menu, or opens its submenu.
        public void Choose(string name)
        {
            App.Pointer.Click(MenuNodes().Single(n => n.Info.Name == name).Element);
            _ = App.PumpAndSettle();
        }

        // What was read since the last call.
        public string[] Said()
        {
            string[] said = [.. App.Announcements.Skip(_read).Select(a => a.Message)];
            _read = App.Announcements.Count;
            return said;
        }

        private IEnumerable<(Element Element, AccessibilityNodeInfo Info)> MenuNodes() =>
            App.FindByRole(SemanticsRole.MenuItem)
                .Concat(App.FindByRole(SemanticsRole.MenuItemCheckBox))
                .Select(e => (e, App.AccessibilityOf(e)))
                .OrderBy(n => n.Item2.Bounds.X)
                .ThenBy(n => n.Item2.Bounds.Y);

        // The group of the layout that holds a panel.
        public DockGroup GroupOf(string id)
        {
            DockLayout now = Now;
            return new[] { now.Documents, now.Left.Content, now.Top.Content, now.Right.Content, now.Bottom.Content }
                .SelectMany(Groups)
                .Single(g => g.Panels.Contains(id));
        }

        // The node of a panel's group: its tabs and its content.
        public NodeHandle GroupNode(string id)
        {
            NodeHandle node = Tabs[id].Node;
            while (App.Tree.Nodes.GetRef(node).Input?.KeyContext?.Has(PrimitiveKeyBindings.TabsContext) != true)
            {
                node = App.Tree.Nodes.GetRef(node).Parent;
            }

            return node;
        }

        public Rect GroupBox(string id) => App.Tree.WindowBoxOf(GroupNode(id));

        // The box of the tool slid out: the named group around its content.
        public Rect SlidBox(string id) => App.Tree.WindowBoxOf(Assert.Single(App.FindByRole(SemanticsRole.Group, id)).Node);

        // Whether a panel's content can take the focus: it is made, placed, and not hidden.
        public bool IsShown(string id) => X.TryGetValue(id, out Element x) && App.Tree.Nodes.IsAlive(x.Node) && App.Tree.Focus.CanFocus(x.Node);

        public bool? IsExpanded(Element look) => App.AccessibilityOf(new Element(App.Tree, App.Tree.Nodes.GetRef(look.Node).Parent)).IsExpanded;

        public string?[] Regions() => [.. App.FindByRole(SemanticsRole.Region).Select(r => App.AccessibilityOf(r).Name).Order()];

        // The focused node: "d1.x", "tab d1", or "fold t1", else "other".
        public string Focused()
        {
            NodeHandle focused = App.Tree.Focus.Focused;
            if (focused.IsNone)
            {
                return "none";
            }

            NodeHandle child = App.Tree.Nodes.GetRef(focused).FirstChild;
            return X.FirstOrDefault(p => p.Value.Node == focused).Key is { } x ? x + ".x"
                : Y.FirstOrDefault(p => p.Value.Node == focused).Key is { } y ? y + ".y"
                : Tabs.FirstOrDefault(p => p.Value.Node == focused).Key is { } tab ? "tab " + tab
                : Folded.FirstOrDefault(p => p.Value.Node == child || p.Value.Node == focused).Key is { } fold ? "fold " + fold
                : "other";
        }

        // What waits to be read has its time: an app that ends with a timer due throws.
        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }

        private static IEnumerable<DockGroup> Groups(DockNode? node) =>
            node switch
            {
                DockGroup group => [group],
                DockSplit split => split.Children.SelectMany(Groups),
                _ => [],
            };

        private DockPanel? Define(string id)
        {
            if (Forgotten.Contains(id))
            {
                return null;
            }

            if (!Titles.TryGetValue(id, out IReadOnlySignal<string>? title))
            {
                Titles[id] = title = Signal.Create(id);
            }

            var panel = new DockPanel(title, () =>
            {
                Made[id] = Made.GetValueOrDefault(id) + 1;
                X[id] = Box().Width(50).Height(20).Focusable();
                Y[id] = Box().Width(50).Height(20).Focusable();
                return Column(X[id], Y[id]);
            });
            return id[0] switch
            {
                't' => panel with { Kind = DockPanelKind.Tool, DefaultPlace = DockSide.Left },
                'b' => panel with { Kind = DockPanelKind.Tool, Places = DockPlaces.Bottom | DockPlaces.Documents },
                'l' => panel with { Kind = DockPanelKind.Tool, DefaultPlace = DockSide.Left, CanClose = false, CanMove = false, CanAutoHide = false },
                'n' => panel with { CanClose = false, CanMove = false },
                _ => panel,
            };
        }
    }
}
