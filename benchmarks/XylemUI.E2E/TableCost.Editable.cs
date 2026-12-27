using XylemUI.Primitives;
using static XylemUI.Elements;

namespace XylemUI.E2E;

// The data grid's editable forms of the scene "datagrid-edit" (Issue #1822): columns of text with a commit function, so that each
// cell is a cell an editor can take, with a look around the content and with none. A build without editable columns leaves this file
// out, and the scene then times the read-only forms alone.
internal static partial class TableCost
{
    static partial void WriteEditable(Report report)
    {
        foreach ((Form form, string name) in new[] { (Form.GridEdit, "editable"), (Form.GridEditBare, "editable_bare") })
        {
            using var scene = new TableScene(form);
            scene.Write(report, name + "_across", Motion.Across, GridWarm, GridSamples, GridFrames);
            scene.Write(report, name + "_down", Motion.Down, GridWarm, GridSamples, GridFrames);
        }
    }

    private sealed partial class TableScene
    {
        partial void MakeEditable(Form form, IReadOnlySignal<IReadOnlyList<int>> rows, ref Element grid)
        {
            if (form is not (Form.GridEdit or Form.GridEditBare))
            {
                return;
            }

            var columns = new IDataGridColumn<int, int>[Columns];
            for (int i = 0; i < Columns; i++)
            {
                int column = i;
                columns[i] = new DataGridColumn<int, int, int>(
                    column,
                    () => Box().Height(HeaderHeight),
                    static row => row,
                    Signal.Create(ColumnWidth.Fixed(100))
                )
                {
                    Format = row => Made(row, column),
                    Commit = static (_, _) => null,
                };
            }

            grid = Primitive
                .DataGrid(
                    rows,
                    static i => i,
                    Signal.Create<IReadOnlyList<IDataGridColumn<int, int>>>(columns),
                    new SelectionModel<int>(SelectionMode.Single),
                    GridOptions(form == Form.GridEdit)
                )
                .Width(Width)
                .Height(Height);
        }
    }
}
