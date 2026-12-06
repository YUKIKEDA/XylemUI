namespace XylemUI.Primitives;

/// <summary>
/// The order of a dialog's buttons by their kinds (design §13.1, "The dialog and flyout group", "The button row"), from Qt's table
/// of layouts (qtbase v6.12.1, <c>qplatformdialoghelper.cpp</c> lines 54 to 85).
/// </summary>
public enum DialogButtonOrder : byte
{
    /// <summary>The order of the OS the app runs on: macOS's on macOS, KDE's on Linux, else Windows'.</summary>
    Platform,

    /// <summary>Affirmative, negative, cancel, from the left, the row at the right.</summary>
    Windows,

    /// <summary>Cancel, negative, affirmative, the affirmative button at the right end.</summary>
    MacOS,

    /// <summary>Cancel, negative, affirmative, as on macOS.</summary>
    Gnome,

    /// <summary>Affirmative, negative, cancel, as on Windows.</summary>
    Kde,
}
