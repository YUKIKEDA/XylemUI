using XylemUI.RecordTextSwitches.Primitives;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// The layouts a theme's parts set that the elements' methods do not (design §13.1, "Theme"): a surface as wide as the room up to a
/// width, a drawer's surface, a button row that stacks, a row whose end wraps below its start, an element kept at
/// its size, a grid with a gap of its own on each axis, an element taken out of the layout, one scrolled into view, and the color of a part's text.
/// </summary>
internal static class ThemeLayout
{
    /// <summary>
    /// Sets the color of a text a part made, under the looks of its states: <c>Foreground</c> writes a text leaf's own color, which
    /// goes over the look of <c>Disabled</c> too (design §5.0, "The color of text"; Issue #1676).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="color">The color.</param>
    /// <returns>The same element.</returns>
    public static Element Ink(Element text, Color color)
    {
        text.Tree!.SetForeground(text.Node, color);
        return text;
    }

    /// <summary>
    /// Asks the next frame to scroll an element into view, without the focus.
    /// </summary>
    /// <param name="element">The element, which may be placed later in the frame.</param>
    public static void BringIntoView(Element element) => element.Window.Focus.BringIntoView(element.Node);

    /// <summary>
    /// Makes an element a column as wide as the room up to a width, whose height may go below its content's: Fluent v9's dialog
    /// surface, a fixed box with an inset of 0, a margin of auto, and a largest width.
    /// </summary>
    /// <param name="element">The element to lay out.</param>
    /// <param name="width">The largest width, in logical pixels.</param>
    /// <returns>The same element.</returns>
    public static Element FillUpTo(Element element, float width)
    {
        UiTree tree = element.Tree!;
        tree.SetStyle(
            element.Node,
            tree.WrittenStyleOf(element.Node) with
            {
                Algorithm = LayoutAlgorithm.Flex.Column,
                Width = Length.Px(width),
                MaxWidth = Length.Percent(1),
                MinHeight = Length.Px(0),
            }
        );
        return element;
    }

    /// <summary>
    /// Makes an element a drawer's surface: a column of a length along its edge's normal, at most the room, and the whole length
    /// along its edge (Fluent v9's drawer: its size, with a largest width of 100vw and height of 100vh).
    /// </summary>
    /// <param name="element">The element to lay out.</param>
    /// <param name="length">The length, in logical pixels; <see langword="null"/> for the whole room (the full size).</param>
    /// <param name="bottom">Whether the drawer is at the bottom edge, where the length is a height.</param>
    /// <returns>The same element.</returns>
    public static Element DrawerSurface(Element element, float? length, bool bottom)
    {
        UiTree tree = element.Tree!;
        Length size = length is { } px ? Length.Px(px) : Length.Percent(1);
        tree.SetStyle(
            element.Node,
            tree.WrittenStyleOf(element.Node) with
            {
                Algorithm = LayoutAlgorithm.Flex.Column,
                Width = bottom ? Length.Percent(1) : size,
                Height = bottom ? size : Length.Percent(1),
                MaxWidth = Length.Percent(1),
                MaxHeight = Length.Percent(1),
                MinHeight = Length.Px(0),
            }
        );
        return element;
    }

    /// <summary>
    /// Makes a box take the focus while it can scroll down, so that the keys scroll it. A box that has the focus when it can no longer
    /// scroll keeps it until the focus leaves, so that the user does not lose their place (Issue #2271).
    /// </summary>
    /// <param name="box">The box.</param>
    /// <param name="state">The box's scroll state.</param>
    public static void FocusableWhileItScrolls(Element box, ScrollState state)
    {
        IReadOnlySignal<bool> focused = box.IsFocused();
        _ = Effect.Create(() =>
        {
            // A window that is not active keeps its focused node, whose signal is then false.
            bool keeps = focused.Get() || box.Tree!.WindowOf(box.Node).Focus.Focused == box.Node;
            _ = box.Focusable(state.MaxOffset.Get().Y > 0 || keeps);
        });
    }

    /// <summary>
    /// Takes an element out of the layout, or puts it back: a hidden element takes no room and is not drawn, as CSS's
    /// <c>display: none</c> (a Fluent field's message while it has no text).
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="shown">Whether it is in the layout.</param>
    /// <returns>The same element.</returns>
    public static Element Show(Element element, bool shown)
    {
        UiTree tree = element.Tree!;
        LayoutStyle style = tree.WrittenStyleOf(element.Node);
        if (style.Hidden != !shown)
        {
            tree.SetStyle(element.Node, style with { Hidden = !shown });
        }

        return element;
    }

