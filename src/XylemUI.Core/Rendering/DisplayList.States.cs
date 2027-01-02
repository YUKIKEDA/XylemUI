using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.Text;

namespace XylemUI;

// The clips and transforms of a display list (row R4d, design §5.0, "The API of layers, clips, transforms, and DrawingContext").
public sealed partial class DisplayList
{
    /// <summary>
    /// Starts a clip: the commands written until the matching <see cref="Pop"/> draw only inside the rectangle, given in logical
    /// pixels, with its corners rounded by <paramref name="radii"/> (fitted as CSS fits them). The clip is in the coordinates of the
    /// transform pushed before it, and takes the clips around it together with it. A rectangle with no radius whose axes are the
    /// screen's clips on its edges, which lie on pixels as a rectangle's own do (design §6.1.1, "Pixel snapping"); a rounded clip,
    /// or one that a transform turns, takes each pixel's coverage by the distance to its edge, with an antialiased edge. Past
    /// <see cref="MaxRoundedClips"/> rounded clips, the commands are drawn into a layer that is composited with the clips around it.
    /// A scope with no command is left out.
    /// </summary>
    /// <param name="x">The left edge, in logical pixels.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="radii">The radius of each corner.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An edge is not a number, or the width, the height, or a radius is negative or not a number.
    /// </exception>
    public void PushClip(float x, float y, float width, float height, in CornerRadii radii)
    {
        if (BadEdge(x, y, width, height) is { } name)
        {
            throw new ArgumentOutOfRangeException(name, "The clip's edges are numbers and its width and height are at or above 0.");
        }

        CheckRadius(radii.TopLeft, nameof(radii));
        CheckRadius(radii.TopRight, nameof(radii));
        CheckRadius(radii.BottomRight, nameof(radii));
        CheckRadius(radii.BottomLeft, nameof(radii));

        // The rectangle in the commands' coordinates: physical pixels, or before the renderer's transform when there is one.
        float scale = Scale;
        Vector4 edges = Edges(x, y, width, height);
        CornerRadii fitted = Scaled(Fitted(radii, width, height), scale);
        bool rounded = fitted.TopLeft > 0 || fitted.TopRight > 0 || fitted.BottomRight > 0 || fitted.BottomLeft > 0;
        Matrix3x2 physical = Physical;
        bool straight = !_transformed || (physical.M12 == 0 && physical.M21 == 0);

        // The clips of the new state: the rectangle the straight ones make, and the others, with those that contain one another taken
        // together (Skia's ClipStack, ClipStack.cpp lines 654 to 710).
        Vector4 rect = _clipRect;
        Span<ClipCommand> clips = stackalloc ClipCommand[MaxRoundedClips + 1];
        int count = CopyClips(clips);
        if (!rounded && straight)
        {
            rect = Intersection(rect, _transformed ? Bounds(physical, edges) : edges);
            count = DropContaining(clips[..count], rect);
        }
        else if (Matrix3x2.Invert(physical, out Matrix3x2 inverse))
        {
            var clip = new ClipCommand(inverse, edges.X, edges.Y, edges.Z - edges.X, edges.W - edges.Y, fitted, Spans(physical), _opacityDepth);
            count = Merged(clips, count, clip, rect);
        }
        else
        {
            // A transform that flattens the plane (a scale of 0, as an entering animation starts from) shows nothing inside: the
            // clip is the empty rectangle, which no pixel and no group's bounds meet (PR #268's review).
            rect = Vector4.Zero;
        }

        // Past MaxRoundedClips, a layer: its children are drawn with the new clip alone, and the layer with the clips around it.
        bool layered = count > MaxRoundedClips;
        if (layered)
        {
            PushGroup(1, clip: true);
            clips[0] = clips[count - 1] with { Groups = _opacityDepth };
            count = 1;
        }

        ScopeStreams scopes = _scopes ??= new ScopeStreams();
        ref StateFrame frame = ref PushStateFrame(scopes);
        frame.Layered = layered;
        _clipRect = rect;
        WriteState(ref frame, scopes, physical, clips[..count]);
        UpdateMode();
    }

