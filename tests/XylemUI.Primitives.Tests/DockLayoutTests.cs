namespace XylemUI.Primitives.Tests;

// The layout model of the dock (row DK2, Issue #2073, design §13.1, "ドッキング"): the seven methods by the rows of the design's
// table, the tidy tree, the errors, and the JSON. The panels: "d…" are documents, "t…" tools (left by default), "b…" tools that go
// only to the bottom and the documents' area, "w…" tools with a minimum of 400 × 300, "n…" documents that may not float, and "x…"
// have no definition. The model never reads a title, so all panels share one, made on the UI thread as a signal must be.
[Collection(UiThreadGroup.Name)]
public sealed class DockLayoutTests
{
    private static readonly Func<Element> NoContent = () => throw new InvalidOperationException("The model never makes content.");

    private static IReadOnlySignal<string>? _title;

    public DockLayoutTests(UiThreadFixture ui) => ui.Invoke(() => _title ??= Signal.Create("panel"));

    private static DockPanel? Panel(string id) =>
        id[0] switch
        {
            'd' => new DockPanel(_title!, NoContent),
            'n' => new DockPanel(_title!, NoContent) { Places = DockPlaces.Documents },
            't' => new DockPanel(_title!, NoContent) { Kind = DockPanelKind.Tool, DefaultPlace = DockSide.Left },
            'b' => new DockPanel(_title!, NoContent) { Kind = DockPanelKind.Tool, Places = DockPlaces.Bottom | DockPlaces.Documents },
            'w' => new DockPanel(_title!, NoContent)
            {
                Kind = DockPanelKind.Tool,
                DefaultPlace = DockSide.Right,
                MinimumSize = new(400, 300),
            },
            'e' => new DockPanel(_title!, NoContent) { Places = DockPlaces.Documents | DockPlaces.Left },
            _ => null,
        };

    private static DockLayout Empty => DockLayout.Create(Panel);

    private static DockGroup Group(DockNode node) => Assert.IsType<DockGroup>(node);

    /// <summary>
    /// A new layout has one group with no panel in the documents' area, empty edges, and no window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Create a layout.
    ///
    /// Expected:
    /// - The documents' tree is a group of no panel whose selected panel is empty; the edges have no content, size 0, and no folded
    ///   tool; there is no window and no closed tool.
    /// </remarks>
    [Fact]
    public void Create_HasOneEmptyDocumentsGroup()
    {
        DockLayout layout = Empty;

        DockGroup documents = Group(layout.Documents);
        Assert.Empty(documents.Panels);
        Assert.Equal(string.Empty, documents.Selected);
        foreach (DockEdge edge in (DockEdge[])[layout.Left, layout.Top, layout.Right, layout.Bottom])
        {
            Assert.Null(edge.Content);
            Assert.Equal(0, edge.Size);
            Assert.Empty(edge.AutoHidden);
        }

        Assert.Empty(layout.Floating);
        Assert.Empty(layout.Hidden);
    }

    /// <summary>
    /// Open puts a document directly right of the selected tab of the documents' group used last and selects it; opening it again
    /// only selects it; the given layout does not change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty layout.
    ///
    /// Steps:
    /// - Open "d1" and "d2", select "d1", open "d3", then open "d2" again.
    ///
    /// Expected:
    /// - After "d3": panels d1, d3, d2 with d3 selected and d3, d1, d2 the recent order; after "d2" again: the same panels with d2
    ///   selected; the layout before each call is unchanged.
    /// </remarks>
    [Fact]
    public void Open_PutsRightOfTheSelectedTab_AndAgainSelects()
    {
        DockLayout before = Empty.Open("d1").Open("d2").Select("d1");

        DockLayout opened = before.Open("d3");
        DockLayout again = opened.Open("d2");

        Assert.Equal(["d1", "d2"], Group(before.Documents).Panels);
        DockGroup group = Group(opened.Documents);
        Assert.Equal(["d1", "d3", "d2"], group.Panels);
        Assert.Equal("d3", group.Selected);
        Assert.Equal(["d3", "d1", "d2"], group.Recent);
        Assert.Equal(["d1", "d3", "d2"], Group(again.Documents).Panels);
        Assert.Equal("d2", Group(again.Documents).Selected);
    }