    /// <summary>
    /// Gives an element a least width unless its least width is already larger: a least width in pixels below it, or none, becomes
    /// it; a larger one, or one the app gave in another unit, stays (a settings row's editor, Issue #2414).
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="width">The least width, in pixels.</param>
    /// <returns>The same element.</returns>
    public static Element AtLeastWide(Element element, float width)
    {
        Length least = element.Tree!.WrittenStyleOf(element.Node).MinWidth;
        return least.IsAuto || (least.Kind == LengthKind.Px && least.Value < width) ? element.MinWidth(width) : element;
    }

    /// <summary>
    /// Makes an element a column whose height may go below its content's, so that a box that scrolls inside shrinks to the room. The
    /// gaps between its children stay (Issue #2109).
    /// </summary>
    /// <param name="element">The element to lay out.</param>
    /// <returns>The same element.</returns>
    public static Element ShrinkingColumn(Element element)
    {
        UiTree tree = element.Tree!;
        LayoutStyle style = tree.WrittenStyleOf(element.Node);
        LayoutAlgorithm.Flex column = LayoutAlgorithm.Flex.Column;
        tree.SetStyle(
            element.Node,
            style with
            {
                Algorithm = style.Algorithm is LayoutAlgorithm.Flex { Props: var props }
                    ? new LayoutAlgorithm.Flex(column.Props with { RowGap = props.RowGap, ColumnGap = props.ColumnGap })
                    : column,
                MinHeight = Length.Px(0),
            }
        );
        return element;
    }

    /// <summary>
    /// Keeps an element's size when its row or column has less room than its content needs (CSS's <c>flex-shrink: 0</c>): a text on one
    /// line in a box that clips it.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The same element.</returns>
    public static Element Keep(Element element)
    {
        UiTree tree = element.Tree!;
        tree.SetStyle(element.Node, tree.WrittenStyleOf(element.Node) with { FlexShrink = 0 });
        return element;
    }

    /// <summary>
    /// Returns the font of a text as its own values and its ancestors' give it now, for a range of another weight: a range's style
    /// takes a whole font.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The font.</returns>
    public static XylemUI.Text.FontRequest FontOf(Element text) => text.Tree!.TextStyleOf(text.Node).Font;

    /// <summary>
    /// Makes a row wrap its children onto more lines when they do not fit, as CSS's <c>flex-wrap: wrap</c>: Fluent v9's message bar,
    /// which goes from one line to more when its content overflows (react-message-bar's useMessageBar.ts lines 22 to 26), and
    /// WinUI's InfoBarPanel, which puts the title, the message, and the action across while they fit.
    /// </summary>
    /// <param name="element">The row.</param>
    /// <returns>The same row.</returns>
    public static Element WrapRow(Element element)
    {
        UiTree tree = element.Tree!;
        LayoutStyle style = tree.WrittenStyleOf(element.Node);
        FlexProps props = style.Algorithm is LayoutAlgorithm.Flex flex ? flex.Props : new FlexProps { Direction = FlexDirection.Row };
        tree.SetStyle(element.Node, style with { Algorithm = new LayoutAlgorithm.Flex(props with { Wrap = FlexWrap.Wrap }) });
        return element;
    }

    /// <summary>
    /// Sets the gap between the columns of a row that wraps, and none between its lines (CSS's <c>column-gap</c> with no
    /// <c>row-gap</c>): Fluent v9's tag picker, which has the chips' group and its input spacingHorizontalXXS apart
    /// (react-tag-picker's useTagPickerControlStyles.styles.ts line 30).
    /// </summary>
    /// <param name="element">The row.</param>
    /// <param name="gap">The gap between the columns, finite and at or above 0.</param>
    /// <returns>The same row.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="gap"/> is negative or not a finite number, as
    /// <see cref="ElementExtensions.Gap(Element, float)"/> takes none (Issue #1188).</exception>
    public static Element ColumnGap(Element element, float gap)
    {
        UiTree tree = element.Tree!;
        LayoutStyle style = tree.WrittenStyleOf(element.Node);
        var column = LengthPercentage.Px(CheckGap(gap, nameof(gap)));
        var row = LengthPercentage.Px(0);
        if (style.Algorithm is LayoutAlgorithm.Flex { Props: var held } && held.ColumnGap.Equals(column) && held.RowGap.Equals(row))
        {
            // An equal value changes nothing (design §2.13).
            return element;
        }

        FlexProps props = style.Algorithm is LayoutAlgorithm.Flex flex ? flex.Props : new FlexProps { Direction = FlexDirection.Row };
        tree.SetStyle(element.Node, style with { Algorithm = new LayoutAlgorithm.Flex(props with { ColumnGap = column, RowGap = row }) });
        return element;
    }

