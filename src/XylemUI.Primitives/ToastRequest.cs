using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A toast to show (design §13.1, "The status and notification group", "Toast"): its title, its message, its severity, its action,
/// how long it shows, and its key.
/// </summary>
/// <param name="Title">The title.</param>
public sealed record ToastRequest(string Title)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ToastRequest";
        }

        var text = RecordText.Begin("ToastRequest");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the message after the title; <see langword="null"/> for none.
    /// </summary>
    public string? Message { get; init; }

    /// <summary>
    /// Gets the severity; <see cref="InfoSeverity.Informational"/> by default.
    /// </summary>
    public InfoSeverity Severity { get; init; }

    /// <summary>
    /// Gets the action; <see langword="null"/> for none. A toast with an action does not close by itself (WCAG 2.2's 2.2.1), and does
    /// not read <see cref="Duration"/>.
    /// </summary>
    public ToastAction? Action { get; init; }

    /// <summary>
    /// Gets how long the toast shows before it closes by itself, not counting the time it is paused; <see langword="null"/>, the
    /// default, for the OS's setting, read when the toast shows (Windows' "Dismiss notifications after this amount of time", else 5
    /// seconds).
    /// </summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>
    /// Gets the toast's key; <see langword="null"/> for none. While a toast with the same key shows or waits in the window, showing
    /// this one adds nothing and gives that toast's handle.
    /// </summary>
    public string? Key { get; init; }
}
