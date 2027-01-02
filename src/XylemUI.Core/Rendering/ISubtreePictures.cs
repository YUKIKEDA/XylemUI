namespace XylemUI;

/// <summary>
/// Draws pictures of subtrees into images of the window, in its frames (design §13.1, "タブの一覧"): the tab overview, which shows a
/// picture of each tab. <see cref="WindowFrames"/> calls the ones in <see cref="UiWindow.Pictures"/> once in each frame, after the
/// layout and the scroll positions of the frame and before the window's display list is built.
/// </summary>
internal interface ISubtreePictures
{
    /// <summary>
    /// Draws the pictures that are due, whose subtrees may be hidden: it may show one, lay it out
    /// (<see cref="WindowFrames.LayOutForPicture"/>), draw it (<see cref="WindowFrames.Capture"/>), and hide it again. The frame then
    /// lays out what it changed. It asks for the next frame itself while pictures are left.
    /// </summary>
    /// <param name="frames">The window's frames.</param>
    void DrawDue(WindowFrames frames);

    /// <summary>
    /// Draws the picture of the subtree that is live, in a frame that draws, after the frame's last layout.
    /// </summary>
    /// <param name="frames">The window's frames.</param>
    void DrawLive(WindowFrames frames);

    /// <summary>
    /// Lets every picture go, as the GPU device that held them was lost and made again (design §5.0.2, "木の絵"): each is drawn again
    /// as when the pictures were first made, and until then shows as one not drawn yet.
    /// </summary>
    void PicturesLost();
}
