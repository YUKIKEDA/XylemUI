namespace XylemUI;

/// <summary>
/// What takes a window's pointers in the place of the app while the developer tools pick a part (design §12.6, "画面で選ぶ").
/// </summary>
internal interface IPointerTaker
{
    /// <summary>
    /// Gets a value indicating whether every point of the window is its client area, so that the app's own title bar can be picked, and
    /// the cursor is the arrow.
    /// </summary>
    bool IsPicking { get; }

    /// <summary>
    /// One input of a pointer comes to the window, before anything in it.
    /// </summary>
    /// <param name="input">The input, in the window's physical pixels.</param>
    /// <returns>Whether it was taken: the window does not get it.</returns>
    bool Takes(in PointerInput input);
}
