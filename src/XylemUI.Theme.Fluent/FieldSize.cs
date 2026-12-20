namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent field (design §13.1, "文字の入力の組", "`Layout` を上書きするアプリへの口"): Fluent v9's Field <c>size</c>, which
/// sets the label's text and its room, and the size of a Fluent text field or password field inside it that names none.
/// </summary>
public enum FieldSize
{
    /// <summary>
    /// The small field: a label in <see cref="FluentTypography.Caption1"/>.
    /// </summary>
    Small,

    /// <summary>
    /// The medium field, the default: a label in <see cref="FluentTypography.Body1"/>.
    /// </summary>
    Medium,

    /// <summary>
    /// The large field: a label in <see cref="FluentTypography.Subtitle2"/>.
    /// </summary>
    Large,
}
