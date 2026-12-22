namespace XylemUI;

/// <content>
/// How a child of a row or a column grows and shrinks along its main axis (design §2.13, "伸び縮み"; row L18).
/// </content>
public static partial class ElementExtensions
{
    /// <summary>
    /// Sets the share of its row's or column's free room the node takes along the main axis, as CSS's <c>flex-grow</c> does (design
    /// §2.13, "伸び縮み"). The default is 0: the node keeps its size. The node grows from its basis, which stays auto (its size, or
    /// its content's). While the children fit, a node that grows alone takes the rest of the row; when they do not, every child
    /// shrinks by its basis, a label beside the growing node too. Use <see cref="Flex"/>, whose basis is 0, for a node that takes
    /// the rest without shrinking the label beside it, and for children that share the room by the ratio alone:
    /// <code>
    /// Row(Text("a"), Text("bbb").FlexGrow(1));     // while they fit, "bbb" takes the rest; when they do not, "a" shrinks too
    /// Row(Text("a"), Text("bbb").Flex(1));         // "a" keeps its width, and "bbb" takes the rest
    /// Row(Text("a").Flex(1), Text("bbb").Flex(1)); // the two are as wide as each other
    /// </code>
    /// A growing node is not made smaller than its content (CSS's automatic minimum size); add <see cref="MinWidth"/>(0) or
    /// <see cref="MinHeight"/>(0) to let it. A node that is not a child of a row or a column keeps the value, which does nothing
    /// there and works when the node is put in one.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="grow">The share, finite and at or above 0.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="grow"/> is negative or not a finite number.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element FlexGrow(this Element element, float grow)
    {
        UiThread.VerifyAccess();
        float value = CheckFactor(grow, nameof(grow));
        UiTree tree = element.TreeOrThrow();
        LayoutStyle style = tree.Nodes.GetRef(element.Node).Layout.Style;
        if (style.FlexGrow != value)
        {
            tree.SetStyle(element.Node, style with { FlexGrow = value });
        }

        return element;
    }

    /// <summary>
    /// Sets how much the node shrinks, against its siblings, when its row's or column's children do not fit along the main axis, as
    /// CSS's <c>flex-shrink</c> does (design §2.13, "伸び縮み"). The default is 1; 0 keeps the node at its basis in a narrow row. A
    /// node that is not a child of a row or a column keeps the value, which does nothing there.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="shrink">The factor, finite and at or above 0.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="shrink"/> is negative or not a finite number.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element FlexShrink(this Element element, float shrink)
    {
        UiThread.VerifyAccess();
        float value = CheckFactor(shrink, nameof(shrink));
        UiTree tree = element.TreeOrThrow();
        LayoutStyle style = tree.Nodes.GetRef(element.Node).Layout.Style;
        if (style.FlexShrink != value)
        {
            tree.SetStyle(element.Node, style with { FlexShrink = value });
        }

        return element;
    }

    /// <summary>
    /// Sets the size along the main axis that the node grows and shrinks from, as CSS's <c>flex-basis</c> does (design §2.13,
    /// "伸び縮み"). <see langword="null"/>, the default, is auto: the node's width or height along the axis, or its content's. 0
    /// with <see cref="FlexGrow"/> shares the room by the ratio alone. A node that is not a child of a row or a column keeps the
    /// value, which does nothing there.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="basis">The size in logical pixels, finite and at or above 0; <see langword="null"/> for auto.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="basis"/> is negative or not a finite number.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element FlexBasis(this Element element, float? basis)
    {
        UiThread.VerifyAccess();
        Length value = basis is { } pixels ? Length.Px(Check(pixels, nameof(basis))) : Length.Auto;
        UiTree tree = element.TreeOrThrow();
        LayoutStyle style = tree.Nodes.GetRef(element.Node).Layout.Style;
        if (style.FlexBasis != value)
        {
            tree.SetStyle(element.Node, style with { FlexBasis = value });
        }

        return element;
    }

    /// <summary>
    /// Makes the node grow by <paramref name="grow"/> and shrink by 1 from a basis of 0, as CSS's <c>flex: n</c> does (design §2.13,
    /// "伸び縮み"): the room of its row or column is shared by the ratio alone, not from the children's content. A node that grows
    /// alone takes the rest of the row and leaves the children beside it at their own widths, also when its content is wider than
    /// the row; it is not made smaller than its content's smallest size (CSS's automatic minimum size). A later
    /// <see cref="FlexGrow"/>, <see cref="FlexShrink"/>, or <see cref="FlexBasis"/> changes its own field only. A node that is not a
    /// child of a row or a column keeps the values, which do nothing there.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="grow">The share, finite and at or above 0.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="grow"/> is negative or not a finite number.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element Flex(this Element element, float grow)
    {
        UiThread.VerifyAccess();
        float value = CheckFactor(grow, nameof(grow));
        UiTree tree = element.TreeOrThrow();
        LayoutStyle style = tree.Nodes.GetRef(element.Node).Layout.Style;
        Length basis = Length.Px(0);
        if (style.FlexGrow != value || style.FlexShrink != 1 || style.FlexBasis != basis)
        {
            tree.SetStyle(element.Node, style with { FlexGrow = value, FlexShrink = 1, FlexBasis = basis });
        }

        return element;
    }

    private static float CheckFactor(float factor, string name) =>
        float.IsFinite(factor) && factor >= 0
            ? factor
            : throw new ArgumentOutOfRangeException(name, factor, "A factor is a finite number at or above 0.");
}
