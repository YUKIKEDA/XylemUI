using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// The pseudo-states of a node that a theme's draw function reads when it draws (design §13.1, "テーマ"): the input's states are
/// Core's own, and a part whose look a draw function paints (a slider's rail, a dial's face) reads them through
/// <see cref="Primitive.StatesOf(Element)"/>.
/// </summary>
[Flags]
internal enum PartStates : byte
{
    /// <summary>
    /// None of the states.
    /// </summary>
    None = 0,

    /// <summary>
    /// The pointer is over the node.
    /// </summary>
    Hovered = 1 << 0,

    /// <summary>
    /// The node is pressed.
    /// </summary>
    Pressed = 1 << 1,

    /// <summary>
    /// The node or an ancestor is disabled.
    /// </summary>
    Disabled = 1 << 2,
}

public static partial class Primitive
{
    /// <summary>
    /// Reads a node's hovered, pressed, and disabled states. A draw function that calls it is drawn again when a state changes only
    /// if the node has a look for that state (<see cref="UiTree.SetPseudoState"/>), so the caller gives the node one.
    /// </summary>
    /// <param name="element">The node; one no longer alive has none of the states.</param>
    /// <returns>The states.</returns>
    internal static PartStates StatesOf(Element element)
    {
        if (element.Tree is not { } tree || !tree.Nodes.IsAlive(element.Node))
        {
            return PartStates.None;
        }

        NodeHandle node = element.Node;
        PseudoState pseudo = tree.Nodes.GetRef(node).Pseudo;
        PartStates states = PartStates.None;
        if ((pseudo & PseudoState.Hovered) != 0)
        {
            states |= PartStates.Hovered;
        }

        if ((pseudo & PseudoState.Pressed) != 0)
        {
            states |= PartStates.Pressed;
        }

        if ((pseudo & PseudoState.Disabled) != 0)
        {
            states |= PartStates.Disabled;
        }

        return states;
    }

    /// <summary>
    /// Sets the smallest height of a node's border box, as CSS's <c>min-height</c> does: a theme's vertical slider is at least as
    /// tall as Fluent's, and stretches with its root (design §13.1, "テーマ"). Core has the width's alone in its public API.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="height">The smallest height, finite and at or above 0.</param>
    /// <returns>The same node.</returns>
    internal static Element MinHeight(Element element, float height)
    {
        UiTree tree = element.Tree!;
        LayoutStyle style = tree.Nodes.GetRef(element.Node).Layout.Style;
        tree.SetStyle(element.Node, style with { MinHeight = Length.Px(height) });
        return element;
    }
}
