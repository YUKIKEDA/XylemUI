using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XylemUI.Text;
using XylemUI.Text.LineBreak;

namespace XylemUI;

internal static partial class LayoutEngine
{
    // The distance between two tab stops of a text, in its font sizes (design §4.12, "Tab stops"): WinUI's, four times the size of
    // the paragraph's font (TextParagraphProperties.h lines 130 to 133).
    private const float TabStops = 4;

    // A text leaf's content (design §3.2, "Text leaves"): its lines at the width the input gives, from the two caches. A known
    // width breaks the text there; otherwise a definite space does, a min-content space breaks it at its min-content width, and a
    // max-content space only at its hard line breaks. A commit marks the entry it used, which is then not overwritten.
    private static MeasureResult MeasureText(TextContext context, TextLeaf leaf, OptionalSize known, AvailableSize available, bool commit)
    {
        ShapedTextCache shaped = Shape(context, leaf);
        if (shaped.Result is null)
        {
            (float height, float baseline) = Line(shaped.EmptyLine, leaf.Style);
            return new MeasureResult(new Size(0, height), baseline);
        }

        float maxWidth = MaxContentWidth(context, leaf, shaped);
        float width =
            !float.IsNaN(known.Width) ? known.Width
            : available.Width.Kind == AvailableSpaceKind.MinContent ? MinContentBreak(context, leaf, shaped)
            : available.Width.Kind == AvailableSpaceKind.MaxContent ? float.PositiveInfinity
            : available.Width.Value;

        // A width no narrower than the longest line breaks only at the hard line breaks, as a max-content space does: one entry
        // serves both (a row measures its item at max-content and lays it out at that width). The width may come back a bit
        // under the longest line after a padding is added and taken off, which the tolerance of the line breaking covers. A
        // trimmed text of one line shows the same line at any width from its own.
        if (width >= maxWidth - ShapingResult.Tolerance)
        {
            width = float.PositiveInfinity;
        }

        LineBreakCache cache = leaf.LineBreaks ??= new LineBreakCache();
        bool made = !cache.TryGet(width, out int index);
        if (made)
        {
            LineBreakEntry entry = cache.Take(width, out index);
            cache.SetResult(index, Fill(context, leaf, shaped.Result, entry));
        }

        if (commit)
        {
            if (made || index != cache.Committed)
            {
                leaf.ForgetOverhang();
            }

            cache.Commit(index);
        }

        return cache.ResultOf(index);
    }

    /// <summary>
    /// Lays a text leaf's lines out at a width, as the layout would for a leaf of that width, and commits the entry for drawing: a
    /// <see cref="TextLayout"/> of a draw function (design §3.2, "Text from a draw function").
    /// </summary>
    /// <param name="context">The text tools.</param>
    /// <param name="leaf">The text and its caches.</param>
    /// <param name="maxWidth">The width the lines break at; <see cref="float.PositiveInfinity"/> for the hard breaks only.</param>
    /// <returns>The size of the lines' box.</returns>
    internal static Size LayOutText(TextContext context, TextLeaf leaf, float maxWidth)
    {
        AvailableSpace width = float.IsPositiveInfinity(maxWidth) ? AvailableSpace.MaxContent : AvailableSpace.Definite(maxWidth);
        Size size = MeasureText(context, leaf, OptionalSize.None, new AvailableSize(width, AvailableSpace.MaxContent), commit: true).Size;

        // The lines are aligned in the box returned (design §4.12, "A draw function"), which the draw function places.
        leaf.ContentWidth = size.Width;
        JustifyLines(context, leaf);
        leaf.IsTrimmed = CommittedTrimmed(leaf);
        return size;
    }

    /// <summary>
    /// Widens the committed lines of a justified text leaf to its content width, and lays out again as they were the lines of a leaf
    /// that is justified no longer (design §4.12, "Justified text"). Nothing happens when neither the width nor the alignment changed.
    /// </summary>
    /// <param name="context">The text tools.</param>
    /// <param name="leaf">The text and its caches, its content width written.</param>
    internal static void JustifyLines(TextContext context, TextLeaf leaf)
    {
        // A leaf that was never justified ends here, with only the cache that holds its content width read: every layout pass asks
        // this of every text leaf.
        bool justify = leaf.Alignment == TextAlignment.Justify;
        if (leaf.LineBreaks is not { Committed: >= 0 } cache || (!justify && !cache.WasJustified) || leaf.Shaped?.Result is not { } result)
        {
            return;
        }

        JustifyAgain(context, leaf, result, cache, justify);
    }

