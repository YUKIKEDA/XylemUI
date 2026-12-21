namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent info badge (design §13.1, "Theme"): Fluent v9's Badge <c>size</c> (react-badge's
/// useBadgeStyles.styles.ts lines 18 to 86 at 1f59fc2).
/// </summary>
public enum InfoBadgeSize : byte
{
    /// <summary>A dot of 6, with no text.</summary>
    Tiny,

    /// <summary>A dot of 10, with no text.</summary>
    ExtraSmall,

    /// <summary>16 high, at least 16 wide, caption2Strong.</summary>
    Small,

    /// <summary>20 high, at least 20 wide, caption1Strong: the default.</summary>
    Medium,

    /// <summary>24 high, at least 24 wide, caption1Strong.</summary>
    Large,

    /// <summary>32 high, at least 32 wide, caption1Strong.</summary>
    ExtraLarge,
}
