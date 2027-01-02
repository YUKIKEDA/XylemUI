using System.Collections.Immutable;
using System.Numerics;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// Sets the style, the look, and the input of a node (design §2.13, "The component API"). Each writes to the node's tree at once and
/// returns the same element; lengths are in logical pixels. The overloads that take a signal call <see cref="Bind{T}"/>.
/// </summary>
public static partial class ElementExtensions
{
    /// <summary>
    /// Sets the width of the node's border box.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="width">The width, finite and at or above 0.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative or not a finite number.</exception>
    [UiThreadOnly]
    public static Element Width(this Element element, float width)
    {
        Length value = Length.Px(Check(width, nameof(width)));
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.Width.Equals(value) ? element : Write(element, tree, style with { Width = value });
    }

    /// <summary>
    /// Sets the height of the node's border box.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="height">The height, finite and at or above 0.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="height"/> is negative or not a finite number.</exception>
    [UiThreadOnly]
    public static Element Height(this Element element, float height)
    {
        Length value = Length.Px(Check(height, nameof(height)));
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.Height.Equals(value) ? element : Write(element, tree, style with { Height = value });
    }

    /// <summary>
    /// Marks the node as a straight line whose width or height, given in logical pixels, is its thickness (design §6.1.1): the line
    /// takes and is drawn with the nearest whole number of physical pixels, a half going to the greater one, and at least one. A line
    /// of 1 is then 1 pixel at 100 % and 125 %, and 2 pixels at 150 % and 175 %, at every place. Without the mark, only the edges of
    /// a thin box go on pixels, and at 125 % or 150 % its thickness differs from place to place.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="axis">The side that is the thickness: <see cref="LineAxis.Height"/> for a horizontal line. A size other than a
    /// number of logical pixels is left as it is.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="axis"/> is not a value of its enum.</exception>
    [UiThreadOnly]
    public static Element PixelThickness(this Element element, LineAxis axis)
    {
        if (axis > LineAxis.Height)
        {
            throw new ArgumentOutOfRangeException(nameof(axis), axis, "The axis is not a value of LineAxis.");
        }

        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.Line == axis ? element : Write(element, tree, style with { Line = axis });
    }

    /// <summary>
    /// Sets the width of the node's border box as a fraction of the width of its parent's content box, as a CSS percentage
    /// width does (design §2.13, "The component API"): 1 is the parent's whole width, and the width follows when the parent's
    /// changes.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="fraction">The fraction, finite and at or above 0; 0.5 is half the parent's width, and above 1 is wider than
    /// the parent.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fraction"/> is negative or not a finite number.</exception>
    [UiThreadOnly]
    public static Element WidthFraction(this Element element, float fraction)
    {
        Length value = Length.Percent(Check(fraction, nameof(fraction)));
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.Width.Equals(value) ? element : Write(element, tree, style with { Width = value });
    }

    /// <summary>
    /// Sets the height of the node's border box as a fraction of the height of its parent's content box, as a CSS percentage
    /// height does (design §2.13, "The component API"): 1 is the parent's whole height, and the height follows when the parent's
    /// changes.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="fraction">The fraction, finite and at or above 0; 0.5 is half the parent's height, and above 1 is taller than
    /// the parent.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fraction"/> is negative or not a finite number.</exception>
    [UiThreadOnly]
    public static Element HeightFraction(this Element element, float fraction)
    {
        Length value = Length.Percent(Check(fraction, nameof(fraction)));
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.Height.Equals(value) ? element : Write(element, tree, style with { Height = value });
    }

    /// <summary>
    /// Sets the smallest width of the node's border box, as CSS's <c>min-width</c> does (design §2.13, "The component API"): the
    /// layout gives the node at least this width, also when its content or the width it is given is narrower.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="width">The smallest width, finite and at or above 0.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative or not a finite number.</exception>
    [UiThreadOnly]
    public static Element MinWidth(this Element element, float width)
    {
        Length value = Length.Px(Check(width, nameof(width)));
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.MinWidth.Equals(value) ? element : Write(element, tree, style with { MinWidth = value });
    }

    /// <summary>
    /// Sets the smallest height of the node's border box, as CSS's <c>min-height</c> does (design §2.13, "The component API"): the
    /// layout gives the node at least this height, also when its content or the height it is given is shorter.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="height">The smallest height, finite and at or above 0.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="height"/> is negative or not a finite number.</exception>
    [UiThreadOnly]
    public static Element MinHeight(this Element element, float height)
    {
        Length value = Length.Px(Check(height, nameof(height)));
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.MinHeight.Equals(value) ? element : Write(element, tree, style with { MinHeight = value });
    }

    /// <summary>
    /// Sets the largest width of the node's border box, as CSS's <c>max-width</c> does (design §13.1, "The other parts"): the layout
    /// gives the node at most this width, also when its content or the width it is given is wider. A smallest width above it wins.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="width">The largest width, finite and at or above 0.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative or not a finite number.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element MaxWidth(this Element element, float width)
    {
        UiThread.VerifyAccess();
        Length value = Length.Px(Check(width, nameof(width)));
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.MaxWidth.Equals(value) ? element : Write(element, tree, style with { MaxWidth = value });
    }

    /// <summary>
    /// Sets the largest height of the node's border box, as CSS's <c>max-height</c> does (design §13.1, "The other parts"): the
    /// layout gives the node at most this height, also when its content or the height it is given is taller. A smallest height
    /// above it wins.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="height">The largest height, finite and at or above 0.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="height"/> is negative or not a finite number.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element MaxHeight(this Element element, float height)
    {
        UiThread.VerifyAccess();
        Length value = Length.Px(Check(height, nameof(height)));
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.MaxHeight.Equals(value) ? element : Write(element, tree, style with { MaxHeight = value });
    }

    /// <summary>
    /// Sets the padding on all four sides.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="all">The padding, finite and at or above 0.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="all"/> is negative or not a finite number.</exception>
    [UiThreadOnly]
    public static Element Padding(this Element element, float all)
    {
        UiThread.VerifyAccess();
        float a = Check(all, nameof(all));
        return Padding(element, a, a);
    }

    /// <summary>
    /// Sets the padding on the left and right, and on the top and bottom.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="horizontal">The left and right padding, finite and at or above 0.</param>
    /// <param name="vertical">The top and bottom padding, finite and at or above 0.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A padding is negative or not a finite number.</exception>
    [UiThreadOnly]
    public static Element Padding(this Element element, float horizontal, float vertical)
    {
        UiThread.VerifyAccess();
        float h = Check(horizontal, nameof(horizontal));
        float v = Check(vertical, nameof(vertical));
        var value = EdgeInsets.Px(h, v, h, v);
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.Padding.Equals(value) ? element : Write(element, tree, style with { Padding = value });
    }

    /// <summary>
    /// Sets the padding on each side (design §13.1, "The button group": Fluent's compound button has more padding below than above).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="left">The left padding, finite and at or above 0.</param>
    /// <param name="top">The top padding, finite and at or above 0.</param>
    /// <param name="right">The right padding, finite and at or above 0.</param>
    /// <param name="bottom">The bottom padding, finite and at or above 0.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A padding is negative or not a finite number.</exception>
    [UiThreadOnly]
    public static Element Padding(this Element element, float left, float top, float right, float bottom)
    {
        UiThread.VerifyAccess();
        float l = Check(left, nameof(left));
        float t = Check(top, nameof(top));
        float r = Check(right, nameof(right));
        float b = Check(bottom, nameof(bottom));
        var value = EdgeInsets.Px(l, t, r, b);
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.Padding.Equals(value) ? element : Write(element, tree, style with { Padding = value });
    }

    /// <summary>
    /// Sets the margin on all four sides, outside the node's border box (CSS's <c>margin</c>, design §13.1, "The other parts"). A
    /// negative margin pulls the node and the siblings after it over the space before it, as a stack of avatars overlaps.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="all">The margin, a finite number; negative values are allowed.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="all"/> is not a finite number.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element Margin(this Element element, float all)
    {
        UiThread.VerifyAccess();
        float a = CheckFinite(all, nameof(all));
        var value = EdgeInsets.Margin(a);
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.Margin.Equals(value) ? element : Write(element, tree, style with { Margin = value });
    }

    /// <summary>
    /// Sets the margin on the left and right, and on the top and bottom, outside the node's border box (CSS's <c>margin</c>, design
    /// §13.1, "The other parts").
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="horizontal">The left and right margin, a finite number; negative values are allowed.</param>
    /// <param name="vertical">The top and bottom margin, a finite number; negative values are allowed.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A margin is not a finite number.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element Margin(this Element element, float horizontal, float vertical)
    {
        UiThread.VerifyAccess();
        float h = CheckFinite(horizontal, nameof(horizontal));
        float v = CheckFinite(vertical, nameof(vertical));
        var value = EdgeInsets.Margin(h, v, h, v);
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.Margin.Equals(value) ? element : Write(element, tree, style with { Margin = value });
    }

    /// <summary>
    /// Sets the margin on each side, outside the node's border box (CSS's <c>margin</c>, design §13.1, "The other parts"). The sides
    /// are physical: right-to-left text does not swap left and right.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="left">The left margin, a finite number; negative values are allowed.</param>
    /// <param name="top">The top margin, a finite number; negative values are allowed.</param>
    /// <param name="right">The right margin, a finite number; negative values are allowed.</param>
    /// <param name="bottom">The bottom margin, a finite number; negative values are allowed.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A margin is not a finite number.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element Margin(this Element element, float left, float top, float right, float bottom)
    {
        UiThread.VerifyAccess();
        float l = CheckFinite(left, nameof(left));
        float t = CheckFinite(top, nameof(top));
        float r = CheckFinite(right, nameof(right));
        float b = CheckFinite(bottom, nameof(bottom));
        var value = EdgeInsets.Margin(l, t, r, b);
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.Margin.Equals(value) ? element : Write(element, tree, style with { Margin = value });
    }

    /// <summary>
    /// Takes the node out of its parent's layout and places it by the sides given, as CSS's <c>position: absolute</c> with
    /// <c>left</c>, <c>top</c>, <c>right</c>, and <c>bottom</c> does (design §13.1, "The other parts"). The distances are from the
    /// parent's padding box, always the parent's (design §3.2). A side that is <see langword="null"/> is <c>auto</c>: the size or
    /// the place where the node would be in the parent's layout decides it. Each call sets all four sides, and the sides are
    /// physical: right-to-left text does not swap left and right. It takes away a pin that <see cref="Pinned"/> gave: of the two,
    /// the later call wins (Issue #1574).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="left">The distance of the node's left side from the parent's, a finite number, or <see langword="null"/>.</param>
    /// <param name="top">The distance of the node's top side from the parent's, a finite number, or <see langword="null"/>.</param>
    /// <param name="right">The distance of the node's right side from the parent's, a finite number, or
    /// <see langword="null"/>.</param>
    /// <param name="bottom">The distance of the node's bottom side from the parent's, a finite number, or
    /// <see langword="null"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A side is not <see langword="null"/> and not a finite number.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element Absolute(this Element element, float? left = null, float? top = null, float? right = null, float? bottom = null)
    {
        UiThread.VerifyAccess();
        var inset = new EdgeInsets<LengthPercentageAuto>(
            InsetSide(left, nameof(left)),
            InsetSide(top, nameof(top)),
            InsetSide(right, nameof(right)),
            InsetSide(bottom, nameof(bottom))
        );
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.Position == Position.Absolute && !style.Pinned && style.Inset.Equals(inset)
            ? element
            : Write(element, tree, style with { Position = Position.Absolute, Pinned = false, Inset = inset });
    }

    /// <summary>
    /// Sets the gap between the children of a column, a row, or a virtualized list, or between the columns and the rows of a grid.
    /// </summary>
    /// <param name="element">The column, the row, the virtualized list, or the grid.</param>
    /// <param name="gap">The gap, finite and at or above 0.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="gap"/> is negative or not a finite number.</exception>
    /// <exception cref="ArgumentException">The node is a virtualized list that lays its items out as tiles: the tiles take their
    /// spaces from <see cref="TileLayout"/>.</exception>
    /// <exception cref="InvalidOperationException">The node is not a column, a row, a grid, or a virtualized list.</exception>
    [UiThreadOnly]
    public static Element Gap(this Element element, float gap)
    {
        var g = LengthPercentage.Px(Check(gap, nameof(gap)));
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        LayoutAlgorithm algorithm = style.Algorithm.WithGap(g)
            ?? throw new InvalidOperationException("Only a column, a row, a grid, or a virtualized list has a gap between its children.");
        return ReferenceEquals(algorithm, style.Algorithm) ? element : Write(element, tree, style with { Algorithm = algorithm });
    }

    /// <summary>
    /// Sets how a column, a row, or a grid distributes its free space (CSS's <c>justify-content</c>, design §2.13, "The alignment of
    /// a container"): a column's or a row's along the main axis of each line, a grid's around and between its columns. The same
    /// value again changes nothing.
    /// </summary>
    /// <param name="element">The column, the row, or the grid.</param>
    /// <param name="value">The distribution.</param>
    /// <param name="overflow">What happens when the content is larger than the room: <see cref="OverflowAlignment.Safe"/> puts it
    /// at the start, and goes with <c>Start</c>, <c>End</c>, <c>FlexStart</c>, <c>FlexEnd</c>, and <c>Center</c> only.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a value of
    /// <see cref="XylemUI.JustifyContent"/>, or <paramref name="overflow"/> not one of <see cref="OverflowAlignment"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="overflow"/> is <see cref="OverflowAlignment.Safe"/> with a value that
    /// is not a position.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the node is not a column, a row, or a
    /// grid.</exception>
    [UiThreadOnly]
    public static Element JustifyContent(this Element element, JustifyContent value, OverflowAlignment overflow = OverflowAlignment.Default)
    {
        UiThread.VerifyAccess();
        return Align(
            element,
            new ContainerAlignment(JustifyContent: Content(value, overflow)),
            "JustifyContent and AlignItems work on a column, a row, or a grid only."
        );
    }

    /// <summary>
    /// Sets where a column, a row, or a grid puts its children across (CSS's <c>align-items</c>, design §2.13, "The alignment of a
    /// container"): a column's or a row's across each line, a grid's along the height of each cell. A child's own alignment wins.
    /// The same value again changes nothing.
    /// </summary>
    /// <param name="element">The column, the row, or the grid.</param>
    /// <param name="value">The alignment.</param>
    /// <param name="overflow">What happens when a child is larger than its room: <see cref="OverflowAlignment.Safe"/> puts it at
    /// the start, and goes with <c>Start</c>, <c>End</c>, <c>FlexStart</c>, <c>FlexEnd</c>, <c>Center</c>, <c>SelfStart</c>, and
    /// <c>SelfEnd</c> only.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a value of
    /// <see cref="XylemUI.AlignItems"/>, or <paramref name="overflow"/> not one of <see cref="OverflowAlignment"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="overflow"/> is <see cref="OverflowAlignment.Safe"/> with a value that
    /// is not a position.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the node is not a column, a row, or a
    /// grid.</exception>
    [UiThreadOnly]
    public static Element AlignItems(this Element element, AlignItems value, OverflowAlignment overflow = OverflowAlignment.Default)
    {
        UiThread.VerifyAccess();
        return Align(
            element,
            new ContainerAlignment(AlignItems: Item(value, overflow)),
            "JustifyContent and AlignItems work on a column, a row, or a grid only."
        );
    }

    /// <summary>
    /// Sets how a container distributes the space across its lines (CSS's <c>align-content</c>, design §2.13, "The alignment of one
    /// child, the lines, and overflow"): a column's or a row's lines across, a grid's rows along its height, and a block's children
    /// together along its height. A row or a column of one line, as every one is that does not wrap, gives that line its whole
    /// cross size (a row's height, a column's width), so the value changes nothing there. The same value again changes nothing.
    /// </summary>
    /// <param name="element">The column, the row, the grid, or the block.</param>
    /// <param name="value">The distribution.</param>
    /// <param name="overflow">What happens when the content is larger than the room: <see cref="OverflowAlignment.Safe"/> puts it
    /// at the start, and goes with <c>Start</c>, <c>End</c>, <c>FlexStart</c>, <c>FlexEnd</c>, and <c>Center</c> only.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a value of
    /// <see cref="XylemUI.JustifyContent"/>, or <paramref name="overflow"/> not one of <see cref="OverflowAlignment"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="overflow"/> is <see cref="OverflowAlignment.Safe"/> with a value that
    /// is not a position.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the node is not a column, a row, a
    /// grid, or a block: a virtualized list, a viewbox, a table's row of cells, and a text leaf throw.</exception>
    [UiThreadOnly]
    public static Element AlignContent(this Element element, JustifyContent value, OverflowAlignment overflow = OverflowAlignment.Default)
    {
        UiThread.VerifyAccess();
        return Align(
            element,
            new ContainerAlignment(AlignContent: Content(value, overflow)),
            "AlignContent works on a column, a row, a grid, or a block only."
        );
    }

