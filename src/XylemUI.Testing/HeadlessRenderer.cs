using XylemUI.Text;

namespace XylemUI.Testing;

/// <summary>
/// Draws a headless app's frames into pixels (design §12.3, "The plug-in"): a renderer that a package of its own provides, such as
/// <c>XylemUI.Testing.D3D11</c>'s WARP renderer, given to <see cref="HeadlessOptions.Renderer"/>. An app with none lays its frames
/// out and draws nothing.
/// </summary>
/// <remarks>
/// What a renderer hands the app is internal to the packages that ship with this one: the target its frames draw into, the
/// rasterizer of its glyphs, and the read-back of the frame. A renderer belongs to one app, which disposes it.
/// </remarks>
public abstract class HeadlessRenderer : IDisposable
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HeadlessRenderer"/> class; only the packages that ship with this one derive
    /// from it.
    /// </summary>
    private protected HeadlessRenderer() { }

    /// <summary>
    /// Gets the target the app's frames draw into and present to; read after the first <see cref="Resize"/>.
    /// </summary>
    internal abstract IRenderTarget Target { get; }

    /// <summary>
    /// Makes the rasterizer of the glyphs the target draws. The app owns it: its glyph atlas, given one rasterizer, leaves it to the
    /// caller, so the app disposes it after the atlas and before the renderer.
    /// </summary>
    /// <returns>The rasterizer.</returns>
    internal abstract IGlyphRasterizer CreateRasterizer();

    /// <summary>
    /// Tells the renderer the app's clock and what to tell when the renderer's GPU device is lost and made again (design §5.0.2): the
    /// app calls it before the first <see cref="Resize"/>. A renderer with no device ignores it.
    /// </summary>
    /// <param name="time">The app's clock, on which the waits between the tries to make the device again run.</param>
    /// <param name="lost">What the renderer calls when the device is lost.</param>
    /// <param name="recreated">What the renderer calls when the device and the renderer were made again.</param>
    internal virtual void Connect(TimeProvider time, Action lost, Action recreated) { }

    /// <summary>
    /// Has the renderer draw on the GPU device of another one, as the windows of a desktop app share one (design §6.0.1,
    /// "デバイス、アトラス、資源"): the images of the app have one texture for all its windows. The app calls it before the first
    /// <see cref="Resize"/>. A renderer with no device, or of another kind than <paramref name="other"/>, ignores it.
    /// </summary>
    /// <param name="other">The renderer of the app's first window, which has its size.</param>
    internal virtual void ShareDeviceOf(HeadlessRenderer other) { }

    /// <summary>
    /// Sets the size of the frames, in physical pixels; the app calls it first, right after making the renderer.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    internal abstract void Resize(int width, int height);

    /// <summary>
    /// Reads back the frame drawn last: its colors from the top left, row by row.
    /// </summary>
    /// <param name="width">The width of the frame.</param>
    /// <param name="height">The height of the frame.</param>
    /// <returns>The colors, <paramref name="width"/> a row.</returns>
    internal abstract Color[] Capture(out int width, out int height);

    /// <summary>
    /// Releases what the renderer holds.
    /// </summary>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Releases what the renderer holds.
    /// </summary>
    /// <param name="disposing"><see langword="true"/> when called from <see cref="Dispose()"/>.</param>
    protected virtual void Dispose(bool disposing) { }
}
