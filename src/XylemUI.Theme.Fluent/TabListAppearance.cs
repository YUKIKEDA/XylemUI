namespace XylemUI.Theme.Fluent;

/// <summary>
/// The look of a Fluent underline tab strip (design §13.1, "テーマ", row B3's Q1): Fluent v9's <c>appearance</c> of the
/// <c>TabList</c> (react-tabs' TabList.types.ts lines 41 to 51).
/// </summary>
public enum TabListAppearance : byte
{
    /// <summary>
    /// The default: tabs with no background but on hover and press, the selected one marked by an indicator along its edge.
    /// </summary>
    Transparent,

    /// <summary>
    /// As <see cref="Transparent"/>, on Fluent's subtle background.
    /// </summary>
    Subtle,

    /// <summary>
    /// Round tabs with a thin border and no indicator; the selected one on the brand's light background.
    /// </summary>
    SubtleCircular,

    /// <summary>
    /// Round tabs filled with a neutral background and no indicator; the selected one filled with the brand's color.
    /// </summary>
    FilledCircular,
}
