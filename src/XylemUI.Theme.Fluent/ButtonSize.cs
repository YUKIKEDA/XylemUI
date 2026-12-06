namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent button (design §13.1, "The button group", "大きさと形"): Fluent v9's <c>size</c>, which sets the padding, the
/// text, and the icon. It is apart from the density: a button keeps its size in <see cref="Density.Compact"/>.
/// </summary>
public enum ButtonSize
{
    /// <summary>
    /// The small button: 24 high, with the text of <see cref="FluentTypography.Caption1"/>.
    /// </summary>
    Small,

    /// <summary>
    /// The medium button, the default: 32 high, with the text of <see cref="FluentTypography.Body1Strong"/>.
    /// </summary>
    Medium,

    /// <summary>
    /// The large button: 40 high, with the text of <see cref="FluentTypography.Subtitle2"/>.
    /// </summary>
    Large,
}
