namespace XylemUI.Testing;

/// <summary>
/// A message that <see cref="IAnnouncer.Announce"/> or <see cref="WindowHandle.Announce"/> gave a headless window (design §4.4.1,
/// "命令で読ませる口").
/// </summary>
/// <param name="Message">The message.</param>
/// <param name="Priority">How much it matters.</param>
public readonly record struct HeadlessAnnouncement(string Message, AnnouncePriority Priority);
