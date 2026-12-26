namespace XylemUI;

/// <summary>
/// Makes assistive technology read a message at once that the screen does not show, as "Saved" or "Copied" (design §4.4.1,
/// "命令で読ませる口", row AX5). Words that the screen shows are read by a live region instead
/// (<see cref="AccessibilityInfo.Live"/>). A window provides one at its root under <see cref="Announcer.Current"/>.
/// </summary>
public interface IAnnouncer
{
    /// <summary>
    /// Has assistive technology read a message for the window. It does nothing after the window closed, and when nothing listens.
    /// </summary>
    /// <remarks>
    /// The window need not be in front: assistive technology decides what it reads. Messages of one priority are all read, in order.
    /// </remarks>
    /// <param name="message">The message, in the language of the window's locale; an empty one is not read.</param>
    /// <param name="priority">How much the message matters.</param>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="priority"/> is none of the values of
    /// <see cref="AnnouncePriority"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    void Announce(string message, AnnouncePriority priority = AnnouncePriority.Normal);
}

/// <summary>
/// The key under which a window provides its <see cref="IAnnouncer"/> (design §2.13, §4.4.1 "命令で読ませる口").
/// </summary>
public static class Announcer
{
    /// <summary>
    /// Gets the key of the window's announcer: a window provides its own at its root, and a test may provide a fake one for a part of
    /// the tree. The key has no default, so a lookup outside a window throws <see cref="InvalidOperationException"/>; code there
    /// calls <see cref="WindowHandle.Announce"/>.
    /// </summary>
    /// <remarks>
    /// Read it before an <c>await</c>: a lookup needs the current scope, which a continuation does not have (design §2.13). The
    /// announcer that was read can be called after it.
    /// </remarks>
    public static Context<IAnnouncer> Current { get; } = new();
}