    /// <summary>
    /// Sets where a grid or a block puts its children along the inline axis (CSS's <c>justify-items</c>, design §2.13, "The
    /// alignment of one child, the lines, and overflow"): a grid's in the width of each cell, a block's in its content box. A child's
    /// own <see cref="JustifySelf"/> wins. The same value again changes nothing.
    /// </summary>
    /// <param name="element">The grid or the block.</param>
    /// <param name="value">The alignment.</param>
    /// <param name="overflow">What happens when a child is larger than its room: <see cref="OverflowAlignment.Safe"/> puts it at
    /// the start, and goes with <c>Start</c>, <c>End</c>, <c>FlexStart</c>, <c>FlexEnd</c>, <c>Center</c>, <c>SelfStart</c>, and
    /// <c>SelfEnd</c> only.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a value of
    /// <see cref="XylemUI.AlignItems"/>, or <paramref name="overflow"/> not one of <see cref="OverflowAlignment"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="overflow"/> is <see cref="OverflowAlignment.Safe"/> with a value that
    /// is not a position.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the node is not a grid or a block: a
    /// column, a row, a virtualized list, a viewbox, a table's row of cells, and a text leaf throw.</exception>
    [UiThreadOnly]
    public static Element JustifyItems(this Element element, AlignItems value, OverflowAlignment overflow = OverflowAlignment.Default)
    {
        UiThread.VerifyAccess();
        return Align(element, new ContainerAlignment(JustifyItems: Item(value, overflow)), "JustifyItems works on a grid or a block only.");
    }

    /// <summary>
    /// Sets where the node itself goes across its line or along the height of its cell, in place of its parent's
    /// <see cref="AlignItems(Element, XylemUI.AlignItems, OverflowAlignment)"/> (CSS's <c>align-self</c>, design §2.13, "The
    /// alignment of one child, the lines, and overflow"); <see langword="null"/> follows the parent again. Any node takes it, and
    /// it does nothing where CSS reads none: in a block's flow, in a virtualized list, a viewbox, or a table's row of cells. An
    /// absolute child with both a top and a bottom inset reads it whatever its parent; with one of them, it does not. The same
    /// value again changes nothing.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="value">The alignment, or <see langword="null"/> to follow the parent.</param>
    /// <param name="overflow">What happens when the node is larger than its room: <see cref="OverflowAlignment.Safe"/> puts it at
    /// the start, and goes with <c>Start</c>, <c>End</c>, <c>FlexStart</c>, <c>FlexEnd</c>, <c>Center</c>, <c>SelfStart</c>, and
    /// <c>SelfEnd</c> only.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a value of
    /// <see cref="XylemUI.AlignItems"/>, or <paramref name="overflow"/> not one of <see cref="OverflowAlignment"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="overflow"/> is <see cref="OverflowAlignment.Safe"/> with
    /// <see langword="null"/>, which follows the parent's overflow too, or with a value that is not a position.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element AlignSelf(this Element element, AlignItems? value, OverflowAlignment overflow = OverflowAlignment.Default)
    {
        UiThread.VerifyAccess();
        ItemAlignment? own = Self(value, overflow);
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.AlignSelf == own ? element : Write(element, tree, style with { AlignSelf = own });
    }

    /// <summary>
    /// Sets where the node itself goes along the inline axis, in place of its parent's
    /// <see cref="JustifyItems(Element, XylemUI.AlignItems, OverflowAlignment)"/> (CSS's <c>justify-self</c>, design §2.13, "The
    /// alignment of one child, the lines, and overflow"): in a block's content box, or in the width of its grid cell;
    /// <see langword="null"/> follows the parent again. Any node takes it, and it does nothing where CSS reads none: in a row's or a
    /// column's flow, in a virtualized list, a viewbox, or a table's row of cells. An absolute child with both a left and a right
    /// inset reads it whatever its parent; with one of them, it does not. The same value again changes nothing.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="value">The alignment, or <see langword="null"/> to follow the parent.</param>
    /// <param name="overflow">What happens when the node is larger than its room: <see cref="OverflowAlignment.Safe"/> puts it at
    /// the start, and goes with <c>Start</c>, <c>End</c>, <c>FlexStart</c>, <c>FlexEnd</c>, <c>Center</c>, <c>SelfStart</c>, and
    /// <c>SelfEnd</c> only.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a value of
    /// <see cref="XylemUI.AlignItems"/>, or <paramref name="overflow"/> not one of <see cref="OverflowAlignment"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="overflow"/> is <see cref="OverflowAlignment.Safe"/> with
    /// <see langword="null"/>, which follows the parent's overflow too, or with a value that is not a position.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element JustifySelf(this Element element, AlignItems? value, OverflowAlignment overflow = OverflowAlignment.Default)
    {
        UiThread.VerifyAccess();
        ItemAlignment? own = Self(value, overflow);
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.JustifySelf == own ? element : Write(element, tree, style with { JustifySelf = own });
    }

    /// <summary>
    /// Lays the children of a row out from right to left, or those of a column from bottom to top, as CSS's
    /// <c>flex-direction: row-reverse</c> and <c>column-reverse</c> do (design §13.1, "The other parts"). The first child is at the
    /// end. A row or a column that is already reversed stays reversed and changes nothing.
    /// </summary>
    /// <param name="element">The row or the column.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the node is not a row or a
    /// column.</exception>
    [UiThreadOnly]
    public static Element Reverse(this Element element)
    {
        UiThread.VerifyAccess();
        UiTree tree = element.TreeOrThrow();
        LayoutStyle style = tree.WrittenStyleOf(element.Node);
        LayoutAlgorithm algorithm = style.Algorithm.WithReversedDirection()
            ?? throw new InvalidOperationException("Reverse works on a row or a column only.");
        if (!ReferenceEquals(algorithm, style.Algorithm))
        {
            tree.SetStyle(element.Node, style with { Algorithm = algorithm });
        }

        return element;
    }

    /// <summary>
    /// Places the node in its grid's columns: from line <paramref name="start"/> across <paramref name="span"/> columns (CSS's
    /// <c>grid-column: start / span n</c>, design §3.3). Line 1 is the start of the explicit grid and -1 its end.
    /// </summary>
    /// <param name="element">A child of a grid.</param>
    /// <param name="start">The start line, from -10,001 to 10,001; 0 leaves the column to the auto-placement.</param>
    /// <param name="span">The number of columns, from 1 to 10,000.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> or <paramref name="span"/> is out of its range.</exception>
    public static Element GridColumn(this Element element, int start, int span = 1) => GridColumn(element, GridLine.At(start), GridLine.Span(span));

    /// <summary>
    /// Places the node in its grid's columns between two lines, or a line and a span (CSS's <c>grid-column</c>, design §3.3).
    /// </summary>
    /// <param name="element">A child of a grid.</param>
    /// <param name="start">The start line, a span, or <see cref="GridLine.Auto"/>.</param>
    /// <param name="end">The end line, a span, or <see cref="GridLine.Auto"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    [UiThreadOnly]
    public static Element GridColumn(this Element element, GridLine start, GridLine end)
    {
        var value = new GridPlacement(start, end);
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.GridColumn.Equals(value) ? element : Write(element, tree, style with { GridColumn = value });
    }

    /// <summary>
    /// Places the node in its grid's rows: from line <paramref name="start"/> across <paramref name="span"/> rows (CSS's
    /// <c>grid-row: start / span n</c>, design §3.3).
    /// </summary>
    /// <param name="element">A child of a grid.</param>
    /// <param name="start">The start line, from -10,001 to 10,001; 0 leaves the row to the auto-placement.</param>
    /// <param name="span">The number of rows, from 1 to 10,000.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> or <paramref name="span"/> is out of its range.</exception>
    public static Element GridRow(this Element element, int start, int span = 1) => GridRow(element, GridLine.At(start), GridLine.Span(span));

    /// <summary>
    /// Places the node in its grid's rows between two lines, or a line and a span (CSS's <c>grid-row</c>, design §3.3).
    /// </summary>
    /// <param name="element">A child of a grid.</param>
    /// <param name="start">The start line, a span, or <see cref="GridLine.Auto"/>.</param>
    /// <param name="end">The end line, a span, or <see cref="GridLine.Auto"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    [UiThreadOnly]
    public static Element GridRow(this Element element, GridLine start, GridLine end)
    {
        var value = new GridPlacement(start, end);
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.GridRow.Equals(value) ? element : Write(element, tree, style with { GridRow = value });
    }

    /// <summary>
    /// Sets the order in which a grid's auto-placement algorithm fills the cells: row by row (the default) or column by column.
    /// </summary>
    /// <param name="element">The grid.</param>
    /// <param name="flow">The order.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">The node is not a grid.</exception>
    [UiThreadOnly]
    public static Element AutoFlow(this Element element, GridAutoFlow flow) =>
        GridProperties(element, flow, static (props, flow) => props.AutoFlow == flow ? null : props with { AutoFlow = flow });

    /// <summary>
    /// Sets the sizes of the columns a grid adds past its explicit columns, in turn (CSS's <c>grid-auto-columns</c>); none sizes
    /// them as <see cref="Track.Auto"/>.
    /// </summary>
    /// <param name="element">The grid.</param>
    /// <param name="tracks">The sizes.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">The node is not a grid.</exception>
    [UiThreadOnly]
    public static Element AutoColumns(this Element element, params ReadOnlySpan<TrackSize> tracks)
    {
        return GridProperties(element, tracks, static (props, tracks) =>
            props.AutoColumns.AsSpan().SequenceEqual(tracks) ? null : props with { AutoColumns = [.. tracks] }
        );
    }

    /// <summary>
    /// Sets the sizes of the rows a grid adds past its explicit rows, in turn (CSS's <c>grid-auto-rows</c>); none sizes them as
    /// <see cref="Track.Auto"/>.
    /// </summary>
    /// <param name="element">The grid.</param>
    /// <param name="tracks">The sizes.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">The node is not a grid.</exception>
    [UiThreadOnly]
    public static Element AutoRows(this Element element, params ReadOnlySpan<TrackSize> tracks)
    {
        return GridProperties(element, tracks, static (props, tracks) =>
            props.AutoRows.AsSpan().SequenceEqual(tracks) ? null : props with { AutoRows = [.. tracks] }
        );
    }

    /// <summary>
    /// Sets the border on all four sides: its width, which the layout reads, and its paint.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="width">The width, finite and at or above 0.</param>
    /// <param name="paint">The paint.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative or not a finite number.</exception>
    [UiThreadOnly]
    public static Element Border(this Element element, float width, Paint paint)
    {
        var edges = EdgeInsets.All(Check(width, nameof(width)));
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        if (!style.Border.Equals(edges))
        {
            _ = Write(element, tree, style with { Border = edges });
        }

        tree.SetBorderPaint(element.Node, paint);
        return element;
    }

    /// <summary>
    /// Sets the border with a width for each side, which the layout reads, and its paint (design §13.1, "The button group": the parts
    /// a split button, a button group, and a segmented button join share a border, so the side where one meets the next has none).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="widths">The width of each side, finite and at or above 0.</param>
    /// <param name="paint">The paint.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A width is negative or not a finite number.</exception>
    [UiThreadOnly]
    public static Element Border(this Element element, BorderWidths widths, Paint paint)
    {
        var edges = new EdgeInsets<LengthPercentage>(
            LengthPercentage.Px(Check(widths.Left, nameof(widths))),
            LengthPercentage.Px(Check(widths.Top, nameof(widths))),
            LengthPercentage.Px(Check(widths.Right, nameof(widths))),
            LengthPercentage.Px(Check(widths.Bottom, nameof(widths)))
        );
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        if (!style.Border.Equals(edges))
        {
            _ = Write(element, tree, style with { Border = edges });
        }

        tree.SetBorderPaint(element.Node, paint);
        return element;
    }

    /// <summary>
    /// Sets the paint of the border and leaves its width: the node is drawn again with no layout (design §13.2). A theme's effect
    /// writes the border's color with it at each change of the theme, and the width with <see cref="Border(Element, float, Paint)"/> only when the width
    /// changes.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="paint">The paint.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element BorderPaint(this Element element, Paint paint)
    {
        element.TreeOrThrow().SetBorderPaint(element.Node, paint);
        return element;
    }

    /// <summary>
    /// Sets the size of text (design §2.13, "The text style a container gives"): a text node's own, or, on another node, the size
    /// the text nodes below it take where neither they nor a nearer node set one. Only the text nodes whose size changes are laid
    /// out again; the same value again changes nothing.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="size">The size in logical pixels per em, finite and greater than 0.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a finite number greater than 0.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element FontSize(this Element element, float size)
    {
        UiThread.VerifyAccess();
        if (!float.IsFinite(size) || size <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The text size is not finite and greater than 0.");
        }

        return WriteTextStyle(element, new InheritedTextStyle { Fields = TextStyleFields.Size, Size = size });
    }

    /// <summary>
    /// Sets the weight of the font of text (design §2.13, "The text style a container gives"): a text node's own, or, on another
    /// node, the weight the text nodes below it take where neither they nor a nearer node set one. The same value again changes
    /// nothing.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="value">The weight.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element FontWeight(this Element element, FontWeight value)
    {
        UiThread.VerifyAccess();
        return WriteTextStyle(element, new InheritedTextStyle { Fields = TextStyleFields.Weight, Weight = value });
    }

    /// <summary>
    /// Sets the slant of the font of text (design §2.13, "The text style a container gives"): a text node's own, or, on another
    /// node, the slant the text nodes below it take where neither they nor a nearer node set one. The same value again changes
    /// nothing.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="value">The slant.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a value of
    /// <see cref="XylemUI.Text.FontSlant"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element FontSlant(this Element element, FontSlant value)
    {
        UiThread.VerifyAccess();

        // A range check, not Enum.IsDefined, which allocated 5,096 B again on its first calls after each blocking collection
        // (NativeAOT, .NET 10.0.15; docs/benchmarks/ts1-text-style.md, "Enum.IsDefined").
        if ((uint)value > (uint)global::XylemUI.Text.FontSlant.Oblique)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The slant is a value of FontSlant.");
        }

