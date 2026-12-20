using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;

namespace XylemUI.Primitives.Tests;

// The list box with groups (row B4, design §13.1, "Group headers"): the items "i0" to "i99" in ten groups "g0" to "g9" of ten, each
// under a header 20 high, so that the flat list's rows are 20 apart and a group's header is at 220 times its number.
public sealed partial class ListBoxTests
{
    /// <summary>
    /// The keys, Control+A, and a press pass over a group's header: a header takes no focus and cannot be selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list with groups, the row of i9 focused.
    ///
    /// Steps:
    /// - Down, Up, End, Home, PageDown; read after each. Ctrl+A; read the number selected. Press the header of g0; read the focused
    ///   row and the number selected. Focus the header.
    ///
    /// Expected:
    /// - i10 [i10] (past g1's header); i9 [i9]; i99 [i99]; i0 [i0]; i10 [i10] (the page ends on g1's header). 100 selected. i0 and
    ///   100 still. The header takes no focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Groups_KeysSelectAllAndPresses_PassTheHeaders()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, groups: true, focus: "i9");

        string[] seen = scene.Keys(
            (Key.Down, KeyModifiers.None),
            (Key.Up, KeyModifiers.None),
            (Key.End, KeyModifiers.None),
            (Key.Home, KeyModifiers.None),
            (Key.PageDown, KeyModifiers.None)
        );
        _ = scene.Keys((Key.Home, KeyModifiers.None));
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        int all = scene.Selection.Count;
        scene.App.Pointer.Click(scene.Header("g0"));
        _ = scene.App.PumpAndSettle();
        string afterPress = scene.FocusedText();
        int stillAll = scene.Selection.Count;
        bool focused = scene.App.Focus(scene.Header("g0"));

