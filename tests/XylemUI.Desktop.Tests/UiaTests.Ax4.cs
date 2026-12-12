using System.Numerics;
using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// Row AX4 at the Platform layer: the provider writes a node's table values, shortcut, access key, and scrolling actions into
/// AccessKit's node, and carries out AccessKit's requests of scrolling (design §4.4.1, "AX4 で足す形").
/// </summary>
public sealed unsafe partial class UiaTests
{
    /// <summary>
    /// The provider writes a node's row and column index, its counts, spans, and sort, its keyboard shortcut and access key, and the
    /// scrolling actions its states name into AccessKit's node; a node without them writes none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider for a hidden window; a cell with row 3 and column 0 (from 0), counts 10 and 4, spans 2 and 1, sorted descending,
    ///   the shortcut "Ctrl+K" and the access key 'k', which scrolls up and down and sets its scroll offset; a bare cell.
    ///
    /// Steps:
    /// - Make AccessKit's node of each and read it back.
    ///
    /// Expected:
    /// - The first node holds 3, 0, 10, 4, 2, 1, descending (1), "Ctrl+K", "k", and ScrollUp, ScrollDown, and SetScrollOffset, not
    ///   ScrollLeft or ScrollRight; the bare node holds none of them.
    /// </remarks>
    [Fact]
    public void MakeNode_WritesTheTableShortcutKeyAndScrollActions() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("AccessKit AX4", 200, 200);
            using var provider = new Win32Accessibility(window, new UiTree());
            var full = new AccessibilityNode(new AccessibilityNodeId(1), default)
            {
                Role = SemanticsRole.Cell,
                States = AccessibilityStates.ScrollsUp | AccessibilityStates.ScrollsDown | AccessibilityStates.SetsScrollOffset,
                RowIndex = 3,
                ColumnIndex = 0,
                RowCount = 10,
                ColumnCount = 4,
                RowSpan = 2,
                ColumnSpan = 1,
                SortDirection = SemanticsSortDirection.Descending,
                KeyboardShortcut = "Ctrl+K",
                AccessKey = 'k',
            };
            var bare = new AccessibilityNode(new AccessibilityNodeId(2), default) { Role = SemanticsRole.Cell };

            nint made = provider.MakeNode(full);
            try
            {
                Assert.Equal(
                    ((nuint)3, (nuint)0, (nuint)10, (nuint)4, (nuint)2, (nuint)1),
                    (
                        AccessKit.NodeRowIndex(made).Value,
                        AccessKit.NodeColumnIndex(made).Value,
                        AccessKit.NodeRowCount(made).Value,
                        AccessKit.NodeColumnCount(made).Value,
                        AccessKit.NodeRowSpan(made).Value,
                        AccessKit.NodeColumnSpan(made).Value
                    )
                );
                Assert.Equal((true, (byte)1), (AccessKit.NodeSortDirection(made).HasValue, AccessKit.NodeSortDirection(made).Value));
                Assert.Equal(("Ctrl+K", "k"), (TakeText(AccessKit.NodeKeyboardShortcut(made)), TakeText(AccessKit.NodeAccessKey(made))));
                Assert.Equal((true, true, true, false, false), ScrollActionsOf(made));
            }
            finally
            {
                AccessKit.NodeFree(made);
            }