    /// <summary>
    /// A tool opened at an empty edge makes the edge's group, 300 wide at the left and right and 200 tall at the top and bottom, or
    /// the panel's minimum when that is larger; a second tool joins the group, and the edge keeps its size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty layout.
    ///
    /// Steps:
    /// - Open "t1" at the left edge, "t2" at the left edge, "t3" at the top edge, "w1" at the right edge and at the bottom edge.
    ///
    /// Expected:
    /// - Left: one group t1, t2 with t2 selected, size 300; top: 200; right: 400 (w1's width); bottom after moving w1: 300 (its
    ///   height).
    /// </remarks>
    [Fact]
    public void Open_AtAnEmptyEdge_TakesThreeHundredOrTwoHundredOrTheMinimum()
    {
        DockLayout layout = Empty
            .Open("t1", DockTarget.Edge(DockSide.Left))
            .Open("t2", DockTarget.Edge(DockSide.Left))
            .Open("t3", DockTarget.Edge(DockSide.Top))
            .Open("w1", DockTarget.Edge(DockSide.Right));
        DockLayout moved = layout.Move("w1", DockTarget.Edge(DockSide.Bottom));

        DockGroup left = Group(layout.Left.Content!);
        Assert.Equal(["t1", "t2"], left.Panels);
        Assert.Equal("t2", left.Selected);
        Assert.Equal(300, layout.Left.Size);
        Assert.Equal(200, layout.Top.Size);
        Assert.Equal(400, layout.Right.Size);
        Assert.Equal(300, moved.Bottom.Size);
        Assert.Null(moved.Right.Content);
        Assert.Equal(400, moved.Right.Size);
    }

    /// <summary>
    /// Closing a document takes it out and selects the most recently used of the others; closing the last one keeps the empty
    /// documents' group, and no closed tool is recorded.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1", "d2", "d3" opened in that order, then "d1" selected.
    ///
    /// Steps:
    /// - Close "d1", then "d3" and "d2".
    ///
    /// Expected:
    /// - After "d1": d2, d3 with d3 selected (used after d2); at the end one group of no panel, and no closed tool.
    /// </remarks>
    [Fact]
    public void Close_Document_SelectsTheMostRecent_AndKeepsTheLastGroup()
    {
        DockLayout layout = Empty.Open("d1").Open("d2").Open("d3").Select("d1");

        DockLayout one = layout.Close("d1");
        DockLayout none = one.Close("d3").Close("d2");

        Assert.Equal(["d2", "d3"], Group(one.Documents).Panels);
        Assert.Equal("d3", Group(one.Documents).Selected);
        Assert.Empty(Group(none.Documents).Panels);
        Assert.Empty(none.Hidden);
    }

    /// <summary>
    /// Closing a tool hides it with its place, by the tab that becomes selected or at its edge, and Show puts it back there; a tool
    /// never placed shows at its default edge.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tools "t1" and "t2" at the left edge, and "t3" alone at the top edge.
    ///
    /// Steps:
    /// - Close "t2" and "t3", read the closed tools, show both, and show "t4", never placed.
    ///
    /// Expected:
    /// - Closed: t2 by the tab of t1, t3 at the top edge, and the top edge empty; after Show: t1, t2 at the left and t3 at the top,
    ///   no closed tool; t4 at the left edge (its default place).
    /// </remarks>
    [Fact]
    public void Close_Tool_HidesItsPlace_AndShowPutsItBack()
    {
        DockLayout layout = Empty
            .Open("t1", DockTarget.Edge(DockSide.Left))
            .Open("t2", DockTarget.Edge(DockSide.Left))
            .Open("t3", DockTarget.Edge(DockSide.Top));

        DockLayout closed = layout.Close("t2").Close("t3");
        DockLayout shown = closed.Show("t2").Show("t3");
        DockLayout fourth = shown.Show("t4");

        Assert.Equal([new DockHidden("t2", DockTarget.Tabs("t1")), new DockHidden("t3", DockTarget.Edge(DockSide.Top))], closed.Hidden);
        Assert.Null(closed.Top.Content);
        Assert.Equal(["t1", "t2"], Group(shown.Left.Content!).Panels);
        Assert.Equal(["t3"], Group(shown.Top.Content!).Panels);
        Assert.Empty(shown.Hidden);
        Assert.Equal(["t1", "t2", "t4"], Group(fourth.Left.Content!).Panels);
    }

