namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent label with an info button (design §13.1, "文字の入力の組", "情報ボタン付きのラベル"): Fluent v9's InfoLabel
/// <c>size</c>, which sets the label's text, the button's icon, and the flyout's padding and text.
/// </summary>
public enum InfoLabelSize
{
    /// <summary>
    /// The small label: its text in <see cref="FluentTypography.Caption1"/>, an icon of 12, and the information in Caption1 with a
    /// padding of 12.
    /// </summary>
    Small,

    /// <summary>
    /// The medium label, the default: its text in <see cref="FluentTypography.Body1"/>, an icon of 16, and the information in
    /// Caption1 with a padding of 12.
    /// </summary>
    Medium,

    /// <summary>
    /// The large label: its text in <see cref="FluentTypography.Subtitle2"/>, an icon of 20, and the information in Body1 with a
    /// padding of 16.
    /// </summary>
    Large,
}
