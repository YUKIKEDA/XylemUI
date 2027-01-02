namespace XylemUI;

/// <content>
/// What row AX1 adds to the accessibility of a node (design §4.4.1, "The shape AX1 adds"): the handlers of the actions other than a
/// click, the relations to other nodes, and the nodes a draw function adds; and the handlers of scrolling row AX4 adds.
/// </content>
public static partial class ElementExtensions
{
    /// <summary>
    /// Adds the handler of assistive technology's Increment (design §4.4.1, "Actions other than a click"): it is called on the UI
    /// thread, not on a disabled node. On Windows, whose UIA has no Increment, a number set on a node with a range and no
    /// <see cref="OnSetRangeValue"/> that is larger than its value calls it once. It replaces the node's handler of Increment, and is
    /// removed when the current scope is disposed.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element OnIncrement(this Element element, Action handler) =>
        AddAccessibilityHandler(element, handler, static (handlers, h) => handlers.Increment = h, static handlers => handlers.Increment);

    /// <summary>
    /// Adds the handler of assistive technology's Decrement, as <see cref="OnIncrement"/> adds that of Increment: on Windows, a number
    /// set on a node with a range and no <see cref="OnSetRangeValue"/> that is smaller than its value calls it once. It replaces the
    /// node's handler of Decrement, and is removed when the current scope is disposed.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element OnDecrement(this Element element, Action handler) =>
        AddAccessibilityHandler(element, handler, static (handlers, h) => handlers.Decrement = h, static handlers => handlers.Decrement);

    /// <summary>
    /// Adds the handler of a number assistive technology sets on a node with a range (<see cref="AccessibilityInfo.Range"/>; UIA's
    /// RangeValue.SetValue): it takes the number brought into the range, never NaN, on the UI thread, and is not called on a disabled
    /// node. A node with a range and none of this handler, <see cref="OnIncrement"/>, and <see cref="OnDecrement"/> is read-only to
    /// assistive technology. It replaces the node's handler of a number, and is removed when the current scope is disposed.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element OnSetRangeValue(this Element element, Action<double> handler) =>
        AddAccessibilityHandler(element, handler, static (handlers, h) => handlers.SetRangeValue = h, static handlers => handlers.SetRangeValue);

    /// <summary>
    /// Adds the handler of assistive technology's Expand on a node that opens and closes and anchors no popup (a tree's item, a
    /// disclosure; <see cref="SemanticsStates.Expandable"/>): it is called on the UI thread, not on a disabled node. A popup's anchor
    /// opens its popup instead. It replaces the node's handler of Expand, and is removed when the current scope is disposed.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element OnExpand(this Element element, Action handler) =>
        AddAccessibilityHandler(element, handler, static (handlers, h) => handlers.Expand = h, static handlers => handlers.Expand);

    /// <summary>
    /// Adds the handler of assistive technology's Collapse, as <see cref="OnExpand"/> adds that of Expand. It replaces the node's handler
    /// of Collapse, and is removed when the current scope is disposed.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="handler">The handler.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element OnCollapse(this Element element, Action handler) =>
        AddAccessibilityHandler(element, handler, static (handlers, h) => handlers.Collapse = h, static handlers => handlers.Collapse);

    /// <summary>
    /// Adds the handler of assistive technology's ScrollUp (design §4.4.1, "The shape of AX4"): a request to move what the node shows
    /// up, its position back toward the start, by an item or a page. A node with it always offers ScrollUp, and a scroll container
    /// with it calls it in place of moving. It is called on the UI thread, not on a disabled node; it replaces the node's handler of
    /// ScrollUp, and is removed when the current scope is disposed.
    /// </summary>
    /// <param name="element">The node, such as a map or a canvas that moves what it draws.</param>
    /// <param name="handler">The handler, which takes how far to move.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element OnScrollUp(this Element element, Action<SemanticsScrollUnit> handler) =>
        AddAccessibilityHandler(element, handler, static (handlers, h) => handlers.ScrollUp = h, static handlers => handlers.ScrollUp);

    /// <summary>
    /// Adds the handler of assistive technology's ScrollDown, a request to move the position on toward the end, as
    /// <see cref="OnScrollUp"/> adds that of ScrollUp.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="handler">The handler, which takes how far to move.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element OnScrollDown(this Element element, Action<SemanticsScrollUnit> handler) =>
        AddAccessibilityHandler(element, handler, static (handlers, h) => handlers.ScrollDown = h, static handlers => handlers.ScrollDown);

