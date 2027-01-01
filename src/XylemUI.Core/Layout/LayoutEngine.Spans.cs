namespace XylemUI;

internal static partial class LayoutEngine
{
    // A strip of spans (design §3.4, "列をまたぐ項目", the layout `LayoutAlgorithm.Spans`): its size as a block's, with an automatic
    // width to where the last item ends and an automatic height of its tallest item made; the k-th child at the start of the item
    // host.IndexAt(k) and as wide as its length, its margins inside them, at the top of the content box, its height its own layout's
    // (the item's margin and height, the design's words). An item kept outside the range is neither measured nor laid out, as a
    // list's kept row is not (design §3.4, "2 軸の仮想化の残り").
    private static Size ComputeSpans(UiTree tree, in LayoutStyle style, SpansHost host, NodeHandle firstChild, in LayoutInput input, bool commit)
    {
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
            width = Math.Max(Maybe.Clamp(inset.Width + host.ContentEnd, min.Width, max.Width), inset.Width);
        }

        float innerWidth = width - inset.Width;
        float height = known.Height;
        if (float.IsNaN(height))
        {
            float tallest = 0;
            int k = 0;
            for (NodeHandle child = firstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling, k++)
            {
                if (LaysOutSpan(tree, host, child, k, innerWidth, out float itemWidth, out Edges margin))
                {
                    LayoutInput measure = CellInput(itemWidth, float.NaN, innerWidth, RequestedAxis.Vertical);
                    tallest = Math.Max(tallest, LayoutChild(tree, child, in measure, commit: false).Height + margin.Vertical);
                }
            }

            height = Math.Max(Maybe.Clamp(inset.Height + tallest, min.Height, max.Height), inset.Height);
        }

        var size = new Size(width, height);
        if (!commit)
        {
            return size;
        }

        host.ContentLeft = paddingBorder.Left;
        int cell = 0;
        for (NodeHandle child = firstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling, cell++)
        {
            if (!LaysOutSpan(tree, host, child, cell, innerWidth, out float itemWidth, out Edges margin))
            {
                HideSubtree(tree, child);
                continue;
            }

            LayoutInput laid = CellInput(itemWidth, float.NaN, innerWidth, RequestedAxis.Both);
            _ = LayoutChild(tree, child, in laid, commit: true);
            int index = host.IndexAt(cell);
            Place(tree, child, paddingBorder.Left + host.StartOf(index) + margin.Left, paddingBorder.Top + margin.Top);
        }

        return size;
    }

    // Whether the strip's k-th child is laid out: not hidden, an item, and not kept outside the range; with the width its item gives
    // it, its margins taken off, and its margins.
    private static bool LaysOutSpan(UiTree tree, SpansHost host, NodeHandle child, int k, float innerWidth, out float width, out Edges margin)
    {
        ref readonly LayoutStyle s = ref tree.Nodes.GetRef(child).Layout.Style;
        int index = host.IndexAt(k);
        if (s.Hidden || index == int.MaxValue || host.IsKeptAt(k))
        {
            (width, margin) = (0, default);
            return false;
        }

        margin = EdgeInsets.ResolveOrZero(s.Margin, innerWidth);
        width = Math.Max(0, host.LengthOf(index) - margin.Horizontal);
        return true;
    }
}