        return WriteTextStyle(element, new InheritedTextStyle { Fields = TextStyleFields.Slant, Slant = value });
    }

    /// <summary>
    /// Sets the stretch of the font of text (design §2.13, "The text style a container gives"): a text node's own, or, on another
    /// node, the stretch the text nodes below it take where neither they nor a nearer node set one. The same value again changes
    /// nothing.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="value">The stretch.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a value of
    /// <see cref="XylemUI.Text.FontStretch"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element FontStretch(this Element element, FontStretch value)
    {
        UiThread.VerifyAccess();

        // A range check, not Enum.IsDefined, which allocated 5,096 B again on its first calls after each blocking collection
        // (NativeAOT, .NET 10.0.15; docs/benchmarks/ts1-text-style.md, "Enum.IsDefined").
        if (value is < global::XylemUI.Text.FontStretch.UltraCondensed or > global::XylemUI.Text.FontStretch.UltraExpanded)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The stretch is a value of FontStretch.");
        }

        return WriteTextStyle(element, new InheritedTextStyle { Fields = TextStyleFields.Stretch, Stretch = value });
    }

    /// <summary>
    /// Sets the family of the font of text (design §2.13, "The text style a container gives"): a text node's own, or, on another
    /// node, the family the text nodes below it take where neither they nor a nearer node set one. <see langword="null"/> is the
    /// OS's UI font as a value of its own (design §4.5), not "take the ancestors'". The same value again changes nothing.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="family">The family name, registered with <see cref="AppFonts"/> or one of the OS's; <see langword="null"/> for
    /// the OS's UI font.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element FontFamily(this Element element, string? family)
    {
        UiThread.VerifyAccess();
        return WriteTextStyle(element, new InheritedTextStyle { Fields = TextStyleFields.Family, Family = family });
    }

    /// <summary>
    /// Sets the height of a line of text in logical pixels, as Avalonia's <c>TextBlock.LineHeight</c> (design §2.13, "The text
    /// style a container gives"): a text node's own, or, on another node, the height the text nodes below it take where neither
    /// they nor a nearer node set one. A text node that takes another size keeps the height in pixels. The same value again
    /// changes nothing.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="height">The height in logical pixels, finite and greater than 0.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="height"/> is not a finite number greater than 0.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element LineHeight(this Element element, float height)
    {
        UiThread.VerifyAccess();
        if (!float.IsFinite(height) || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, "The line height is not finite and greater than 0.");
        }

        return WriteTextStyle(element, new InheritedTextStyle { Fields = TextStyleFields.LineHeight, LineHeight = height });
    }

    /// <summary>
    /// Sets the direction the node and the nodes below it are laid out in (design §3.5): right to left, a row starts at the right, and
    /// the start and the end of every alignment across change places. A nearer node with a direction wins for the nodes below it.
    /// <see langword="null"/>, the default, follows the node above. The same value again changes nothing. Internal until every part
    /// follows the direction (row P03b9).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="value">The direction, or <see langword="null"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a value of <see cref="global::XylemUI.Direction"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    internal static Element Direction(this Element element, global::XylemUI.Direction? value)
    {
        UiThread.VerifyAccess();
        if (value is { } given && (uint)given > (uint)global::XylemUI.Direction.Rtl)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The direction is a value of Direction.");
        }

        element.TreeOrThrow().SetDirection(element.Node, value);
        return element;
    }

    /// <summary>
    /// Sets where each line of text is placed in its node's content box (design §4.12): a text node's own, or, on another node, the
    /// alignment the text nodes below it take where neither they nor a nearer node set one; <see cref="TextAlignment.Start"/> where
    /// none does. Start and End change places in text that runs right to left. A text node's size does not change; its lines move
    /// in the room its box has past them, or, with <see cref="TextAlignment.Justify"/>, its wrapped lines widen to fill it. The
    /// same value again changes nothing.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="value">The alignment.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a value of
    /// <see cref="global::XylemUI.TextAlignment"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element TextAlignment(this Element element, global::XylemUI.TextAlignment value)
    {
        UiThread.VerifyAccess();

        // A range check, not Enum.IsDefined (FontSlant above).
        if ((uint)value > (uint)global::XylemUI.TextAlignment.Justify)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The alignment is a value of TextAlignment.");
        }

        return WriteTextStyle(element, new InheritedTextStyle { Fields = TextStyleFields.Alignment, Alignment = value });
    }

    /// <summary>
    /// Sets how the spaces around Japanese punctuation are set (design §4.14): a text node's own, or, on another node, the spacing
    /// the text nodes below it take where neither they nor a nearer node set one; <see cref="global::XylemUI.TextSpacing.Default"/>
    /// where none does. The value is one whole: <see cref="global::XylemUI.TextSpacing.None"/> turns every adjustment off. A new
    /// value shapes the text nodes again; the same value again changes nothing.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="value">The adjustments that are on.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> has a bit that is not a value of
    /// <see cref="global::XylemUI.TextSpacing"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element TextSpacing(this Element element, global::XylemUI.TextSpacing value)
    {
        UiThread.VerifyAccess();
        if ((value & ~global::XylemUI.TextSpacing.TrimPunctuation) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The spacing is a combination of the values of TextSpacing.");
        }

        return WriteTextStyle(element, new InheritedTextStyle { Fields = TextStyleFields.Spacing, Spacing = value });
    }

    /// <summary>
    /// Sets what decides the direction each paragraph of text is read in (design §4.2): a text node's own, or, on another node, the
    /// value the text nodes below it take where neither they nor a nearer node set one; <see cref="TextReadingOrder.Content"/> where
    /// none does. The lines stay at the side the layout's direction starts at. A new value shapes the text nodes again; the same
    /// value again changes nothing. A password field follows the layout's direction whatever this says.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="value">What decides the direction.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a value of <see cref="TextReadingOrder"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element ReadingOrder(this Element element, TextReadingOrder value)
    {
        UiThread.VerifyAccess();
        if ((uint)value > (uint)TextReadingOrder.Layout)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The reading order is a value of TextReadingOrder.");
        }

        return WriteTextStyle(element, new InheritedTextStyle { Fields = TextStyleFields.ReadingOrder, ReadingOrder = value });
    }

    /// <summary>
    /// Sets how a text node that does not fit its content box is cut with an ellipsis, "…" (design §4.13): a text node's own, or, on
    /// another node, the trimming the text nodes below it take where neither they nor a nearer node set one; none, on one line, where
    /// none does. The trimming and the most lines are one value, which is inherited whole. A trimmed text node shows at most
    /// <paramref name="maxLines"/> lines, and one line does not wrap; its automatic minimum width in a flex or grid container is 0. A
    /// text field's text is not trimmed. The same value again changes nothing.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="value">Where the text is cut.</param>
    /// <param name="maxLines">The most lines shown, 1 or more; more than 1 only with <see cref="global::XylemUI.TextTrimming.End"/>
    /// (or <see cref="global::XylemUI.TextTrimming.None"/>).</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a value of
    /// <see cref="global::XylemUI.TextTrimming"/>, or <paramref name="maxLines"/> is less than 1.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is <see cref="global::XylemUI.TextTrimming.Start"/> or
    /// <see cref="global::XylemUI.TextTrimming.Middle"/>, and <paramref name="maxLines"/> is more than 1.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element TextTrimming(this Element element, global::XylemUI.TextTrimming value, int maxLines = 1)
    {
        UiThread.VerifyAccess();

        // A range check, not Enum.IsDefined (FontSlant above).
        if ((uint)value > (uint)global::XylemUI.TextTrimming.Middle)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The trimming is a value of TextTrimming.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(maxLines, 1);
        if (maxLines > 1 && value is global::XylemUI.TextTrimming.Start or global::XylemUI.TextTrimming.Middle)
        {
            throw new ArgumentException("A text trimmed at its start or in its middle shows one line.", nameof(maxLines));
        }

        return WriteTextStyle(
            element,
            new InheritedTextStyle
            {
                Fields = TextStyleFields.Trimming,
                Trimming = value,
                TrimLines = maxLines,
            }
        );
    }

    /// <summary>
    /// Attaches a trimmed state to the node (design §4.13, "Whether it was trimmed"): after each layout, before the frame is drawn,
    /// it says whether a text node of the node's subtree was trimmed, a node hidden by <c>Hidden</c> and its subtree left out. A
    /// state attached to another node is moved to this one, and a node already laid out writes it at once.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="state">The state.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element TextTrimmed(this Element element, TextTrimmedState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        element.TreeOrThrow().SetTextTrimmedState(element.Node, state);
        return element;
    }

    /// <summary>
    /// Sets the language of a text node's text, which chooses the fonts (design §4.5). It works on a text node only: the language
    /// of the text below a container comes from the locale provided there (design §4.11).
    /// </summary>
    /// <param name="element">The text node.</param>
    /// <param name="language">The language.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">The node is not a text node.</exception>
    /// <exception cref="ArgumentException"><paramref name="language"/> is the default value.</exception>
    public static Element Language(this Element element, TextLanguage language)
    {
        element.TreeOrThrow().SetTextLanguage(element.Node, language);
        return element;
    }

    /// <summary>
    /// Sets the background.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="paint">The paint: a color or a gradient.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element Background(this Element element, Paint paint)
    {
        element.TreeOrThrow().SetBackground(element.Node, paint);
        return element;
    }

    /// <summary>
    /// Sets the background from a signal, written again whenever it changes.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="paint">The signal.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope to own the effect.</exception>
    public static Element Background(this Element element, IReadOnlySignal<Paint> paint) => Bind(element, NodeProperties.Background, paint);

    /// <summary>
    /// Sets the radius of the four corners, which the shadow, the background, the border, and the hit region take.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="radius">The radius.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element CornerRadius(this Element element, float radius)
    {
        element.TreeOrThrow().SetCornerRadii(element.Node, new CornerRadii(radius));
        return element;
    }

    /// <summary>
    /// Sets the radius of each corner, which the shadow, the background, the border, and the hit region take (design §13.1, "The
    /// button group": the parts a split button, a button group, and a segmented button join are square where they meet).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="radii">The radius of each corner.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element CornerRadius(this Element element, CornerRadii radii)
    {
        element.TreeOrThrow().SetCornerRadii(element.Node, radii);
        return element;
    }

    /// <summary>
    /// Sets the shadow under the box.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="shadow">The shadow.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element Shadow(this Element element, BoxShadow shadow)
    {
        element.TreeOrThrow().SetShadow(element.Node, shadow);
        return element;
    }

    /// <summary>
    /// Sets the color of text: a text node's own, or, for another node, the color the text nodes below it take when they have none of
    /// their own (design §5.0, "The color of text").
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="color">The color.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element Foreground(this Element element, Color color)
    {
        WriteForeground(element.TreeOrThrow(), element.Node, color);
        return element;
    }

    /// <summary>
    /// Sets the color of text from a signal, written again whenever it changes.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="color">The signal.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope to own the effect.</exception>
    public static Element Foreground(this Element element, IReadOnlySignal<Color> color) => Bind(element, NodeProperties.Foreground, color);

    /// <summary>
    /// Sets the shadows of text: a text node's own, or, for another node, those the text nodes below it take when they have none of their
    /// own (design §4.8). They replace the ones around them and are not added to them.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="shadows">
    /// The shadows, <see cref="XylemUI.TextShadows.None"/> for no shadow, or <see langword="null"/> to take the ones around the node.
    /// </param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element TextShadows(this Element element, TextShadows? shadows)
    {
        element.TreeOrThrow().SetTextShadows(element.Node, shadows);
        return element;
    }

    /// <summary>
    /// Sets the shadows of text from a signal, written again whenever it changes.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="shadows">The signal.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope to own the effect.</exception>
    public static Element TextShadows(this Element element, IReadOnlySignal<TextShadows?> shadows) =>
        Bind(element, NodeProperties.TextShadows, shadows);

    /// <summary>
    /// Sets the opacity of the node and its subtree.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="opacity">The opacity, from 0 to 1.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="opacity"/> is not a number from 0 to 1.</exception>
    public static Element Opacity(this Element element, float opacity)
    {
        element.TreeOrThrow().SetOpacity(element.Node, opacity);
        return element;
    }

    /// <summary>
    /// Sets the transform of the node and its subtree, about the center of its border box. It changes no layout.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="transform">The transform.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An element of <paramref name="transform"/> is not a finite number.</exception>
    public static Element Transform(this Element element, Matrix3x2 transform)
    {
        element.TreeOrThrow().SetTransform(element.Node, transform);
        return element;
    }

    /// <summary>
    /// Cuts the node and its subtree to a path (design §5.0, "An element's clip to a path"): the node's shadow, background and border, draw
    /// function, and text, and its subtree, are drawn and hit only inside it. The node's own focus ring (<see cref="PaintStyle.InnerRing"/>)
    /// is not cut, so that it is seen whole. The path is placed from the top left of the node's border box and moves and turns with the
    /// node's transform. A node has one: a second call, or <see cref="ClipToSize"/>, replaces the first. It changes no layout. The node is
    /// drawn into a layer: for a rectangle, or one with rounded corners, set the corner radii and <c>Overflow</c> instead.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="path">The path, whose <see cref="PathGeometry.FillRule"/> says what is inside; <see langword="null"/> for no clip. After
    /// one that can be written again is written, call this again.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element Clip(this Element element, PathGeometry? path)
    {
        UiThread.VerifyAccess();
        element.TreeOrThrow().SetClip(element.Node, path);
        return element;
    }

    /// <summary>
    /// Cuts the node and its subtree to a shape made for the node's size, as <see cref="Clip"/> cuts them to a path. The function is called
    /// when the node is drawn, first and each time the size of its border box has changed. An exception from it goes to
    /// <see cref="ErrorReporting"/>, and the shape before stays; before the first shape the node is not cut.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="shape">Writes the shape for a size.</param>
    /// <param name="fillRule">Which points are inside where the shape overlaps itself.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element ClipToSize(this Element element, ClipShape shape, FillRule fillRule = FillRule.NonZero)
    {
        UiThread.VerifyAccess();
        ArgumentNullException.ThrowIfNull(shape);
        element.TreeOrThrow().SetClip(element.Node, shape, fillRule);
        return element;
    }

    /// <summary>
    /// Cuts a rounded rectangle out of the node and its subtree (design §5.0, "The clip that cuts out", row R11): the node's shadow,
    /// background and border, draw function, and text, and its subtree, are drawn and hit only outside it. A circle is a rectangle
    /// whose radii are half its width and height. The rectangle is placed from the top left of the node's border box and moves and
    /// turns with the node's transform. A node has one: a second call replaces the first, and a width or a height of 0 cuts out
    /// nothing. It changes no layout.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="x">The left edge, in logical pixels from the left of the node's border box.</param>
    /// <param name="y">The top edge, from the top of the border box.</param>
    /// <param name="width">The width, finite and at or above 0.</param>
    /// <param name="height">The height, finite and at or above 0.</param>
    /// <param name="radii">The radius of each corner, finite and at or above 0; fitted as CSS fits them when two on a side sum past
    /// it.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An edge is not a finite number, or the width, the height, or a radius is
    /// negative or not a finite number.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element ClipOut(this Element element, float x, float y, float width, float height, CornerRadii radii)
    {
        UiThread.VerifyAccess();
        if (!float.IsFinite(x))
        {
            throw new ArgumentOutOfRangeException(nameof(x), x, "The clip's edges are finite numbers.");
        }

        if (!float.IsFinite(y))
        {
            throw new ArgumentOutOfRangeException(nameof(y), y, "The clip's edges are finite numbers.");
        }

        float w = Check(width, nameof(width));
        float h = Check(height, nameof(height));
        CheckRadius(radii.TopLeft);
        CheckRadius(radii.TopRight);
        CheckRadius(radii.BottomRight);
        CheckRadius(radii.BottomLeft);
        element.TreeOrThrow().SetClipOut(element.Node, new Rect(x, y, w, h), radii);
        return element;

        static void CheckRadius(float radius)
        {
            if (!(radius >= 0) || !float.IsFinite(radius))
            {
                throw new ArgumentOutOfRangeException(nameof(radii), radius, "The radius is a finite number at or above 0.");
            }
        }
    }

    /// <summary>
    /// Sets what the hovered state lays over the node's look.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="style">The values that replace the node's while the pointer is over it.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element Hovered(this Element element, PaintStyle style)
    {
        element.TreeOrThrow().SetHoveredStyle(element.Node, style);
        return element;
    }

    /// <summary>
    /// Sets what the pressed state lays over the node's hovered look.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="style">The values that replace the node's while the left button is down on it.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element Pressed(this Element element, PaintStyle style)
    {
        element.TreeOrThrow().SetPressedStyle(element.Node, style);
        return element;
    }

    /// <summary>
    /// Sets what the checked state lays over the node's own look, under the hovered and the pressed looks (design §13.1, "The
    /// pseudo-state Checked"): while the node is checked, as a toggle button is while its value is on. The looks lie in this order:
    /// the node's own, checked, selected, hovered, pressed, open, drag over, the three focus states, and disabled.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="style">The values that replace the node's while it is checked.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element Checked(this Element element, PaintStyle style)
    {
        element.TreeOrThrow().SetCheckedStyle(element.Node, style);
        return element;
    }

    /// <summary>
    /// Sets what the selected state lays over the node's checked look, under the hovered and the pressed looks (design §2.13): while
    /// the node is a selected row of a list, as a list box's row is while its key is selected. The looks lie in this order: the
    /// node's own, checked, selected, hovered, pressed, open, drag over, the three focus states, and disabled.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="style">The values that replace the node's while it is selected.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element Selected(this Element element, PaintStyle style)
    {
        element.TreeOrThrow().SetSelectedStyle(element.Node, style);
        return element;
    }

    /// <summary>
    /// Sets what the open state lays over the node's pressed look, under the focus states (design §2.13): while a popup opened against
    /// the node is open, a tooltip aside, from its opening to the start of its close (design §7.3, "The anchor's Open"). A menu's
    /// anchor, a menu bar's item, and a select's box show with it that their popup is open, while the focus is in the popup.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="style">The values that replace the node's while a popup is open against it.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element Open(this Element element, PaintStyle style)
    {
        element.TreeOrThrow().SetOpenStyle(element.Node, style);
        return element;
    }

    /// <summary>
    /// Sets what the focus-within state lays over the node's pressed look: while the node or one of its descendants has the focus.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="style">The values that replace the node's while the focus is in its subtree.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element FocusWithin(this Element element, PaintStyle style)
    {
        element.TreeOrThrow().SetFocusWithinStyle(element.Node, style);
        return element;
    }

    /// <summary>
    /// Sets what the focused state lays over the node's focus-within look: while the node has the focus and the window is active.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="style">The values that replace the node's while it has the focus.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element Focused(this Element element, PaintStyle style)
    {
        element.TreeOrThrow().SetFocusedStyle(element.Node, style);
        return element;
    }

    /// <summary>
    /// Sets what the focus-visible state lays over the node's focused look: while the node has the focus and the last input was the
    /// keyboard, the state that shows a focus ring (design §7, "Keys and the focus"). A press clears it; the next key brings it back.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="style">The values that replace the node's while its focus shows.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element FocusVisible(this Element element, PaintStyle style)
    {
        element.TreeOrThrow().SetFocusVisibleStyle(element.Node, style);
        return element;
    }

    /// <summary>
    /// Marks the node with a state group's key (design §2.13, "親の状態に従う子の見た目"): its descendants that hold a look of the key,
    /// such as <see cref="GroupHovered"/>, take it while the node is in that state. The node writes a hit region with no handler, so
    /// that the pointer over its padding, where no child is, hovers it.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="group">The key; one for each kind of part, shared by its instances.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
    [UiThreadOnly]
    public static Element StateGroup(this Element element, StateGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        element.TreeOrThrow().SetStateGroup(element.Node, group);
        return element;
    }

    /// <summary>
    /// Sets what the hovered state of the node's nearest ancestor marked with <paramref name="group"/> lays over the node's look, just
    /// under the node's own hovered look (design §2.13, "親の状態に従う子の見た目"). The ancestor is read at any depth; the node's own mark
    /// is not, and the walk ends at a popup's root. A node holds the looks of one key: a look of another key clears the ones before.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="group">The key of the ancestor's mark (<see cref="StateGroup(Element, XylemUI.StateGroup)"/>).</param>
    /// <param name="style">The values that replace the node's while the marked ancestor is hovered: while the pointer is over it or one of its descendants.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element GroupHovered(this Element element, StateGroup group, PaintStyle style)
    {
        element.TreeOrThrow().SetGroupStyle(element.Node, group, PseudoState.Hovered, style);
        return element;
    }

    /// <summary>
    /// Sets what the pressed state of the node's nearest ancestor marked with <paramref name="group"/> lays over the node's look, just
    /// under the node's own pressed look (design §2.13, "親の状態に従う子の見た目"). The ancestor is read at any depth; the node's own mark
    /// is not, and the walk ends at a popup's root. A node holds the looks of one key: a look of another key clears the ones before.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="group">The key of the ancestor's mark (<see cref="StateGroup(Element, XylemUI.StateGroup)"/>).</param>
    /// <param name="style">The values that replace the node's while the marked ancestor is pressed: while the left button is down on it or one of its descendants.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element GroupPressed(this Element element, StateGroup group, PaintStyle style)
    {
        element.TreeOrThrow().SetGroupStyle(element.Node, group, PseudoState.Pressed, style);
        return element;
    }

    /// <summary>
    /// Sets what the checked state of the node's nearest ancestor marked with <paramref name="group"/> lays over the node's look, just
    /// under the node's own checked look (design §2.13, "親の状態に従う子の見た目"). The ancestor is read at any depth; the node's own mark
    /// is not, and the walk ends at a popup's root. A node holds the looks of one key: a look of another key clears the ones before.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="group">The key of the ancestor's mark (<see cref="StateGroup(Element, XylemUI.StateGroup)"/>).</param>
    /// <param name="style">The values that replace the node's while the marked ancestor is checked: while it is checked.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element GroupChecked(this Element element, StateGroup group, PaintStyle style)
    {
        element.TreeOrThrow().SetGroupStyle(element.Node, group, PseudoState.Checked, style);
        return element;
    }

    /// <summary>
    /// Sets what the selected state of the node's nearest ancestor marked with <paramref name="group"/> lays over the node's look, just
    /// under the node's own selected look (design §2.13, "親の状態に従う子の見た目"). The ancestor is read at any depth; the node's own mark
    /// is not, and the walk ends at a popup's root. A node holds the looks of one key: a look of another key clears the ones before.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="group">The key of the ancestor's mark (<see cref="StateGroup(Element, XylemUI.StateGroup)"/>).</param>
    /// <param name="style">The values that replace the node's while the marked ancestor is selected: while it is a selected row.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element GroupSelected(this Element element, StateGroup group, PaintStyle style)
    {
        element.TreeOrThrow().SetGroupStyle(element.Node, group, PseudoState.Selected, style);
        return element;
    }

    /// <summary>
    /// Sets what the open state of the node's nearest ancestor marked with <paramref name="group"/> lays over the node's look, just
    /// under the node's own open look (design §2.13, "親の状態に従う子の見た目"). The ancestor is read at any depth; the node's own mark
    /// is not, and the walk ends at a popup's root. A node holds the looks of one key: a look of another key clears the ones before.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="group">The key of the ancestor's mark (<see cref="StateGroup(Element, XylemUI.StateGroup)"/>).</param>
    /// <param name="style">The values that replace the node's while the marked ancestor is open: while a popup is open against it.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element GroupOpen(this Element element, StateGroup group, PaintStyle style)
    {
        element.TreeOrThrow().SetGroupStyle(element.Node, group, PseudoState.Open, style);
        return element;
    }

    /// <summary>
    /// Sets what the drag-over state of the node's nearest ancestor marked with <paramref name="group"/> lays over the node's look, just
    /// under the node's own drag-over look (design §2.13, "親の状態に従う子の見た目"). The ancestor is read at any depth; the node's own mark
    /// is not, and the walk ends at a popup's root. A node holds the looks of one key: a look of another key clears the ones before.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="group">The key of the ancestor's mark (<see cref="StateGroup(Element, XylemUI.StateGroup)"/>).</param>
    /// <param name="style">The values that replace the node's while the marked ancestor is drag-over: while a drag is over it.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element GroupDragOver(this Element element, StateGroup group, PaintStyle style)
    {
        element.TreeOrThrow().SetGroupStyle(element.Node, group, PseudoState.DragOver, style);
        return element;
    }

    /// <summary>
    /// Sets what the focus-within state of the node's nearest ancestor marked with <paramref name="group"/> lays over the node's look, just
    /// under the node's own focus-within look (design §2.13, "親の状態に従う子の見た目"). The ancestor is read at any depth; the node's own mark
    /// is not, and the walk ends at a popup's root. A node holds the looks of one key: a look of another key clears the ones before.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="group">The key of the ancestor's mark (<see cref="StateGroup(Element, XylemUI.StateGroup)"/>).</param>
    /// <param name="style">The values that replace the node's while the marked ancestor is focus-within: while the focus is in its subtree.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element GroupFocusWithin(this Element element, StateGroup group, PaintStyle style)
    {
        element.TreeOrThrow().SetGroupStyle(element.Node, group, PseudoState.FocusWithin, style);
        return element;
    }

    /// <summary>
    /// Sets what the focused state of the node's nearest ancestor marked with <paramref name="group"/> lays over the node's look, just
    /// under the node's own focused look (design §2.13, "親の状態に従う子の見た目"). The ancestor is read at any depth; the node's own mark
    /// is not, and the walk ends at a popup's root. A node holds the looks of one key: a look of another key clears the ones before.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="group">The key of the ancestor's mark (<see cref="StateGroup(Element, XylemUI.StateGroup)"/>).</param>
    /// <param name="style">The values that replace the node's while the marked ancestor is focused: while it has the focus.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element GroupFocused(this Element element, StateGroup group, PaintStyle style)
    {
        element.TreeOrThrow().SetGroupStyle(element.Node, group, PseudoState.Focused, style);
        return element;
    }

    /// <summary>
    /// Sets what the focus-visible state of the node's nearest ancestor marked with <paramref name="group"/> lays over the node's look, just
    /// under the node's own focus-visible look (design §2.13, "親の状態に従う子の見た目"). The ancestor is read at any depth; the node's own mark
    /// is not, and the walk ends at a popup's root. A node holds the looks of one key: a look of another key clears the ones before.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="group">The key of the ancestor's mark (<see cref="StateGroup(Element, XylemUI.StateGroup)"/>).</param>
    /// <param name="style">The values that replace the node's while the marked ancestor is focus-visible: while its focus shows.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element GroupFocusVisible(this Element element, StateGroup group, PaintStyle style)
    {
        element.TreeOrThrow().SetGroupStyle(element.Node, group, PseudoState.FocusVisible, style);
        return element;
    }

    /// <summary>
    /// Sets the node's draw function, called after its box and before its children each time the window draws (design §5.0). An
    /// exception it throws goes to <see cref="ErrorReporting"/>, and the rest of the frame is drawn.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="draw">The draw function.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element Draw(this Element element, DrawFunc draw)
    {
        ArgumentNullException.ThrowIfNull(draw);
        element.TreeOrThrow().SetDraw(element.Node, draw);
        return element;
    }

    /// <summary>
    /// Makes one of the node's paint values follow its changes over a duration (design §2.14, "Transitions"): when the value the
    /// node draws with changes, from a binding or from a pseudo-state's look, it moves there from the value on the screen along the
    /// curve, with the duration started again. The values are the background, the border's paint, the color of the text, the
    /// opacity, the transform, the corner radii, the shadow, and the shadows of the text; a layout value moves with an <see cref="Animation"/> bound to it.
    /// </summary>
    /// <typeparam name="T">The value's type.</typeparam>
    /// <param name="element">The node.</param>
    /// <param name="property">The value, one of <see cref="NodeProperties"/>' paint values.</param>
    /// <param name="duration">The duration of a move; 0 stops the value following (a move under way ends at its target), and a later
    /// duration follows again from the value drawn last.</param>
    /// <param name="curve">The curve of a move; <see cref="Curve.Linear"/> when <see langword="null"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException">The property is not a paint value.</exception>
    public static Element Transition<T>(this Element element, NodeProperty<T> property, TimeSpan duration, Curve? curve = null)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero);
        NodeTransitions.Kind kind = property switch
        {
            _ when ReferenceEquals(property, NodeProperties.Background) => NodeTransitions.Kind.Background,
            _ when ReferenceEquals(property, NodeProperties.BorderPaint) => NodeTransitions.Kind.BorderPaint,
            _ when ReferenceEquals(property, NodeProperties.Foreground) => NodeTransitions.Kind.Foreground,
            _ when ReferenceEquals(property, NodeProperties.Opacity) => NodeTransitions.Kind.Opacity,
            _ when ReferenceEquals(property, NodeProperties.Transform) => NodeTransitions.Kind.Transform,
            _ when ReferenceEquals(property, NodeProperties.CornerRadius) => NodeTransitions.Kind.CornerRadius,
            _ when ReferenceEquals(property, NodeProperties.Shadow) => NodeTransitions.Kind.Shadow,
            _ when ReferenceEquals(property, NodeProperties.TextShadows) => NodeTransitions.Kind.TextShadows,
            _ => throw new ArgumentException(
                $"A transition moves a paint value; {property.Name} is not one (bind an Animation to it instead).",
                nameof(property)
            ),
        };
        element.TreeOrThrow().SetTransition(element.Node, kind, duration, curve ?? Curve.Linear);
        return element;
    }

    /// <summary>
    /// Gives the node an ID that the tests find it by (<c>XylemUI.Testing</c>'s <c>Find</c>, design §12.5, "The keys"). Only the nodes
    /// given one hold it, and it goes when the node is removed.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="id">The ID; it replaces the one the node had.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element TestId(this Element element, string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        element.TreeOrThrow().SetTestId(element.Node, id);
        return element;
    }

    /// <summary>
    /// Sets the cursor over the node and its descendants that set none.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="cursor">The cursor.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element Cursor(this Element element, CursorKind cursor)
    {
        element.TreeOrThrow().SetCursor(element.Node, cursor);
        return element;
    }

    /// <summary>
    /// Sets what the node does with the content that overflows it on each axis (design §3.4.1, "The scroll container"). A node
    /// whose overflow is not <see cref="XylemUI.Overflow.Visible"/> clips its children to its padding box; one that is
    /// <see cref="XylemUI.Overflow.Hidden"/> or <see cref="XylemUI.Overflow.Scroll"/> on an axis scrolls, and the wheel scrolls
    /// the axes that are <see cref="XylemUI.Overflow.Scroll"/>.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="x">The overflow of the width.</param>
    /// <param name="y">The overflow of the height.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An overflow is not a value of <see cref="XylemUI.Overflow"/>.</exception>
    /// <remarks>
    /// Inside this class the method's name is found before the type's, so the values are written as <c>XylemUI.Overflow</c>
    /// (CS0119, design §3.4.1, "The names").
    /// </remarks>
    [UiThreadOnly]
    public static Element Overflow(this Element element, Overflow x, Overflow y)
    {
        // A range check, not Enum.IsDefined, which allocated 5,096 B again on its first calls after each blocking collection
        // (NativeAOT, .NET 10.0.15; docs/benchmarks/ts1-text-style.md, "Enum.IsDefined").
        if ((uint)x > (uint)global::XylemUI.Overflow.Scroll || (uint)y > (uint)global::XylemUI.Overflow.Scroll)
        {
            throw new ArgumentOutOfRangeException(
                (uint)x > (uint)global::XylemUI.Overflow.Scroll ? nameof(x) : nameof(y),
                "The overflow is a value of Overflow."
            );
        }

        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.OverflowX == x && style.OverflowY == y ? element : Write(element, tree, style with { OverflowX = x, OverflowY = y });
    }

    /// <summary>
    /// Sets the node's CSS containment (<c>contain</c>, design §3.2, "containment"). <see cref="Containment.Size"/> and
    /// <see cref="Containment.InlineSize"/> measure the node as if it had no content on their axes, so that its parent reads none;
    /// <see cref="Containment.Layout"/> gives the node no baseline and keeps its overflow out of the range an ancestor scrolls. A
    /// node with both <see cref="Containment.Size"/> and <see cref="Containment.Layout"/> is a layout boundary: a change inside it
    /// lays out the node alone.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="containment">The kinds of containment, combined; <see cref="Containment.None"/> takes them away.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="containment"/> holds a flag that is not a value of <see cref="Containment"/>.</exception>
    [UiThreadOnly]
    public static Element Contain(this Element element, Containment containment)
    {
        const Containment all = Containment.Size | Containment.InlineSize | Containment.Layout;
        if ((containment & ~all) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(containment), "The containment is a combination of Size, InlineSize, and Layout.");
        }

        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.Contain == containment ? element : Write(element, tree, style with { Contain = containment });
    }

    /// <summary>
    /// Sets the size the layout takes for the node's content on an axis that <see cref="Contain"/> contains, in place of none
    /// (CSS's <c>contain-intrinsic-size</c>, design §3.2, "containment"): the node's automatic size there is this size plus its
    /// padding and border. It has no effect on an axis without size containment.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="width">The content's width in logical pixels, or null for none (a content width of 0).</param>
    /// <param name="height">The content's height in logical pixels, or null for none (a content height of 0).</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A size is negative, infinite, or NaN.</exception>
    [UiThreadOnly]
    public static Element ContainIntrinsicSize(this Element element, float? width, float? height)
    {
        if (width is { } w && !(float.IsFinite(w) && w >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(width), w, "The width is a finite length of 0 or more.");
        }

        if (height is { } h && !(float.IsFinite(h) && h >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(height), h, "The height is a finite length of 0 or more.");
        }

        element.TreeOrThrow().SetContainIntrinsicSize(element.Node, new OptionalSize(width ?? float.NaN, height ?? float.NaN));
        return element;
    }

    /// <summary>
    /// Attaches a scroll state to the node: the wheel and <see cref="XylemUI.ScrollState.ScrollTo"/> write its position, and the
    /// layout its range (design §3.4.1). A state attached to another node is moved to this one.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="state">The state.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    [UiThreadOnly]
    public static Element ScrollState(this Element element, ScrollState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        element.TreeOrThrow().SetScrollState(element.Node, state);
        return element;
    }

    /// <summary>
    /// Pins the node in its parent scroll container (design §13.1, "The scroll group"): it is placed by the sides given against
    /// the container's inner border edge, which holds the scrollbars' room, adds nothing to the range the container scrolls, and
    /// is drawn and hit over the content without moving with it. A wheel over it still reaches the container. The sides are those
    /// of <see cref="Absolute"/>: a side that is <see langword="null"/> is <c>auto</c>, and the sides are physical. With both sides
    /// of an axis <c>auto</c>, the node starts at the inner border edge. On a parent that does not scroll the mark does nothing,
    /// and the node is placed as <see cref="Absolute"/> places it. A virtualized list's box lays out its rows alone and takes no
    /// pinned child. A later <see cref="Absolute"/> takes the pin away (Issue #1574).
    /// </summary>
    /// <param name="element">The child of a scroll container.</param>
    /// <param name="left">The distance of the node's left side from the container's inner border edge, a finite number, or
    /// <see langword="null"/>.</param>
    /// <param name="top">The distance of the node's top side from the container's inner border edge, a finite number, or
    /// <see langword="null"/>.</param>
    /// <param name="right">The distance of the node's right side from the container's inner border edge, a finite number, or
    /// <see langword="null"/>.</param>
    /// <param name="bottom">The distance of the node's bottom side from the container's inner border edge, a finite number, or
    /// <see langword="null"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A side is not <see langword="null"/> and not a finite number.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element Pinned(this Element element, float? left = null, float? top = null, float? right = null, float? bottom = null)
    {
        UiThread.VerifyAccess();
        var inset = new EdgeInsets<LengthPercentageAuto>(
            InsetSide(left, nameof(left)),
            InsetSide(top, nameof(top)),
            InsetSide(right, nameof(right)),
            InsetSide(bottom, nameof(bottom))
        );
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        return style.Position == Position.Absolute && style.Pinned && style.Inset.Equals(inset)
            ? element
            : Write(element, tree, style with { Position = Position.Absolute, Pinned = true, Inset = inset });
    }

    /// <summary>
    /// Attaches a layout size state to the node: each layout that lays the node out writes the size of its border box to the state,
    /// after the pass and before the frame is drawn (design §3.4.1, "layout が出す値を Signal に書く時"). An effect that reads it and
    /// changes the tree is laid out again in the same frame. A state attached to another node is moved to this one; a node already
    /// laid out writes its size at once.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="state">The state.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    [UiThreadOnly]
    public static Element LayoutSize(this Element element, LayoutSizeState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        element.TreeOrThrow().SetLayoutSizeState(element.Node, state);
        return element;
    }

    /// <summary>
    /// Makes the node take the pointer with no handler, so that it does not reach the nodes behind it (design §7, "Pointer input").
    /// </summary>
    /// <param name="element">The node.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element BlocksPointer(this Element element)
    {
        element.TreeOrThrow().SetBlocksPointer(element.Node, true);
        return element;
    }

    /// <summary>
    /// Sets whether the node and its subtree take the pointer (design §7.3, "Passing the pointer"): with false, none of them writes a
    /// hit region, a draw function's regions included, and the pointer reaches the nodes behind them (Avalonia's
    /// <c>IsHitTestVisible</c>, Flutter's <c>IgnorePointer</c>).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="visible">Whether the subtree takes the pointer.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element HitTestVisible(this Element element, bool visible)
    {
        element.TreeOrThrow().SetHitTestVisible(element.Node, visible);
        return element;
    }

    /// <summary>
    /// Opens a popup against the node while <paramref name="isOpen"/> is true (design §7.3): <paramref name="render"/> runs in a scope
    /// of its own under the current one, and its node is drawn over the window in a render root of its own, placed against this
    /// node. When the signal turns false, the popup leaves and its scope is disposed; a popup that closes itself (a press outside it,
    /// Esc, the window's deactivation, a scroll of the node's scroll containers) writes false to the signal. The keys of the popup's
    /// focused node go on to this node and its ancestors; the pointer's events stop at the popup's root.
    /// </summary>
    /// <param name="anchor">The node the popup is placed against.</param>
    /// <param name="isOpen">Whether the popup is open.</param>
    /// <param name="render">What the popup shows: a node of the same tree with no parent. A render that throws, or that returns another
    /// node, is reported to <see cref="ErrorReporting"/>, and the popup shows the error node (design §2.2.2).</param>
    /// <param name="options">How it is placed and closed; the defaults when <see langword="null"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> is modal (<see cref="PopupOptions.IsModal"/>) and its
    /// <see cref="PopupOptions.ShowMode"/> is not <see cref="PopupShowMode.Standard"/>.</exception>
    public static Element Popup(this Element anchor, Signal<bool> isOpen, Func<Element> render, PopupOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(render);
        UiTree tree = anchor.TreeOrThrow();
        if (Scope.CurrentRef.IsNone)
        {
            throw new InvalidOperationException("Popup is made inside a scope, which owns its content; there is no current scope.");
        }

        _ = PopupBlock.Create(tree, anchor.Node, isOpen, render, options ?? new PopupOptions());
        return anchor;
    }

    /// <summary>
    /// Sets whether the node takes the focus (design §7, "Keys and the focus"): a press on it or on a descendant that takes none
    /// gives it the focus, Tab stops at it, and <see cref="Focus"/> can give it the focus, while neither it nor an ancestor is
    /// hidden. A node does not take the focus by default. A focused node that stops taking it loses the focus.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="focusable">Whether the node takes the focus.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    [UiThreadOnly]
    public static Element Focusable(this Element element, bool focusable = true)
    {
        element.TreeOrThrow().SetFocusable(element.Node, focusable);
        return element;
    }

    /// <summary>
    /// Sets whether a press on the node leaves the focus where it is (design §4.9, "A press that keeps the focus"): the press walks
    /// up from the pressed node, and when it reaches this node before a node that takes the focus, the focus does not move, even when
    /// this node takes the focus itself. A toolbar's button with it leaves the focus in a text field; a node that takes the focus
    /// inside it still takes it. Off by default: a pressed button takes the focus, as on Windows.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="keeps">Whether a press keeps the focus.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element KeepsFocusOnPress(this Element element, bool keeps = true)
    {
        element.TreeOrThrow().SetKeepsFocusOnPress(element.Node, keeps);
        return element;
    }

    /// <summary>
    /// Keeps the text of the node's subtree out of the selection of a selection area around it (design §4.10, Flutter's
    /// <c>SelectionContainer.disabled</c>): a drag across it selects none of it, a copy leaves it out, and its text shows no I-beam.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element Unselectable(this Element element)
    {
        element.TreeOrThrow().SetUnselectable(element.Node);
        return element;
    }

    /// <summary>
    /// Sets whether the node itself is disabled (design §7, "Disabled"). A disabled node and its descendants have the disabled state:
    /// their handlers of the pointer, the keys, and the focus are not called, they take no focus, and Tab skips them. They still take
    /// the pointer from the nodes behind them; the nearest ancestor that is not disabled gets its route, its hover, its press, and its
    /// cursor. A focused node in the subtree loses the focus, but a node marked <see cref="FocusableWhenDisabled"/> that is disabled
    /// by its own mark. Disabling an ancestor again does not enable a descendant marked itself.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="disabled">Whether the node is disabled.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    [UiThreadOnly]
    public static Element Disabled(this Element element, bool disabled = true)
    {
        element.TreeOrThrow().SetDisabled(element.Node, disabled);
        return element;
    }

    /// <summary>
    /// Sets whether the node itself is disabled from a signal, written again whenever it changes.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="disabled">The signal.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope to own the effect.</exception>
    public static Element Disabled(this Element element, IReadOnlySignal<bool> disabled) => Bind(element, NodeProperties.Disabled, disabled);

    /// <summary>
    /// Sets what the disabled state lays over every other look of the node: while it or an ancestor is disabled.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="style">The values that replace the node's while it is disabled.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    [UiThreadOnly]
    public static Element Disabled(this Element element, PaintStyle style)
    {
        element.TreeOrThrow().SetDisabledStyle(element.Node, style);
        return element;
    }

    /// <summary>
    /// Sets the node's place in the order of Tab (design §7.1): a smaller index comes first, and the nodes of the same index come in
    /// the order of the tree. 0 by default; a negative index puts a node before the ones that set none.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="index">The index.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element TabIndex(this Element element, int index)
    {
        element.TreeOrThrow().SetTabIndex(element.Node, index);
        return element;
    }

    /// <summary>
    /// Sets whether Tab and Shift+Tab stop at the node when it takes the focus (design §13.1, "The mark that takes the focus but is no
    /// stop of Tab"). A node with <see langword="false"/> still takes the focus from a press, from <see cref="Focus"/>, and so from
    /// the arrow keys a part moves it with, and Tab moves on from it in the order of Tab; Tab alone does not stop at it. A group
    /// that Tab stops at once (a radio group, a toolbar) gives it to every item but the one Tab should reach. Every node is a stop by
    /// default.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="tabStop">Whether Tab stops at the node.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element TabStop(this Element element, bool tabStop)
    {
        element.TreeOrThrow().SetTabStop(element.Node, tabStop);
        return element;
    }

    /// <summary>
    /// Lets the node take the focus while it is disabled by its own mark (design §13.1, "Focusable while disabled"; WinUI's
    /// <c>AllowFocusWhenDisabled</c>): with <see cref="Focusable"/>, a press on it and Tab give it the focus, and it keeps the
    /// focus when it becomes disabled. It still has the disabled look and state, and its handlers of the pointer, the keys, and the
    /// focus are not called; a key while it has the focus goes to the handlers of its ancestors that are not disabled, and a text
    /// field takes no typed text and has no input method then. A node whose ancestor is disabled takes no focus, as without the
    /// mark.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element FocusableWhenDisabled(this Element element)
    {
        element.TreeOrThrow().SetFocusableWhenDisabled(element.Node);
        return element;
    }

    /// <summary>
    /// Gives the node the focus (design §7, "Keys and the focus"). It changes whether the focus ring shows no more than the last input
    /// did. While the window is not active, the node takes the focus when the window is active again. A call from a handler of a
    /// focus event moves the focus after the events being sent.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <returns><see langword="true"/> when the node takes the focus; <see langword="false"/>, with nothing changed, when it is not
    /// focusable, not in the window's tree, or hidden with itself or an ancestor.</returns>
    [UiThreadOnly]
    public static bool Focus(this Element element) => element.TreeOrThrow().WindowOfElement(element.Node).Focus.Focus(element.Node);

    /// <summary>
    /// Has the focused node take the keys as they come (design §7, "Taking the keys as they come"): until the capture ends, each
    /// key's down, up, and repeat, the modifier keys' own included, goes to <paramref name="onKey"/> alone. The keymap, the other key
    /// handlers, the access keys, the menu bar, and the OS do not get it: Tab does not move the focus, and Alt+F4 does not close the
    /// window. A shortcut field records keys so.
    /// </summary>
    /// <remarks>
    /// The capture ends when <see cref="ReleaseKeys"/> is called; when Esc goes down three times with no other key between, however
    /// slowly (the handler gets the first two, and a field that records takes them back out when the capture ends as
    /// <see cref="KeyCaptureEnd.Escaped"/>); when the focus leaves the node; and when the window stops being active. As Tab does not
    /// leave the node, show the user how to leave it, and tell assistive technology too (WCAG 2.2, 2.1.2). Keys that the OS or a screen
    /// reader takes first (Ctrl+Alt+Del, Alt+Tab) do not come, nor may the up of a modifier held when the window stops being active.
    /// </remarks>
    /// <param name="element">The focused node.</param>
    /// <param name="onKey">The handler of the keys; stopping an event changes nothing. The up of the key that began the capture comes
    /// with no down.</param>
    /// <param name="onEnded">Called once when the capture has ended, before the focus-out; not when the scope it was given in is
    /// disposed. No capture can begin in it.</param>
    /// <returns>Whether the capture began. It does not, and nothing changes, when the node does not have the focus of an active
    /// window, takes text, or is disabled, or when a node captures the keys already.</returns>
    [UiThreadOnly]
    public static bool CaptureKeys(this Element element, KeyHandler onKey, Action<KeyCaptureEnd>? onEnded = null)
    {
        ArgumentNullException.ThrowIfNull(onKey);
        return element.TreeOrThrow().WindowOfElement(element.Node).Focus.BeginKeyCapture(element.Node, onKey, onEnded);
    }

    /// <summary>
    /// Ends the node's capture of the keys (<see cref="CaptureKeys"/>); nothing happens when it has none. A key whose handler calls
    /// this still goes nowhere else.
    /// </summary>
    /// <param name="element">The node.</param>
    [UiThreadOnly]
    public static void ReleaseKeys(this Element element)
    {
        FocusManager focus = element.TreeOrThrow().WindowOfElement(element.Node).Focus;
        if (focus.KeyCapture is { Active: true } capture && capture.Node == element.Node)
        {
            focus.EndKeyCapture(KeyCaptureEnd.Released);
        }
    }

    /// <summary>
    /// Returns a signal of whether the node has the focus: the value of its focused state, <see langword="false"/> while the window is
    /// not active. It is made the first time and dropped with the node.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <returns>The signal.</returns>
    public static IReadOnlySignal<bool> IsFocused(this Element element) => element.TreeOrThrow().IsFocusedSignal(element.Node);

    /// <summary>
    /// Adds a handler of a kind of key event, in a phase of its route from the focused node (design §7, "Keys and the focus"). It runs
    /// in the current scope; once the scope is disposed it is not called, and the handler is removed (design §2.13).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="kind">The kind of event.</param>
    /// <param name="phase">The phase of the route.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element On(this Element element, KeyEventKind kind, EventPhase phase, KeyHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        UiTree tree = element.TreeOrThrow();
        NodeHandle node = element.Node;
        RequireScope();
        tree.AddKeyHandler(node, kind, phase, handler);
        Scope.OnCleanup(() =>
        {
            if (tree.Nodes.IsAlive(node))
            {
                _ = tree.RemoveKeyHandler(node, kind, phase, handler);
            }
        });
        return element;
    }

    /// <summary>
    /// Adds a handler of the text typed into the window, in a phase of its route from the focused node (design §4.9, "Text input on
    /// Windows"). It runs in the current scope; once the scope is disposed it is not called, and the handler is removed (design §2.13).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="phase">The phase of the route.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element OnTextInput(this Element element, EventPhase phase, TextInputHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        UiTree tree = element.TreeOrThrow();
        NodeHandle node = element.Node;
        RequireScope();
        tree.AddTextHandler(node, phase, handler);
        Scope.OnCleanup(() =>
        {
            if (tree.Nodes.IsAlive(node))
            {
                _ = tree.RemoveTextHandler(node, phase, handler);
            }
        });
        return element;
    }

    /// <summary>
    /// Adds a handler of a kind of focus event, in a phase of its route from the node that took or lost the focus (design §7, "Keys
    /// and the focus"); <see cref="FocusEvent.Target"/> tells the node's own change from a descendant's. It runs in the current scope;
    /// once the scope is disposed it is not called, and the handler is removed (design §2.13).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="kind">The kind of event.</param>
    /// <param name="phase">The phase of the route.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element On(this Element element, FocusEventKind kind, EventPhase phase, FocusHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        UiTree tree = element.TreeOrThrow();
        NodeHandle node = element.Node;
        RequireScope();
        tree.AddFocusHandler(node, kind, phase, handler);
        Scope.OnCleanup(() =>
        {
            if (tree.Nodes.IsAlive(node))
            {
                _ = tree.RemoveFocusHandler(node, kind, phase, handler);
            }
        });
        return element;
    }

    /// <summary>
    /// Adds a handler of clicks: the left button went down and up over the node or a descendant. It runs in the current scope; once
    /// the scope is disposed it is not called (design §2.13).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element OnClick(this Element element, Action handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return On(element, PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent _) => handler());
    }

    /// <summary>
    /// Adds a handler of a kind of pointer event, in a phase of its route (design §7, "Pointer input"). It runs in the current scope;
    /// once the scope is disposed it is not called, and the handler is removed (design §2.13).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="kind">The kind of event.</param>
    /// <param name="phase">The phase of a routed event; an enter and a leave call the handlers of either phase.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element On(this Element element, PointerEventKind kind, EventPhase phase, PointerHandler handler) =>
        AddPointerHandler(element, kind, phase, handler, passive: false);

    /// <summary>
    /// Adds a pointer handler, as <see cref="On(Element, PointerEventKind, EventPhase, PointerHandler)"/> does, that leaves the node
    /// out of the nodes a press belongs to: a press handler added with it does not make the node's point the client area in a
    /// window drawn without the OS's title bar (design §6.0.2, "Tooltip"). A tooltip adds its anchor's handlers with it.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="kind">The kind of event.</param>
    /// <param name="phase">The phase of a routed event.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    internal static Element OnPassive(this Element element, PointerEventKind kind, EventPhase phase, PointerHandler handler) =>
        AddPointerHandler(element, kind, phase, handler, passive: true);

    /// <summary>
    /// Marks the node as what it stands for to the OS in a window drawn without the OS's title bar (design §6.0.2, "領域の印"): the
    /// area the window moves by, or its minimize, maximize, or close button. The OS's hit test walks from the node it hits to the
    /// root and answers with the first mark, unless a node that takes a press comes first. A second call replaces the mark. A window
    /// with the OS's title bar reads no mark.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="area">The mark.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="area"/> is none of the values of
    /// <see cref="XylemUI.WindowControlArea"/>.</exception>
    public static Element WindowControlArea(this Element element, XylemUI.WindowControlArea area)
    {
        element.TreeOrThrow().SetWindowControlArea(element.Node, area);
        return element;
    }

    private static Element AddPointerHandler(Element element, PointerEventKind kind, EventPhase phase, PointerHandler handler, bool passive)
    {
        ArgumentNullException.ThrowIfNull(handler);
        UiTree tree = element.TreeOrThrow();
        NodeHandle node = element.Node;
        RequireScope();
        tree.AddPointerHandler(node, kind, phase, handler, passive);
        Scope.OnCleanup(() =>
        {
            if (tree.Nodes.IsAlive(node))
            {
                _ = tree.RemovePointerHandler(node, kind, phase, handler);
            }
        });
        return element;
    }

    /// <summary>
    /// Drives a property of the node from a signal (design §2.4): an effect of the current scope writes the signal's value to the node
    /// now and again whenever it changes, before the layout. Disposing the scope stops it.
    /// </summary>
    /// <typeparam name="T">The value's type.</typeparam>
    /// <param name="element">The node.</param>
    /// <param name="property">The property.</param>
    /// <param name="value">The signal.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope to own the effect.</exception>
    public static Element Bind<T>(this Element element, NodeProperty<T> property, IReadOnlySignal<T> value)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(value);
        UiTree tree = element.TreeOrThrow();
        NodeHandle node = element.Node;
        if (Scope.CurrentRef.IsNone)
        {
            throw new InvalidOperationException("A binding is made inside a scope, which owns its effect; there is no current scope.");
        }

        Action<UiTree, NodeHandle, T> setter = property.Setter;
        _ = Effect.Create(() =>
        {
            T current = value.Get();
            if (tree.Nodes.IsAlive(node))
            {
                setter(tree, node, current);
            }
        });
        return element;
    }

    /// <summary>
    /// Sets a text node's own color, or the color another node gives the text nodes below it (design §5.0, "The color of text").
    /// </summary>
    /// <param name="tree">The tree the node is in.</param>
    /// <param name="node">The node.</param>
    /// <param name="color">The color.</param>
    internal static void WriteForeground(UiTree tree, NodeHandle node, Color color)
    {
        if (tree.Nodes.GetRef(node).Text is not null)
        {
            tree.SetTextColor(node, color);
        }
        else
        {
            tree.SetForeground(node, color);
        }
    }

    /// <summary>
    /// Fills an empty box with a row for each item, and keeps the rows in the items' order as the items change (design §2.7, "The
    /// shape of V3"). A row is found again by its item's key: a key that stays keeps its row, with its focus and its state, and the
    /// row's signal takes the item's new value; a key that comes makes a row in a scope of its own; a key that goes disposes its row
    /// and what the row made. Rows that change places move with the fewest moves (the longest increasing subsequence). A key given
    /// twice maps to the rows of that key in order. The rows are the box's only children.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="container">The box, with no child.</param>
    /// <param name="items">The items.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="render">Makes a row from its item's signal: a node of the box's tree with no parent. A render that throws, or
    /// that returns a node the box cannot take, is reported to <see cref="ErrorReporting"/>, and its row is the error node (design
    /// §2.2.2, "未処理の例外の行き先").</param>
    /// <returns>The box, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException">The box has children, or a <c>For</c> fills it already.</exception>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element For<T, TKey>(
        this Element container,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Func<IReadOnlySignal<T>, Element> render
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(render);
        StartFor(container, items, key);
        ForBlock<T, TKey>.Create(container.Tree!, container.Node, items, key, render, null);
        return container;
    }

    /// <summary>
    /// Fills an empty box with a row for each item, as <see cref="For{T, TKey}(Element, IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Func{IReadOnlySignal{T}, Element})"/>
    /// does, and gives each row the signal of its place in the items too, which changes as the rows move.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="container">The box, with no child.</param>
    /// <param name="items">The items.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="render">Makes a row from its item's signal and its place's signal.</param>
    /// <returns>The box, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException">The box has children, or a <c>For</c> fills it already.</exception>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element For<T, TKey>(
        this Element container,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Func<IReadOnlySignal<T>, IReadOnlySignal<int>, Element> render
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(render);
        StartFor(container, items, key);
        ForBlock<T, TKey>.Create(container.Tree!, container.Node, items, key, null, render);
        return container;
    }

    /// <summary>
    /// Fills an empty box with a row for each item of a list signal, as
    /// <see cref="For{T, TKey}(Element, IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Func{IReadOnlySignal{T}, Element})"/> does,
    /// with the list's keys. A splice makes, removes, and moves only the rows of its range; the rows of keys removed in a batch are
    /// kept until it ends, so that a key put back in the same batch keeps its row (design §2.7 and §3.4, "並びの一部の差し替え").
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="container">The box, with no child.</param>
    /// <param name="items">The items.</param>
    /// <param name="render">Makes a row from its item's signal: a node of the box's tree with no parent. A render that throws, or
    /// that returns a node the box cannot take, is reported to <see cref="ErrorReporting"/>, and its row is the error node (design
    /// §2.2.2, "未処理の例外の行き先").</param>
    /// <returns>The box, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException">The box has children, or a <c>For</c> fills it already.</exception>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element For<T, TKey>(this Element container, ListSignal<T, TKey> items, Func<IReadOnlySignal<T>, Element> render)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(render);
        StartFor(container, items, items.Key);
        ForSpliceBlock<T, TKey>.Create(container.Tree!, container.Node, items, render, null);
        return container;
    }

    /// <summary>
    /// Fills an empty box with a row for each item of a list signal, as
    /// <see cref="For{T, TKey}(Element, ListSignal{T, TKey}, Func{IReadOnlySignal{T}, Element})"/> does, and gives each row the
    /// signal of its place in the items too. A splice sets the place of every row after it.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="container">The box, with no child.</param>
    /// <param name="items">The items.</param>
    /// <param name="render">Makes a row from its item's signal and its place's signal.</param>
    /// <returns>The box, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException">The box has children, or a <c>For</c> fills it already.</exception>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element For<T, TKey>(
        this Element container,
        ListSignal<T, TKey> items,
        Func<IReadOnlySignal<T>, IReadOnlySignal<int>, Element> render
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(render);
        StartFor(container, items, items.Key);
        ForSpliceBlock<T, TKey>.Create(container.Tree!, container.Node, items, null, render);
        return container;
    }

    /// <summary>
    /// Fills an empty box that scrolls with rows for the items it shows, and keeps only those (design §3.4, "The
    /// shape of P02e"): the rows in the viewport, and those within <see cref="VirtualOptions.CacheExtent"/> before and after it,
    /// which are laid out but not drawn. A row is found again by its item's key, as <c>For</c> finds it, and is made in a scope of
    /// its own; a row that leaves the range is disposed with its scope, unless it holds the focus, the pointer's capture, or a drag's
    /// source, or its <see cref="KeepAlive"/> signal is true. The rows fill the box's content box across, or, in a box that also
    /// scrolls across, take their content's length across when it is longer; they take their content's length along the axis, and
    /// are apart by the box's gap (<see cref="Gap"/>). The box's scroll position follows the row at the start of its viewport, which
    /// stays in place when the rows above it are measured. A box with no length and no maximum along the axis that scrolls, in a
    /// place that bounds neither, is as long as all its rows and makes every row: give it a length or a maximum there.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key; the keys of the items differ.</typeparam>
    /// <param name="container">The box: with no child, and with an axis that scrolls (<see cref="Overflow.Hidden"/> or
    /// <see cref="Overflow.Scroll"/>). A box that scrolls along both axes virtualizes the one <see cref="VirtualOptions.Axis"/> names,
    /// and scrolls across the rows along the other.</param>
    /// <param name="items">The items.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="render">Makes a row from its item's signal: a node of the box's tree with no parent. A render that throws, or
    /// that returns a node the box cannot take, is reported to <see cref="ErrorReporting"/>, and its row is the error node (design
    /// §2.2.2, "未処理の例外の行き先").</param>
    /// <param name="state">The list's state, which the app reads and moves; with <see langword="null"/>, one with the box's scroll
    /// state, or a new one.</param>
    /// <param name="options">How the rows are made; with <see langword="null"/>, the defaults.</param>
    /// <returns>The box, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException">The box has children, a <c>For</c> fills it already, or it scrolls along no axis; or it
    /// scrolls along both and the options name no <see cref="VirtualOptions.Axis"/>, or the options name an axis it does not scroll
    /// along; or the options loop the rows (<see cref="VirtualOptions.Loop"/>) with a <see cref="VirtualOptions.StickyParent"/>
    /// or an <see cref="VirtualOptions.AccessibleParent"/>; or the options lay the items out as tiles (<see cref="VirtualOptions.Tiles"/>)
    /// with <see cref="VirtualOptions.Loop"/>, <see cref="VirtualOptions.FixedExtent"/>, <see cref="VirtualOptions.FillsViewport"/>, or
    /// <see cref="VirtualOptions.ViewportRows"/>, with a gap on the box, or with a state that has <see cref="VirtualColumns"/>; or the
    /// tiles set both or neither of <see cref="TileLayout.Columns"/> and <see cref="TileLayout.MinTileExtent"/>, both or neither of
    /// <see cref="TileLayout.TileExtent"/> and <see cref="TileLayout.AspectRatio"/>, or <see cref="TileLayout.Columns"/> with
    /// <see cref="TileStretch.None"/>; or the options give the rows' lengths (<see cref="VirtualOptions.ExtentOf"/>) with
    /// <see cref="VirtualOptions.FixedExtent"/>, <see cref="VirtualOptions.EstimatedExtent"/>, <see cref="VirtualOptions.Tiles"/>, or
    /// <see cref="VirtualOptions.Loop"/>.</exception>
    /// <exception cref="InvalidOperationException">There is no current scope. A change of the items that gives a key twice is reported
    /// to <see cref="ErrorReporting"/> with this type, and the list keeps the items before it.</exception>
    /// <exception cref="NotSupportedException">The box zooms (<see cref="Zoom"/>): the rows are made for the viewport at a factor of
    /// 1.</exception>
    [UiThreadOnly]
    public static Element VirtualFor<T, TKey>(
        this Element container,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Func<IReadOnlySignal<T>, Element> render,
        VirtualListState? state = null,
        VirtualOptions? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(render);
        options ??= new VirtualOptions();
        UiTree tree = StartVirtual(container, items, key, options, ref state, out bool horizontal);
        if (options.Loop || options.ViewportRows > 0)
        {
            LoopBlock.Create(tree, container.Node, items, key, render, state, options, horizontal);
        }
        else
        {
            VirtualBlock<T, TKey>.Create(tree, container.Node, items, key, render, state, options, horizontal);
        }

        return container;
    }

    /// <summary>
    /// Fills an empty box that scrolls with rows for the items of a list signal it shows, as
    /// <see cref="VirtualFor{T, TKey}(Element, IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Func{IReadOnlySignal{T}, Element}, VirtualListState?, VirtualOptions?)"/>
    /// does, with the list's keys. A splice of the list costs in proportion to the rows it changes: the rows after it move, the rows
    /// it removes go when the batch ends unless the same batch puts their keys back, and the row at the viewport's start stays in place
    /// (design §3.4, "並びの一部の差し替え"). With <see cref="VirtualOptions.Loop"/> or <see cref="VirtualOptions.ViewportRows"/>, every row
    /// is made once, as the other overload makes them, and a change of the list reads the whole list.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="container">The box: with no child, and with an axis that scrolls (<see cref="Overflow.Hidden"/> or
    /// <see cref="Overflow.Scroll"/>). A box that scrolls along both axes virtualizes the one <see cref="VirtualOptions.Axis"/> names,
    /// and scrolls across the rows along the other.</param>
    /// <param name="items">The items.</param>
    /// <param name="render">Makes a row from its item's signal: a node of the box's tree with no parent. A render that throws, or
    /// that returns a node the box cannot take, is reported to <see cref="ErrorReporting"/>, and its row is the error node (design
    /// §2.2.2, "未処理の例外の行き先").</param>
    /// <param name="state">The list's state, which the app reads and moves; with <see langword="null"/>, one with the box's scroll
    /// state, or a new one.</param>
    /// <param name="options">How the rows are made; with <see langword="null"/>, the defaults.</param>
    /// <returns>The box, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException">The box has children, a <c>For</c> fills it already, or it scrolls along no axis; or it
    /// scrolls along both and the options name no <see cref="VirtualOptions.Axis"/>, or the options name an axis it does not scroll
    /// along; or the options loop the rows (<see cref="VirtualOptions.Loop"/>) with a <see cref="VirtualOptions.StickyParent"/>
    /// or an <see cref="VirtualOptions.AccessibleParent"/>; or the options lay the items out as tiles (<see cref="VirtualOptions.Tiles"/>)
    /// with <see cref="VirtualOptions.Loop"/>, <see cref="VirtualOptions.FixedExtent"/>, <see cref="VirtualOptions.FillsViewport"/>, or
    /// <see cref="VirtualOptions.ViewportRows"/>, with a gap on the box, or with a state that has <see cref="VirtualColumns"/>; or the
    /// tiles set both or neither of <see cref="TileLayout.Columns"/> and <see cref="TileLayout.MinTileExtent"/>, both or neither of
    /// <see cref="TileLayout.TileExtent"/> and <see cref="TileLayout.AspectRatio"/>, or <see cref="TileLayout.Columns"/> with
    /// <see cref="TileStretch.None"/>; or the options give the rows' lengths (<see cref="VirtualOptions.ExtentOf"/>) with
    /// <see cref="VirtualOptions.FixedExtent"/>, <see cref="VirtualOptions.EstimatedExtent"/>, <see cref="VirtualOptions.Tiles"/>, or
    /// <see cref="VirtualOptions.Loop"/>.</exception>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    /// <exception cref="NotSupportedException">The box zooms (<see cref="Zoom"/>): the rows are made for the viewport at a factor of
    /// 1.</exception>
    [UiThreadOnly]
    public static Element VirtualFor<T, TKey>(
        this Element container,
        ListSignal<T, TKey> items,
        Func<IReadOnlySignal<T>, Element> render,
        VirtualListState? state = null,
        VirtualOptions? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(render);
        options ??= new VirtualOptions();
        UiTree tree = StartVirtual(container, items, items.Key, options, ref state, out bool horizontal);
        if (options.Loop || options.ViewportRows > 0)
        {
            // A list whose rows loop, or a picker's column, makes every row once and reads the whole list (LoopBlock).
            LoopBlock.Create(tree, container.Node, items, items.Key, render, state, options, horizontal);
        }
        else
        {
            VirtualBlock<T, TKey>.Create(tree, container.Node, items, render, state, options, horizontal);
        }

        return container;
    }

    /// <summary>
    /// Fills an empty row of a table with a cell for each column in the columns' range (<see cref="VirtualColumns.Range"/>), and keeps
    /// only those (design §13.1, "列の仮想化"): a cell is found again by its column's key, as <c>For</c> finds a row, and is made in a
    /// scope of its own, so that a scroll across keeps the cells of the columns that stay. A cell whose column leaves the range stays
    /// while it holds the focus, the pointer's capture, or a drag's source, or while its <see cref="KeepAlive"/> signal is true, as a
    /// row of a list does; it is neither laid out nor drawn there, and keeps its state (design §3.4, "2 軸の仮想化の残り"). Each cell stands at its column's start, as
    /// wide as the column and as tall as the row; the row is as wide as all the columns and as tall as its tallest cell. A header row
    /// outside the list's box takes the same columns, and makes the cells of the same range.
    /// </summary>
    /// <typeparam name="TColumn">The type of a column's item.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key; the keys of the columns differ.</typeparam>
    /// <param name="row">The row: a box with no child.</param>
    /// <param name="columns">The table's columns, whose widths and range the row reads.</param>
    /// <param name="items">The columns' items, in the order of the columns' widths.</param>
    /// <param name="key">The key of a column's item.</param>
    /// <param name="render">Makes a cell from its column's item: a node of the row's tree with no parent. A render that throws is
    /// reported to <see cref="ErrorReporting"/>, and its cell is the error node, as a row of <c>For</c>.</param>
    /// <returns>The row, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException">The row has children, or a <c>For</c> fills it already.</exception>
    /// <exception cref="InvalidOperationException">There is no current scope, or the columns' cells are in another tree.</exception>
    [UiThreadOnly]
    public static Element VirtualCells<TColumn, TColumnKey>(
        this Element row,
        VirtualColumns columns,
        IReadOnlySignal<IReadOnlyList<TColumn>> items,
        Func<TColumn, TColumnKey> key,
        Func<IReadOnlySignal<TColumn>, Element> render
    )
        where TColumnKey : notnull
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(render);
        StartFor(row, items, key);
        UiTree tree = row.Tree!;
        var host = new CellsHost(tree, row.Node, columns);
        columns.Add(host);
        Scope.OnCleanup(() => columns.Remove(host));
        tree.SetStyle(row.Node, tree.WrittenStyleOf(row.Node) with { Algorithm = new LayoutAlgorithm.Cells(host) });
        Computed<IReadOnlyList<TColumn>> window = Computed.Create(() => host.Window(items.Get(), columns.Range.Get(), key));
        ForBlock<TColumn, TColumnKey>.Create(tree, row.Node, window, key, render, null);
        return row;
    }

    /// <summary>
    /// Fills an empty strip in a row of a vertical virtualized list with the items whose span across meets the list's visible part
    /// and its <see cref="VirtualOptions.CacheExtent"/> before and after it, and keeps only those (design §3.4, "列をまたぐ項目"): the
    /// events of a timeline, each from its start for its length. When the list's columns freeze their first ones (<see
    /// cref="VirtualColumns.FrozenCount"/>), the visible part starts at the frozen columns' end. An item is found again by its key, as
    /// <c>For</c> finds a row, and is made in a scope of its own, so that a scroll across keeps the items that stay; a scroll that
    /// makes the same items writes nothing. An item whose span leaves the range stays while it holds the focus, the pointer's
    /// capture, or a drag's source, or while its <see cref="KeepAlive"/> signal is true, as a row of a list does; it is neither laid
    /// out nor drawn there, and keeps its state (design §3.4, "2 軸の仮想化の残り"). Each item stands at its start, from the strip's
    /// content box, as wide as its length, its margins inside it, at the top of the content box, as tall as its own layout makes it;
    /// the strip is as wide as the items reach and as tall as its tallest item made. The items made are the strip's children in the
    /// items' order, which is the order of Tab and of a screen reader (design §3.4, "メイソンリー", the owner's decision of Issue
    /// #1788): give the items in the order of their time, start first. The starts count from the strip's left also from right to
    /// left; row P03b mirrors tables and timelines.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key; the keys of the items differ.</typeparam>
    /// <param name="strip">The strip: a box with no child, in a row of the list.</param>
    /// <param name="list">The state of the vertical list whose box scrolls across the rows (<see cref="VirtualOptions.Axis"/>).</param>
    /// <param name="items">The items, in the order of their time.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="place">The place of an item across, in logical pixels from the strip's content box: a finite start, and a finite
    /// length at or above 0; an item of length 0 is made while its start is in the range, which holds its start and not its end. It
    /// is read for every item when the items change or a signal it read does (a time scale's width), and not on a scroll. A start
    /// that is not finite, or a length that is negative or not finite, throws <see cref="InvalidOperationException"/> there, which is
    /// reported to <see cref="ErrorReporting"/>.</param>
    /// <param name="render">Makes an item from its value: a node of the strip's tree with no parent. A render that throws is reported
    /// to <see cref="ErrorReporting"/>, and its item is the error node, as a row of <c>For</c>.</param>
    /// <returns>The strip, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException">The strip has children, or a <c>For</c> fills it already.</exception>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    [UiThreadOnly]
    public static Element VirtualSpans<T, TKey>(
        this Element strip,
        VirtualListState list,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Func<T, SpanPlace> place,
        Func<IReadOnlySignal<T>, Element> render
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(place);
        ArgumentNullException.ThrowIfNull(render);
        StartFor(strip, items, key);
        UiTree tree = strip.Tree!;
        var host = new SpansHost(tree, strip.Node, list);
        tree.AddSpans(host);
        Scope.OnCleanup(() => tree.RemoveSpans(host));
        tree.SetStyle(strip.Node, tree.WrittenStyleOf(strip.Node) with { Algorithm = new LayoutAlgorithm.Spans(host) });
        Computed<int> places = Computed.Create(() => host.Place(items.Get(), place));
        Computed<IReadOnlyList<T>> window = Computed.Create(() => host.Window(items.Get(), key, places.Get()));
        ForBlock<T, TKey>.Create(tree, strip.Node, window, key, render, null);
        _ = Effect.Create(host.MarkPins);
        return strip;
    }

    /// <summary>
    /// Marks a child of an item of a strip of spans (<see cref="VirtualSpans"/>), or of a cell of a table's row (<see
    /// cref="VirtualCells"/>), to stay at the visible start of the item's span, a cell's being its column
    /// (design §3.4, "項目の中の子を、見えている始まりの端に留める", an internal way): while the item starts before the list's visible
    /// part, or before the frozen columns' end, the draw stage and the hit test move the child across by min(that edge − the item's
    /// start, the item's length − the child's length), and at least 0, with no layout; its box for assistive technology is where it
    /// is drawn. A timeline keeps an event's title at the visible left, and columns keep a heading there. A child of a frozen
    /// column's cell does not move in its cell.
    /// </summary>
    /// <param name="child">A child of the node an item's, or a cell's, render returns.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    [UiThreadOnly]
    internal static Element PinToSpanStart(this Element child)
    {
        UiTree tree = child.TreeOrThrow();
        RequireScope();
        if (tree.PinToSpanStart(child.Node))
        {
            NodeHandle node = child.Node;
            Scope.OnCleanup(() => tree.UnpinFromSpanStart(node));
        }

        return child;
    }

    // Checks the box of a virtualized list and makes it one: its layout, its gap, and its list state.
    private static UiTree StartVirtual<T, TKey>(
        Element container,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        VirtualOptions options,
        [System.Diagnostics.CodeAnalysis.NotNull] ref VirtualListState? state,
        out bool horizontal
    )
    {
        UiTree tree = container.TreeOrThrow();
        LayoutStyle style = tree.WrittenStyleOf(container.Node);
        bool scrollsX = style.OverflowX >= XylemUI.Overflow.Hidden;
        bool scrollsY = style.OverflowY >= XylemUI.Overflow.Hidden;
        if (!scrollsX && !scrollsY)
        {
            throw new ArgumentException("A virtualized list's box scrolls along an axis.", nameof(container));
        }

        // A box that scrolls along both axes virtualizes the one the options name; the other scrolls across the rows (design §3.4,
        // "行 B4 で広げること", decided in row B4's round 3, question 10).
        bool alongX = options.Axis switch
        {
            null when scrollsX && scrollsY => throw new ArgumentException(
                "A virtualized list's box that scrolls along both axes needs VirtualOptions.Axis.",
                nameof(options)
            ),
            null => scrollsX,
            ScrollAxis.Horizontal when scrollsX => true,
            ScrollAxis.Vertical when scrollsY => false,
            _ => throw new ArgumentException("A virtualized list's box scrolls along the axis VirtualOptions.Axis names.", nameof(options)),
        };

        if (options is { Loop: true } && (options.StickyParent is not null || options.AccessibleParent is not null))
        {
            throw new ArgumentException("A virtualized list whose rows loop has no StickyParent or AccessibleParent.", nameof(options));
        }

        if (
            options.ExtentOf is not null
            && (
                options.FixedExtent is not null
                || options.EstimatedExtent is not null
                || options.Tiles is not null
                || options.Loop
                || options.FillsViewport
                || options.ViewportRows > 0
            )
        )
        {
            throw new ArgumentException(
                "A virtualized list whose ExtentOf gives the rows' lengths takes no FixedExtent, EstimatedExtent, Tiles, Loop, "
                    + "FillsViewport, or ViewportRows.",
                nameof(options)
            );
        }

        if (options.BottomAligned || options.FollowEnd || options.Growing is not null)
        {
            CheckEnd(options, alongX);
        }

        LengthPercentage gap = style.Algorithm switch
        {
            LayoutAlgorithm.Flex flex => alongX ? flex.Props.ColumnGap : flex.Props.RowGap,
            LayoutAlgorithm.Virtual list => list.Props.Gap,
            _ => default,
        };
        if (options.Tiles is { } tiles)
        {
            CheckTiles(options, tiles, gap, state);
        }

        StartFor(container, items, key);
        tree.SetStyle(
            container.Node,
            style with
            {
                Algorithm = new LayoutAlgorithm.Virtual(
                    new VirtualProps
                    {
                        Horizontal = alongX,
                        Gap = gap,
                        Tiles = options.Tiles is not null,
                    }
                ),
            }
        );
        state ??= new VirtualListState(tree.ScrollStateFor(container.Node));
        if (state.Scroll.Tree != tree || state.Scroll.Node != container.Node)
        {
            tree.SetScrollState(container.Node, state.Scroll);
        }

        state.SetCacheExtent(options.CacheExtent);
        horizontal = alongX;
        return tree;
    }

    // A list that keeps to its end is one of rows that go down and do not loop (design §3.4, "下にそろえる一覧").
    private static void CheckEnd(VirtualOptions options, bool alongX)
    {
        string? other =
            options.Loop ? nameof(VirtualOptions.Loop)
            : options.Tiles is not null ? nameof(VirtualOptions.Tiles)
            : alongX ? nameof(VirtualOptions.Axis)
            : null;
        if (other is not null)
        {
            string given =
                options.BottomAligned ? nameof(VirtualOptions.BottomAligned)
                : options.FollowEnd ? nameof(VirtualOptions.FollowEnd)
                : nameof(VirtualOptions.Growing);
            throw new ArgumentException(
                $"VirtualOptions.{given} is for a list of rows that go down; it does not go with VirtualOptions.{other}"
                    + (alongX && other == nameof(VirtualOptions.Axis) ? " along the horizontal axis." : "."),
                nameof(options)
            );
        }
    }

    // The combinations a grid of tiles does not take (design §3.4, "タイルの格子", PR #1505's proposal 3): each length and space has one
    // source.
    private static void CheckTiles(VirtualOptions options, TileLayout tiles, LengthPercentage gap, VirtualListState? state)
    {
        if (options.Loop || options.FixedExtent is not null || options.FillsViewport || options.ViewportRows > 0)
        {
            throw new ArgumentException("A grid of tiles takes no Loop, FixedExtent, FillsViewport, or ViewportRows.", nameof(options));
        }

        if (tiles.Columns is null == tiles.MinTileExtent is null)
        {
            throw new ArgumentException("A grid of tiles takes exactly one of TileLayout.Columns and MinTileExtent.", nameof(options));
        }

        if (tiles.TileExtent is null == tiles.AspectRatio is null)
        {
            throw new ArgumentException("A grid of tiles takes exactly one of TileLayout.TileExtent and AspectRatio.", nameof(options));
        }

        if (tiles.Columns is not null && tiles.Stretch == TileStretch.None)
        {
            throw new ArgumentException(
                "A grid of tiles with TileLayout.Columns stretches its tiles: TileStretch.None keeps MinTileExtent, which it has not.",
                nameof(options)
            );
        }

        if (gap.Value != 0)
        {
            throw new ArgumentException(
                "The box of a grid of tiles takes no gap: TileLayout.MainSpacing and CrossSpacing give its spaces.",
                nameof(options)
            );
        }

        if (state is { Columns: not null })
        {
            throw new ArgumentException("The rows of a grid of tiles take no VirtualColumns.", nameof(state));
        }
    }

    /// <summary>
    /// Keeps a row of a virtualized list after it leaves the list's range while a signal is true (design §3.4, "The rows that leave
    /// the range"), as Flutter's <c>AutomaticKeepAlive</c> keeps one: the row is neither laid out nor drawn there, and keeps its
    /// state. When the signal turns false, the next frame disposes the row if it is still outside the range. A cell of a table's row
    /// (<see cref="VirtualCells"/>) is kept the same way after its column leaves the columns' range (design §3.4, "2 軸の仮想化の残り").
    /// </summary>
    /// <param name="row">The node a row's render returns, or a cell's render.</param>
    /// <param name="keep">Whether to keep the row.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element KeepAlive(this Element row, IReadOnlySignal<bool> keep)
    {
        ArgumentNullException.ThrowIfNull(keep);
        UiTree tree = row.TreeOrThrow();
        RequireScope();
        NodeHandle node = row.Node;
        _ = Effect.Create(() =>
        {
            bool kept = keep.Get();
            if (tree.Nodes.IsAlive(node))
            {
                tree.SetKeepAlive(node, kept);
            }
        });
        return row;
    }

    /// <summary>
    /// Sets what a node is to assistive technology (design §4.4.1, "The shape of P02g"): each value the information leaves
    /// <see langword="null"/> keeps the one the node's part gives. A node with a role is a node of the accessibility tree; a node
    /// with none is left out, and its children go to the nearest node above that has one.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="info">The information.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element Accessible(this Element element, AccessibilityInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        element.TreeOrThrow().SetAccessibility(element.Node, info);
        return element;
    }

    /// <summary>
    /// Sets what a node is to assistive technology from a signal, as <see cref="Accessible(Element, AccessibilityInfo)"/> does, and
    /// again each time the signal changes.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="info">The information.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element Accessible(this Element element, IReadOnlySignal<AccessibilityInfo> info)
    {
        ArgumentNullException.ThrowIfNull(info);
        UiTree tree = element.TreeOrThrow();
        RequireScope();
        NodeHandle node = element.Node;
        _ = Effect.Create(() =>
        {
            AccessibilityInfo value = info.Get();
            if (tree.Nodes.IsAlive(node))
            {
                tree.SetAccessibility(node, value);
            }
        });
        return element;
    }

    // The checks of For, and the mark that the box takes no second one.
    private static void StartFor<T, TKey>(Element container, IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        UiTree tree = container.TreeOrThrow();
        RequireScope();
        if (!tree.Nodes.GetRef(container.Node).FirstChild.IsNone || !tree.ForContainers.Add(container.Node))
        {
            throw new ArgumentException("For fills a box with no child, and only one For fills a box.", nameof(container));
        }
    }

    /// <summary>
    /// Adds a handler of an action, in a phase of its route from the focused node (design §7, "Shortcuts and actions"). It runs in
    /// the current scope; once the scope is disposed it is not called, and the handler is removed (design §2.13).
    /// </summary>
    /// <typeparam name="TAction">The type of the action; a handler is called for that type only, not for a type derived from it.</typeparam>
    /// <param name="element">The node.</param>
    /// <param name="handler">
    /// The handler. In the bubble phase a handler that returns has handled the action, and
    /// <see cref="ActionEvent{TAction}.Propagate"/> passes it on to the node's ancestors.
    /// </param>
    /// <param name="phase">The phase of the route.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element OnAction<TAction>(this Element element, ActionHandler<TAction> handler, EventPhase phase = EventPhase.Bubble)
        where TAction : class, IAction
    {
        ArgumentNullException.ThrowIfNull(handler);
        UiTree tree = element.TreeOrThrow();
        NodeHandle node = element.Node;
        RequireScope();
        tree.AddActionHandler(node, phase, handler);
        Scope.OnCleanup(() =>
        {
            if (tree.Nodes.IsAlive(node))
            {
                _ = tree.RemoveActionHandler(node, phase, handler);
            }
        });
        return element;
    }

    /// <summary>
    /// Adds one handler of the actions of a type and of every type derived from it, as <see cref="OnAction"/> adds a handler of
    /// one type. A part whose actions have one base type, as a text field's, takes them all with it: a handler for each type
    /// would be an entry, a delegate, and a cleanup for each, on every node of the part.
    /// </summary>
    /// <typeparam name="TAction">The base type of the actions.</typeparam>
    /// <param name="element">The node.</param>
    /// <param name="handler">The handler, as for <see cref="OnAction"/>.</param>
    /// <param name="can">
    /// What answers whether the handler can take an action now (design §7, "Menu items that name actions"), for
    /// <see cref="CanDispatch(Element, IAction, Element?)"/>; <see langword="null"/> when it always can. It runs in the computation
    /// that asks, so the signals it reads run that computation again.
    /// </param>
    /// <param name="phase">The phase of the route.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element OnActionsOf<TAction>(
        this Element element,
        ActionHandler<TAction> handler,
        Func<TAction, bool>? can = null,
        EventPhase phase = EventPhase.Bubble
    )
        where TAction : class, IAction
    {
        ArgumentNullException.ThrowIfNull(handler);
        UiTree tree = element.TreeOrThrow();
        NodeHandle node = element.Node;
        RequireScope();
        tree.AddActionHandler(node, phase, handler, derived: true, can);
        Scope.OnCleanup(() =>
        {
            if (tree.Nodes.IsAlive(node))
            {
                _ = tree.RemoveActionHandler(node, phase, handler);
            }
        });
        return element;
    }

    /// <summary>
    /// Sets what the node calls itself for the key bindings (design §7, "Shortcuts and actions"): names, as <c>Editor</c>, and
    /// values, as <c>mode = full</c>, separated by spaces. A binding's condition (<see cref="Keymap.Bind"/>) is checked against the
    /// contexts of the focused node and its ancestors.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="context">The context; <see langword="null"/> or empty for none.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="FormatException">The text is not a context.</exception>
    public static Element KeyContext(this Element element, string? context)
    {
        element.TreeOrThrow().SetKeyContext(element.Node, context);
        return element;
    }

    /// <summary>
    /// Sets the context of the part that makes the node (design §7, "The default keys and actions"), which the default rows of
    /// the part's package name. It stays when the app gives the node a context of its own with <see cref="KeyContext"/>: the
    /// conditions see both as one.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="context">The context; <see langword="null"/> or empty for none.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="FormatException">The text is not a context.</exception>
    public static Element PartKeyContext(this Element element, string? context)
    {
        element.TreeOrThrow().SetKeyContext(element.Node, context, part: true);
        return element;
    }

    /// <summary>
    /// Finds the keys that ask for an action in the element's window now (design §7, "Shortcuts and actions"): the row of the
    /// window's keymap for an action of the type whose condition holds at the focused node and that no other row with the same
    /// keys wins over, a row that takes the keys' binding away included. A menu item and a tooltip show its keys in the window's
    /// locale (the primitives' <c>ToDisplayString</c>, design §7, "キーの表示"), which are then what the keys do. Read in a
    /// computation, it is read again when a row is added or taken out, the focus moves, or a node's context changes. Whether a
    /// node handles the action of a row is not asked: a row that another row with the same keys wins over is not shown, also when
    /// nothing handles the winning row's action and the key would go on to it.
    /// </summary>
    /// <typeparam name="TAction">
    /// The type of the action; a row for a type derived from it is not the type's. The rows are compared by the type alone:
    /// <see cref="KeyBindingFor(Element, IAction, Element?)"/> compares an action's values too.
    /// </typeparam>
    /// <param name="element">A node of the window.</param>
    /// <returns>The row; <see langword="null"/> when no keys ask for the action there.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static KeyBinding? KeyBindingFor<TAction>(this Element element)
        where TAction : class, IAction
    {
        UiThread.VerifyAccess();
        UiTree tree = element.TreeOrThrow();
        UiWindow window = tree.WindowOfElement(element.Node);
        window.Keymap.TrackChanges();
        NodeHandle start = window.Focus.KeyTarget;
        window.Actions.TrackAvailability(start);
        return KeymapLookup.BindingFor(window, start, typeof(TAction));
    }

    /// <summary>
    /// Finds the keys that ask for an action in the element's window, as <see cref="KeyBindingFor{TAction}(Element)"/> does, for
    /// the action's values and from a node (design §7, "Menu items that name actions"): a row whose action is of the action's type
    /// and has the same arguments, the public properties that can be set of a type that carries <see cref="ActionAttribute"/>, which the source
    /// generator compares (<see cref="ActionRegistry.Compare"/>); the conditions are those that hold at <paramref name="from"/>. A menu item reads the keys at the node the focus was on before its menu opened.
    /// </summary>
    /// <param name="element">A node of the window.</param>
    /// <param name="action">The action.</param>
    /// <param name="from">
    /// The node the conditions are read at; <see langword="null"/> for the focused node. A node that is no longer in the tree
    /// reads where a route starts with no focus, at the node the window's root function returned.
    /// </param>
    /// <returns>The row; <see langword="null"/> when no keys ask for the action there.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static KeyBinding? KeyBindingFor(this Element element, IAction action, Element? from = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        UiThread.VerifyAccess();
        UiTree tree = element.TreeOrThrow();
        UiWindow window = tree.WindowOfElement(element.Node);
        window.Keymap.TrackChanges();
        NodeHandle start = RouteStart(window, from, out bool atFocus);
        window.Actions.TrackAvailability(start, atFocus);
        return KeymapLookup.BindingFor(window, start, action.GetType(), action);
    }

    /// <summary>
    /// Dispatches an action in the element's window (design §7, "Shortcuts and actions"): it is routed from the focused node, or
    /// from the root when no node has the focus, whichever element this is called on. A button, a menu item, and a command palette
    /// ask for an action with it.
    /// </summary>
    /// <param name="element">A node of the window.</param>
    /// <param name="action">The action.</param>
    /// <returns>Whether a handler handled the action.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static bool Dispatch(this Element element, IAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        UiThread.VerifyAccess();
        UiTree tree = element.TreeOrThrow();
        UiWindow window = tree.WindowOfElement(element.Node);
        return window.Actions.Dispatch(window.Focus.KeyTarget, action);
    }

    /// <summary>
    /// Dispatches an action in the element's window from a node, as <see cref="Dispatch(Element, IAction)"/> does from the focused
    /// node (design §7, "Menu items that name actions"). A menu item and a command palette dispatch from the node the focus was on
    /// before they opened.
    /// </summary>
    /// <param name="element">A node of the window.</param>
    /// <param name="action">The action.</param>
    /// <param name="from">
    /// The node the route starts from; <see langword="null"/> for the focused node. From a node that is no longer in the tree,
    /// the route starts where it does with no focus, at the node the window's root function returned: the action does not reach
    /// the handlers of the node that has the focus now.
    /// </param>
    /// <returns>Whether a handler handled the action.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static bool Dispatch(this Element element, IAction action, Element? from)
    {
        ArgumentNullException.ThrowIfNull(action);
        UiThread.VerifyAccess();
        UiTree tree = element.TreeOrThrow();
        UiWindow window = tree.WindowOfElement(element.Node);
        return window.Actions.Dispatch(RouteStart(window, from, out _), action);
    }

    /// <summary>
    /// Returns whether an action of a type would find a handler if it were dispatched now in the element's window (design §7,
    /// "Shortcuts and actions"): a node on the route from the focused node has a handler for it, of either phase, and is not
    /// disabled. A capture handler counts too, though it handles the action only when it stops it. Read in a
    /// computation, it is read again when the focus moves, or a handler, a node's disabled state, or the window's activation
    /// changes. It has no action to ask with, so it does not look at state: a part's handler of the type counts also while the part
    /// cannot take the action, and an action of the tree's own always counts.
    /// <see cref="CanDispatch(Element, IAction, Element?)"/> asks with the action, and a menu item reads that one to show itself
    /// enabled.
    /// </summary>
    /// <typeparam name="TAction">The type of the action.</typeparam>
    /// <param name="element">A node of the window.</param>
    /// <returns>Whether a handler would be called.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static bool CanDispatch<TAction>(this Element element)
        where TAction : class, IAction
    {
        UiThread.VerifyAccess();
        UiTree tree = element.TreeOrThrow();
        UiWindow window = tree.WindowOfElement(element.Node);
        NodeHandle start = window.Focus.KeyTarget;
        window.Actions.TrackAvailability(start);
        return window.Actions.IsAvailable<TAction>(start);
    }

    /// <summary>
    /// Returns whether an action would be handled if it were dispatched now in the element's window from a node (design §7, "Menu
    /// items that name actions"). It asks more than <see cref="CanDispatch{TAction}(Element)"/>, which has no action to ask with: a
    /// part's handler answers whether it can take this action now (a text field cannot copy an empty selection), and the tree
    /// answers whether an action of its own would change something (a scrolling action with nothing to scroll would not). Read
    /// in a computation, it is read again when what it read changes; a menu item reads it to show itself enabled.
    /// </summary>
    /// <param name="element">A node of the window.</param>
    /// <param name="action">The action.</param>
    /// <param name="from">
    /// The node the route would start from; <see langword="null"/> for the focused node. A node that is no longer in the tree
    /// reads where a route starts with no focus.
    /// </param>
    /// <returns>Whether the action would be handled.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static bool CanDispatch(this Element element, IAction action, Element? from = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        UiThread.VerifyAccess();
        UiTree tree = element.TreeOrThrow();
        UiWindow window = tree.WindowOfElement(element.Node);
        NodeHandle start = RouteStart(window, from, out bool atFocus);
        window.Actions.TrackAvailability(start, atFocus);
        return window.Actions.IsAvailable(start, action);
    }

    // The node a route starts from: the focused node when none is given; the given one while it is in the tree, and where a
    // route starts with no focus once it is gone.
    private static NodeHandle RouteStart(UiWindow window, Element? from, out bool atFocus)
    {
        atFocus = from is null;
        if (from is not { } given)
        {
            return window.Focus.KeyTarget;
        }

        return window.Tree.Nodes.IsAlive(given.Node) ? given.Node : window.Focus.NoFocusTarget;
    }

    private static void RequireScope()
    {
        if (Scope.CurrentRef.IsNone)
        {
            throw new InvalidOperationException("A handler is added inside a scope, which owns it; there is no current scope.");
        }
    }

    // Writes a grid container's properties: the change returns the new properties, or null when they would be the same as those
    // there, which marks nothing. The change is a static lambda with its argument, so that no closure is made (Issue #1559).
    private static Element GridProperties<T>(Element element, T argument, GridChange<T> change)
        where T : allows ref struct
    {
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        if (style.Algorithm is not LayoutAlgorithm.Grid grid)
        {
            throw new InvalidOperationException("Only a grid has the properties of a grid.");
        }

        return change(grid.Props, argument) is { } props ? Write(element, tree, style with { Algorithm = new LayoutAlgorithm.Grid(props) }) : element;
    }

    // Writes a container's alignments (design §2.13, "The alignment of a container" and "The alignment of one child, the lines, and
    // overflow"); a value equal to the one there marks nothing. A container that lacks one of them, and a text leaf, whose lines are
    // no children, throw with the message.
    private static Element Align(Element element, in ContainerAlignment alignment, string only)
    {
        ref readonly LayoutStyle style = ref StyleOf(element, out UiTree tree);
        LayoutAlgorithm algorithm = (tree.Nodes.GetRef(element.Node).Text is null ? style.Algorithm.WithContainerAlignment(alignment) : null)
            ?? throw new InvalidOperationException(only);
        return ReferenceEquals(algorithm, style.Algorithm) ? element : Write(element, tree, style with { Algorithm = algorithm });
    }

    // A distribution of JustifyContent with its overflow, checked by range: not Enum.IsDefined, which allocated 5,096 B again on its
    // first calls after each blocking collection (NativeAOT, .NET 10.0.15; docs/benchmarks/ts1-text-style.md, "Enum.IsDefined").
    private static ContentAlignment Content(JustifyContent value, OverflowAlignment overflow)
    {
        if ((uint)value > (uint)global::XylemUI.JustifyContent.SpaceEvenly)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The distribution is a value of JustifyContent.");
        }

        bool safe = IsSafe(overflow);
        return
            !safe
            || value
                is global::XylemUI.JustifyContent.Start
                    or global::XylemUI.JustifyContent.End
                    or global::XylemUI.JustifyContent.FlexStart
                    or global::XylemUI.JustifyContent.FlexEnd
                    or global::XylemUI.JustifyContent.Center
            ? new ContentAlignment((AlignContentKeyword)value, safe)
            : throw new ArgumentException(NotAPosition, nameof(overflow));
    }

    // An alignment of AlignItems with its overflow, checked as Content is.
    private static ItemAlignment Item(AlignItems value, OverflowAlignment overflow)
    {
        if ((uint)value > (uint)global::XylemUI.AlignItems.SelfEnd)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The alignment is a value of AlignItems.");
        }

        bool safe = IsSafe(overflow);
        return
            !safe
            || value
                is global::XylemUI.AlignItems.Start
                    or global::XylemUI.AlignItems.End
                    or global::XylemUI.AlignItems.FlexStart
                    or global::XylemUI.AlignItems.FlexEnd
                    or global::XylemUI.AlignItems.Center
                    or global::XylemUI.AlignItems.SelfStart
                    or global::XylemUI.AlignItems.SelfEnd
            ? new ItemAlignment((AlignItemsKeyword)value, safe)
            : throw new ArgumentException(NotAPosition, nameof(overflow));
    }

    // A child's own alignment, or null to follow its parent's, whose overflow it then follows too: Safe with null throws (design
    // §2.13, "The alignment of one child, the lines, and overflow").
    private static ItemAlignment? Self(AlignItems? value, OverflowAlignment overflow)
    {
        if (value is { } own)
        {
            return Item(own, overflow);
        }

        return IsSafe(overflow)
            ? throw new ArgumentException(
                "Safe has no meaning with null: a child that follows its parent's alignment follows its overflow too.",
                nameof(overflow)
            )
            : null;
    }

    private static bool IsSafe(OverflowAlignment overflow) =>
        (uint)overflow <= (uint)OverflowAlignment.Safe
            ? overflow == OverflowAlignment.Safe
            : throw new ArgumentOutOfRangeException(nameof(overflow), overflow, "The overflow is a value of OverflowAlignment.");

    private const string NotAPosition =
        "Safe goes with Start, End, FlexStart, FlexEnd, Center, SelfStart, or SelfEnd only, as CSS's safe goes with a position.";

    // The node's layout style, read in place, and its tree. A setter compares the field it writes with the value there and writes
    // nothing for an equal value: no new style, no mark of the layout, and no allocation, so that a theme's effect may write its
    // layout values again at each change of the theme (design §2.13, "Writing the same value again"; Issue #1559).
    private static ref readonly LayoutStyle StyleOf(Element element, out UiTree tree)
    {
        tree = element.TreeOrThrow();
        return ref tree.WrittenStyleOf(element.Node);
    }

    // Writes a style that differs from the node's through the tree's one setter, which checks it and marks the layout.
    private static Element Write(Element element, UiTree tree, in LayoutStyle style)
    {
        tree.SetStyle(element.Node, style);
        return element;
    }

    // A change of a grid's properties with its argument: the new properties, or null when they would be the same.
    private delegate GridProps? GridChange<T>(GridProps props, T argument)
        where T : allows ref struct;

    // Writes fields of a text style through the tree's one setter, which takes a value and no delegate: the chain allocates nothing
    // (design §2.13, "The text style a container gives").
    private static Element WriteTextStyle(Element element, in InheritedTextStyle value)
    {
        element.TreeOrThrow().SetTextStyleField(element.Node, in value);
        return element;
    }

    private static float Check(float length, string name) =>
        float.IsFinite(length) && length >= 0
            ? length
            : throw new ArgumentOutOfRangeException(name, length, "A length is a finite number at or above 0.");

    // One side of Absolute or Pinned: a length in logical pixels, or auto for null.
    private static LengthPercentageAuto InsetSide(float? value, string name) =>
        value is { } pixels ? LengthPercentageAuto.Px(CheckFinite(pixels, name)) : LengthPercentageAuto.Auto;

    private static float CheckFinite(float length, string name) =>
        float.IsFinite(length) ? length : throw new ArgumentOutOfRangeException(name, length, "A length is a finite number.");
}
