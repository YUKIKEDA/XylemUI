namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent underline tab strip's tabs (design §13.1, "テーマ", row B3's Q1): Fluent v9's <c>size</c> of the
/// <c>TabList</c> (react-tabs' TabList.types.ts lines 91 to 96), which sets the padding, the text, and the indicator. It is apart
/// from the density: the tabs keep their size in <see cref="Density.Compact"/>.
/// </summary>
public enum TabSize : byte
{
    /// <summary>
    /// The small tabs, with the text of <see cref="FluentTypography.Body1"/>.
    /// </summary>
    Small,

    /// <summary>
    /// The medium tabs, the default, with the text of <see cref="FluentTypography.Body1"/>.
    /// </summary>
    Medium,

    /// <summary>
    /// The large tabs, with the text of <see cref="FluentTypography.Body2"/>.
    /// </summary>
    Large,
}