    // Lays the committed lines of a leaf that is or was justified out again when their width changed. Not inlined: every layout pass
    // calls the method above for every text leaf, which would then save the registers and clear the stack this one needs.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void JustifyAgain(TextContext context, TextLeaf leaf, ShapingResult result, LineBreakCache cache, bool justify)
    {
        LineBreakEntry entry = cache[cache.Committed];
        float width = justify ? cache.ContentWidth : float.NaN;
        if (width.Equals(entry.JustifiedWidth))
        {
            return;
        }

        // From the lines as laid out, not by taking the old room off again, which would leave a rounding error in the advances. The
        // gaps are between neighbors of the text, so lines put in the order they are drawn are laid out again too.
        if (!float.IsNaN(entry.JustifiedWidth) || result.IsBidi)
        {
            if (leaf.Trimming == TextTrimming.None)
            {
                result.Lay(entry.Lines, context.Shaper, entry.Layout);
            }
            else
            {
                LayInTextOrder(context, leaf, result, entry);
            }
        }

        if (!float.IsNaN(width))
        {
            // The last line a trimmed text shows is cut or ends the text, and neither is widened (design §4.12, §4.13).
            int count = entry.Layout.Lines.Length;
            result.Justify(entry.Layout, leaf.Trimming == TextTrimming.None ? count : count - 1, width, context.Breaker);
            cache.WasJustified = true;
        }

        context.Order.Order(result, entry.Trim, entry.Layout);

        entry.JustifiedWidth = width;
        leaf.ForgetOverhang();
    }

    // Breaks a leaf's text into lines at an entry's width and lays them out, cut with an ellipsis when the leaf is trimmed and none
    // widened, with the glyphs in the order they are drawn (design §4.2).
    private static void LayLines(TextContext context, TextLeaf leaf, ShapingResult result, LineBreakEntry entry)
    {
        LayInTextOrder(context, leaf, result, entry);
        context.Order.Order(result, entry.Trim, entry.Layout);
    }

    private static void LayInTextOrder(TextContext context, TextLeaf leaf, ShapingResult result, LineBreakEntry entry)
    {
        if (leaf.Trimming == TextTrimming.None)
        {
            result.Wrap(entry.Width, context.Shaper, entry.Lines);
            result.Lay(entry.Lines, context.Shaper, entry.Layout);
            entry.Trim = default;
        }
        else
        {
            TrimGlyphCache glyphs = context.TrimGlyphs;
            glyphs.Leaf = leaf;
            entry.Trim = result.LayTrimmed(SideOf(leaf.Trimming), leaf.TrimLines, entry.Width, context.Shaper, glyphs, entry.Lines, entry.Layout);
            glyphs.Leaf = null;
        }

        entry.JustifiedWidth = float.NaN;
    }

    /// <summary>
    /// Returns the width of a text leaf's lines at a max-content space, as the layout measures it, without committing an entry.
    /// </summary>
    /// <param name="context">The text tools.</param>
    /// <param name="leaf">The text and its caches.</param>
    /// <returns>The width.</returns>
    internal static float MaxContentWidth(TextContext context, TextLeaf leaf) =>
        MeasureText(
            context,
            leaf,
            OptionalSize.None,
            new AvailableSize(AvailableSpace.MaxContent, AvailableSpace.MaxContent),
            commit: false
        ).Size.Width;

    /// <summary>
    /// Returns whether the lines a text leaf's last layout committed were trimmed (design §4.13, "Whether it was trimmed").
    /// </summary>
    /// <param name="leaf">The text leaf.</param>
    /// <returns><see langword="true"/> when an ellipsis was drawn, or nothing for a width narrower than it.</returns>
    internal static bool CommittedTrimmed(TextLeaf leaf) =>
        leaf.Shaped?.Result is not null && leaf.LineBreaks is { Committed: >= 0 } cache && cache[cache.Committed].Trim.Trimmed;

    // Whether a node is a trimmed text leaf, whose automatic minimum width in a flex or grid container is 0 (design §4.13). A vertical
    // one is trimmed along its height, and keeps the width of its lines.
    private static bool IsTrimmedText(UiTree tree, NodeHandle node) =>
        tree.Nodes.GetRef(node).Text is { Trimming: not TextTrimming.None, IsVertical: false };

    // A text leaf's content widths (design §3.2, §4.13): the widths of the lines it lays out at a min-content and a max-content
    // space. A trimmed text of one line has the width of the line it shows with all the room it wants as both. A trimmed text of
    // more lines is laid out with all the room it wants and at its text's own min-content width: the ellipsis after the last line
    // shown makes the lines wider than the text's longest line when hard line breaks hide lines (PR #1576's review, B1), and may
    // make them narrower than its longest word when the word is hidden. The min-content width of more lines is laid out each
    // time, apart from the leaf's cache: the layout keeps the content widths it asks for (LayoutEngine.Leaf), and the line cache
    // does not grow by it.
    private static (float Min, float Max) ContentWidths(TextContext context, TextLeaf leaf, ShapedTextCache shaped)
    {
        if (leaf.Trimming == TextTrimming.None || shaped.Result is not { } result)
        {
            return (shaped.MinWidth, shaped.MaxWidth);
        }

        float max = TrimmedMaxWidth(context, leaf, shaped, result);
        if (leaf.TrimLines == 1)
        {
            return (max, max);
        }

        LineBreakEntry entry = context.TrimEntry;
        entry.Width = shaped.MinWidth;
        return (Fill(context, leaf, result, entry).Size.Width, max);
    }

