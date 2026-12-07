namespace XylemUI.Primitives;

/// <summary>
/// What a dialog's button does, which places it in the platform's order and gives it a key (design §13.1, "The dialog and flyout
/// group", "The button row"): Qt's <c>YesRole</c>, <c>NoRole</c>, and <c>RejectRole</c>.
/// </summary>
public enum DialogButtonKind : byte
{
    /// <summary>Does what the dialog asks: Save, Remove, OK.</summary>
    Affirmative,

    /// <summary>Answers no but goes on: Don't save.</summary>
    Negative,

    /// <summary>Takes back what opened the dialog; Esc presses it.</summary>
    Cancel,
}
