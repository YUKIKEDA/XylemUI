using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// Decides how each path of a window's lists is drawn (design §5.0, "Small paths painted once"): a small one that does not change is
/// painted once on the CPU into the window's glyph atlas and drawn from there, as a glyph is. One that moves is drawn by the paths' shaders;
/// so is a large one. Until the shaders are ready, everything is painted.
/// </summary>
internal sealed class PathImages
{
    /// <summary>
    /// The most a frame paints once the shaders are ready, in pixels (<see cref="PathPainter.TryPaint"/>'s cost).
    /// </summary>
    internal const int MostCost = 32 * 1024;

    /// <summary>
    /// The widest and highest path that is painted as its shaders would draw it, in pixels: what fits a plot of the atlas. A larger one,
    /// painted while the shaders are made ready, is painted by its areas alone.
    /// </summary>
    internal const int MostExact = 254;

    // An image is made for a place in steps of this part of a pixel.
    private const int Steps = 256;

    // How many draws an image is remembered that none of them used, and every how many draws the others are forgotten.
    private const int KeptFrames = 1024;
    private const int SweepFrames = 256;

    private readonly Dictionary<Key, Entry> _entries = [];
    private readonly Dictionary<PathGeometry, Use> _uses = [];
    private PathPainter _painter = new();
    private PathShadowPainter? _shadows;
    private byte[] _pixels = [];
    private long _frame = 2;
    private int _unpainted;
    private int _left = MostCost;
    private int _cost;

    /// <summary>
    /// Gets how many images were painted, for the tests of what a frame paints again.
    /// </summary>
    internal int PaintCount { get; private set; }

    /// <summary>
    /// Gets how many forms of paths are remembered.
    /// </summary>
    internal int Count => _entries.Count;

    /// <summary>
    /// Decides the form of every path of a list, and paints the images that are missing. Called before the atlas is uploaded.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="atlas">The window's atlas, or null for a renderer without one, which paints no image.</param>
    /// <param name="isReady">Whether the paths' shaders can be drawn with without a stop.</param>
    internal void Prepare(DisplayList list, GlyphAtlas? atlas, bool isReady)
    {
        Span<PathRecord> paths = list.PathsToPrepare;
        for (int i = 0; i < paths.Length; i++)
        {
            ref PathRecord record = ref paths[i];
            if (record.IsCutOut)
            {
                // A shadow has no image of its own: it is blurred in layers, or painted with its shape for the draw.
                ref PathRecord cast = ref paths[++i];
                record.Form = cast.Form = isReady ? PathForm.Cells : PathForm.None;
                if (!isReady && TryPlaceShadow(list, ref record, ref cast))
                {
                    record.Form = PathForm.Painted;
                }

                continue;
            }

            if (!(record.Span > 0) || !TryPlace(list, ref record, out Matrix3x2 place, out ushort step))
            {
                record.Form = PathForm.None;
                continue;
            }

            int most = (atlas?.PlotSize ?? 0) - 2;
            bool isSmall = record.PlaceWidth <= most && record.PlaceHeight <= most;
            record.Form =
                isSmall && TryFind(list, ref record, atlas!, place, step, isReady) ? PathForm.Image
                : isReady ? PathForm.Cells
                : PathForm.Painted;
        }
    }

    /// <summary>
    /// Returns whether a path is painted by its areas alone while the shaders are not ready.
    /// </summary>
    /// <param name="record">The path, with its place.</param>
    /// <returns><see langword="true"/> for a large one with smooth edges.</returns>
    internal static bool IsLight(in PathRecord record) => !record.IsAliased && (record.PlaceWidth > MostExact || record.PlaceHeight > MostExact);

    /// <summary>
    /// Ends the draw of the window: what the next draws without a change is painted then.
    /// </summary>
    internal void EndFrame()
    {
        _frame++;
        _left = MostCost;
        if (_frame % SweepFrames == 0 || _unpainted > 256)
        {
            Sweep();
        }
    }

