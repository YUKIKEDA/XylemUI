namespace XylemUI.Primitives;

/// <summary>
/// What a dialog is to assistive technology (design §13.1, "The dialog and flyout group", "Roles and states").
/// </summary>
public enum DialogKind : byte
{
    /// <summary>A dialog: the role Dialog.</summary>
    Dialog,

    /// <summary>A dialog that asks the person to read a message or answer it: the role AlertDialog.</summary>
    Alert,
}
