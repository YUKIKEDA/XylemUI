namespace XylemUI.Theme.Fluent;

/// <summary>
/// The color of a Fluent info badge (design §13.1, "Theme"): Fluent v9's CounterBadge <c>color</c> (react-badge's
/// CounterBadge.types.ts line 17 at 1f59fc2), filled as Badge fills it (useBadgeStyles.styles.ts lines 111 to 126).
/// </summary>
public enum InfoBadgeColor : byte
{
    /// <summary>colorBrandBackground under colorNeutralForegroundOnBrand: the default.</summary>
    Brand,

    /// <summary>colorPaletteRedBackground3 under colorNeutralForegroundOnBrand.</summary>
    Danger,

    /// <summary>colorNeutralForeground1 under colorNeutralBackground1.</summary>
    Important,

    /// <summary>colorNeutralBackground5 under colorNeutralForeground3.</summary>
    Informative,
}
