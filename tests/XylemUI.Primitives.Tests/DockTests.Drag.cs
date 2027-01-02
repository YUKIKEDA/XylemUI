using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using Scene = XylemUI.Primitives.Tests.DockScene;

namespace XylemUI.Primitives.Tests;

// The drag of a tab in the dock (the second PR of row DK3; design §13.1, "ドッキング", "ドラッグ"): the faces, the empty edges, the
// strips, what restricts a panel, and the focus after the drop.
public sealed partial class DockTests
{
    /// <summary>
    /// A tab dragged over another group shows the half of it that a drop splits off, from the outer quarter of each side, or the whole
    /// group from its middle; the drop does what the face showed, and the panel's content, which stays the same, takes the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Documents "d1" and "d3" in the left half, "d2" in the right half, the focus in "d1".
    ///
    /// Steps:
    /// - Drag "d3"'s tab to the point of the right half, and release it.
    ///
    /// Expected:
    /// - The face of the point; no face after the release; the layout of the point; "d3" was made once, its box is the one from before,
    ///   and it has the focus.
    /// </remarks>
    /// <param name="x">The point's x.</param>
    /// <param name="y">The point's y.</param>
    /// <param name="left">The face's left.</param>
    /// <param name="top">The face's top.</param>
    /// <param name="width">The face's width.</param>
    /// <param name="height">The face's height.</param>
    /// <param name="shape">The layout after the drop.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(499, 300, 400, 0, 200, 600, "(d1|d3|d2)")]
    [InlineData(701, 300, 600, 0, 200, 600, "(d1|d2|d3)")]
    [InlineData(600, 149, 400, 0, 400, 300, "(d1|(d3/d2))")]
    [InlineData(600, 451, 400, 300, 400, 300, "(d1|(d2/d3))")]
    [InlineData(600, 300, 400, 0, 400, 600, "(d1|d2,d3)")]
    public async Task DragOverAGroup_ShowsTheFace_AndDropsThere(int x, int y, float left, float top, float width, float height, string shape)
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1").Open("d2", DockTarget.Split("d1", DockSide.Right)).Open("d3", DockTarget.Tabs("d1"))
        );
        Element content = scene.X["d3"];
        scene.FocusIn("d1");

        scene.DragTab("d3", x, y);
        Rect? face = scene.Face();
        scene.Drop();

        Assert.Equal(new Rect(left, top, width, height), face);
        Assert.Null(scene.Face());
        Assert.Equal(shape, scene.Shape());
        Assert.Equal((1, content, "d3.x"), (scene.Made["d3"], scene.X["d3"], scene.Focused()));
    }

    /// <summary>
    /// In a corner, where the bands of two sides meet, the nearer side counts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1" and "d3" in the left half, "d2" in the right half.
    ///
    /// Steps:
    /// - Drag "d3"'s tab to (410, 570), 10 from the left side and 30 from the bottom; then to (430, 595).
    ///
    /// Expected:
    /// - The left half of the group, then its bottom half.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DragOverACorner_TakesTheNearerSide()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1").Open("d2", DockTarget.Split("d1", DockSide.Right)).Open("d3", DockTarget.Tabs("d1"))
        );

        scene.DragTab("d3", 410, 570);
        Rect? left = scene.Face();
        scene.Hover(430, 595);
        Rect? bottom = scene.Face();

        Assert.Equal((new Rect(400, 0, 200, 600), new Rect(400, 300, 400, 300)), (left, bottom));
    }

    /// <summary>
    /// The middle of the panel's own group takes nothing, and so does the whole group while the panel is alone in it; its sides split it
    /// while it holds another panel.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1" and "d3" in the left half, "d2" alone in the right half.
    ///
    /// Steps:
    /// - Drag "d3"'s tab to the middle of its group and release it; drag it to the group's bottom. Cancel with Escape. Drag "d2"'s tab
    ///   to the right side of its group.
    ///
    /// Expected:
    /// - In the middle no face, the cursor that says no, and the same layout after the release; at the bottom the face; after Escape no
    ///   face and the same layout; for "d2" no face and the cursor that says no.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DragOverItsOwnGroup_OnlySplitsIt()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1").Open("d2", DockTarget.Split("d1", DockSide.Right)).Open("d3", DockTarget.Tabs("d1"))
        );
        DockLayout before = scene.Now;

        scene.DragTab("d3", 200, 300);
        (Rect?, CursorKind) middle = (scene.Face(), scene.App.Cursor);
        scene.Drop();
        DockLayout dropped = scene.Now;
        scene.DragTab("d3", 200, 590);
        Rect? bottom = scene.Face();
        _ = scene.Press(Key.Escape);
        Rect? cancelled = scene.Face();
        scene.Drop();
        scene.DragTab("d2", 780, 300);

        Assert.Equal((null, CursorKind.NotAllowed), middle);
        Assert.Equal(new Rect(0, 300, 400, 300), bottom);
        Assert.Null(cancelled);
        Assert.Equal((null, CursorKind.NotAllowed), (scene.Face(), scene.App.Cursor));
        Assert.Equal("(d1,d3|d2)", scene.Shape());
        Assert.Same(before.Documents, dropped.Documents);
    }

    /// <summary>
    /// Within 40 of an empty edge the tool goes to the edge, over the group there, with the size the edge will have; past 40 the group
    /// counts. The band of the top edge begins below the tabs, which take the drag themselves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1" and the tool "t1" in the documents' group, which fills the dock, all edges empty; the tabs are 20 high.
    ///
    /// Steps:
    /// - Drag "t1"'s tab to the point, and release it.
    ///
    /// Expected:
    /// - The face and the layout of the point.
    /// </remarks>
    /// <param name="x">The point's x.</param>
    /// <param name="y">The point's y.</param>
    /// <param name="left">The face's left.</param>
    /// <param name="top">The face's top.</param>
    /// <param name="width">The face's width; 0 for no face.</param>
    /// <param name="height">The face's height.</param>
    /// <param name="shape">The layout after the drop.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(39, 300, 0, 0, 300, 600, "d1 left:t1")]
    [InlineData(41, 300, 0, 0, 400, 600, "(t1|d1)")]
    [InlineData(761, 300, 500, 0, 300, 600, "d1 right:t1")]
    [InlineData(400, 561, 0, 400, 800, 200, "d1 bottom:t1")]
    [InlineData(400, 59, 0, 0, 800, 200, "d1 top:t1")]
    [InlineData(400, 61, 0, 0, 800, 300, "(t1/d1)")]
    [InlineData(400, 10, 0, 0, 0, 0, "d1,t1")]
    public async Task DragNearAnEmptyEdge_GoesToTheEdge(int x, int y, float left, float top, float width, float height, string shape)
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("t1", DockTarget.Documents));

        scene.DragTab("t1", x, y);
        Rect? face = scene.Face();
        scene.Drop();

        Assert.Equal(width == 0 ? null : new Rect(left, top, width, height), face);
        Assert.Equal(shape, scene.Shape());
    }

    /// <summary>
    /// An edge that holds a group has no band of its own, the band of an edge with folded tools begins at their names, and the top and
    /// the bottom band lie between the left and the right edge.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1" and "t1" in the documents' group, "t2" at the bottom, "t3" folded to the left, whose names are 30 wide, and "t4" at the
    ///   right.
    ///
    /// Steps:
    /// - Drag "t1"'s tab to the bottom side of "t2"'s group; to 69 from the left; to 45 below the top in "t4"'s group.
    ///
    /// Expected:
    /// - The bottom half of "t2"'s group; the left edge beside the names; the top half of "t4"'s group.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EdgeBands_AreOfTheEmptyEdges_WhereTheEdgeWillBe()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1")
                .Open("t1", DockTarget.Documents)
                .Open("t2", DockTarget.Edge(DockSide.Bottom))
                .Open("t3", DockTarget.Edge(DockSide.Left))
                .AutoHide("t3", true)
                .Open("t4", DockTarget.Edge(DockSide.Right))
        );
        Rect below = scene.GroupBox("t2");
        Rect beside = scene.GroupBox("t4");

        scene.DragTab("t1", 200, 595);
        Rect? bottom = scene.Face();
        scene.Hover(69, 200);
        Rect? left = scene.Face();
        scene.Hover(650, 45);
        Rect? top = scene.Face();

        Assert.Equal(below with { Y = 500, Height = 100 }, bottom);
        Assert.Equal((30f, 0f, 600f), (left!.Value.X, left.Value.Y, left.Value.Height));
        Assert.Equal(beside with { Height = 300 }, top);
    }

    /// <summary>
    /// A tab dropped on the strip of another group takes the place of the tab it is dropped on, or the last one; one dropped on its own
    /// strip changes its place there and leaves the focus where it is. No face shows over a strip.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1", "d3", and "d5" in the left half, "d2" and "d4" in the right half.
    ///
    /// Steps:
    /// - Drag "d3"'s tab onto "d4"'s; drag "d5"'s tab to the right strip past its tabs; put the focus in "d2" and drag "d2"'s tab onto
    ///   "d4"'s, reading the focus before the release and after it.
    ///
    /// Expected:
    /// - "d2,d3,d4" on the right, "d3" with the focus; "d2,d3,d4,d5"; "d3,d4,d2,d5" with the same focus; never a face.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DropOnAStrip_TakesThePlaceOfTheTab()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1")
                .Open("d2", DockTarget.Split("d1", DockSide.Right))
                .Open("d3", DockTarget.Tabs("d1"))
                .Open("d5", DockTarget.Tabs("d3"))
                .Open("d4", DockTarget.Tabs("d2"))
        );
        var faces = new List<Rect?>();

        scene.DragTab("d3", 460, 10);
        faces.Add(scene.Face());
        scene.Drop();
        (string, string) onATab = (scene.Shape(), scene.Focused());
        scene.DragTab("d5", 700, 10);
        faces.Add(scene.Face());
        scene.Drop();
        string offTheTabs = scene.Shape();
        scene.FocusIn("d2");
        scene.DragTab("d2", 500, 10);
        faces.Add(scene.Face());
        string before = scene.Focused();
        scene.Drop();

        Assert.Equal(("(d1,d5|d2,d3,d4)", "d3.x"), onATab);
        Assert.Equal("(d1|d2,d3,d4,d5)", offTheTabs);
        Assert.Equal(("(d1|d3,d4,d2,d5)", before), (scene.Shape(), scene.Focused()));
        Assert.All(faces, face => Assert.Null(face));
    }

    /// <summary>
    /// What a panel may not do shows no face: a document over a tool's group, a tool over an edge its places leave out, where the group
    /// under it counts, and a panel that cannot be moved, whose tab starts no drag.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1", "b1" (bottom and documents only), and "n1" (locked) in the documents' group, "t1" at the right.
    ///
    /// Steps:
    /// - Drag "d1"'s tab over "t1"'s group and over its strip; "b1"'s tab to 10 from the left; "n1"'s tab to the group's bottom side.
    ///
    /// Expected:
    /// - No face and the cursor that says no, twice; the left half of the documents' group; no face and the same layout.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DragOfARestrictedPanel_ShowsNoFaceWhereItMayNotBe()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1").Open("b1", DockTarget.Documents).Open("n1").Open("t1", DockTarget.Edge(DockSide.Right))
        );
        string before = scene.Shape();

        scene.DragTab("d1", 650, 300);
        (Rect?, CursorKind) overTheTool = (scene.Face(), scene.App.Cursor);
        scene.Hover(700, 10);
        (Rect?, CursorKind) overItsStrip = (scene.Face(), scene.App.Cursor);
        scene.Drop();
        scene.DragTab("b1", 10, 300);
        Rect? side = scene.Face();
        _ = scene.Press(Key.Escape);
        scene.Drop();
        scene.DragTab("n1", 200, 590);
        Rect? locked = scene.Face();
        scene.Drop();

        Assert.Equal((null, CursorKind.NotAllowed), overTheTool);
        Assert.Equal((null, CursorKind.NotAllowed), overItsStrip);
        Assert.Equal(new Rect(0, 0, 250, 600), side);
        Assert.Null(locked);
        Assert.Equal(before, scene.Shape());
    }

    /// <summary>
    /// With no document, the documents' area takes a tool whole.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "t1" and "t2" at the left, no document.
    ///
    /// Steps:
    /// - Drag "t1"'s tab to the middle of the documents' area, and release it.
    ///
    /// Expected:
    /// - The face is the area, 500 × 600 at (300, 0); "t1" is there.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DragOverTheEmptyDocuments_TakesThemWhole()
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("t1", DockTarget.Edge(DockSide.Left)).Open("t2", DockTarget.Tabs("t1")));

        scene.DragTab("t1", 550, 300);
        Rect? face = scene.Face();
        scene.Drop();

        Assert.Equal(new Rect(300, 0, 500, 600), face);
        Assert.Equal("t1 left:t2", scene.Shape());
    }

    /// <summary>
    /// A double press on the empty part of a strip zooms its group, and ends the zoom; one on a tab does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1" in the left half, "d2" in the right half.
    ///
    /// Steps:
    /// - Press twice on "d2"'s tab; on the strip past it; on the strip again.
    ///
    /// Expected:
    /// - No zoom; "d2"; no zoom.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DoublePressOnTheStrip_Zooms()
    {
        var zoomed = Signal.Create<string?>(null);
        await using Scene scene = await Scene.StartAsync(
            l => l.Open("d1").Open("d2", DockTarget.Split("d1", DockSide.Right)),
            new DockOptions { Zoomed = zoomed }
        );
        var seen = new List<string?>();

        foreach (int x in (int[])[420, 700, 700])
        {
            scene.App.Pointer.Move(x, 10);
            for (int press = 1; press <= 2; press++)
            {
                scene.App.Pointer.Down(clickCount: press);
                scene.App.Pointer.Up();
            }

            _ = scene.App.PumpAndSettle();
            seen.Add(zoomed.Peek());
        }

        Assert.Equal([null, "d2", null], seen);
    }

    /// <summary>
    /// A folded tool's name starts no drag, slid out or not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1", and "t1" folded to the left.
    ///
    /// Steps:
    /// - Press on "t1"'s name, move to the middle of "d1"'s group, and release; do the same after a click has slid "t1" out.
    ///
    /// Expected:
    /// - No face while the button is down, and the same layout, both times.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DragOfAFoldedName_DoesNothing()
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("t1", DockTarget.Edge(DockSide.Left)).AutoHide("t1", true));
        string before = scene.Shape();

        for (int round = 0; round < 2; round++)
        {
            (int x, int y) = scene.App.CenterOf(scene.Folded["t1"]);
            scene.App.Pointer.Move(x, y);
            scene.App.Pointer.Down();
            scene.App.Pointer.Move(x + 10, y);
            _ = scene.App.PumpAndSettle();
            scene.Hover(600, 300);
            Assert.Null(scene.Face());
            scene.Drop();
            Assert.Equal(before, scene.Shape());
            scene.App.Pointer.Click(scene.Folded["t1"]);
            _ = scene.App.PumpAndSettle();
        }
    }

    /// <summary>
    /// While a group is zoomed, only that group takes a drop: the empty edges have no band.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1" and "t1" in the left half, "d2" in the right half; the group of "t1" zoomed.
    ///
    /// Steps:
    /// - Drag "t1"'s tab to 10 from the left side of the dock; to the middle.
    ///
    /// Expected:
    /// - The left half of the dock, as a split of the zoomed group; no face.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DragWhileZoomed_SeesOnlyTheZoomedGroup()
    {
        await using Scene scene = await Scene.StartAsync(
            l => l.Open("d1").Open("d2", DockTarget.Split("d1", DockSide.Right)).Open("t1", DockTarget.Tabs("d1")),
            new DockOptions { Zoomed = Signal.Create<string?>("t1") }
        );

        scene.DragTab("t1", 10, 300);
        Rect? side = scene.Face();
        scene.Hover(400, 300);

        Assert.Equal(new Rect(0, 0, 400, 600), side);
        Assert.Null(scene.Face());
    }

    /// <summary>
    /// A drag over the groups and the edges allocates nothing in the steady state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1" and "t1" in the left half, "d2" in the right half; "t1"'s tab dragged; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: move to a side or the middle of a group, or near an
    ///   edge, by the iteration's number, and settle.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DragOverTheDock_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1").Open("d2", DockTarget.Split("d1", DockSide.Right)).Open("t1", DockTarget.Tabs("d1"))
        );
        (int X, int Y)[] stops = [(600, 300), (500, 300), (10, 300), (200, 480), (200, 300), (400, 590), (600, 100), (790, 300)];
        scene.DragTab("t1", 600, 300);

        void Step(int i)
        {
            (int x, int y) = stops[i & 7];
            scene.App.Pointer.Move(x, y);
            _ = scene.App.PumpAndSettle();
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
    }
}
