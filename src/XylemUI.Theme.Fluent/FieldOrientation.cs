namespace XylemUI.Theme.Fluent;

/// <summary>
/// Where a Fluent field puts its label (design §13.1, "文字の入力の組", "`Field` の向き"): Fluent v9's Field <c>orientation</c>. The
/// message and the help are below the control in both.
/// </summary>
public enum FieldOrientation
{
    /// <summary>
    /// The default: the label above the control.
    /// </summary>
    Vertical,

    /// <summary>
    /// The label in a column of 33 % of the field's width, before the control.
    /// </summary>
    Horizontal,
}
