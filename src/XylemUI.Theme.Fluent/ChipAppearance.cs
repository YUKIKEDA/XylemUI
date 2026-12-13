namespace XylemUI.Theme.Fluent;

/// <summary>
/// The look of a Fluent chip (design §13.1, "Chip"): the <c>appearance</c> of Fluent v9's tag.
/// </summary>
public enum ChipAppearance
{
    /// <summary>
    /// The default: <c>colorNeutralBackground3</c> with the text in <c>colorNeutralForeground2</c>.
    /// </summary>
    Filled,

    /// <summary>
    /// <c>colorSubtleBackground</c> with a border of <c>colorNeutralStroke1</c> and the text in <c>colorNeutralForeground2</c>.
    /// </summary>
    Outline,

    /// <summary>
    /// <c>colorBrandBackground2</c> with the text in <c>colorBrandForeground2</c>.
    /// </summary>
    Brand,
}
