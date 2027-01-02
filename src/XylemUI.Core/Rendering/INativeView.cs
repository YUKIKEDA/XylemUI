namespace XylemUI;

/// <summary>
/// A part the window shows but does not draw: a layer of the OS's compositor over the window's picture, such as a web view's (design
/// §5.0.6). A draw function gives its place with <see cref="DrawingContext.NativeView"/>, and the renderer of the window makes the
/// layer and tells the part. Every call comes on the UI thread: <see cref="Pointer"/>, <see cref="Drop"/>, and
/// <see cref="TakeKeyboard"/> while an input is delivered or the focus moves, the others while a frame is drawn or the window closes. A
/// part that changes its layer's content outside a frame asks the window to show it (<see cref="INativeViewSite.ContentChanged"/>).
/// </summary>
internal interface INativeView
{
    /// <summary>
    /// Gets a value indicating whether the part covers every pixel of its box, as a web page with an opaque background does. While an
    /// opacity group fades such a part, what the group draws behind it is taken out of the window's picture (<see cref="NativeViewHole"/>).
    /// </summary>
    bool IsOpaque { get; }

    /// <summary>
    /// Gets the OS's cursor to show while the pointer is over the part, such as the one a web page made (on Windows an <c>HCURSOR</c>); 0 for the
    /// cursor of the part's node. The part calls <see cref="UiWindow.NativeCursorChanged"/> when it changes.
    /// </summary>
    nint Cursor => 0;

    /// <summary>
    /// Tells the part that it has a layer in the window, before the first frame that shows it. On Windows the layer is an
    /// <c>IDCompositionVisual</c>, which the part gives its content; the window commits it after this returns.
    /// </summary>
    /// <param name="layer">The layer, which the window keeps until <see cref="Detached"/>.</param>
    /// <param name="site">The window's side of the layer, which the part tells when it changes the layer's content outside a frame.</param>
    void Attached(nint layer, INativeViewSite site);

    /// <summary>
    /// Tells the part the size of its box, before the transforms around it: after <see cref="Attached"/>, and when it or the window's
    /// scale changes. The window transforms the layer, so a transform that moves tells nothing here.
    /// </summary>
    /// <param name="width">The width, in physical pixels.</param>
    /// <param name="height">The height, in physical pixels.</param>
    /// <param name="scale">The physical pixels of a logical pixel, such as 1.25 at 125 %.</param>
    void Resized(int width, int height, float scale);

    /// <summary>
    /// Tells the part how many times the transforms around its box enlarge it: after <see cref="Attached"/>, before the size, and in each
    /// frame that changes it, as those of a zoom that moves do. The window stretches the layer. A part that draws itself again, sharp
    /// for the zoom, says so with <see cref="INativeViewSite.SetContentScale"/> (design §5.0.6, "拡大"); another does nothing.
    /// </summary>
    /// <param name="zoom">The zoom, along the axis the transforms enlarge most; 1 for none.</param>
    void Zoomed(float zoom) { }

    /// <summary>
    /// Tells the part that the frame shows it no more, or that the window closes: the layer is let go after this returns. A later
    /// frame that shows the part attaches it again.
    /// </summary>
    void Detached();

    /// <summary>
    /// Tells the part that this window cannot show it, since the compositor's objects could not be made (design §5.0.6, "移せない時").
    /// The window goes on without it, and does not try again for the same part. A place written after this still takes the pointer.
    /// </summary>
    void Refused();

    /// <summary>
    /// Gives the part an input of a pointer over it, or of one it has captured since a press (design §5.0.6, "ポインタ"). No handler of
    /// the nodes around it gets the input after it. A part that takes no input does nothing.
    /// </summary>
    /// <param name="pointer">The input, and where it is in the part's box.</param>
    void Pointer(in NativeViewPointer pointer) { }

    /// <summary>
    /// Gives the part the OS's keyboard focus, since its node (<see cref="UiTree.SetNativeView"/>) has the focus of the window (design §5.0.6,
    /// "フォーカスとキー"). The part hands the focus back with <see cref="FocusManager.LeaveNativeView"/>, tells
    /// <see cref="FocusManager.NativeViewTookKeyboard"/> when it took the keyboard by itself, and asks <see cref="UiWindow.NativeViewKey"/>
    /// about a key before it uses it.
    /// </summary>
    /// <param name="entry">Where in the part the focus goes.</param>
    void TakeKeyboard(NativeViewEntryPoint entry) { }

    /// <summary>
    /// Tells the part that the OS's window is about to be destroyed: what the part has in the window is closed now, before its layer goes
    /// (<see cref="Detached"/>). It is told once, whether it has a layer or not.
    /// </summary>
    void WindowClosing() { }

    /// <summary>
    /// Gives the part a drag from outside the app over it (design §5.0.6, "OS からのドロップ"): it came over the part, moved, left, or dropped.
    /// No drop target of the nodes around it sees the drag while it is over the part. A part that takes no drop does nothing.
    /// </summary>
    /// <param name="drop">What the drag did, its data, and where it is in the part's box.</param>
    /// <returns>The effect a drop would choose now, or the one the drop chose; <see cref="DragEffects.None"/> for the leave.</returns>
    DragEffects Drop(in NativeViewDrop drop) => DragEffects.None;
}
