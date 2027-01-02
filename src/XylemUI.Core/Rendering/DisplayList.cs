using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using XylemUI.RecordTextSwitches.Core;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// The paint commands of one frame, in reused arrays of one stream per kind of data (design §5.0, §5.0.1). A renderer reads it
/// with <see cref="GetReader"/>; it never sees the UI tree.
/// </summary>
/// <remarks>
/// <see cref="Reset"/> keeps the arrays and only forgets how much of them is used, so a steady-state frame writes into the
/// slots of the last one and allocates nothing. A stream grows, to twice its size, only when a frame needs more.
/// <see cref="DrawText(ReadOnlySpan{ShapedGlyph}, Font, float, GlyphAtlas, float, float, Color, GlyphCoverage, bool)"/> writes the glyphs the atlas has and leaves room for the others; <see cref="ResolveGlyphs"/> fills it
/// before the list is read (design §5.0.3, "Glyphs seen for the first time").
/// </remarks>
public sealed partial class DisplayList
{
    /// <summary>
    /// The most rounded clips a state applies per pixel, after the clips that contain one another are taken together (row R4d):
    /// a rounded clip past them starts a clip's layer, drawn with it and composited with the ones around it (design §5.0, "The API
    /// of layers, clips, transforms, and DrawingContext"). A clip per pixel costs every pixel each command covers, and the layer's
    /// composite applies the clips around it once a pixel: with the window covered four and a half times, three clips took 1,638 µs
    /// of GPU per pixel and 957 µs with a layer past two; covered half a time, 323 and 410 µs (docs/benchmarks/r4d-clips.md).
    /// Skia applies at most 4 (<c>ClipStack.cpp</c>).
    /// </summary>
    public const int MaxRoundedClips = 2;

    private const int FloatsPerRect = 4;

    // The bits of _mode: the scopes open now that change how a command is written.
    private const int InGroup = 1;
    private const int Shifted = 2;
    private const int Transformed = 4;
    private const int Clipped = 8;

    /// <summary>How far under the middle of two pixels a value still counts as the middle: 1/256 pixel, in halves of a pixel.</summary>
    private const float HalvesTolerance = 1f / 128;

    // The rectangle of no clip: its edges past every pixel.
    private static readonly Color Opaque = Color.FromRgb(0xFFFFFF);

    private static readonly Vector4 NoClip = new(float.NegativeInfinity, float.NegativeInfinity, float.PositiveInfinity, float.PositiveInfinity);

    // Numbers each frame that writes a brush, across every list, so a brush's ListFrame tells which list's frame placed it.
    private static long _brushFrames;

    private CommandTag[] _commands;
    private float[] _rects;
    private uint[] _colors;
    private int[] _runLengths;
    private GlyphCoverage[] _runCoverages;
    private int[] _runPaints;
    private GlyphInstance[] _glyphs;

    // What only ResolveGlyphs uses, apart from the streams, after the fields of a frame with nothing pending, which keep their
    // places (row T5).
    private Resolution _resolve = new();

    // The streams of Shape and Shadow commands, made with the first one (row R4).
    private ShapeStreams? _shapeStreams;
    private long _brushFrame;
    private int _usedShapes;
    private int _brushCount;
    private int _brushRows;
    private int _usedCurves;

    // The opacity groups (row R4c): how many are pushed and not popped (alpha 1 included), how many of those are recorded (alpha
    // below 1), and how many group records the frame wrote. The frames and records live in an object made with the first push.
    private int _groupDepth;
    private int _opacityDepth;
    private int _groupRecords;
    private ScopeStreams? _scopes;

    // The scopes of every kind pushed and not popped, and the clips and transforms among them (row R4d): how many are pushed, and
    // how many state and clip records the frame wrote.
    private int _scopeDepth;

    // The pushes over the list's life, not reset with it: the number of the next push (InnermostPush).
    private int _pushes;
    private int _stateDepth;
    private int _stateRecords;
    private int _clipRecords;

    // What the scopes open now make of a command (row R4d). `_mode` is 0 outside every group, clip, and transform, so that each
    // command checks one field before it takes the path that knows them. The transform is in logical pixels. When it only moves,
    // the commands are moved by `_shift` physical pixels as they are written, and their edges stay on pixels (`_snap`) when the
    // move is by whole pixels; otherwise the renderer applies it (`_transformed`), and text is drawn at `_textScale`.
    private int _mode;
    private Matrix3x2 _transform = Matrix3x2.Identity;
    private Vector2 _shift;
    private bool _snap = true;
    private bool _transformed;
    private float _textScale = 1;
    private int _state = -1;

    // The node drawn now and the transforms other than a move it pushed, which know a transform in Motion (row R13).
    private NodeHandle _motionNode;
    private int _motionOrdinal;
    private Vector4 _clipRect = NoClip;
    private int _textPaintCount;
    private int _brushedRuns;
    private int _usedRects;
    private int _usedColors;
    private int _usedRuns;
    private int _pendingCount;

