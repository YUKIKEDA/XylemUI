namespace XylemUI;

/// <summary>
/// What a node of a window drawn without the OS's title bar stands for to the OS (design §6.0.2, "領域の印"): where the window
/// moves from, and its minimize, maximize, and close buttons. The names are GPUI's <c>WindowControlArea</c>, unshortened. The
/// values start at 1: 0 is no mark, and <c>default(WindowControlArea)</c> is not a value a node takes.
/// </summary>
public enum WindowControlArea : byte
{
    /// <summary>
    /// The area the window is moved by: the title bar (<c>HTCAPTION</c> on Windows).
    /// </summary>
    Drag = 1,

    /// <summary>
    /// The minimize button (<c>HTMINBUTTON</c>).
    /// </summary>
    Minimize = 2,

    /// <summary>
    /// The maximize button (<c>HTMAXBUTTON</c>), which opens Windows 11's snap layouts.
    /// </summary>
    Maximize = 3,

    /// <summary>
    /// The close button (<c>HTCLOSE</c>).
    /// </summary>
    Close = 4,
}