    // A trimmed text's max-content width, kept in its line cache, which forgets it with the lines: when the text, its inline
    // objects' widths, or the trimming change.
    private static float TrimmedMaxWidth(TextContext context, TextLeaf leaf, ShapedTextCache shaped, ShapingResult result)
    {
        LineBreakCache lines = leaf.LineBreaks ??= new LineBreakCache();
        if (float.IsNaN(lines.TrimmedWidth))
        {
            if (leaf.TrimLines == 1)
            {
                TrimGlyphCache glyphs = context.TrimGlyphs;
                glyphs.Leaf = leaf;
                lines.FillTrimmedWidth(result.TrimmedLineWidth(SideOf(leaf.Trimming), glyphs));
                glyphs.Leaf = null;
            }
            else
            {
                LineBreakEntry entry = context.TrimEntry;
                entry.Width = float.PositiveInfinity;
                lines.FillTrimmedWidth(Fill(context, leaf, result, entry).Size.Width);
            }
        }

        return lines.TrimmedWidth;
    }

    // A text leaf's max-content width, the widest its lines lay out.
    private static float MaxContentWidth(TextContext context, TextLeaf leaf, ShapedTextCache shaped) =>
        leaf.Trimming == TextTrimming.None || shaped.Result is not { } result ? shaped.MaxWidth : TrimmedMaxWidth(context, leaf, shaped, result);

    // The width a min-content space breaks a text leaf at: its text's own min-content width, but for a trimmed text of one line
    // that width, which shows the same line at any width from its own.
    private static float MinContentBreak(TextContext context, TextLeaf leaf, ShapedTextCache shaped) =>
        leaf.Trimming == TextTrimming.None || leaf.TrimLines > 1 ? shaped.MinWidth : MaxContentWidth(context, leaf, shaped);

    private static TrimSide SideOf(TextTrimming trimming) =>
        trimming switch
        {
            TextTrimming.Start => TrimSide.Start,
            TextTrimming.Middle => TrimSide.Middle,
            _ => TrimSide.End,
        };

#if DEBUG
    // The width of a text leaf's lines at a min-content or max-content space, broken into an entry of the context's own: the
    // Debug check of the content widths (VerifyIntrinsicWidths) leaves the leaf's cache as the layout made it.
    private static float MeasureTextUncached(TextContext context, TextLeaf leaf, AvailableSpace space)
    {
        ShapedTextCache shaped = Shape(context, leaf);
        if (shaped.Result is null)
        {
            return 0;
        }

        LineBreakEntry entry = context.CheckEntry;
        entry.Width = space.Kind == AvailableSpaceKind.MinContent ? MinContentBreak(context, leaf, shaped) : float.PositiveInfinity;
        return Fill(context, leaf, shaped.Result, entry).Size.Width;
    }

    // A text leaf's widest piece as Pass2 lays it out alone, for the Debug check of its content widths: 0 for an empty text. A
    // trimmed leaf's least content width is its laid width already (ContentWidths), so its piece is that width.
    private static float LaidPieceWidth(TextContext context, TextLeaf leaf)
    {
        ShapedTextCache shaped = Shape(context, leaf);
        if (shaped.Result is not { } result)
        {
            return 0;
        }

        return leaf.Trimming == TextTrimming.None ? result.LaidPieceWidth(context.Shaper) : ContentWidths(context, leaf, shaped).Min;
    }
#endif

    /// <summary>
    /// Returns a text leaf's content widths, which do not depend on the height (design §3.2, §4.13).
    /// </summary>
    /// <param name="context">The text tools.</param>
    /// <param name="leaf">The text and its caches.</param>
    /// <returns>The min-content and max-content widths.</returns>
    internal static IntrinsicWidths TextIntrinsicWidths(TextContext context, TextLeaf leaf)
    {
        ShapedTextCache shaped = Shape(context, leaf);
        (float min, float max) = ContentWidths(context, leaf, shaped);
        return new IntrinsicWidths(min, max, DependsOnHeight: false);
    }

    /// <summary>Returns whether a text leaf is shaped as it is now, so that <see cref="LayOutText"/> does not shape it again.</summary>
    /// <param name="leaf">The text and its caches.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    internal static bool IsShaped(TextLeaf leaf) => leaf.Shaped is { Valid: true } shaped && shaped.FontGeneration == FontGeneration.Current;