    /// <summary>
    /// Lets the memory go that painting large paths took, once the paths' shaders are ready.
    /// </summary>
    internal void Trim()
    {
        _painter = new PathPainter();
        _shadows = null;
        _pixels = [];
    }

    /// <summary>
    /// Paints the part of a path that is in a rectangle of the frame, for a draw at once.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="record">The path, whose form is <see cref="PathForm.Painted"/>.</param>
    /// <param name="part">The left and top edges of the rectangle, in pixels of the frame, its width, and its height.</param>
    /// <param name="isExact">Whether a large path is painted as its shaders would draw it, and not by its areas alone.</param>
    /// <returns>The coverage of its pixels, row by row, valid until the next call.</returns>
    internal ReadOnlySpan<byte> Paint(DisplayList list, in PathRecord record, in Vector4 part, bool isExact)
    {
        Matrix3x2 place = PlaceOf(list, record);
        Vector2 origin = Whole(place);
        place.Translation = OnStep(place.Translation - origin) + origin - new Vector2(part.X, part.Y);
        _ = TryPaint(list, record, place, (int)part.Z, (int)part.W, isExact, int.MaxValue, out ReadOnlySpan<byte> pixels);
        return pixels;
    }

    /// <summary>
    /// Paints the part of a path's shadow that is in a rectangle of the frame, for a draw at once.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="index">The index of the shape the shadow is not drawn in.</param>
    /// <param name="part">The left and top edges of the rectangle, in pixels of the frame, its width, and its height.</param>
    /// <param name="isExact">Whether a large shape is painted as its shaders would draw it, and not by its areas alone.</param>
    /// <returns>The coverage of its pixels, row by row, valid until the next call.</returns>
    internal ReadOnlySpan<byte> PaintShadow(DisplayList list, int index, in Vector4 part, bool isExact)
    {
        ref readonly PathRecord shape = ref list.Paths[index];
        ref readonly PathRecord cast = ref list.Paths[index + 1];
        PathBlur blur = list.PathShadows[shape.Shadow].Blur;
        return (_shadows ??= new PathShadowPainter()).Paint(shape, PlaceOf(list, shape), cast, PlaceOf(list, cast), blur, list, part, isExact, this);
    }

    /// <summary>
    /// Paints a path of a shadow.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="record">The path.</param>
    /// <param name="place">From its logical pixels to those of the picture.</param>
    /// <param name="width">The picture's width.</param>
    /// <param name="height">The picture's height.</param>
    /// <param name="isExact">Whether a large path is painted as its shaders would draw it, and not by its areas alone.</param>
    /// <returns>The coverage of its pixels, row by row, to be changed until the next call.</returns>
    internal Span<byte> PaintWhole(DisplayList list, scoped in PathRecord record, scoped in Matrix3x2 place, int width, int height, bool isExact)
    {
        _ = TryPaint(list, record, place, width, height, isExact, int.MaxValue, out _);
        return _pixels.AsSpan(0, width * height);
    }

    // What a shadow reaches, in whole pixels of the frame.
    private static bool TryPlaceShadow(DisplayList list, ref PathRecord shape, ref PathRecord cast)
    {
        Vector2 reach = list.PathShadows[shape.Shadow].Blur.Reach + Vector2.One;
        Vector4 box = PathShadowPainter.Outward(PathShadowPainter.BoxOf(cast, list.Scale, cast.Transform), reach.X, reach.Y);
        (shape.PlaceLeft, shape.PlaceTop, shape.PlaceWidth, shape.PlaceHeight) = (box.X, box.Y, box.Z - box.X, box.W - box.Y);
        (cast.PlaceWidth, cast.PlaceHeight) = (shape.PlaceWidth, shape.PlaceHeight);
        return shape.Span > 0 && !PathShadowPainter.IsEmpty(box) && float.IsFinite(Vector4.Dot(box, Vector4.One));
    }

