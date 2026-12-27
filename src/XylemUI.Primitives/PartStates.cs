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

    /// <summary>
    /// The node is selected, as a candidate list's selected row is.
    /// </summary>
    Selected = 1 << 3,
}

public static partial class Primitive
{
    /// <summary>
    /// Reads a node's hovered, pressed, disabled, and selected states. A draw function that calls it is drawn again when a state changes only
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

        if ((pseudo & PseudoState.Selected) != 0)
        {
            states |= PartStates.Selected;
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
        element.Tree is { } tree && tree.Nodes.IsAlive(element.Node) && tree.WindowOfPart(element.Node).Focus.Focused == element.Node;

    /// <summary>
    /// Reads whether the node that holds the focus of a node's tree shows its ring: it holds the focus, and the last input was the
    /// keyboard. A candidate list's row reads it for its field, which keeps the focus while the list shows (design §13.1, "文字の入力の
    /// 組", "テーマ").
    /// </summary>
    /// <param name="element">A node of the tree; one no longer alive reads no focus.</param>
    /// <returns>Whether the focused node shows its ring.</returns>
    internal static bool FocusShowsRing(Element element) =>
        element.Tree is { } tree
        && tree.Nodes.IsAlive(element.Node)
        && !tree.WindowOfPart(element.Node).Focus.Focused.IsNone
        && tree.Nodes.IsAlive(tree.WindowOfPart(element.Node).Focus.Focused)
        && (tree.Nodes.GetRef(tree.WindowOfPart(element.Node).Focus.Focused).Pseudo & PseudoState.FocusVisible) != 0;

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

        for (NodeHandle at = tree.WindowOfPart(element.Node).Focus.Focused; !at.IsNone && tree.Nodes.IsAlive(at); at = tree.Nodes.GetRef(at).Parent)
        {
            if (at == element.Node)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Reads the width of a node's last layout: a theme's popup that is as wide as the field it opens from (a date picker's) reads it
    /// when the popup is made.
    /// </summary>
    /// <param name="element">The node; one of no tree or no longer alive is 0 wide.</param>
    /// <returns>The width, in logical pixels.</returns>
    internal static float WidthOf(Element element) =>
        element.Tree is { } tree && tree.Nodes.IsAlive(element.Node) ? tree.GetRect(element.Node).Width : 0;

    /// <summary>
    /// Reads a signal without following it: a theme's event handler reads whether a select's list is open.
    /// </summary>
    /// <param name="signal">The signal.</param>
    /// <returns>Its value.</returns>
    internal static bool ValueOf(Signal<bool> signal) => signal.Peek();

    /// <summary>
    /// Reads the height of the window a node's tree fills: the most height of a theme's popup is a part of it (a select's list).
    /// </summary>
    /// <param name="element">The node; one of no tree or no longer alive reads 0.</param>
    /// <returns>The height, in logical pixels.</returns>
    internal static float WindowHeightOf(Element element) =>
        element.Tree is { } tree && tree.Nodes.IsAlive(element.Node) && !tree.WindowOfPart(element.Node).Root.IsNone
            ? tree.GetRect(tree.WindowOfPart(element.Node).Root).Height
            : 0;

    /// <summary>
    /// Reads the OS's colors of a text selection a node's tree draws with (Windows' <c>COLOR_HIGHLIGHT</c> and
    /// <c>COLOR_HIGHLIGHTTEXT</c>): a theme's look of a part that shows itself as selected text (a segmented field's focused segment)
    /// reads them.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <returns>The selection's background and its text's color; the default colors for a node of no tree.</returns>
    internal static (Color Background, Color Foreground) SelectionColorsOf(Element element) =>
        element.Tree is { } tree ? (tree.TextEditing.SelectionBackground, tree.TextEditing.SelectionForeground) : default;

    /// <summary>
    /// Sets or takes away a node's looks for the hover and the press of the nearest ancestor marked with a key (design §2.13,
    /// "親の状態に従う子の見た目"): a theme whose look of a child follows the whole part's state in one theme and not in another (the
    /// high-contrast close button of Fluent's document tab) takes it away, which the public <see cref="ElementExtensions.GroupHovered"/>
    /// and <see cref="ElementExtensions.GroupPressed"/> cannot. A node no longer alive is left as it is.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="group">The key of the ancestor whose state the looks follow.</param>
    /// <param name="hovered">The look while the ancestor is hovered; <see langword="null"/> takes it away.</param>
    /// <param name="pressed">The look while the ancestor is pressed; <see langword="null"/> takes it away.</param>
    internal static void GroupHoveredAndPressed(Element element, StateGroup group, PaintStyle? hovered, PaintStyle? pressed)
    {
        if (element.Tree is { } tree && tree.Nodes.IsAlive(element.Node))
        {
            tree.SetGroupStyle(element.Node, group, PseudoState.Hovered, hovered);
            tree.SetGroupStyle(element.Node, group, PseudoState.Pressed, pressed);
        }
    }
}