    /// <summary>
    /// Initializes a new instance of the <see cref="DisplayList"/> class.
    /// </summary>
    /// <param name="commandCapacity">The number of commands the streams hold before they first grow.</param>
    /// <param name="glyphCapacity">The number of glyphs the glyph stream holds before it first grows.</param>
    public DisplayList(int commandCapacity = 1024, int glyphCapacity = 4096)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(commandCapacity);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(glyphCapacity);
        _commands = new CommandTag[commandCapacity];
        _rects = new float[commandCapacity * FloatsPerRect];
        _colors = new uint[commandCapacity];
        _runLengths = new int[commandCapacity];
        _runCoverages = new GlyphCoverage[commandCapacity];
        _runPaints = new int[commandCapacity];
        _glyphs = new GlyphInstance[glyphCapacity];
    }

    /// <summary>
    /// Gets the number of commands written since the last <see cref="Reset"/>.
    /// </summary>
    public int CommandCount { get; private set; }

    /// <summary>
    /// Gets the number of glyphs in the glyph runs written since the last <see cref="Reset"/>.
    /// </summary>
    public int GlyphCount { get; private set; }

    /// <summary>
    /// Gets the number of times a stream had to grow. A steady state does not raise it.
    /// </summary>
    public int GrowthCount { get; private set; }

    /// <summary>
    /// Gets the number of commands written since the last <see cref="Reset"/> that carry values beyond a rectangle and a color
    /// (row R4): shapes, shadows, lines, ellipses, arcs, sectors, glyph runs with a gradient, and images (row IM1). A renderer sizes
    /// its buffers by it.
    /// </summary>
    public int ShapeCount => _usedShapes + _usedCurves + _brushedRuns + _usedImages + _usedPaths;

    /// <summary>
    /// Gets the number of opacity groups written since the last <see cref="Reset"/> (row R4c); a renderer writes a list without
    /// them by a path that has no alpha and no layer.
    /// </summary>
    public int GroupCount => _groupRecords;

    /// <summary>
    /// Gets the number of states (<see cref="StateCommand"/>) the clips and transforms written since the last <see cref="Reset"/>
    /// start (row R4d); a renderer writes a list without them, and without groups, by a path that has neither.
    /// </summary>
    public int StateCount => _stateRecords;

    /// <summary>
    /// Gets a value indicating whether <see cref="DrawText(ReadOnlySpan{ShapedGlyph}, Font, float, GlyphAtlas, float, float, Color, GlyphCoverage, bool)"/> left room for glyphs that <see cref="ResolveGlyphs"/> has not filled
    /// yet. Such a list cannot be read.
    /// </summary>
    public bool HasPendingGlyphs => _pendingCount + _pendingShadows > 0;

    /// <summary>
    /// Gets the scale of the frame: the window's <c>ScaleFactor</c>, by which the logical pixels the list is given are multiplied
    /// (design §6.1.1, "Windows' display scale").
    /// </summary>
    public float Scale { get; private set; } = 1;

    /// <summary>
    /// Forgets the commands, keeping the arrays for the next frame, and takes the frame's scale.
    /// </summary>
    /// <param name="scale">
    /// The window's scale (1.25 at 125 %): the list multiplies the logical pixels it is given by it. It defaults to 1, where logical
    /// pixels are physical ones, for the tests and the code that writes in the screen's pixels; a frame of a window passes its
    /// <c>ScaleFactor</c>, or its text and rectangles are drawn too small at 125 %.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scale"/> is not a positive number.</exception>
    public void Reset(float scale = 1)
    {
        ClearCommands(scale);
        _curves?.BeginFrame();
        _waves?.BeginFrame();
    }

    /// <summary>
    /// Forgets the commands as <see cref="Reset"/> does, but without a new frame for the kept shapes: for a list that is cleared again
    /// before it is written, whose shapes would otherwise all count as not drawn.
    /// </summary>
    /// <param name="scale">The scale, as for <see cref="Reset"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scale"/> is not a positive number.</exception>
    internal void ClearCommands(float scale)
    {
        if (!(scale > 0) || !float.IsFinite(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale is not a positive number.");
        }

        Scale = scale;
        CommandCount = 0;
        GlyphCount = 0;
        _usedRects = 0;
        _usedColors = 0;
        _usedRuns = 0;
        _pendingCount = 0;
        _stretchedCount = 0;
        _stretchedRuns = 0;
        _pendingShadows = 0;
        _usedShapes = 0;
        _brushCount = 0;
        _brushRows = 0;
        _usedCurves = 0;
        _usedImages = 0;
        if (_usedSurfaces > 0)
        {
            Array.Clear(_shapeStreams!.Surfaces, 0, _usedSurfaces);
            _usedSurfaces = 0;
        }

        // The records hold the paths themselves: a list drawn without paths afterwards keeps none of them alive.
        Array.Clear(_paths, 0, _usedPaths);
        Array.Clear(_hitPaths, 0, _usedHitPaths);
        _usedPaths = 0;
        _usedPathShadows = 0;
        _usedHitPaths = 0;
        _usedVerbs = 0;
        _usedPoints = 0;
        _textPaintCount = 0;
        _brushedRuns = 0;
        _groupDepth = 0;
        _opacityDepth = 0;
        _gathersInk = false;
        _groupRecords = 0;
        _scopeDepth = 0;
        _stateDepth = 0;
        _stateRecords = 0;
        _clipRecords = 0;
        _mode = 0;
        _transform = Matrix3x2.Identity;
        _shift = default;
        _snap = true;
        _transformed = false;
        _textScale = 1;
        _state = -1;
        _clipRect = NoClip;
        _hitCount = 0;
        _hitsAreNear = true;
        _clipLayer = -1;
        if (_nativeViewCount > 0)
        {
            ResetNativeViews();
        }
    }

    /// <summary>
    /// Appends a solid rectangle, given in logical pixels, with each edge on the nearest pixel at <see cref="Scale"/>.
    /// </summary>
    /// <param name="x">The left edge, in logical pixels.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="color">The color.</param>
    public void FillRect(float x, float y, float width, float height, Color color)
    {
        if (CommandCount == _commands.Length)
        {
            Grow();
        }

        // Each edge on the nearest pixel, so that rectangles that touch in logical pixels touch on the screen (design §6.1.1, "Pixel
        // snapping").
        float scale = Scale;
        float left = RoundToPixel(x * scale);
        float top = RoundToPixel(y * scale);
        _commands[CommandCount++] = CommandTag.FillRect;
        Span<float> rect = _rects.AsSpan(_usedRects, FloatsPerRect);
        rect[0] = left;
        rect[1] = top;
        rect[2] = RoundToPixel((x + width) * scale) - left;
        rect[3] = RoundToPixel((y + height) * scale) - top;
        _usedRects += FloatsPerRect;
        _colors[_usedColors++] = color.Packed;

        // Inside a group, a clip, or a transform: the rectangle is written again as they ask, and added to its group. The one
        // check stands where R4c checked the group alone; at the start, it made the compiler keep the edges on the stack, and the
        // rectangle took 0.45 ns longer to write (fill-rect, row R4d).
        if (_mode != 0)
        {
            RewriteLastRect(x, y, width, height);
        }
    }

    /// <summary>
    /// Starts an opacity group: the commands written until the matching <see cref="Pop"/> are drawn with
    /// <paramref name="alpha"/> as one (design §5.0, "The API of layers, clips, transforms, and DrawingContext"). When the children
    /// do not overlap and hold no text, each child's color takes the alpha and no layer is made, as Flutter does; otherwise they
    /// are drawn into a layer that is blended with the alpha. Text inside a group is drawn in grayscale, since ClearType needs to
    /// know the pixels under it. An opacity of 1 records nothing, and a group with no children is left out.
    /// </summary>
    /// <param name="alpha">The opacity, from 0 to 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="alpha"/> is not a number from 0 to 1.</exception>
    public void PushOpacity(float alpha)
    {
        if (!(alpha >= 0) || alpha > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(alpha), alpha, "The opacity is not a number from 0 to 1.");
        }

        PushGroup(alpha, clip: false);
    }

    /// <summary>
    /// Gets the number of scopes pushed and not popped.
    /// </summary>
    internal int ScopeDepth => _scopeDepth;

    /// <summary>
    /// Gets the number of the innermost open scope's push, counted over the list's life, or 0 when no scope is open: a
    /// <see cref="DrawingScope"/> ends only the push it was returned by (Issue #1172).
    /// </summary>
    internal int InnermostPush => _scopeDepth == 0 ? 0 : _scopes!.Pushes[_scopeDepth - 1];

    /// <summary>
    /// Ends scopes until <paramref name="depth"/> are open: those a draw function pushed and did not pop, after it threw or forgot
    /// (design §5.0, "The draw function's exceptions").
    /// </summary>
    /// <param name="depth">The depth to end at, from <see cref="ScopeDepth"/>.</param>
    internal void PopTo(int depth)
    {
        while (_scopeDepth > depth)
        {
            Pop();
        }
    }

    /// <summary>
    /// Ends the innermost scope that <see cref="PushOpacity"/>, <see cref="PushClip(float, float, float, float, in CornerRadii)"/>, or
    /// <see cref="PushTransform"/> started. For a group, whether its children are drawn into a layer is decided here, from whether they overlap: the bounds of each
    /// child are compared with the union of the bounds of the ones before it, as Flutter's display list compares them, so that two
    /// children are never taken as apart when they overlap.
    /// </summary>
    /// <exception cref="InvalidOperationException">Nothing is pushed.</exception>
    public void Pop()
    {
        if (_scopeDepth == 0)
        {
            throw new InvalidOperationException("Pop was called with nothing pushed.");
        }

        if (_scopes!.Kinds[_scopeDepth - 1] == ScopeKind.State)
        {
            PopState();
        }
        else
        {
            PopGroup();
        }
    }

    // A group: an opacity group, or the layer of a clip past MaxRoundedClips (row R4d), which is always a layer and has alpha 1.
    private void PushGroup(float alpha, bool clip)
    {
        ScopeStreams scopes = _scopes ??= new ScopeStreams();
        PushKind(scopes, ScopeKind.Group);
        if (_groupDepth == scopes.Frames.Length)
        {
            Array.Resize(ref scopes.Frames, scopes.Frames.Length * 2);
            GrowthCount++;
        }

        ref GroupFrame frame = ref scopes.Frames[_groupDepth++];
        frame = default;
        if (alpha == 1 && !clip)
        {
            return;
        }

        if (CommandCount == _commands.Length)
        {
            Grow();
        }

        if (_groupRecords == scopes.Records.Length)
        {
            Array.Resize(ref scopes.Records, scopes.Records.Length * 2);
            GrowthCount++;
        }

        frame.Recorded = true;
        frame.Command = CommandCount;
        frame.Record = _groupRecords;
        frame.Placed = Placed;
        frame.NativeViews = _nativeViewCount;
        frame.ClipLayer = _clipLayer;
        frame.Left = float.PositiveInfinity;
        frame.Top = float.PositiveInfinity;
        frame.Right = float.NegativeInfinity;
        frame.Bottom = float.NegativeInfinity;
        _commands[CommandCount++] = CommandTag.PushOpacity;
        _colors[_usedColors++] = 0;
        scopes.Records[_groupRecords] = new GroupRecord
        {
            Alpha = alpha,
            Clip = clip,
            State = _state,
            ClipLayer = _clipLayer,
            Path = -1,
        };
        _clipLayer = clip ? _groupRecords : _clipLayer;
        _groupRecords++;
        _opacityDepth++;
        UpdateMode();
    }

    private void PopGroup()
    {
        ScopeStreams scopes = _scopes!;
        _scopeDepth--;
        GroupFrame frame = scopes.Frames[--_groupDepth];
        if (!frame.Recorded)
        {
            return;
        }

        _opacityDepth--;
        _clipLayer = frame.ClipLayer;
        UpdateMode();
        if (CommandCount - 1 == frame.Command && Placed == frame.Placed)
        {
            // Nothing was drawn in the group, and no hit region or native view was written: it leaves the list, as Avalonia rewinds an
            // empty scope. The group and the state of a region or a view stay (row R4e), and the renderer skips a layer with no bounds.
            CommandCount--;
            _usedColors--;
            _groupRecords--;
            if (scopes.Records[_groupRecords].Path >= 0)
            {
                _paths[--_usedPaths] = default;
            }

            return;
        }

        ref GroupRecord record = ref scopes.Records[frame.Record];
        record.Layer = frame.Overlap || frame.Text || record.Clip;
        record.Left = frame.Left;
        record.Top = frame.Top;
        record.Right = frame.Right;
        record.Bottom = frame.Bottom;

        // The layer of a clip has an opacity only when it is a path's that takes its node's.
        if (_nativeViewCount > frame.NativeViews && (!record.Clip || record.Alpha < 1))
        {
            FadeNativeViews(ref record, frame);
        }

        if (CommandCount == _commands.Length)
        {
            Grow();
        }

        _commands[CommandCount++] = CommandTag.Pop;
        _colors[_usedColors++] = 0;

        // The group's bounds are in physical pixels and cut to the clips of its children already, which hold the clips around it.
        if (_opacityDepth > 0)
        {
            AccumulateInGroup(frame.Left, frame.Top, frame.Right, frame.Bottom);
            if (frame.Text)
            {
                MarkText();
            }
        }
    }

    /// <summary>
    /// Appends a rounded rectangle with a border, filled with a paint, given in logical pixels (design §5.0, "Shapes, brushes, and
    /// shadows"). Its edges are on the nearest pixel at <see cref="Scale"/>, as <see cref="FillRect(float, float, float, float, Color)"/>
    /// puts them; the radii and the border's widths are multiplied by the scale and not rounded. A solid rectangle with no radius
    /// and no border is written as that solid rectangle.
    /// </summary>
    /// <param name="x">The left edge, in logical pixels.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="fill">The paint of the inside.</param>
    /// <param name="radii">The radius of each corner; when the two on a side sum past it, all are scaled down as CSS does.</param>
    /// <param name="border">The border, drawn inside the rectangle over the fill, or <see langword="null"/>.</param>
    public void FillRect(float x, float y, float width, float height, in Paint fill, in CornerRadii radii, Border? border = null)
    {
        if (fill.Gradient is null && border is null && radii.TopLeft == 0 && radii.TopRight == 0 && radii.BottomRight == 0 && radii.BottomLeft == 0)
        {
            FillRect(x, y, width, height, fill.Color);
            return;
        }

        if (_mode != 0)
        {
            FillShapeInScope(x, y, width, height, fill, radii, border);
            return;
        }

        FillShape<Outside>(x, y, width, height, fill, radii, border);
    }

    /// <summary>
    /// Appends a straight line as a filled rectangle whose thickness is a whole number of physical pixels, given in logical pixels
    /// (design §6.1.1): the nearest number, a half going to the greater one, and at least one. The line is then as thick at every place,
    /// where <see cref="FillRect(float, float, float, float, in Paint, in CornerRadii, Border?)"/> rounds each edge alone and draws a
    /// line of 1 with 1 or 2 pixels at 150 %. Inside a transform that does more than move by whole pixels, the line is drawn as given.
    /// </summary>
    /// <param name="x">The left edge, in logical pixels.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="axis">The side that is the thickness: <see cref="LineAxis.Height"/> for a horizontal line. With
    /// <see cref="LineAxis.None"/> the rectangle is drawn as it is given.</param>
    /// <param name="fill">The paint of the line.</param>
    /// <param name="radii">The radius of each corner. When only the corners on the edge that stays have one, and it is greater than the
    /// thickness, the line is that edge of a box with those corners, as the line along the bottom of a rounded field.</param>
    /// <param name="fromEnd"><see langword="true"/> to keep the bottom of a horizontal line, or the right of a vertical one, on its
    /// nearest pixel and thicken the line back from it; <see langword="false"/> to keep the top or the left.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="axis"/> is not a value of its enum.</exception>
    public void FillLine(
        float x,
        float y,
        float width,
        float height,
        LineAxis axis,
        in Paint fill,
        in CornerRadii radii = default,
        bool fromEnd = false
    )
    {
        if (axis > LineAxis.Height)
        {
            throw new ArgumentOutOfRangeException(nameof(axis), axis, "The axis is not a value of LineAxis.");
        }

        if (axis == LineAxis.None)
        {
            FillRect(x, y, width, height, fill, radii);
            return;
        }

        Rect line = LineBox(axis, new Rect(x, y, width, height), fromEnd);
        bool vertical = axis == LineAxis.Width;
        (float kept, float other) = (vertical, fromEnd) switch
        {
            (false, false) => (MathF.Max(radii.TopLeft, radii.TopRight), MathF.Max(radii.BottomLeft, radii.BottomRight)),
            (false, true) => (MathF.Max(radii.BottomLeft, radii.BottomRight), MathF.Max(radii.TopLeft, radii.TopRight)),
            (true, false) => (MathF.Max(radii.TopLeft, radii.BottomLeft), MathF.Max(radii.TopRight, radii.BottomRight)),
            (true, true) => (MathF.Max(radii.TopRight, radii.BottomRight), MathF.Max(radii.TopLeft, radii.BottomLeft)),
        };
        float over = kept - (vertical ? line.Width : line.Height);
        if (over <= 0 || other > 0)
        {
            FillRect(line.X, line.Y, line.Width, line.Height, fill, radii);
            return;
        }

        // A box as deep as the corners, cut to the line: a rectangle of the line's own thickness would shrink the corners to fit it.
        Rect deep = vertical
            ? line with
            {
                X = fromEnd ? line.X - over : line.X,
                Width = kept,
            }
            : line with
            {
                Y = fromEnd ? line.Y - over : line.Y,
                Height = kept,
            };
        PushClip(line.X, line.Y, line.Width, line.Height, default);
        FillRect(deep.X, deep.Y, deep.Width, deep.Height, fill, radii);
        Pop();
    }

    /// <summary>
    /// Returns a line's box with a whole number of pixels of thickness, measured from the edge that stays (design §6.1.1).
    /// <see cref="FillRect(float, float, float, float, Color)"/> leaves both edges where they are put here.
    /// </summary>
    /// <param name="axis">The side that is the thickness, not <see cref="LineAxis.None"/>.</param>
    /// <param name="box">The box, in logical pixels.</param>
    /// <param name="fromEnd"><see langword="true"/> when the right or the bottom edge stays. A line held at the end of its box has no
    /// other edge without a rounding error.</param>
    /// <returns>The box, or <paramref name="box"/> as it is where the scopes do not keep edges on pixels.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal Rect LineBox(LineAxis axis, Rect box, bool fromEnd)
    {
        if (!_snap)
        {
            return box;
        }

        (float start, float size) = axis == LineAxis.Width ? (box.X, box.Width) : (box.Y, box.Height);
        float pixels = PixelThickness.Round(size * Scale);
        float first = fromEnd ? RoundToPixel((start + size) * Scale) - pixels : RoundToPixel(start * Scale);
        return axis == LineAxis.Width
            ? box with
            {
                X = first / Scale,
                Width = pixels / Scale,
            }
            : box with
            {
                Y = first / Scale,
                Height = pixels / Scale,
            };
    }

    // The rounded rectangle, written by the path for no scope or for one: a copy of each, so that outside every scope the one check is
    // FillRect's own (row R4d).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void FillShapeInScope(float x, float y, float width, float height, in Paint fill, in CornerRadii radii, Border? border) =>
        FillShape<Inside>(x, y, width, height, fill, radii, border);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void FillShape<TScope>(float x, float y, float width, float height, in Paint fill, in CornerRadii radii, Border? border)
        where TScope : struct, IScope
    {
        float scale = Scale;
        ref ShapeRecord record = ref TScope.In
            ? ref AppendShapeInScope(CommandTag.Shape, x, y, width, height, fill.Color)
            : ref AppendShape(CommandTag.Shape, x, y, width, height, fill.Color);
        record = default;
        record.Radii = Scaled(Fitted(radii, width, height), scale);
        record.FillBrush = BrushIndex(fill.Gradient);
        record.BorderBrush = -1;
        if (border is { } edges)
        {
            BorderWidths widths = edges.Widths;
            var physical = new BorderWidths(widths.Left * scale, widths.Top * scale, widths.Right * scale, widths.Bottom * scale);

            // Whole pixels, where the edges are on pixels too, so that the inner edge is as sharp as the outer (row W3, design §6.1.1).
            record.BorderWidths = TScope.In && !_snap ? physical : PixelThickness.Round(physical);
            record.BorderColor = edges.Paint.Color.Packed;
            record.BorderBrush = BrushIndex(edges.Paint.Gradient);
        }

        // Here rather than in AppendShape, which a shadow shares: there the check kept the tag in one more saved register on every
        // call (R4c, in the machine code).
        if (TScope.In && Accumulates)
        {
            AccumulateLastRect();
        }
    }

    /// <summary>
    /// Appends the shadow of a rounded rectangle given in logical pixels (design §5.0, "Shapes, brushes, and shadows"). The shape's
    /// edges are on the nearest pixel, as the shape's own are; the offset, blur, and spread are multiplied by <see cref="Scale"/>
    /// and not rounded. Write an outer shadow before its shape, and an inset one after the shape's fill and before its border.
    /// </summary>
    /// <param name="x">The left edge of the shape that casts the shadow, in logical pixels.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="radii">The radius of each corner of the shape.</param>
    /// <param name="shadow">The shadow, with CSS's values.</param>
    public void DrawShadow(float x, float y, float width, float height, in CornerRadii radii, in BoxShadow shadow)
    {
        if (_mode != 0)
        {
            DrawShadowInScope(x, y, width, height, radii, shadow);
            return;
        }

        DrawShadow<Outside>(x, y, width, height, radii, shadow);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawShadowInScope(float x, float y, float width, float height, in CornerRadii radii, in BoxShadow shadow) =>
        DrawShadow<Inside>(x, y, width, height, radii, shadow);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void DrawShadow<TScope>(float x, float y, float width, float height, in CornerRadii radii, in BoxShadow shadow)
        where TScope : struct, IScope
    {
        float scale = Scale;
        ref ShapeRecord record = ref TScope.In
            ? ref AppendShapeInScope(CommandTag.Shadow, x, y, width, height, shadow.Color)
            : ref AppendShape(CommandTag.Shadow, x, y, width, height, shadow.Color);
        record = default;
        record.Radii = Scaled(Fitted(radii, width, height), scale);
        record.FillBrush = -1;
        record.BorderBrush = -1;
        record.Offset = shadow.Offset * scale;
        record.Sigma = shadow.BlurRadius * 0.5f * scale;
        record.Spread = shadow.Spread * scale;
        record.Inset = shadow.Inset;
        if (TScope.In && Accumulates)
        {
            // What the shadow draws: the shape for an inset one; the shape moved and grown by the spread, and three sigmas past
            // that, for an outer one (D3D11Renderer.WriteShadow's quad).
            ReadOnlySpan<float> rect = _rects.AsSpan(_usedRects - FloatsPerRect, FloatsPerRect);
            float grow = record.Inset ? 0 : record.Spread + (3 * record.Sigma);
            Vector2 move = record.Inset ? Vector2.Zero : record.Offset;
            AccumulateLocal(rect[0] + move.X - grow, rect[1] + move.Y - grow, rect[0] + rect[2] + move.X + grow, rect[1] + rect[3] + move.Y + grow);
        }
    }

    /// <summary>
    /// Appends a straight line between two points given in logical pixels (design §5.0, "The API of lines, ellipses, arcs, and the
    /// paint of text"). The line lies on the middle of the segment and is not put on pixels; draw a line that must sit on pixels,
    /// such as a separator, with <see cref="FillRect(float, float, float, float, Color)"/>. A line of length 0 draws only its caps,
    /// so nothing with <see cref="LineCap.Flat"/>.
    /// </summary>
    /// <param name="x1">The first end's x, in logical pixels.</param>
    /// <param name="y1">The first end's y.</param>
    /// <param name="x2">The second end's x.</param>
    /// <param name="y2">The second end's y.</param>
    /// <param name="stroke">How the line is drawn; its dashes start at the first end.</param>
    /// <exception cref="ArgumentOutOfRangeException">The stroke's width is negative or not a number.</exception>
    /// <exception cref="ArgumentException">The stroke's dash pattern is not valid.</exception>
    public void DrawLine(float x1, float y1, float x2, float y2, in Stroke stroke)
    {
        if (_mode != 0)
        {
            DrawLineInScope(x1, y1, x2, y2, stroke);
            return;
        }

        DrawLine<Outside>(x1, y1, x2, y2, stroke);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawLineInScope(float x1, float y1, float x2, float y2, in Stroke stroke) => DrawLine<Inside>(x1, y1, x2, y2, stroke);

    // A line moved by the scopes' move, when TScope has scopes.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void DrawLine<TScope>(float x1, float y1, float x2, float y2, in Stroke stroke)
        where TScope : struct, IScope
    {
        float scale = Scale;
        float width = StrokeWidth(stroke, scale, out Dash dash, out bool dashed);
        if (width == 0 || (x1 == x2 && y1 == y2 && stroke.Cap == LineCap.Flat))
        {
            return;
        }

        if (dash.Pattern is not null)
        {
            DrawLinePath(new Vector2(x1, y1), new Vector2(x2, y2), stroke);
            return;
        }

        float ax = TScope.In ? (x1 * scale) + _shift.X : x1 * scale;
        float ay = TScope.In ? (y1 * scale) + _shift.Y : y1 * scale;
        float bx = TScope.In ? (x2 * scale) + _shift.X : x2 * scale;
        float by = TScope.In ? (y2 * scale) + _shift.Y : y2 * scale;
        float half = width * 0.5f;
        ref CurveRecord record = ref AppendCurve<TScope>(CommandTag.Line, ax, ay, bx, by, stroke.Paint.Color, half);
        record = default;
        record.Brush = BrushIndex(stroke.Paint.Gradient);
        record.Box = new Vector4(MathF.Min(ax, bx) - half, MathF.Min(ay, by) - half, MathF.Abs(bx - ax) + width, MathF.Abs(by - ay) + width);
        record.Width = width;
        record.Cap = stroke.Cap;
        record.HasDash = dashed;
        record.Dash = dash;
    }

    /// <summary>
    /// Appends a filled ellipse given by its center and radii in logical pixels. An ellipse with a radius of 0 draws nothing.
    /// </summary>
    /// <param name="centerX">The center's x, in logical pixels.</param>
    /// <param name="centerY">The center's y.</param>
    /// <param name="radiusX">The radius along x.</param>
    /// <param name="radiusY">The radius along y.</param>
    /// <param name="fill">The paint; a gradient's fractions are of the ellipse's box.</param>
    /// <exception cref="ArgumentOutOfRangeException">A radius is negative or not a number.</exception>
    public void FillEllipse(float centerX, float centerY, float radiusX, float radiusY, in Paint fill)
    {
        if (_mode != 0)
        {
            FillEllipseInScope(centerX, centerY, radiusX, radiusY, fill);
            return;
        }

        FillEllipse<Outside>(centerX, centerY, radiusX, radiusY, fill);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void FillEllipseInScope(float centerX, float centerY, float radiusX, float radiusY, in Paint fill) =>
        FillEllipse<Inside>(centerX, centerY, radiusX, radiusY, fill);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void FillEllipse<TScope>(float centerX, float centerY, float radiusX, float radiusY, in Paint fill)
        where TScope : struct, IScope
    {
        CheckRadius(radiusX, nameof(radiusX));
        CheckRadius(radiusY, nameof(radiusY));
        if (radiusX == 0 || radiusY == 0)
        {
            return;
        }

        float scale = Scale;
        float cx = TScope.In ? (centerX * scale) + _shift.X : centerX * scale;
        float cy = TScope.In ? (centerY * scale) + _shift.Y : centerY * scale;
        float rx = radiusX * scale;
        float ry = radiusY * scale;
        ref CurveRecord record = ref AppendCurve<TScope>(CommandTag.FillEllipse, cx, cy, rx, ry, fill.Color, 0);
        record = default;
        record.Brush = BrushIndex(fill.Gradient);
        record.Box = new Vector4(cx - rx, cy - ry, 2 * rx, 2 * ry);
    }

    /// <summary>
    /// Appends the outline of an ellipse given by its center and radii in logical pixels. Its dashes start at the top
    /// and run clockwise. A radius or a width of 0 draws nothing.
    /// </summary>
    /// <param name="centerX">The center's x, in logical pixels.</param>
    /// <param name="centerY">The center's y.</param>
    /// <param name="radiusX">The radius along x, to the middle of the line.</param>
    /// <param name="radiusY">The radius along y.</param>
    /// <param name="stroke">How the outline is drawn; a gradient's fractions are of the ellipse's box grown by half the width.</param>
    /// <exception cref="ArgumentOutOfRangeException">A radius or the stroke's width is negative or not a number.</exception>
    /// <exception cref="ArgumentException">The dash pattern is not valid.</exception>
    public void DrawEllipse(float centerX, float centerY, float radiusX, float radiusY, in Stroke stroke)
    {
        if (_mode != 0)
        {
            DrawEllipseInScope(centerX, centerY, radiusX, radiusY, stroke);
            return;
        }

        DrawEllipse<Outside>(centerX, centerY, radiusX, radiusY, stroke);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawEllipseInScope(float centerX, float centerY, float radiusX, float radiusY, in Stroke stroke) =>
        DrawEllipse<Inside>(centerX, centerY, radiusX, radiusY, stroke);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void DrawEllipse<TScope>(float centerX, float centerY, float radiusX, float radiusY, in Stroke stroke)
        where TScope : struct, IScope
    {
        CheckRadius(radiusX, nameof(radiusX));
        CheckRadius(radiusY, nameof(radiusY));
        float scale = Scale;
        float width = StrokeWidth(stroke, scale, out Dash dash, out bool dashed);
        if (width == 0 || radiusX == 0 || radiusY == 0)
        {
            return;
        }

        if (dashed && (radiusX != radiusY || dash.Pattern is not null))
        {
            DrawArcPath(centerX, centerY, radiusX, radiusY, 0, 360, stroke);
            return;
        }

        if (dashed)
        {
            AppendArc<TScope>(CommandTag.Arc, centerX, centerY, radiusX, 0, MathF.Tau, stroke.Paint, width, stroke.Cap, dash);
            return;
        }

        float cx = TScope.In ? (centerX * scale) + _shift.X : centerX * scale;
        float cy = TScope.In ? (centerY * scale) + _shift.Y : centerY * scale;
        float rx = radiusX * scale;
        float ry = radiusY * scale;
        float half = width * 0.5f;
        ref CurveRecord record = ref AppendCurve<TScope>(CommandTag.StrokeEllipse, cx, cy, rx, ry, stroke.Paint.Color, half);
        record = default;
        record.Brush = BrushIndex(stroke.Paint.Gradient);
        record.Box = new Vector4(cx - rx - half, cy - ry - half, (2 * rx) + width, (2 * ry) + width);
        record.Width = width;
    }

    /// <summary>
    /// Appends an open arc of a circle, given in logical pixels and degrees: 0 degrees is up, and a positive sweep runs clockwise,
    /// as XylemUI's linear and conic gradients and CSS turn. A sweep of 360 degrees or more is a circle without caps; a sweep of 0
    /// draws only the caps. A radius or a width of 0 draws nothing.
    /// </summary>
    /// <param name="centerX">The center's x, in logical pixels.</param>
    /// <param name="centerY">The center's y.</param>
    /// <param name="radius">The radius, to the middle of the line.</param>
    /// <param name="startAngle">Where the arc starts, in degrees clockwise from up.</param>
    /// <param name="sweepAngle">How far it runs, in degrees: clockwise when positive, counterclockwise when negative.</param>
    /// <param name="stroke">
    /// How the arc is drawn; its dashes start at <paramref name="startAngle"/>, and a gradient's fractions are of the whole circle's
    /// box grown by half the width.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">The radius or the width is negative or not a number, or an angle is not a number.</exception>
    /// <exception cref="ArgumentException">The dash pattern is not valid.</exception>
    public void DrawArc(float centerX, float centerY, float radius, float startAngle, float sweepAngle, in Stroke stroke)
    {
        CheckRadius(radius, nameof(radius));
        CheckAngle(startAngle, nameof(startAngle));
        CheckAngle(sweepAngle, nameof(sweepAngle));
        float width = StrokeWidth(stroke, Scale, out Dash dash, out bool dashed);
        if (width == 0 || radius == 0 || (sweepAngle == 0 && stroke.Cap == LineCap.Flat))
        {
            return;
        }

        if (dash.Pattern is not null)
        {
            DrawArcPath(centerX, centerY, radius, radius, startAngle, sweepAngle, stroke);
            return;
        }

        float start = startAngle * (MathF.PI / 180);
        float sweep = sweepAngle * (MathF.PI / 180);
        if (_mode != 0)
        {
            AppendArc<Inside>(CommandTag.Arc, centerX, centerY, radius, start, sweep, stroke.Paint, width, stroke.Cap, dashed ? dash : null);
            return;
        }

        AppendArc<Outside>(CommandTag.Arc, centerX, centerY, radius, start, sweep, stroke.Paint, width, stroke.Cap, dashed ? dash : null);
    }

    /// <summary>
    /// Appends a filled sector of a circle: the part between the center and an arc, given as <see cref="DrawArc"/> gives one. A
    /// sweep of 360 degrees or more is the whole disc; a radius or a sweep of 0 draws nothing.
    /// </summary>
    /// <param name="centerX">The center's x, in logical pixels.</param>
    /// <param name="centerY">The center's y.</param>
    /// <param name="radius">The radius.</param>
    /// <param name="startAngle">Where the sector starts, in degrees clockwise from up.</param>
    /// <param name="sweepAngle">How far it runs, in degrees: clockwise when positive, counterclockwise when negative.</param>
    /// <param name="fill">The paint; a gradient's fractions are of the whole circle's box.</param>
    /// <exception cref="ArgumentOutOfRangeException">The radius is negative or not a number, or an angle is not a number.</exception>
    public void FillSector(float centerX, float centerY, float radius, float startAngle, float sweepAngle, in Paint fill)
    {
        CheckRadius(radius, nameof(radius));
        CheckAngle(startAngle, nameof(startAngle));
        CheckAngle(sweepAngle, nameof(sweepAngle));
        if (radius == 0 || sweepAngle == 0)
        {
            return;
        }

        // A whole disc is a circle, which has no seam where the sector's two sides would meet.
        if (MathF.Abs(sweepAngle) >= 360)
        {
            FillEllipse(centerX, centerY, radius, radius, fill);
            return;
        }

        float start = startAngle * (MathF.PI / 180);
        float sweep = sweepAngle * (MathF.PI / 180);
        if (_mode != 0)
        {
            AppendArc<Inside>(CommandTag.Sector, centerX, centerY, radius, start, sweep, fill, 0, LineCap.Flat, null);
            return;
        }

        AppendArc<Outside>(CommandTag.Sector, centerX, centerY, radius, start, sweep, fill, 0, LineCap.Flat, null);
    }

    /// <summary>
    /// Appends a run of glyphs in one color, whose coverage is already in the glyph atlas. An empty run appends nothing.
    /// </summary>
    /// <param name="glyphs">The glyphs.</param>
    /// <param name="color">The color of the text.</param>
    /// <param name="coverage">The kind of the glyphs' coverage: their pages are among the atlas's pages of this kind.</param>
    public void GlyphRun(ReadOnlySpan<GlyphInstance> glyphs, Color color, GlyphCoverage coverage = GlyphCoverage.Gray)
    {
        if (glyphs.IsEmpty)
        {
            return;
        }

        if (_mode != 0)
        {
            GlyphRunInScope(glyphs, color, coverage);
            return;
        }

        glyphs.CopyTo(ReserveGlyphs(glyphs.Length));
        AppendGlyphRun(glyphs.Length, color, coverage, -1);
    }

    /// <summary>
    /// Appends shaped text as glyph runs, placing each glyph on the pen: a glyph the atlas has is written now, and room is left for
    /// one it does not have yet, which <see cref="ResolveGlyphs"/> rasterizes with the other new glyphs of the frame (design §5.0.3,
    /// "Glyphs seen for the first time"; the atlas is uploaded after). Across the line a glyph is placed
    /// on a quarter of a pixel: its quad sits on the whole pixel, and the atlas holds the glyph drawn at the quarter
    /// (<see cref="GlyphPosition"/>). The baseline is a whole pixel. A color glyph (an emoji) is placed on the nearest whole pixel,
    /// and starts a run of its own kind where the kind changes (design §5.0.3, "Color glyphs"); otherwise the text is one run.
    /// Bilevel text (<paramref name="aliased"/>) puts every glyph on the nearest whole pixel and keeps the advances, so it is as
    /// wide as antialiased text (design §5.0.3, "When fonts are not smoothed").
    /// </summary>
    /// <param name="glyphs">The glyphs, from <see cref="TextShaper.Shape"/> with <paramref name="font"/>.</param>
    /// <param name="font">The font the glyphs were shaped with.</param>
    /// <param name="size">The size in logical pixels per em; the glyphs are drawn at it times <see cref="Scale"/>, not rounded.</param>
    /// <param name="atlas">The glyph atlas the renderer draws from.</param>
    /// <param name="x">The pen's start, in logical pixels.</param>
    /// <param name="baseline">The baseline, in logical pixels from the top.</param>
    /// <param name="color">The color of the text; a color glyph takes only its alpha, and its color for the layers in the text's color.</param>
    /// <param name="coverage">
    /// Grayscale, or ClearType where the window allows it (design §5.0.3, "ClearType"): the window decides it, not the text.
    /// </param>
    /// <param name="aliased">
    /// Whether the glyphs are bilevel, because the OS does not smooth the edges of fonts; the window decides it, as it does
    /// <paramref name="coverage"/>, which is then <see cref="GlyphCoverage.Gray"/>.
    /// </param>
    /// <returns>The advance of the text, in logical pixels (the sum of the glyph advances, unrounded), for a layout that adds it.</returns>
    /// <remarks>
    /// A glyph with no ink (a space) only moves the pen. A glyph larger than an atlas plot (<see cref="GlyphAtlas.PlotSize"/>) is
    /// not drawn (roadmap row T3). The returned advance does not depend on the atlas.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a positive number.</exception>
    /// <exception cref="ArgumentException"><paramref name="aliased"/> is set with ClearType coverage.</exception>
    public float DrawText(
        ReadOnlySpan<ShapedGlyph> glyphs,
        Font font,
        float size,
        GlyphAtlas atlas,
        float x,
        float baseline,
        Color color,
        GlyphCoverage coverage = GlyphCoverage.Gray,
        bool aliased = false
    ) =>
        _mode != 0
            ? DrawTextInScope(glyphs, font, size, atlas, x, baseline, color, -1, coverage, aliased)
            : DrawText<Outside>(glyphs, font, size, atlas, x, baseline, color, -1, coverage, aliased);

    /// <summary>
    /// Appends shaped text painted with a gradient over a box given in logical pixels, placed as
    /// <see cref="DrawText(ReadOnlySpan{ShapedGlyph}, Font, float, GlyphAtlas, float, float, Color, GlyphCoverage, bool)"/> places
    /// it (design §5.0, "The API of lines, ellipses, arcs, and the paint of text"). Each pixel takes the gradient's color there, and
    /// grayscale and ClearType coverage are corrected with that color. The box is the gradient's: a component passes its own (for
    /// text of several lines, the box of all of them), so that the gradient runs on across the lines, as CSS's
    /// <c>background-clip: text</c> takes the element's box.
    /// </summary>
    /// <param name="glyphs">The glyphs, from <see cref="TextShaper.Shape"/> with <paramref name="font"/>.</param>
    /// <param name="font">The font the glyphs were shaped with.</param>
    /// <param name="size">The size in logical pixels per em.</param>
    /// <param name="atlas">The glyph atlas the renderer draws from.</param>
    /// <param name="x">The pen's start, in logical pixels.</param>
    /// <param name="baseline">The baseline, in logical pixels from the top.</param>
    /// <param name="brush">The gradient.</param>
    /// <param name="boxX">The left edge of the gradient's box, in logical pixels.</param>
    /// <param name="boxY">The top edge of the box.</param>
    /// <param name="boxWidth">The width of the box.</param>
    /// <param name="boxHeight">The height of the box.</param>
    /// <param name="coverage">Grayscale, or ClearType where the window allows it.</param>
    /// <param name="aliased">Whether the glyphs are bilevel.</param>
    /// <returns>The advance of the text, in logical pixels.</returns>
    /// <remarks>
    /// A color glyph (an emoji) keeps its colors and takes the gradient's alpha. Its layers in the text's color are drawn in the
    /// brush's first color made opaque: the atlas holds them drawn, so their color cannot change from pixel to pixel.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="size"/> is not a positive number, or the box's edges are not numbers or its width or height is not a
    /// positive number.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="aliased"/> is set with ClearType coverage.</exception>
    public float DrawText(
        ReadOnlySpan<ShapedGlyph> glyphs,
        Font font,
        float size,
        GlyphAtlas atlas,
        float x,
        float baseline,
        GradientBrush brush,
        float boxX,
        float boxY,
        float boxWidth,
        float boxHeight,
        GlyphCoverage coverage = GlyphCoverage.Gray,
        bool aliased = false
    )
    {
        ArgumentNullException.ThrowIfNull(brush);
        bool edges = float.IsFinite(boxX) && float.IsFinite(boxY) && float.IsFinite(boxWidth) && float.IsFinite(boxHeight);
        if (!edges || !(boxWidth > 0) || !(boxHeight > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(boxWidth), "The box's edges are numbers and its width and height are positive.");
        }

        float scale = Scale;
        ShapeStreams streams = _shapeStreams ??= new ShapeStreams();
        if (_textPaintCount == streams.TextPaints.Length)
        {
            Array.Resize(ref streams.TextPaints, streams.TextPaints.Length * 2);
            GrowthCount++;
        }

        int paint = _textPaintCount++;
        Vector2 shift = _mode != 0 ? _shift : default;
        var box = new Vector4((boxX * scale) + shift.X, (boxY * scale) + shift.Y, boxWidth * scale, boxHeight * scale);
        streams.TextPaints[paint] = new TextPaint(BrushIndex(brush), box);
        Color first = brush.Stops[0].Color;
        return _mode != 0
            ? DrawTextInScope(glyphs, font, size, atlas, x, baseline, new Color(first.R, first.G, first.B), paint, coverage, aliased)
            : DrawText<Outside>(glyphs, font, size, atlas, x, baseline, new Color(first.R, first.G, first.B), paint, coverage, aliased);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private float DrawTextInScope(
        ReadOnlySpan<ShapedGlyph> glyphs,
        Font font,
        float size,
        GlyphAtlas atlas,
        float x,
        float baseline,
        Color color,
        int paint,
        GlyphCoverage coverage,
        bool aliased
    ) => DrawText<Inside>(glyphs, font, size, atlas, x, baseline, color, paint, coverage, aliased);

    // `color` is the text's color, which a color glyph's layers in the text's color take; `paint` is the text's gradient, or -1.
    // Inside a transform the renderer applies, the glyphs are drawn and placed at the transform's text scale, in pixels that much
    // smaller than the other commands' (row R4d); inside a move, moved by it.
    private float DrawText<TScope>(
        ReadOnlySpan<ShapedGlyph> glyphs,
        Font font,
        float size,
        GlyphAtlas atlas,
        float x,
        float baseline,
        Color color,
        int paint,
        GlyphCoverage coverage,
        bool aliased
    )
        where TScope : struct, IScope
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(atlas);
        float pixelSize = size * Scale;
        if (!(pixelSize > 0) || !float.IsFinite(pixelSize))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a positive number.");
        }

        if (aliased && coverage == GlyphCoverage.Rgb)
        {
            throw new ArgumentException("Bilevel text has no ClearType coverage.", nameof(aliased));
        }

        // Inside a scale of 0 the text has no size to draw at: nothing is written, and the advance is the text's.
        if (TScope.In && !(_textScale > 0))
        {
            long advance = 0;
            foreach (ShapedGlyph shaped in glyphs)
            {
                advance += shaped.XAdvance;
            }

            return advance * (size / font.UnitsPerEm);
        }

        // ClearType's coverage needs the pixels under the text, which a layer or a group's opacity hides, and which a transform
        // other than a move by whole pixels does not lay out as the subpixels (design §5.0.3, "ClearType"): there text is grayscale.
        if (TScope.In && coverage == GlyphCoverage.Rgb && TextIsGray)
        {
            coverage = GlyphCoverage.Gray;
        }

        // The pen moves in font units and is scaled once per glyph, so the rounding does not add up along the run. The pen and the
        // baseline are in physical pixels from here on (in the text's pixels inside a transform).
        if (TScope.In)
        {
            pixelSize *= _textScale;
            x = (x * Scale * _textScale) + _shift.X;
            baseline = (baseline * Scale * _textScale) + _shift.Y;
        }
        else
        {
            x *= Scale;
            baseline *= Scale;
        }

        float scale = pixelSize / font.UnitsPerEm;
        Span<GlyphInstance> destination = ReserveGlyphs(glyphs.Length);
        int first = GlyphCount;
        int written = 0;
        int runStart = 0;
        GlyphCoverage runCoverage = coverage;
        long pen = 0;
        foreach (ShapedGlyph shaped in glyphs)
        {
            float position = x + ((pen + shaped.XOffset) * scale);
            int subpixel = 0;
            int pixel = aliased ? GlyphPosition.Round(position) : GlyphPosition.Snap(position, out subpixel);
            var key = new GlyphKey(font, shaped.GlyphId, pixelSize, subpixel, coverage, Aliased: aliased);
            int row = (int)RoundToPixel(baseline - (shaped.YOffset * scale));
            GlyphLookup lookup = atlas.Lookup(key, color.Packed, out AtlasGlyph glyph);
            if (lookup == GlyphLookup.Found && glyph.Width > 0)
            {
                // A color glyph has its own kind of page and no subpixel steps: a new run where the kind changes, on a whole pixel.
                if (glyph.Coverage != runCoverage)
                {
                    if (written > runStart)
                    {
                        EndGlyphRun<TScope>(written - runStart, color, runCoverage, paint);
                        runStart = written;
                    }

                    runCoverage = glyph.Coverage;
                }

                destination[written++] = Place(glyph, position, pixel, row);
            }
            else if (lookup == GlyphLookup.Missing)
            {
                // Room for the glyph in a run of the text's own kind; ResolveGlyphs fills it, or drops it, and splits the run where
                // the glyph turns out to be a color glyph.
                if (runCoverage != coverage)
                {
                    if (written > runStart)
                    {
                        EndGlyphRun<TScope>(written - runStart, color, runCoverage, paint);
                        runStart = written;
                    }

                    runCoverage = coverage;
                }

                destination[written] = Pend(first + written, key, color, position, pixel, row);
                written++;
            }

            pen += shaped.XAdvance;
        }

        if (written > runStart)
        {
            EndGlyphRun<TScope>(written - runStart, color, runCoverage, paint);
        }

        return pen * (size / font.UnitsPerEm);
    }

    /// <summary>
    /// Rasterizes the glyphs <see cref="DrawText(ReadOnlySpan{ShapedGlyph}, Font, float, GlyphAtlas, float, float, Color, GlyphCoverage, bool)"/> left room for, together (on the atlas's worker threads when there are enough),
    /// and fills their room: a glyph with no ink or one the atlas refuses leaves the list, and a run splits where a glyph turns out
    /// to be a color glyph (design §5.0.3, "Glyphs seen for the first time"). Called once the list is built and before it is read;
    /// it does nothing when no glyph is pending, so a steady-state frame allocates nothing here.
    /// </summary>
    /// <param name="atlas">The atlas the pending glyphs were looked up in.</param>
    /// <exception cref="InvalidOperationException">A rasterizer could not draw a glyph.</exception>
    /// <exception cref="ObjectDisposedException">A font was disposed and its glyph is not in the atlas.</exception>
    public void ResolveGlyphs(GlyphAtlas atlas)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        if (_pendingCount > 0)
        {
            ResolveText(atlas);
        }

        if (_pendingShadows > 0)
        {
            ResolveShadows(atlas);
        }
    }

    private void ResolveText(GlyphAtlas atlas)
    {
        int requests = _resolve.RequestIndex.Count;
        if (_resolve.Resolved.Length < requests)
        {
            Array.Resize(ref _resolve.Resolved, Math.Max(requests, _resolve.Resolved.Length * 2));
            Array.Resize(ref _resolve.ResolvedFound, _resolve.Resolved.Length);
        }

        atlas.GetMany(_resolve.Requests.AsSpan(0, requests), _resolve.Resolved, _resolve.ResolvedFound);
        Rebuild();
        _pendingCount = 0;
        _resolve.RequestIndex.Clear();
    }

    /// <summary>
    /// Returns a reader over the commands written since the last <see cref="Reset"/>.
    /// </summary>
    /// <returns>The reader. It must not outlive the next write.</returns>
    public DisplayListReader GetReader()
    {
        if (HasPendingGlyphs)
        {
            Invariant.Fail("The display list has glyphs left for ResolveGlyphs; resolve them before reading the list.");
        }

        if (_scopeDepth > 0)
        {
            Invariant.Fail("The display list has a group, a clip, or a transform pushed and not popped; pop it before reading the list.");
        }

        return new(this);
    }

    /// <summary>Gets the tag of each command the frame wrote, in order.</summary>
    internal ReadOnlySpan<CommandTag> Commands => _commands.AsSpan(0, CommandCount);

    /// <summary>Gets the rectangle stream: the four floats of the geometry of each command that has one.</summary>
    internal ReadOnlySpan<float> Rects => _rects.AsSpan(0, _usedRects);

    /// <summary>Gets the color stream: one packed color per command.</summary>
    internal ReadOnlySpan<uint> Colors => _colors.AsSpan(0, _usedColors);

    /// <summary>Gets the number of glyphs of each glyph run.</summary>
    internal ReadOnlySpan<int> RunLengths => _runLengths.AsSpan(0, _usedRuns);

    /// <summary>Gets the coverage of each glyph run.</summary>
    internal ReadOnlySpan<GlyphCoverage> RunCoverages => _runCoverages.AsSpan(0, _usedRuns);

    /// <summary>Gets the paint of each glyph run, as an index into <see cref="TextPaints"/>, or -1 for a run of one color.</summary>
    internal ReadOnlySpan<int> RunPaints => _runPaints.AsSpan(0, _usedRuns);

    /// <summary>Gets the record of each opacity group and clip's layer, in the order they were pushed.</summary>
    internal ReadOnlySpan<GroupRecord> Groups => _scopes is null ? default : _scopes.Records.AsSpan(0, _groupRecords);

    /// <summary>Gets the record of each line, ellipse, arc, and sector.</summary>
    internal ReadOnlySpan<CurveRecord> Curves => _shapeStreams is null ? default : _shapeStreams.Curves.AsSpan(0, _usedCurves);

    /// <summary>Gets the paints of brushed text, which <see cref="RunPaints"/> index into.</summary>
    internal ReadOnlySpan<TextPaint> TextPaints => _shapeStreams is null ? default : _shapeStreams.TextPaints.AsSpan(0, _textPaintCount);

    /// <summary>Gets the glyphs of every glyph run, one run after another.</summary>
    internal ReadOnlySpan<GlyphInstance> Glyphs => _glyphs.AsSpan(0, GlyphCount);

    /// <summary>Gets the record of each Shape and Shadow command.</summary>
    internal ReadOnlySpan<ShapeRecord> Shapes => _shapeStreams is null ? default : _shapeStreams.Records.AsSpan(0, _usedShapes);

    /// <summary>
    /// Gets the rows the renderer writes for <see cref="Brushes"/> (<see cref="GradientBrush.RowCount"/>), counted as the brushes
    /// are added, so that the renderer grows its buffer without walking them.
    /// </summary>
    internal int BrushRowCount => _brushRows;

    /// <summary>Gets the gradients of the list, in the order of their first use.</summary>
    internal ReadOnlySpan<GradientBrush> Brushes => _shapeStreams is null ? default : _shapeStreams.Brushes.AsSpan(0, _brushCount);

    /// <summary>
    /// Rounds a value to the nearest whole pixel, a value halfway between two to the greater one (design §6.1.1, "Pixel snapping"):
    /// floor(x + ½), as WinUI's layout rounding and Chromium's <c>LayoutUnit::Round</c>. A value at most 1/256 pixel under the
    /// middle counts as the middle.
    /// </summary>
    /// <param name="value">The value, in physical pixels.</param>
    /// <returns>The rounded value.</returns>
    /// <remarks>
    /// <para>
    /// The tolerance is for the last bits of a float: at 125 % a baseline of 45.2 is 56.5 pixels, and 56.499996 when the font's ascent
    /// was summed another way. A scroll changes those bits too, so without it a row of text moved a pixel against its box.
    /// </para>
    /// <para>
    /// Written as ⌈⌊2x + 1/128⌋ / 2⌉, which keeps every whole number and every half. Adding ½ in float does not: past 2^23 the sum of
    /// an odd number is the next even one, which a long list's virtual coordinates reach (Issue #247).
    /// </para>
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static float RoundToPixel(float value)
    {
        // SSE4.1 rounds in one instruction (row W1, docs/benchmarks/w1-dpi.md); MathF is the path of a CPU without it.
        if (!Sse41.IsSupported)
        {
            return RoundToPixelScalar(value);
        }

        Vector128<float> halves = Sse41.RoundToNegativeInfinityScalar(Vector128.CreateScalarUnsafe(value + value + HalvesTolerance));
        return Sse41.RoundToPositiveInfinityScalar(Vector128.CreateScalarUnsafe(halves.ToScalar() * 0.5f)).ToScalar();
    }

    /// <summary>Rounds as <see cref="RoundToPixel(float)"/> does, on a CPU without SSE4.1.</summary>
    /// <param name="value">The value, in physical pixels.</param>
    /// <returns>The rounded value.</returns>
    internal static float RoundToPixelScalar(float value) => MathF.Ceiling(MathF.Floor(value + value + HalvesTolerance) * 0.5f);

    /// <summary>Rounds four values as <see cref="RoundToPixel(float)"/> does one.</summary>
    /// <param name="values">The values, in physical pixels.</param>
    /// <returns>The rounded values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<float> RoundToPixel(Vector128<float> values)
    {
        // Vector128.Floor and Ceiling are a call for each value in a NativeAOT binary for x64, whose instruction set does not promise
        // SSE4.1: eight calls, 41 ns a border on an Intel N100. Sse41.IsSupported asks the CPU, as for one value.
        Vector128<float> halves = values + values + Vector128.Create(HalvesTolerance);
        return Sse41.IsSupported
            ? Sse41.RoundToPositiveInfinity(Sse41.RoundToNegativeInfinity(halves) * 0.5f)
            : Vector128.Ceiling(Vector128.Floor(halves) * 0.5f);
    }

    // A glyph's quad: on the whole pixel of its quarter, or, for a color glyph, on the nearest whole pixel; its top from the row of
    // its baseline.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static GlyphInstance Place(in AtlasGlyph glyph, float position, int pixel, int row)
    {
        int left = (glyph.Coverage == GlyphCoverage.Color ? GlyphPosition.Round(position) : pixel) + glyph.BearingX;
        return new GlyphInstance(left, row - glyph.BearingY, glyph.Width, glyph.Height, glyph.Page, glyph.X, glyph.Y);
    }

    // Leaves room for a glyph the atlas does not have, for ResolveGlyphs; out of DrawText's loop, which a frame runs with all its
    // glyphs found.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private GlyphInstance Pend(int instance, in GlyphKey key, Color color, float position, int pixel, int row)
    {
        // The table of a list reset with glyphs still pending is emptied here, so that Reset only writes: a frame starts with cold
        // caches, where reading the table cost 100 ns (the draw-text --cold scenario of benchmarks/XylemUI.E2E, row T5).
        if (_pendingCount == 0)
        {
            _resolve.RequestIndex.Clear();
        }

        var request = new GlyphRequest(key, color.Packed);
        if (!_resolve.RequestIndex.TryGetValue(request, out int index))
        {
            index = _resolve.RequestIndex.Count;
            if (index == _resolve.Requests.Length)
            {
                Array.Resize(ref _resolve.Requests, _resolve.Requests.Length * 2);
            }

            _resolve.Requests[index] = request;
            _resolve.RequestIndex.Add(request, index);
        }

        if (_pendingCount == _resolve.Pending.Length)
        {
            Array.Resize(ref _resolve.Pending, _resolve.Pending.Length * 2);
        }

        _resolve.Pending[_pendingCount++] = new Pending(instance, index, position, pixel, row);
        return default;
    }

    // Writes the list again with the pending glyphs filled: a dropped glyph leaves its run, an empty run leaves the list, and a run
    // splits where the kind of its glyphs changes. Rectangles keep their place, and their stream is not touched.
    private void Rebuild()
    {
        // Each pending glyph can split its run in three, adding two runs.
        while (_commands.Length < CommandCount + (2 * _pendingCount))
        {
            Grow();
        }

        if (_resolve.NextCommands.Length != _commands.Length || _resolve.NextGlyphs.Length != _glyphs.Length)
        {
            _resolve.NextCommands = new CommandTag[_commands.Length];
            _resolve.NextColors = new uint[_colors.Length];
            _resolve.NextRunLengths = new int[_runLengths.Length];
            _resolve.NextRunCoverages = new GlyphCoverage[_runCoverages.Length];
            _resolve.NextRunPaints = new int[_runPaints.Length];
            _resolve.NextGlyphs = new GlyphInstance[_glyphs.Length];
            GrowthCount++;
        }

        int commands = 0;
        int colors = 0;
        int runs = 0;
        int glyphs = 0;
        int color = 0;
        int run = 0;
        int glyph = 0;
        int pending = 0;
        int groupRecord = 0;
        int stateRecord = 0;
        int open = 0;
        _brushedRuns = 0;
        for (int c = 0; c < CommandCount; c++)
        {
            CommandTag tag = _commands[c];
            if (tag != CommandTag.GlyphRun)
            {
                TrackScopes(tag, ref open, ref groupRecord, ref stateRecord);
                _resolve.NextCommands[commands++] = tag;
                _resolve.NextColors[colors++] = _colors[color++];
                continue;
            }

            uint packed = _colors[color++];
            GlyphCoverage kind = _runCoverages[run];
            int paint = _runPaints[run];
            int length = _runLengths[run++];
            int start = glyphs;
            GlyphCoverage segment = kind;
            for (int i = glyph; i < glyph + length; i++)
            {
                GlyphInstance instance;
                GlyphCoverage instanceKind = kind;
                if (pending < _pendingCount && _resolve.Pending[pending].Instance == i)
                {
                    Pending room = _resolve.Pending[pending++];
                    AtlasGlyph resolved = _resolve.Resolved[room.Request];
                    if (!_resolve.ResolvedFound[room.Request] || resolved.Width == 0)
                    {
                        continue;
                    }

                    instanceKind = resolved.Coverage;
                    instance = Place(resolved, room.Position, room.Pixel, room.Row);
                    if (open > 0 || _gathersInk)
                    {
                        Widen(open, new Vector4(instance.X, instance.Y, instance.X + instance.Width, instance.Y + instance.Height));
                    }
                }
                else
                {
                    instance = _glyphs[i];
                }

                if (glyphs > start && instanceKind != segment)
                {
                    EmitRun(ref commands, ref colors, ref runs, packed, segment, paint, glyphs - start);
                    start = glyphs;
                }

                segment = instanceKind;
                _resolve.NextGlyphs[glyphs++] = instance;
            }

            if (glyphs > start)
            {
                EmitRun(ref commands, ref colors, ref runs, packed, segment, paint, glyphs - start);
            }

            glyph += length;
        }

        (_commands, _resolve.NextCommands) = (_resolve.NextCommands, _commands);
        (_colors, _resolve.NextColors) = (_resolve.NextColors, _colors);
        (_runLengths, _resolve.NextRunLengths) = (_resolve.NextRunLengths, _runLengths);
        (_runCoverages, _resolve.NextRunCoverages) = (_resolve.NextRunCoverages, _runCoverages);
        (_runPaints, _resolve.NextRunPaints) = (_resolve.NextRunPaints, _runPaints);
        (_glyphs, _resolve.NextGlyphs) = (_resolve.NextGlyphs, _glyphs);
        CommandCount = commands;
        _usedColors = colors;
        _usedRuns = runs;
        GlyphCount = glyphs;
    }

    // Keeps the scopes open while the commands are walked, innermost last: a group by its record, a state as -2 less its record (row
    // R4d).
    private void TrackScopes(CommandTag tag, ref int open, ref int groupRecord, ref int stateRecord)
    {
        if (tag is CommandTag.PushOpacity or CommandTag.PushState)
        {
            ScopeStreams scopes = _scopes!;
            if (open == scopes.Open.Length)
            {
                Array.Resize(ref scopes.Open, scopes.Open.Length * 2);
            }

            scopes.Open[open++] = tag == CommandTag.PushOpacity ? groupRecord++ : -2 - stateRecord++;
        }
        else if (tag == CommandTag.Pop)
        {
            open--;
        }
    }

    // Adds a glyph that ResolveGlyphs placed, given its left, top, right, and bottom, to the bounds of the `open` groups around it,
    // through the innermost state around it.
    private void Widen(int open, in Vector4 glyph)
    {
        ScopeStreams scopes = _scopes!;
        ReadOnlySpan<int> scopesOpen = scopes.Open.AsSpan(0, open);
        int state = -1;
        for (int i = scopesOpen.Length - 1; i >= 0 && state < 0; i--)
        {
            state = scopesOpen[i] < 0 ? -2 - scopesOpen[i] : -1;
        }

        Vector4 bounds = GlyphBounds(glyph, state);
        if (bounds.Z <= bounds.X || bounds.W <= bounds.Y)
        {
            return;
        }

        if (_gathersInk)
        {
            _ink = Union(_ink, bounds);
        }

        foreach (int index in scopesOpen)
        {
            if (index < 0)
            {
                continue;
            }

            ref GroupRecord record = ref scopes.Records[index];
            record.Left = Lesser(record.Left, bounds.X);
            record.Top = Lesser(record.Top, bounds.Y);
            record.Right = Greater(record.Right, bounds.Z);
            record.Bottom = Greater(record.Bottom, bounds.W);
        }
    }

    // A run of the rebuilt list. The runs a color glyph splits a run into keep its paint, so brushed text keeps its gradient on
    // both sides (design §5.0, "The API of lines, ellipses, arcs, and the paint of text").
    private void EmitRun(ref int commands, ref int colors, ref int runs, uint color, GlyphCoverage coverage, int paint, int count)
    {
        _resolve.NextCommands[commands++] = CommandTag.GlyphRun;
        _resolve.NextColors[colors++] = color;
        _resolve.NextRunCoverages[runs] = coverage;
        _resolve.NextRunPaints[runs] = paint;
        _resolve.NextRunLengths[runs++] = count;
        if (paint >= 0)
        {
            _brushedRuns++;
        }
    }

    // Room for `count` glyphs after the used ones; they count as used only when EndGlyphRun closes the run.
    private Span<GlyphInstance> ReserveGlyphs(int count)
    {
        if (GlyphCount + count > _glyphs.Length)
        {
            GrowGlyphs(GlyphCount + count);
        }

        return _glyphs.AsSpan(GlyphCount, count);
    }

    // The stroke's width in physical pixels, 0 for none, and its dash pattern in physical pixels.
    private static float StrokeWidth(in Stroke stroke, float scale, out Dash dash, out bool dashed)
    {
        StrokeValues.Check(stroke, nameof(stroke));
        dashed = stroke.Dash is not null;
        dash = default;
        if (stroke.Dash is { } pattern)
        {
            dash = pattern.Pattern is null ? new Dash(pattern.On * scale, pattern.Off * scale, pattern.Offset * scale) : pattern;
        }

        return stroke.Width * scale;
    }

    private static void CheckRadius(float radius, string name)
    {
        if (!(radius >= 0) || !float.IsFinite(radius))
        {
            throw new ArgumentOutOfRangeException(name, radius, "The radius is not a number at or above 0.");
        }
    }

    private static void CheckAngle(float angle, string name)
    {
        if (!float.IsFinite(angle))
        {
            throw new ArgumentOutOfRangeException(name, angle, "The angle is not a number.");
        }
    }

    // An arc or a sector given in radians, written running clockwise: a counterclockwise one starts at its other end, and its
    // dashes move so that they lie where they would from its own start. A sweep of a whole turn or more is a circle.
    private void AppendArc<TScope>(
        CommandTag tag,
        float centerX,
        float centerY,
        float radius,
        float start,
        float sweep,
        in Paint paint,
        float width,
        LineCap cap,
        Dash? dash
    )
        where TScope : struct, IScope
    {
        float scale = Scale;
        float cx = TScope.In ? (centerX * scale) + _shift.X : centerX * scale;
        float cy = TScope.In ? (centerY * scale) + _shift.Y : centerY * scale;
        float r = radius * scale;
        Dash pattern = dash ?? default;
        if (MathF.Abs(sweep) >= MathF.Tau)
        {
            sweep = MathF.Tau;
        }
        else if (sweep < 0)
        {
            start += sweep;
            sweep = -sweep;
            if (dash is not null)
            {
                // Dash j of the reversed arc lies at [L + o - on - jP, L + o - jP] from the new start: the pattern from there, with
                // the offset on - L - o modulo the period P.
                float period = pattern.On + pattern.Off;
                float moved = (pattern.On - (sweep * r) - pattern.Offset) % period;
                pattern = pattern with { Offset = moved < 0 ? moved + period : moved };
            }
        }

        start %= MathF.Tau;
        float half = width * 0.5f;
        ref CurveRecord record = ref AppendCurve<TScope>(tag, cx, cy, r, 0, paint.Color, half);
        record = default;
        record.Brush = BrushIndex(paint.Gradient);
        record.Box = new Vector4(cx - r - half, cy - r - half, (2 * r) + width, (2 * r) + width);
        record.Width = width;
        record.Cap = cap;
        record.HasDash = dash is not null;
        record.Dash = pattern;
        record.StartAngle = start < 0 ? start + MathF.Tau : start;
        record.SweepAngle = sweep;
    }

    // A line, an ellipse, an arc, or a sector: its geometry in the rectangle stream, its color, and the record it fills in. In a
    // group, what it draws is the renderer's quad: the shape grown by half its width, the caps, and a pixel of antialiasing.
    private ref CurveRecord AppendCurve<TScope>(CommandTag tag, float a, float b, float c, float d, Color color, float half)
        where TScope : struct, IScope
    {
        if (CommandCount == _commands.Length)
        {
            Grow();
        }

        _commands[CommandCount++] = tag;
        Span<float> rect = _rects.AsSpan(_usedRects, FloatsPerRect);
        rect[0] = a;
        rect[1] = b;
        rect[2] = c;
        rect[3] = d;
        _usedRects += FloatsPerRect;
        _colors[_usedColors++] = color.Packed;
        if (TScope.In && Accumulates)
        {
            float margin = (half * 1.4143f) + 1;
            if (tag == CommandTag.Line)
            {
                AccumulateLocal(Lesser(a, c) - margin, Lesser(b, d) - margin, Greater(a, c) + margin, Greater(b, d) + margin);
            }
            else
            {
                float ry = tag is CommandTag.FillEllipse or CommandTag.StrokeEllipse ? d : c;
                AccumulateLocal(a - c - margin, b - ry - margin, a + c + margin, b + ry + margin);
            }
        }

        ShapeStreams streams = _shapeStreams ??= new ShapeStreams();
        if (_usedCurves == streams.Curves.Length)
        {
            Array.Resize(ref streams.Curves, streams.Curves.Length * 2);
            GrowthCount++;
        }

        return ref streams.Curves[_usedCurves++];
    }

    // CSS's overlapping curves (CSS Backgrounds 3, 5.5; Skia's SkRRect::scaleRadii, which Flutter and Avalonia draw with): when
    // the two radii on a side sum past it, every radius is scaled by the smallest ratio of a side to its sum.
    private static CornerRadii Fitted(in CornerRadii radii, float width, float height)
    {
        float top = radii.TopLeft + radii.TopRight;
        float bottom = radii.BottomLeft + radii.BottomRight;
        float left = radii.TopLeft + radii.BottomLeft;
        float right = radii.TopRight + radii.BottomRight;
        float f = 1;
        f = top > width ? MathF.Min(f, width / top) : f;
        f = bottom > width ? MathF.Min(f, width / bottom) : f;
        f = left > height ? MathF.Min(f, height / left) : f;
        f = right > height ? MathF.Min(f, height / right) : f;
        return f < 1 ? new CornerRadii(radii.TopLeft * f, radii.TopRight * f, radii.BottomRight * f, radii.BottomLeft * f) : radii;
    }

    private static CornerRadii Scaled(in CornerRadii radii, float scale) =>
        new(radii.TopLeft * scale, radii.TopRight * scale, radii.BottomRight * scale, radii.BottomLeft * scale);

    // A Shape or Shadow command: its rectangle with each edge on a pixel, its color, and the record it fills in.
    private ref ShapeRecord AppendShape(CommandTag tag, float x, float y, float width, float height, Color color)
    {
        if (CommandCount == _commands.Length)
        {
            Grow();
        }

        float scale = Scale;
        float left = RoundToPixel(x * scale);
        float top = RoundToPixel(y * scale);
        _commands[CommandCount++] = tag;
        Span<float> rect = _rects.AsSpan(_usedRects, FloatsPerRect);
        rect[0] = left;
        rect[1] = top;
        rect[2] = RoundToPixel((x + width) * scale) - left;
        rect[3] = RoundToPixel((y + height) * scale) - top;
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

    // The brush's place among the frame's brushes, adding it the first time the frame uses it; -1 for none. The brush keeps the
    // frame and the place it was given, so a brush used many times is found without a lookup.
    private int BrushIndex(GradientBrush? brush)
    {
        if (brush is null)
        {
            return -1;
        }

        if (_brushCount == 0)
        {
            _brushFrame = Interlocked.Increment(ref _brushFrames);
        }

        if (brush.ListFrame == _brushFrame)
        {
            return brush.ListIndex;
        }

        ShapeStreams streams = _shapeStreams!;
        if (_brushCount == streams.Brushes.Length)
        {
            Array.Resize(ref streams.Brushes, streams.Brushes.Length * 2);
            GrowthCount++;
        }

        brush.ListFrame = _brushFrame;
        brush.ListIndex = _brushCount;
        streams.Brushes[_brushCount] = brush;
        _brushRows += brush.RowCount;
        return _brushCount++;
    }

    // Text makes its group a layer: whether its glyphs overlap cannot be told. The glyphs placed now add their quads to the group's
    // bounds (EndGlyphRunInScope); ResolveGlyphs adds the ones it places.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EndGlyphRun<TScope>(int count, Color color, GlyphCoverage coverage, int paint)
        where TScope : struct, IScope
    {
        if (TScope.In)
        {
            EndGlyphRunInScope(count, color, coverage, paint);
            return;
        }

        AppendGlyphRun(count, color, coverage, paint);
    }

    private void AppendGlyphRun(int count, Color color, GlyphCoverage coverage, int paint)
    {
        if (CommandCount == _commands.Length)
        {
            Grow();
        }

        _commands[CommandCount++] = CommandTag.GlyphRun;
        _colors[_usedColors++] = color.Packed;
        _runCoverages[_usedRuns] = coverage;
        _runPaints[_usedRuns] = paint;
        _runLengths[_usedRuns++] = count;
        GlyphCount += count;
        if (paint >= 0)
        {
            _brushedRuns++;
        }
    }

    // The lesser and the greater of two bounds, as one minss or maxss. MathF.Min and MathF.Max order NaN and -0 in about 13
    // instructions each; these made a child of a group about 2.4 ns cheaper (R4c, 1,000 rectangles in one group).
    private static float Lesser(float a, float b) => a < b ? a : b;

    private static float Greater(float a, float b) => a > b ? a : b;

    // Adds the rectangle just written to the innermost group, through the scopes' transform and clips; out of line, so that FillRect
    // outside groups stays as it was.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AccumulateLastRect()
    {
        ReadOnlySpan<float> rect = _rects.AsSpan(_usedRects - FloatsPerRect, FloatsPerRect);
        if (_state < 0)
        {
            // No clip and no transform the renderer applies: the rectangle is in physical pixels already.
            Accumulate(rect[0], rect[1], rect[0] + rect[2], rect[1] + rect[3]);
            return;
        }

        AccumulateLocal(rect[0], rect[1], rect[0] + rect[2], rect[1] + rect[3]);
    }

    // Adds a command's bounds to the list's ink and to the innermost recorded group.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Accumulate(float left, float top, float right, float bottom)
    {
        if (_gathersInk)
        {
            _ink = Union(_ink, new Vector4(left, top, right, bottom));
        }

        AccumulateInGroup(left, top, right, bottom);
    }

    // Adds a child's bounds to the innermost recorded group: the child overlaps the ones before it when it meets their union.
    // Inlined: the call cost a child about 0.6 ns more (R4c, 1,000 rectangles in one group).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AccumulateInGroup(float left, float top, float right, float bottom)
    {
        Span<GroupFrame> frames = _scopes!.Frames.AsSpan(0, _groupDepth);
        for (int i = frames.Length - 1; i >= 0; i--)
        {
            ref GroupFrame frame = ref frames[i];
            if (!frame.Recorded)
            {
                continue;
            }

            frame.Overlap |= left < frame.Right && right > frame.Left && top < frame.Bottom && bottom > frame.Top;
            frame.Left = Lesser(frame.Left, left);
            frame.Top = Lesser(frame.Top, top);
            frame.Right = Greater(frame.Right, right);
            frame.Bottom = Greater(frame.Bottom, bottom);
            return;
        }
    }

    // Text inside a group makes every group around it a layer: a group around it cannot tell whether the text overlaps its other
    // children before ResolveGlyphs places the new glyphs.
    private void MarkText()
    {
        foreach (ref GroupFrame frame in _scopes!.Frames.AsSpan(0, _groupDepth))
        {
            frame.Text |= frame.Recorded;
        }
    }

    // Every per-command stream grows with the command array, so one check per command is enough (the fast path stays one
    // comparison). The glyph stream has its own length, so it grows on its own.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Grow()
    {
        int capacity = _commands.Length * 2;
        Array.Resize(ref _commands, capacity);
        Array.Resize(ref _rects, capacity * FloatsPerRect);
        Array.Resize(ref _colors, capacity);
        Array.Resize(ref _runLengths, capacity);
        Array.Resize(ref _runCoverages, capacity);
        Array.Resize(ref _runPaints, capacity);
        GrowthCount++;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void GrowGlyphs(int needed)
    {
        Array.Resize(ref _glyphs, Math.Max(needed, _glyphs.Length * 2));
        GrowthCount++;
    }

    // The records of the Shape and Shadow commands, and the gradients they use, in the order of their first use in the frame; the
    // records of the curves, of the paints of text, and of the images.
    private sealed class ShapeStreams
    {
        public ShapeRecord[] Records = new ShapeRecord[64];
        public GradientBrush[] Brushes = new GradientBrush[16];
        public CurveRecord[] Curves = new CurveRecord[64];
        public TextPaint[] TextPaints = new TextPaint[16];
        public ImageRecord[] Images = new ImageRecord[16];
        public ExternalSurface?[] Surfaces = [];
    }

    // The scopes pushed and not popped, innermost last: the kind of each, and the frames of the groups and of the clips and
    // transforms among them. The records of the frame's groups, states, and clips, in the order of their pushes; and the groups and
    // states open while Rebuild writes the list again (a state as -2 less its index).
    private sealed class ScopeStreams
    {
        public ScopeKind[] Kinds = new ScopeKind[8];

        // The number of each open scope's push, by depth: DrawingScope tells a later push at the same depth from its own.
        public int[] Pushes = new int[8];
        public GroupFrame[] Frames = new GroupFrame[8];
        public GroupRecord[] Records = new GroupRecord[16];
        public StateFrame[] StateFrames = new StateFrame[8];
        public StateRecord[] States = new StateRecord[8];
        public ClipCommand[] Clips = new ClipCommand[8];
        public int[] Open = new int[8];
    }

    // A group pushed and not popped: whether it is recorded (its alpha is below 1), its command and record, the union of its
    // children's bounds, and whether they overlap or hold text.
    private struct GroupFrame
    {
        public bool Recorded;
        public int Command;
        public int Record;
        public float Left;
        public float Top;
        public float Right;
        public float Bottom;
        public bool Overlap;
        public bool Text;
        public int Placed;
        public int NativeViews;
        public int ClipLayer;
    }

    /// <summary>
    /// Whether a command is written inside a group, a clip, or a transform (row R4d): each command has a copy for each, so that outside
    /// every scope it checks one field.
    /// </summary>
    private interface IScope
    {
        /// <summary>
        /// Gets a value indicating whether the command is written inside a scope.
        /// </summary>
        static abstract bool In { get; }
    }

    // Outside every scope: written as before groups, clips, and transforms.
    private readonly struct Outside : IScope
    {
        public static bool In => false;
    }

    // Inside a scope: moved, kept off pixels, or added to a group's bounds as the scopes ask.
    private readonly struct Inside : IScope
    {
        public static bool In => true;
    }

    // A glyph DrawText left room for: its instance, its request, and where it goes once its box is known.
    private readonly record struct Pending(int Instance, int Request, float Position, int Pixel, int Row)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Pending";
            }

            var text = RecordText.Begin("Pending");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    // The glyphs DrawText left room for, in the order of their instances; the distinct glyphs they ask the atlas for, with each one's
    // index in Requests, and the atlas's answers; and the streams Rebuild writes the resolved list into, then swaps with the list's
    // own, made the first time they are needed.
    private sealed class Resolution
    {
        public readonly Dictionary<GlyphRequest, int> RequestIndex = [];
        public Pending[] Pending = new Pending[64];
        public GlyphRequest[] Requests = new GlyphRequest[64];
        public AtlasGlyph[] Resolved = new AtlasGlyph[64];
        public bool[] ResolvedFound = new bool[64];
        public CommandTag[] NextCommands = [];
        public uint[] NextColors = [];
        public int[] NextRunLengths = [];
        public GlyphCoverage[] NextRunCoverages = [];
        public int[] NextRunPaints = [];
        public GlyphInstance[] NextGlyphs = [];
    }
}
