using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

internal static partial class LayoutEngine
{
    // Row L2 (design §3.2): the children that are not in a container's flow. An absolutely positioned child is laid out after
    // the flow against its parent, which is always its containing block here (Flutter's Stack, Avalonia's Canvas, and Taffy
    // 0.9.0, which GPUI uses; the fixtures put `position: relative` on every box, so CSS's nearest positioned ancestor is the
    // parent there too). Its size and place follow CSS Position 3 as the oof.rs of the Taffy clone, which made the fixtures,
    // does: the inset-modified containing block, the stretch-fit size, and a static position where both insets are auto. A
    // hidden child and its subtree get empty rectangles.

    // Lays out the absolutely positioned children of a flex container and hides its hidden ones, after the final layout of its
    // items. The static position of each axis is the content box, aligned as the container would align the child along the
    // main axis (`justify-content`) and across it (`align-self`, with `stretch` as the start: CSS Flexbox §4.1).
    private static void LayOutFlexOutOfFlowChildren(
        UiTree tree,
        NodeHandle firstChild,
        in LayoutStyle style,
        Size containerSize,
        in FlexConstants constants,
        float parentWidth
    )
    {
        bool row = constants.Row;
        bool scrolls = style.IsScrollContainer;
        Edges frame = BorderOf(tree, in style, parentWidth);
        Edges border = WithGutter(frame, in style);
        Edges inset = constants.RightToLeft ? Mirrored(constants.Inset) : constants.Inset;
        float mainSize = row ? containerSize.Width : containerSize.Height;
        float crossSize = row ? containerSize.Height : containerSize.Width;
        var mainArea = new StaticArea(inset.MainStart(row), mainSize - (row ? inset.Right : inset.Bottom));
        var crossArea = new StaticArea(inset.CrossStart(row), crossSize - (row ? inset.Bottom : inset.Right));
        bool mainReversed = constants.Reverse;
        bool crossReversed = constants.WrapReverse;

        // `start` and `end` follow the writing direction, not a reversed flex direction; `flex-start`, `flex-end`, and the
        // fallbacks of the distributions follow the flex direction. Chrome applies no `safe` fallback along the main axis.
        StaticEdge mainEdge = constants.JustifyContent.Keyword switch
        {
            AlignContentKeyword.Start => StaticEdge.Start,
            AlignContentKeyword.End => StaticEdge.End,
            AlignContentKeyword.SpaceEvenly or AlignContentKeyword.SpaceAround or AlignContentKeyword.Center => StaticEdge.Center,
            AlignContentKeyword.FlexEnd => mainReversed ? StaticEdge.Start : StaticEdge.End,
            _ => mainReversed ? StaticEdge.End : StaticEdge.Start,
        };
        var mainStatic = new StaticPosition(mainArea, mainEdge, Safe: false);
        for (NodeHandle child = firstChild; !child.IsNone; )
        {
            ref UiNode c = ref tree.Nodes.GetRef(child);
            NodeHandle next = c.NextSibling;
            ref readonly LayoutStyle s = ref c.Layout.Style;
            if (s.Hidden)
            {
                HideSubtree(tree, child);
            }
            else if (s.Position == Position.Absolute && s.Pinned && scrolls)
            {
                LayOutAbsoluteChild(tree, child, in s, containerSize, frame, PinnedStaticX(frame, containerSize), PinnedStaticY(frame));
            }
            else if (s.Position == Position.Absolute)
            {
                ItemAlignment alignSelf = (s.AlignSelf ?? constants.AlignItems).Resolve(!row && s.RightToLeft != constants.RightToLeft);
                AlignItemsKeyword keyword = alignSelf.Keyword == AlignItemsKeyword.Normal ? AlignItemsKeyword.Stretch : alignSelf.Keyword;
                var crossStatic = new StaticPosition(crossArea, FlexCrossEdge(keyword, crossReversed), alignSelf.Safe);
                LayOutAbsoluteChild(tree, child, in s, containerSize, border, row ? mainStatic : crossStatic, row ? crossStatic : mainStatic);
            }

            child = next;
        }
    }

    // Returns a value indicating whether the root is absolutely positioned in a viewport of definite size: then the viewport is
    // its containing block (Taffy's compute_root_layout); in a viewport of content size the root is laid out in the flow.
    private static bool IsAbsoluteRootIn(UiTree tree, NodeHandle root, in LayoutInput input) =>
        tree.Nodes.GetRef(root).Layout.Style.Position == Position.Absolute && input.ParentSize.IsComplete;

    // Lays out an absolutely positioned root against the viewport, with its static position at the viewport's origin, or at its right
    // end for a right-to-left root, whose own direction stands in for the viewport's (Taffy's compute_root_layout).
    private static void LayOutAbsoluteRoot(UiTree tree, NodeHandle root, Size viewport)
    {
        LayoutStyle style = tree.Nodes.GetRef(root).Layout.Style;
        LayOutAbsoluteChild(tree, root, in style, viewport, default, PinnedStaticX(default, viewport), PinnedStaticY(default));
    }

