namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent number box (design §13.1, "文字の入力の組", "テーマ"): Fluent v9's SpinButton <c>size</c>, which has no large
/// size. <see cref="Density.Compact"/> makes the medium box 24 high with the small size's buttons, and keeps its text.
/// </summary>
public enum NumberBoxSize
{
    /// <summary>
    /// The small box: 24 high, with the text of <see cref="FluentTypography.Caption1"/> and buttons 12 high.
    /// </summary>
    Small,

    /// <summary>
    /// The medium box, the default: 32 high, with the text of <see cref="FluentTypography.Body1"/> and buttons 16 high.
    /// </summary>
    Medium,
}
