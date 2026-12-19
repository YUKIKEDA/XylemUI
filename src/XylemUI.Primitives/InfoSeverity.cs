namespace XylemUI.Primitives;

/// <summary>
/// How serious an info bar's message is (design §13.1, "The status and notification group", "InfoBar"), as WinUI's
/// <c>InfoBarSeverity</c>: it chooses the role assistive technology reads, and the theme gives it a color and an icon.
/// </summary>
public enum InfoSeverity : byte
{
    /// <summary>
    /// A message to inform: a status, read when the person is idle. The default.
    /// </summary>
    Informational,

    /// <summary>
    /// A task that succeeded: a status, read when the person is idle.
    /// </summary>
    Success,

    /// <summary>
    /// A warning: an alert, read at once.
    /// </summary>
    Warning,

    /// <summary>
    /// An error: an alert, read at once.
    /// </summary>
    Error,
}
