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
    /// hidden, unless it is kept with <see cref="OverflowKeep"/>. Otherwise the button and the items kept with
    /// <see cref="OverflowKeep"/> take their room first, and the other items are placed while they fit, the items of the highest
    /// <see cref="OverflowPriority"/> first and, among items of the same priority, from the end opposite <paramref name="from"/>; from
    /// the first that does not fit, the rest are hidden. With no priorities set, the hidden items follow each other from
    /// <paramref name="from"/>, the kept ones left out. An item's room is its hypothetical main size with its margins (CSS Flexbox
    /// §9.2), with the container's gap between items. A hidden child is treated as one whose layout style is hidden: it takes no
    /// room, is neither drawn nor hit, takes no focus, and is left out of the accessibility tree. A focused node inside an item that
    /// becomes hidden gives the focus to the button, and a focused button that becomes hidden gives it to the item shown nearest it:
    /// the last in the children's order from the end, the first from the start. The ends follow the children's order, not the
    /// screen: in a reversed row, <see cref="OverflowFrom.End"/> hides the last children, drawn at the row's left. A state attached
    /// to another box is moved to this one. The marks of <see cref="OverflowButton"/>, <see cref="OverflowKeep"/>, and
    /// <see cref="OverflowPriority"/> stay with a node moved to another box. A later style of the box that is not a flex container
    /// in one line throws <see cref="ArgumentException"/> too.
    /// </summary>
    /// <param name="row">The flex container.</param>
    /// <param name="state">The state the number of hidden items is written to.</param>
    /// <param name="from">The end the items are hidden from.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException"><paramref name="row"/> is not a flex container, or it wraps its children.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="from"/> is not a value of <see cref="OverflowFrom"/>.</exception>
    public static Element OverflowItems(this Element row, OverflowState state, OverflowFrom from = OverflowFrom.End)
    {
        ArgumentNullException.ThrowIfNull(state);
        if ((uint)from > (uint)OverflowFrom.Start)
        {
            throw new ArgumentOutOfRangeException(nameof(from), from, "The end is a value of OverflowFrom.");
        }

        UiTree tree = row.TreeOrThrow();
        UiTree.CheckOverflowRowStyle(in tree.Nodes.GetRef(row.Node).Layout.Style, nameof(row));
        tree.SetOverflowRow(row.Node, state, from);
        return row;
    }

    /// <summary>
    /// Marks the node as the button of its <see cref="OverflowItems"/> box that shows the hidden items: the "More" button of a command
    /// bar, the "…" of a breadcrumb bar. The box shows it only while it hides an item.
    /// </summary>
    /// <param name="button">The button.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element OverflowButton(this Element button)
    {
        button.TreeOrThrow().SetOverflowButton(button.Node);
        return button;
    }

    /// <summary>
    /// Keeps the item shown by its <see cref="OverflowItems"/> box while <paramref name="keep"/> is <see langword="true"/>: the selected
    /// item of a navigation view's top form, the last item of a breadcrumb bar. On the box's <see cref="OverflowButton"/>, it keeps
    /// the button shown also while every item fits: the "More" button of a command bar that has secondary commands. On a command
    /// bar's separator it has no effect, as a separator shows only between two items shown. An effect writes
    /// the value to the node, and the layout reads the node, not the signal.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="keep">Whether the box keeps the item.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope to own the effect.</exception>
    public static Element OverflowKeep(this Element item, IReadOnlySignal<bool> keep) => Bind(item, OverflowKeepProperty, keep);

    /// <summary>
    /// Sets the order in which the item's <see cref="OverflowItems"/> box hides it (design §13.1, "The menu and toolbar group",
    /// "CommandBar"; Fluent v9's <c>priority</c>): an item of a lower priority is hidden before one of a higher, and items of the same
    /// priority are hidden from the box's end. 0 by default. The value stays with the node; a box lays out again when it changes.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="priority">The priority.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element OverflowPriority(this Element item, int priority)
    {
        item.TreeOrThrow().SetOverflowPriority(item.Node, priority);
        return item;
    }

    /// <summary>
    /// Attaches a state that tells whether the item's <see cref="OverflowItems"/> box hid it (design §13.1, "The menu and toolbar
    /// group", "CommandBar"): it is written after each layout that hid or showed the item, and now with the item's current value. A
    /// state attached to another node is moved to this one, and the state the node had is detached.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="state">The state.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element OverflowItem(this Element item, OverflowItemState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        item.TreeOrThrow().SetOverflowItemState(item.Node, state);
        return item;
    }
}