    /// <summary>
    /// A tool that was alone in a floating window comes back at its default edge after it is closed and shown (Issue #2073's
    /// answer); a tool whose place is gone does the same.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tool "t1" floated alone; tools "t2" and "t3" at the top edge.
    ///
    /// Steps:
    /// - Close "t1" and show it; close "t2" (by t3's tab), close "t3", and show "t2".
    ///
    /// Expected:
    /// - t1 at the left edge and no window; t2 at the left edge, as t3's group is gone.
    /// </remarks>
    [Fact]
    public void Show_ToolWhosePlaceIsGone_ComesBackAtItsDefaultEdge()
    {
        DockLayout floated = Empty.Open("t1", DockTarget.Edge(DockSide.Top)).Float("t1");
        DockLayout tools = Empty.Open("t2", DockTarget.Edge(DockSide.Top)).Open("t3", DockTarget.Edge(DockSide.Top));

        DockLayout back = floated.Close("t1").Show("t1");
        DockLayout gone = tools.Close("t2").Close("t3").Show("t2");

        Assert.Empty(back.Floating);
        Assert.Equal(["t1"], Group(back.Left.Content!).Panels);
        Assert.Equal(["t2"], Group(gone.Left.Content!).Panels);
    }

    /// <summary>
    /// Move to a side splits the named panel's group, halves the share of a group in a split of the same axis, nests a split of the
    /// other axis, a group that leaves a split gives its share to the others in proportion, and taking the panel away again folds the
    /// split; Move to tabs puts the panel directly right of the named tab.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1", "d2", "d3" in one group.
    ///
    /// Steps:
    /// - Move "d2" to the right of "d1", "d3" to the right of "d2", then "d3" below "d2"; then move "d3" to the tabs of "d1".
    ///
    /// Expected:
    /// - Horizontal splits [d1, d3 | d2] at 0.5, 0.5, then [d1 | d2 | d3] at 0.5, 0.25, 0.25; then the last child a vertical split
    ///   [d2 / d3] (d3 left the horizontal split first, whose others share its quarter in proportion: 2/3, 1/3); then
    ///   [d1, d3 | d2] at 2/3, 1/3.
    /// </remarks>
    [Fact]
    public void Move_ToASide_Splits_AndAwayFoldsTheSplit()
    {
        DockLayout layout = Empty.Open("d1").Open("d2").Open("d3");

        DockLayout two = layout.Move("d2", DockTarget.Split("d1", DockSide.Right));
        DockLayout three = two.Move("d3", DockTarget.Split("d2", DockSide.Right));
        DockLayout nested = three.Move("d3", DockTarget.Split("d2", DockSide.Bottom));
        DockLayout back = nested.Move("d3", DockTarget.Tabs("d1"));

        DockSplit split = Assert.IsType<DockSplit>(two.Documents);
        Assert.Equal(SemanticsOrientation.Horizontal, split.Axis);
        Assert.Equal(["d1", "d3"], Group(split.Children[0]).Panels);
        Assert.Equal(["d2"], Group(split.Children[1]).Panels);
        Assert.Equal([0.5, 0.5], split.Sizes);
        DockSplit wide = Assert.IsType<DockSplit>(three.Documents);
        Assert.Equal(3, wide.Children.Count);
        Assert.Equal([0.5, 0.25, 0.25], wide.Sizes);
        DockSplit inner = Assert.IsType<DockSplit>(Assert.IsType<DockSplit>(nested.Documents).Children[1]);
        Assert.Equal(SemanticsOrientation.Vertical, inner.Axis);
        Assert.Equal(2.0 / 3, Assert.IsType<DockSplit>(nested.Documents).Sizes[0], 12);
        Assert.Equal(["d2"], Group(inner.Children[0]).Panels);
        Assert.Equal(["d3"], Group(inner.Children[1]).Panels);
        DockSplit folded = Assert.IsType<DockSplit>(back.Documents);
        Assert.Equal(["d1", "d3"], Group(folded.Children[0]).Panels);
        Assert.Equal(2.0 / 3, folded.Sizes[0], 12);
        Assert.Equal(1.0 / 3, folded.Sizes[1], 12);
    }