    /// <summary>
    /// Sets the gap between the columns of a grid and the gap between its rows, each its own (CSS's <c>column-gap</c> and
    /// <c>row-gap</c>): a Fluent description list, whose values are nearer to their keys than its items to each other.
    /// </summary>
    /// <param name="element">The grid.</param>
    /// <param name="column">The gap between the columns, in logical pixels.</param>
    /// <param name="row">The gap between the rows, in logical pixels.</param>
    /// <returns>The same grid.</returns>
    /// <exception cref="InvalidOperationException">The element is not a grid.</exception>
    public static Element GridGaps(Element element, float column, float row)
    {
        UiTree tree = element.Tree!;
        LayoutStyle style = tree.WrittenStyleOf(element.Node);
        if (style.Algorithm is not LayoutAlgorithm.Grid grid)
        {
            throw new InvalidOperationException("Only a grid has gaps between columns and rows of their own.");
        }

        GridProps props = grid.Props with { ColumnGap = LengthPercentage.Px(column), RowGap = LengthPercentage.Px(row) };
        if (props != grid.Props)
        {
            tree.SetStyle(element.Node, style with { Algorithm = new LayoutAlgorithm.Grid(props) });
        }

        return element;
    }

    /// <summary>
    /// Sets the color of a node's text, or, with <see langword="null"/>, takes it away so that the node takes its parent's: the
    /// chevron of a Fluent column view's row, colorNeutralForeground2 but the row's own text in high contrast.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="color">The color; <see langword="null"/> for the parent's.</param>
    /// <returns>The same node.</returns>
    public static Element Foreground(Element element, Color? color)
    {
        element.Tree!.SetForeground(element.Node, color);
        return element;
    }

    /// <summary>
    /// Puts a node at the end of the children of a node a part made and handed to the theme: the line that a table's header grip
    /// shows while it is dragged (<see cref="TableHeaderLook.Grip"/>), which the grip's pressed state shows.
    /// </summary>
    /// <param name="parent">The node the part made.</param>
    /// <param name="child">The node to put in it, of the same window with no parent.</param>
    /// <returns>The parent.</returns>
    public static Element Append(Element parent, Element child)
    {
        UiTree tree = parent.Tree!;
        ErrorNode.Verify(tree, child, "The node a theme puts in a part's node must be a node of the same window with no parent.");
        tree.AppendChild(parent.Node, child.Node);
        return parent;
    }

    /// <summary>
    /// Gives the empty close button of an info bar, a toast, or a teaching tip (<see cref="Primitive.CloseButton"/>), or a property
    /// grid's empty "Reset to default" button (<see cref="PropertyGridOptions.ResetButton"/>), its face: the face goes into the
    /// button's empty content.
    /// </summary>
    /// <param name="close">The button.</param>
    /// <param name="face">The face, a node of the same window with no parent.</param>
    /// <returns>The same close button.</returns>
    public static Element CloseFace(Element close, Element face)
    {
        UiTree tree = close.Tree!;
        tree.AppendChild(tree.Nodes.GetRef(close.Node).FirstChild, face.Node);
        return close;
    }

