namespace XylemUI;

/// <summary>
/// The window's side of a native view's layer (design §5.0.6): what the part asks of the window that shows it. The window gives it with
/// <see cref="INativeView.Attached"/>; the part keeps it until <see cref="INativeView.Detached"/>.
/// </summary>
internal interface INativeViewSite
{
    /// <summary>
    /// Gets the window's handle (on Windows an <c>HWND</c>), which a part whose OS object needs a parent window makes it with, as
    /// WebView2's composition controller does.
    /// </summary>
    nint Window { get; }

    /// <summary>
    /// Shows what the part changed in its layer's content outside a frame, such as a browser's visual that it put in the layer when the
    /// browser was ready. The compositor shows a change to the tree's visuals only with the window's commit: while a frame is under way,
    /// that frame's commit shows it with the frame's picture; between frames, the window commits at once. The part changes only what is
    /// in its layer; the window alone places the layer. Calls come on the UI thread; after the window closes, one does nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the compositor failed.</exception>
    void ContentChanged();

    /// <summary>
    /// Shows the part's new cursor (<see cref="INativeView.Cursor"/>) at once while the pointer is over the part, such as the hand a web
    /// page set over a link after the pointer stopped (design §5.0.6, "カーソル"). Calls come on the UI thread; after the window closes,
    /// one does nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    void CursorChanged();
}
