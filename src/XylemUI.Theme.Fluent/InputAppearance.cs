namespace XylemUI.Theme.Fluent;

/// <summary>
/// The look of a Fluent text field, password field, or number box (design §13.1, "文字の入力の組", "テーマ"): Fluent v9's Input
/// <c>appearance</c>.
/// </summary>
public enum InputAppearance
{
    /// <summary>
    /// The default: a box of <see cref="FluentColors.ColorNeutralBackground1"/> with a border of
    /// <see cref="FluentColors.ColorNeutralStroke1"/> and a darker bottom edge of <see cref="FluentColors.ColorNeutralStrokeAccessible"/>.
    /// </summary>
    Outline,

    /// <summary>
    /// No box: a transparent background with the bottom edge alone, and square corners.
    /// </summary>
    Underline,

    /// <summary>
    /// A box of <see cref="FluentColors.ColorNeutralBackground3"/> with a transparent border, for a field on a surface of
    /// <see cref="FluentColors.ColorNeutralBackground1"/>.
    /// </summary>
    FilledDarker,

    /// <summary>
    /// A box of <see cref="FluentColors.ColorNeutralBackground1"/> with a transparent border, for a field on a darker surface.
    /// </summary>
    FilledLighter,
}
