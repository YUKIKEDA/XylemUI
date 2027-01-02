using System.Runtime.CompilerServices;

namespace XylemUI;

internal static partial class LayoutEngine
{
    // A node without children (Taffy's compute_leaf_layout): its known or styled size on each axis, otherwise its content's (the
    // measure function's, 0 without one) plus its padding and border; clamped by its minimum and maximum, and never smaller than
    // its padding and border. Its first baseline is its content's, below the padding and border. A scrollbar's room (Overflow.Scroll)
    // is taken from the content box, inside the padding (Taffy's leaf.rs, the scrollbar gutter).
    private static Size ComputeLeaf(
        UiTree tree,
        NodeHandle handle,
        in LayoutStyle style,
        MeasureFunc? measure,
        TextLeaf? text,
        in LayoutInput input,
        bool commit,
        bool wantsBaseline,
        out float baseline
    )
    {
        // A measuring run gives the baseline only when it is asked for it, measured as the layout measures the content, so that
        // the two agree (Issue #1161); otherwise its entry keeps none measured.
        bool measuresLikeALayout = commit || wantsBaseline;
        baseline = measuresLikeALayout ? float.NaN : BaselineNotMeasured;
        Edges paddingBorder = PaddingBorder(tree, in style, input.ParentSize.Width);
        Size inset = paddingBorder.Sum();
        Size contentInset = inset;
        if (style.HasScrollbarGutter)
        {
            Size gutter = style.ScrollbarGutter;
            contentInset = new Size(inset.Width + gutter.Width, inset.Height + gutter.Height);
        }

        // A content-size run ignores the node's own size styles (CSS Flexbox §4.5, the content size suggestion).
        OptionalSize nodeSize = input.KnownDimensions;
        OptionalSize min = OptionalSize.None;
        OptionalSize max = OptionalSize.None;
        if (input.SizingMode == SizingMode.InherentSize)
        {
            nodeSize = nodeSize.Or(StyleSize(tree, in style, input.ParentSize));
            min = MinSize(in style, input.ParentSize);
            max = MaxSizeIgnoringAspectRatio(in style, input.ParentSize);

            // A sizing keyword in a limit is resolved by the parent, which clamps the size it gives by the resolved limits: the
            // style's other limit is not applied to that size again without the keyword (a maximum of 5 below a resolved minimum
            // of 20, which wins; Issue #1820).
            if (tree.Nodes.GetRef(handle).Layout.HasKeywordLimits)
            {
                OptionalSize given = input.KnownDimensions;
                min = new OptionalSize(float.IsNaN(given.Width) ? min.Width : float.NaN, float.IsNaN(given.Height) ? min.Height : float.NaN);
                max = new OptionalSize(float.IsNaN(given.Width) ? max.Width : float.NaN, float.IsNaN(given.Height) ? max.Height : float.NaN);
            }
        }

        if (!measuresLikeALayout && nodeSize.IsComplete)
        {
            return ToSize(nodeSize.Clamp(min, max).AtLeast(inset));
        }

        var available = new AvailableSize(
            ContentSpace(input.Available.Width.OrDefinite(nodeSize.Width), min.Width, max.Width, contentInset.Width),
            ContentSpace(input.Available.Height.OrDefinite(nodeSize.Height), min.Height, max.Height, contentInset.Height)
        );
        Size content = default;
        float contentWidth = 0;
        float contentHeight = 0;
        if (measure is not null || text is not null)
        {
            // A padding and border wider than the known size leave the content 0, not a negative size (Issue #1171).
            // A measure function that takes one side from the other (an image's ratio) gets the known size in a layout too, so
            // that it follows the side a block's stretch decided (decided in Issue #2270). Others keep Taffy's form, none in a
            // layout (leaf.rs, RunMode::PerformLayout): text breaks its lines at the space alone. A text leaf is never an image,
            // so it skips the node's flag.
            OptionalSize inside = input.KnownDimensions.Minus(contentInset);
            OptionalSize knownContent =
                measuresLikeALayout && (text is not null || !tree.Nodes.GetRef(handle).Layout.MeasuresKnownSize)
                    ? OptionalSize.None
                    : new OptionalSize(Maybe.Max(inside.Width, 0), Maybe.Max(inside.Height, 0));
            MeasureResult measured = MeasureContent(tree, handle, measure, text, knownContent, available, commit);
            content = measured.Size;
            contentWidth = content.Width;
            contentHeight = content.Height;
            if (text is { MinLines: > 0 })
            {
                // The lines of a vertical text stack across (design §4.16, "行").
                if (text.IsVertical)
                {
                    contentWidth = LinesHigh(text, contentWidth);
                }
                else
                {
                    contentHeight = LinesHigh(text, contentHeight);
                }
            }

            if (measuresLikeALayout)
            {
                baseline = paddingBorder.Top + measured.FirstBaseline;
            }
        }

        OptionalSize size = nodeSize.Or(new OptionalSize(contentWidth + contentInset.Width, contentHeight + contentInset.Height)).Clamp(min, max);

        // A leaf with an aspect ratio is at least as high as its width gives (Taffy's compute_leaf_layout); its maximum does not
        // follow the ratio there.
        if (input.SizingMode == SizingMode.InherentSize && style.HasAspectRatio)
        {
            size = size with { Height = Math.Max(size.Height, size.Width / style.AspectRatio) };
        }

        Size result = ToSize(size.AtLeast(inset));
        if (commit)
        {
            if (text is not null)
            {
                // The lines are aligned in the content box the layout committed (design §4.12, "The width"), the inline objects
                // with them.
                float contentBox = Math.Max(0, result.Width - contentInset.Width);
                text.ContentWidth = text.IsVertical ? Math.Max(0, result.Height - contentInset.Height) : contentBox;
                JustifyLines(tree.Text!, text);
                if (text.Ranges is { HasInlines: true } ranges)
                {
                    PlaceInlines(tree, handle, text, ranges, paddingBorder, contentBox);
                }
            }

            CommitLeafContent(tree, handle, in style, input.ParentSize.Width, content, result, contentInset);
        }

        return result;
    }

