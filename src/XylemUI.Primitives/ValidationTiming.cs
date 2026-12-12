namespace XylemUI.Primitives;

/// <summary>
/// When a field's validation runs by itself (design §13.1, "文字の入力の組", "いつ見せるか"); a validation run by
/// <see cref="FieldValidation.Validate"/> or <see cref="FormState.Validate"/> runs at any time.
/// </summary>
public enum ValidationTiming : byte
{
    /// <summary>
    /// When the form is sent: at <see cref="FormState.Validate"/>, at <see cref="FieldValidation.Validate"/>, and, outside a form, when a
    /// field of one line wrapped by the field sends its text with Enter. A validation that finds an error runs again at each change of
    /// the value after it.
    /// </summary>
    OnSubmit,

    /// <summary>At each change of the value.</summary>
    OnChange,

    /// <summary>
    /// When the focus leaves the node the field relates to, and at each change of the value after the first such validation.
    /// </summary>
    OnBlur,
}