    /// <summary>
    /// Starts a clip that cuts out: the commands written until the matching <see cref="Pop"/> draw only outside the rectangle, given
    /// in logical pixels, with its corners rounded by <paramref name="radii"/> (fitted as CSS fits them); a circle is a rectangle
    /// whose radii are half its width and height (design §5.0, "The clip that cuts out", row R11). The rectangle is in the
    /// coordinates of the transform pushed before it, and its edge is antialiased by the distance, as a rounded clip's. It takes the
    /// clips around it together with it, and counts as one of the <see cref="MaxRoundedClips"/> rounded clips: past them, the
    /// commands are drawn into a layer that is composited with the clips around it. It narrows neither the bounds of what can be
    /// drawn nor the clips around it, and no clip is taken into it or it into another. A width or a height of 0 cuts out nothing
    /// and starts no state. A scope with no command is left out.
    /// </summary>
    /// <param name="x">The left edge, in logical pixels.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="radii">The radius of each corner.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An edge is not a number, or the width, the height, or a radius is negative or not a number.
    /// </exception>
    public void PushClipOut(float x, float y, float width, float height, in CornerRadii radii)
    {
        if (BadEdge(x, y, width, height) is { } name)
        {
            throw new ArgumentOutOfRangeException(name, "The clip's edges are numbers and its width and height are at or above 0.");
        }

        CheckRadius(radii.TopLeft, nameof(radii));
        CheckRadius(radii.TopRight, nameof(radii));
        CheckRadius(radii.BottomRight, nameof(radii));
        CheckRadius(radii.BottomLeft, nameof(radii));

        // An empty rectangle cuts out nothing; inside a transform that flattens the plane nothing is seen already (row R4d).
        ScopeStreams scopes = _scopes ??= new ScopeStreams();
        Matrix3x2 physical = Physical;
        if (width == 0 || height == 0 || !Matrix3x2.Invert(physical, out Matrix3x2 inverse))
        {
            _ = PushStateFrame(scopes);
            return;
        }

        // The scale's sign marks the clip that cuts out: the renderer writes it as it is, and the same coverage is the complement.
        float scale = Scale;
        Vector4 edges = Edges(x, y, width, height);
        CornerRadii fitted = Scaled(Fitted(radii, width, height), scale);
        Span<ClipCommand> clips = stackalloc ClipCommand[MaxRoundedClips + 1];
        int count = CopyClips(clips);
        clips[count++] = new ClipCommand(inverse, edges.X, edges.Y, edges.Z - edges.X, edges.W - edges.Y, fitted, -Spans(physical), _opacityDepth);

        // Past MaxRoundedClips, a layer, as for a rounded clip.
        bool layered = count > MaxRoundedClips;
        if (layered)
        {
            PushGroup(1, clip: true);
            clips[0] = clips[count - 1] with { Groups = _opacityDepth };
            count = 1;
        }

        ref StateFrame frame = ref PushStateFrame(scopes);
        frame.Layered = layered;
        WriteState(ref frame, scopes, physical, clips[..count]);
        UpdateMode();
    }

