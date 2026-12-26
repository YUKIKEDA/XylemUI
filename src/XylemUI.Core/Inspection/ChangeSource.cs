namespace XylemUI;

/// <summary>
/// What of XylemUI made a change that no code of the app made.
/// </summary>
internal enum ChangeSource : byte
{
    /// <summary>
    /// Neither of the others: the entry of the OS, or the frame, that ran it.
    /// </summary>
    None,

    /// <summary>
    /// An animation or a transition moved on.
    /// </summary>
    Animation,

    /// <summary>
    /// A scroll position changed.
    /// </summary>
    Scroll,

    /// <summary>
    /// The OS's fonts changed (<see cref="FontChanges"/>).
    /// </summary>
    Fonts,

    /// <summary>
    /// The GPU device was lost and made again.
    /// </summary>
    Device,
}
