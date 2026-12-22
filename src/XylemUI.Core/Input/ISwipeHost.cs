namespace XylemUI;

/// <summary>
/// A node that a touch's or a pen's horizontal drag moves, as a scroll container's drag moves its position (design §13.1, "The
/// navigation group", "The content's touch swipe"; §7, "Touch and pen", row I1b): a stack that swipes between its pages. A press's
/// move, bubbling, reaches the node past 18 logical pixels across, while no container has taken the drag; the node takes it when
/// it can move that way, and the press's node gets a cancel and no click.
/// </summary>
internal interface ISwipeHost
{
    /// <summary>
    /// Returns whether the node takes a drag that started this way: whether a page lies on that side.
    /// </summary>
    /// <param name="forward">Whether the finger moved left, toward the next page.</param>
    /// <returns>Whether it takes the drag.</returns>
    bool CanSwipe(bool forward);

    /// <summary>
    /// The node took the drag: the drag starts from here, with no move yet (Flutter's <c>DragStartBehavior.start</c>).
    /// </summary>
    /// <param name="forward">Whether the finger moved left.</param>
    void SwipeStarted(bool forward);

    /// <summary>
    /// The finger that drives the drag moved.
    /// </summary>
    /// <param name="dx">The move across, in logical pixels, positive to the right.</param>
    void SwipeMoved(float dx);

    /// <summary>
    /// The drag ended: the last finger was released, or the drag was cancelled. The host says where its pages are and where they
    /// go, and the window's frames then move them there by Flutter's default spring from the release's velocity (design §3.4.1,
    /// "スナップ"), through <see cref="SwipeMoved"/>, and end with <see cref="SwipeSettled"/>. A press on the host meanwhile catches
    /// the pages where they are, and its finger drives them again.
    /// </summary>
    /// <param name="velocityX">The release's velocity across, in logical pixels a second, positive to the right; 0 for a cancel.</param>
    /// <param name="flings">Whether the release passes the conditions of a fling (design §7, "Touch and pen"): its velocity past 50
    /// and its offset past 18 logical pixels.</param>
    /// <param name="cancelled">Whether the drag was cancelled (the capture was lost), not released.</param>
    /// <param name="offset">Where the pages are across, in logical pixels.</param>
    /// <param name="target">Where they go.</param>
    /// <returns>Whether they move; <see langword="false"/> when the host gave the drag up.</returns>
    bool SwipeReleased(double velocityX, bool flings, bool cancelled, out float offset, out float target);

    /// <summary>
    /// The pages came to rest where <see cref="SwipeReleased"/> sent them, or the host was removed meanwhile.
    /// </summary>
    void SwipeSettled();
}