    /// <summary>
    /// A new document goes to the documents' group used last: the one selected last, and after a split the new group.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" and "d2" in two groups side by side (d2 moved right of d1).
    ///
    /// Steps:
    /// - Open "d3"; select "d1" and open "d4".
    ///
    /// Expected:
    /// - d3 in d2's group; d4 in d1's group.
    /// </remarks>
    [Fact]
    public void Open_Document_GoesToTheGroupUsedLast()
    {
        DockLayout split = Empty.Open("d1").Open("d2").Move("d2", DockTarget.Split("d1", DockSide.Right));

        DockLayout third = split.Open("d3");
        DockLayout fourth = third.Select("d1").Open("d4");

        Assert.Equal(["d2", "d3"], Group(Assert.IsType<DockSplit>(third.Documents).Children[1]).Panels);
        Assert.Equal(["d1", "d4"], Group(Assert.IsType<DockSplit>(fourth.Documents).Children[0]).Panels);
    }

    /// <summary>
    /// Float puts the panel in a new window with a size of 0 unless bounds are given, and keeps the place it came from; Move docks
    /// it again and drops that place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" and "d2" in one group.
    ///
    /// Steps:
    /// - Float "d2"; float "d1" at 10, 20, 300 × 200; move "d2" to the documents' area.
    ///
    /// Expected:
    /// - One window of d2 with default bounds and a normal state, the documents' group d1; a second window at the given bounds; after
    ///   the move one window, d2 in the documents' group.
    /// </remarks>
    [Fact]
    public void Float_MakesAWindow_AndMoveDocksIt()
    {
        DockLayout layout = Empty.Open("d1").Open("d2");

        DockLayout one = layout.Float("d2");
        DockLayout two = one.Float("d1", new Rect(10, 20, 300, 200));
        DockLayout docked = two.Move("d2", DockTarget.Documents);

        DockWindow window = Assert.Single(one.Floating);
        Assert.Equal(["d2"], Group(window.Content).Panels);
        Assert.Equal(default, window.Bounds);
        Assert.Equal(WindowState.Normal, window.State);
        Assert.Equal(["d1"], Group(one.Documents).Panels);
        Assert.Equal(new Rect(10, 20, 300, 200), two.Floating[1].Bounds);
        Assert.Single(docked.Floating);
        Assert.Equal(["d2"], Group(docked.Documents).Panels);
    }

