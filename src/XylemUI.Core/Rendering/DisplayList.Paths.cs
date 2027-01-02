using System.Numerics;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

// The paths of the frame, drawn and hit (design §5.0, "The API of paths"; row R5).
public sealed partial class DisplayList
{
    private PathRecord[] _paths = [];
    private PathRecord[] _hitPaths = [];
    private PathVerb[] _pathVerbs = [];
    private Vector2[] _pathPoints = [];
    private PathShadowRecord[] _pathShadows = [];
    private int _usedPaths;
    private int _usedPathShadows;
    private int _usedHitPaths;
    private int _usedVerbs;
    private int _usedPoints;

    // The lines of a hit region's path that was written again after the frame; and the builder and the shapes of the lines, the ellipses,
    // and the arcs that are drawn as paths, from their centers: the same in the next frame, they are not computed again.
    private PathLines? _staleLines;
    private PathBuilder? _curveBuilder;
    private KeptShapes<CurveShape>? _curves;
    private WaveShapes? _waves;

    // The shape of a shadow that is drawn everywhere, also under what casts it.
    private PathGeometry? _nothing;

    /// <summary>
    /// Gets the record of each path command.
    /// </summary>
    internal ReadOnlySpan<PathRecord> Paths => _paths.AsSpan(0, _usedPaths);

    /// <summary>
    /// Gets the records of the path commands, for <see cref="PathCellBuilder"/> to give them their cells.
    /// </summary>
    internal Span<PathRecord> PathsToPrepare => _paths.AsSpan(0, _usedPaths);

    /// <summary>
    /// Gets the record of each path's shadow, whose paths are two of <see cref="Paths"/>.
    /// </summary>
    internal ReadOnlySpan<PathShadowRecord> PathShadows => _pathShadows.AsSpan(0, _usedPathShadows);

    /// <summary>
    /// Gets the shapes of the wavy lines under the list's text. They are the list's own, since a popup's list is built without the
    /// window's, which is drawn again as it is: a shape one list lets go is written over, and must not be another's.
    /// </summary>
    internal WaveShapes Waves => _waves ??= new WaveShapes();