    /// <summary>
    /// Says whether an element has a sibling before it and one after it, read when it is drawn: a Fluent timeline's item, whose rail
    /// runs up to the item before and down to the item after (CSS's <c>:first-child</c> and <c>:last-child</c>, by which Ant Design
    /// hides the last item's rail). A parent whose children change is laid out and drawn again, so the draw of each child reads the
    /// new siblings.
    /// </summary>
    /// <param name="element">The element; one with no tree or no parent has neither.</param>
    /// <returns>Whether a sibling comes before it, and whether one comes after it.</returns>
    public static (bool Before, bool After) Siblings(Element element)
    {
        if (element.Tree is not { } tree || !tree.Nodes.IsAlive(element.Node))
        {
            return (false, false);
        }

        ref UiNode node = ref tree.Nodes.GetRef(element.Node);
        if (node.Parent.IsNone)
        {
            return (false, false);
        }

        return (tree.Nodes.GetRef(node.Parent).FirstChild != element.Node, !node.NextSibling.IsNone);
    }

    /// <summary>
    /// Takes a gap a theme gives a layout: finite and at or above 0, as <see cref="ElementExtensions.Gap(Element, float)"/> takes
    /// it. A theme's spacing tokens are the app's to write (Issue #1188).
    /// </summary>
    /// <param name="gap">The gap to take.</param>
    /// <param name="name">The parameter's name.</param>
    /// <returns>The gap, unchanged.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="gap"/> is negative or not a finite number.</exception>
    internal static float CheckGap(float gap, string name) =>
        float.IsFinite(gap) && gap >= 0 ? gap : throw new ArgumentOutOfRangeException(name, gap, "A gap is a finite number at or above 0.");

    /// <summary>
    /// Lays a row out across, its children centered across it, or wrapped: its children in a column at the start, a gap apart (the
    /// Windows Community Toolkit's SettingsCard, whose part goes below its title while the card is narrow).
    /// </summary>
    /// <remarks>
    /// Both layouts are made from the row's flex values when the wrap is made, so a change between them allocates nothing.
    /// </remarks>
    internal sealed class RowWrap
    {
        private readonly Element _row;
        private readonly LayoutAlgorithm.Flex _across;
        private readonly LayoutAlgorithm.Flex _wrapped;

        /// <summary>Initializes a new instance of the <see cref="RowWrap"/> class for the row, from its flex values now.</summary>
        /// <param name="row">The row.</param>
        /// <param name="gap">The gap between the children while they are wrapped, in logical pixels, finite and at or above 0.</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="gap"/> is negative or not a finite number.</exception>
        public RowWrap(Element row, float gap)
        {
            _ = CheckGap(gap, nameof(gap));
            _row = row;
            LayoutStyle style = row.Tree!.WrittenStyleOf(row.Node);
            FlexProps props = style.Algorithm is LayoutAlgorithm.Flex flex ? flex.Props : new FlexProps { Direction = FlexDirection.Row };
            _across = new LayoutAlgorithm.Flex(
                props with
                {
                    Direction = FlexDirection.Row,
                    AlignItems = new ItemAlignment(AlignItemsKeyword.Center),
                }
            );
            _wrapped = new LayoutAlgorithm.Flex(
                props with
                {
                    Direction = FlexDirection.Column,
                    AlignItems = new ItemAlignment(AlignItemsKeyword.Start),
                    RowGap = LengthPercentage.Px(gap),
                }
            );
        }

        /// <summary>Lays the row out wrapped or across; the same layout as now writes nothing.</summary>
        /// <param name="wrapped">Whether the children wrap into a column.</param>
        public void Set(bool wrapped)
        {
            UiTree tree = _row.Tree!;
            LayoutStyle style = tree.WrittenStyleOf(_row.Node);
            LayoutAlgorithm.Flex algorithm = wrapped ? _wrapped : _across;
            if (!ReferenceEquals(style.Algorithm, algorithm))
            {
                tree.SetStyle(_row.Node, style with { Algorithm = algorithm });
            }
        }
    }

    /// <summary>
    /// Lays a message bar out on one line while its parts fit at their own widths, or with its actions on a line below (Fluent v9's
    /// MessageBar and its <c>useMessageBarReflow.ts</c>, whose <c>nowrap</c> line becomes <c>multiline</c> when it overflows).
    /// </summary>
    /// <remarks>
    /// On one line: the start, the text, the actions, and the end, centered across it. Wrapped: the start, the text, and the end, at
    /// the top, each part of the text on its own line, then the actions on a line of their own, at its end. The actions move after the end among the bar's children, as
    /// Fluent v9 renders its dismiss button before the actions then (<c>renderMessageBarActions.tsx</c> lines 24 to 26), so the
    /// keyboard follows what is seen; a move keeps the focus. Both layouts are made when this is, so a change between them allocates
    /// nothing. The widths are measured, not laid out: a bar that stays as it is costs no layout pass.
    /// </remarks>
    internal sealed class BarWrap
    {
        // The rounding of the parts' widths, added here in another order than the layout adds them.
        private const float Tolerance = 0.01f;