    // The first cache: the text split into font runs and shaped once, or the line of an empty text.
    private static ShapedTextCache Shape(TextContext context, TextLeaf leaf)
    {
        ShapedTextCache shaped = leaf.Shaped ??= new ShapedTextCache();

        // A font registered since the caches were made, or a change of the OS's fonts, may change what the leaf's family resolves
        // to (design §4.5, "App fonts" and "OS のフォントの変化"): a tree's leaves are marked when it happens, and a draw function's text
        // is caught here.
        int generation = FontGeneration.Current;
        if (shaped.FontGeneration != generation)
        {
            leaf.DropCaches();
            shaped.FontGeneration = generation;
        }

        return shaped.Valid ? shaped : ShapeText(context, leaf, shaped);
    }

    // Shapes the text of a leaf whose cache holds none. Not inlined: every measurement of every text leaf calls the method above,
    // which would then clear the stack this one needs.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ShapedTextCache ShapeText(TextContext context, TextLeaf leaf, ShapedTextCache shaped)
    {
        // The lines of a text that only its direction changed are still there (TextLeaf.SetPlacement).
        leaf.LineBreaks?.Drop();

        TextStyleKey style = leaf.Style;
        ReadOnlySpan<char> text = leaf.Text;
        if (text.IsEmpty)
        {
            FontMatch match = FontFallback.ResolveWithFallback(context.Fonts, " ", 0, style.Language, style.Font);
            shaped.FillEmpty(MetricsOf(match.Font!, style.Size * match.Scale, style.Size));
            return shaped;
        }

        // The font runs of each range of the layout (design §4.8), each with the range's fields over the leaf's style; a leaf with
        // no ranges is one range of its style. An inline object's room is a run of its own.
        context.Runs.Clear();
        context.RunStyles.Clear();
        ClearRooms(context);
        ShapingResult result = shaped.ResultToFill();
        bool whole = OneFontRequest(leaf.Ranges);
        if (whole)
        {
            // The ranges, if any, change neither the font nor the language, and the first one's layout is the whole text's: an edit
            // of a field, with or without the underline of a composition, splits the paragraphs it changed alone.
            if (shaped.FontsKnown)
            {
                FontFallback.SplitEdited(context.Fonts, text, style.Language, style.Font, result.Text, result.Runs, context.Runs);
            }
            else
            {
                FontFallback.Split(context.Fonts, text, style.Language, style.Font, context.Runs);
            }

            bool trim = (leaf.Spacing & TextSpacing.TrimPunctuation) != 0;
            RunStyle runStyle = leaf.Ranges is { } one
                ? new RunStyle(one.Layout[0].Size ?? style.Size, style.Language, one.Layout[0].LetterSpacing ?? 0, one.Layout[0].Features, trim)
                : new RunStyle(style.Size, style.Language, 0, null, trim);
            while (context.RunStyles.Count < context.Runs.Count)
            {
                context.RunStyles.Add(runStyle);
            }
        }
        else if (leaf.Ranges is { } ranges)
        {
            ReadOnlySpan<InlineObject> inlines = ranges.Inlines;
            int room = 0;
            foreach (LayoutRun range in ranges.Layout)
            {
                var runStyle = new RunStyle(
                    range.Size ?? style.Size,
                    range.Language ?? style.Language,
                    range.LetterSpacing ?? 0,
                    range.Features,
                    (leaf.Spacing & TextSpacing.TrimPunctuation) != 0
                );
                FontRequest font = range.Font ?? style.Font;
                int start = range.Start;
                int end = range.Start + range.Length;
                for (; room < inlines.Length && inlines[room].Position < end; room++)
                {
                    int at = inlines[room].Position;
                    if (at > start)
                    {
                        AddRuns(context, text, start, at, font, runStyle);
                    }

                    AddRoom(context, at, font, runStyle);
                    start = at + 1;
                }

                if (start < end)
                {
                    AddRuns(context, text, start, end, font, runStyle);
                }
            }

            FillRooms(context, ranges);
        }

        context.Order.Cut(text, leaf.RightToLeft, leaf.ReadingOrder == TextReadingOrder.Content, leaf.JoinsLines, context.Runs, context.RunStyles);
        if (leaf.IsVertical)
        {
            context.VerticalCut.Cut(text, TextOrientation.Mixed, context.Shaper, context.Runs, context.RunStyles);
        }

        // Not known while the result is written, which a font that cannot be shaped with stops.
        shaped.FontsKnown = false;
        result.Shape(
            text,
            CollectionsMarshal.AsSpan(context.Runs),
            CollectionsMarshal.AsSpan(context.RunStyles),
            context.Shaper,
            context.Breaker,
            CollectionsMarshal.AsSpan(context.Rooms),
            CollectionsMarshal.AsSpan(context.RoomWidths),
            TabStops * style.Size
        );
        shaped.FontsKnown = whole;
        (float min, float max) = result.IntrinsicWidths(context.Shaper);
        shaped.Fill(min, max);

        // A leaf with line limits counts its height in lines of the style's font, which an empty text has (design §13.1, "Fields
        // that grow with their content").
        if (leaf.MinLines > 0)
        {
            FontMatch match = FontFallback.ResolveWithFallback(context.Fonts, " ", 0, style.Language, style.Font);
            shaped.FillStyleLine(MetricsOf(match.Font!, style.Size * match.Scale, style.Size));
        }

        return shaped;
    }

