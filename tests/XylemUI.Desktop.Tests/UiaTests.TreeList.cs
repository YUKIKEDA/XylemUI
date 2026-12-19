using System.Windows.Automation;
using TerraFX.Interop.Windows;
using TreeList;

namespace XylemUI.Desktop.Tests;

// The tree of samples/TreeList as a real UIA client reads it, as NVDA got it on the owner's machine (issues #1445 and #1446).
public sealed unsafe partial class UiaTests
{
    // The items of samples/TreeList the test reads: a root, its two children, and a first and a middle child of each of those.
    private static readonly string[] TreeListItems = ["Item 0", "Item 1", "Item 2", "Item 4", "Item 5", "Item 7"];

    /// <summary>
    /// UIA reads each item of samples/TreeList with its place and count among its siblings, which AccessKit reads from the nearest
    /// node above that holds a count (design §4.4.1, "数は入れ物に"), and a node with children as expanded, as WinUI's
    /// TreeViewItemAutomationPeer gives them (ExpandCollapseState, GetPositionInSetCore, GetSizeOfSetCore).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA tree list" of 360 × 480 on WARP with the sample's own root: 1,000 roots in trees of ten, all open. UIA
    ///   has read the tree once.
    ///
    /// Steps:
    /// - On the client's thread, read the PositionInSet, the SizeOfSet, and the ExpandCollapseState of items 0, 1, 2, 4, 5, and 7.
    ///
    /// Expected:
    /// - Item 0: 1 of 1,000, Expanded. Item 1: 1 of 2, Expanded. Item 2: 1 of 3, LeafNode. Item 4: 3 of 3, LeafNode. Item 5: 2 of 2,
    ///   Expanded. Item 7: 2 of 4, LeafNode. Before the fix, NVDA read item 7 as "2 of 2" and every item as a leaf.
    /// </remarks>
    [Fact]
    public void TreeList_Items_GiveUiaTheirPlaceAndCountAmongSiblings_AndOpenState() =>
        ui.Invoke(() =>
        {
            using var window = new TestWindow(TreeListApp.Root, new WindowOptions("UIA tree list", 360, 480), useWarp: true);
            HWND hwnd = window.Window.Hwnd;
            string[] read = ReadByUia(() =>
            {
                AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
                var lines = new List<string>();
                foreach (string name in TreeListItems)
                {
                    AutomationElement item = Named(root, name);
                    object place = item.GetCurrentPropertyValue(AutomationProperty.LookupById(PositionInSetId));
                    object size = item.GetCurrentPropertyValue(AutomationProperty.LookupById(SizeOfSetId));
                    var expand = (ExpandCollapsePattern)item.GetCurrentPattern(ExpandCollapsePattern.Pattern);
                    lines.Add($"{name} {place}/{size} {expand.Current.ExpandCollapseState}");
                }

                return lines.ToArray();
            });

            Assert.Equal(
                [
                    "Item 0 1/1000 Expanded",
                    "Item 1 1/2 Expanded",
                    "Item 2 1/3 LeafNode",
                    "Item 4 3/3 LeafNode",
                    "Item 5 2/2 Expanded",
                    "Item 7 2/4 LeafNode",
                ],
                read
            );
        });
}
