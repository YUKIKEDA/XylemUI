namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent drawer (<see cref="Fluent.Drawer"/>): its width at the start or the end edge, its height at the bottom one
/// (Fluent v9's drawer sizes, design §13.1, "The dialog and flyout group", "Theme"). Every size is at most the window's.
/// </summary>
public enum DrawerSize : byte
{
    /// <summary>320 logical pixels; it moves over 250 ms.</summary>
    Small,

    /// <summary>592 logical pixels; it moves over 300 ms.</summary>
    Medium,

    /// <summary>940 logical pixels; it moves over 400 ms.</summary>
    Large,

    /// <summary>The whole window; it moves over 500 ms.</summary>
    Full,
}