    /// <summary>
    /// Float on a panel that floats already moves it to a new window and keeps the place it came from before it first floated,
    /// both when it shared its window and when it was alone there; Move into a floating window keeps that place too, or gives one
    /// to a docked panel.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1", "d2", "d3" in one group, "d3" selected.
    ///
    /// Steps:
    /// - Float "d2"; float "d3"; move "d3" into the tabs of "d2" (one window of both); float "d3" again (it shared the window); float
    ///   "d2" again (it was alone in it). Apart from these, move the docked "d1" into the tabs of "d2" in the shared window.
    ///
    /// Expected:
    /// - d2 keeps the return place it got when it first floated, and d3 the tabs of d1, after each Float (never a place in a
    ///   window), also after d3 moved into d2's window; the shared window splits into two, and the window d2 leaves empty is
    ///   dropped, so two windows stay. d1, moved from the documents' area into the window, goes back to the documents' area.
    /// </remarks>
    [Fact]
    public void Float_OfAFloatingPanel_KeepsItsReturnPlace()
    {
        DockLayout layout = Empty.Open("d1").Open("d2").Open("d3");

        DockLayout first = layout.Float("d2");
        DockTarget home = Assert.Single(first.Returns).Place;
        DockLayout shared = first.Float("d3").Move("d3", DockTarget.Tabs("d2"));
        DockLayout apart = shared.Float("d3");
        DockLayout again = apart.Float("d2");

        DockLayout joined = shared.Move("d1", DockTarget.Tabs("d2"));

        Assert.Equal(["d2", "d3"], Group(Assert.Single(shared.Floating).Content).Panels);
        Assert.Equal(DockTarget.Tabs("d1"), shared.Returns.Single(r => r.Id == "d3").Place);
        Assert.Equal(DockTarget.Documents, joined.Returns.Single(r => r.Id == "d1").Place);
        Assert.Equal(2, apart.Floating.Count);
        Assert.Equal(DockTarget.Tabs("d1"), apart.Returns.Single(r => r.Id == "d3").Place);
        Assert.Equal(home, apart.Returns.Single(r => r.Id == "d2").Place);
        Assert.Equal(2, again.Floating.Count);
        Assert.Equal(home, again.Returns.Single(r => r.Id == "d2").Place);
        Assert.Equal(DockTarget.Tabs("d1"), again.Returns.Single(r => r.Id == "d3").Place);
    }

    /// <summary>
    /// AutoHide folds a tool to its edge and back into the edge's group; a tool outside an edge folds to its default edge; folding a
    /// folded tool leaves the layout as it is, and opening, showing, or selecting it leaves it folded.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tools "t1" and "t2" at the left edge, "t3" in the documents' area.
    ///
    /// Steps:
    /// - Fold "t1"; fold it again; open, show, and select it; unfold it; fold "t3".
    ///
    /// Expected:
    /// - Folded: the left group t2 and the left edge's folded tools t1; the same layout object for the second fold, and still
    ///   folded, with nothing hidden, after the other calls; unfolded: t2, t1 at the left; t3 folded to the left edge, its default.
    /// </remarks>
    [Fact]
    public void AutoHide_FoldsAndUnfolds()
    {
        DockLayout layout = Empty.Open("t1", DockTarget.Edge(DockSide.Left)).Open("t2", DockTarget.Edge(DockSide.Left)).Open("t3");

        DockLayout folded = layout.AutoHide("t1", true);
        DockLayout open = folded.AutoHide("t1", false);
        DockLayout third = layout.AutoHide("t3", true);

        Assert.Equal(["t2"], Group(folded.Left.Content!).Panels);
        Assert.Equal(["t1"], folded.Left.AutoHidden);
        Assert.Same(folded, folded.AutoHide("t1", true));
        Assert.All([folded.Open("t1"), folded.Show("t1"), folded.Select("t1")], static l =>
        {
            Assert.Equal(["t1"], l.Left.AutoHidden);
            Assert.Equal(["t2"], Group(l.Left.Content!).Panels);
            Assert.Empty(l.Hidden);
        });
        Assert.Equal(["t2", "t1"], Group(open.Left.Content!).Panels);
        Assert.Empty(open.Left.AutoHidden);
        Assert.Equal(["t3"], third.Left.AutoHidden);
        Assert.Empty(Group(third.Documents).Panels);
    }