    // The room of an inline object: a font run of one code unit, in the font a space of its range takes, which gives the line the
    // metrics of the text around it (SkParagraph's placeholder run takes the font of its style, src/OneLineShaper.cpp).
    private static void AddRoom(TextContext context, int at, in FontRequest font, in RunStyle style)
    {
        FontMatch match = FontFallback.ResolveWithFallback(context.Fonts, " ", 0, style.Language, font);

        // The text after the room goes on in the script of the text before it.
        uint script = context.Runs.Count > 0 ? context.Runs[^1].Script : 0;
        context.Runs.Add(new FontRun(match.Font!, at, 1, match.Scale) { Script = script });
        context.RunStyles.Add(style);
    }

    // The positions and widths of the inline objects' rooms, from their last measurement, into the context's lists, which held
    // another leaf's before.
    private static void FillRooms(TextContext context, TextRanges ranges)
    {
        ClearRooms(context);
        ReadOnlySpan<InlineObject> inlines = ranges.Inlines;
        Span<InlineBox> boxes = ranges.Boxes;
        for (int i = 0; i < inlines.Length; i++)
        {
            context.Rooms.Add(inlines[i].Position);
            context.RoomWidths.Add(boxes[i].Width);
        }
    }

    private static void ClearRooms(TextContext context)
    {
        context.Rooms.Clear();
        context.RoomWidths.Clear();
    }

    // Measures a text leaf's inline objects under the width its text is measured at (design §4.8): each child with a width-only
    // constraint, the content box's width less its margins, or the same min-content or max-content width, so that the text's content
    // widths take the child's (Flutter measures the children's intrinsic widths into the paragraph's); its first baseline from
    // a layout at that size when it aligns by it, as a flex container reads its items' (CalculateChildrenBaselines). Rooms of a new
    // size give the text shaped once their widths and drop the lines broken at the old ones (Flutter's
    // TextPainter.setPlaceholderDimensions); the same sizes keep both. A child that is gone takes no room.
    private static void MeasureInlines(
        UiTree tree,
        NodeHandle handle,
        TextLeaf leaf,
        TextRanges ranges,
        float knownWidth,
        AvailableSpace width,
        bool commit
    )
    {
        AvailableSpace space = !float.IsNaN(knownWidth) ? AvailableSpace.Definite(knownWidth) : width;
        float parentWidth = space.IsDefinite ? space.Value : float.NaN;
        bool vertical = leaf.IsVertical;
        OptionalSize parentSize = vertical ? new OptionalSize(float.NaN, parentWidth) : new OptionalSize(parentWidth, float.NaN);
        ReadOnlySpan<InlineObject> inlines = ranges.Inlines;
        bool changed = false;
        for (int i = 0; i < inlines.Length; i++)
        {
            NodeHandle child = inlines[i].Child;
            InlineBox box = default;
            if (tree.Nodes.IsAlive(child) && tree.Nodes.GetRef(child).Parent == handle)
            {
                Edges margin = EdgeInsets.ResolveOrZero(tree.Nodes.GetRef(child).Layout.Style.Margin, parentWidth);
                AvailableSpace childSpace = space.IsDefinite
                    ? AvailableSpace.Definite(Math.Max(0, space.Value - (vertical ? margin.Vertical : margin.Horizontal)))
                    : space;
                var input = new LayoutInput(
                    OptionalSize.None,
                    true,
                    true,
                    parentSize,
                    vertical ? new AvailableSize(AvailableSpace.MaxContent, childSpace) : new AvailableSize(childSpace, AvailableSpace.MaxContent),
                    SizingMode.InherentSize,
                    RequestedAxis.Both
                );
                Size size = LayoutChild(tree, child, in input, commit: false);
                float baseline = float.NaN;
                if (!vertical && inlines[i].Alignment == PlaceholderAlignment.Baseline)
                {
                    LayoutInput exact = input with { KnownDimensions = new OptionalSize(size.Width, size.Height) };

                    // Measuring the text measures the child, which leaves it where it was (Issue #1161); the text's layout lays it
                    // out, as it places it with the same input.
                    float childBaseline;
                    if (commit)
                    {
                        _ = LayoutChild(tree, child, in exact, commit: true);
                        childBaseline = ReadBaseline(tree, child);
                    }
                    else
                    {
                        _ = MeasureBaseline(tree, child, in exact, out childBaseline);
                    }

                    baseline = childBaseline + margin.Top;
                }

                box = vertical
                    ? VerticalRoom(size, in margin)
                    : new InlineBox(size.Width + margin.Horizontal, size.Height + margin.Vertical, baseline);
            }

            if (!ranges.Boxes[i].Equals(box))
            {
                ranges.Boxes[i] = box;
                changed = true;
            }
        }

        if (!changed)
        {
            return;
        }

        if (leaf.Shaped is { Valid: true, Result: { } result } shaped)
        {
            TextContext context = tree.Text!;
            FillRooms(context, ranges);
            result.SetPlaceholderWidths(CollectionsMarshal.AsSpan(context.Rooms), CollectionsMarshal.AsSpan(context.RoomWidths));
            (float min, float max) = result.IntrinsicWidths(context.Shaper);
            shaped.Fill(min, max);
        }

        leaf.LineBreaks?.Drop();
    }

