using System.Numerics;

namespace XylemUI;

// The hit regions of the frame (design §5.0, "Hit regions and DrawingContext"; §7, "Hit testing"; row R4e).
public sealed partial class DisplayList
{
    // In physical pixels: how far from 0 the edges of the regions may be for a region to be dropped by its edges alone, and how far past
    // an edge the point is then. With edges up to Near, the steps of IsOutsideRectangle and those that move the point by Clear round by
    // less than 2 pixels together, or by less than the point's own distance where it is farther out than Near, so a point Clear past an
    // edge is outside by that rule too (design §5.0, "Hit testing"; row HT1).
    private const float Near = 4_194_304;
    private const float Clear = 4;

    // The hit regions of the frame, made with the first one, and how many are written; the innermost clip's layer open now.
    private HitTestEntry[] _hitEntries = [];
    private int _hitCount;
    private int _clipLayer = -1;

    // Whether every edge of the hit regions is at most Near from 0, which one that is not a number is not.
    private bool _hitsAreNear = true;

    /// <summary>
    /// Gets the hit regions written since the last <see cref="Reset"/>, the front-most last.
    /// </summary>
    internal ReadOnlySpan<HitTestEntry> HitEntries => _hitEntries.AsSpan(0, _hitCount);

    /// <summary>
    /// Gets or sets the build of the window's frames that wrote the list (<see cref="WindowFrames.Builds"/>); 0 before the first. A
    /// node's hit region index is valid in the list of its build (<see cref="NodeInput.HitBuild"/>).
    /// </summary>
    internal int Build { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether no hit region is written: a draw function inside a subtree that takes
    /// no pointer (design §7.3, "Passing the pointer").
    /// </summary>
    internal bool HitsSuppressed { get; set; }

    /// <summary>
    /// Appends the hit region of a node: a rectangle, given in logical pixels, with rounded corners, in the clips and the transform
    /// open now. Its edges are put where a command's are, and it is tested with the distance the renderer draws with, so a point
    /// hits it where a shape of the same rectangle covers half a pixel or more.
    /// </summary>
    /// <param name="node">The node the region belongs to.</param>
    /// <param name="x">The left edge, in logical pixels.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="radii">The radius of each corner; when the two on a side sum past it, all are scaled down as CSS does.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An edge is not a number, or the width, the height, or a radius is negative or not a number.
    /// </exception>
    internal void HitRegion(NodeHandle node, float x, float y, float width, float height, in CornerRadii radii)
    {
        if (BadEdge(x, y, width, height) is { } name)
        {
            throw new ArgumentOutOfRangeException(name, "The hit region's edges are numbers and its width and height are at or above 0.");
        }

        if (HitsSuppressed)
        {
            return;
        }

        CheckRadius(radii.TopLeft, nameof(radii));
        CheckRadius(radii.TopRight, nameof(radii));
        CheckRadius(radii.BottomRight, nameof(radii));
        CheckRadius(radii.BottomLeft, nameof(radii));
        if (_hitCount == _hitEntries.Length)
        {
            Array.Resize(ref _hitEntries, Math.Max(16, _hitEntries.Length * 2));
            GrowthCount++;
        }

        Vector4 edges = Edges(x, y, width, height);
        _hitsAreNear &= Vector4.LessThanOrEqualAll(Vector4.Abs(edges), new Vector4(Near));
        _hitEntries[_hitCount++] = new HitTestEntry(
            node,
            edges.X,
            edges.Y,
            edges.Z,
            edges.W,
            Scaled(Fitted(radii, width, height), Scale),
            _state,
            _clipLayer
        );
    }

    /// <summary>
    /// Returns the front-most node whose hit region holds a pixel of the window, tested at the pixel's center, where the renderer
    /// takes the pixel's coverage (see <see cref="HitTestAt"/>).
    /// </summary>
    /// <param name="x">The pixel's column, in the window's client coordinates (physical pixels), as Win32 gives it: the pixel's left
    /// edge. Dividing by the scale and multiplying again could round it apart from the pixels drawn (design §5.0, "Hit regions and
    /// DrawingContext").</param>
    /// <param name="y">The pixel's row: its top edge.</param>
    /// <returns>The node, or <see langword="default"/> when no region holds the pixel.</returns>
    /// <remarks>
    /// An integer coordinate names a pixel's top-left corner. Tested as it is, the point on the right or bottom edge of a region
    /// would hit the pixel past the region, which is not drawn; the center is where the pixel is drawn or not (PR #277's review).
    /// </remarks>
    internal NodeHandle HitTest(int x, int y) => HitTestAt(new Vector2(x + 0.5f, y + 0.5f));

    /// <summary>
    /// Returns the front-most node whose hit region holds a point: inside the region's rounded rectangle, the rectangle of its
    /// state's clips, each of its rounded clips, and those of the clips' layers around it, by the distance the renderer draws with. A
    /// native view is over the list's whole picture, so the views are tested before every region (design §5.0.6, "ポインタ").
    /// </summary>
    /// <param name="physicalPoint">The point, in physical pixels of the window's client area.</param>
    /// <returns>The node, or <see langword="default"/> when no region holds the point.</returns>
    internal NodeHandle HitTestAt(Vector2 physicalPoint)
    {
        if (_nativeViewCount > 0)
        {
            NodeHandle view = NativeViewAt(physicalPoint);
            if (!view.IsNone)
            {
                return view;
            }
        }

        // With one coordinate that is not a number, the other could still be past an edge, where the whole rule finds no distance.
        bool near = _hitsAreNear && !float.IsNaN(physicalPoint.X) && !float.IsNaN(physicalPoint.Y);
        float left = physicalPoint.X + Clear;
        float top = physicalPoint.Y + Clear;
        float right = physicalPoint.X - Clear;
        float bottom = physicalPoint.Y - Clear;
        ReadOnlySpan<HitTestEntry> entries = HitEntries;
        for (int i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly HitTestEntry entry = ref entries[i];
            if (
                near
                && (entry.Left > left || entry.Right < right || entry.Top > top || entry.Bottom < bottom)
                && (entry.State < 0 || _scopes!.States[entry.State].Transform.IsIdentity)
            )
            {
                continue;
            }

            if (Holds(entry, physicalPoint))
            {
                return entry.Node;
            }
        }

        return default;
    }

    /// <summary>
    /// Finds every node whose hit region holds a point, as <see cref="HitTestAt"/> finds the front one.
    /// </summary>
    /// <param name="physicalPoint">The point, in physical pixels of the window's client area.</param>
    /// <param name="into">Takes the nodes, the front one first.</param>
    internal void HitTestAll(Vector2 physicalPoint, List<NodeHandle> into)
    {
        ReadOnlySpan<HitTestEntry> entries = HitEntries;
        for (int i = entries.Length - 1; i >= 0; i--)
        {
            if (Holds(entries[i], physicalPoint))
            {
                into.Add(entries[i].Node);
            }
        }
    }

    /// <summary>
    /// Takes out the hit regions of some nodes.
    /// </summary>
    /// <param name="from">The index of the first region to look at.</param>
    /// <param name="keeps">Returns whether a node's region stays.</param>
    internal void KeepHits(int from, Func<NodeHandle, bool> keeps)
    {
        int kept = from;
        for (int i = from; i < _hitCount; i++)
        {
            if (keeps(_hitEntries[i].Node))
            {
                _hitEntries[kept++] = _hitEntries[i];
            }
        }

        _hitCount = kept;
    }

    /// <summary>
    /// Returns a point of the window in a hit region's coordinates: moved back through the region's state's transform, from the
    /// region's top left, in physical pixels. Inside a transform that flattens the plane the result is not a number.
    /// </summary>
    /// <param name="index">The region's index in <see cref="HitEntries"/>.</param>
    /// <param name="physicalPoint">The point, in physical pixels of the window's client area.</param>
    /// <returns>The point from the region's top left, before its transforms, in physical pixels.</returns>
    internal Vector2 PointInRegion(int index, Vector2 physicalPoint)
    {
        ref readonly HitTestEntry entry = ref _hitEntries[index];
        Vector2 local = physicalPoint;
        if (entry.State >= 0)
        {
            Matrix3x2 transform = _scopes!.States[entry.State].Transform;
            if (!transform.IsIdentity)
            {
                local = Matrix3x2.Invert(transform, out Matrix3x2 inverse) ? Vector2.Transform(physicalPoint, inverse) : new Vector2(float.NaN);
            }
        }

        return local - new Vector2(entry.Left, entry.Top);
    }

    // The name of the first argument of a rectangle that is not a number or, for a size, is negative; null when all are good.
    private static string? BadEdge(float x, float y, float width, float height) =>
        !float.IsFinite(x) ? nameof(x)
        : !float.IsFinite(y) ? nameof(y)
        : !float.IsFinite(width) || width < 0 ? nameof(width)
        : !float.IsFinite(height) || height < 0 ? nameof(height)
        : null;

    // The rectangle is tried first: a point outside it misses whatever the region's corners and clips are, so a point of a window reads
    // the radii and the clips of only the few regions whose rectangle holds it (row HT1).
    private bool Holds(in HitTestEntry entry, Vector2 point)
    {
        if (entry.State < 0)
        {
            return !IsOutsideRectangle(entry, point) && HoldsInside(entry, point, point);
        }

        // A transform that flattens the plane has no inverse, and nothing inside it is seen (row R4d).
        Vector2 local = point;
        ref readonly Matrix3x2 transform = ref _scopes!.States[entry.State].Transform;
        if (!transform.IsIdentity)
        {
            if (!Matrix3x2.Invert(transform, out Matrix3x2 inverse))
            {
                return false;
            }

            local = Vector2.Transform(point, inverse);
        }

        return !IsOutsideRectangle(entry, local) && HoldsInside(entry, point, local);
    }

    // The part of RoundedRectDistance that is the same for every radius, with the same steps in the same order, so that a point on an
    // edge, or one that is not a number, falls on the same side: the corners' arcs only make the distance greater. MathF.Max gives a
    // value that is not a number when either is, which is not outside, as with the whole distance.
    private static bool IsOutsideRectangle(in HitTestEntry entry, Vector2 point)
    {
        float halfWidth = (entry.Right - entry.Left) * 0.5f;
        float halfHeight = (entry.Bottom - entry.Top) * 0.5f;
        float pastX = MathF.Abs(point.X - (entry.Left + halfWidth)) - halfWidth;
        float pastY = MathF.Abs(point.Y - (entry.Top + halfHeight)) - halfHeight;
        return MathF.Max(pastX, pastY) > 0;
    }

    // The rest of the test of a region whose rectangle holds the point: its corners' arcs, its state's clips, and those of the clips'
    // layers around it. A native view is not cut by the clips that cut out, and by a clip to a path only to the box around it, as the
    // compositor shows it. The entry tells this, since a fifth argument made Holds call here in the place of a jump: a test of 1,000
    // regions in a clip took 1.6 % longer on an Intel N100 (#2404).
    private bool HoldsInside(in HitTestEntry entry, Vector2 point, Vector2 local)
    {
        bool cuts = entry.Path != HitTestEntry.NativeView;
        if (
            entry.Radii != default
            && RoundedRectDistance(local, entry.Left, entry.Top, entry.Right - entry.Left, entry.Bottom - entry.Top, entry.Radii) > 0
        )
        {
            return false;
        }

        if (entry.State >= 0 && !InClips(_scopes!.States[entry.State], point, cuts))
        {
            return false;
        }

        if (entry.Path >= 0 && !HoldsPath(entry.Path, local))
        {
            return false;
        }

        // A clip's layer draws its children with its own clip alone; the clips around it are applied when it is composited.
        for (int group = entry.Group; group >= 0; group = _scopes!.Records[group].ClipLayer)
        {
            ref readonly GroupRecord layer = ref _scopes!.Records[group];
            if (layer.State >= 0 && !InClips(_scopes.States[layer.State], point, cuts))
            {
                return false;
            }

            if (cuts && layer.Path >= 0 && !InClipPath(layer, point))
            {
                return false;
            }
        }

        return true;
    }

    // Whether a physical point is inside a state's rectangle and each of its rounded clips, and outside each of its clips that cut
    // out, each taken in its own coordinates, as the renderer's BeginState covers half a pixel or more. A point on the edge of a clip
    // that cuts out, at distance 0, is covered by half and hits, as on a rounded clip's edge.
    private bool InClips(in StateRecord state, Vector2 point, bool cuts)
    {
        Vector4 rect = state.ClipRect;
        if (MathF.Max(MathF.Max(rect.X - point.X, point.X - rect.Z), MathF.Max(rect.Y - point.Y, point.Y - rect.W)) > 0)
        {
            return false;
        }

        foreach (ClipCommand clip in _scopes!.Clips.AsSpan(state.ClipStart, state.ClipCount))
        {
            float distance = RoundedRectDistance(Vector2.Transform(point, clip.Inverse), clip.X, clip.Y, clip.Width, clip.Height, clip.Radii);
            if (clip.Outside ? cuts && distance < 0 : distance > 0)
            {
                return false;
            }
        }

        return true;
    }

    // The signed distance to a rounded rectangle whose radii were scaled as CSS's: QuadShaders' RoundedRectDistance, the formula the
    // renderer draws shapes and clips with, so that a point hits where a shape covers half a pixel or more (distance at or below 0).
    private static float RoundedRectDistance(Vector2 p, float x, float y, float width, float height, in CornerRadii radii)
    {
        Vector2 halfSize = new(width * 0.5f, height * 0.5f);
        Vector2 fromCenter = p - (new Vector2(x, y) + halfSize);
        Vector2 edge = Vector2.Abs(fromCenter) - halfSize;
        Vector2 topLeft = -fromCenter - halfSize + new Vector2(radii.TopLeft);
        Vector2 bottomRight = fromCenter - halfSize + new Vector2(radii.BottomRight);
        bool falling = (topLeft.X > 0 && topLeft.Y > 0) || (bottomRight.X > 0 && bottomRight.Y > 0);
        Vector2 first = falling ? topLeft : new Vector2(fromCenter.X, -fromCenter.Y) - halfSize + new Vector2(radii.TopRight);
        Vector2 second = falling ? bottomRight : new Vector2(-fromCenter.X, fromCenter.Y) - halfSize + new Vector2(radii.BottomLeft);
        float d = CornerArc(MathF.Max(edge.X, edge.Y), first, falling ? radii.TopLeft : radii.TopRight);
        return CornerArc(d, second, falling ? radii.BottomRight : radii.BottomLeft);
    }

    private static float CornerArc(float d, Vector2 q, float radius) => q.X > 0 && q.Y > 0 && radius > 0 ? MathF.Max(d, q.Length() - radius) : d;
}
