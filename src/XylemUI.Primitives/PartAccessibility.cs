using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// Sets what a theme's part is to assistive technology as the part's own information, below the app's (design §4.4.1, "テーマの部品の情報"): an app
/// that names the part with <c>Accessible</c> keeps the role, the states, and the rest that the theme gives, as it does on a primitive.
/// Information set with <c>Accessible</c> in the theme would be the app's, and the app's own call would take its place (Issue #2527).
/// </summary>
internal static class PartAccessibility
{
    /// <summary>
    /// Sets the theme's information of a part over what its primitive gives the node: each value the information leaves unset is the
    /// primitive's, also after the primitive sets its own again, and the states of both join.
    /// </summary>
    /// <param name="element">The part's node.</param>
    /// <param name="info">The information.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException">The element is no node.</exception>
    public static Element PartAccessible(this Element element, AccessibilityInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        UiTree tree = element.Tree ?? throw new ArgumentException("The element is no node.", nameof(element));
        tree.SetThemeAccessibility(element.Node, info);
        return element;
    }

    /// <summary>
    /// Sets the theme's information of a part from a signal, as <see cref="PartAccessible(Element, AccessibilityInfo)"/> does, and
    /// again each time the signal changes.
    /// </summary>
    /// <param name="element">The part's node.</param>
    /// <param name="info">The information.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentException">The element is no node.</exception>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element PartAccessible(this Element element, IReadOnlySignal<AccessibilityInfo> info)
    {
        ArgumentNullException.ThrowIfNull(info);
        UiTree tree = element.Tree ?? throw new ArgumentException("The element is no node.", nameof(element));
        NodeHandle node = element.Node;
        _ = Effect.Create(() =>
        {
            AccessibilityInfo value = info.Get();
            if (tree.Nodes.IsAlive(node))
            {
                tree.SetThemeAccessibility(node, value);
            }
        });
        return element;
    }
}
