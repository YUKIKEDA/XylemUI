using System.Numerics;

namespace XylemUI;

/// <summary>
/// What a scroll bar reads and writes of the content it scrolls (design §13.1, "The scroll group"): the position, the largest
/// position, and the viewport, the notice of a move, and a way to move the position. <see cref="ScrollState"/> implements it; a part
/// that draws its own content in a draw function, whose range no layout writes, implements it itself (zed's <c>ScrollableHandle</c>).
/// </summary>
public interface IScrollable
{
    /// <summary>
    /// Gets the scroll position, in logical pixels: how far the content is moved up and to the left, from 0 to
    /// <see cref="MaxOffset"/>.
    /// </summary>
    IReadOnlySignal<Vector2> Offset { get; }

    /// <summary>
    /// Gets the largest scroll position on each axis, at least 0.
    /// </summary>
    IReadOnlySignal<Vector2> MaxOffset { get; }

    /// <summary>
    /// Gets the size of the part that shows the content, in logical pixels.
    /// </summary>
    IReadOnlySignal<Size> Viewport { get; }

    /// <summary>
    /// Occurs after an input or the app moved the position, with what moved it; not when the position did not change.
    /// </summary>
    event Action<ScrollSource>? Scrolled;

    /// <summary>
    /// Moves the position, kept between 0 and <see cref="MaxOffset"/>, and raises <see cref="Scrolled"/> with
    /// <paramref name="source"/> when it changed.
    /// </summary>
    /// <param name="offset">The position, in logical pixels.</param>
    /// <param name="source">What moved it: a scroll bar writes <see cref="ScrollSource.ScrollBar"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a number.</exception>
    [UiThreadOnly]
    void ScrollTo(Vector2 offset, ScrollSource source);
}