    /// <summary>
    /// Starts a transform: the positions of the commands written until the matching <see cref="Pop"/>, in logical pixels, are
    /// transformed by <paramref name="transform"/> and then by the transforms pushed before it. A transform that only moves by
    /// whole physical pixels keeps the edges of rectangles on pixels and ClearType text; any other draws its text in grayscale, at
    /// the larger of its scales (design §5.0.3, "ClearType"). A turn by a right angle, or a mirroring, without a scale is moved to
    /// the nearest whole physical pixel, so that its text is as sharp as text that is not turned. The identity records nothing. A
    /// transform that flattens the plane (a scale of 0) draws nothing inside it, and a clip inside it shows nothing.
    /// </summary>
    /// <remarks>
    /// Edges are smoothed over the distance a unit of the transform spans, the square root of its area's scale: exact for a turn and
    /// a scale alike along both axes. A scale that differs along the axes smooths an edge across the less scaled axis over less than a
    /// pixel and one across the more scaled axis over more: with 1 along x and 4 along y (a span of 2), the left and right edges over
    /// half a pixel and the top and bottom ones over two pixels.
    /// </remarks>
    /// <param name="transform">The transform, an affine one of System.Numerics.</param>
    /// <exception cref="ArgumentOutOfRangeException">An element of the matrix is not a number.</exception>
    public void PushTransform(in Matrix3x2 transform)
    {
        bool numbers =
            float.IsFinite(transform.M11)
            && float.IsFinite(transform.M12)
            && float.IsFinite(transform.M21)
            && float.IsFinite(transform.M22)
            && float.IsFinite(transform.M31)
            && float.IsFinite(transform.M32);
        if (!numbers)
        {
            throw new ArgumentOutOfRangeException(nameof(transform), "The transform's elements are numbers.");
        }

        ScopeStreams scopes = _scopes ??= new ScopeStreams();
        ref StateFrame frame = ref PushStateFrame(scopes);
        if (transform.IsIdentity)
        {
            return;
        }

        // The transform pushed last is the first to move a point (System.Numerics multiplies a row vector on the left).
        Matrix3x2 total = transform * _transform;
        if (TurnsByRightAngles(total))
        {
            // The glyphs lie on whole pixels before the turn; a move by part of a pixel would blur them all (design §5.0).
            total.M31 = RoundToPixel(total.M31 * Scale) / Scale;
            total.M32 = RoundToPixel(total.M32 * Scale) / Scale;
        }

        _transform = total;
        bool wasTransformed = _transformed;
        if (total.M11 == 1 && total.M12 == 0 && total.M21 == 0 && total.M22 == 1)
        {
            // Only a move: the commands are moved as they are written, on pixels when the move is by whole pixels.
            // A whole number of pixels divided by the scale and multiplied by it again may miss the whole number by the last bits of a
            // float (at 175 %, for 262 of the first 4,000), so a move within the tolerance of RoundToPixel is taken as whole.
            var shift = new Vector2(total.M31 * Scale, total.M32 * Scale);
            var whole = new Vector2(MathF.Round(shift.X), MathF.Round(shift.Y));
            _snap = MathF.Abs(shift.X - whole.X) <= HalvesTolerance / 2 && MathF.Abs(shift.Y - whole.Y) <= HalvesTolerance / 2;
            _shift = _snap ? whole : shift;
            _transformed = false;
            _textScale = 1;
        }
        else
        {
            _shift = default;
            _snap = false;
            _transformed = true;

            // The text is drawn at the larger of the scales along the two axes (Flutter's text_contents.cc lines 216 to 235), or at
            // the step above it while it moves (design §5.0.3, "拡大が動く文字").
            float scaleX = MathF.Sqrt((total.M11 * total.M11) + (total.M12 * total.M12));
            float scaleY = MathF.Sqrt((total.M21 * total.M21) + (total.M22 * total.M22));
            float textScale = MathF.Max(scaleX, scaleY);
            _textScale = Motion is { } motion && textScale > 0 ? motion.TextScale(_motionNode, _motionOrdinal++, textScale) : textScale;
        }

        // A move inside no transform changes nothing the renderer applies; any other change starts a state.
        if (_transformed || wasTransformed)
        {
            Span<ClipCommand> clips = stackalloc ClipCommand[MaxRoundedClips];
            int count = CopyClips(clips);
            WriteState(ref frame, scopes, Physical, clips[..count]);
        }

        UpdateMode();
    }

    /// <summary>
    /// Gets or sets the window's text scales between builds, which draw the text of a transform whose scale moves at a step of it
    /// (design §5.0.3, "拡大が動く文字"); with none, text is drawn at its transform's scale.
    /// </summary>
    internal ScaleMotion? Motion { get; set; }

