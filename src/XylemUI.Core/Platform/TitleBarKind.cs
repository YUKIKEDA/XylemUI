namespace XylemUI;

/// <summary>
/// Who draws a window's title bar (design §6.0.2, "選び方と型"): chosen for each window when it opens, and kept while it is open.
/// </summary>
public enum TitleBarKind : byte
{
    /// <summary>
    /// The OS draws the title bar, its buttons, and its menu: the default.
    /// </summary>
    System,

    /// <summary>
    /// The OS's title bar is taken away and the app's tree draws one, with the areas it marks
    /// (<see cref="ElementExtensions.WindowControlArea"/>) answering the OS's hit test.
    /// </summary>
    Custom,
}