    /// <summary>
    /// The methods throw ArgumentException for a panel the app does not define, an empty ID, a document whose places include an
    /// edge, a place outside the panel's places, a place by its own tab, a panel not placed, and a place by a panel not placed;
    /// they do not look at the user's limits.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Document "d1" and tool "b1" (bottom or documents) open in the documents' area; "n1" opened (it may not float).
    ///
    /// Steps:
    /// - Call the methods with each wrong argument.
    ///
    /// Expected:
    /// - Each throws ArgumentException; DockTarget.Tabs("") throws too.
    /// </remarks>
    [Fact]
    public void Methods_RefuseWhatTheyCannotDo()
    {
        DockLayout layout = Empty.Open("d1").Open("b1").Open("n1");

        Assert.Throws<ArgumentException>(() => layout.Open("x1"));
        Assert.Throws<ArgumentException>(() => layout.Open(string.Empty));
        Assert.Throws<ArgumentException>(() => layout.Open("e1"));
        Assert.Throws<ArgumentException>(() => layout.Open("d2", DockTarget.Edge(DockSide.Left)));
        Assert.Throws<ArgumentException>(() => layout.Move("b1", DockTarget.Edge(DockSide.Top)));
        Assert.Throws<ArgumentException>(() => layout.Move("d1", DockTarget.Tabs("d1")));
        Assert.Throws<ArgumentException>(() => layout.Move("d1", DockTarget.Tabs("d9")));
        Assert.Throws<ArgumentException>(() => layout.Close("d9"));
        Assert.Throws<ArgumentException>(() => layout.Select("d9"));
        Assert.Throws<ArgumentException>(() => layout.Float("n1"));
        Assert.Throws<ArgumentException>(() => layout.AutoHide("d1", true));
        Assert.Throws<ArgumentException>(() => DockTarget.Tabs(string.Empty));
    }

    /// <summary>
    /// A layout written and read back is the same layout, for 1,000 layouts made by random calls: its JSON is the same text, and
    /// the recent orders, the closed tools, the folded tools, the windows, and the documents' group used last stay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Seed 2073; panels d1 to d6, t1 to t4, b1, w1.
    ///
    /// Steps:
    /// - For each layout, make 30 random calls of the seven methods with random places, skipping those that throw; write with version
    ///   3, read with version 3, and write again.
    ///
    /// Expected:
    /// - The two texts are equal, and a document opened after reading goes where it goes in the layout before writing.
    /// </remarks>
    [Fact]
    public void Json_RoundTrip_KeepsTheLayout()
    {
        var random = new Random(2073);
        string[] ids = ["d1", "d2", "d3", "d4", "d5", "d6", "t1", "t2", "t3", "t4", "b1", "w1"];
        for (int n = 0; n < 1000; n++)
        {
            DockLayout layout = RandomLayout(random, ids);

            string json = layout.ToJson(3);
            DockLayout? read = DockLayout.FromJson(json, 3, Panel);

            Assert.NotNull(read);
            Assert.Equal(json, read.ToJson(3));
            Assert.Equal(layout.Open("d9").ToJson(3), read.Open("d9").ToJson(3));
        }
    }

    /// <summary>
    /// FromJson gives null for another version of the app or of the form, for text that is not JSON, and for JSON that is not a
    /// layout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A layout with a document, a split, a tool, and a window, written with version 3.
    ///
    /// Steps:
    /// - Read it with version 4; read it with the form's version changed to 2; read broken and wrongly shaped texts.
    ///
    /// Expected:
    /// - Null each time.
    /// </remarks>
    [Fact]
    public void Json_OfAnotherVersionOrForm_IsNotRead()
    {
        string json = Empty
            .Open("d1")
            .Open("d2")
            .Move("d2", DockTarget.Split("d1", DockSide.Right))
            .Open("t1", DockTarget.Edge(DockSide.Left))
            .Open("d3")
            .Float("d3")
            .ToJson(3);

        Assert.NotNull(DockLayout.FromJson(json, 3, Panel));
        Assert.Null(DockLayout.FromJson(json, 4, Panel));
        Assert.Null(DockLayout.FromJson(json.Replace("\"format\":1", "\"format\":2", StringComparison.Ordinal), 3, Panel));
        Assert.Null(DockLayout.FromJson(json[..^5], 3, Panel));
        Assert.Null(DockLayout.FromJson("null", 3, Panel));
        Assert.Null(DockLayout.FromJson("[]", 3, Panel));
        Assert.Null(DockLayout.FromJson("{\"format\":1,\"version\":3}", 3, Panel));
        Assert.Null(DockLayout.FromJson(json.Replace("\"sizes\":[0.5,0.5]", "\"sizes\":[0.5]", StringComparison.Ordinal), 3, Panel));
        Assert.Null(DockLayout.FromJson(json.Replace("\"panels\":[\"t1\"]", "\"panels\":[\"d2\"]", StringComparison.Ordinal), 3, Panel));
    }

