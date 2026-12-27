namespace XylemUI;

/// <summary>
/// What the developer tools draw over an app's window (design §12.6, "アプリの窓に重ねる物"): the frames call it after their lists are built,
/// in each frame that draws and in one asked for with <see cref="WindowFrames.RedrawOverlay"/>. It has a display list of its own, and
/// changes neither the app's lists nor its tree.
/// </summary>
internal interface IWindowOverlay
{
    /// <summary>
    /// Draws.
    /// </summary>
    /// <param name="frames">The window's frames.</param>
    /// <param name="list">The list, which is empty.</param>
    /// <returns>A node of the window: the list is drawn over the window's list, or over the list of the popup the node is in.</returns>
    NodeHandle Draw(WindowFrames frames, DisplayList list);
}