    /// <summary>
    /// Appends the inside of a path, given in logical pixels (design §5.0, "The API of paths"). Its edges are not put on pixels. An empty
    /// path draws nothing.
    /// </summary>
    /// <param name="path">The path. One that is written again is drawn as it is now.</param>
    /// <param name="fill">The paint; a gradient's fractions are of the box around the path.</param>
    public void FillPath(PathGeometry path, in Paint fill)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.TryGetBounds(out Vector2 low, out Vector2 high) && low.X < high.X && low.Y < high.Y)
        {
            AppendPath(path, fill, default, isStroke: false, low, high, 0);
        }
    }

    /// <summary>
    /// Appends the inside of a path for large text (row T3), whose gradient is over the box given to the text and whose edges are not
    /// smooth when the system's text is not.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="fill">The paint; a gradient's fractions are of <paramref name="box"/>.</param>
    /// <param name="box">The gradient's box, in logical pixels.</param>
    /// <param name="isAliased">Whether a pixel is painted whole when its center is inside the path, and not at all when it is not.</param>
    internal void FillPath(PathGeometry path, in Paint fill, in Rect box, bool isAliased)
    {
        int used = _usedPaths;
        FillPath(path, fill);
        if (_usedPaths > used)
        {
            ref PathRecord record = ref _paths[used];
            record.IsAliased = isAliased;
            Vector2 start = (new Vector2(box.X, box.Y) * Scale) + _shift;
            record.Box = new Vector4(start, box.Width * Scale, box.Height * Scale);
        }
    }

    /// <summary>
    /// Appends a line along the middle of a path, given in logical pixels (design §5.0, "The API of paths"). It is one shape: where it
    /// crosses itself, a translucent paint is not darker. A width of 0 draws nothing.
    /// </summary>
    /// <param name="path">The path. One that is written again is drawn as it is now.</param>
    /// <param name="stroke">
    /// How the line is drawn; its dashes start again with each contour, and a gradient's fractions are of the box around the path grown by
    /// half the width.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The width is negative or not a finite number, or the miter limit is less than 1 or not a finite number.
    /// </exception>
    /// <exception cref="ArgumentException">A length of the dashes is negative or not a finite number, or all are 0.</exception>
    public void DrawPath(PathGeometry path, in Stroke stroke)
    {
        ArgumentNullException.ThrowIfNull(path);
        StrokeValues.Check(stroke, nameof(stroke));
        if (stroke.Width > 0 && path.TryGetBounds(out Vector2 low, out Vector2 high))
        {
            AppendPath(path, stroke.Paint, stroke, isStroke: true, low, high, stroke.Width / 2);
        }
    }

    /// <summary>
    /// Appends the shadow of the inside of a path, given in logical pixels (design §5.0, "How the shadow of a path is drawn"). It is not drawn
    /// inside the shape, so it does not show through a translucent fill. Write it before the shape. A turn or a stretch of the transform turns
    /// and stretches the offset and the blur too. An empty path has no shadow, and none is drawn when there is no memory for the layers it is
    /// blurred in.
    /// </summary>
    /// <param name="path">The path. One that is written again casts the shadow it has now.</param>
    /// <param name="shadow">The shadow.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The blur is negative or not a finite number, or the offset is not finite.
    /// </exception>
    public void DrawShadow(PathGeometry path, in PathShadow shadow)
    {
        ArgumentNullException.ThrowIfNull(path);
        CheckShadow(shadow);
        if (path.TryGetBounds(out Vector2 low, out Vector2 high) && low.X < high.X && low.Y < high.Y)
        {
            AppendShadow(path, default, isStroke: false, low, high, shadow);
        }
    }

    /// <summary>
    /// Appends the shadow of a line along the middle of a path, given in logical pixels: of a wavy line under text. It is drawn under the line
    /// too, as the shadow of a glyph is, so it shows through a translucent one.
    /// </summary>
    /// <param name="path">The path. One that is written again casts the shadow it has now.</param>
    /// <param name="stroke">How the line is drawn. Its paint is not used, and a width of 0 has no shadow.</param>
    /// <param name="shadow">The shadow.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The blur is negative or not a finite number, the offset is not finite, or the width or the miter limit is not one
    /// <see cref="DrawPath(PathGeometry, in Stroke)"/> takes.
    /// </exception>
    /// <exception cref="ArgumentException">A length of the dashes is negative or not a finite number, or all are 0.</exception>
    internal void DrawShadow(PathGeometry path, in Stroke stroke, in PathShadow shadow)
    {
        ArgumentNullException.ThrowIfNull(path);
        StrokeValues.Check(stroke, nameof(stroke));
        CheckShadow(shadow);
        if (stroke.Width > 0 && path.TryGetBounds(out Vector2 low, out Vector2 high))
        {
            var reach = new Vector2(StrokeValues.Reach(stroke));
            AppendShadow(path, stroke, isStroke: true, low - reach, high + reach, shadow);
        }
    }

    /// <summary>
    /// Starts a clip to a path: the commands written until the matching <see cref="Pop"/> draw only inside the path, given in logical pixels
    /// in the coordinates of the transform open now, and inside the clips around it (design §5.0, "The clip to a path", row R5). They are
    /// drawn into a layer, which is cut to the path as one, so that nothing under two of them shows at an edge; text in it is in grayscale.
    /// When there is no memory for the layer, they are cut to the box around the path instead. An empty path shows nothing. A scope with no
    /// command is left out. For a rectangle, or one with rounded corners, <see cref="PushClip(float, float, float, float, in CornerRadii)"/>
    /// takes no layer.
    /// </summary>
    /// <param name="path">The path, whose <see cref="PathGeometry.FillRule"/> says what is inside. One that is written again cuts as it is
    /// now.</param>
    public void PushClip(PathGeometry path)
    {
        ArgumentNullException.ThrowIfNull(path);
        PushClip(path, Vector2.Zero, 1);
    }

    /// <summary>
    /// Starts a clip to a path from another origin, with an opacity its layer takes as it is composited: a node's, whose opacity needs no
    /// layer of its own then.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="origin">Where the path's origin is, in logical pixels.</param>
    /// <param name="alpha">The opacity, more than 0.</param>
    internal void PushClip(PathGeometry path, Vector2 origin, float alpha)
    {
        ScopeStreams scopes = _scopes ??= new ScopeStreams();
        Matrix3x2 physical = Physical;
        Vector4 rect = Vector4.Zero;
        bool layered = path.TryGetBounds(out Vector2 low, out Vector2 high) && low.X < high.X && low.Y < high.Y && physical.GetDeterminant() != 0;
        if (layered)
        {
            // The box, on whole pixels outward, so that it cuts none of the edge's antialiasing. The clips around stay in the state: they
            // are left out inside the layer, whose composite takes them, and hold when no layer could be made.
            Vector2 shift = _shift + (origin * Scale);
            Vector2 from = (low * Scale) + shift;
            Vector2 to = (high * Scale) + shift;
            var box = new Vector4(from, to.X, to.Y);
            box = _transformed ? Bounds(physical, box) : box;
            box = new Vector4(MathF.Floor(box.X), MathF.Floor(box.Y), MathF.Ceiling(box.Z), MathF.Ceiling(box.W));
            rect = Intersection(_clipRect, box);
            PushGroup(alpha, clip: true);
            scopes.Records[_groupRecords - 1].Path = _usedPaths;
            GrowthCount += Room(ref _paths, _usedPaths, 1);
            PathRecord record = RecordOf(path, default, isStroke: false, low, high);
            record.Offset = shift;
            _paths[_usedPaths++] = record;
        }

        Span<ClipCommand> clips = stackalloc ClipCommand[MaxRoundedClips];
        int count = CopyClips(clips);
        ref StateFrame frame = ref PushStateFrame(scopes);
        frame.Layered = layered;
        _clipRect = rect;
        WriteState(ref frame, scopes, physical, clips[..count]);
        UpdateMode();
    }

    /// <summary>
    /// Appends the hit region of a node: the inside of a path, given in logical pixels, in the clips and the transform open now. A point
    /// on an edge hits, and one in a hole of the path does not.
    /// </summary>
    /// <param name="node">The node the region belongs to.</param>
    /// <param name="path">The path. One that is written again is hit as it is now.</param>
    internal void HitRegion(NodeHandle node, PathGeometry path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!HitsSuppressed && path.TryGetBounds(out Vector2 low, out Vector2 high))
        {
            AppendHit(node, path, default, isStroke: false, low, high);
        }
    }

    /// <summary>
    /// Appends the hit region of a node: a line along a path, given in logical pixels, in the clips and the transform open now. The spaces
    /// between its dashes do not hit.
    /// </summary>
    /// <param name="node">The node the region belongs to.</param>
    /// <param name="path">The path. One that is written again is hit as it is now.</param>
    /// <param name="stroke">The line. For a thin line that is easy to press, pass a wider one than is drawn.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The width is negative or not a finite number, or the miter limit is less than 1 or not a finite number.
    /// </exception>
    /// <exception cref="ArgumentException">A length of the dashes is negative or not a finite number, or all are 0.</exception>
    internal void HitRegion(NodeHandle node, PathGeometry path, in Stroke stroke)
    {
        ArgumentNullException.ThrowIfNull(path);
        StrokeValues.Check(stroke, nameof(stroke));
        if (!HitsSuppressed && stroke.Width > 0 && path.TryGetBounds(out Vector2 low, out Vector2 high))
        {
            var reach = new Vector2(StrokeValues.Reach(stroke));
            AppendHit(node, path, stroke, isStroke: true, low - reach, high + reach);
        }
    }

    /// <summary>
    /// Returns the commands and points of a record's path, as they were when the record was written.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="verbs">The commands.</param>
    /// <param name="points">The points.</param>
    internal void GetPath(in PathRecord record, out ReadOnlySpan<PathVerb> verbs, out ReadOnlySpan<Vector2> points)
    {
        bool isCopy = record.VerbStart >= 0;
        verbs = isCopy ? _pathVerbs.AsSpan(record.VerbStart, record.VerbCount) : record.Path.Verbs;
        points = isCopy ? _pathPoints.AsSpan(record.PointStart, record.PointCount) : record.Path.Points;
    }

    private static Vector4 Around(Vector2 low, Vector2 high) => new(low.X, low.Y, high.X - low.X, high.Y - low.Y);

    private static int Room<T>(ref T[] items, int used, int more)
    {
        if (items.Length < used + more)
        {
            Array.Resize(ref items, Math.Max(Math.Max(16, items.Length * 2), used + more));
            return 1;
        }

        return 0;
    }

    private static void CheckShadow(in PathShadow shadow)
    {
        if (!(shadow.BlurRadius >= 0) || !float.IsFinite(shadow.BlurRadius))
        {
            throw new ArgumentOutOfRangeException(nameof(shadow), shadow.BlurRadius, "The blur is negative or not a finite number.");
        }

        if (!float.IsFinite(shadow.Offset.X) || !float.IsFinite(shadow.Offset.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(shadow), shadow.Offset, "The offset is not finite.");
        }
    }

    private void AppendShadow(PathGeometry path, in Stroke stroke, bool isStroke, Vector2 low, Vector2 high, in PathShadow shadow)
    {
        if (shadow.Color.A == 0)
        {
            return;
        }

        if (CommandCount == _commands.Length)
        {
            Grow();
        }

        _commands[CommandCount++] = CommandTag.PathShadow;
        _colors[_usedColors++] = shadow.Color.Packed;
        _shapeStreams ??= new ShapeStreams();
        float sigma = shadow.BlurRadius * 0.5f * Scale;
        var blur = PathBlur.Of(sigma, _transform);

        // The picture that is blurred has larger pixels the wider the blur is, and its shape's cells are made for them.
        PathRecord cast = RecordOf(path, stroke, isStroke, low, high);
        PathRecord shape = isStroke ? RecordOf(_nothing ??= new PathBuilder().Build(), default, isStroke: false, default, default) : cast;
        cast.Offset += shadow.Offset * Scale;
        cast.Span /= blur.Step;
        cast.LongSpan /= blur.Step;
        shape.IsCutOut = true;
        shape.Shadow = _usedPathShadows;
        cast.IsCast = true;
        GrowthCount += Room(ref _paths, _usedPaths, 2) + Room(ref _pathShadows, _usedPathShadows, 1);
        _paths[_usedPaths++] = shape;
        _paths[_usedPaths++] = cast;

        // With the pixel an edge is smoothed over.
        var reach = new Vector2((3 * sigma) + 1);
        Vector2 from = (low * Scale) + cast.Offset - reach;
        Vector2 to = (high * Scale) + cast.Offset + reach;
        _pathShadows[_usedPathShadows++] = new PathShadowRecord(blur, from, to);
        if (_opacityDepth > 0)
        {
            AccumulateLocal(from.X, from.Y, to.X, to.Y);
        }
    }

    private void AppendPath(PathGeometry path, in Paint paint, in Stroke stroke, bool isStroke, Vector2 low, Vector2 high, float half)
    {
        if (CommandCount == _commands.Length)
        {
            Grow();
        }

        _commands[CommandCount++] = CommandTag.Path;
        _colors[_usedColors++] = paint.Color.Packed;
        _shapeStreams ??= new ShapeStreams();
        var reach = new Vector2(isStroke ? StrokeValues.Reach(stroke) : 0);
        PathRecord record = RecordOf(path, stroke, isStroke, low - reach, high + reach);
        record.Brush = BrushIndex(paint.Gradient);
        Vector2 start = ((low - new Vector2(half)) * Scale) + _shift;
        record.Box = Around(start, ((high + new Vector2(half)) * Scale) + _shift);
        GrowthCount += Room(ref _paths, _usedPaths, 1);
        _paths[_usedPaths++] = record;
        if (_opacityDepth > 0)
        {
            // With the pixel an edge is smoothed over.
            Vector2 from = (record.Low * Scale) + _shift - Vector2.One;
            Vector2 to = (record.High * Scale) + _shift + Vector2.One;
            AccumulateLocal(from.X, from.Y, to.X, to.Y);
        }
    }

    private void AppendHit(NodeHandle node, PathGeometry path, in Stroke stroke, bool isStroke, Vector2 low, Vector2 high)
    {
        GrowthCount += Room(ref _hitPaths, _usedHitPaths, 1);
        _hitPaths[_usedHitPaths++] = RecordOf(path, stroke, isStroke, low, high);
        GrowthCount += Room(ref _hitEntries, _hitCount, 1);
        Vector2 from = (low * Scale) + _shift;
        Vector2 to = (high * Scale) + _shift;
        _hitsAreNear &= Vector4.LessThanOrEqualAll(Vector4.Abs(new Vector4(from, to.X, to.Y)), new Vector4(Near));
        _hitEntries[_hitCount++] = new HitTestEntry(node, from.X, from.Y, to.X, to.Y, default, _state, _clipLayer, _usedHitPaths - 1);
    }

    private PathRecord RecordOf(PathGeometry path, in Stroke stroke, bool isStroke, Vector2 low, Vector2 high)
    {
        float across = new Vector2(_transform.M11, _transform.M12).Length();
        float down = new Vector2(_transform.M21, _transform.M22).Length();
        var record = new PathRecord
        {
            Path = path,
            Version = path.Version,
            VerbStart = -1,
            FillRule = path.FillRule,
            IsStroke = isStroke,
            Stroke = stroke,
            Brush = -1,
            Low = low,
            High = high,
            Offset = _shift,
            Span = _transform.GetDeterminant() == 0 ? 0 : MathF.Max(MathF.Min(across, down), MathF.Sqrt(across * down) / 2),
            LongSpan = MathF.Max(across, down),
            Transform = Physical,
        };
        if (path.IsRewritable)
        {
            ReadOnlySpan<PathVerb> verbs = path.Verbs;
            ReadOnlySpan<Vector2> points = path.Points;
            GrowthCount += Room(ref _pathVerbs, _usedVerbs, verbs.Length) + Room(ref _pathPoints, _usedPoints, points.Length);
            verbs.CopyTo(_pathVerbs.AsSpan(_usedVerbs));
            points.CopyTo(_pathPoints.AsSpan(_usedPoints));
            record.VerbStart = _usedVerbs;
            record.VerbCount = verbs.Length;
            record.PointStart = _usedPoints;
            record.PointCount = points.Length;
            _usedVerbs += verbs.Length;
            _usedPoints += points.Length;
        }

        return record;
    }

    // Whether a hit region's path holds a point given in the commands' coordinates, which is inside the region's box.
    private bool HoldsPath(int index, Vector2 point)
    {
        return HoldsPath(_hitPaths[index], point);
    }

    private bool HoldsPath(in PathRecord record, Vector2 point)
    {
        Vector2 local = (point - record.Offset) / Scale;
        if (record.Path.Version == record.Version)
        {
            return record.IsStroke ? record.Path.StrokeContains(local, record.Stroke) : record.Path.FillContains(local);
        }

        GetPath(record, out ReadOnlySpan<PathVerb> verbs, out ReadOnlySpan<Vector2> points);
        PathLines lines = _staleLines ??= new PathLines();
        lines.Set(verbs, points, record.Version);
        return record.IsStroke
            ? StrokeOutline<PathWinding>.Write(lines, points, record.Stroke, new PathWinding(local)).IsInside(FillRule.NonZero)
            : lines.FillContains(local, record.FillRule);
    }

    // Whether a physical point is inside the path a clip's layer is cut to. The path is the one asked for, though a layer that could not be
    // made is cut to the box around it: what can be pressed does not follow the memory left.
    private bool InClipPath(in GroupRecord layer, Vector2 point)
    {
        Vector2 local = point;
        if (layer.State >= 0)
        {
            ref readonly Matrix3x2 transform = ref _scopes!.States[layer.State].Transform;
            if (!transform.IsIdentity)
            {
                if (!Matrix3x2.Invert(transform, out Matrix3x2 inverse))
                {
                    return false;
                }

                local = Vector2.Transform(point, inverse);
            }
        }

        return HoldsPath(_paths[layer.Path], local);
    }

    // Lines, ellipses, and arcs with dashes that the curves' shader does not draw: more than two lengths, or an ellipse's.
    private void DrawLinePath(Vector2 from, Vector2 to, in Stroke stroke)
    {
        Vector2 half = (to - from) / 2;
        var shape = new CurveShape(half, 0, 0, IsLine: true);
        if (!TryGetCurve(shape, out PathGeometry path))
        {
            _curveBuilder!.MoveTo(-half.X, -half.Y).LineTo(half.X, half.Y).BuildInto(path);
            _curves!.Add(shape, path);
        }

        DrawCurve(path, (from + to) / 2, Vector2.Abs(half), stroke);
    }

    private void DrawArcPath(float centerX, float centerY, float radiusX, float radiusY, float startAngle, float sweepAngle, in Stroke stroke)
    {
        var radii = new Vector2(radiusX, radiusY);
        var shape = new CurveShape(radii, startAngle, sweepAngle, IsLine: false);
        if (!TryGetCurve(shape, out PathGeometry path))
        {
            _ = _curveBuilder!.ArcAround(0, 0, radiusX, radiusY, startAngle, sweepAngle);
            if (MathF.Abs(sweepAngle) >= 360)
            {
                _curveBuilder.Close();
            }

            _curveBuilder.BuildInto(path);
            _curves!.Add(shape, path);
        }

        DrawCurve(path, new Vector2(centerX, centerY), radii, stroke);
    }

    // The shape the frame before drew, or one to write with the builder, which is then empty.
    private bool TryGetCurve(in CurveShape shape, out PathGeometry path)
    {
        _curves ??= new KeptShapes<CurveShape>();
        _curveBuilder ??= new PathBuilder();
        _curveBuilder.Reset();
        return _curves.TryGet(shape, out path);
    }

    // Draws a shape about its center. The box is the shape's own, for the gradient: a whole circle's for an arc, as without dashes.
    private void DrawCurve(PathGeometry path, Vector2 center, Vector2 half, in Stroke stroke)
    {
        Vector2 shift = _shift;
        _shift += center * Scale;
        AppendPath(path, stroke.Paint, stroke, isStroke: true, -half, half, stroke.Width / 2);
        _shift = shift;
    }

    // What the shape of a line, an ellipse, or an arc is made from: half the way from a line's start to its end, or the
    // radii and the angles.
    private readonly record struct CurveShape(Vector2 Half, float Start, float Sweep, bool IsLine)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return nameof(CurveShape);
            }

            var text = RecordText.Begin(nameof(CurveShape));
            return RecordText.End(text, PrintMembers(text));
        }
    }
}
