namespace XylemUI.Theme.Fluent;

/// <summary>
/// A person's presence, which a Fluent presence badge shows (design §13.1, "Persona と在席の印"): the <c>status</c> of Fluent v9's
/// presence badge.
/// </summary>
public enum PresenceStatus
{
    /// <summary>
    /// The default: available, a green check.
    /// </summary>
    Available,

    /// <summary>
    /// Away, a yellow clock.
    /// </summary>
    Away,

    /// <summary>
    /// Busy, a red dot.
    /// </summary>
    Busy,

    /// <summary>
    /// Do not disturb, a red bar.
    /// </summary>
    DoNotDisturb,

    /// <summary>
    /// Offline, a gray cross.
    /// </summary>
    Offline,

    /// <summary>
    /// Out of office, a berry arrow.
    /// </summary>
    OutOfOffice,

    /// <summary>
    /// Blocked, a red slashed circle.
    /// </summary>
    Blocked,

    /// <summary>
    /// Unknown, a gray ring.
    /// </summary>
    Unknown,
}