            made = provider.MakeNode(bare);
            try
            {
                Assert.False(
                    AccessKit.NodeRowIndex(made).HasValue
                        || AccessKit.NodeColumnIndex(made).HasValue
                        || AccessKit.NodeRowCount(made).HasValue
                        || AccessKit.NodeColumnCount(made).HasValue
                        || AccessKit.NodeRowSpan(made).HasValue
                        || AccessKit.NodeColumnSpan(made).HasValue
                        || AccessKit.NodeSortDirection(made).HasValue
                );
                Assert.Equal(((string?)null, (string?)null), (TakeText(AccessKit.NodeKeyboardShortcut(made)), TakeText(AccessKit.NodeAccessKey(made))));
                Assert.Equal((false, false, false, false, false), ScrollActionsOf(made));
            }
            finally
            {
                AccessKit.NodeFree(made);
            }
        });

    /// <summary>
    /// The provider carries out AccessKit's requests of scrolling on a scroll container: a request with the unit of an item moves 50,
    /// one with the unit of a page or with no unit moves 0.8 of the viewport, and SetScrollOffset goes to its point, brought into the
    /// range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA AX4 scroll" with a box 100 x 100 that scrolls both ways and holds a box 300 x 300, at 0; UIA has read the
    ///   tree.
    ///
    /// Steps:
    /// - Hand the provider, as AccessKit hands them: ScrollDown with the unit of an item; ScrollDown with no unit; ScrollRight with the
    ///   unit of a page; ScrollUp with the unit of an item; SetScrollOffset (10, 1,000). Read the position after each.
    ///
    /// Expected:
    /// - (0, 50), (0, 130), (80, 130), (80, 80), (10, 200).
    /// </remarks>
    [Fact]
    public void ScrollRequests_MoveTheContainer_ByTheirUnitOrToTheirPoint() =>
        ui.Invoke(() =>
        {
            var state = new ScrollState();
            Element box = default;
            using var window = new TestWindow(
                () =>
                    box = Box(Box().Width(300).Height(300))
                        .Width(100)
                        .Height(100)
                        .Overflow(Overflow.Scroll, Overflow.Scroll)
                        .ScrollState(state),
                new WindowOptions("UIA AX4 scroll", 200, 200),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            _ = ReadByUia(() => AutomationElement.FromHandle((nint)hwnd).Current.Name);
            Win32Accessibility provider = window.Window.Accessibility!;
            ulong node = window.Tree.Accessibility.Find(box.Node)!.Id.Value;
            var seen = new List<Vector2>();

            ScrollRequest(provider, node, AccessKit.ActionScrollDown, unit: 0);
            seen.Add(state.OffsetValue);
            ScrollRequest(provider, node, AccessKit.ActionScrollDown, unit: null);
            seen.Add(state.OffsetValue);
            ScrollRequest(provider, node, AccessKit.ActionScrollRight, AccessKit.ScrollUnitPage);
            seen.Add(state.OffsetValue);
            ScrollRequest(provider, node, AccessKit.ActionScrollUp, unit: 0);
            seen.Add(state.OffsetValue);
            var request = new AccessKit.ActionRequest { Action = AccessKit.ActionSetScrollOffset, TargetNode = node };
            request.Data.HasValue = 1;
            request.Data.Value.Tag = AccessKit.ActionDataSetScrollOffset;
            request.Data.Value.Value.X = 10;
            request.Data.Value.Value.Y = 1_000;
            provider.Perform(&request);
            seen.Add(state.OffsetValue);

            Assert.Equal([new(0, 50), new(0, 130), new(80, 130), new(80, 80), new(10, 200)], seen);
        });

    // Hands the provider a request of scrolling, laid out as AccessKit's, with a unit or none.
    private static void ScrollRequest(Win32Accessibility provider, ulong node, byte action, byte? unit)
    {
        var request = new AccessKit.ActionRequest { Action = action, TargetNode = node };
        if (unit is { } given)
        {
            request.Data.HasValue = 1;
            request.Data.Value.Tag = AccessKit.ActionDataScrollUnit;
            request.Data.Value.Value.ScrollUnit = given;
        }

        provider.Perform(&request);
    }

    // Which of ScrollUp, ScrollDown, SetScrollOffset, ScrollLeft, and ScrollRight AccessKit's node holds.
    private static (bool Up, bool Down, bool Offset, bool Left, bool Right) ScrollActionsOf(nint made) =>
        (
            AccessKit.NodeSupportsAction(made, AccessKit.ActionScrollUp),
            AccessKit.NodeSupportsAction(made, AccessKit.ActionScrollDown),
            AccessKit.NodeSupportsAction(made, AccessKit.ActionSetScrollOffset),
            AccessKit.NodeSupportsAction(made, AccessKit.ActionScrollLeft),
            AccessKit.NodeSupportsAction(made, AccessKit.ActionScrollRight)
        );
}
