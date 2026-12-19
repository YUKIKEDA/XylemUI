namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent persona (design §13.1, "Persona と在席の印"): the <c>size</c> of Fluent v9's persona, which sets the size of
/// its avatar or presence badge, the room after it, and its text.
/// </summary>
public enum PersonaSize
{
    /// <summary>
    /// An avatar of 20 or a <see cref="PresenceBadgeSize.Tiny"/> badge, 6 from the text.
    /// </summary>
    ExtraSmall,

    /// <summary>
    /// An avatar of 28 or an <see cref="PresenceBadgeSize.ExtraSmall"/> badge, 8 from the text (a badge 6).
    /// </summary>
    Small,

    /// <summary>
    /// An avatar of 32 or a <see cref="PresenceBadgeSize.Small"/> badge, 8 from the text: the default of
    /// <see cref="PersonaOptions.Size"/>.
    /// </summary>
    Medium,

    /// <summary>
    /// An avatar of 36 or a <see cref="PresenceBadgeSize.Medium"/> badge, 10 from the text.
    /// </summary>
    Large,

    /// <summary>
    /// An avatar of 40 or a <see cref="PresenceBadgeSize.Large"/> badge, 10 from the text, and the first line in
    /// <see cref="FluentTypography.Subtitle2"/>.
    /// </summary>
    ExtraLarge,

    /// <summary>
    /// An avatar of 56 or a <see cref="PresenceBadgeSize.Large"/> badge, 12 from the text, the first line in
    /// <see cref="FluentTypography.Subtitle2"/>, and with an avatar the other lines in <see cref="FluentTypography.Body1"/>.
    /// </summary>
    Huge,
}
