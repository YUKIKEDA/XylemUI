using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using Scene = XylemUI.Primitives.Tests.DockScene;

namespace XylemUI.Desktop.Tests;

// The menu of the dock's tabs and folded tools, and what the dock has read (the second PR of row DK3; design §13.1, "ドッキング",
// "右クリックのメニュー" and "読み上げ"). They are here and not with the dock's other tests, as the items of the menu hold text, which Linux and
// macOS cannot lay out.
public sealed class DockMenuTests
{
    /// <summary>
    /// The right button on a tab opens the menu of that panel without selecting it: a document's has the closes of the others, a tool's
    /// the item that folds it; what a restriction forbids is there, disabled.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1", "d2" (selected), and the locked "n1" in the documents' group; "t1" and the locked "l1" at the left.
    ///
    /// Steps:
    /// - Open the menu of "d1", of "n1", of "t1", and of "l1", each closed with Escape.
    ///
    /// Expected:
    /// - The items of each; "d2" is selected all the time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Menu_HasTheItemsOfItsPanel()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1").Open("d2").Open("n1").Open("t1", DockTarget.Edge(DockSide.Left)).Open("l1", DockTarget.Tabs("t1")).Select("d2")
        );
        var menus = new Dictionary<string, string[]>();

        foreach (string id in (string[])["d1", "n1", "t1", "l1"])
        {
            menus[id] = scene.OpenMenu(scene.Tabs[id]);
            _ = scene.Press(Key.Escape);
            Assert.Equal("d2", scene.GroupOf("d1").Selected);
        }

        Assert.Equal(["Close", "Close Others", "Close to the Right", "Move to", "Maximize"], menus["d1"]);
        Assert.Equal(["-Close", "Close Others", "-Close to the Right", "-Move to", "Maximize"], menus["n1"]);
        Assert.Equal(["Close", "Auto Hide", "Move to", "Maximize"], menus["t1"]);
        Assert.Equal(["-Close", "-Auto Hide", "-Move to", "Maximize"], menus["l1"]);
    }

    /// <summary>
    /// The menu opens with the application key and Shift+F10 on a tab and on a folded name, and not from a panel's content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1", and "t1" folded to the left.
    ///
    /// Steps:
    /// - Shift+F10 in "d1"'s content; the same on its tab; the application key on "t1"'s name.
    ///
    /// Expected:
    /// - No menu; "d1"'s menu; "t1"'s menu, with "Auto Hide" checked and "Maximize" disabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuKeys_OpenTheMenuOfATabAndOfAFoldedName()
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("t1", DockTarget.Edge(DockSide.Left)).AutoHide("t1", true));
        scene.FocusIn("d1");

        _ = scene.Press(Key.F10, KeyModifiers.Shift);
        string[] inContent = scene.Items();
        Assert.True(scene.App.Focus(scene.Tabs["d1"]));
        _ = scene.Press(Key.F10, KeyModifiers.Shift);
        string[] onTab = scene.Items();
        _ = scene.Press(Key.Escape);
        Assert.True(scene.App.Focus(new Element(scene.App.Tree, scene.App.Tree.Nodes.GetRef(scene.Folded["t1"].Node).Parent)));
        _ = scene.Press(Key.Apps);
        string[] onName = scene.Items();

        Assert.Empty(inContent);
        Assert.Equal(["Close", "-Close Others", "-Close to the Right", "Move to", "Maximize"], onTab);
        Assert.Equal(["Close", "+Auto Hide", "Move to", "-Maximize"], onName);
    }

    /// <summary>
    /// "Move to" has the four sides and the four edges: a side is enabled where the panel has a neighbour or can split its group, and an
    /// edge where the panel may go and is not yet; the item moves the panel.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1" and "t1" in the documents' group, "t2" at the left, "t3" folded to the left.
    ///
    /// Steps:
    /// - Open "Move to" of "d1", of "t2", and of "t3"; of "t1", and choose "Right Edge"; of "t2", and choose "Right Group".
    ///
    /// Expected:
    /// - A document has no edge; "t2", alone in its group, has a neighbour at the right only, and every edge but the left; "t3" has no
    ///   side and every edge but the left; "t1" is at the right edge; "t2" is beside "d1".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MoveMenu_HasTheSidesAndTheEdges()
    {
        await using Scene scene = await Scene.StartAsync(l =>
            l.Open("d1")
                .Open("t1", DockTarget.Documents)
                .Open("t2", DockTarget.Edge(DockSide.Left))
                .Open("t3", DockTarget.Edge(DockSide.Left))
                .AutoHide("t3", true)
        );

        string[] Open(Element target)
        {
            int rows = scene.OpenMenu(target).Length;
            scene.Choose("Move to");
            return scene.Items()[rows..];
        }

        string[] document = Open(scene.Tabs["d1"]);
        _ = scene.Press(Key.Escape);
        _ = scene.Press(Key.Escape);
        string[] tool = Open(scene.Tabs["t2"]);
        _ = scene.Press(Key.Escape);
        _ = scene.Press(Key.Escape);
        string[] folded = Open(scene.Folded["t3"]);
        _ = scene.Press(Key.Escape);
        _ = scene.Press(Key.Escape);
        _ = Open(scene.Tabs["t1"]);
        scene.Choose("Right Edge");
        string atTheEdge = scene.Shape();
        _ = Open(scene.Tabs["t2"]);
        scene.Choose("Right Group");

        Assert.Equal(["Left Group", "Right Group", "Group Above", "Group Below", "-Left Edge", "-Top Edge", "-Right Edge", "-Bottom Edge"], document);
        Assert.Equal(["-Left Group", "Right Group", "-Group Above", "-Group Below", "-Left Edge", "Top Edge", "Right Edge", "Bottom Edge"], tool);
        Assert.Equal(["-Left Group", "-Right Group", "-Group Above", "-Group Below", "-Left Edge", "Top Edge", "Right Edge", "Bottom Edge"], folded);
        Assert.Equal("d1 left:t2 left!t3 right:t1", atTheEdge);
        Assert.Equal("d1,t2 left!t3 right:t1", scene.Shape());
    }

    /// <summary>
    /// "Close Others" and "Close to the Right" ask to close the documents of the tab's group that can be closed, one by one; the tools
    /// and the locked documents stay, and so do the other groups.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1", "d2", "n1", "t1", and "d3" in one group, "d4" in another; an app that keeps the IDs it is asked to close.
    ///
    /// Steps:
    /// - "Close to the Right" of "d1"; "Close Others" of "d2".
    ///
    /// Expected:
    /// - Asked for "d2" and "d3"; asked for "d1" and "d3".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CloseOthers_AskForTheDocumentsOfTheGroup()
    {
        var asked = new List<string>();
        await using Scene scene = await Scene.StartAsync(
            l => l.Open("d1").Open("d2").Open("n1").Open("t1", DockTarget.Documents).Open("d3").Open("d4", DockTarget.Split("d1", DockSide.Right)),
            new DockOptions { CloseRequested = asked.Add }
        );

        _ = scene.OpenMenu(scene.Tabs["d1"]);
        scene.Choose("Close to the Right");
        string right = string.Join(',', asked);
        asked.Clear();
        _ = scene.OpenMenu(scene.Tabs["d2"]);
        scene.Choose("Close Others");

        Assert.Equal(("d2,d3", "d1,d3"), (right, string.Join(',', asked)));
    }

    /// <summary>
    /// "Maximize" zooms the tab's group and is "Restore" while it is zoomed; "Auto Hide" folds the tool, and, checked on its name, puts
    /// it back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1", and "t1" at the left.
    ///
    /// Steps:
    /// - "Maximize" of "d1"; open its menu again and choose "Restore". "Auto Hide" of "t1", then again from its name.
    ///
    /// Expected:
    /// - The zoom is on "d1", then off, and the item is "Restore" between; "t1" is folded, then back at the left.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MaximizeAndAutoHide_GoBothWays()
    {
        var zoomed = Signal.Create<string?>(null);
        await using Scene scene = await Scene.StartAsync(
            l => l.Open("d1").Open("t1", DockTarget.Edge(DockSide.Left)),
            new DockOptions { Zoomed = zoomed }
        );

        _ = scene.OpenMenu(scene.Tabs["d1"]);
        scene.Choose("Maximize");
        string? on = zoomed.Peek();
        string last = scene.OpenMenu(scene.Tabs["d1"])[^1];
        scene.Choose("Restore");
        string? off = zoomed.Peek();
        _ = scene.OpenMenu(scene.Tabs["t1"]);
        scene.Choose("Auto Hide");
        string folded = scene.Shape();
        _ = scene.OpenMenu(scene.Folded["t1"]);
        scene.Choose("Auto Hide");

        Assert.Equal(("d1", "Restore", null), (on, last, off));
        Assert.Equal(("d1 left!t1", "d1 left:t1"), (folded, scene.Shape()));
    }

    /// <summary>
    /// What the user moves, folds, and closes is read, with the place: the side for the keys and the menu, the area for a drop. A new
    /// order in a strip, the zoom, and what the app changes are not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1" and "d2" in one group, "t1" at the left.
    ///
    /// Steps:
    /// - Control+Alt+Right in "d2"; drop "t1" at the bottom edge; fold "t1"; put it back; drop it on the middle of "d1"; close "t1" with
    ///   Control+W. Then change the order of a strip, zoom, and let the app open, move, and close a panel.
    ///
    /// Expected:
    /// - One text for each of the first six; nothing for the rest.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task UserActs_AreRead()
    {
        await using Scene scene = await Scene.StartAsync(l => l.Open("d1").Open("d2").Open("t1", DockTarget.Edge(DockSide.Left)));
        scene.FocusIn("d2");
        var said = new List<string>();

        _ = scene.Press(Key.Right, KeyModifiers.Control | KeyModifiers.Alt);
        said.AddRange(scene.Said());
        scene.DragTab("t1", 550, 590);
        scene.Drop();
        said.AddRange(scene.Said());
        scene.FocusIn("t1");
        scene.Do(new DockActions.ToggleAutoHide());
        said.AddRange(scene.Said());
        _ = scene.OpenMenu(scene.Folded["t1"]);
        scene.Choose("Auto Hide");
        said.AddRange(scene.Said());
        scene.DragTab("t1", 200, 200);
        scene.Drop();
        said.AddRange(scene.Said());
        _ = scene.Press(Key.W, KeyModifiers.Control);
        said.AddRange(scene.Said());
        scene.Change(l => l.Open("d3", DockTarget.Tabs("d1")));
        scene.FocusIn("d3");
        _ = scene.Press(Key.PageUp, KeyModifiers.Control | KeyModifiers.Shift);
        scene.Do(new DockActions.ToggleZoom());
        scene.Do(new DockActions.ToggleZoom());
        scene.Change(l => l.Move("d3", DockTarget.Tabs("d2")));
        scene.Change(l => l.Close("d3"));

        Assert.Equal(
            [
                "Moved d2 to the Right Group",
                "Moved t1 to the Bottom Edge",
                "Auto-hid t1",
                "Moved t1 to the Bottom Edge",
                "Moved t1 to the Documents",
                "Closed t1",
            ],
            said
        );
        Assert.Empty(scene.Said());
    }

    /// <summary>
    /// A close the app answers later is read once the panel is gone; of many closed at once the first and the last are read.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "d1" to "d5" in one group; an app that keeps the IDs it is asked to close.
    ///
    /// Steps:
    /// - Control+W in "d5"; then the app closes it. "Close Others" of "d1"; then the app closes the three.
    ///
    /// Expected:
    /// - Nothing after the key, "Closed d5" after the app's close; "Closed d2" and "Closed d4".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Closes_AreReadWhenThePanelsAreGone_TheFirstAndTheLast()
    {
        var asked = new List<string>();
        await using Scene scene = await Scene.StartAsync(
            l => l.Open("d1").Open("d2").Open("d3").Open("d4").Open("d5"),
            new DockOptions { CloseRequested = asked.Add }
        );
        scene.FocusIn("d5");

        _ = scene.Press(Key.W, KeyModifiers.Control);
        string[] waiting = scene.Said();
        scene.Change(l => l.Close("d5"));
        string[] one = scene.Said();
        asked.Clear();
        _ = scene.OpenMenu(scene.Tabs["d1"]);
        scene.Choose("Close Others");
        scene.Change(l => asked.Aggregate(l, static (layout, id) => layout.Close(id)));

        Assert.Empty(waiting);
        Assert.Equal(["Closed d5"], one);
        Assert.Equal(["Closed d2", "Closed d4"], scene.Said());
    }
}
