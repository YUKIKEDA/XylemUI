using System.Numerics;

namespace XylemUI;

// The native views of the frame (design §5.0.6; row NV1).
public sealed partial class DisplayList
{
    // Made with the first native view: a window without one pays the two fields.
    private NativeViewEntry[]? _nativeViews;
    private int _nativeViewCount;

    /// <summary>
    /// Gets the native views written since the last <see cref="Reset"/>, the front-most last.
    /// </summary>
    internal ReadOnlySpan<NativeViewEntry> NativeViews => _nativeViews.AsSpan(0, _nativeViewCount);

    /// <summary>
    /// Appends the place of a native view: a rectangle given in logical pixels, whose edges are on the pixels where
    /// <see cref="FillRect(float, float, float, float, Color)"/> puts them.
    /// </summary>
    /// <param name="view">The part, which one place of the window shows at a time.</param>
    /// <param name="x">The left edge, in logical pixels.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    internal void NativeView(INativeView view, float x, float y, float width, float height)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (BadEdge(x, y, width, height) is { } name)
        {
            throw new ArgumentOutOfRangeException(name, "The native view's edges are numbers and its width and height are at or above 0.");
        }

        _nativeViews ??= new NativeViewEntry[4];
        if (_nativeViewCount == _nativeViews.Length)
        {
            Array.Resize(ref _nativeViews, _nativeViews.Length * 2);
            GrowthCount++;
        }

        Vector4 edges = Edges(x, y, width, height);
        _nativeViews[_nativeViewCount++] = new NativeViewEntry(view, edges.X, edges.Y, edges.Z - edges.X, edges.W - edges.Y);
    }

    // The parts are let go, so that a list drawn without them keeps none alive.
    private void ResetNativeViews()
    {
        _nativeViews.AsSpan(0, _nativeViewCount).Clear();
        _nativeViewCount = 0;
    }
}
