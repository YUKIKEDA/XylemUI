using XylemUI.Text;

namespace XylemUI.Testing;

// The parts a headless app's frames and input are made of in place of a window's (design §12.4, "The host"): no OS window, no swap
// chain, and no GPU.

/// <summary>
/// Holds the one frame a frame scheduler holds (design §2.11), which <see cref="HeadlessApp.PumpAndSettle"/> runs.
/// </summary>
internal sealed class HeadlessScheduler : IFrameScheduler
{
    private Action? _callback;

    /// <summary>
    /// Gets a value indicating whether a frame is asked for and has not run.
    /// </summary>
    public bool Pending => _callback is not null;

    /// <summary>
    /// Gets or sets the screen's refresh interval that the developer tools compare a frame with.
    /// </summary>
    public TimeSpan? RefreshInterval { get; set; }

    /// <inheritdoc/>
    public void RequestFrame(Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        _callback = callback;
    }

    /// <inheritdoc/>
    public void CancelFrame() => _callback = null;

    /// <summary>
    /// Runs the frame asked for, if there is one.
    /// </summary>
    public void Run()
    {
        Action? callback = _callback;
        _callback = null;
        callback?.Invoke();
    }
}

/// <summary>
/// Keeps what the input asks of a window: the capture and the cursor, which a test may read.
/// </summary>
internal sealed class HeadlessPlatform : IPointerPlatform
{
    /// <summary>
    /// Gets a value indicating whether the pointer is captured.
    /// </summary>
    public bool Captured { get; private set; }

    /// <summary>
    /// Gets the cursor the input set last.
    /// </summary>
    public CursorKind Cursor { get; private set; }

    /// <inheritdoc/>
    public void Capture() => Captured = true;

    /// <inheritdoc/>
    public void ReleaseCapture() => Captured = false;

    /// <inheritdoc/>
    public void SetCursor(CursorKind cursor) => Cursor = cursor;

    /// <summary>
    /// Gets the drags handed to the OS (design §7, "Drag and drop", "Out to the OS"), in order.
    /// </summary>
    public List<(ExternalDragData Data, DragEffects Allowed)> ExternalDrags { get; } = [];

    /// <summary>
    /// Gets or sets the effect the OS's drop chooses for each drag handed to it; <see cref="DragEffects.None"/> by default.
    /// </summary>
    public DragEffects ExternalEffect { get; set; }

    /// <summary>
    /// Gets or sets what happens while the OS runs the drag, as over the app's other windows: the OS's loop returns after it.
    /// </summary>
    public Action? DuringExternalDrag { get; set; }

    /// <inheritdoc/>
    public DragEffects StartExternalDrag(ExternalDragData data, DragEffects allowed)
    {
        ExternalDrags.Add((data, allowed));
        DuringExternalDrag?.Invoke();
        return ExternalEffect;
    }
}

/// <summary>
/// Counts the presents of a headless app's frames, and hands each frame to the renderer's target when the app has one; with none,
/// it draws nothing (design §12.3).
/// </summary>
/// <param name="renderer">The renderer, whose target is read when a frame draws: it has none before its first size. Or <see langword="null"/>.</param>
internal sealed class HeadlessTarget(HeadlessRenderer? renderer) : IRenderTarget
{
    /// <summary>
    /// Gets the number of frames presented.
    /// </summary>
    public int Presents { get; private set; }

    /// <inheritdoc/>
    public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) =>
        renderer?.Target.Draw(lists, clearColor, atlas, images);

    /// <inheritdoc/>
    public void CaptureInto(DisplayList list, ImageHandle image, Color clearColor, GlyphAtlas atlas, TextureCache images) =>
        renderer?.Target.CaptureInto(list, image, clearColor, atlas, images);

    /// <inheritdoc/>
    public object? TextureDevice => renderer?.Target.TextureDevice;

    /// <inheritdoc/>
    public SurfaceHost? SurfaceHost => renderer is null ? NoSurfaceHost.Instance : renderer.Target.SurfaceHost;

    /// <inheritdoc/>
    public Color[]? ReadBack(out int width, out int height)
    {
        width = 0;
        height = 0;
        return renderer?.Target.ReadBack(out width, out height);
    }

    /// <inheritdoc/>
    public bool DroppedLastDraw => renderer?.Target.DroppedLastDraw ?? false;

    /// <inheritdoc/>
    public bool DroppedLastCapture => renderer?.Target.DroppedLastCapture ?? false;

    /// <inheritdoc/>
    public PresentResult Present()
    {
        PresentResult result = renderer?.Target.Present() ?? PresentResult.Shown;
        Presents++;
        return result;
    }

    /// <inheritdoc/>
    public void MeasureGpu(bool measure) => renderer?.Target.MeasureGpu(measure);

    /// <inheritdoc/>
    public bool TryReadGpu(out int draw, out double milliseconds)
    {
        draw = 0;
        milliseconds = 0;
        return renderer is not null && renderer.Target.TryReadGpu(out draw, out milliseconds);
    }
}

/// <summary>
/// Gives every glyph an empty box: the headless frames lay text out and draw nothing, so no glyph needs pixels.
/// </summary>
internal sealed class HeadlessGlyphs : IGlyphRasterizer
{
    /// <inheritdoc/>
    public GlyphBox Measure(in GlyphKey glyph) => default;

    /// <inheritdoc/>
    public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) { }
}
