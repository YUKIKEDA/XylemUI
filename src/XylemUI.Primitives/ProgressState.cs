namespace XylemUI.Primitives;

/// <summary>
/// The state of a progress (design §13.1, "The status and notification group", "Progress"), as WinUI's ProgressBar's
/// <c>ShowPaused</c> and <c>ShowError</c>: assistive technology reads its text before the progress's name, and the theme gives it a
/// color.
/// </summary>
public enum ProgressState : byte
{
    /// <summary>
    /// The work goes on.
    /// </summary>
    Normal,

    /// <summary>
    /// The work is paused.
    /// </summary>
    Paused,

    /// <summary>
    /// The work met an error.
    /// </summary>
    Error,
}