    /// <summary>
    /// Starts the commands of a node: the transforms it pushes from here are known in <see cref="Motion"/> by it and their order.
    /// </summary>
    /// <param name="node">The node.</param>
    internal void DrawingNode(NodeHandle node)
    {
        _motionNode = node;
        _motionOrdinal = 0;
    }

    /// <summary>Gets the record of each state of clips and a transform, in the order they were written.</summary>
    internal ReadOnlySpan<StateRecord> States => _scopes is null ? default : _scopes.States.AsSpan(0, _stateRecords);

    /// <summary>Gets the clip stream, which each <see cref="StateRecord"/> points into.</summary>
    internal ReadOnlySpan<ClipCommand> Clips => _scopes is null ? default : _scopes.Clips.AsSpan(0, _clipRecords);

    // The renderer's transform of the commands' positions to physical pixels: the logical transform with its move in physical
    // pixels (the positions are the logical ones times the scale), or the identity when it only moves and the commands are moved.
    private Matrix3x2 Physical =>
        _transformed
            ? new Matrix3x2(_transform.M11, _transform.M12, _transform.M21, _transform.M22, _transform.M31 * Scale, _transform.M32 * Scale)
            : Matrix3x2.Identity;

    /// <summary>
    /// Returns the box around a transformed rectangle.
    /// </summary>
    /// <param name="transform">The transform.</param>
    /// <param name="rect">The rectangle: left, top, right, and bottom.</param>
    /// <returns>The box: left, top, right, and bottom.</returns>
    internal static Vector4 Bounds(in Matrix3x2 transform, Vector4 rect)
    {
        Vector2 a = Vector2.Transform(new Vector2(rect.X, rect.Y), transform);
        Vector2 b = Vector2.Transform(new Vector2(rect.Z, rect.Y), transform);
        Vector2 c = Vector2.Transform(new Vector2(rect.Z, rect.W), transform);
        Vector2 d = Vector2.Transform(new Vector2(rect.X, rect.W), transform);
        return new Vector4(
            MathF.Min(MathF.Min(a.X, b.X), MathF.Min(c.X, d.X)),
            MathF.Min(MathF.Min(a.Y, b.Y), MathF.Min(c.Y, d.Y)),
            MathF.Max(MathF.Max(a.X, b.X), MathF.Max(c.X, d.X)),
            MathF.Max(MathF.Max(a.Y, b.Y), MathF.Max(c.Y, d.Y))
        );
    }

    // Whether a transform turns by 90, 180, or 270 degrees or mirrors, with no scale: each pixel then falls on a pixel when the move is
    // by whole ones. CreateRotation gives exactly 0 and 1 for these angles.
    private static bool TurnsByRightAngles(in Matrix3x2 transform) =>
        (transform.M11 == 0 && transform.M22 == 0 && MathF.Abs(transform.M12) == 1 && MathF.Abs(transform.M21) == 1)
        || (
            transform.M12 == 0
            && transform.M21 == 0
            && MathF.Abs(transform.M11) == 1
            && MathF.Abs(transform.M22) == 1
            && (transform.M11 < 0 || transform.M22 < 0)
        );

    private void PopState()
    {
        ScopeStreams scopes = _scopes!;
        _scopeDepth--;
        StateFrame frame = scopes.StateFrames[--_stateDepth];
        _transform = frame.Transform;
        _shift = frame.Shift;
        _snap = frame.Snap;
        _transformed = frame.Transformed;
        _textScale = frame.TextScale;
        _state = frame.State;
        _clipRect = frame.ClipRect;
        UpdateMode();
        if (frame.Recorded)
        {
            if (CommandCount - 1 == frame.Command && Placed == frame.Placed)
            {
                // Nothing was drawn in the scope, and no hit region or native view was written in it: it leaves the list.
                CommandCount--;
                _usedColors--;
                _stateRecords = frame.Record;
                _clipRecords = frame.ClipStart;
            }
            else
            {
                AppendPop();
            }
        }

        if (frame.Layered)
        {
            PopGroup();
        }
    }

