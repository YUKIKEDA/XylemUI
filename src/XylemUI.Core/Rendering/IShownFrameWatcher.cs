namespace XylemUI;

/// <summary>
/// A part that waits, out of the animation clock, for a shown frame of its window: a motion whose nodes are all hidden stops, and
/// looks again after each shown frame whether one is seen (design §5.0.4, "When it stops").
/// </summary>
internal interface IShownFrameWatcher
{
    /// <summary>
    /// Tells the part that a frame of the window was shown; it may leave <see cref="UiWindow.ShownFrameWatchers"/> in the call.
    /// </summary>
    void FrameShown();
}
