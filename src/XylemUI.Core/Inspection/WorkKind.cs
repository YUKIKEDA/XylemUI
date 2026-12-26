namespace XylemUI;

/// <summary>
/// What made the UI thread run the app's code outside a frame (design §12.6, the table of the entries).
/// </summary>
internal enum WorkKind : byte
{
    /// <summary>
    /// None.
    /// </summary>
    None,

    /// <summary>
    /// The mouse, a touch, a pen, or the touchpad.
    /// </summary>
    Pointer,

    /// <summary>
    /// A key.
    /// </summary>
    Key,

    /// <summary>
    /// A typed character, or a text of the input method.
    /// </summary>
    Text,

    /// <summary>
    /// Assistive technology: an action, or the tree given for the first time.
    /// </summary>
    Accessibility,

    /// <summary>
    /// A drag of the OS over the window, or its drop.
    /// </summary>
    Drop,

    /// <summary>
    /// The window: its size, its activation, the settings of the OS, its close.
    /// </summary>
    Window,

    /// <summary>
    /// One item of the UI thread's queue: the rest after an <c>await</c>, a timer, a message.
    /// </summary>
    Work,
}
