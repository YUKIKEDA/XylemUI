namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent presence badge (design §13.1, "Persona と在席の印"): the <c>size</c> of Fluent v9's presence badge.
/// </summary>
public enum PresenceBadgeSize
{
    /// <summary>
    /// 6 across.
    /// </summary>
    Tiny,

    /// <summary>
    /// 10 across.
    /// </summary>
    ExtraSmall,

    /// <summary>
    /// 12 across.
    /// </summary>
    Small,

    /// <summary>
    /// 16 across, the default of <see cref="PresenceBadgeOptions.Size"/>.
    /// </summary>
    Medium,

    /// <summary>
    /// 20 across.
    /// </summary>
    Large,

    /// <summary>
    /// 28 across.
    /// </summary>
    ExtraLarge,
}
