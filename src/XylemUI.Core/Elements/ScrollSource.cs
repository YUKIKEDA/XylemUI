namespace XylemUI;

/// <summary>
/// What moved a scroll container's position (<see cref="ScrollState.Scrolled"/>, design §13.1, "The scroll group"): a scroll bar
/// that hides shows itself for some sources and not others, as WinUI shows a thin indicator for touch and the full bar for the mouse.
/// </summary>
public enum ScrollSource : byte
{
    /// <summary>
    /// The mouse wheel, or a precision touchpad's scroll sent as wheel messages.
    /// </summary>
    Wheel,

    /// <summary>
    /// A pan with touch, a pen, or a touchpad, and the fling after it.
    /// </summary>
    Pan,

    /// <summary>
    /// A key that scrolls: the arrows, Page Up, Page Down, Home, and End.
    /// </summary>
    Key,

    /// <summary>
    /// A scroll bar: its thumb, its track, or its arrows.
    /// </summary>
    ScrollBar,

    /// <summary>
    /// Bringing a node into view, as the focus does when it moves into the container (design §7, "Bring into view").
    /// </summary>
    BringIntoView,

    /// <summary>
    /// The app: <see cref="ScrollState.ScrollTo"/>, a virtualized list's or a looping list's move to an index, a looping list's
    /// rest on its middle row, the scroll at the edge while the pointer drags, and assistive technology's move to a position.
    /// </summary>
    App,
}
