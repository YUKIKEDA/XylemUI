using System.Runtime.CompilerServices;

namespace XylemUI;

internal static partial class LayoutEngine
{
    // A virtualized list's box (design §3.4, "The shape of P02e", the layout `LayoutAlgorithm.Virtual`): its size as a block's, with
    // an automatic length along the axis that scrolls taken from all the rows, measured or estimated; its rows laid out across the
    // content box (or as long across as their content asks, when that is longer and the box also scrolls across), each as long as its
    // content, and placed at the position its index has, after the gaps of the rows before it. Only the rows the list lays out are
    // laid out; a row it keeps outside the range keeps its last box. Flutter's SliverList gives its
    // children the cross axis as a tight constraint (rendering/sliver_list.dart line 56, sliver.dart lines 492 to 500).
    private static Size ComputeVirtual(
        UiTree tree,
        NodeHandle handle,
        in LayoutStyle style,
        VirtualProps props,
        NodeHandle firstChild,
        in LayoutInput input,
        bool commit
    )
    {
        IVirtualHost? host = tree.VirtualHostOf(handle);
        bool horizontal = props.Horizontal;
        OptionalSize parent = input.ParentSize;
        Edges paddingBorder = PaddingBorder(tree, in style, parent.Width);
        Size inset = paddingBorder.Sum();
        Edges content = style.HasScrollbarGutter ? WithGutter(paddingBorder, in style) : paddingBorder;
        Size contentInset = content.Sum();
        OptionalSize min = MinSize(in style, parent);
        OptionalSize max = MaxSize(in style, parent);
        OptionalSize styleSize = StyleSize(tree, in style, parent);
        OptionalSize clampedStyleSize = input.SizingMode == SizingMode.InherentSize ? styleSize.Clamp(min, max) : OptionalSize.None;
        OptionalSize known = input.KnownDimensions.Or(MinMaxDefinite(min, max)).Or(clampedStyleSize).AtLeast(inset);

        // Across: the size given, the available size, or the widest row laid out with its content's size.
        float cross = horizontal ? known.Height : known.Width;
        float crossInset = horizontal ? contentInset.Height : contentInset.Width;
        if (float.IsNaN(cross))
        {
            AvailableSpace available = horizontal ? input.Available.Height : input.Available.Width;
            cross = available.IsDefinite ? available.Value : WidestRow(tree, host, firstChild, horizontal) + crossInset;
            cross = Math.Max(
                Maybe.Clamp(cross, horizontal ? min.Height : min.Width, horizontal ? max.Height : max.Width),
                horizontal ? inset.Height : inset.Width
            );
        }

        float innerCross = Math.Max(0, cross - crossInset);
        float innerMainBasis = horizontal ? known.Width - contentInset.Width : known.Height - contentInset.Height;
        Edges padding = EdgeInsets.ResolveOrZero(style.Padding, parent.Width);
        Edges border = BorderOf(tree, in style, parent.Width);
        float gap = props.Gap.ResolveOrZero(Maybe.Or(innerMainBasis, 0));
        host?.BeginLayout(gap, horizontal ? padding.Left : padding.Top, horizontal ? padding.Right : padding.Bottom, innerMainBasis);
        TileLines? tiles = host?.Tiles;
        tiles?.Begin(innerCross);

        float mainInset = horizontal ? contentInset.Width : contentInset.Height;
        float main = horizontal ? known.Width : known.Height;
        if (float.IsNaN(main))
        {
            // The length used here includes the estimates of the rows not measured yet: the layout that measures them tells whether
            // they changed it (design §3.4, "フレームの中の段", Issue #1188's item 5a).
            if (host is not null)
            {
                host.SizedByContent = true;
            }

            main = mainInset + (host?.ContentLength() ?? 0);
            main = Math.Max(
                Maybe.Clamp(main, horizontal ? min.Width : min.Height, horizontal ? max.Width : max.Height),
                horizontal ? inset.Width : inset.Height
            );
        }

        Size size = horizontal ? new Size(main, cross) : new Size(cross, main);
        if (!commit || host is null)
        {
            return size;
        }

        // The rows first, so that the lengths the positions add up are this layout's; then each at its position.
        float? fixedExtent = host.FixedExtent;
        float lengthBefore = host.ContentLength();

        // Half a pixel for the box's rounding. A list longer than its box asks nothing more while no list is as long as its rows.
        bool asLong = main + 0.5f >= mainInset + lengthBefore;
        if (asLong || tree.HasUnlimitedLists)
        {
            host.NoteLength(asLong && !tree.IsLengthGiven(handle, horizontal));
        }

        // A box that also scrolls across gives each row its content's length across when it is longer than the content box's, and
        // scrolls across as far as the widest row laid out (design §3.4, "行 B4 で広げること", row B4's round 1, question 15).
        bool crossScrolls = (horizontal ? style.OverflowY : style.OverflowX) >= Overflow.Hidden;
        float widest = 0;
        float startMain = horizontal ? border.Left + padding.Left : border.Top + padding.Top;
        float startCross = horizontal ? content.Top : content.Left;

        // A row's margins are a share of the list's content box's width, as CSS's are of the containing block's, also across a
        // horizontal list (design §3.3, "%"; Issue #1188).
        float width = horizontal ? Math.Max(0, main - mainInset) : innerCross;
        if (tiles is not null)
        {
            widest = LayOutTiles(tree, host, tiles, firstChild, horizontal, innerCross, width, startMain, startCross);
        }
        else
        {
            LayOutRows(
                tree,
                host,
                firstChild,
                horizontal,
                innerCross,
                width,
                fixedExtent,
                crossScrolls,
                startMain,
                startCross,
                Math.Max(0, main - mainInset),
                ref widest
            );
        }

        // A box whose length this pass took from its content compares its content length before and after the rows are measured, in
        // this run, under the same gap and size across: a run that measured the box may have resolved a gap in percent as 0, and
        // compared with it, the lengths never agreed (PR #1724's review). It does not compare its own length: a box a flex container
        // shrank is always shorter than its content, but its content's length stops changing once its rows are measured.
        if (host.SizedByContent && host.ContentLength() != lengthBefore)
        {
            host.LengthChanged = true;
        }

        // The columns of the rows count their positions from the content box's start (the owner's decision of Issue #1095). A box
        // that becomes a horizontal list keeps the last value: only the columns of a vertical list read it.
        if (!horizontal && tree.ScrollStateOf(handle) is { } scroll)
        {
            scroll.RowsStartX = padding.Left;
        }

        NodeHandle overlay = host.Overlay;
        if (!overlay.IsNone && tree.Nodes.IsAlive(overlay))
        {
            LayOutOverlay(tree, overlay, size, in style, parent.Width);
        }

        if (style.IsScrollContainer)
        {
            LayOutPinned(tree, host, firstChild, size, in style, parent.Width);
        }

        // The box's scrollable overflow is its list's end, written where the range's walk reads it: the memo, and for a box with no
        // row, which the walk takes for a leaf, the leaf's content edges.
        float end = host.ScrollableEnd();
        float crossEnd = crossScrolls ? (horizontal ? padding.Top + widest + padding.Bottom : padding.Left + widest + padding.Right) : 0;
        (float right, float bottom) = horizontal ? (end, crossEnd) : (crossEnd, end);
        ref OverflowMemo memo = ref tree.OverflowOf(handle);
        memo.Right = right;
        memo.Bottom = bottom;
        memo.Known = true;
        ref MeasureCache cache = ref tree.MeasuresOf(handle);
        cache.ContentRight = right;
        cache.ContentBottom = bottom;
        tree.Nodes.GetRef(handle).Layout.ContentOverflows = true;
        return size;
    }

