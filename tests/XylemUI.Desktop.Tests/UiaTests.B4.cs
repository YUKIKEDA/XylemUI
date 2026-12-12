using System.Numerics;
using System.Windows.Automation;
using TerraFX.Interop.Windows;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// What row B4's first Core change writes for Windows (design §4.4.1, "A flattened tree"), as a real UIA client reads it.
public sealed unsafe partial class UiaTests
{
    /// <summary>
    /// A flattened tree's rows are nested in UIA as the app's parents say, under the nodes of parents whose rows are not made, and
    /// the rows of a parent above the viewport are still found.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA outline" with a box 300 high that scrolls, holding a list of the role Tree of 10,000 rows 20 high in
    ///   trees of ten (a root, its children 1 and 5, and their children 2 to 4 and 6 to 9); each row a TreeItem named "n" and its
    ///   item with its level, the same information for an item whose row is not made, and the same parents in the accessibility
    ///   tree. UIA has read the tree once.
    ///
    /// Steps:
    /// - Scroll to 10,375 (rows 506 to 546 made, 518 to 533 in view; items 500 and 505 have no row); run the loop until a frame
    ///   presented. On the client's thread, read the names of "n507"'s ancestors up to the window with the control view's walker,
    ///   the control type of "n500", and the level of "n507".
    ///
    /// Expected:
    /// - "n505", "n500", then the tree; a TreeItem; level 3.
    /// </remarks>
    [Fact]
    public void Outline_NestsTheRowsUnderTheirParents() =>
        ui.Invoke(() =>
        {
            Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 10_000)]);
            var state = new VirtualListState();
            using var window = new TestWindow(
                () =>
                    Box()
                        .Height(300)
                        .Overflow(Overflow.Visible, Overflow.Scroll)
                        .Accessible(new AccessibilityInfo { Role = SemanticsRole.Tree, Name = "Tree" })
                        .VirtualFor(
                            items,
                            static i => i,
                            static item =>
                            {
                                // A row's item is its index and never changes.
                                int index = item.Get();
                                return Box().Height(20).Accessible(OutlineInfo(index));
                            },
                            state,
                            new VirtualOptions { AccessibleParent = OutlineParent, AccessibleItem = OutlineInfo }
                        ),
                new WindowOptions("UIA outline", 200, 300),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            _ = ReadByUia(() => AutomationElement.FromHandle((nint)hwnd).Current.Name);
            int presents = window.Frames.PresentCount;
            state.Scroll.ScrollTo(new Vector2(0, 10_375));
            using (var watchdog = new LoopWatchdog())
            {
                LoopTestHelpers.RunLoop(watchdog, () => window.Frames.PresentCount > presents, () => { });
                Assert.False(watchdog.Expired);
            }

            (List<string> Ancestors, ControlType Type, object? Level) read = ReadByUia(() =>
            {
                AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
                var ancestors = new List<string>();
                for (
                    AutomationElement at = System.Windows.Automation.TreeWalker.ControlViewWalker.GetParent(Named(root, "n507"));
                    at is not null && at != root;
                    at = System.Windows.Automation.TreeWalker.ControlViewWalker.GetParent(at)
                )
                {
                    ancestors.Add(at.Current.Name);
                }

                AutomationElement parent = Named(root, "n500");
                using var client = new UiaComClient((nint)hwnd);
                return (ancestors, parent.Current.ControlType, client.ReadByName("n507", LevelId));
            });

            Assert.Equal(["n505", "n500", "Tree"], read.Ancestors);
            Assert.Equal(ControlType.TreeItem, read.Type);
            Assert.Equal((object?)3, read.Level);
        });

    /// <summary>
    /// A parent above the viewport with no sibling in view keeps its node and the rows that show in the UIA tree: the list does not
    /// clip its nodes (design §4.4.1, "A flattened tree", the owner's answer to question 17 of row B4's first implementation PR).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA outline group" with a box 300 high that scrolls, holding a list of the role Tree of 10,000 rows 20 high in
    ///   groups of 100 whose first item is the others' parent; each row a TreeItem named "n" and its item, of level 1 for a first item
    ///   and 2 for the others, the same information for an item whose row is not made, the same parents in the accessibility tree.
    ///   UIA has read the tree once.
    ///
    /// Steps:
    /// - Scroll to 20,600 (rows 1,030 to 1,044 in view; item 1,000, 600 above the viewport, has no row, and no other first item is
    ///   made); run the loop until a frame presented. On the client's thread, find "n1035" and read the names of its ancestors up to
    ///   the window with the control view's walker.
    ///
    /// Expected:
    /// - "n1000", then the tree.
    /// </remarks>
    [Fact]
    public void Outline_ParentAboveTheViewport_KeepsItsRowsThatShow() =>
        ui.Invoke(() =>
        {
            Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 10_000)]);
            var state = new VirtualListState();
            using var window = new TestWindow(
                () =>
                    Box()
                        .Height(300)
                        .Overflow(Overflow.Visible, Overflow.Scroll)
                        .Accessible(new AccessibilityInfo { Role = SemanticsRole.Tree, Name = "Tree" })
                        .VirtualFor(
                            items,
                            static i => i,
                            static item =>
                            {
                                // A row's item is its index and never changes.
                                int index = item.Get();
                                return Box().Height(20).Accessible(GroupInfo(index));
                            },
                            state,
                            new VirtualOptions { AccessibleParent = static i => i % 100 == 0 ? -1 : i - (i % 100), AccessibleItem = GroupInfo }
                        ),
                new WindowOptions("UIA outline group", 200, 300),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            _ = ReadByUia(() => AutomationElement.FromHandle((nint)hwnd).Current.Name);
            int presents = window.Frames.PresentCount;
            state.Scroll.ScrollTo(new Vector2(0, 20_600));
            using (var watchdog = new LoopWatchdog())
            {
                LoopTestHelpers.RunLoop(watchdog, () => window.Frames.PresentCount > presents, () => { });
                Assert.False(watchdog.Expired);
            }

            List<string> ancestors = ReadByUia(() =>
            {
                AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
                var names = new List<string>();
                for (
                    AutomationElement at = System.Windows.Automation.TreeWalker.ControlViewWalker.GetParent(Named(root, "n1035"));
                    at is not null && at != root;
                    at = System.Windows.Automation.TreeWalker.ControlViewWalker.GetParent(at)
                )
                {
                    names.Add(at.Current.Name);
                }

                return names;
            });

            Assert.Equal(["n1000", "Tree"], ancestors);
        });

    /// <summary>
    /// An item of a large group gives UIA its place in the group and the group's count, which UIA reads from the group's node: the
    /// header's row's node while the header is made, and the node written for the header without its row once it is scrolled out
    /// (design §4.4.1, "The place and the count", "The count on the container"; row B13).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA group count" with a box 300 high that scrolls, holding a list of 10,001 rows 20 high: a header, a Group
    ///   named "Header", then items "n1" to "n10000" under it in the accessibility tree, each a ListItem; the list's functions give
    ///   the item's place, its index, and the header's count, 10,000. UIA has read the tree once.
    ///
    /// Steps:
    /// - On the client's thread, read "n3"'s PositionInSet and SizeOfSet. Scroll to 100,000 (row 5,000 at the top, the header's row
    ///   not made); run the loop until a frame presented; read "n5003"'s.
    ///
    /// Expected:
    /// - 3 of 10,000; 5,003 of 10,000.
    /// </remarks>
    [Fact]
    public void Outline_ItemOfALargeGroup_GivesItsPlaceAndTheGroupsCount() =>
        ui.Invoke(() =>
        {
            Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 10_001)]);
            var state = new VirtualListState();
            using var window = new TestWindow(
                () =>
                    Box()
                        .Height(300)
                        .Overflow(Overflow.Visible, Overflow.Scroll)
                        .Accessible(new AccessibilityInfo { Role = SemanticsRole.List, Name = "List" })
                        .VirtualFor(
                            items,
                            static i => i,
                            static item =>
                            {
                                // A row's item is its index and never changes.
                                int index = item.Get();
                                return Box()
                                    .Height(20)
                                    .Accessible(
                                        index == 0
                                            ? new AccessibilityInfo { Role = SemanticsRole.Group, Name = "Header" }
                                            : new AccessibilityInfo { Role = SemanticsRole.ListItem, Name = $"n{index}" }
                                    );
                            },
                            state,
                            new VirtualOptions
                            {
                                AccessibleParent = static i => i == 0 ? -1 : 0,
                                AccessibleItem = static _ => GroupNode,
                                AccessiblePlace = static i => i,
                                AccessibleCount = static i => i == 0 ? 10_000 : 0,
                            }
                        ),
                new WindowOptions("UIA group count", 200, 300),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            (object Place, object Size) PlaceAndSize(string name) =>
                ReadByUia(() =>
                {
                    AutomationElement row = Named(AutomationElement.FromHandle((nint)hwnd), name);
                    return (
                        row.GetCurrentPropertyValue(AutomationProperty.LookupById(PositionInSetId)),
                        row.GetCurrentPropertyValue(AutomationProperty.LookupById(SizeOfSetId))
                    );
                });

            (object Place, object Size) top = PlaceAndSize("n3");
            int presents = window.Frames.PresentCount;
            state.Scroll.ScrollTo(new Vector2(0, 100_000));
            using (var watchdog = new LoopWatchdog())
            {
                LoopTestHelpers.RunLoop(watchdog, () => window.Frames.PresentCount > presents, () => { });
                Assert.False(watchdog.Expired);
            }

            (object Place, object Size) scrolled = PlaceAndSize("n5003");

            Assert.Equal((3, 10_000), top);
            Assert.Equal((5_003, 10_000), scrolled);
        });

    // A group with no name, the node of a header whose row is not made.
    private static readonly AccessibilityInfo GroupNode = new() { Role = SemanticsRole.Group };

    // A TreeItem named "n" and the item, of level 1 for the first item of a group of 100 and 2 for the others.
    private static AccessibilityInfo GroupInfo(int index) =>
        new()
        {
            Role = SemanticsRole.TreeItem,
            Name = $"n{index}",
            Level = index % 100 == 0 ? 1 : 2,
        };

    // The parent of an item in trees of ten: each ten is a root (0), two children (1 and 5), and their children (2 to 4, 6 to 9).
    private static int OutlineParent(int index)
    {
        int root = index - (index % 10);
        return (index % 10) switch
        {
            0 => -1,
            1 or 5 => root,
            < 5 => root + 1,
            _ => root + 5,
        };
    }

    // A TreeItem named "n" and the item, with its level in the trees of ten.
    private static AccessibilityInfo OutlineInfo(int index) =>
        new()
        {
            Role = SemanticsRole.TreeItem,
            Name = $"n{index}",
            Level = (index % 10) switch
            {
                0 => 1,
                1 or 5 => 2,
                _ => 3,
            },
        };
}