    private ref StateFrame PushStateFrame(ScopeStreams scopes)
    {
        PushKind(scopes, ScopeKind.State);
        if (_stateDepth == scopes.StateFrames.Length)
        {
            Array.Resize(ref scopes.StateFrames, scopes.StateFrames.Length * 2);
            GrowthCount++;
        }

        ref StateFrame frame = ref scopes.StateFrames[_stateDepth++];
        frame = new StateFrame
        {
            Transform = _transform,
            Shift = _shift,
            Snap = _snap,
            Transformed = _transformed,
            TextScale = _textScale,
            State = _state,
            ClipRect = _clipRect,
        };
        return ref frame;
    }

    private void PushKind(ScopeStreams scopes, ScopeKind kind)
    {
        if (_scopeDepth == scopes.Kinds.Length)
        {
            Array.Resize(ref scopes.Kinds, scopes.Kinds.Length * 2);
            Array.Resize(ref scopes.Pushes, scopes.Kinds.Length);
            GrowthCount++;
        }

        scopes.Pushes[_scopeDepth] = ++_pushes;
        scopes.Kinds[_scopeDepth++] = kind;
    }

    // A state: the transform, the rectangle, and the clips the commands after it are drawn with, and a PushState command for it.
    private void WriteState(ref StateFrame frame, ScopeStreams scopes, in Matrix3x2 physical, ReadOnlySpan<ClipCommand> clips)
    {
        frame.Recorded = true;
        frame.Command = CommandCount;
        frame.Record = _stateRecords;
        frame.ClipStart = _clipRecords;
        frame.Placed = Placed;
        _state = AppendState(scopes, physical, _textScale, clips);
    }

    private int AppendState(ScopeStreams scopes, in Matrix3x2 physical, float textScale, ReadOnlySpan<ClipCommand> clips)
    {
        if (CommandCount == _commands.Length)
        {
            Grow();
        }

        if (_stateRecords == scopes.States.Length)
        {
            Array.Resize(ref scopes.States, scopes.States.Length * 2);
            GrowthCount++;
        }

        while (_clipRecords + clips.Length > scopes.Clips.Length)
        {
            Array.Resize(ref scopes.Clips, scopes.Clips.Length * 2);
            GrowthCount++;
        }

        // A clip that cuts out keeps the outside, so it does not narrow the bounds.
        Vector4 bounds = _clipRect;
        foreach (ClipCommand clip in clips)
        {
            if (clip.Outside)
            {
                continue;
            }

            bounds = Matrix3x2.Invert(clip.Inverse, out Matrix3x2 forward) ? Intersection(bounds, Bounds(forward, RectOf(clip))) : Vector4.Zero;
        }

        clips.CopyTo(scopes.Clips.AsSpan(_clipRecords));
        scopes.States[_stateRecords] = new StateRecord
        {
            Transform = physical,
            TextScale = textScale,
            ClipRect = _clipRect,
            Bounds = bounds,
            ClipStart = _clipRecords,
            ClipCount = clips.Length,
        };
        _clipRecords += clips.Length;
        _commands[CommandCount++] = CommandTag.PushState;
        _colors[_usedColors++] = 0;
        return _stateRecords++;
    }

    private void AppendPop()
    {
        if (CommandCount == _commands.Length)
        {
            Grow();
        }

        _commands[CommandCount++] = CommandTag.Pop;
        _colors[_usedColors++] = 0;
    }

    // The clips the current state applies per pixel, copied into `clips`; their count.
    private int CopyClips(Span<ClipCommand> clips)
    {
        if (_state < 0)
        {
            return 0;
        }

        StateRecord state = _scopes!.States[_state];
        _scopes.Clips.AsSpan(state.ClipStart, state.ClipCount).CopyTo(clips);
        return state.ClipCount;
    }

