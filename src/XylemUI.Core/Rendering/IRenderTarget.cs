using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// What a window's frames draw on (design §5.0, "The draw stage and the frame drive"): the renderer of the window. The D3D11
/// renderer implements it.
/// </summary>
internal interface IRenderTarget
{
    /// <summary>
    /// Draws display lists into the back buffer, each over the ones before it: the window's list, then its popups' (design §7.3,
    /// "Display lists").
    /// </summary>
    /// <param name="lists">The lists, back to front, their glyphs resolved.</param>
    /// <param name="clearColor">The color the buffer is cleared to first, before the first list.</param>
    /// <param name="atlas">The atlas the lists' glyphs are in.</param>
    /// <param name="images">
    /// The app's images, which the lists' images point into: the target uploads the ones queued and lets the released ones go
    /// before it draws (design §5.0.4, "Passing them to the renderer").
    /// </param>
    void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images);

    /// <summary>
    /// Draws a display list into an image of the window that <see cref="TextureCache.Reserve"/> took, in place of what it showed:
    /// the picture of a subtree (design §13.1, "タブの一覧"). It is called before the frame's <see cref="Draw"/>, whose lists may draw
    /// the image. A target that draws nothing, as the tests' doubles, captures nothing.
    /// </summary>
    /// <param name="list">The list, at the picture's scale, its glyphs resolved.</param>
    /// <param name="image">The image drawn into; the list does not draw it.</param>
    /// <param name="clearColor">The color the image is cleared to first.</param>
    /// <param name="atlas">The atlas the list's glyphs are in.</param>
    /// <param name="images">The app's images, which the list's images and <paramref name="image"/> point into.</param>
    void CaptureInto(DisplayList list, ImageHandle image, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

    /// <summary>
    /// Gets what the target keeps the images' textures on, the same object for the targets that share them: the GPU device, made
    /// again after a loss as another object. <see langword="null"/> while the device is lost, and for a target that keeps none, as the
    /// tests' doubles.
    /// </summary>
    object? TextureDevice => null;

    /// <summary>
    /// Gets what copies the apps' pictures for this renderer's adapter (design §5.0.5), one that is there already or a new one. Only
    /// an <see cref="ExternalSurface"/> asks for it, with its gate held, and the one that asked counts itself in at once. A target
    /// that draws nothing has the host that copies nothing, and one whose device is lost has none (<see langword="null"/>).
    /// </summary>
    SurfaceHost? SurfaceHost => NoSurfaceHost.Instance;

    /// <summary>
    /// Copies what <see cref="Draw"/> drew last into memory and waits for it: called after it and before <see cref="Present"/>, for
    /// the developer tools' screenshot (design §12.6). A target that draws nothing, as the tests' doubles, has nothing to copy.
    /// </summary>
    /// <param name="width">The width, in physical pixels; 0 with no copy.</param>
    /// <param name="height">The height, in physical pixels; 0 with no copy.</param>
    /// <returns>The colors from the top left, row by row, their alpha premultiplied; <see langword="null"/> for none.</returns>
    Color[]? ReadBack(out int width, out int height)
    {
        width = 0;
        height = 0;
        return null;
    }

    /// <summary>
    /// Starts or stops measuring the GPU's time of each <see cref="Draw"/>, for the developer tools (design §12.6). A target that
    /// draws nothing measures nothing.
    /// </summary>
    /// <param name="measure">Whether to measure.</param>
    void MeasureGpu(bool measure) { }

    /// <summary>
    /// Returns the time on the GPU, from the first command to the last, of the oldest draw measured that the GPU has finished; the next call
    /// returns the next one's. A wait of the GPU in between is in it, so that it can be longer than the GPU's work.
    /// </summary>
    /// <param name="draw">Which draw since <see cref="MeasureGpu"/> it was, from 0.</param>
    /// <param name="milliseconds">The time.</param>
    /// <returns>Whether one was ready.</returns>
    bool TryReadGpu(out int draw, out double milliseconds)
    {
        draw = 0;
        milliseconds = 0;
        return false;
    }

    /// <summary>
    /// Gets a value indicating whether the last <see cref="Draw"/> drew nothing because the target could not hold the frame: a GPU
    /// buffer over its limit, or one that could not grow (design §5.0.2, "インスタンスのバッファの上限"). The frame is then not
    /// presented, and the window keeps its last picture. A target that always draws returns <see langword="false"/>.
    /// </summary>
    bool DroppedLastDraw => false;

    /// <summary>
    /// Gets a value indicating whether the last <see cref="CaptureInto"/> drew nothing because the target could not hold the list, as
    /// <see cref="DroppedLastDraw"/> for a draw: the image keeps the picture it showed, and its owner draws it again later.
    /// </summary>
    bool DroppedLastCapture => false;

    /// <summary>
    /// Gets a value indicating whether the target shows the native views its lists have, each over what the lists up to its own draw
    /// (design §5.0.6, "層"): the lists after it are then drawn into a transparent picture over the view, where text is gray. A
    /// target that has no place for a native view returns <see langword="false"/>, and draws all its lists into one picture.
    /// </summary>
    bool LayersNativeViews => false;

    /// <summary>
    /// Gets a value indicating whether a <see cref="Draw"/> drew something in another form, in place of one it could not draw yet, and no
    /// draw has replaced it (design §5.0, "The first path"). The window asks for frames until <see cref="CanReplaceStandIns"/>, and draws its lists again then.
    /// </summary>
    bool DrewStandIns => false;

    /// <summary>
    /// Gets a value indicating whether the next <see cref="Draw"/> draws everything as it is, with nothing in its place.
    /// </summary>
    bool CanReplaceStandIns => true;

    /// <summary>
    /// Gets the event that is set when the GPU has finished the frame presented last, which the frame clock reads without waiting
    /// (design §2.11, "待つ順"): the frame <see cref="Draw"/> drew since is presented at once when it is set, and after the clock has
    /// waited on it with the window's messages when it is not. 0 when the target cannot be waited for, and its frames are presented
    /// as they are drawn. The target owns it.
    /// </summary>
    nint LastFrameDoneEvent => 0;

    /// <summary>
    /// Gives the target what its native views call when their own cursor changes (<see cref="INativeViewSite.CursorChanged"/>): the
    /// window's input, which shows the cursor at once while the pointer is over the view (design §5.0.6, "カーソル"). A target that
    /// places no native views keeps nothing.
    /// </summary>
    /// <param name="changed">What to call, on the UI thread.</param>
    void UseNativeCursor(Action changed) { }

    /// <summary>
    /// Shows the back buffer.
    /// </summary>
    /// <returns>
    /// What the present did (design §2.11, "Present が返す状態"): <see cref="PresentResult.Lost"/> after the target gave a loss to the
    /// recovery; a target that shows nothing, as the tests' doubles and an offscreen one, returns <see cref="PresentResult.Shown"/>.
    /// </returns>
    PresentResult Present();
}