    /// <summary>
    /// FromJson drops the panels whose definition is gone, removes the groups and splits left empty or of one child, and keeps the
    /// others' order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A layout of documents d1, d2 (d2 right of d1), d3 in d2's group, tool t1 at the left, tool t2 closed, written.
    ///
    /// Steps:
    /// - Read it with a function that has no definition for d2, d3, t1, and t2, and with one that has none for d2, t1, and t2.
    ///
    /// Expected:
    /// - Without d2, d3, t1, and t2: the documents' tree is the group of d1 (the split folded), the left edge has no content, and
    ///   no tool is closed; without d2, t1, and t2: the split stays, its right group [d3].
    /// </remarks>
    [Fact]
    public void Json_DropsPanelsWithoutDefinition_AndTidiesTheTree()
    {
        string json = Empty
            .Open("d1")
            .Open("d2")
            .Move("d2", DockTarget.Split("d1", DockSide.Right))
            .Open("d3")
            .Open("t1", DockTarget.Edge(DockSide.Left))
            .Open("t2", DockTarget.Edge(DockSide.Top))
            .Close("t2")
            .ToJson(1);

        DockLayout? read = DockLayout.FromJson(json, 1, id => id is "d2" or "t1" or "t2" or "d3" ? null : Panel(id));
        DockLayout? kept = DockLayout.FromJson(json, 1, id => id is "d2" or "t1" or "t2" ? null : Panel(id));

        Assert.NotNull(read);
        Assert.Equal(["d1"], Group(read.Documents).Panels);
        Assert.Null(read.Left.Content);
        Assert.Empty(read.Hidden);
        Assert.NotNull(kept);
        DockSplit split = Assert.IsType<DockSplit>(kept.Documents);
        Assert.Equal(["d3"], Group(split.Children[1]).Panels);
    }

    private static DockLayout RandomLayout(Random random, string[] ids)
    {
        DockLayout layout = DockLayout.Create(Panel);
        for (int i = 0; i < 30; i++)
        {
            string id = ids[random.Next(ids.Length)];
            DockTarget target = RandomTarget(random, ids);
            try
            {
                layout = random.Next(8) switch
                {
                    0 or 1 => layout.Open(id, target),
                    2 => layout.Close(id),
                    3 => layout.Show(id),
                    4 => layout.Move(id, target),
                    5 => layout.Float(id, random.Next(2) == 0 ? null : new Rect(random.Next(100), random.Next(100), 300, 200)),
                    6 => layout.AutoHide(id, random.Next(2) == 0),
                    _ => layout.Select(id),
                };
            }
            catch (ArgumentException)
            {
                // A call the layout refuses leaves it as it was.
            }
        }

        return layout;
    }

    private static DockTarget RandomTarget(Random random, string[] ids) =>
        random.Next(4) switch
        {
            0 => DockTarget.Documents,
            1 => DockTarget.Tabs(ids[random.Next(ids.Length)]),
            2 => DockTarget.Split(ids[random.Next(ids.Length)], (DockSide)random.Next(4)),
            _ => DockTarget.Edge((DockSide)random.Next(4)),
        };
}
