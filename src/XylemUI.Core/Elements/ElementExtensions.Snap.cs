namespace XylemUI;

/// <content>
/// The snap of a scroll container to the borders of its pages (design §3.4.1, "スナップ").
/// </content>
public static partial class ElementExtensions
{
    /// <summary>
    /// Makes a scroll container stop on the borders of its pages (design §3.4.1, "スナップ"): on each axis it scrolls along, its
    /// position stops on the multiples of <paramref name="interval"/> from 0 and on the end of its range. A wheel goes to the next
    /// border in its direction with no animation, and a wheel in the same direction less than 200 ms after the axis's last one is
    /// taken without moving. A release of a touch's or a touchpad's drag moves at most one page by a spring: to the next border in
    /// the velocity's direction when the release would fling, otherwise to the nearer one. A key's or assistive technology's line
    /// or page, and a scroll bar's arrow or track, go to the next border; a scroll bar's thumb goes to the nearer border when it is
    /// released. The app's <see cref="XylemUI.ScrollState.ScrollTo"/>, a move to an index, and bringing a node into view do not
    /// snap. With no interval, the interval of each axis is the viewport's size along it, and a change of the viewport keeps the
    /// page. A later call changes the interval; the snap stays when another scroll state is attached.
    /// </summary>
    /// <param name="box">The scroll container.</param>
    /// <param name="interval">The distance between the borders, in logical pixels, a finite number above 0; <see langword="null"/>
    /// for the viewport's size.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="interval"/> is not a finite number above 0.</exception>
    [UiThreadOnly]
    public static Element ScrollSnap(this Element box, float? interval = null)
    {
        if (interval is { } value && !(float.IsFinite(value) && value > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(interval), value, "The interval is a finite number above 0.");
        }

        box.TreeOrThrow().SetScrollSnap(box.Node, interval ?? 0);
        return box;
    }
}
