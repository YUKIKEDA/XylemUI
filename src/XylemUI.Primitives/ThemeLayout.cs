namespace XylemUI.Primitives;

/// <summary>
/// The layouts a theme's parts set that the elements' methods do not (design §13.1, "Theme"): a surface as wide as the room up to a
/// width, a drawer's surface, a button row that stacks, a row whose end wraps below its start, an element that grows along its row,
/// a grid with a gap of its own on each axis, an element taken out of the layout, and the color of a part's text.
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
            tree.Nodes.GetRef(element.Node).Layout.Style with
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
            tree.Nodes.GetRef(element.Node).Layout.Style with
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
    /// Takes an element out of the layout, or puts it back: a hidden element takes no room and is not drawn, as CSS's
    /// <c>display: none</c> (a Fluent field's message while it has no text).
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="shown">Whether it is in the layout.</param>
    /// <returns>The same element.</returns>
    public static Element Show(Element element, bool shown)
    {
        UiTree tree = element.Tree!;
        LayoutStyle style = tree.Nodes.GetRef(element.Node).Layout.Style;
        if (style.Hidden != !shown)
        {
            tree.SetStyle(element.Node, style with { Hidden = !shown });
        }

        return element;
    }

    /// <summary>
    /// Makes an element a column whose height may go below its content's, so that a box that scrolls inside shrinks to the room.
    /// </summary>
    /// <param name="element">The element to lay out.</param>
    /// <returns>The same element.</returns>
    public static Element ShrinkingColumn(Element element)
    {
        UiTree tree = element.Tree!;
        tree.SetStyle(
            element.Node,
            tree.Nodes.GetRef(element.Node).Layout.Style with
            {
                Algorithm = LayoutAlgorithm.Flex.Column,
                MinHeight = Length.Px(0),
            }
        );
        return element;
    }

    /// <summary>
    /// Makes an element take the room its row leaves (CSS's <c>flex-grow: 1</c>), and lets it shrink below its content's width
    /// (<c>min-width: 0</c>): a settings row's title and description before its part.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The same element.</returns>
    public static Element Grow(Element element)
    {
        UiTree tree = element.Tree!;
        tree.SetStyle(element.Node, tree.Nodes.GetRef(element.Node).Layout.Style with { FlexGrow = 1, MinWidth = Length.Px(0) });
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
        tree.SetStyle(element.Node, tree.Nodes.GetRef(element.Node).Layout.Style with { FlexShrink = 0 });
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
    /// Makes an element take a share of the room its row has, from a basis of 0 (CSS's <c>flex: weight 1 0</c>), and lets it shrink
    /// below its content's width: WinUI's date picker's columns, which share the picker's width as 78, 132, and 78 stars.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="weight">Its share against its siblings'.</param>
    /// <returns>The same element.</returns>
    public static Element Share(Element element, float weight)
    {
        UiTree tree = element.Tree!;
        tree.SetStyle(
            element.Node,
            tree.Nodes.GetRef(element.Node).Layout.Style with
            {
                FlexGrow = weight,
                FlexBasis = Length.Px(0),
                MinWidth = Length.Px(0),
            }
        );
        return element;
    }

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
        LayoutStyle style = tree.Nodes.GetRef(element.Node).Layout.Style;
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
        LayoutStyle style = tree.Nodes.GetRef(element.Node).Layout.Style;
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
        LayoutStyle style = tree.Nodes.GetRef(element.Node).Layout.Style;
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
    /// Puts a node at the end of the children of a node a part made and handed to the theme: the line that a table's header grip
    /// shows while it is dragged (<see cref="TableHeaderLook.Grip"/>), which the grip's pressed state shows.
    /// </summary>
    /// <param name="parent">The node the part made.</param>
    /// <param name="child">The node to put in it, of the same tree with no parent.</param>
    /// <returns>The parent.</returns>
    public static Element Append(Element parent, Element child)
    {
        UiTree tree = parent.Tree!;
        ErrorNode.Verify(tree, child, "The node a theme puts in a part's node must be a node of the same tree with no parent.");
        tree.AppendChild(parent.Node, child.Node);
        return parent;
    }

    /// <summary>
    /// Gives the empty close button of an info bar, a toast, or a teaching tip (<see cref="Primitive.CloseButton"/>) its face: the
    /// face goes into the button's empty content.
    /// </summary>
    /// <param name="close">The close button.</param>
    /// <param name="face">The face, a node of the same tree with no parent.</param>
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
            LayoutStyle style = row.Tree!.Nodes.GetRef(row.Node).Layout.Style;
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
            LayoutStyle style = tree.Nodes.GetRef(_row.Node).Layout.Style;
            LayoutAlgorithm.Flex algorithm = wrapped ? _wrapped : _across;
            if (!ReferenceEquals(style.Algorithm, algorithm))
            {
                tree.SetStyle(_row.Node, style with { Algorithm = algorithm });
            }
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
            LayoutStyle style = row.Tree!.Nodes.GetRef(row.Node).Layout.Style;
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
            LayoutStyle style = tree.Nodes.GetRef(_row.Node).Layout.Style;
            LayoutAlgorithm algorithm = stacked ? _stacked : _across;
            if (!ReferenceEquals(style.Algorithm, algorithm))
            {
                tree.SetStyle(_row.Node, style with { Algorithm = algorithm });
            }
        }
    }
}
