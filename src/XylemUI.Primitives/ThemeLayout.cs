namespace XylemUI.Primitives;

/// <summary>
/// The layouts a theme's parts set that the elements' methods do not (design §13.1, "Theme"): a surface as wide as the room up to a
/// width, a drawer's surface, a button row that stacks, and an element taken out of the layout.
/// </summary>
internal static class ThemeLayout
{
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
    /// Stretches an element across its row's height, whatever the row's alignment of its items (CSS's <c>align-self: stretch</c>): a
    /// Fluent field's text in its box, whose frames are centered.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The same element.</returns>
    public static Element StretchSelf(Element element)
    {
        UiTree tree = element.Tree!;
        tree.SetStyle(element.Node, tree.Nodes.GetRef(element.Node).Layout.Style with { AlignSelf = new ItemAlignment(AlignItemsKeyword.Stretch) });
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
            tree.SetStyle(_row.Node, style with { Algorithm = stacked ? _stacked : _across });
        }
    }
}
