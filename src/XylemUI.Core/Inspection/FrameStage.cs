namespace XylemUI;

/// <summary>
/// The stages of a frame that <see cref="FrameLog"/> times (design §12.6), in the order a frame runs them (design §2.10). What a frame
/// does between them, as moving the animations, is in its total alone.
/// </summary>
internal enum FrameStage
{
    /// <summary>
    /// The rows of the virtualized lists, and the layout.
    /// </summary>
    Layout,

    /// <summary>
    /// The values that the layout wrote to the nodes' signals, with the effects that read them.
    /// </summary>
    AfterLayout,

    /// <summary>
    /// The accessibility tree.
    /// </summary>
    Accessibility,

    /// <summary>
    /// The display lists.
    /// </summary>
    DisplayList,

    /// <summary>
    /// The glyphs of the display lists.
    /// </summary>
    Glyphs,

    /// <summary>
    /// What the developer tools draw over the window.
    /// </summary>
    Tools,

    /// <summary>
    /// The commands given to the GPU.
    /// </summary>
    Submit,

    /// <summary>
    /// The present.
    /// </summary>
    Present,
}