    // The clips with `clip` added, less those that contain another: a clip that contains `clip`, or the rectangle, is dropped, and
    // `clip` is not added when one of them contains it or it contains the rectangle. Only clips in the same coordinates are
    // compared, and only by their rectangles' corners, so two that contain one another may both be kept, never the wrong one. A
    // clip that cuts out is not convex: it neither contains another nor is dropped, as dropping it would drop its hole (row R11).
    private static int Merged(Span<ClipCommand> clips, int count, in ClipCommand clip, Vector4 rect)
    {
        if (clip.Inverse.IsIdentity && float.IsFinite(rect.X) && float.IsFinite(rect.Z) && Contains(clip, rect))
        {
            return count;
        }

        foreach (ClipCommand other in clips[..count])
        {
            if (!other.Outside && other.Inverse == clip.Inverse && Contains(clip, RectOf(other)))
            {
                return count;
            }
        }

        int kept = 0;
        foreach (ClipCommand other in clips[..count])
        {
            if (other.Outside || other.Inverse != clip.Inverse || !Contains(other, RectOf(clip)))
            {
                clips[kept++] = other;
            }
        }

        clips[kept] = clip;
        return kept + 1;
    }

    // A clip's rectangle as left, top, right, and bottom.
    private static Vector4 RectOf(in ClipCommand clip) => new(clip.X, clip.Y, clip.X + clip.Width, clip.Y + clip.Height);

    // The clips less those in physical pixels that contain the rectangle, clips that cut out kept; their count.
    private static int DropContaining(Span<ClipCommand> clips, Vector4 rect)
    {
        int kept = 0;
        foreach (ClipCommand clip in clips)
        {
            if (clip.Outside || !(clip.Inverse.IsIdentity && float.IsFinite(rect.X) && float.IsFinite(rect.Z) && Contains(clip, rect)))
            {
                clips[kept++] = clip;
            }
        }

        return kept;
    }

    // Whether the clip contains the rectangle (left, top, right, bottom) in its own coordinates: its four corners lie inside, which
    // is enough as both are convex.
    private static bool Contains(in ClipCommand clip, Vector4 rect) =>
        Holds(clip, rect.X, rect.Y) && Holds(clip, rect.Z, rect.Y) && Holds(clip, rect.Z, rect.W) && Holds(clip, rect.X, rect.W);

    private static bool Holds(in ClipCommand clip, float x, float y)
    {
        float right = clip.X + clip.Width;
        float bottom = clip.Y + clip.Height;
        if (x < clip.X || x > right || y < clip.Y || y > bottom)
        {
            return false;
        }

        CornerRadii r = clip.Radii;
        return InsideCorner(x - (clip.X + r.TopLeft), y - (clip.Y + r.TopLeft), r.TopLeft, -1, -1)
            && InsideCorner(x - (right - r.TopRight), y - (clip.Y + r.TopRight), r.TopRight, 1, -1)
            && InsideCorner(x - (right - r.BottomRight), y - (bottom - r.BottomRight), r.BottomRight, 1, 1)
            && InsideCorner(x - (clip.X + r.BottomLeft), y - (bottom - r.BottomLeft), r.BottomLeft, -1, 1);
    }

    // Whether a point, from the center of a corner's arc, is inside the arc: only a point past the center toward the corner can be
    // outside it.
    private static bool InsideCorner(float dx, float dy, float radius, float signX, float signY) =>
        radius <= 0 || dx * signX <= 0 || dy * signY <= 0 || (dx * dx) + (dy * dy) <= radius * radius;

    private static Vector4 Intersection(Vector4 a, Vector4 b) =>
        new(MathF.Max(a.X, b.X), MathF.Max(a.Y, b.Y), MathF.Min(a.Z, b.Z), MathF.Min(a.W, b.W));

    // The physical pixels a unit of a transform's coordinates spans: the square root of its area's scale.
    private static float Spans(in Matrix3x2 transform) => MathF.Sqrt(MathF.Abs(transform.GetDeterminant()));

