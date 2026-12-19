namespace XylemUI.Primitives;

/// <summary>
/// Where a window's toasts show (design §13.1, "The status and notification group", "Toast"): at an edge of the window, at its
/// start, its center, or its end.
/// </summary>
public enum ToastPlacement : byte
{
    /// <summary>
    /// At the bottom edge, at the end side: the bottom right in a language written from left to right. The default.
    /// </summary>
    BottomEnd,

    /// <summary>
    /// At the bottom edge, in the center.
    /// </summary>
    BottomCenter,

    /// <summary>
    /// At the bottom edge, at the start side: the bottom left in a language written from left to right.
    /// </summary>
    BottomStart,

    /// <summary>
    /// At the top edge, at the end side: the top right in a language written from left to right.
    /// </summary>
    TopEnd,

    /// <summary>
    /// At the top edge, in the center.
    /// </summary>
    TopCenter,

    /// <summary>
    /// At the top edge, at the start side: the top left in a language written from left to right.
    /// </summary>
    TopStart,
}
