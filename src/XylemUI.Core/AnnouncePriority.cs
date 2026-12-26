namespace XylemUI;

/// <summary>
/// How much a message that <see cref="IAnnouncer.Announce"/> has read matters (design §4.4.1, "命令で読ませる口"), as the priorities
/// of ARIA's <c>ariaNotify</c>.
/// </summary>
public enum AnnouncePriority : byte
{
    /// <summary>
    /// The message waits for what is read now, and for the messages before it.
    /// </summary>
    Normal,

    /// <summary>
    /// The message goes before those of <see cref="Normal"/> that wait, as an error that the user must know at once.
    /// </summary>
    Important,
}