    // The height of a text leaf with line limits: its lines' height held between its fewest and most lines of the style's font, as
    // Avalonia's TextBox measures its presenter (TextBox.cs, MeasureOverride, 12.1.4 lines 2707 to 2743). The lines past the most
    // overflow the box (CommitLeafContent), so that the scroll container above scrolls to them.
    private static float LinesHigh(TextLeaf text, float height)
    {
        float line = EmptyTextLine(text).Height;
        height = Math.Max(height, text.MinLines * line);
        return text.MaxLines > 0 ? Math.Min(height, text.MaxLines * line) : height;
    }

    // Keeps a committed leaf's scrollable overflow where its content is larger than its content box: the content from the padding
    // box's corner, and a scroll container's end padding (Taffy main's leaf.rs 162 to 173). Content that fits adds nothing past the
    // box, so only the flag is written.
    private static void CommitLeafContent(
        UiTree tree,
        NodeHandle handle,
        in LayoutStyle style,
        float parentWidth,
        Size content,
        Size size,
        Size contentInset
    )
    {
        bool overflows = content.Width > size.Width - contentInset.Width || content.Height > size.Height - contentInset.Height;
        tree.Nodes.GetRef(handle).Layout.ContentOverflows = overflows;
        if (overflows)
        {
            Edges padding = EdgeInsets.ResolveOrZero(style.Padding, parentWidth);
            bool scrolls = style.IsScrollContainer;
            ref MeasureCache cache = ref tree.MeasuresOf(handle);
            cache.ContentRight = padding.Left + content.Width + (scrolls ? padding.Right : 0);
            cache.ContentBottom = padding.Top + content.Height + (scrolls ? padding.Bottom : 0);
        }
    }