    // Lays a committed text leaf's inline objects out at the sizes they were measured to, each in its room: right of the glyphs
    // before it on its line from the first glyph's left (design §4.12), and up or down by its alignment (design §4.8).
    private static void PlaceInlines(UiTree tree, NodeHandle handle, TextLeaf leaf, TextRanges ranges, Edges paddingBorder, float contentWidth)
    {
        if (leaf.Shaped?.Result is not { } result || leaf.LineBreaks is not { Committed: >= 0 } cache)
        {
            return;
        }

        LineBreakEntry entry = cache[cache.Committed];
        float parentWidth = float.IsFinite(entry.Width) ? entry.Width : float.NaN;
        ReadOnlySpan<LaidGlyph> glyphs = entry.Layout.Glyphs;
        ReadOnlySpan<InlineObject> inlines = ranges.Inlines;
        TrimmedText trim = entry.Trim;
        Rect ellipsis = default;
        int next = 0;
        float top = 0;
        foreach (LaidLine line in entry.Layout.Lines)
        {
            (float height, float baseline) = TextLine(leaf, result, line.Span);
            LineMetrics metrics = LineMetricsOf(result, line.Span);
            float pen = leaf.FirstPen(line);
            if (trim.Trimmed)
            {
                // A line that shows no glyph, narrower than the ellipsis, holds it as an empty box at its left edge.
                ellipsis = new Rect(pen, top, 0, height);
            }

            foreach (LaidGlyph glyph in glyphs.Slice(line.GlyphStart, line.GlyphCount))
            {
                if (trim.Trimmed && result.IsEllipsis(glyph))
                {
                    ellipsis = new Rect(pen, top, glyph.Advance, height);
                }
                else if (glyph.IsPlaceholder)
                {
                    // The rooms of a line in another order than the text's are not found in theirs.
                    next = line.Span.Turned ? 0 : next;
                    while (next < inlines.Length && inlines[next].Position < glyph.Cluster)
                    {
                        next++;
                    }

                    if (next < inlines.Length && inlines[next].Position == glyph.Cluster)
                    {
                        InlineBox box = ranges.Boxes[next];
                        (float above, _) = Extent(inlines[next].Alignment, in box, in metrics);
                        if (leaf.IsVertical)
                        {
                            PlaceVerticalInline(
                                tree,
                                handle,
                                inlines[next].Child,
                                leaf,
                                in box,
                                parentWidth,
                                in paddingBorder,
                                contentWidth,
                                new Rect(pen, top, box.Width, height),
                                baseline - above
                            );
                            pen += glyph.Advance;
                            continue;
                        }

                        PlaceInline(
                            tree,
                            handle,
                            inlines[next].Child,
                            in box,
                            parentWidth,
                            paddingBorder.Left + pen,
                            paddingBorder.Top + top + baseline - above
                        );
                    }
                }

                pen += glyph.Advance;
            }

            if (leaf.IsVertical && trim.Trimmed)
            {
                ellipsis = new Rect(VerticalLeft(leaf, contentWidth, top, height, 0, height), ellipsis.X, height, ellipsis.Width);
            }

            top += height;
        }

        if (!trim.Trimmed)
        {
            return;
        }

        // An inline object in the text the lines hid stays in the tree, the accessibility tree, and the focus order, at the
        // ellipsis's rectangle (design §4.13, "Inline objects"); it is neither drawn nor hit (WindowFrames.TrimmedAway).
        foreach (InlineObject inline in inlines)
        {
            if (inline.Position >= trim.HiddenStart && inline.Position < trim.HiddenEnd)
            {
                PlaceHidden(tree, handle, inline.Child, parentWidth, paddingBorder.Left + ellipsis.X, paddingBorder.Top + ellipsis.Y, ellipsis);
            }
        }
    }