    // From the path's logical pixels to those of the frame.
    private static Matrix3x2 PlaceOf(DisplayList list, in PathRecord record) =>
        new Matrix3x2(list.Scale, 0, 0, list.Scale, record.Offset.X, record.Offset.Y) * record.Transform;

    private static Vector2 Whole(in Matrix3x2 place) => new(MathF.Floor(place.M31), MathF.Floor(place.M32));

    private static Vector2 OnStep(Vector2 part) => new(MathF.Floor(part.X * Steps) / Steps, MathF.Floor(part.Y * Steps) / Steps);

    // The path's box in whole pixels of the frame, and the transform into the picture of that box, from the step of a pixel it is on.
    private static bool TryPlace(DisplayList list, ref PathRecord record, out Matrix3x2 place, out ushort step)
    {
        place = PlaceOf(list, record);
        Vector2 whole = Whole(place);
        Vector2 part = OnStep(place.Translation - whole);
        step = (ushort)(((int)(part.X * Steps) << 8) | (int)(part.Y * Steps));
        place.Translation = part;
        var a = Vector2.Transform(record.Low, place);
        var b = Vector2.Transform(record.High, place);
        var c = Vector2.Transform(new Vector2(record.Low.X, record.High.Y), place);
        var d = Vector2.Transform(new Vector2(record.High.X, record.Low.Y), place);
        Vector2 low = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
        Vector2 high = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
        low = new Vector2(MathF.Floor(low.X), MathF.Floor(low.Y));
        high = new Vector2(MathF.Ceiling(high.X), MathF.Ceiling(high.Y));
        record.PlaceLeft = whole.X + low.X;
        record.PlaceTop = whole.Y + low.Y;
        record.PlaceWidth = high.X - low.X;
        record.PlaceHeight = high.Y - low.Y;
        place.Translation = part - low;
        return record.PlaceWidth > 0 && record.PlaceHeight > 0 && float.IsFinite(record.PlaceLeft + record.PlaceTop);
    }

    private bool TryFind(DisplayList list, ref PathRecord record, GlyphAtlas atlas, in Matrix3x2 place, ushort step, bool isReady)
    {
        var key = new Key(record, place, step);
        ref Entry entry = ref CollectionsMarshal.GetValueRefOrAddDefault(_entries, key, out bool exists);
        if (!exists)
        {
            entry.Use = UseOf(record.Path);
            entry.Use.Count++;
            _unpainted++;
        }

        // A path that the last draw drew too, in another form, moves: painting it at each draw would be work for nothing.
        bool moves = entry.Use.IsDrawnAgain(_frame) && entry.Frame < _frame - 1;
        entry.Frame = _frame;
        if (entry.Image.Stamp != 0)
        {
            if (atlas.TryUseImage(entry.Image))
            {
                record.Image = entry.Image;
                return true;
            }

            entry.Image = default;
            _unpainted++;
        }

        if (moves || entry.IsCostly)
        {
            return false;
        }

        int width = (int)record.PlaceWidth;
        int height = (int)record.PlaceHeight;
        int most = isReady ? _left : int.MaxValue;
        if (most <= 0)
        {
            return false;
        }

        bool isPainted = TryPaint(list, record, place, width, height, isExact: true, most, out ReadOnlySpan<byte> pixels);
        if (isReady)
        {
            // One that costs more than a whole frame's painting is drawn by the shaders until it changes.
            entry.IsCostly = !isPainted && most == MostCost;
            _left -= Math.Min(_cost, _left);
        }

        if (!isPainted || !atlas.TryAddImage(pixels, width, height, out AtlasImage image))
        {
            return false;
        }

        _unpainted--;
        entry.Image = image;
        record.Image = image;
        return true;
    }

