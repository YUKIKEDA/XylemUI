namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent breadcrumb bar's items (design §13.1, "The navigation group", "Theme"): Fluent v9's <c>size</c> of the
/// <c>Breadcrumb</c>, which sets the height, the padding, the text, and the icons.
/// </summary>
public enum BreadcrumbSize : byte
{
    /// <summary>
    /// Items 24 high, with the text of <see cref="FluentTypography.Caption1"/>.
    /// </summary>
    Small,

    /// <summary>
    /// Items 32 high, the default, with the text of <see cref="FluentTypography.Body1"/>.
    /// </summary>
    Medium,

    /// <summary>
    /// Items 40 high, with the text of <see cref="FluentTypography.Body2"/>.
    /// </summary>
    Large,
}