    // An inline object the trimming hid, laid out at the ellipsis's size and placed on it, with no margin.
    private static void PlaceHidden(UiTree tree, NodeHandle handle, NodeHandle child, float parentWidth, float x, float y, Rect ellipsis)
    {
        if (!tree.Nodes.IsAlive(child) || tree.Nodes.GetRef(child).Parent != handle)
        {
            return;
        }

        var size = new OptionalSize(ellipsis.Width, ellipsis.Height);
        var input = new LayoutInput(
            size,
            true,
            true,
            new OptionalSize(parentWidth, float.NaN),
            new AvailableSize(AvailableSpace.Definite(size.Width), AvailableSpace.Definite(size.Height)),
            SizingMode.InherentSize,
            RequestedAxis.Both
        );
        _ = LayoutChild(tree, child, in input, commit: true);
        Place(tree, child, x, y);
    }

    // One inline object laid out at its measured size, its margin box's corner at (x, y).
    private static void PlaceInline(UiTree tree, NodeHandle handle, NodeHandle child, in InlineBox box, float parentWidth, float x, float y)
    {
        if (!tree.Nodes.IsAlive(child) || tree.Nodes.GetRef(child).Parent != handle)
        {
            return;
        }

        Edges margin = EdgeInsets.ResolveOrZero(tree.Nodes.GetRef(child).Layout.Style.Margin, parentWidth);
        var size = new OptionalSize(Math.Max(0, box.Width - margin.Horizontal), Math.Max(0, box.Height - margin.Vertical));
        var input = new LayoutInput(
            size,
            true,
            true,
            new OptionalSize(parentWidth, float.NaN),
            new AvailableSize(AvailableSpace.Definite(size.Width), AvailableSpace.Definite(size.Height)),
            SizingMode.InherentSize,
            RequestedAxis.Both
        );
        _ = LayoutChild(tree, child, in input, commit: true);
        Place(tree, child, x + margin.Left, y + margin.Top);
    }

    // How far an inline object's room reaches above and below its line's baseline, by its alignment (SkParagraph's
    // Run::updateMetrics, src/Run.cpp lines 236 to 290): from the line's text, its largest ascent and descent.
    private static (float Above, float Below) Extent(PlaceholderAlignment alignment, in InlineBox box, in LineMetrics text)
    {
        float height = box.Height;
        float above = alignment switch
        {
            PlaceholderAlignment.Baseline => float.IsNaN(box.Baseline) ? height : box.Baseline,
            PlaceholderAlignment.AboveBaseline => height,
            PlaceholderAlignment.BelowBaseline => 0,
            PlaceholderAlignment.Top => text.Ascent,
            PlaceholderAlignment.Bottom => height - text.Descent,
            _ => (height / 2) + ((text.Ascent - text.Descent) / 2),
        };
        return (above, height - above);
    }

    // Whether the whole text of a leaf asks for the font and the language of the leaf's style, and has no inline object.
    private static bool OneFontRequest(TextRanges? ranges) =>
        ranges is null || (!ranges.HasInlines && ranges.Layout is [{ Font: null, Language: null }]);

    // The font runs of a part of the text, each with the part's style.
    private static void AddRuns(TextContext context, ReadOnlySpan<char> text, int start, int end, in FontRequest font, in RunStyle style)
    {
        FontFallback.SplitRange(context.Fonts, text, start, end, style.Language, font, context.Runs);
        while (context.RunStyles.Count < context.Runs.Count)
        {
            context.RunStyles.Add(style);
        }
    }

    // An entry of the second cache: the lines at its width (Pass1 and Pass2). Returns the size and first baseline they make.
    private static MeasureResult Fill(TextContext context, TextLeaf leaf, ShapingResult result, LineBreakEntry entry)
    {
        // The style is read once: the lines of a leaf with no inline objects take the fonts' metrics alone, as before row T13. Read
        // for each line, the miss of a wrapped leaf in resize-text was 10.53 to 11.08 ms against main's 9.02 to 9.99.
        TextStyleKey style = leaf.Style;
        TextRanges? rooms = leaf.Ranges is { HasInlines: true } ranges ? ranges : null;
        LayLines(context, leaf, result, entry);
        float width = 0;
        float height = 0;
        float firstBaseline = float.NaN;
        foreach (LaidLine line in entry.Layout.Lines)
        {
            width = MathF.Max(width, line.Width);
            (float lineHeight, float baseline) = rooms is null
                ? Line(LineMetricsOf(result, line.Span), style)
                : RoomLine(rooms, result, line.Span, style);
            if (float.IsNaN(firstBaseline))
            {
                firstBaseline = height + baseline;
            }

            height += lineHeight;
        }

        return new MeasureResult(new Size(width, height), firstBaseline);
    }