    // The rows of a list: each laid out across the content box (or as long as its content asks, in a box that also scrolls across)
    // and measured along the axis, then placed at the position its index has, after the space a list that keeps to its bottom leaves
    // over rows shorter than the content box.
    private static void LayOutRows(
        UiTree tree,
        IVirtualHost host,
        NodeHandle firstChild,
        bool horizontal,
        float innerCross,
        float width,
        float? fixedExtent,
        bool crossScrolls,
        float startMain,
        float startCross,
        float content,
        ref float widest
    )
    {
        bool given = host.GivesExtents;
        for (NodeHandle child = firstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            if (!host.LaysOut(child, out int index))
            {
                continue;
            }

            Edges margin = EdgeInsets.ResolveOrZero(tree.Nodes.GetRef(child).Layout.Style.Margin, width);
            float marginCross = horizontal ? margin.Vertical : margin.Horizontal;
            float marginMain = horizontal ? margin.Horizontal : margin.Vertical;
            float rowCross = Math.Max(0, innerCross - marginCross);
            float? extent = given ? host.LengthOf(index) : fixedExtent;
            float rowMain = extent is { } length ? Math.Max(0, length - marginMain) : float.NaN;
            if (crossScrolls)
            {
                rowCross = Math.Max(rowCross, WantedCross(tree, child, horizontal, rowMain));
            }

            Limit(tree, child, horizontal, innerCross, ref rowCross, ref rowMain);
            if (crossScrolls)
            {
                widest = Math.Max(widest, rowCross + marginCross);
            }

            LayoutInput rowInput = RowInput(horizontal, rowCross, rowMain, innerCross);
            Size laid = LayoutChild(tree, child, in rowInput, commit: true);
            host.Measured(index, (horizontal ? laid.Width : laid.Height) + marginMain);
        }

        host.SetContent(content);
        for (NodeHandle child = firstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            if (!host.LaysOut(child, out int index))
            {
                continue;
            }

            Edges margin = EdgeInsets.ResolveOrZero(tree.Nodes.GetRef(child).Layout.Style.Margin, width);
            float position = startMain + host.PositionOf(index);
            if (horizontal)
            {
                Place(tree, child, position + margin.Left, startCross + margin.Top);
            }
            else
            {
                Place(tree, child, startCross + margin.Left, position + margin.Top);
            }
        }
    }

