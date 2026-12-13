namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent chip (design §13.1, "Chip"): the <c>size</c> of Fluent v9's tag.
/// </summary>
public enum ChipSize
{
    /// <summary>
    /// The default: 32 high, with the text of <see cref="FluentTypography.Body1"/> and an icon of 20.
    /// </summary>
    Medium,

    /// <summary>
    /// 24 high, with the text of <see cref="FluentTypography.Caption1"/> and an icon of 16.
    /// </summary>
    Small,

    /// <summary>
    /// 20 high, with the text of <see cref="FluentTypography.Caption1"/> and an icon of 12.
    /// </summary>
    ExtraSmall,
}
