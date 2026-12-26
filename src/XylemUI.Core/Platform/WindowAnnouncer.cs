namespace XylemUI;

/// <summary>
/// The <see cref="IAnnouncer"/> of a window (design §4.4.1, "命令で読ませる口"): it gives each message to the window's host, and does
/// nothing once the window closed. The window core provides it under <see cref="Announcer.Current"/>.
/// </summary>
/// <param name="core">The window's core.</param>
internal sealed class WindowAnnouncer(WindowCore core) : IAnnouncer
{
    /// <inheritdoc/>
    [UiThreadOnly]
    public void Announce(string message, AnnouncePriority priority = AnnouncePriority.Normal)
    {
        ArgumentNullException.ThrowIfNull(message);
        UiThread.VerifyAccess();
        if (priority > AnnouncePriority.Important)
        {
            throw new ArgumentOutOfRangeException(nameof(priority), priority, "The priority is none of the values of AnnouncePriority.");
        }

        // The handle is null while the window opens, and for a window of no app.
        if (message.Length > 0 && !core.IsClosed && core.Handle is not { IsOpen: false })
        {
            core.Window.Announce(message, priority);
        }
    }
}