    // The static position of a scroll container's pinned child on one axis (LayoutStyle.Pinned): the start of the inner border
    // edge, in a flex container, a block, and a grid alike, since the child is placed against that edge and not in the content
    // (design §13.1, "The scroll group"). Across, the area goes on to the other edge, where a right-to-left container starts.
    private static StaticPosition PinnedStaticX(Edges border, Size containerSize) =>
        new(new StaticArea(border.Left, containerSize.Width - border.Right), StaticEdge.Start, Safe: false);

    private static StaticPosition PinnedStaticY(Edges border) => new(new StaticArea(border.Top, border.Top), StaticEdge.Start, Safe: false);

    // The edge of the content box that `align-self` takes an absolutely positioned flex child to.
    private static StaticEdge FlexCrossEdge(AlignItemsKeyword keyword, bool reversed) =>
        keyword switch
        {
            AlignItemsKeyword.Start or AlignItemsKeyword.Baseline => StaticEdge.Start,
            AlignItemsKeyword.End => StaticEdge.End,
            AlignItemsKeyword.Center => StaticEdge.Center,
            AlignItemsKeyword.FlexEnd => reversed ? StaticEdge.Start : StaticEdge.End,
            _ => reversed ? StaticEdge.End : StaticEdge.Start,
        };

    // Lays out the absolutely positioned children of a block and hides its hidden ones, after the flow. The static position is
    // the content box across (aligned by `justify-self`, else the block's `justify-items`) and a line where the child would have
    // started in the flow down (aligned by `align-self`, `normal` by default), moved with the flow by `align-content`.
    // Whether a child takes part in the flow: one that is neither hidden nor placed by its inset.
    private static bool HasInFlowChild(UiTree tree, NodeHandle firstChild)
    {
        for (NodeHandle child = firstChild; !child.IsNone; )
        {
            ref UiNode c = ref tree.Nodes.GetRef(child);
            if (!c.Layout.Style.Hidden && c.Layout.Style.Position != Position.Absolute)
            {
                return true;
            }

            child = c.NextSibling;
        }

        return false;
    }

    // The children of a measured leaf, all out of the flow, placed against its box as a block's are.
    private static void LayOutLeafOutOfFlowChildren(UiTree tree, NodeHandle firstChild, in LayoutStyle style, Size outerSize, float parentWidth)
    {
        Edges inset = WithGutter(PaddingBorder(tree, in style, parentWidth), in style);
        BlockProps props = style.Algorithm is LayoutAlgorithm.Block block ? block.Props : default;
        LayOutBlockOutOfFlowChildren(tree, firstChild, in style, props, outerSize, inset, parentWidth, 0);
    }

    private static void LayOutBlockOutOfFlowChildren(
        UiTree tree,
        NodeHandle firstChild,
        in LayoutStyle style,
        BlockProps props,
        Size outerSize,
        Edges inset,
        float parentWidth,
        float alignOffset
    )
    {
        bool scrolls = style.IsScrollContainer;
        Edges frame = BorderOf(tree, in style, parentWidth);
        Edges border = WithGutter(frame, in style);
        float innerWidth = Math.Max(0, outerSize.Width - inset.Horizontal);
        var inlineArea = new StaticArea(inset.Left, outerSize.Width - inset.Right);
        float staticY = inset.Top;
        for (NodeHandle child = firstChild; !child.IsNone; )
        {
            ref UiNode c = ref tree.Nodes.GetRef(child);
            NodeHandle next = c.NextSibling;
            ref readonly LayoutStyle s = ref c.Layout.Style;
            if (s.Hidden)
            {
                HideSubtree(tree, child);
            }
            else if (s.Position != Position.Absolute)
            {
                // The flow ahead of the next static position, as LayOutBlockChildren stacked it (no margin collapsing).
                Edges flowMargin = EdgeInsets.ResolveOrZero(s.Margin, innerWidth);
                staticY += flowMargin.Top + c.Layout.Rect.Height + flowMargin.Bottom;
            }
            else if (s.Pinned && scrolls)
            {
                LayOutAbsoluteChild(tree, child, in s, outerSize, frame, PinnedStaticX(frame, outerSize), PinnedStaticY(frame));
            }
            else
            {
                ItemAlignment justify = (s.JustifySelf ?? props.JustifyItems).Resolve(s.RightToLeft != style.RightToLeft);
                ItemAlignment align = (s.AlignSelf ?? new ItemAlignment(AlignItemsKeyword.Normal)).Resolve(opposite: false);
                float y = staticY + alignOffset;
                LayOutAbsoluteChild(
                    tree,
                    child,
                    in s,
                    outerSize,
                    border,
                    StaticPosition.Of(justify, inlineArea),
                    StaticPosition.Of(align, new StaticArea(y, y))
                );
            }

            child = next;
        }
    }

