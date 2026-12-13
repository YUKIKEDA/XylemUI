namespace XylemUI.Theme.Fluent;

/// <summary>
/// The look of a Fluent divider (design §13.1, "区切り線"): Fluent v9's <c>appearance</c>, which sets the colors of the line and of the content.
/// </summary>
public enum DividerAppearance
{
    /// <summary>
    /// The default: the line in <c>colorNeutralStroke2</c> and the content in <c>colorNeutralForeground2</c>.
    /// </summary>
    Default,

    /// <summary>
    /// The line in <c>colorBrandStroke1</c> and the content in <c>colorBrandForeground1</c>.
    /// </summary>
    Brand,

    /// <summary>
    /// The line in <c>colorNeutralStroke1</c> and the content in <c>colorNeutralForeground1</c>.
    /// </summary>
    Strong,

    /// <summary>
    /// The line in <c>colorNeutralStroke3</c> and the content in <c>colorNeutralForeground3</c>.
    /// </summary>
    Subtle,
}