        private readonly Element _bar;
        private readonly Element _start;
        private readonly Element _text;
        private readonly Element? _actions;
        private readonly Element? _end;
        private readonly BarWrapSpacing _spacing;
        private bool _wrapped;

        /// <summary>Initializes a new instance of the <see cref="BarWrap"/> class and lays the bar out on one line.</summary>
        /// <param name="bar">The bar, a row of the parts in the order of the parameters.</param>
        /// <param name="start">The part at the start, such as the icon.</param>
        /// <param name="text">The text, a row of its parts that wraps, which takes the room the others leave.</param>
        /// <param name="actions">The actions, a row; <see langword="null"/> for none.</param>
        /// <param name="end">The part at the end, such as the close button; <see langword="null"/> for none.</param>
        /// <param name="spacing">The space at the bar's start and the space around the wrapped lines.</param>
        public BarWrap(Element bar, Element start, Element text, Element? actions, Element? end, BarWrapSpacing spacing)
        {
            (_bar, _start, _text, _actions, _end, _spacing) = (bar, start, text, actions, end, spacing);
            _ = text.FlexGrow(1).MinWidth(0);
            Lay();
        }

        /// <summary>
        /// Lays the bar out on one line or wrapped, by the width the last layout gave it. It is called when that width or a part's own
        /// width has changed, after a layout; one that changes the bar is laid out again in the same frame.
        /// </summary>
        /// <param name="width">The width of the bar's border box, in logical pixels.</param>
        public void Fit(float width)
        {
            bool wrapped = width + Tolerance < WidthOnOneLine();
            if (wrapped != _wrapped)
            {
                _wrapped = wrapped;
                Lay();
            }
        }

        // What the bar takes with every part at its content's width: its border, the space at its start, and the parts, whose own
        // paddings are the spaces between them.
        private float WidthOnOneLine()
        {
            Edges border = _bar.Tree!.Nodes.GetRef(_bar.Node).Layout.Border;
            float width = border.Left + border.Right + _spacing.Start + ContentWidth(_start) + ContentWidth(_text);
            return width + (_actions is { } actions ? ContentWidth(actions) : 0) + (_end is { } end ? ContentWidth(end) : 0);
        }

        private void Lay()
        {
            UiTree tree = _bar.Tree!;
            NodeHandle beforeActions = _text.Node;
            if (_actions is { } actions)
            {
                // Among the children, the actions are after the text on one line and after the end part when they wrap.
                if (_end is { } end && tree.Nodes.GetRef(_wrapped ? end.Node : actions.Node).NextSibling.IsNone)
                {
                    (NodeHandle from, NodeHandle to) = _wrapped ? (beforeActions, end.Node) : (end.Node, beforeActions);
                    tree.DetachAfter(_bar.Node, from, actions.Node);
                    tree.InsertAfter(_bar.Node, to, actions.Node);
                }

                _ = actions.Margin(0, _wrapped ? _spacing.AboveActions : 0, 0, _wrapped ? _spacing.Bottom : 0);
                tree.SetStyle(actions.Node, tree.WrittenStyleOf(actions.Node) with { FlexBasis = _wrapped ? Length.Percent(1) : Length.Auto });
            }

            // The text starts the wrapped line from a width of 0, so that the end part stays on its line, and each of its parts after the
            // first takes a whole line. That is a share of the text's width, not a column: the width the content asks for stays that of
            // one line, and a bar as wide as its content sees when there is room again.
            tree.SetStyle(_text.Node, tree.WrittenStyleOf(_text.Node) with { FlexBasis = _wrapped ? Length.Px(0) : Length.Auto });
            NodeHandle part = tree.Nodes.GetRef(_text.Node).FirstChild;
            while (!(part = tree.Nodes.GetRef(part).NextSibling).IsNone)
            {
                tree.SetStyle(part, tree.WrittenStyleOf(part) with { FlexBasis = _wrapped ? Length.Percent(1) : Length.Auto });
            }

            _ = _bar.Padding(_spacing.Start, _wrapped ? _spacing.Top : 0, 0, _wrapped && _actions is null ? _spacing.Bottom : 0);
            LayoutStyle style = tree.WrittenStyleOf(_bar.Node);
            tree.SetStyle(_bar.Node, style with { Algorithm = _wrapped ? Wrapped : OneLine });
        }