    // The rows of a grid of tiles (design §3.4, "タイルの格子"): a tile laid out at the lengths the grid gives it, margins inside them,
    // not measured; an item that takes a line laid out across the content box and measured along the axis, as a row of a list. Then
    // each at its line's position and its place across. Returns the length across the lines take, for a box that also scrolls
    // across. Out of ComputeVirtual, so that a list of rows keeps its code.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static float LayOutTiles(
        UiTree tree,
        IVirtualHost host,
        TileLines tiles,
        NodeHandle firstChild,
        bool horizontal,
        float innerCross,
        float width,
        float startMain,
        float startCross
    )
    {
        tiles.SetOrigin(startMain, startCross);
        for (NodeHandle child = firstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            if (!host.LaysOut(child, out int index))
            {
                continue;
            }

            Edges margin = EdgeInsets.ResolveOrZero(tree.Nodes.GetRef(child).Layout.Style.Margin, width);
            float marginCross = horizontal ? margin.Vertical : margin.Horizontal;
            float marginMain = horizontal ? margin.Horizontal : margin.Vertical;
            bool full = tiles.FullCount > 0 && tiles.IsFull(index);
            float cross = Math.Max(0, (full ? innerCross : tiles.TileCross) - marginCross);
            float main = full ? float.NaN : Math.Max(0, tiles.TileMain - marginMain);
            Limit(tree, child, horizontal, innerCross, ref cross, ref main);
            LayoutInput rowInput = RowInput(horizontal, cross, main, innerCross);
            Size laid = LayoutChild(tree, child, in rowInput, commit: true);
            if (full)
            {
                host.Measured(index, (horizontal ? laid.Width : laid.Height) + marginMain);
            }
        }

        for (NodeHandle child = firstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            if (!host.LaysOut(child, out int index))
            {
                continue;
            }

            Edges margin = EdgeInsets.ResolveOrZero(tree.Nodes.GetRef(child).Layout.Style.Margin, width);
            float position = startMain + host.PositionOf(index);
            float across = startCross + tiles.CrossOf(index, out _);
            if (horizontal)
            {
                Place(tree, child, position + margin.Left, across + margin.Top);
            }
            else
            {
                Place(tree, child, across + margin.Left, position + margin.Top);
            }
        }

        return Math.Max(innerCross, tiles.LineCross);
    }

    // A row's or a tile's lengths that the list gives it, kept to the row's own minimum and maximum, the minimum winning (design
    // §3.4, "行の並べ方"; the owner's decision of 2026-12-23): a percent reads the content box across, and is unknown along the axis
    // that scrolls; a sizing keyword measures the row as a block child's does. A row with none of them keeps the lengths, and
    // reads no more than its style.
    private static void Limit(UiTree tree, NodeHandle child, bool horizontal, float innerCross, ref float cross, ref float main)
    {
        ref readonly LayoutState layout = ref tree.Nodes.GetRef(child).Layout;
        ref readonly LayoutStyle style = ref layout.Style;
        if (!layout.HasKeywordLimits && style.MinWidth.IsAuto && style.MaxWidth.IsAuto && style.MinHeight.IsAuto && style.MaxHeight.IsAuto)
        {
            return;
        }

        OptionalSize parent = horizontal ? new OptionalSize(float.NaN, innerCross) : new OptionalSize(innerCross, float.NaN);
        OptionalSize min = MinSize(in style, parent);
        OptionalSize max = MaxSize(in style, parent);
        if (layout.HasKeywordLimits)
        {
            // The limits are copied out of the style first: no ref into the arena is held across the measuring runs (design §2.5).
            KeywordLimits limits = KeywordLimits.Of(in style);
            OptionalSize size = StyleSize(tree, in style, parent);
            Size stretch = horizontal ? new Size(float.NaN, cross) : new Size(cross, float.NaN);
            ResolveKeywordLimits(tree, child, limits, size, parent, stretch, heightIsFlexMain: false, heightStretched: horizontal, ref min, ref max);
        }

        cross = Maybe.Clamp(cross, min.Cross(horizontal), max.Cross(horizontal));
        if (!float.IsNaN(main))
        {
            main = Maybe.Clamp(main, min.Main(horizontal), max.Main(horizontal));
        }
    }

    // The node the box holds over its rows (IVirtualHost.Overlay): positioned absolutely in the padding box, its static position at
    // the padding box's start; hidden, it and its subtree get empty rectangles. Out of ComputeVirtual, which every list runs.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void LayOutOverlay(UiTree tree, NodeHandle overlay, Size size, in LayoutStyle style, float parentWidth)
    {
        ref readonly LayoutStyle s = ref tree.Nodes.GetRef(overlay).Layout.Style;
        if (s.Hidden)
        {
            HideSubtree(tree, overlay);
            return;
        }

        Edges border = WithGutter(BorderOf(tree, in style, parentWidth), in style);
        var x = new StaticPosition(new StaticArea(border.Left, border.Left), StaticEdge.Start, Safe: false);
        var y = new StaticPosition(new StaticArea(border.Top, border.Top), StaticEdge.Start, Safe: false);
        LayOutAbsoluteChild(tree, overlay, in s, size, border, x, y);
    }

    // The box's pinned children (LayoutStyle.Pinned), such as its scroll bars: positioned absolutely against the inner border edge,
    // as a block's are (LayoutEngine.Positioned.cs), since the rows' layout skips every child that is not a row. A hidden one and its
    // subtree get empty rectangles. Out of ComputeVirtual, which every list runs.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void LayOutPinned(UiTree tree, IVirtualHost host, NodeHandle firstChild, Size size, in LayoutStyle style, float parentWidth)
    {
        Edges frame = BorderOf(tree, in style, parentWidth);
        for (NodeHandle child = firstChild; !child.IsNone; )
        {
            ref UiNode c = ref tree.Nodes.GetRef(child);
            NodeHandle next = c.NextSibling;
            ref readonly LayoutStyle s = ref c.Layout.Style;
            if (s.Pinned && s.Position == Position.Absolute && !host.LaysOut(child, out _))
            {
                if (s.Hidden)
                {
                    HideSubtree(tree, child);
                }
                else
                {
                    LayOutAbsoluteChild(tree, child, in s, size, frame, PinnedStatic(frame.Left), PinnedStatic(frame.Top));
                }
            }

            child = next;
        }
    }

    // What a row is given: its size across, fixed, and along the axis that scrolls the fixed extent's or its content's.
    private static LayoutInput RowInput(bool horizontal, float cross, float main, float innerCross)
    {
        AvailableSpace along = float.IsNaN(main) ? AvailableSpace.MaxContent : AvailableSpace.Definite(main);
        return horizontal
            ? new LayoutInput(
                new OptionalSize(main, cross),
                KnownWidthIsDefinite: !float.IsNaN(main),
                KnownHeightIsDefinite: true,
                new OptionalSize(float.NaN, innerCross),
                new AvailableSize(along, AvailableSpace.Definite(cross)),
                SizingMode.InherentSize,
                RequestedAxis.Both
            )
            : new LayoutInput(
                new OptionalSize(cross, main),
                KnownWidthIsDefinite: true,
                KnownHeightIsDefinite: !float.IsNaN(main),
                new OptionalSize(innerCross, float.NaN),
                new AvailableSize(AvailableSpace.Definite(cross), along),
                SizingMode.InherentSize,
                RequestedAxis.Both
            );
    }

    // The length across a row's content asks for, its border box's with no margin: what the row measures to with its content's
    // size across, and along the axis the fixed extent, when the list has one. The layout's cache keeps the measure, so that a row
    // that did not change is not measured again.
    private static float WantedCross(UiTree tree, NodeHandle row, bool horizontal, float main)
    {
        var measure = new LayoutInput(
            horizontal ? new OptionalSize(main, float.NaN) : new OptionalSize(float.NaN, main),
            KnownWidthIsDefinite: horizontal && !float.IsNaN(main),
            KnownHeightIsDefinite: !horizontal && !float.IsNaN(main),
            OptionalSize.None,
            AvailableSize.MaxContent,
            SizingMode.InherentSize,
            horizontal ? RequestedAxis.Vertical : RequestedAxis.Horizontal
        );
        Size measured = LayoutChild(tree, row, in measure, commit: false);
        return horizontal ? measured.Height : measured.Width;
    }

    /// <summary>
    /// Measures the width a node's content asks for, before the layout pass: a picker's column takes the width of its widest item.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="node">The node.</param>
    /// <returns>The width of its border box, in logical pixels.</returns>
    internal static float MaxContentWidth(UiTree tree, NodeHandle node)
    {
        var measure = new LayoutInput(
            OptionalSize.None,
            KnownWidthIsDefinite: false,
            KnownHeightIsDefinite: false,
            OptionalSize.None,
            AvailableSize.MaxContent,
            SizingMode.InherentSize,
            RequestedAxis.Horizontal
        );
        tree.LayoutScale = tree.WindowOf(node).Scale;
        return LayoutChild(tree, node, in measure, commit: false).Width;
    }

    // The widest of the rows laid out, measured with their content's size, margins included: the size across of a box that is given
    // none.
    private static float WidestRow(UiTree tree, IVirtualHost? host, NodeHandle firstChild, bool horizontal)
    {
        if (host is null)
        {
            return 0;
        }

        float widest = 0;
        var measure = new LayoutInput(
            OptionalSize.None,
            KnownWidthIsDefinite: false,
            KnownHeightIsDefinite: false,
            OptionalSize.None,
            AvailableSize.MaxContent,
            SizingMode.InherentSize,
            horizontal ? RequestedAxis.Vertical : RequestedAxis.Horizontal
        );
        for (NodeHandle child = firstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            if (!host.LaysOut(child, out _))
            {
                continue;
            }

            Edges margin = EdgeInsets.ResolveOrZero(tree.Nodes.GetRef(child).Layout.Style.Margin, float.NaN);
            Size measured = LayoutChild(tree, child, in measure, commit: false);
            widest = Math.Max(widest, horizontal ? measured.Height + margin.Vertical : measured.Width + margin.Horizontal);
        }

        return widest;
    }
}
