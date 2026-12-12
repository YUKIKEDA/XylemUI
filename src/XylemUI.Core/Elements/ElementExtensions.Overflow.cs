namespace XylemUI;

/// <content>
/// The boxes that hide the children that do not fit (design §13.1, "The overflow").
/// </content>
public static partial class ElementExtensions
{
    // The mark the effect of OverflowKeep writes; not one of NodeProperties, which lists what an app binds by name.
    private static readonly NodeProperty<bool> OverflowKeepProperty = new(nameof(OverflowKeep), static (tree, node, value) =>
        tree.SetOverflowKeep(node, value)
    );

    /// <summary>
    /// Makes a flex container hide, in each layout, the children that do not fit along its main axis, and write their number to
    /// <paramref name="state"/> after the layout (design §13.1, "The overflow"). One child marked with <see cref="OverflowButton"/>
    /// is the button that shows the hidden children, and the other children are the items. When every item fits, the button is
    /// hidden. Otherwise the button and the items kept with <see cref="OverflowKeep"/> take their room first, and the other items are
    /// placed from the end opposite <paramref name="from"/> while they fit; the rest are hidden, so that the hidden items follow each
    /// other from <paramref name="from"/>, the kept ones left out. An item's room is its hypothetical main size with its margins
    /// (CSS Flexbox §9.2), with the container's gap between items. A hidden child is treated as one whose layout style is hidden: it
    /// takes no room, is neither drawn nor hit, takes no focus, and is left out of the accessibility tree. A focused node inside an
    /// item that becomes hidden gives the focus to the button. A state attached to another box is moved to this one.
    /// </summary>
    /// <param name="row">The flex container.</param>
    /// <param name="state">The state the number of hidden items is written to.</param>
    /// <param name="from">The end the items are hidden from.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException"><paramref name="row"/> is not a flex container.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="from"/> is not a value of <see cref="OverflowFrom"/>.</exception>
    [UiThreadOnly]
    public static Element OverflowItems(this Element row, OverflowState state, OverflowFrom from = OverflowFrom.End)
    {
        ArgumentNullException.ThrowIfNull(state);
        if ((uint)from > (uint)OverflowFrom.Start)
        {
            throw new ArgumentOutOfRangeException(nameof(from), from, "The end is a value of OverflowFrom.");
        }

        UiTree tree = row.TreeOrThrow();
        if (tree.Nodes.GetRef(row.Node).Layout.Style.Algorithm is not LayoutAlgorithm.Flex)
        {
            throw new ArgumentException("The box that hides its children is a flex container.", nameof(row));
        }

        tree.SetOverflowRow(row.Node, state, from);
        return row;
    }

    /// <summary>
    /// Marks the node as the button of its <see cref="OverflowItems"/> box that shows the hidden items: the "More" button of a command
    /// bar, the "…" of a breadcrumb bar. The box shows it only while it hides an item.
    /// </summary>
    /// <param name="button">The button.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    [UiThreadOnly]
    public static Element OverflowButton(this Element button)
    {
        button.TreeOrThrow().SetOverflowButton(button.Node);
        return button;
    }

    /// <summary>
    /// Keeps the item shown by its <see cref="OverflowItems"/> box while <paramref name="keep"/> is <see langword="true"/>: the selected
    /// item of a navigation view's top form, the last item of a breadcrumb bar. An effect writes the value to the node, and the
    /// layout reads the node, not the signal.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="keep">Whether the box keeps the item.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope to own the effect.</exception>
    public static Element OverflowKeep(this Element item, IReadOnlySignal<bool> keep) => Bind(item, OverflowKeepProperty, keep);
}