    // The border-box width of a leaf under a min-content or max-content width, as ComputeLeaf gives it, from the content
    // widths: kept on the node, or returned by its IntrinsicWidthsFunc, which counts as a run of the leaf.
    private static float LeafIntrinsicWidth(UiTree tree, NodeHandle handle, in LayoutInput input)
    {
        ref UiNode node = ref tree.Nodes.GetRef(handle);
        ref readonly LayoutStyle style = ref node.Layout.Style;
        bool hasBox = node.Layout.HasBox;
        ref readonly ResolvedBox box = ref tree.MeasuresOf(handle).Box;
        Edges paddingBorder = hasBox ? box.PaddingBorder : PaddingBorder(tree, in style, input.ParentSize.Width);
        float inset = paddingBorder.Horizontal;

        // The content widths are the content box's; a scrollbar's room is added to them, not to the floor of the padding and border.
        float contentInset = inset + style.ScrollbarGutter.Width;
        float width = float.NaN;
        float min = float.NaN;
        float max = float.NaN;
        if (input.SizingMode == SizingMode.InherentSize)
        {
            width = hasBox ? box.Size.Width : StyleSize(tree, in style, input.ParentSize).Width;
            min = hasBox ? box.Min.Width : MinSize(in style, input.ParentSize).Width;
            max = hasBox ? box.Max.Width : MaxSizeIgnoringAspectRatio(in style, input.ParentSize).Width;
        }

        if (float.IsNaN(width))
        {
            float knownHeight = input.KnownDimensions.Height - paddingBorder.Vertical - style.ScrollbarGutter.Height;
            if (!tree.MeasuresOf(handle).TryGetIntrinsicWidths(knownHeight, out IntrinsicWidths widths))
            {
                // Two statements, not a conditional expression: each call writes the widths where they are read, with no copy.
                if (style.ContainsWidth)
                {
                    widths = ContainedIntrinsicWidths(tree, handle, knownHeight);
                }
                else
                {
                    widths = ComputeIntrinsicWidths(tree, handle, knownHeight);
                }
            }

            width = (input.Available.Width.Kind == AvailableSpaceKind.MinContent ? widths.Min : widths.Max) + contentInset;
        }

        return Math.Max(Maybe.Clamp(width, min, max), inset);
    }

    // The content widths of a leaf for a content height of knownHeight, kept on the node: those of its stand-in width where its width
    // has size containment (ContainedIntrinsicWidths), else its own (ComputeIntrinsicWidths).
    private static IntrinsicWidths IntrinsicWidthsOf(UiTree tree, NodeHandle handle, float knownHeight) =>
        tree.Nodes.GetRef(handle).Layout.Style.ContainsWidth
            ? ContainedIntrinsicWidths(tree, handle, knownHeight)
            : ComputeIntrinsicWidths(tree, handle, knownHeight);

    // Asks a leaf for its content widths for a content height of knownHeight (NaN when it is not decided) and keeps them: a text
    // leaf from its text shaped once, another leaf from its IntrinsicWidthsFunc.
    private static IntrinsicWidths ComputeIntrinsicWidths(UiTree tree, NodeHandle handle, float knownHeight)
    {
        ref UiNode node = ref tree.Nodes.GetRef(handle);
        IntrinsicWidthsFunc? intrinsic = node.Layout.IntrinsicWidths;
#if DEBUG
        MeasureFunc? measure = node.Layout.Measure;
#endif
        TextLeaf? text = node.Text;
        tree.LayoutRunHook?.Invoke(handle);
        IntrinsicWidths widths;
        try
        {
            widths = text is not null ? TextIntrinsicWidths(tree.Text!, text) : intrinsic!(knownHeight);
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            throw new LeafMeasureException(handle, exception);
        }
#if DEBUG
        VerifyIntrinsicWidths(tree, measure, text, knownHeight, widths);
#endif
        if (widths.DependsOnHeight)
        {
            LayoutCacheKey.NoteWidthsReadHeight(tree, handle);
        }

        if (tree.MeasuresOf(handle).StoreIntrinsicWidths(knownHeight, widths))
        {
            NoteOverwrite(tree, handle);
        }

        return widths;
    }

