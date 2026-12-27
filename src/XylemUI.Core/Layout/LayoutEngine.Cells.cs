namespace XylemUI;

internal static partial class LayoutEngine
{
    // A row of a table whose columns are virtualized (design §13.1, "列の仮想化", the layout `LayoutAlgorithm.Cells`): its size as a
    // block's, with an automatic width of all the columns and an automatic height of its tallest cell; the k-th cell in column
    // host.ColumnAt(k), at the column's start and as wide as the column, as tall as the content box. A cell kept outside the columns'
    // range is neither measured nor laid out, as a list's kept row is not (design §3.4, "2 軸の仮想化の残り"). The widths are the table's, so a
    // cell's content does not widen its column; after the cells are placed, each is measured with its content's width for the column
    // that fits its content (VirtualColumns.MeasuredWidth), as the cells of Avalonia's TreeDataGrid report their measure to the
    // columns (Models/TreeDataGrid/ColumnList.cs lines 23 to 28 at 914572f).
    private static Size ComputeCells(UiTree tree, in LayoutStyle style, CellsHost host, NodeHandle firstChild, in LayoutInput input, bool commit)
    {
        VirtualColumns columns = host.Columns;
        OptionalSize parent = input.ParentSize;
        Edges paddingBorder = PaddingBorder(tree, in style, parent.Width);
        Size inset = paddingBorder.Sum();
        OptionalSize min = MinSize(in style, parent);
        OptionalSize max = MaxSize(in style, parent);
        OptionalSize styleSize = StyleSize(tree, in style, parent);
        OptionalSize clampedStyleSize = input.SizingMode == SizingMode.InherentSize ? styleSize.Clamp(min, max) : OptionalSize.None;
        OptionalSize known = input.KnownDimensions.Or(MinMaxDefinite(min, max)).Or(clampedStyleSize).AtLeast(inset);

        float width = known.Width;
        if (float.IsNaN(width))
        {
            width = Math.Max(Maybe.Clamp(inset.Width + columns.TotalValue, min.Width, max.Width), inset.Width);
        }

        float height = known.Height;
        if (float.IsNaN(height))
        {
            float tallest = 0;
            int k = 0;
            for (NodeHandle child = firstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling, k++)
            {
                ref readonly LayoutStyle s = ref tree.Nodes.GetRef(child).Layout.Style;
                int column = host.ColumnAt(k);
                if (s.Hidden || column >= columns.CountValue || host.IsKeptAt(k))
                {
                    continue;
                }

                Edges margin = EdgeInsets.ResolveOrZero(s.Margin, width - inset.Width);
                float cellWidth = Math.Max(0, columns.WidthValue(column) - margin.Horizontal);
                LayoutInput measure = CellInput(cellWidth, float.NaN, width - inset.Width, RequestedAxis.Vertical);
                tallest = Math.Max(tallest, LayoutChild(tree, child, in measure, commit: false).Height + margin.Vertical);
            }

            height = Math.Max(Maybe.Clamp(inset.Height + tallest, min.Height, max.Height), inset.Height);
        }

        var size = new Size(width, height);
        if (!commit)
        {
            return size;
        }

        float innerWidth = width - inset.Width;
        host.ContentLeft = paddingBorder.Left;
        float innerHeight = height - inset.Height;

        // The k-th cell's measure is noted at k, as the k-th cell is the column ColumnAt(k). A hidden cell measures 0, as a hidden
        // element's desired size is (the owner's decision of Issue #1095); a cell past the last column, or kept outside the range,
        // notes not a number.
        int cell = 0;
        for (NodeHandle child = firstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            ref readonly LayoutStyle s = ref tree.Nodes.GetRef(child).Layout.Style;
            int at = host.ColumnAt(cell);
            if (s.Hidden || at >= columns.CountValue || host.IsKeptAt(cell))
            {
                HideSubtree(tree, child);
                host.Measured(cell, s.Hidden && at < columns.CountValue && !host.IsKeptAt(cell) ? 0 : float.NaN);
                cell++;
                continue;
            }

            Edges margin = EdgeInsets.ResolveOrZero(s.Margin, innerWidth);
            float cellWidth = Math.Max(0, columns.WidthValue(at) - margin.Horizontal);
            float cellHeight = Math.Max(0, innerHeight - margin.Vertical);
            LayoutInput laid = CellInput(cellWidth, cellHeight, innerWidth, RequestedAxis.Both);
            _ = LayoutChild(tree, child, in laid, commit: true);
            Place(tree, child, paddingBorder.Left + columns.PositionValue(at) + margin.Left, paddingBorder.Top + margin.Top);

            LayoutInput content = CellInput(float.NaN, cellHeight, innerWidth, RequestedAxis.Horizontal);
            host.Measured(cell++, LayoutChild(tree, child, in content, commit: false).Width + margin.Horizontal);
        }

        host.MeasuredCount(cell);
        return size;
    }

    // What a cell is given: its column's width, and the row's height when it is known; its content's size where a length is not a
    // number.
    private static LayoutInput CellInput(float width, float height, float rowWidth, RequestedAxis axis) =>
        new(
            new OptionalSize(width, height),
            KnownWidthIsDefinite: !float.IsNaN(width),
            KnownHeightIsDefinite: !float.IsNaN(height),
            new OptionalSize(rowWidth, float.NaN),
            new AvailableSize(
                float.IsNaN(width) ? AvailableSpace.MaxContent : AvailableSpace.Definite(width),
                float.IsNaN(height) ? AvailableSpace.MaxContent : AvailableSpace.Definite(height)
            ),
            SizingMode.InherentSize,
            axis
        );
}