    // Sizes and places one absolutely positioned child against its parent's padding box less the scrollbars' room (Taffy's
    // layout_oof_box, and block.rs's absolute_position_inset of the border and the scrollbar gutter), and lays it out. The
    // static positions are relative to the parent's border box; `border` holds the gutter at its right, or its left
    // (LayoutStyle.HasGutterAtLeft), and its bottom. The areas are from the left in either direction; the edges of the static
    // positions are the parent's start and end.
    //
    // A clean child placed last time with the same container size, border, and static positions keeps its size and place
    // (row L7): nothing else this reads can change without marking the child, as its style, its subtree, and its parent's direction
    // (UiTree.ResolveDirections) do. Flutter's
    // RenderObject.layout returns early the same way for a clean child under the same constraints, and Avalonia's
    // Layoutable.Arrange for a valid one in the same rectangle.
    private static void LayOutAbsoluteChild(
        UiTree tree,
        NodeHandle child,
        in LayoutStyle s,
        Size containerSize,
        Edges border,
        StaticPosition staticX,
        StaticPosition staticY
    )
    {
        ref UiNode node = ref tree.Nodes.GetRef(child);
        ref AbsoluteMemo memo = ref tree.MeasuresOf(child).Absolute;
        if (
            ((node.Dirty.SelfDirty | node.Dirty.SubtreeDirty) & DirtyFlags.Layout) == 0
            && node.Layout.WasLaidOut
            && memo.Matches(containerSize, border, staticX, staticY)
        )
        {
            // The last run measured the content, which marked it as read; the mark is set again, as measuring would.
            if (memo.ReadContent && !node.Parent.IsNone)
            {
                node.Layout.ContentReadGeneration = tree.Nodes.GetRef(node.Parent).Layout.CacheGeneration;
            }

            return;
        }

        PlaceAbsoluteChild(tree, child, in s, containerSize, border, staticX, staticY, out bool readContent);
        tree.MeasuresOf(child).Absolute = new AbsoluteMemo
        {
            Valid = true,
            ReadContent = readContent,
            ContainerSize = containerSize,
            Border = border,
            StaticX = staticX,
            StaticY = staticY,
        };
    }