    /// <summary>
    /// Adds the handler of assistive technology's ScrollLeft, a request to move the horizontal position back toward the start, as
    /// <see cref="OnScrollUp"/> adds that of ScrollUp.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="handler">The handler, which takes how far to move.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element OnScrollLeft(this Element element, Action<SemanticsScrollUnit> handler) =>
        AddAccessibilityHandler(element, handler, static (handlers, h) => handlers.ScrollLeft = h, static handlers => handlers.ScrollLeft);

    /// <summary>
    /// Adds the handler of assistive technology's ScrollRight, a request to move the horizontal position on toward the end, as
    /// <see cref="OnScrollUp"/> adds that of ScrollUp.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="handler">The handler, which takes how far to move.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element OnScrollRight(this Element element, Action<SemanticsScrollUnit> handler) =>
        AddAccessibilityHandler(element, handler, static (handlers, h) => handlers.ScrollRight = h, static handlers => handlers.ScrollRight);

    /// <summary>
    /// Adds the handler of assistive technology's SetScrollOffset (design §4.4.1, "The shape of AX4"): a request to jump to a scroll
    /// position, in logical pixels, never NaN. A node with it always offers SetScrollOffset, and a scroll container with it calls it in
    /// place of jumping. It is called on the UI thread, not on a disabled node; it replaces the node's handler of SetScrollOffset, and
    /// is removed when the current scope is disposed.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="handler">The handler, which takes the position.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element OnSetScrollOffset(this Element element, Action<System.Numerics.Vector2> handler) =>
        AddAccessibilityHandler(element, handler, static (handlers, h) => handlers.SetScrollOffset = h, static handlers => handlers.SetScrollOffset);

    /// <summary>
    /// Adds a node whose text names this one (design §4.4.1, "Relations"; ARIA's <c>aria-labelledby</c>), after those added before:
    /// the name is the app's <see cref="AccessibilityInfo.Name"/>, else the text of these nodes joined by spaces, else the part's
    /// name, else the text of the content. A node that is gone, hidden, or excluded names nothing, and names again when it comes back.
    /// Both nodes are made before the call.
    /// </summary>
    /// <param name="element">The node that is named, such as a field.</param>
    /// <param name="label">The node whose text names it.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException"><paramref name="label"/> is the node itself, not a node of its tree, or a node removed.</exception>
    public static Element LabelledBy(this Element element, Element label) => Relate(element, AccessibilityRelation.LabelledBy, label, nameof(label));

    /// <summary>
    /// Adds a node whose text describes this one (ARIA's <c>aria-describedby</c>), after those added before. On Windows its text joins
    /// the node's description (design §4.4.1, "Folding on Windows").
    /// </summary>
    /// <param name="element">The node that is described.</param>
    /// <param name="description">The node whose text describes it.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException"><paramref name="description"/> is the node itself, not a node of its tree, or a node removed.</exception>
    public static Element DescribedBy(this Element element, Element description) =>
        Relate(element, AccessibilityRelation.DescribedBy, description, nameof(description));

    /// <summary>
    /// Sets the node whose text says why this one is not valid (ARIA's <c>aria-errormessage</c>), in place of the one set before. The
    /// relation is kept while the node is valid, but assistive technology gets it only while the node is
    /// <see cref="SemanticsStates.Invalid"/> (design §4.4.1, "error-message を渡す時"; WAI-ARIA 1.2 §6.7). On Windows its text starts
    /// the node's description while the node is <see cref="SemanticsStates.Invalid"/>.
    /// </summary>
    /// <param name="element">The node that is not valid, such as a field.</param>
    /// <param name="message">The node of the message.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException"><paramref name="message"/> is the node itself, not a node of its tree, or a node removed.</exception>
    public static Element ErrorMessage(this Element element, Element message) => Relate(element, null, message, nameof(message));

    /// <summary>
    /// Adds a node this one controls (ARIA's <c>aria-controls</c>; UIA's ControllerFor), after those added before: the panel of a tab.
    /// </summary>
    /// <param name="element">The node that controls.</param>
    /// <param name="controlled">The node it controls.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException"><paramref name="controlled"/> is the node itself, not a node of its tree, or a node removed.</exception>
    public static Element Controls(this Element element, Element controlled) =>
        Relate(element, AccessibilityRelation.Controls, controlled, nameof(controlled));