    // A leaf whose width has size containment has the content widths of its stand-in width, or none (design §3.2, "containment"),
    // kept as ComputeIntrinsicWidths keeps a leaf's own. It is tested where the widths are computed, once, and not where LayoutChild
    // reads them for each node; and apart from ComputeIntrinsicWidths, whose code for every other leaf stays as it was without
    // containment (Issue #2009).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IntrinsicWidths ContainedIntrinsicWidths(UiTree tree, NodeHandle handle, float knownHeight)
    {
        tree.LayoutRunHook?.Invoke(handle);
        float width = Maybe.Or(tree.ContainIntrinsicSizeOf(handle).Width, 0);
        var widths = new IntrinsicWidths(width, width, DependsOnHeight: false);
        if (tree.MeasuresOf(handle).StoreIntrinsicWidths(knownHeight, widths))
        {
            NoteOverwrite(tree, handle);
        }

        return widths;
    }

#if DEBUG
    // Debug builds check a leaf's two functions against each other each time its content widths are computed: an
    // IntrinsicWidthsFunc that disagrees with the leaf's MeasureFunc under a min-content and a max-content width lays the
    // leaf out wrong without a sign (PR #103's review). Release builds do not call the measure function here.
    private static void VerifyIntrinsicWidths(UiTree tree, MeasureFunc? measure, TextLeaf? text, float knownHeight, IntrinsicWidths widths)
    {
        var known = new OptionalSize(float.NaN, knownHeight);
        AvailableSpace height = float.IsNaN(knownHeight) ? AvailableSpace.MaxContent : AvailableSpace.Definite(knownHeight);
        var minSpace = new AvailableSize(AvailableSpace.MinContent, height);
        var maxSpace = new AvailableSize(AvailableSpace.MaxContent, height);
        float min;
        float max;
        float laid = float.NaN;
        if (text is not null)
        {
            // Measured apart from the leaf's cache, which the check must not fill with widths the layout never asked for.
            min = MeasureTextUncached(tree.Text!, text, AvailableSpace.MinContent);
            max = MeasureTextUncached(tree.Text!, text, AvailableSpace.MaxContent);
            laid = LaidPieceWidth(tree.Text!, text);
        }
        else
        {
            min = measure!(known, minSpace).Size.Width;
            max = measure!(known, maxSpace).Size.Width;
        }

        if (!IntrinsicWidthsAgree(widths, min, max, laid))
        {
            Invariant.Fail(
                FormattableString.Invariant(
                    $"A leaf's content widths ({widths.Min}, {widths.Max}) disagree with its measure function ({min}, {max})."
                )
            );
        }

        // A leaf whose widths serve every height reads no height (IntrinsicWidths.DependsOnHeight, Issue #1361): its width is the
        // same at a known height, and its size the same under a min-content and a max-content available height. A text leaf
        // measures from its width alone (MeasureText), so the check is of the other leaves.
        if (!widths.DependsOnHeight && text is null)
        {
            Size free = measure!(OptionalSize.None, new AvailableSize(AvailableSpace.MaxContent, AvailableSpace.MaxContent)).Size;
            Size least = measure!(OptionalSize.None, new AvailableSize(AvailableSpace.MaxContent, AvailableSpace.MinContent)).Size;
            float tall = free.Height + 37;
            float atHeight = measure!(
                new OptionalSize(float.NaN, tall),
                new AvailableSize(AvailableSpace.MaxContent, AvailableSpace.Definite(tall))
            ).Size.Width;
            if (Math.Abs(free.Width - least.Width) > 0.01f || Math.Abs(free.Height - least.Height) > 0.01f || Math.Abs(free.Width - atHeight) > 0.01f)
            {
                Invariant.Fail(
                    FormattableString.Invariant(
                        $"A leaf whose content widths serve every height measures {free} under a max-content height, {least} under a min-content height, and {atHeight} wide at a height of {tall}."
                    )
                );
            }
        }
    }

