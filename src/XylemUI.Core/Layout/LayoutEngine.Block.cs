namespace XylemUI;

internal static partial class LayoutEngine
{
    // CSS block layout (Taffy's compute_block_layout) without margin collapsing, floats, or out-of-flow children (design §3.2):
    // the children stack from the top, each as wide as the content box less its margins unless its style says otherwise, and
    // their margins always add up. The block's first baseline is its first child's that has one, read when a parent asks for
    // it (ReadBaseline). A scrollbar's room (Overflow.Scroll) is taken inside the padding, at the right and the bottom of the
    // content box (Taffy's block.rs, the scrollbar gutter); the floor of the size is the padding and border alone.
    // A measuring run asked for the baseline (wantsBaseline) measures the children it would lay out and gives the first baseline
    // of the first child in the flow that has one, from the block's top, as ReadContentBaseline reads it from the laid-out
    // children (Issue #1161); otherwise measuredBaseline is BaselineNotMeasured.
    private static Size ComputeBlock(
        UiTree tree,
        in LayoutStyle style,
        BlockProps props,
        NodeHandle firstChild,
        in LayoutInput input,
        bool commit,
        bool wantsBaseline,
        out float measuredBaseline
    )
    {
        measuredBaseline = BaselineNotMeasured;
        bool measuresBaseline = !commit && wantsBaseline && input.Axis != RequestedAxis.Horizontal;
        OptionalSize parent = input.ParentSize;
        Edges paddingBorder = PaddingBorder(tree, in style, parent.Width);
        Size inset = paddingBorder.Sum();
        Size contentInset = style.HasScrollbarGutter ? WithGutter(paddingBorder, in style).Sum() : inset;
        OptionalSize min = MinSize(in style, parent);
        OptionalSize max = MaxSize(in style, parent);
        OptionalSize styleSize = StyleSize(tree, in style, parent);
        OptionalSize clampedStyleSize = input.SizingMode == SizingMode.InherentSize ? styleSize.Clamp(min, max) : OptionalSize.None;
        OptionalSize given = input.KnownDimensions;

        // A content-height run's known height is only the basis of the children's percentages, and its height is the content's,
        // unclamped (SizingMode.ContentHeight).
        float heightBasis = float.NaN;
        if (input.SizingMode == SizingMode.ContentHeight)
        {
            heightBasis = given.Height;
            given = given with { Height = float.NaN };
            min = min with { Height = float.NaN };
            max = max with { Height = float.NaN };
        }

        // A size the parent decided on one axis gives the other through the aspect ratio (CSS Sizing 4, as Taffy's
        // compute_block_layout): only a newly filled axis is clamped, and a measuring run that decides neither gets none.
        if (style.HasAspectRatio)
        {
            given = given.Or(WithAspectRatio(given, style.AspectRatio).Clamp(min, max));
        }

        OptionalSize known = given.Or(MinMaxDefinite(min, max)).Or(clampedStyleSize).AtLeast(inset);

        if (!commit && !measuresBaseline)
        {
            if (known.IsComplete)
            {
                return ToSize(known);
            }

            if (input.Axis == RequestedAxis.Horizontal && !float.IsNaN(known.Width))
            {
                return new Size(known.Width, 0);
            }
        }

        // Percentages of the children resolve against the content box, the height only when it is definite.
        var percentBasis = new OptionalSize(known.Width, input.KnownHeightIsDefinite ? Maybe.Or(known.Height, heightBasis) : float.NaN);
        OptionalSize contentBox = percentBasis.Minus(contentInset);

        float outerWidth = known.Width;
        if (float.IsNaN(outerWidth))
        {
            AvailableSpace availableWidth = input.Available.Width.Minus(contentInset.Width);
            float intrinsic = ContentBasedBlockWidth(tree, firstChild, contentBox, availableWidth) + contentInset.Width;
            outerWidth = Math.Max(Maybe.Clamp(intrinsic, min.Width, max.Width), inset.Width);
        }

        if (!commit && !measuresBaseline)
        {
            if (!float.IsNaN(known.Height))
            {
                return new Size(outerWidth, known.Height);
            }

            if (input.Axis == RequestedAxis.Horizontal)
            {
                return new Size(outerWidth, 0);
            }
        }

        // A content-size run ignores the node's own height, so it is no basis for the children's percentages either.
        float percentHeight = Maybe.Or(
            percentBasis.Height,
            input.SizingMode == SizingMode.InherentSize ? Maybe.Max(styleSize.Height, min.Height) : float.NaN
        );

        // Percentage paddings and borders resolve against the containing block's width, or the node's own at the root.
        Edges resolvedInset = WithGutter(PaddingBorder(tree, in style, Maybe.Or(parent.Width, outerWidth)), in style);
        float contentHeight = LayOutBlockChildren(
            tree,
            props,
            firstChild,
            contentBox,
            outerWidth,
            percentHeight,
            resolvedInset,
            style.RightToLeft,
            commit,
            measuresBaseline,
            out bool anyOutOfFlow,
            out float childrenBaseline
        );

        float outerHeight = Math.Max(Maybe.Or(known.Height, Maybe.Clamp(contentHeight, min.Height, max.Height)), inset.Height);

        // `align-content` moves the children, taken as one subject, in the free height (CSS Box Alignment §5.1).
        float offset = 0;
        if ((commit || measuresBaseline) && props.AlignContent.Keyword != AlignContentKeyword.Normal)
        {
            float freeSpace = outerHeight - contentHeight;
            offset = AlignmentOffset(freeSpace, 1, 0, AlignmentFallback(freeSpace, 1, props.AlignContent), reversed: false, isFirst: true);
            if (commit && offset != 0)
            {
                for (NodeHandle child = firstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
                {
                    ref UiNode c = ref tree.Nodes.GetRef(child);
                    if (c.Layout.Style.IsInFlow)
                    {
                        Rect rect = c.Layout.Rect;
                        Place(tree, child, rect.X, rect.Y + offset);
                    }
                }
            }
        }

        if (measuresBaseline)
        {
            measuredBaseline = childrenBaseline + offset;
        }

        if (commit && anyOutOfFlow)
        {
            LayOutBlockOutOfFlowChildren(tree, firstChild, in style, props, new Size(outerWidth, outerHeight), resolvedInset, parent.Width, offset);
        }

        return new Size(outerWidth, outerHeight);
    }

    // The width of a block whose width is not known: its widest child, margins included (Taffy's
    // determine_content_based_container_width).
    private static float ContentBasedBlockWidth(UiTree tree, NodeHandle firstChild, OptionalSize contentBox, AvailableSpace availableWidth)
    {
        float widest = 0;
        for (NodeHandle child = firstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            ref readonly LayoutStyle childStyle = ref tree.Nodes.GetRef(child).Layout.Style;
            if (!childStyle.IsInFlow)
            {
                continue;
            }

            OptionalSize childSize = StyleSize(tree, in childStyle, contentBox);
            OptionalSize min = MinSize(in childStyle, contentBox);
            OptionalSize max = MaxSize(in childStyle, contentBox);
            float marginSum = EdgeInsets.ResolveOrZero(childStyle.Margin, availableWidth.ToOption()).Horizontal;
            float paddingBorderWidth = PaddingBorder(tree, in childStyle, contentBox.Width).Horizontal;
            AvailableSpace? keywordSpace = MeasureSpaceOf(childStyle.Width, float.NaN);
            bool keywordLimits = tree.Nodes.GetRef(child).Layout.HasKeywordLimits;

            // The style is read above: no ref into the arena is held across the measuring runs (design §2.5).
            if (keywordLimits)
            {
                ResolveKeywordLimits(
                    tree,
                    child,
                    KeywordLimits.Of(in childStyle),
                    childSize,
                    contentBox,
                    new Size(float.NaN, float.NaN),
                    heightIsFlexMain: false,
                    heightStretched: false,
                    ref min,
                    ref max
                );
            }

            OptionalSize childKnown = childSize.Clamp(min, max);
            float width = childKnown.Width;
            if (float.IsNaN(width))
            {
                AvailableSpace childWidth = keywordSpace ?? availableWidth.Minus(marginSum);
                width = MeasureChild(
                    tree,
                    child,
                    childKnown,
                    OptionalSize.None,
                    new AvailableSize(childWidth, AvailableSpace.MinContent),
                    SizingMode.InherentSize,
                    horizontal: true
                );

                // The child's own run does not resolve its keyword limits; only its parent knows the spaces they read.
                if (keywordLimits)
                {
                    width = Maybe.Clamp(width, min.Width, max.Width);
                }
            }

            widest = Math.Max(widest, Math.Max(width, paddingBorderWidth) + marginSum);
        }

        return widest;
    }

    // Lays out or measures each child at the top of the space left by the ones before it, and returns the outer height of the
    // content (Taffy's perform_final_layout_on_in_flow_children, without margin collapsing). The children's sizes resolve
    // against the content box the node knew before its children; the input they get carries the width found since. A child's
    // automatic side margins share the width it leaves; otherwise a `justify-self` other than `stretch` places it.
    private static float LayOutBlockChildren(
        UiTree tree,
        BlockProps props,
        NodeHandle firstChild,
        OptionalSize contentBox,
        float outerWidth,
        float percentHeight,
        Edges inset,
        bool rightToLeft,
        bool commit,
        bool measuresBaseline,
        out bool anyOutOfFlow,
        out float baseline
    )
    {
        anyOutOfFlow = false;
        baseline = float.NaN;
        float innerWidth = Math.Max(0, outerWidth - inset.Horizontal);
        var parentSize = new OptionalSize(innerWidth, percentHeight - inset.Vertical);
        float y = inset.Top;
        for (NodeHandle child = firstChild; !child.IsNone; )
        {
            ref UiNode c = ref tree.Nodes.GetRef(child);
            NodeHandle next = c.NextSibling;

            // Checked before the style is copied: a block of absolutely positioned children copied each one's style for
            // nothing.
            if (!c.Layout.Style.IsInFlow)
            {
                anyOutOfFlow = true;
                child = next;
                continue;
            }

            LayoutStyle childStyle = c.Layout.Style;

            OptionalSize size = StyleSize(tree, in childStyle, contentBox);
            OptionalSize min = MinSize(in childStyle, contentBox);
            OptionalSize max = MaxSize(in childStyle, contentBox);
            Edges margin = EdgeInsets.ResolveOrZero(childStyle.Margin, innerWidth);
            bool autoLeft = childStyle.Margin.Left.IsAuto;
            bool autoRight = childStyle.Margin.Right.IsAuto;
            float stretchWidth = Math.Max(0, innerWidth - margin.Horizontal);
            float stretchHeight = parentSize.Height - margin.Vertical;
            bool keywordLimits = c.Layout.HasKeywordLimits;
            if (keywordLimits)
            {
                var stretch = new Size(stretchWidth, stretchHeight);
                ResolveKeywordLimits(
                    tree,
                    child,
                    KeywordLimits.Of(in childStyle),
                    size,
                    parentSize,
                    stretch,
                    heightIsFlexMain: false,
                    heightStretched: childStyle.Height.Kind == LengthKind.Stretch,
                    ref min,
                    ref max
                );
            }

            // `normal` and `stretch` keep the block's default; any other alignment makes an automatic width fit the content.
            ItemAlignment justify = (childStyle.JustifySelf ?? props.JustifyItems).Resolve(childStyle.RightToLeft != rightToLeft);
            bool aligned = justify.Keyword is not (AlignItemsKeyword.Normal or AlignItemsKeyword.Stretch);
            Length widthStyle = aligned && childStyle.Width.IsAuto ? Length.FitContent : childStyle.Width;

            float keywordWidth = float.NaN;
            if (MeasureSpaceOf(widthStyle, stretchWidth) is { } keywordSpace)
            {
                keywordWidth = MeasureChild(
                    tree,
                    child,
                    OptionalSize.None,
                    parentSize,
                    new AvailableSize(keywordSpace, AvailableSpace.MaxContent),
                    SizingMode.InherentSize,
                    horizontal: true
                );
            }

            float width = Maybe.Clamp(Maybe.Or(Maybe.Or(size.Width, keywordWidth), stretchWidth), min.Width, max.Width);

            // A stretch height fills the content box's percentage basis less the margins, which the design does not collapse
            // (Taffy's resolve_stretch_height).
            OptionalSize known = new OptionalSize(width, Maybe.Or(size.Height, StretchOf(childStyle.Height, stretchHeight))).Clamp(min, max);

            // A keyword limit on an automatic height clamps the height the child's content gives, which its own run would not.
            // That height comes from the content: it is the child's size, not a definite one for its own layout (CSS Sizing 3
            // §4.1), so a wrapping column breaks its lines at its maximum, not at it (Issue #1333).
            bool heightFromContent = false;
            if (
                float.IsNaN(known.Height)
                && (childStyle.MinHeight.IsSizingKeyword || childStyle.MaxHeight.IsSizingKeyword)
                && !(float.IsNaN(min.Height) && float.IsNaN(max.Height))
            )
            {
                var heightSpace = new AvailableSize(AvailableSpace.Definite(stretchWidth), AvailableSpace.MaxContent);
                float height = MeasureChild(tree, child, known, parentSize, heightSpace, SizingMode.InherentSize, horizontal: false);
                known = known with { Height = Maybe.Clamp(height, min.Height, max.Height) };
                heightFromContent = true;
            }

            var input = new LayoutInput(
                known,
                true,
                !heightFromContent,
                parentSize,
                new AvailableSize(AvailableSpace.Definite(stretchWidth), AvailableSpace.MaxContent),
                SizingMode.InherentSize,
                RequestedAxis.Both,
                KnownHeightIsContentSize: heightFromContent
            );

            // Until a child gives one, a measuring run asked for the baseline measures the child's too; a relative shift does not
            // move the block's baseline.
            Size laidOut;
            if (measuresBaseline && float.IsNaN(baseline))
            {
                laidOut = MeasureBaseline(tree, child, in input, out float childBaseline);
                baseline = y + margin.Top + childBaseline;
            }
            else
            {
                laidOut = LayoutChild(tree, child, in input, commit);
            }

            if (commit)
            {
                int autoMargins = (autoLeft ? 1 : 0) + (autoRight ? 1 : 0);
                float autoMargin = autoMargins == 0 ? 0 : Math.Max(0, stretchWidth - laidOut.Width) / autoMargins;
                float left = autoLeft ? autoMargin : margin.Left;
                float right = autoRight ? autoMargin : margin.Right;
                float fromStart = 0;
                if (aligned && autoMargins == 0)
                {
                    float freeSpace = innerWidth - (laidOut.Width + left + right);
                    AlignItemsKeyword keyword = justify.Safe && freeSpace < 0 ? AlignItemsKeyword.Start : justify.Keyword;
                    fromStart = keyword switch
                    {
                        AlignItemsKeyword.Center => freeSpace / 2,
                        AlignItemsKeyword.End or AlignItemsKeyword.FlexEnd => freeSpace,
                        _ => 0,
                    };
                }

                // The start is the left edge of the content box, or the right one in a right-to-left block.
                float x = rightToLeft ? outerWidth - inset.Right - right - laidOut.Width - fromStart : inset.Left + left + fromStart;
                (float dx, float dy) = tree.Nodes.GetRef(child).Layout.HasInset
                    ? RelativeOffset(in childStyle, innerWidth, parentSize.Height, rightToLeft)
                    : (0, 0);
                tree.Nodes.GetRef(child).Layout.RelativeY = dy;
                Place(tree, child, x + dx, y + margin.Top + dy);
            }

            y += margin.Top + laidOut.Height + margin.Bottom;
            child = next;
        }

        return y + inset.Bottom;
    }
}