    // LayOutAbsoluteChild's work for a child it cannot keep; readContent tells whether a run measured the child's content.
    private static void PlaceAbsoluteChild(
        UiTree tree,
        NodeHandle child,
        in LayoutStyle s,
        Size containerSize,
        Edges border,
        StaticPosition staticX,
        StaticPosition staticY,
        out bool readContent
    )
    {
        readContent = false;
        var area = new OptionalSize(containerSize.Width - border.Horizontal, containerSize.Height - border.Vertical);
        var margin = new Edges(
            s.Margin.Left.Resolve(area.Width),
            s.Margin.Top.Resolve(area.Width),
            s.Margin.Right.Resolve(area.Width),
            s.Margin.Bottom.Resolve(area.Width)
        );
        Size paddingBorder = PaddingBorder(tree, in s, area.Width).Sum();
        OptionalSize styleSize = StyleSize(tree, in s, area);
        OptionalSize min = MinSize(in s, area).Or(new OptionalSize(paddingBorder.Width, paddingBorder.Height)).AtLeast(paddingBorder);
        OptionalSize max = MaxSize(in s, area);
        OptionalSize known = styleSize.Clamp(min, max);
        var inset = new Edges(
            s.Inset.Left.Resolve(area.Width),
            s.Inset.Top.Resolve(area.Height),
            s.Inset.Right.Resolve(area.Width),
            s.Inset.Bottom.Resolve(area.Height)
        );
        Length widthStyle = s.WidthAt(tree.MainWindow.Scale);
        Length heightStyle = s.HeightAt(tree.MainWindow.Scale);
        float aspectRatio = s.AspectRatio;

        // In a right-to-left container the horizontal axis runs from the right edge of the area: its start is the right, and the place
        // found is mirrored back below.
        NodeHandle parent = tree.Nodes.GetRef(child).Parent;
        bool rightToLeft = tree.Nodes.GetRef(parent.IsNone ? child : parent).Layout.Style.RightToLeft;
        StaticPosition across = staticX.Minus(border.Left);
        if (rightToLeft)
        {
            across = across with { Area = across.Area.Mirrored(area.Width) };
        }

        // `auto` is `normal` for an absolutely positioned box: it does not follow the container's `*-items` here.
        var horizontal = new AbsoluteAxis(
            area.Width,
            rightToLeft ? inset.Right : inset.Left,
            rightToLeft ? inset.Left : inset.Right,
            rightToLeft ? margin.Right : margin.Left,
            rightToLeft ? margin.Left : margin.Right,
            across,
            AlignmentOf(s.JustifySelf?.Resolve(s.RightToLeft != rightToLeft)),
            s.JustifySelf?.Safe == true,
            isInline: true
        );
        var vertical = new AbsoluteAxis(
            area.Height,
            inset.Top,
            inset.Bottom,
            margin.Top,
            margin.Bottom,
            staticY.Minus(border.Top),
            AlignmentOf(s.AlignSelf?.Resolve(opposite: false)),
            s.AlignSelf?.Safe == true,
            isInline: false
        );
        var stretchFit = new Size(horizontal.StretchFitSize(), vertical.StretchFitSize());

        // Keyword limits stretch to the stretch-fit size (row L3). Nothing is measured before them here, so the style still
        // holds. A stretched box's children's percentages see its fixed limits only (Issue #1911).
        float percentHeight = float.NaN;
        if (tree.Nodes.GetRef(child).Layout.HasKeywordLimits)
        {
            readContent = true;

            // From the minimum before its floor of the padding and border, so that the aspect ratio fills an axis left auto.
            OptionalSize styleMin = MinSize(in s, area);
            var keywordLimits = KeywordLimits.Of(in s);
            bool heightStretched = float.IsNaN(styleSize.Height) && vertical.IsStretchSized;
            if (heightStretched && HasContentKeywordHeightLimit(keywordLimits))
            {
                percentHeight = Maybe.Clamp(stretchFit.Height, min.Height, max.Height);
            }

            ResolveKeywordLimits(
                tree,
                child,
                keywordLimits,
                styleSize,
                area,
                stretchFit,
                heightIsFlexMain: false,
                heightStretched,
                ref styleMin,
                ref max
            );
            min = styleMin.Or(new OptionalSize(paddingBorder.Width, paddingBorder.Height)).AtLeast(paddingBorder);
            known = styleSize.Clamp(min, max);
        }

        var available = new AvailableSize(
            AvailableSpace.Definite(Maybe.Clamp(stretchFit.Width, min.Width, max.Width)),
            AvailableSpace.Definite(Maybe.Clamp(stretchFit.Height, min.Height, max.Height))
        );

        // A sizing keyword in a size takes the place of the automatic size below (Taffy's layout_oof_box). The style is read
        // above: no ref into the arena is held across the measuring run (design §2.5).
        if (widthStyle.IsSizingKeyword || heightStyle.IsSizingKeyword)
        {
            readContent = true;
            known = ResolveAbsoluteKeywords(tree, child, known, widthStyle, heightStyle, area, inset, margin);
            known = WithAspectRatio(known, aspectRatio).Clamp(min, max);
        }

        // An automatic size is the stretch-fit size where both insets are set and the alignment stretches; the width first, so
        // that the aspect ratio gives the height (CSS Position 3 §5.1). An explicit `stretch` on both axes ignores the ratio.
        bool stretchWidth = float.IsNaN(known.Width) && horizontal.IsStretchSized;
        bool stretchHeight = float.IsNaN(known.Height) && vertical.IsStretchSized;
        bool bothExplicit = horizontal.Alignment == AbsoluteAlignment.Stretch && vertical.Alignment == AbsoluteAlignment.Stretch;
        float ratio = stretchWidth && stretchHeight && bothExplicit ? float.NaN : aspectRatio;
        if (stretchWidth)
        {
            known = WithAspectRatio(known with { Width = stretchFit.Width }, ratio).Clamp(min, max);
        }

        if (float.IsNaN(known.Height) && stretchHeight)
        {
            known = WithAspectRatio(known with { Height = stretchFit.Height }, ratio).Clamp(min, max);
        }

        // A height left to the content is the box's size but not a definite one for its own layout (CSS Sizing 3 §4.1): a
        // wrapping column of automatic height breaks its lines at its maximum, or not at all (CSS Flexbox §9.3; Chrome, Issue
        // #1333). A content keyword measures the content too. The width stays definite: the shrink-to-fit width is the one
        // the lines of a wrapping row break at.
        bool heightIsDefinite = !float.IsNaN(known.Height) && !(heightStyle.IsSizingKeyword && heightStyle.Kind != LengthKind.Stretch);
        OptionalSize sized = known;
        if (!known.IsComplete)
        {
            readContent = true;
            var measuring = new LayoutInput(known, true, true, area, available, SizingMode.ContentSize, RequestedAxis.Both);
            Size measured = LayoutChild(tree, child, in measuring, commit: false);
            sized = known.Or(new OptionalSize(measured.Width, measured.Height));
        }

        Size final = ToSize(sized.Clamp(min, max));
        var input = new LayoutInput(
            new OptionalSize(final.Width, final.Height),
            true,
            heightIsDefinite,
            area,
            available,
            SizingMode.ContentSize,
            RequestedAxis.Both,
            KnownHeightIsContentSize: !heightIsDefinite
        );
        _ = LayoutWithPercentHeight(tree, child, in input, heightIsDefinite ? percentHeight : float.NaN);
        (float marginStart, float marginEnd) = horizontal.ResolveMargins(final.Width);
        (float marginTop, float marginBottom) = vertical.ResolveMargins(final.Height);
        float fromStart = horizontal.Position(final.Width, marginStart, marginEnd);
        float x = (rightToLeft ? area.Width - fromStart - final.Width : fromStart) + border.Left;
        float y = vertical.Position(final.Height, marginTop, marginBottom) + border.Top;
        Place(tree, child, x, y);
    }