    // A rectangle given in logical pixels, in the commands' coordinates (left, top, right, bottom): moved by the scopes' move, and with
    // each edge on the nearest pixel while the scopes keep the edges on pixels.
    private Vector4 Edges(float x, float y, float width, float height)
    {
        float scale = Scale;
        return _snap
            ? new Vector4(
                RoundToPixel(x * scale) + _shift.X,
                RoundToPixel(y * scale) + _shift.Y,
                RoundToPixel((x + width) * scale) + _shift.X,
                RoundToPixel((y + height) * scale) + _shift.Y
            )
            : new Vector4((x * scale) + _shift.X, (y * scale) + _shift.Y, ((x + width) * scale) + _shift.X, ((y + height) * scale) + _shift.Y);
    }

    // Whether a command's bounds are needed: inside an opacity group, or in a list that gathers its ink.
    private bool Accumulates => _opacityDepth > 0 || _gathersInk;

    private void UpdateMode() =>
        _mode = (Accumulates ? InGroup : 0) | (_shift != default ? Shifted : 0) | (_transformed ? Transformed : 0) | (_state >= 0 ? Clipped : 0);

    // The rectangle FillRect just wrote, inside a group, a clip, or a transform: moved by the scopes' move, on pixels while they keep
    // edges there, and added to its group's bounds. In groups alone it stays as written, as R4c wrote it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RewriteLastRect(float x, float y, float width, float height)
    {
        if (_mode == InGroup)
        {
            // One call a rectangle, as R4c's AccumulateLastRect: through the general path, a rectangle in a group took 21 ns to
            // write against 15 ns (fill-rect --grouped, row R4d).
            ReadOnlySpan<float> written = _rects.AsSpan(_usedRects - FloatsPerRect, FloatsPerRect);
            if (_gathersInk && IsFirstRect())
            {
                _firstRect = new Vector4(written[0], written[1], written[0] + written[2], written[1] + written[3]);
                AccumulateInGroup(_firstRect.X, _firstRect.Y, _firstRect.Z, _firstRect.W);
                return;
            }

            Accumulate(written[0], written[1], written[0] + written[2], written[1] + written[3]);
            return;
        }

        if ((_mode & (Shifted | Transformed)) != 0)
        {
            Vector4 edges = Edges(x, y, width, height);
            Span<float> rect = _rects.AsSpan(_usedRects - FloatsPerRect, FloatsPerRect);
            rect[0] = edges.X;
            rect[1] = edges.Y;
            rect[2] = edges.Z - edges.X;
            rect[3] = edges.W - edges.Y;
        }

        if (Accumulates)
        {
            AccumulateLastRect();
        }
    }

    // A Shape or Shadow command inside a scope: AppendShape with the rectangle of Edges.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private ref ShapeRecord AppendShapeInScope(CommandTag tag, float x, float y, float width, float height, Color color)
    {
        if (_mode == InGroup)
        {
            return ref AppendShape(tag, x, y, width, height, color);
        }

        if (CommandCount == _commands.Length)
        {
            Grow();
        }

        Vector4 edges = Edges(x, y, width, height);
        _commands[CommandCount++] = tag;
        Span<float> rect = _rects.AsSpan(_usedRects, FloatsPerRect);
        rect[0] = edges.X;
        rect[1] = edges.Y;
        rect[2] = edges.Z - edges.X;
        rect[3] = edges.W - edges.Y;
        _usedRects += FloatsPerRect;
        _colors[_usedColors++] = color.Packed;
        ShapeStreams streams = _shapeStreams ??= new ShapeStreams();
        if (_usedShapes == streams.Records.Length)
        {
            Array.Resize(ref streams.Records, streams.Records.Length * 2);
            GrowthCount++;
        }

        return ref streams.Records[_usedShapes++];
    }

