namespace XylemUI;

/// <summary>
/// A part the window shows but does not draw: a layer of the OS's compositor over the window's picture, such as a web view's (design
/// §5.0.6). A draw function gives its place with <see cref="DrawingContext.NativeView"/>, and the renderer of the window makes the
/// layer and tells the part. Every call comes on the UI thread, while a frame is drawn. A part that changes its layer's content
/// outside a frame asks the window to show it (<see cref="INativeViewSite.ContentChanged"/>).
/// </summary>
internal interface INativeView
{
    /// <summary>
    /// Gets a value indicating whether the part covers every pixel of its box, as a web page with an opaque background does. While an
    /// opacity group fades such a part, what the group draws behind it is taken out of the window's picture (<see cref="NativeViewHole"/>).
    /// </summary>
    bool IsOpaque { get; }

    /// <summary>
    /// Tells the part that it has a layer in the window, before the first frame that shows it. On Windows the layer is an
    /// <c>IDCompositionVisual</c>, which the part gives its content; the window commits it after this returns.
    /// </summary>
    /// <param name="layer">The layer, which the window keeps until <see cref="Detached"/>.</param>
    /// <param name="site">The window's side of the layer, which the part tells when it changes the layer's content outside a frame.</param>
    void Attached(nint layer, INativeViewSite site);

    /// <summary>
    /// Tells the part the size of its box, before the transforms around it: after <see cref="Attached"/>, and when it changes. The window
    /// transforms the layer, so a transform that moves tells nothing.
    /// </summary>
    /// <param name="width">The width, in physical pixels.</param>
    /// <param name="height">The height, in physical pixels.</param>
    void Resized(int width, int height);

    /// <summary>
    /// Tells the part that the frame shows it no more, or that the window closes: the layer is let go after this returns. A later
    /// frame that shows the part attaches it again.
    /// </summary>
    void Detached();

    /// <summary>
    /// Tells the part that this window cannot show it, since the compositor's objects could not be made (design §5.0.6, "移せない時").
    /// The window goes on without it, and does not try again for the same part.
    /// </summary>
    void Refused();
}