    /// <summary>
    /// Sets the signal of the node that is active inside this one while this one holds the focus (ARIA's
    /// <c>aria-activedescendant</c>): the option a field's list has chosen, also in a popup. Moving to another option writes the
    /// signal; <c>default</c>, and an element of another window, is none. It replaces what was set before.
    /// </summary>
    /// <param name="element">The node that holds the focus.</param>
    /// <param name="descendant">The signal of the active node.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element ActiveDescendant(this Element element, IReadOnlySignal<Element> descendant)
    {
        ArgumentNullException.ThrowIfNull(descendant);
        element.TreeOrThrow().SetActiveDescendant(element.Node, descendant, null);
        return element;
    }

    /// <summary>
    /// Sets the signal of the key of the node that is active among the nodes this one's draw function adds
    /// (<see cref="AccessibleChildren(Element, AccessibleChildrenFunc)"/>); <see langword="null"/>, and a key no node has now, is none.
    /// It replaces what was set before.
    /// </summary>
    /// <param name="element">The node that holds the focus and draws the nodes.</param>
    /// <param name="childKey">The signal of the key.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element ActiveDescendant(this Element element, IReadOnlySignal<int?> childKey)
    {
        ArgumentNullException.ThrowIfNull(childKey);
        element.TreeOrThrow().SetActiveDescendant(element.Node, null, childKey);
        return element;
    }

    /// <summary>
    /// Sets the signal of the node that owns this one in the accessibility tree (ARIA's <c>aria-owns</c>, written on the node owned):
    /// this node's node, or, for a node with no role, the nodes of its subtree, go under the owner's node, after the owner's own
    /// children, in place of under the nearest node above this one (design §13.1, "列をまたぐ a11y の入れ子", question 46). A column
    /// view nests each column's items under the item chosen in the column before. The owner holds the count of the items of a
    /// virtualized list it owns when it gives none of its own. <c>default</c>, an element of another window, a node gone, a node inside
    /// this one, and an owner that is not in the accessibility tree or whose role holds no children own nothing, and the nodes stay
    /// under the node above. A row of a virtualized list that nests its rows (<see cref="VirtualOptions.AccessibleParent"/>) goes with
    /// the rows of the items below its own, and one of those rows cannot own it. The nodes of one owner are in the order of the UI
    /// tree. It replaces what was set before.
    /// </summary>
    /// <param name="element">The node that is owned, such as a column's list.</param>
    /// <param name="owner">The signal of the owner.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element AccessibleOwner(this Element element, IReadOnlySignal<Element> owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        element.TreeOrThrow().SetAccessibleOwner(element.Node, owner);
        return element;
    }

    /// <summary>
    /// Sets the function that adds the nodes of the accessibility tree a node drawn by a draw function holds (design §4.4.1, "The
    /// nodes of a draw function"), after its children. It is called only while assistive technology reads the window. A node with no
    /// role is a <see cref="SemanticsRole.Group"/>; a role whose node holds no children (one whose content is its value, such as
    /// <see cref="SemanticsRole.Image"/>) takes no nodes, which a Debug build reports.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="build">The function.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    public static Element AccessibleChildren(this Element element, AccessibleChildrenFunc build)
    {
        ArgumentNullException.ThrowIfNull(build);
        element.TreeOrThrow().SetAccessibleChildren(element.Node, build);
        return element;
    }

    // Puts a handler in its place in the node's handlers, and takes it out with the scope, when it is still the one there.
    private static Element AddAccessibilityHandler<T>(
        Element element,
        T handler,
        Action<AccessibilityHandlers, T?> set,
        Func<AccessibilityHandlers, T?> get
    )
        where T : class
    {
        ArgumentNullException.ThrowIfNull(handler);
        UiTree tree = element.TreeOrThrow();
        NodeHandle node = element.Node;
        RequireScope();
        set(tree.AccessibilityHandlersFor(node), handler);
        tree.AccessibilityHandlersChanged(node);
        Scope.OnCleanup(() =>
        {
            if (tree.Nodes.IsAlive(node) && tree.AccessibilityHandlersOf(node) is { } handlers && ReferenceEquals(get(handlers), handler))
            {
                set(handlers, null);
                tree.AccessibilityHandlersChanged(node);
            }
        });
        return element;
    }

    // Adds a relation to a node of the same tree that is not the node itself; a null kind is the error message.
    private static Element Relate(Element element, AccessibilityRelation? kind, Element target, string name)
    {
        UiTree tree = element.TreeOrThrow();
        if (!target.IsIn(element.Window) || target.Node == element.Node || !tree.Nodes.IsAlive(target.Node))
        {
            throw new ArgumentException("A relation names another node of the same window.", name);
        }

        tree.AddAccessibilityRelation(element.Node, kind, target.Node);
        return element;
    }
}