    private bool TryPaint(
        DisplayList list,
        scoped in PathRecord record,
        scoped in Matrix3x2 place,
        int width,
        int height,
        bool isExact,
        int most,
        out ReadOnlySpan<byte> pixels
    )
    {
        int size = width * height;
        pixels = default;
        if (size > most)
        {
            _cost = 0;
            return false;
        }

        if (_pixels.Length < size)
        {
            _pixels = new byte[size];
        }

        PaintCount++;
        PathPaint paint =
            record.IsAliased ? PathPaint.Aliased
            : isExact || !IsLight(record) ? PathPaint.Exact
            : PathPaint.Light;
        bool isPainted = _painter.TryPaint(
            PathCellBuilder.Shared.Outline(list, record, paint == PathPaint.Light),
            place,
            record.IsStroke ? FillRule.NonZero : record.FillRule,
            paint,
            width,
            height,
            _pixels.AsSpan(0, size),
            most,
            out _cost
        );
        pixels = _pixels.AsSpan(0, size);
        return isPainted;
    }

    private Use UseOf(PathGeometry path)
    {
        ref Use? use = ref CollectionsMarshal.GetValueRefOrAddDefault(_uses, path, out _);
        return use ??= new Use();
    }

    // Forgets the forms drawn once on the way of a path that moves, and the images nothing drew for long, with their paths.
    private void Sweep()
    {
        _unpainted = 0;
        foreach (KeyValuePair<Key, Entry> pair in _entries)
        {
            bool hasImage = pair.Value.Image.Stamp != 0;
            if (pair.Value.Frame >= _frame - (hasImage ? KeptFrames : 2))
            {
                _unpainted += hasImage ? 0 : 1;
                continue;
            }

            // Removing leaves a dictionary's enumeration valid.
            _ = _entries.Remove(pair.Key);
            if (--pair.Value.Use.Count == 0)
            {
                _ = _uses.Remove(pair.Key.Path);
            }
        }
    }

    // One form a path was drawn in.
    private struct Entry
    {
        public Use Use;
        public AtlasImage Image;
        public long Frame;
        public bool IsCostly;
    }

    // When a path was drawn last, in any form.
    private sealed class Use
    {
        private long _last;
        private long _before;

        // The forms remembered.
        public int Count { get; set; }

        // Notes a draw, and returns whether the draw of the window before it drew the path too.
        public bool IsDrawnAgain(long frame)
        {
            if (_last != frame)
            {
                (_before, _last) = (_last, frame);
            }

            return _before == frame - 1;
        }
    }

    // What an image depends on: the shape and how it is filled or stroked, but not its color; and its place in the pixels it covers, but
    // not which pixels those are.
    private readonly struct Key : IEquatable<Key>
    {
        public readonly PathGeometry Path;
        private readonly Vector4 _axes;
        private readonly Dash? _dash;
        private readonly int _version;
        private readonly float _strokeWidth;
        private readonly float _miterLimit;
        private readonly int _kind;
        private readonly ushort _step;

        public Key(in PathRecord record, in Matrix3x2 place, ushort step)
        {
            Path = record.Path;
            _axes = new Vector4(place.M11, place.M12, place.M21, place.M22);
            _version = record.Version;
            _step = step;
            _kind = record.IsAliased ? 1 : 0;
            if (record.IsStroke)
            {
                _strokeWidth = record.Stroke.Width;
                _miterLimit = record.Stroke.MiterLimit;
                _dash = record.Stroke.Dash;
                _kind |= 2 | ((int)record.Stroke.Cap << 4) | ((int)record.Stroke.Join << 8);
            }
            else
            {
                _kind |= record.FillRule == FillRule.EvenOdd ? 4 : 0;
            }
        }

        public bool Equals(Key other) =>
            ReferenceEquals(Path, other.Path)
            && _version == other._version
            && _step == other._step
            && _kind == other._kind
            && _axes == other._axes
            && _strokeWidth == other._strokeWidth
            && _miterLimit == other._miterLimit
            && _dash == other._dash;

        public override bool Equals(object? obj) => obj is Key other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(RuntimeHelpers.GetHashCode(Path), _version, _step, _kind, _axes.X, _axes.Y, _axes.Z, _strokeWidth);
    }
}
