using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Primitives;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// What row DG1's data grid writes for Windows (design §13.1, "編集できる表", "キーボードのフォーカス"), as a real UIA client reads it.
public sealed unsafe partial class UiaTests
{
    /// <summary>
    /// A move of a data grid's current cell along its row reaches UIA as a move of the focus to the cell, a data item of the grid,
    /// while the real focus stays on the row (the row's active descendant).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA data grid" with a data grid of the rows "r0" and "r1" and the columns 0 to 2, 100 wide,
    ///   whose cells are the texts "a0" to "c1" (the column's letter and the row's number); r0 focused, its current cell "a0"; the
    ///   window told it has the keyboard focus; a client listening for the focus.
    ///
    /// Steps:
    /// - Dispatch the grid's move to the cell after (the right arrow's) on r0 and run the accessibility stage; run the loop until the
    ///   client got an event of "b0". On the client's thread, read that element's control type, and whether the window holds a data grid.
    ///
    /// Expected:
    /// - An event of "b0", a data item; a data grid; the real focus is still on r0.
    /// </remarks>
    [Fact]
    public void DataGridCellMove_RaisesAFocusEventOnTheCell() =>
        ui.Invoke(() =>
        {
            var firsts = new List<Element>();
            using var window = new TestWindow(
                () =>
                    Primitive
                        .DataGrid(
                            Signal.Create<IReadOnlyList<int>>([0, 1]),
                            static row => row,
                            Signal.Create<IReadOnlyList<TableColumn<int, char>>>([CellColumn('a', firsts), CellColumn('b'), CellColumn('c')]),
                            new SelectionModel<int>(SelectionMode.Single)
                        )
                        .Width(300)
                        .Height(100),
                new WindowOptions("UIA data grid", 400, 200),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            window.Input.SetActive(true);

            // A client's first read turns the window's accessibility on; the tree has no nodes before it.
            _ = ReadByUia(() => AutomationElement.FromHandle((nint)hwnd).Current.Name);
            NodeHandle row = RowOf(window, firsts);
            Assert.True(window.Tree.MainWindow.Focus.Focus(row));
            RunAccessibilityStage(window);
            _ = SendMessageW(hwnd, WM.WM_SETFOCUS, 0, 0);

            object? focused = ListenByUia(
                done =>
                {
                    (string Name, ControlType Type)? seen = null;
                    var handler = new AutomationFocusChangedEventHandler(
                        (sender, _) =>
                        {
                            if (sender is AutomationElement element && element.Current.Name == "b0")
                            {
                                seen = (element.Current.Name, element.Current.ControlType);
                                done.Set();
                            }
                        }
                    );
                    Automation.AddAutomationFocusChangedEventHandler(handler);
                    return (handler, () => seen);
                },
                () =>
                {
                    Assert.True(new Element(window.Tree, row).Dispatch(new DataGridActions.NextCell()));
                    RunAccessibilityStage(window);
                }
            );
            bool hasGrid = ReadByUia(() =>
                AutomationElement
                    .FromHandle((nint)hwnd)
                    .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataGrid))
                    is not null
            );
            _ = SendMessageW(hwnd, WM.WM_KILLFOCUS, 0, 0);

            Assert.Equal(("b0", ControlType.DataItem), focused);
            Assert.True(hasGrid);
            Assert.Equal(row, window.Tree.MainWindow.Focus.Focused);
        });

    // A column of the data grid whose cells are the texts of the column's letter and the row's number; the list, when given, keeps
    // each cell made for row 0.
    private static TableColumn<int, char> CellColumn(char letter, List<Element>? firsts = null) =>
        new(
            letter,
            () => Elements.Text(letter.ToString()),
            item =>
            {
                Element text = Elements.Text(() => $"{letter}{item.Get()}");
                if (item.Get() == 0)
                {
                    firsts?.Add(text);
                }

                return text;
            },
            Signal.Create(ColumnWidth.Fixed(100))
        );

    // The node of the row that holds a cell's content, after the accessibility stage: the first of the live content's ancestors that
    // the accessibility tree has as a row (the stage can make the cells again, which leaves the ones made before it stale).
    private static NodeHandle RowOf(TestWindow window, List<Element> contents)
    {
        RunAccessibilityStage(window);
        NodeHandle node = contents.First(content => window.Tree.Nodes.IsAlive(content.Node)).Node;
        while (window.Tree.MainWindow.Accessibility.Find(node) is not { Role: SemanticsRole.Row })
        {
            node = window.Tree.Nodes.GetRef(node).Parent;
            Assert.False(node.IsNone, "No ancestor of the cell is a row in the accessibility tree.");
        }

        return node;
    }
}
