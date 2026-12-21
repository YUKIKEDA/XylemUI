namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent progress ring (design §13.1, "The status and notification group", "Theme"): Fluent v9's spinner
/// <c>size</c>, with the ring's width and the stroke's (react-spinner's useSpinnerStyles.styles.ts lines 139 to 185 at 1f59fc2).
/// </summary>
public enum ProgressRingSize : byte
{
    /// <summary>16 wide, a stroke of 2.</summary>
    ExtraTiny,

    /// <summary>20 wide, a stroke of 2.</summary>
    Tiny,

    /// <summary>24 wide, a stroke of 2.</summary>
    ExtraSmall,

    /// <summary>28 wide, a stroke of 2.</summary>
    Small,

    /// <summary>32 wide, a stroke of 3: Fluent v9's default (useSpinner.tsx line 20).</summary>
    Medium,

    /// <summary>36 wide, a stroke of 3.</summary>
    Large,

    /// <summary>40 wide, a stroke of 3.</summary>
    ExtraLarge,

    /// <summary>44 wide, a stroke of 4.</summary>
    Huge,
}
