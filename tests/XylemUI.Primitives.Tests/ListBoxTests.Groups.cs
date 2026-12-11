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
    /// Assistive technology reads each group as a group named by its header, with the group's items under it and an item's place and
    /// count within its group; a group whose header the list does not lay out is a group with no name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list with groups, whose headers are named by their groups; the accessibility tree is made.
    ///
    /// Steps:
    /// - Read g0's header's role and name, the rows of i3 and i12, and the list's first node in the outline with its count of rows.
    ///   Select i3; read its row again. Scroll to 1,000 (the range starts at 750, after g3's header at 660); read the outline's first
    ///   two nodes.
    ///
    /// Expected:
    /// - A group "g0"; i3 a list box item, 4th of 10; i12 the 3rd of 10; the outline's first node the group g0 with 10 rows. Selected,
    ///   i3 is still 4th of 10. At 1,000, a group with no name written without its header's row, then the group g4.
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

        Assert.Equal((SemanticsRole.Group, "g0"), (header.Role, header.Name));
        Assert.Equal((SemanticsRole.ListBoxItem, 4, 10), (third.Role, third.PositionInSet, third.SizeOfSet));
        Assert.Equal((3, 10), (twelfth.PositionInSet, twelfth.SizeOfSet));
        Assert.Equal(("g0", 10), top);
        Assert.Equal((4, 10), (selected.PositionInSet, selected.SizeOfSet));
        Assert.Equal((SemanticsRole.Group, null, true), (unmade.Role, unmade.Name, unmade.ChildKey is not null));
        Assert.Equal((SemanticsRole.Group, "g4"), (next.Role, next.Name));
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
    ///   i1's rows. Set them to i0, i1, i10; take the reports; read the number of rows and i1's place and count.
    ///
    /// Expected:
    /// - One InvalidOperationException reported; 6 rows (three headers and three items); i0 1st of 1 and i1 1st of 1, each in its own
    ///   group. Then no report; 5 rows (two headers and three items); i1 2nd of 2.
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
        AccessibilityNodeInfo first = scene.App.AccessibilityOf(scene.Row("i0"));
        AccessibilityNodeInfo again = scene.App.AccessibilityOf(scene.Row("i1"));
        scene.Items.Set(["i0", "i1", "i10"]);
        _ = scene.App.PumpAndSettle();
        IReadOnlyList<ErrorReport> together = scene.App.TakeExceptions();
        AccessibilityNodeInfo joined = scene.App.AccessibilityOf(scene.Row("i1"));

        Assert.IsType<InvalidOperationException>(Assert.Single(reports).Exception);
        Assert.Equal(6, apart);
        Assert.Equal((1, 1), (first.PositionInSet, first.SizeOfSet));
        Assert.Equal((1, 1), (again.PositionInSet, again.SizeOfSet));
        Assert.Empty(together);
        Assert.Equal(5, scene.List.Count);
        Assert.Equal((2, 2), (joined.PositionInSet, joined.SizeOfSet));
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

    private static void ScrollTo(Scene scene, float offset)
    {
        scene.App.Tree.ScrollStateOf(scene.Box.Node)!.ScrollTo(new Vector2(0, offset));
        _ = scene.App.PumpAndSettle();
    }
}
