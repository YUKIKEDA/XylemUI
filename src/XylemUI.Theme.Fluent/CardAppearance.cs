namespace XylemUI.Theme.Fluent;

/// <summary>
/// The look of a Fluent card (design §13.1, "Card"): Fluent v9's <c>appearance</c>.
/// </summary>
public enum CardAppearance
{
    /// <summary>
    /// The default: <c>colorNeutralBackground1</c> with the shadow <c>shadow4</c> and no border.
    /// </summary>
    Filled,

    /// <summary>
    /// <c>colorNeutralBackground2</c> with the shadow <c>shadow4</c> and no border.
    /// </summary>
    FilledAlternative,

    /// <summary>
    /// A transparent background with a border of <c>colorNeutralStroke1</c> and no shadow.
    /// </summary>
    Outline,

    /// <summary>
    /// <c>colorSubtleBackground</c> with no border and no shadow.
    /// </summary>
    Subtle,
}
