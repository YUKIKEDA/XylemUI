using System.Numerics;

namespace XylemUI;

// The native views of the frame (design §5.0.6; row NV1).
public sealed partial class DisplayList
{
    // Made with the first native view: a window without one pays the two fields.
    private NativeViewEntry[]? _nativeViews;
    private int _nativeViewCount;
    private NativeViewHole[] _holes = [];
    private int _holeCount;

    /// <summary>
    /// Gets the native views written since the last <see cref="Reset"/>, the front-most last.
    /// </summary>
    internal ReadOnlySpan<NativeViewEntry> NativeViews => _nativeViews.AsSpan(0, _nativeViewCount);

    /// <summary>
    /// Gets the holes the opacity groups have for the native views in them, which a group's <see cref="GroupRecord"/> points into.
    /// </summary>
    internal ReadOnlySpan<NativeViewHole> Holes => _holes.AsSpan(0, _holeCount);

    /// <summary>
    /// Gets a value indicating whether a native view was written since the last <see cref="Reset"/>.
    /// </summary>
    internal bool HasNativeViews => _nativeViewCount > 0;

    // What was written that is no command and that keeps the scopes around it in the list: the hit regions and the native views.
    private int Placed => _hitCount + _nativeViewCount;

    /// <summary>
    /// Appends the place of a native view: a rectangle given in logical pixels, whose edges are on the pixels where
    /// <see cref="FillRect(float, float, float, float, Color)"/> puts them. The transforms, the clips, and the opacities around it apply
    /// to it as to an image; a clip that cuts out does not (design §5.0.6).
    /// </summary>
    /// <param name="view">The part, which one place of the window shows at a time.</param>
    /// <param name="x">The left edge, in logical pixels.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="node">The node that takes the pointer over the part, where the part is seen (<see cref="HitTestAt"/>); none for a part
    /// the pointer passes, and inside a subtree that takes no pointer.</param>
    internal void NativeView(INativeView view, float x, float y, float width, float height, NodeHandle node = default)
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
        _nativeViews[_nativeViewCount++] = new NativeViewEntry(view, edges.X, edges.Y, edges.Z - edges.X, edges.W - edges.Y, _state, _clipLayer)
        {
            Node = HitsSuppressed ? default : node,
        };
    }

    /// <summary>
    /// Finds the place of the part a node shows, and what takes a point of the window into the part's box.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="toBox">Takes a point of the window's client area (physical pixels) to the box's physical pixels before the transforms
    /// around it, from its top left.</param>
    /// <returns>The part; <see langword="null"/> when the list has none of the node, or a transform flattens it.</returns>
    internal INativeView? FindNativeView(NodeHandle node, out Matrix3x2 toBox)
    {
        for (int i = _nativeViewCount - 1; i >= 0; i--)
        {
            ref readonly NativeViewEntry entry = ref _nativeViews![i];
            if (entry.Node != node)
            {
                continue;
            }

            Matrix3x2 inverse = Matrix3x2.Identity;
            if (entry.State >= 0 && !Matrix3x2.Invert(_scopes!.States[entry.State].Transform, out inverse))
            {
                break;
            }

            toBox = inverse * Matrix3x2.CreateTranslation(-entry.Left, -entry.Top);
            return entry.View;
        }

        toBox = default;
        return null;
    }

    // The node of the front-most part seen at a point; none when no part that takes the pointer is there. The compositor shows a part
    // over the list's whole picture, so a clip that cuts out does not hide it, and a part with no opacity is not seen.
    private NodeHandle NativeViewAt(Vector2 point)
    {
        for (int i = _nativeViewCount - 1; i >= 0; i--)
        {
            ref readonly NativeViewEntry entry = ref _nativeViews![i];
            if (entry.Node.IsNone || entry.Opacity <= 0)
            {
                continue;
            }

            var box = new HitTestEntry(
                entry.Node,
                entry.Left,
                entry.Top,
                entry.Left + entry.Width,
                entry.Top + entry.Height,
                default,
                entry.State,
                entry.Group,
                HitTestEntry.NativeView
            );
            if (Holds(box, point))
            {
                return entry.Node;
            }
        }

        return default;
    }

    // The parts are let go, so that a list drawn without them keeps none alive.
    private void ResetNativeViews()
    {
        _nativeViews.AsSpan(0, _nativeViewCount).Clear();
        _nativeViewCount = 0;
        _holeCount = 0;
    }

    // An opacity group that ends gives its opacity to the native views in it. With V the view, P what the group draws behind it, v the
    // view's opacity inside the group, B what is behind the group, and a the group's opacity, the group drawn as one is
    //
    //     a (v V + (1 - v) P) + (1 - a) B.
    //
    // The compositor draws the view, at opacity a v, over the window's picture. The two are the same when the picture is
    //
    //     (a (1 - v) P + (1 - a) B) / (1 - a v),
    //
    // which is the group's layer, blended at a, once (1 - v) / (1 - a v) of the layer is left in the view's place: the rest is the
    // hole's Cut. A view that is not opaque has no such picture, and keeps what the group draws behind it.
    private void FadeNativeViews(ref GroupRecord record, in GroupFrame frame)
    {
        float alpha = record.Alpha;
        record.HoleStart = _holeCount;
        for (int i = frame.NativeViews; i < _nativeViewCount; i++)
        {
            ref NativeViewEntry entry = ref _nativeViews![i];
            float inside = entry.Opacity;
            entry = entry with { Opacity = alpha * inside };
            if (!entry.View.IsOpaque || alpha == 0 || inside == 0 || !IsOverChildren(entry, frame))
            {
                continue;
            }

            if (_holeCount == _holes.Length)
            {
                Array.Resize(ref _holes, Math.Max(4, _holes.Length * 2));
                GrowthCount++;
            }

            _holes[_holeCount++] = new NativeViewHole(i, 1 - ((1 - inside) / (1 - (alpha * inside))));
        }

        record.HoleCount = _holeCount - record.HoleStart;
        record.Layer |= record.HoleCount > 0;
    }

    // Whether a native view may lie over something its group draws. The place of a text is known only once its glyphs are resolved.
    private bool IsOverChildren(in NativeViewEntry entry, in GroupFrame frame)
    {
        if (frame.Text)
        {
            return true;
        }

        Vector4 bounds = new(entry.Left, entry.Top, entry.Left + entry.Width, entry.Top + entry.Height);
        if (entry.State >= 0)
        {
            StateRecord state = _scopes!.States[entry.State];
            bounds = Intersection(Bounds(state.Transform, bounds), state.Bounds);
        }

        bounds = Intersection(bounds, new Vector4(frame.Left, frame.Top, frame.Right, frame.Bottom));
        return bounds.Z > bounds.X && bounds.W > bounds.Y;
    }
}
