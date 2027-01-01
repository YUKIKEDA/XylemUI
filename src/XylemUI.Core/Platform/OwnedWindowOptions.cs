using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// A window that another window owns (<see cref="Elements.Window"/>, design §6.0.1, "API").
/// </summary>
/// <param name="Title">The title bar text.</param>
/// <param name="Width">The width of the client area, in logical pixels: times the display's scale on the screen.</param>
/// <param name="Height">The height of the client area, in logical pixels.</param>
public sealed record OwnedWindowOptions(string Title = "", float Width = 400, float Height = 300)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "OwnedWindowOptions";
        }

        var text = RecordText.Begin("OwnedWindowOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets what asks whether the window may close, with <see cref="WindowClosingEventArgs.Cancel"/> to keep it open: when the user
    /// closes it, when its owner closes, and when the app quits. The app's own false in the window's signal asks nothing. It runs in
    /// the scope where <see cref="Elements.Window"/> was called, so <see cref="Context{T}.Use"/> finds the values provided there.
    /// </summary>
    /// <remarks>
    /// A handler that throws keeps the window open, as one of <see cref="WindowHandle.Closing"/>.
    /// </remarks>
    public Action<WindowClosingEventArgs>? Closing { get; init; }

    /// <summary>
    /// Gets where the window opens: the corner of the window, not of its client area, on the virtual screen, in physical pixels.
    /// <see langword="null"/>, the default, centers it on its owner, moved into the work area of the owner's monitor, and on that
    /// work area while the owner is minimized. A window larger than the work area has its corner at the area's.
    /// </summary>
    public ScreenPoint? Position { get; init; }

    /// <summary>
    /// Gets the signal of how the window is shown, in both directions: its value when the window opens is the first state, a value the
    /// app writes changes the window as <see cref="WindowHandle.SetState"/> does, and a change by the user or the OS is written to it.
    /// <see langword="null"/>, the default, opens the window in <see cref="WindowState.Normal"/>.
    /// </summary>
    public Signal<WindowState>? State { get; init; }

    /// <summary>
    /// Gets the signal of the smallest and the largest size of the client area, as <see cref="WindowOptions.SizeLimits"/>: the window
    /// follows it while it is open. <see langword="null"/>, the default, sets no limit.
    /// </summary>
    public Signal<WindowSizeLimits>? SizeLimits { get; init; }

    /// <summary>
    /// Gets what receives the window's placement once at the end of a move or a change of the size by the user, and once for each
    /// change of the window's state. It runs in the scope where <see cref="Elements.Window"/> was called.
    /// </summary>
    public Action<WindowPlacement>? PlacementChanged { get; init; }

    /// <summary>
    /// Gets a value indicating whether the owner takes no input while the window is open, as a dialog's owner. The owner's code still
    /// runs, and it still draws.
    /// </summary>
    public bool IsModal { get; init; }

    /// <summary>
    /// Gets who draws the window's title bar, as <see cref="WindowOptions.TitleBar"/>.
    /// </summary>
    public TitleBarKind TitleBar { get; init; } = TitleBarKind.System;

    /// <summary>
    /// Gets what the window shows behind its tree, as <see cref="WindowOptions.Backdrop"/>.
    /// </summary>
    public WindowBackdrop Backdrop { get; init; } = WindowBackdrop.Solid;

    /// <summary>
    /// Returns the options a host opens the window with now. The locales are not among them: the window has those of the scope it was
    /// declared in.
    /// </summary>
    /// <returns>The options.</returns>
    internal WindowOptions ToWindowOptions() =>
        new(Title, Width, Height)
        {
            Position = Position,
            State = State?.Peek() ?? WindowState.Normal,
            SizeLimits = SizeLimits?.Peek() ?? default,
            TitleBar = TitleBar,
            Backdrop = Backdrop,
        };
}