    /// <summary>
    /// Returns the height of one line of a text leaf and its baseline from the line's top, as the measurement stacks them: the draw
    /// stage places the committed lines with it (design §5.0, "The draw stage and the frame drive"). The rooms of the inline objects
    /// on the line count (design §4.8).
    /// </summary>
    /// <param name="leaf">The text leaf.</param>
    /// <param name="result">The shaped text of the leaf.</param>
    /// <param name="span">The line.</param>
    /// <returns>The line's height and its baseline from the line's top.</returns>
    internal static (float Height, float Baseline) TextLine(TextLeaf leaf, ShapingResult result, LineSpan span) =>
        leaf.Ranges is { HasInlines: true } ranges ? RoomLine(ranges, result, span, leaf.Style) : Line(LineMetricsOf(result, span), leaf.Style);

    /// <summary>
    /// Returns the height of the one line of an empty text leaf and its baseline from the line's top, as the measurement gives
    /// them: a text field draws its caret on it (design §4.9).
    /// </summary>
    /// <param name="leaf">The text leaf, empty and shaped.</param>
    /// <returns>The line's height and its baseline from the line's top.</returns>
    internal static (float Height, float Baseline) EmptyTextLine(TextLeaf leaf) => Line(leaf.Shaped!.EmptyLine, leaf.Style);

    // A line with the rooms of the inline objects on it, which it grows to hold (SkParagraph's TextLine metrics, src/Run.h lines 432
    // to 443). Apart from the lines of the other leaves, which take none of it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (float Height, float Baseline) RoomLine(TextRanges ranges, ShapingResult result, LineSpan span, in TextStyleKey style)
    {
        LineMetrics metrics = LineMetricsOf(result, span);
        (float height, float baseline) = Line(metrics, style);
        float above = baseline;
        float below = height - baseline;
        ReadOnlySpan<InlineObject> inlines = ranges.Inlines;
        Span<InlineBox> boxes = ranges.Boxes;
        for (int i = 0; i < inlines.Length; i++)
        {
            if (inlines[i].Position >= span.Start && inlines[i].Position < span.End)
            {
                (float up, float down) = Extent(inlines[i].Alignment, in boxes[i], in metrics);
                above = MathF.Max(above, up);
                below = MathF.Max(below, down);
            }
        }

        return (above + below, above);
    }

    // The height of a line and its baseline from its top. The fonts' line gap is split half above and half below (half-leading).
    // A line height of the style replaces the fonts' height: the factor times the largest size on the line (design §4.8), and the
    // difference with ascent and descent is split the same way.
    private static (float Height, float Baseline) Line(LineMetrics metrics, in TextStyleKey style)
    {
        float content = metrics.Ascent + metrics.Descent;
        float height = float.IsNaN(style.LineHeight) ? content + metrics.LineGap : metrics.Size * style.LineHeight;
        return (height, ((height - content) / 2) + metrics.Ascent);
    }

    // The largest ascent, descent, line gap, and size of the font runs a line takes, its hard line break included. The empty line
    // after the text's last hard line break takes the run of that break.
    private static LineMetrics LineMetricsOf(ShapingResult result, LineSpan span)
    {
        float ascent = 0;
        float descent = 0;
        float gap = 0;
        float size = 0;
        int start = span.End > span.Start ? span.Start : Math.Max(span.Start - 1, 0);
        int end = Math.Max(span.End, start + 1);
        ReadOnlySpan<FontRun> runs = result.Runs;
        ReadOnlySpan<RunStyle> styles = result.Styles;
        for (int r = result.RunAt(start); r < runs.Length && runs[r].Start < end; r++)
        {
            FontRun run = runs[r];
            LineMetrics metrics = MetricsOf(run.Font, styles[r].Size * run.Scale, styles[r].Size);
            if (run.Orientation != RunOrientation.Horizontal)
            {
                metrics = Centered(in metrics);
            }

            ascent = MathF.Max(ascent, metrics.Ascent);
            descent = MathF.Max(descent, metrics.Descent);
            gap = MathF.Max(gap, metrics.LineGap);
            size = MathF.Max(size, metrics.Size);
        }

        return new LineMetrics(ascent, descent, gap, size);
    }

    // The metrics of a font at an em size (the size asked for times the fallback's scale), for a range of a size.
    private static LineMetrics MetricsOf(Font font, float emSize, float size)
    {
        float scale = emSize / font.UnitsPerEm;
        return new LineMetrics(font.Ascent * scale, font.Descent * scale, font.LineGap * scale, size);
    }
}