    // The sizes that sizing keywords give an absolutely positioned box where its size is not known: a content keyword is
    // measured, and stretch takes the containing block less the insets and margins (Taffy's
    // resolve_absolute_sizing_keywords). Two content keywords are measured in one run.
    private static OptionalSize ResolveAbsoluteKeywords(
        UiTree tree,
        NodeHandle child,
        OptionalSize known,
        Length width,
        Length height,
        OptionalSize area,
        Edges inset,
        Edges margin
    )
    {
        float stretchWidth = Math.Max(
            0,
            area.Width - Maybe.Or(inset.Left, 0) - Maybe.Or(inset.Right, 0) - Maybe.Or(margin.Left, 0) - Maybe.Or(margin.Right, 0)
        );
        float stretchHeight = Math.Max(
            0,
            area.Height - Maybe.Or(inset.Top, 0) - Maybe.Or(inset.Bottom, 0) - Maybe.Or(margin.Top, 0) - Maybe.Or(margin.Bottom, 0)
        );
        bool widthUnknown = float.IsNaN(known.Width);
        bool heightUnknown = float.IsNaN(known.Height);
        AvailableSpace? widthSpace = widthUnknown ? MeasureSpaceOf(width, stretchWidth) : null;
        AvailableSpace? heightSpace = heightUnknown ? MeasureSpaceOf(height, stretchHeight) : null;
        if (widthSpace is { } bothWidth && heightSpace is { } bothHeight)
        {
            var input = new LayoutInput(
                OptionalSize.None,
                true,
                true,
                area,
                new AvailableSize(bothWidth, bothHeight),
                SizingMode.ContentSize,
                RequestedAxis.Both
            );
            Size measured = LayoutChild(tree, child, in input, commit: false);
            return new OptionalSize(measured.Width, measured.Height);
        }

        if (widthUnknown && width.Kind == LengthKind.Stretch)
        {
            known = known with { Width = stretchWidth };
        }
        else if (widthSpace is { } widthOnly)
        {
            var available = new AvailableSize(widthOnly, AvailableSpace.Definite(stretchHeight));
            known = known with { Width = MeasureChild(tree, child, known, area, available, SizingMode.ContentSize, horizontal: true) };
        }

        if (heightUnknown && height.Kind == LengthKind.Stretch)
        {
            known = known with { Height = stretchHeight };
        }
        else if (heightSpace is { } heightOnly)
        {
            var available = new AvailableSize(AvailableSpace.Definite(Maybe.Or(known.Width, stretchWidth)), heightOnly);
            known = known with { Height = MeasureChild(tree, child, known, area, available, SizingMode.ContentSize, horizontal: false) };
        }

        return known;
    }

    private static AbsoluteAlignment AlignmentOf(ItemAlignment? alignment) =>
        (alignment?.Keyword ?? AlignItemsKeyword.Normal) switch
        {
            AlignItemsKeyword.Normal => AbsoluteAlignment.Normal,
            AlignItemsKeyword.Stretch => AbsoluteAlignment.Stretch,
            AlignItemsKeyword.Center => AbsoluteAlignment.Center,
            AlignItemsKeyword.End or AlignItemsKeyword.FlexEnd => AbsoluteAlignment.End,
            _ => AbsoluteAlignment.Start,
        };

    // Places a box of a size in a line by an edge.
    private static float AlignIn(StaticArea area, float size, StaticEdge edge) =>
        edge switch
        {
            StaticEdge.Start => area.Start,
            StaticEdge.End => area.End - size,
            _ => (area.Start + area.End - size) / 2,
        };

    // The shift of a relatively positioned child after its layout: its left inset, else minus its right; its top, else minus
    // its bottom. In a right-to-left container its right inset is the stronger one (CSS Position 3; Taffy's compute_root_layout). It
    // moves no other child.
    private static (float X, float Y) RelativeOffset(in LayoutStyle style, float basisWidth, float basisHeight, bool rightToLeft)
    {
        if (style.Position != Position.Relative)
        {
            return (0, 0);
        }

        EdgeInsets<LengthPercentageAuto> inset = style.Inset;
        float left = inset.Left.Resolve(basisWidth);
        float right = inset.Right.Resolve(basisWidth);
        float top = inset.Top.Resolve(basisHeight);
        float bottom = inset.Bottom.Resolve(basisHeight);
        float x = rightToLeft ? Maybe.Or(-right, Maybe.Or(left, 0)) : Maybe.Or(left, Maybe.Or(-right, 0));
        return (x, Maybe.Or(top, Maybe.Or(-bottom, 0)));
    }