        Assert.Equal(["i10 [i10]", "i9 [i9]", "i99 [i99]", "i0 [i0]", "i10 [i10]"], seen);
        Assert.Equal(100, all);
        Assert.Equal("i0", afterPress);
        Assert.Equal(100, stillAll);
        Assert.False(focused);
    }

    /// <summary>
    /// A group's header stays at the start of the viewport while its rows scroll under it, until the next header pushes it out; with
    /// <see cref="ListBoxOptions{T, TKey}.StickyGroupHeaders"/> off, it scrolls away with its rows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list with groups whose box starts 20 down the window, with the default options, and another with the headers that do not
    ///   stay.
    ///
    /// Steps:
    /// - Scroll the first to 100; read the number of rows that stay and g0's header's box in the window. Scroll to 210, where g1's
    ///   header starts 10 into the viewport; read g0's header's box. Scroll the second to 100; read the same.
    ///
    /// Expected:
    /// - One row stays, g0's header at 20 (the viewport's start); at 210, g0's header at 10, pushed up by g1's. In the second, no row
    ///   stays, and g0's header at −80, where it is in the list.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Groups_HeaderStaysAtTheStart_UntilTheNextPushesItOut()
    {
        float stuckAt;
        float pushedAt;
        int stuck;
        await using (Scene scene = await Scene.StartAsync(SelectionMode.Single, groups: true, focusFirst: false))
        {
            ScrollTo(scene, 100);
            stuck = scene.List.StickyCount;
            stuckAt = scene.App.Frames.WindowBox(scene.Header("g0").Node).Y;
            ScrollTo(scene, 210);
            pushedAt = scene.App.Frames.WindowBox(scene.Header("g0").Node).Y;
        }

        await using Scene plain = await Scene.StartAsync(
            SelectionMode.Single,
            new ListBoxOptions<string, string> { StickyGroupHeaders = false },
            focusFirst: false,
            groups: true
        );
        ScrollTo(plain, 100);

        Assert.Equal(1, stuck);
        Assert.Equal(20, stuckAt);
        Assert.Equal(10, pushedAt);
        Assert.Equal(0, plain.List.StickyCount);
        Assert.Equal(-80, plain.App.Frames.WindowBox(plain.Header("g0").Node).Y);
    }

    /// <summary>
    /// Assistive technology reads each group as a group named by its header, with the group's items under it, an item's place within
    /// its group, and the group's count on the group's node (design §4.4.1, "The count on the container"); a group whose header the
    /// list does not lay out is a group with no name, which holds the count too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list with groups, whose headers are named by their groups; the accessibility tree is made.
    ///
    /// Steps:
    /// - Read g0's header's role, name, and count, the rows of i3 and i12, and the list's first node in the outline with its count of
    ///   rows. Select i3; read its row again. Scroll to 1,000 (the range starts at 750, after g3's header at 660); read the outline's
    ///   first two nodes.
    ///
    /// Expected:
    /// - A group "g0" of 10; i3 a list box item, 4th, with no count of its own; i12 the 3rd; the outline's first node the group g0 with
    ///   10 rows. Selected, i3 is still 4th. At 1,000, a group with no name written without its header's row, of 10, then the group g4
    ///   of 10.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Groups_Accessibility_GroupsNamedByTheirHeaders_PlacesCountedInTheGroup()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, groups: true, focusFirst: false);
        AccessibilityTree tree = scene.App.AccessibilityTree();

        // The group is the node that holds the header's look.
        AccessibilityNode header = tree.Find(scene.App.Tree.Nodes.GetRef(scene.Header("g0").Node).Parent)!;
        AccessibilityNodeInfo third = scene.App.AccessibilityOf(scene.Row("i3"));
        AccessibilityNodeInfo twelfth = scene.App.AccessibilityOf(scene.Row("i12"));
        AccessibilityNode first = tree.Find(scene.Box.Node)!.Outline[0];
        (string? Name, int Rows) top = (first.Name, first.OutlineCount);
        scene.Selection.Select("i3");
        _ = scene.App.PumpAndSettle();
        AccessibilityNodeInfo selected = scene.App.AccessibilityOf(scene.Row("i3"));
        ScrollTo(scene, 1_000);
        _ = scene.App.AccessibilityTree();
        AccessibilityNode list = tree.Find(scene.Box.Node)!;
        AccessibilityNode unmade = list.Outline[0];
        AccessibilityNode next = list.Outline[1];

        Assert.Equal((SemanticsRole.Group, "g0", 10), (header.Role, header.Name, header.SizeOfSet));
        Assert.Equal((SemanticsRole.ListBoxItem, 4, 0), (third.Role, third.PositionInSet, third.SizeOfSet));
        Assert.Equal((3, 0), (twelfth.PositionInSet, twelfth.SizeOfSet));
        Assert.Equal(("g0", 10), top);
        Assert.Equal((SemanticsStates.Selectable | SemanticsStates.Selected, 4, 0), (selected.States, selected.PositionInSet, selected.SizeOfSet));
        Assert.Equal((SemanticsRole.Group, null, true, 10), (unmade.Role, unmade.Name, unmade.ChildKey is not null, unmade.SizeOfSet));
        Assert.Equal((SemanticsRole.Group, "g4", 10), (next.Role, next.Name, next.SizeOfSet));
    }

    /// <summary>
    /// A change of the items that puts a group's items apart is reported once, and each run of the items is a group of its own under a
    /// header of its own, every item shown (design §13.1, question 27); a change that keeps them together is taken and not reported.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list with groups of the 100 items.
    ///
    /// Steps:
    /// - Set the items to i0, i10, i1 (g0, g1, g0); take the reports; read the number of rows, and the place and count of i0's and
    ///   i1's rows. Set them to i0, i1, i10; take the reports; read the number of rows and i1's and i10's places and counts. Set them
    ///   to i1, i10, which keeps i1's row and its group's header; read i1's place and count.
    ///
    /// Expected:
    /// - One InvalidOperationException reported; 6 rows (three headers and three items); i0 1st of 1 and i1 1st of 1, each in its own
    ///   group. Then no report; 5 rows (two headers and three items); i1 2nd of 2, i10 1st of 1. Then i1 1st of 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Groups_KeyOfAGroupAgainAfterAnother_IsReported_AndEachRunIsAGroup()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, groups: true, focusFirst: false);

        scene.Items.Set(["i0", "i10", "i1"]);
        _ = scene.App.PumpAndSettle();
        IReadOnlyList<ErrorReport> reports = scene.App.TakeExceptions();
        int apart = scene.List.Count;
        (int Place, int Count) first = PlaceAndCount(scene, "i0");
        (int Place, int Count) again = PlaceAndCount(scene, "i1");
        scene.Items.Set(["i0", "i1", "i10"]);
        _ = scene.App.PumpAndSettle();
        IReadOnlyList<ErrorReport> together = scene.App.TakeExceptions();
        (int Place, int Count) joined = PlaceAndCount(scene, "i1");
        (int Place, int Count) next = PlaceAndCount(scene, "i10");
        int rows = scene.List.Count;
        scene.Items.Set(["i1", "i10"]);
        _ = scene.App.PumpAndSettle();
        (int Place, int Count) moved = PlaceAndCount(scene, "i1");
        scene.Items.Set(["i0", "i1"]);
        _ = scene.App.PumpAndSettle();
        _ = PlaceAndCount(scene, "i0");
        scene.Items.Set(["i0"]);
        _ = scene.App.PumpAndSettle();
        (int Place, int Count) alone = PlaceAndCount(scene, "i0");

        Assert.IsType<InvalidOperationException>(Assert.Single(reports).Exception);
        Assert.Equal(6, apart);
        Assert.Equal((1, 1), first);
        Assert.Equal((1, 1), again);
        Assert.Empty(together);
        Assert.Equal(5, rows);
        Assert.Equal((2, 2), joined);
        Assert.Equal((1, 1), next);
        Assert.Equal((1, 1), moved);
        Assert.Equal((1, 1), alone);
    }

    /// <summary>
    /// An item whose row stays where it is but whose place in its group changes with the items takes its new place: the list's
    /// update reads the place again for each row it keeps (design §4.4.1, "The place and the count").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list with groups of i0, i1, i10, i11: rows g0, i0, i1, g1, i10, i11, so that i11 is the sixth row, 2nd in g1.
    ///
    /// Steps:
    /// - Read i11's place and count and where the frames draw its row. Set the items to i10, i0, i11: rows g1, i10, g0, i0, g1 again, i11, so that i11
    ///   is still the sixth row, alone in the second run of g1. Take the report; read i11's place, count, and row's place again.
    ///
    /// Expected:
    /// - 2nd of 2; then 1st of 1, its row drawn at the same height.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Groups_RowThatStays_TakesItsNewPlace()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, items: ["i0", "i1", "i10", "i11"], groups: true, focusFirst: false);
        (int Place, int Count) before = PlaceAndCount(scene, "i11");
        float y = scene.App.Frames.WindowBox(scene.Row("i11").Node).Y;

        scene.Items.Set(["i10", "i0", "i11"]);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.TakeExceptions();
        (int Place, int Count) after = PlaceAndCount(scene, "i11");

        Assert.Equal((2, 2), before);
        Assert.Equal(((1, 1), y), (after, scene.App.Frames.WindowBox(scene.Row("i11").Node).Y));
    }

    // An item's place, from 1, and the count its group's node holds, as assistive technology reads them.
    private static (int Place, int Count) PlaceAndCount(Scene scene, string item)
    {
        AccessibilityNode row = scene.App.AccessibilityTree().Find(scene.Row(item).Node)!;
        return (row.PositionInSet + 1, row.Parent!.SizeOfSet);
    }

    /// <summary>
    /// Scrolling with the headers staying, among the rows made, allocates nothing in the steady state (design §13.1, "What the
    /// implementation PRs measure" 4): frames where a header is pushed out and frames where none changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list with groups whose cache extent holds all its rows, so that no scroll makes or drops one; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: scroll to 100, 210, 230, or 150 by the
    ///   iteration's number (g0's header staying, pushed, g1's header staying), and settle. Read the rows that stay.
    ///
    /// Expected:
    /// - No allocation; one row stays.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Groups_SteadyState_ScrollWithStickyHeaders_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Single,
            new ListBoxOptions<string, string> { Virtual = new VirtualOptions { CacheExtent = 2_500 } },
            focusFirst: false,
            groups: true
        );
        ScrollState scroll = scene.App.Tree.ScrollStateOf(scene.Box.Node)!;

        void Step(int i)
        {
            scroll.ScrollTo(
                new Vector2(
                    0,
                    (i & 3) switch
                    {
                        0 => 100,
                        1 => 210,
                        2 => 230,
                        _ => 150,
                    }
                )
            );
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
        Assert.Equal(1, scene.List.StickyCount);
    }

    /// <summary>
    /// In a group larger than the records a list could keep for every place, an item's place is within its group and the group's node
    /// holds the group's count, which assistive technology reads from the item's nearest ancestor that has one (design §4.4.1, "The count
    /// on the container"; §13.1, "Group headers").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list of 3,000 items in two groups of 1,500, focused on i0; the accessibility tree is made.
    ///
    /// Steps:
    /// - End; read the rows of i2999 and i2998, the node i2999's row is under, and the list's node.
    ///
    /// Expected:
    /// - i2999 selected, 1,500th, with no count of its own; i2998 not selected, 1,499th; i2999 under a group of 1,500 (g1's, which
    ///   stays at the start out of the range, so its node is written with no row); the list with no count.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Groups_LargeGroup_Accessibility_PlaceInTheGroup_CountOnTheGroup()
    {
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Extended,
            items: [.. Enumerable.Range(0, 3_000).Select(i => $"i{i}")],
            groups: true,
            groupItems: 1_500
        );
        AccessibilityTree tree = scene.App.AccessibilityTree();

        _ = scene.Keys((Key.End, KeyModifiers.None));
        _ = scene.App.AccessibilityTree();
        AccessibilityNodeInfo last = scene.App.AccessibilityOf(scene.Row("i2999"));
        AccessibilityNodeInfo before = scene.App.AccessibilityOf(scene.Row("i2998"));
        AccessibilityNode group = tree.Find(scene.Row("i2999").Node)!.Parent!;
        AccessibilityNode list = tree.Find(scene.Box.Node)!;

        Assert.Equal((SemanticsStates.Selectable | SemanticsStates.Selected, 1_500, 0), (last.States, last.PositionInSet, last.SizeOfSet));
        Assert.Equal((SemanticsStates.Selectable, 1_499, 0), (before.States, before.PositionInSet, before.SizeOfSet));
        Assert.Equal((SemanticsRole.Group, 1_500), (group.Role, group.SizeOfSet));
        Assert.Equal(-1, list.SizeOfSet);
    }

    /// <summary>
    /// The keys among the rows made allocate nothing in a group larger than the records a list could keep for every place: the list keeps
    /// what an item's place needs only for the rows it made (row B13, design §13.1, "Group headers"; §11.3, no allocation on the frame
    /// path).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list of 2,000 items in one group whose cache extent holds all its rows, so that no key makes or drops one; focused
    ///   on i0, the accessibility tree made; warmed up with one pass over the items.
    ///
    /// Steps:
    /// - 2,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: Down, or Home after the last item, and settle;
    ///   then read the accessibility tree. Read the focused row and the selection.
    ///
    /// Expected:
    /// - No allocation; the iterations end on i0 selected alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Groups_OneLargeGroup_KeysAmongTheRowsMade_AllocateNothing()
    {
        const int Count = 2_000;
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Extended,
            new ListBoxOptions<string, string> { Virtual = new VirtualOptions { CacheExtent = (Count + 1) * 20 } },
            items: [.. Enumerable.Range(0, Count).Select(i => $"i{i}")],
            groups: true,
            groupItems: Count
        );
        _ = scene.App.AccessibilityTree();

        void Step(int i)
        {
            _ = scene.App.Keyboard.Press(((i % Count) + Count) % Count == Count - 1 ? Key.Home : Key.Down, KeyModifiers.None);
            _ = scene.App.PumpAndSettle();
            _ = scene.App.AccessibilityTree();
        }

        for (int i = 0; i < Count; i++)
        {
            Step(i);
        }

        // The last run, the last of a pass, goes Home.
        _ = PerformanceAssert.DoesNotAllocate(Count, Step);
        Assert.Equal("i0 [i0]", scene.State());
    }

    private static void ScrollTo(Scene scene, float offset)
    {
        scene.App.Tree.ScrollStateOf(scene.Box.Node)!.ScrollTo(new Vector2(0, offset));
        _ = scene.App.PumpAndSettle();
    }
}
