namespace XylemUI.Primitives;

/// <summary>
/// The layouts a theme's dialog parts set that the elements' methods do not (design §13.1, "Theme"): a surface as wide as the room
/// up to a width, a drawer's surface, and a button row that stacks.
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
    /// <param name="row">The row.</param>
    /// <param name="stacked">Whether the buttons stack.</param>
    /// <remarks>The row keeps its gap and its other flex values.</remarks>
    public static void StackRow(Element row, bool stacked)
    {
        UiTree tree = row.Tree!;
        LayoutStyle style = tree.Nodes.GetRef(row.Node).Layout.Style;
        FlexProps props = style.Algorithm is LayoutAlgorithm.Flex flex ? flex.Props : new FlexProps { Direction = FlexDirection.Row };
        tree.SetStyle(
            row.Node,
            style with
            {
                Algorithm = new LayoutAlgorithm.Flex(
                    props with
                    {
                        Direction = stacked ? FlexDirection.Column : FlexDirection.Row,
                        JustifyContent = new ContentAlignment(AlignContentKeyword.FlexEnd),
                        AlignItems = new ItemAlignment(stacked ? AlignItemsKeyword.Stretch : AlignItemsKeyword.Center),
                    }
                ),
            }
        );
    }
}
