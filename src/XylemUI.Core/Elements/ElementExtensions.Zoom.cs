namespace XylemUI;

/// <content>
/// The zoom of a scroll container's content (design §7, "Gestures", the box's zoom).
/// </content>
public static partial class ElementExtensions
{
    /// <summary>
    /// Lets a scroll container's content zoom between two factors (design §7, "Gestures", decision 9): two touches that pinch, a
    /// touchpad's pinch, the wheel with Ctrl, and the keys of <see cref="ScrollActions.ZoomIn"/>, <see cref="ScrollActions.ZoomOut"/>,
    /// and <see cref="ScrollActions.ZoomReset"/> change the factor, which the container's <see cref="XylemUI.ScrollState"/> holds
    /// (<see cref="XylemUI.ScrollState.ZoomFactor"/>, <see cref="XylemUI.ScrollState.ZoomTo"/>). The content keeps its layout at a
    /// factor of 1 and is drawn scaled; the scroll range is the zoomed content's, and content smaller than the viewport stays in its
    /// middle. A container without a state gets one. A later call changes the factors and keeps the factor between them.
    /// </summary>
    /// <param name="box">The scroll container.</param>
    /// <param name="minimum">The smallest factor, a finite number above 0.</param>
    /// <param name="maximum">The largest factor, a finite number at least <paramref name="minimum"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="minimum"/> is not a finite number above 0, or
    /// <paramref name="maximum"/> is not a finite number at least <paramref name="minimum"/>.</exception>
    /// <exception cref="NotSupportedException">The box is a virtualized list's, which makes its rows for the viewport at a factor
    /// of 1.</exception>
    [UiThreadOnly]
    public static Element Zoom(this Element box, float minimum, float maximum)
    {
        if (!(float.IsFinite(minimum) && minimum > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(minimum), minimum, "The smallest factor is a finite number above 0.");
        }

        if (!(float.IsFinite(maximum) && maximum >= minimum))
        {
            throw new ArgumentOutOfRangeException(nameof(maximum), maximum, "The largest factor is a finite number at least the smallest.");
        }

        UiTree tree = box.TreeOrThrow();
        if (tree.VirtualHostOf(box.Node) is not null)
        {
            throw new NotSupportedException("A virtualized list does not zoom: it makes its rows for the viewport at a factor of 1.");
        }

        tree.SetZoom(box.Node, minimum, maximum);
        return box;
    }
}