        // The width of an element with all the room its content asks for, which writes nothing in the tree's layout.
        private static float ContentWidth(Element element)
        {
            var input = new LayoutInput(
                OptionalSize.None,
                KnownWidthIsDefinite: false,
                KnownHeightIsDefinite: false,
                OptionalSize.None,
                AvailableSize.MaxContent,
                SizingMode.InherentSize,
                RequestedAxis.Both
            );
            UiTree tree = element.Tree!;
            tree.LayoutScale = element.Window.Scale;
            return LayoutEngine.LayoutChild(tree, element.Node, in input, commit: false).Width;
        }

        private static LayoutAlgorithm.Flex OneLine { get; } =
            new(new FlexProps { Direction = FlexDirection.Row, AlignItems = new ItemAlignment(AlignItemsKeyword.Center) });

        private static LayoutAlgorithm.Flex Wrapped { get; } =
            new(
                new FlexProps
                {
                    Direction = FlexDirection.Row,
                    Wrap = FlexWrap.Wrap,
                    AlignItems = new ItemAlignment(AlignItemsKeyword.Start),
                }
            );
    }

    /// <summary>
    /// The spaces of a bar that <see cref="BarWrap"/> lays out, in logical pixels.
    /// </summary>
    /// <param name="Start">The space at the bar's start, on one line and wrapped.</param>
    /// <param name="Top">The space above the first line while it is wrapped.</param>
    /// <param name="AboveActions">The space above the line of the actions.</param>
    /// <param name="Bottom">The space below the last line while it is wrapped, with actions or without.</param>
    internal readonly record struct BarWrapSpacing(float Start, float Top, float AboveActions, float Bottom)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "BarWrapSpacing";
            }

            var text = RecordText.Begin("BarWrapSpacing");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    /// <summary>
    /// Lays a row of buttons out at the end of the row, or stacked and stretched across (Fluent v9's dialog actions in a narrow
    /// window).
    /// </summary>
    /// <remarks>
    /// The row keeps the gap and the other flex values it has when the stack is made. Both layouts are made then, so a change
    /// between them allocates nothing. They are copies: a gap or another flex value set on the row later is lost at the next
    /// change between them, which puts back the values copied when the stack was made.
    /// </remarks>
    internal sealed class RowStack
    {
        private readonly Element _row;
        private readonly LayoutAlgorithm.Flex _across;
        private readonly LayoutAlgorithm.Flex _stacked;

        /// <summary>Initializes a new instance of the <see cref="RowStack"/> class for the row, from its flex values now.</summary>
        /// <param name="row">The row.</param>
        public RowStack(Element row)
        {
            _row = row;
            LayoutStyle style = row.Tree!.WrittenStyleOf(row.Node);
            FlexProps props = style.Algorithm is LayoutAlgorithm.Flex flex ? flex.Props : new FlexProps { Direction = FlexDirection.Row };
            props = props with { JustifyContent = new ContentAlignment(AlignContentKeyword.FlexEnd) };
            _across = new LayoutAlgorithm.Flex(
                props with
                {
                    Direction = FlexDirection.Row,
                    AlignItems = new ItemAlignment(AlignItemsKeyword.Center),
                }
            );
            _stacked = new LayoutAlgorithm.Flex(
                props with
                {
                    Direction = FlexDirection.Column,
                    AlignItems = new ItemAlignment(AlignItemsKeyword.Stretch),
                }
            );
        }

        /// <summary>Lays the row out stacked or across.</summary>
        /// <param name="stacked">Whether the buttons stack.</param>
        public void Set(bool stacked)
        {
            UiTree tree = _row.Tree!;
            LayoutStyle style = tree.WrittenStyleOf(_row.Node);
            LayoutAlgorithm algorithm = stacked ? _stacked : _across;
            if (!ReferenceEquals(style.Algorithm, algorithm))
            {
                tree.SetStyle(_row.Node, style with { Algorithm = algorithm });
            }
        }
    }
}
