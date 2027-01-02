namespace XylemUI;

/// <summary>
/// What a frame's record says of it apart from its times.
/// </summary>
[Flags]
internal enum FrameMarks : byte
{
    /// <summary>
    /// The frame ended after the layout: nothing was to draw.
    /// </summary>
    None = 0,

    /// <summary>
    /// It drew and presented.
    /// </summary>
    Drawn = 1,

    /// <summary>
    /// The developer tools read its pixels back, which takes time that the app's frames do not.
    /// </summary>
    Captured = 2,

    /// <summary>
    /// The time of each node was measured in it, which makes it slower.
    /// </summary>
    Detailed = 4,

    /// <summary>
    /// The app changed nothing: the developer tools asked for it, to draw what is over the window again.
    /// </summary>
    Tools = 8,
}
