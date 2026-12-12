namespace XylemUI.Primitives;

/// <summary>
/// A button of the popup of a date picker or a time picker (design §13.1, "The date and time group", "DatePicker と TimePicker"),
/// which <see cref="DatePickerOptions.Button"/> and <see cref="TimePickerOptions.Button"/> give their looks.
/// </summary>
public enum PickerButton : byte
{
    /// <summary>
    /// Writes the columns' value and closes the popup.
    /// </summary>
    Confirm,

    /// <summary>
    /// Closes the popup and keeps the value.
    /// </summary>
    Cancel,
}
