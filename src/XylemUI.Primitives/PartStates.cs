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
    /// Reads whether a node holds the focus of its tree, which it keeps while its window is not active: a theme's look that follows
    /// the focus with an animation reads it when the focus leaves a node (design §13.1, "テーマ").
    /// </summary>
    /// <param name="element">The node; one no longer alive holds no focus.</param>
    /// <returns>Whether it holds the focus.</returns>
    internal static bool HoldsFocus(Element element) =>
        element.Tree is { } tree && tree.Nodes.IsAlive(element.Node) && tree.Focus.Focused == element.Node;

    /// <summary>
    /// Reads whether a node or a node below it holds the focus of its tree, as <see cref="HoldsFocus(Element)"/> does for the node
    /// alone: a theme's look around a part whose focus moves between its nodes (a segmented field's segments) reads it.
    /// </summary>
    /// <param name="element">The node; one no longer alive holds no focus.</param>
    /// <returns>Whether it or a node below it holds the focus.</returns>
    internal static bool HoldsFocusWithin(Element element)
    {
        if (element.Tree is not { } tree || !tree.Nodes.IsAlive(element.Node))
        {
            return false;
        }

        for (NodeHandle at = tree.Focus.Focused; !at.IsNone && tree.Nodes.IsAlive(at); at = tree.Nodes.GetRef(at).Parent)
        {
            if (at == element.Node)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Reads the OS's colors of a text selection a node's tree draws with (Windows' <c>COLOR_HIGHLIGHT</c> and
    /// <c>COLOR_HIGHLIGHTTEXT</c>): a theme's look of a part that shows itself as selected text (a segmented field's focused segment)
    /// reads them.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <returns>The selection's background and its text's color; the default colors for a node of no tree.</returns>
    internal static (Color Background, Color Foreground) SelectionColorsOf(Element element) =>
        element.Tree is { } tree ? (tree.TextEditing.SelectionBackground, tree.TextEditing.SelectionForeground) : default;
}
