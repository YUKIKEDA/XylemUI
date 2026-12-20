namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent text field or password field (design §13.1, "文字の入力の組", "テーマ"): Fluent v9's Input <c>size</c>, which
/// sets the height, the text, and the room beside the text. <see cref="Density.Compact"/> makes each size 24 high with the small
/// size's room, and keeps the text.
/// </summary>
public enum InputSize
{
    /// <summary>
    /// The small field: 24 high, with the text of <see cref="FluentTypography.Caption1"/>.
    /// </summary>
    Small,

    /// <summary>
    /// The medium field, the default: 32 high, with the text of <see cref="FluentTypography.Body1"/>.
    /// </summary>
    Medium,

    /// <summary>
    /// The large field: 40 high, with the text of <see cref="FluentTypography.Body2"/>.
    /// </summary>
    Large,
}