    // A node out of the layout and its subtree: empty rectangles at the origin, no baseline, and nothing left to lay out. Their
    // last layouts no longer hold (WasLaidOut), so that a node shown again is laid out, not taken from its cache.
    //
    // A node already out of the layout and clean is left as it is, with its subtree: a change inside a hidden subtree marks
    // the path up to the hidden node, so a node without a mark has nothing new below it. Walking it all each time made a
    // sibling's change cost about 145 µs instead of 0.66 µs with 10,100 hidden nodes (PR #125's review); now the cost is the
    // same as with an empty hidden node (1.16 µs and 1.19 µs in a Release test).
    private static void HideSubtree(UiTree tree, NodeHandle handle)
    {
        ref UiNode node = ref tree.Nodes.GetRef(handle);
        if (!node.Layout.WasLaidOut && node.Layout.Rect == default && ((node.Dirty.SelfDirty | node.Dirty.SubtreeDirty) & DirtyFlags.Layout) == 0)
        {
            return;
        }

        if (node.Layout.Rect != default)
        {
            node.Layout.Rect = default;
            node.Layout.Border = default;
            OnRectChanged(tree, handle);
        }

        ref UiNode n = ref tree.Nodes.GetRef(handle);
        n.Layout.FirstBaseline = float.NaN;
        n.Layout.WasLaidOut = false;
        n.Layout.CachedComputedBoundary = false;
        n.BaselineChild = default;
        n.Dirty.SelfDirty &= ~DirtyFlags.Layout;
        n.Dirty.SubtreeDirty &= ~DirtyFlags.Layout;
        for (NodeHandle child = n.FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            HideSubtree(tree, child);
        }
    }

    // Returns a value indicating whether the node or an ancestor is hidden, by its style or by the box above it (design §13.1, "The
    // overflow"): its layout belongs to no flow.
    private static bool IsInHiddenSubtree(UiTree tree, NodeHandle handle)
    {
        for (NodeHandle current = handle; !current.IsNone; current = tree.Nodes.GetRef(current).Parent)
        {
            ref UiNode node = ref tree.Nodes.GetRef(current);
            if (node.Layout.Style.Hidden || node.OverflowHidden)
            {
                return true;
            }
        }

        return false;
    }

    // Returns a value indicating whether the node or an ancestor has a hidden style.
    private static bool IsInStyleHiddenSubtree(UiTree tree, NodeHandle handle)
    {
        for (NodeHandle current = handle; !current.IsNone; current = tree.Nodes.GetRef(current).Parent)
        {
            if (tree.Nodes.GetRef(current).Layout.Style.Hidden)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The edge of its static area by which a box whose insets are both auto is aligned in one axis.
    /// </summary>
    internal enum StaticEdge : byte
    {
        /// <summary>The box's start sits at the area's start.</summary>
        Start,

        /// <summary>The box is centered in the area.</summary>
        Center,

        /// <summary>The box's end sits at the area's end.</summary>
        End,
    }

    private enum AbsoluteAlignment : byte
    {
        Normal,
        Stretch,
        Start,
        Center,
        End,
    }

    /// <summary>
    /// The inputs an absolutely positioned child was placed with in its container's last layout run, and whether that run
    /// measured its content (row L7). They sit in the child's <see cref="MeasureCache"/>, so marking the child dirty drops them.
    /// </summary>
    internal struct AbsoluteMemo
    {
        /// <summary>
        /// A value indicating whether the memo holds the inputs of a run.
        /// </summary>
        public bool Valid;

        /// <summary>
        /// A value indicating whether the run measured the child's content.
        /// </summary>
        public bool ReadContent;

        /// <summary>
        /// The container's size the child was placed in.
        /// </summary>
        public Size ContainerSize;

        /// <summary>
        /// The container's border the child was placed in.
        /// </summary>
        public Edges Border;

        /// <summary>
        /// The child's static position on the horizontal axis.
        /// </summary>
        public StaticPosition StaticX;

        /// <summary>
        /// The child's static position on the vertical axis.
        /// </summary>
        public StaticPosition StaticY;

        /// <summary>
        /// Returns a value indicating whether the memo holds the inputs of a run and they are these. A NaN never matches, which
        /// only places the child again.
        /// </summary>
        /// <param name="containerSize">The container's size.</param>
        /// <param name="border">The container's border.</param>
        /// <param name="staticX">The child's static position on the horizontal axis.</param>
        /// <param name="staticY">The child's static position on the vertical axis.</param>
        /// <returns><see langword="true"/> when the inputs match; otherwise <see langword="false"/>.</returns>
        /// <remarks>
        /// The floats are compared with <c>==</c>: the generated equality of the record structs goes through
        /// <c>EqualityComparer&lt;float&gt;</c> and was not inlined, 19 % of the samples of a change in the absolute scene
        /// (NativeAOT profile). Inlined, the change takes 1.98 µs, and 2.22 µs without the attribute (layout-loop absolute change,
        /// alternated with main 12 times each).
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool Matches(Size containerSize, Edges border, StaticPosition staticX, StaticPosition staticY) =>
            Valid
            && ContainerSize.Width == containerSize.Width
            && ContainerSize.Height == containerSize.Height
            && Border.Left == border.Left
            && Border.Top == border.Top
            && Border.Right == border.Right
            && Border.Bottom == border.Bottom
            && Same(StaticX, staticX)
            && Same(StaticY, staticY);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool Same(StaticPosition a, StaticPosition b) =>
            a.Area.Start == b.Area.Start && a.Area.End == b.Area.End && a.Edge == b.Edge && a.Safe == b.Safe;
    }

    /// <summary>
    /// A line of one axis: its start and end.
    /// </summary>
    /// <param name="Start">The start of the line.</param>
    /// <param name="End">The end of the line.</param>
    internal readonly record struct StaticArea(float Start, float End)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "StaticArea";
            }

            var text = RecordText.Begin("StaticArea");
            return RecordText.End(text, PrintMembers(text));
        }