    /// <summary>
    /// Returns whether a leaf's content widths agree with the widths its measure function lays it out at, as the Debug check reads
    /// them. A text leaf's lines may be up to twice the line breaking's tolerance wider: Pass1 takes a line up to one tolerance over
    /// its width, and Pass2 may measure it one font unit wider where it shapes the line's ends again, which it lays out uncut up to
    /// twice the tolerance (<see cref="XylemUI.Text.LineBreak.ShapingResult.Tolerance"/>, Issue #2019). Its lines at its least
    /// content width may also be narrower, down to its widest piece as Pass2 lays it out alone: where Pass2 lays a piece out narrower
    /// than Pass1 measures it, the least content width is Pass1's, which the pieces need to stay whole in Pass1 (Issue #2019's
    /// second case). Other leaves agree within 0.01 px.
    /// </summary>
    /// <param name="widths">The content widths of the leaf.</param>
    /// <param name="min">The width the measure function gives at a min-content width.</param>
    /// <param name="max">The width the measure function gives at a max-content width.</param>
    /// <param name="laidPiece">For a text leaf, its widest piece as Pass2 lays it out alone; NaN for another leaf.</param>
    /// <returns><see langword="true"/> when both widths agree.</returns>
    internal static bool IntrinsicWidthsAgree(IntrinsicWidths widths, float min, float max, float laidPiece)
    {
        if (float.IsNaN(laidPiece))
        {
            return Math.Abs(min - widths.Min) <= 0.01f && Math.Abs(max - widths.Max) <= 0.01f;
        }

        float tolerance = 2 * XylemUI.Text.LineBreak.ShapingResult.Tolerance;
        float least = Math.Min(widths.Min, laidPiece) - tolerance;
        return min >= least && min <= widths.Min + tolerance && Math.Abs(max - widths.Max) <= tolerance;
    }
#endif

    // The space for the content box: a definite border-box space clamped by the node's minimum and maximum, less its padding
    // and border. A content constraint stays.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static AvailableSpace ContentSpace(AvailableSpace space, float min, float max, float inset) =>
        space.IsDefinite ? AvailableSpace.Definite(Math.Max(Maybe.Clamp(space.Value, min, max) - inset, 0)) : space;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Size ToSize(OptionalSize size) => new(size.Width, size.Height);

    // A leaf's content: its text, or its measure function's result. What either throws is wrapped with the leaf, so that the pass
    // reports the same failure of the same leaf once (design §2.4.1, the exceptions of a layout).
    private static MeasureResult MeasureContent(
        UiTree tree,
        NodeHandle handle,
        MeasureFunc? measure,
        TextLeaf? text,
        OptionalSize known,
        AvailableSize available,
        bool commit
    )
    {
        try
        {
            if (text?.Ranges is { HasInlines: true } ranges)
            {
                bool vertical = text.IsVertical;
                MeasureInlines(
                    tree,
                    handle,
                    text,
                    ranges,
                    vertical ? known.Height : known.Width,
                    vertical ? available.Height : available.Width,
                    commit
                );
            }

            if (text is null)
            {
                return measure!(known, available);
            }

            MeasureResult result = text.IsVertical
                ? MeasureVerticalText(tree.Text!, text, known, available, commit)
                : MeasureText(tree.Text!, text, known, available, commit);

            // A leaf that neither trims nor was trimmed skips the walk to its committed lines, which the layout of every text leaf
            // would pay otherwise (the profile in docs/benchmarks/t17-text-trimming.md).
            if (commit && (text.Trimming != TextTrimming.None || text.IsTrimmed) && CommittedTrimmed(text) != text.IsTrimmed)
            {
                // The tree counts the trimmed leaves, and writes its trimmed states again (design §4.13, cause 1).
                text.IsTrimmed = !text.IsTrimmed;
                tree.NoteLeafTrimmed(handle, text.IsTrimmed);
            }

            return result;
        }
        catch (Exception exception) when (exception is not InvariantViolationException and not LeafMeasureException)
        {
            throw new LeafMeasureException(handle, exception);
        }
    }
}
