using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

public static partial class Primitive
{
    /// <summary>
    /// Reads the box the last layout gave a node, in its parent's coordinates (design §13.1, "テーマ"): a theme reads the tabs of a
    /// strip, which share their parent, to slide the selected tab's indicator from the tab selected before (row B3's Q2).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="box">The node's border box; the empty box when the node is not alive.</param>
    /// <returns>Whether the node is alive and was laid out with a size above 0 both ways.</returns>
    internal static bool TryLaidOutBox(Element element, out Rect box)
    {
        if (element.Tree is not { } tree || !tree.Nodes.IsAlive(element.Node))
        {
            box = default;
            return false;
        }

        box = tree.Nodes.GetRef(element.Node).Layout.Rect;
        return box.Width > 0 && box.Height > 0;
    }

    /// <summary>
    /// Reads the box the last layout gave a node, in its window's coordinates, without the transforms and the scrolling of what holds
    /// it (design §13.1, "The navigation group", "Theme"): a theme reads the items of a navigation view's band, which do not share a
    /// parent, to slide the bar from the item selected before.
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="box">The node's border box; the empty box when the node is not alive.</param>
    /// <returns>Whether the node and all that holds it are shown, and it was laid out with a size above 0 both ways.</returns>
    internal static bool TryBoxInWindow(Element element, out Rect box)
    {
        if (!TryLaidOutBox(element, out box) || element.Tree is not { } tree || !IsShown(tree, element.Node))
        {
            box = default;
            return false;
        }

        (float x, float y) = (box.X, box.Y);
        for (NodeHandle at = tree.Nodes.GetRef(element.Node).Parent; !at.IsNone; at = tree.Nodes.GetRef(at).Parent)
        {
            Rect holder = tree.Nodes.GetRef(at).Layout.Rect;
            (x, y) = (x + holder.X, y + holder.Y);
        }

        box = new Rect(x, y, box.Width, box.Height);
        return true;
    }

    /// <summary>
    /// Reads a signal without making the running effect or computed value depend on it: a theme's look reads what it was made with, or
    /// an animation another effect follows.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="signal">The signal.</param>
    /// <returns>Its value now.</returns>
    internal static T Read<T>(IReadOnlySignal<T> signal)
    {
        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        try
        {
            return signal.Get();
        }
        finally
        {
            ReactiveRuntime.Current = running;
        }
    }
}