    // A run of glyphs given in physical pixels, inside a scope: moved by the nearest whole pixels to the scopes' move; inside a
    // transform the renderer applies, in a state of its own whose text scale is 1, as the glyphs were drawn at the run's size.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void GlyphRunInScope(ReadOnlySpan<GlyphInstance> glyphs, Color color, GlyphCoverage coverage)
    {
        if (coverage == GlyphCoverage.Rgb && TextIsGray)
        {
            coverage = GlyphCoverage.Gray;
        }

        Span<GlyphInstance> destination = ReserveGlyphs(glyphs.Length);
        glyphs.CopyTo(destination);
        int dx = (int)RoundToPixel(_shift.X);
        int dy = (int)RoundToPixel(_shift.Y);
        if (dx != 0 || dy != 0)
        {
            foreach (ref GlyphInstance glyph in destination)
            {
                glyph = glyph with { X = glyph.X + dx, Y = glyph.Y + dy };
            }
        }

        if (!_transformed || _textScale == 1)
        {
            EndGlyphRunInScope(glyphs.Length, color, coverage, -1);
            return;
        }

        int state = _state;
        float textScale = _textScale;
        Span<ClipCommand> clips = stackalloc ClipCommand[MaxRoundedClips];
        int count = CopyClips(clips);
        _textScale = 1;
        _state = AppendState(_scopes!, Physical, 1, clips[..count]);
        EndGlyphRunInScope(glyphs.Length, color, coverage, -1);
        AppendPop();
        _state = state;
        _textScale = textScale;
    }

    // Whether text is drawn in grayscale: inside a layer, an opacity below 1, or a transform that is not a move by whole physical
    // pixels (design §5.0.3, "ClearType").
    private bool TextIsGray => _opacityDepth > 0 || _transformed || !_snap;

    // EndGlyphRun inside a scope: the glyphs' boxes, in the text's pixels, go to the group's bounds through the state.
    private void EndGlyphRunInScope(int count, Color color, GlyphCoverage coverage, int paint)
    {
        if (Accumulates)
        {
            MarkText();
            float unit = 1 / _textScale;
            foreach (GlyphInstance glyph in _glyphs.AsSpan(GlyphCount, count))
            {
                if (glyph.Width > 0)
                {
                    AccumulateLocal(glyph.X * unit, glyph.Y * unit, (glyph.X + glyph.Width) * unit, (glyph.Y + glyph.Height) * unit);
                }
            }
        }

        AppendGlyphRun(count, color, coverage, paint);
    }

    // A child's bounds in the commands' coordinates, added to the innermost group through the renderer's transform and cut to the
    // clips (the group's layer holds only what its children can draw).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AccumulateLocal(float left, float top, float right, float bottom)
    {
        Vector4 bounds = new(left, top, right, bottom);
        if (_state >= 0)
        {
            StateRecord state = _scopes!.States[_state];
            if (_transformed)
            {
                bounds = Bounds(state.Transform, bounds);
            }

            bounds = Intersection(bounds, state.Bounds);
            if (bounds.Z <= bounds.X || bounds.W <= bounds.Y)
            {
                return;
            }
        }

        Accumulate(bounds.X, bounds.Y, bounds.Z, bounds.W);
    }

    // A glyph that ResolveGlyphs placed, in the text's pixels of `state` (or physical pixels, for none), in physical pixels and cut
    // to the state's clips; empty when the clips hide it.
    private Vector4 GlyphBounds(in Vector4 glyph, int state)
    {
        if (state < 0)
        {
            return glyph;
        }

        StateRecord record = _scopes!.States[state];
        return Intersection(Bounds(record.Transform, glyph / record.TextScale), record.Bounds);
    }

    // A clip or a transform pushed and not popped: what its push changed, which Pop restores, and its PushState command and records
    // when it wrote one. A clip past MaxRoundedClips is Layered: its Pop also ends the group of its layer.
    private struct StateFrame
    {
        public Matrix3x2 Transform;
        public Vector2 Shift;
        public bool Snap;
        public bool Transformed;
        public float TextScale;
        public int State;
        public Vector4 ClipRect;
        public bool Recorded;
        public bool Layered;
        public int Command;
        public int Record;
        public int ClipStart;
        public int Placed;
    }

    // The kinds of scopes Pop ends.
    private enum ScopeKind : byte
    {
        Group,
        State,
    }
}
