namespace XylemUI;

/// <summary>
/// Where in a native view the keyboard focus goes as the view gets it (<see cref="INativeView.TakeKeyboard"/>).
/// </summary>
internal enum NativeViewEntryPoint : byte
{
    /// <summary>
    /// Where the view had it last: a press, a call, or the window's return gave the focus.
    /// </summary>
    Last,

    /// <summary>
    /// The first element: Tab came in.
    /// </summary>
    First,

    /// <summary>
    /// The last element: Shift+Tab came in.
    /// </summary>
    End,
}