        /// <summary>
        /// Returns the line moved back by an offset.
        /// </summary>
        /// <param name="offset">The offset to take from both ends.</param>
        /// <returns>The line less <paramref name="offset"/>.</returns>
        public StaticArea Minus(float offset) => new(Start - offset, End - offset);

        /// <summary>
        /// Returns the line seen from the other edge.
        /// </summary>
        /// <param name="width">The distance between the edges.</param>
        /// <returns>The line from <see cref="End"/> to <see cref="Start"/>, both from the other edge.</returns>
        public StaticArea Mirrored(float width) => new(width - End, width - Start);
    }

    /// <summary>
    /// Where a box whose insets are both auto goes in one axis: aligned by an edge in an area, or at the start of the
    /// inset-modified containing block when the alignment is <c>safe</c> and the box overflows it.
    /// </summary>
    /// <param name="Area">The area the box is aligned in.</param>
    /// <param name="Edge">The edge of the area the box is aligned by.</param>
    /// <param name="Safe">The alignment is <c>safe</c>.</param>
    internal readonly record struct StaticPosition(StaticArea Area, StaticEdge Edge, bool Safe)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "StaticPosition";
            }

            var text = RecordText.Begin("StaticPosition");
            return RecordText.End(text, PrintMembers(text));
        }

        /// <summary>
        /// Returns the static position of an alignment in an area: <c>normal</c>, <c>stretch</c>, and the start alignments take
        /// the start.
        /// </summary>
        /// <param name="alignment">The box's alignment.</param>
        /// <param name="area">The area the box is aligned in.</param>
        /// <returns>The static position.</returns>
        public static StaticPosition Of(ItemAlignment alignment, StaticArea area)
        {
            StaticEdge edge = alignment.Keyword switch
            {
                AlignItemsKeyword.Center => StaticEdge.Center,
                AlignItemsKeyword.End or AlignItemsKeyword.FlexEnd => StaticEdge.End,
                _ => StaticEdge.Start,
            };
            return new StaticPosition(area, edge, alignment.Safe);
        }

        /// <summary>
        /// Returns the static position with its area moved back by an offset.
        /// </summary>
        /// <param name="offset">The offset to take from both ends of the area.</param>
        /// <returns>The static position with its area less <paramref name="offset"/>.</returns>
        public StaticPosition Minus(float offset) => this with { Area = Area.Minus(offset) };
    }

    // One axis of an absolutely positioned box (Taffy's OofAxis): the containing block's size, the insets and margins (NaN where
    // auto), the static position, and the self-alignment. Coordinates are from the padding box's start, its right edge across a
    // right-to-left container.
    private readonly struct AbsoluteAxis(
        float containingSize,
        float insetStart,
        float insetEnd,
        float marginStart,
        float marginEnd,
        StaticPosition staticPosition,
        AbsoluteAlignment alignment,
        bool safe,
        bool isInline
    )
    {
        public AbsoluteAlignment Alignment => alignment;

        // An automatic size stretches where both insets are set and the alignment is `stretch` or `normal`.
        public bool IsStretchSized =>
            !float.IsNaN(insetStart) && !float.IsNaN(insetEnd) && alignment is AbsoluteAlignment.Stretch or AbsoluteAlignment.Normal;

        // The stretch-fit size of the border box: the inset-modified containing block less the margins that are not auto.
        public float StretchFitSize()
        {
            StaticArea imcb = _imcb;
            return Math.Max(imcb.End - imcb.Start - (Maybe.Or(marginStart, 0) + Maybe.Or(marginEnd, 0)), 0);
        }

        // The margins with the automatic ones resolved (CSS Position 3 §5.3): they share the free space only where both insets
        // are set; along the inline axis, negative free space goes to the end margin.
        public (float Start, float End) ResolveMargins(float size)
        {
            bool autoStart = float.IsNaN(marginStart);
            bool autoEnd = float.IsNaN(marginEnd);
            if (!autoStart && !autoEnd)
            {
                return (marginStart, marginEnd);
            }

            if (float.IsNaN(insetStart) || float.IsNaN(insetEnd))
            {
                return (Maybe.Or(marginStart, 0), Maybe.Or(marginEnd, 0));
            }

            StaticArea imcb = _imcb;
            float free = imcb.End - imcb.Start - size;
            return !autoStart ? (marginStart, free - marginStart)
                : !autoEnd ? (free - marginEnd, marginEnd)
                : free < 0 && isInline ? (0, free)
                : (free / 2, free / 2);
        }

        // The start of the border box (CSS Position 3 §5.4).
        public float Position(float size, float resolvedStart, float resolvedEnd)
        {
            StaticArea imcb = _imcb;
            float marginBox = size + resolvedStart + resolvedEnd;
            bool start = !float.IsNaN(insetStart);
            bool end = !float.IsNaN(insetEnd);
            if (!start && !end)
            {
                StaticPosition sp = staticPosition;
                bool overflows = sp.Safe && marginBox > imcb.End - imcb.Start;
                return (overflows ? AlignIn(imcb, marginBox, StaticEdge.Start) : AlignIn(sp.Area, marginBox, sp.Edge)) + resolvedStart;
            }

            if (!end)
            {
                return imcb.Start + resolvedStart;
            }

            if (!start)
            {
                return imcb.End - size - resolvedEnd;
            }

            // The automatic margins took the free space already.
            if (float.IsNaN(marginStart) || float.IsNaN(marginEnd))
            {
                return imcb.Start + resolvedStart;
            }

            float imcbSize = imcb.End - imcb.Start;
            StaticEdge edge = alignment switch
            {
                AbsoluteAlignment.Center => StaticEdge.Center,
                AbsoluteAlignment.End => StaticEdge.End,
                _ => StaticEdge.Start,
            };
            float boxStart;
            if (safe)
            {
                boxStart = AlignIn(imcb, marginBox, marginBox > imcbSize ? StaticEdge.Start : edge);
            }
            else if (marginBox <= imcbSize || alignment == AbsoluteAlignment.Normal)
            {
                boxStart = AlignIn(imcb, marginBox, edge);
            }
            else
            {
                // The default overflow alignment (CSS Box Alignment §4.4): inside the bounds of the inset-modified containing
                // block and the containing block, as far as the alignment goes. Our styles do not tell `unsafe` from the
                // default, so an `unsafe` alignment takes this too.
                var limit = new StaticArea(Math.Min(imcb.Start, 0), Math.Max(imcb.End, containingSize));
                boxStart =
                    marginBox <= limit.End - limit.Start
                        ? Math.Max(Math.Min(AlignIn(imcb, marginBox, edge), limit.End - marginBox), limit.Start)
                        : AlignIn(limit, marginBox, StaticEdge.Start);
            }

            return boxStart + resolvedStart;
        }

        // The inset-modified containing block, found once: every step reads it.
        private readonly StaticArea _imcb = InsetModifiedContainingBlock(containingSize, insetStart, insetEnd, staticPosition);

        // The inset-modified containing block (CSS Position 3 §4.1). Where both insets are auto, the static position's area and
        // alignment decide it. An overconstrained one gives up its weaker inset.
        private static StaticArea InsetModifiedContainingBlock(float containingSize, float insetStart, float insetEnd, StaticPosition staticPosition)
        {
            bool start = !float.IsNaN(insetStart);
            bool end = !float.IsNaN(insetEnd);
            StaticArea imcb;
            bool weakerIsStart = false;
            if (start)
            {
                imcb = new StaticArea(insetStart, end ? containingSize - insetEnd : containingSize);
            }
            else if (end)
            {
                imcb = new StaticArea(0, containingSize - insetEnd);
                weakerIsStart = true;
            }
            else
            {
                StaticPosition sp = staticPosition;
                float center = (sp.Area.Start + sp.Area.End) / 2;
                float endDistance = containingSize - center;
                imcb = sp.Edge switch
                {
                    StaticEdge.Start => new StaticArea(sp.Area.Start, containingSize),
                    StaticEdge.End => new StaticArea(0, sp.Area.End),
                    _ when Math.Abs(center) <= Math.Abs(endDistance) => new StaticArea(0, 2 * center),
                    _ => new StaticArea(containingSize - (2 * endDistance), containingSize),
                };
            }

            if (imcb.End < imcb.Start)
            {
                imcb = weakerIsStart ? imcb with { Start = imcb.End } : imcb with { End = imcb.Start };
            }

            return imcb;
        }
    }
}
