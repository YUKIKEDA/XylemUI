namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent token field (design §13.1, "文字の入力の組", "テーマ"): Fluent v9's TagPicker <c>size</c>, which has no small
/// size. The chips are one step smaller than the field.
/// </summary>
public enum TokenFieldSize
{
    /// <summary>
    /// The medium field, the default: at least 32 high, with chips 20 high.
    /// </summary>
    Medium,

    /// <summary>
    /// The large field: at least 40 high, with chips 24 high.
    /// </summary>
    Large,
}
