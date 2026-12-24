using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What a pips pager gives a real UIA client (design §13.1, "PipsPager", the table of roles, Q15 and Q28, and "テスト": "PipsPager の点の
// SelectionItem を読む"): a list of list items, each with UIA's SelectionItem, the selected pip's IsSelected true, at its place in
// the set.
public sealed unsafe partial class UiaTests
{
    // UIA_ControlTypePropertyId, UIA_SelectionItemIsSelectedPropertyId, UIA_ListControlTypeId, and UIA_ListItemControlTypeId
    // (UIAutomationClient.h).
    private const int PipControlTypeId = 30003;
    private const int PipIsSelectedId = 30079;
    private const int ListControlType = 50008;
    private const int ListItemControlType = 50007;

    /// <summary>
    /// A real UIA client reads a pips pager as a list of pips, each a list item with UIA's SelectionItem at its place in the set, the
    /// selected one selected; SelectionItem's Select on a pip selects its page (design §13.1, "PipsPager", the table of roles; WinUI's
    /// PipsPager.cpp lines 348 to 357, which give each pip its place).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA pips" of 200 × 100 with a pips pager of 5 pages, page 2 (index 1) selected, its pips boxes 10
    ///   × 10 with the test IDs "p0" to "p4".
    ///
    /// Steps:
    /// - On the client's thread, read the control type of the row named "Pager"; "p1"'s and "p2"'s control type, IsSelected, and
    ///   PositionInSet. Call "p3"'s SelectionItem's Select; run the loop until the selection changed. Read "p1"'s and "p3"'s
    ///   IsSelected.
    ///
    /// Expected:
    /// - A list; "p1" a list item, selected, at 2; "p2" a list item, not selected, at 3. Then the selection 3, "p1" not selected and
    ///   "p3" selected.
    /// </remarks>
    [Fact]
    public void PipsPager_IsReadByUiaAsAListOfSelectionItems() =>
        ui.Invoke(() =>
        {
            Signal<int> selected = Signal.Create(1);
            using var window = new TestWindow(
                () =>
                    Column(
                        PipsPager(Signal.Create(5), selected, static look =>
                            Box().Width(10).Height(10).TestId("p" + look.Index.ToString(System.Globalization.CultureInfo.InvariantCulture))
                        )
                    ),
                new WindowOptions("UIA pips", 200, 100)
                {
                    SupportedLocales = [CldrLocales.En],
                    ResolveLocale = static (_, supported) => supported[0],
                },
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            (object? List, object? OneType, object? One, object? OnePlace, object? TwoType, object? Two, object? TwoPlace) before = ReadByUia(() =>
            {
                using var client = new UiaComClient((nint)hwnd);
                return (
                    client.ReadByName("Pager", PipControlTypeId),
                    client.ReadById("p1", PipControlTypeId),
                    client.ReadById("p1", PipIsSelectedId),
                    client.ReadById("p1", PositionInSetId),
                    client.ReadById("p2", PipControlTypeId),
                    client.ReadById("p2", PipIsSelectedId),
                    client.ReadById("p2", PositionInSetId)
                );
            });
            ActByUia(
                window,
                root => ((SelectionItemPattern)ById(root, "p3").GetCurrentPattern(SelectionItemPattern.Pattern)).Select(),
                () => selected.Peek() == 3
            );
            RunAccessibilityStage(window);
            (object? One, object? Three) after = ReadByUia(() =>
            {
                using var client = new UiaComClient((nint)hwnd);
                return (client.ReadById("p1", PipIsSelectedId), client.ReadById("p3", PipIsSelectedId));
            });

            Assert.Equal(ListControlType, before.List);
            Assert.Equal([ListItemControlType, true, 2], [before.OneType, before.One, before.OnePlace]);
            Assert.Equal([ListItemControlType, false, 3], [before.TwoType, before.Two, before.TwoPlace]);
            Assert.Equal([3, false, true], [selected.Peek(), after.One, after.Three]);
        });
}
