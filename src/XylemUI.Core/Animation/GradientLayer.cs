using System.Numerics;

namespace XylemUI;

/// <summary>
/// The gradient of one kind and color space among those a transition shows at once (<see cref="GradientMix"/>): what it draws now,
/// how much of the picture it is, and the move of both.
/// </summary>
/// <param name="kind">The gradient's shape.</param>
/// <param name="colorSpace">The color space its colors are interpolated in.</param>
internal sealed class GradientLayer(GradientKind kind, GradientColorSpace colorSpace)
{
    // Fewer stops than these are kept whatever they add, and a stop that changes a color by less than Unseen is dropped (Thin).
    private const int StopsKept = 32;
    private const float Unseen = 1f / 4096;

    private GradientRow[] _from = [];
    private GradientRow[] _to = [];
    private GradientRow[] _rows = [];
    private int _count;
    private int _mostStops;
    private bool _moves;
    private float _angleFrom;
    private float _angleTo;
    private Vector2 _centerFrom;
    private Vector2 _centerTo;
    private float _radiusFrom;
    private float _radiusTo;
    private float _weightFrom;
    private float _weightTo;

    /// <summary>Gets the gradient's shape.</summary>
    public GradientKind Kind => kind;

    /// <summary>Gets the color space its colors are interpolated in.</summary>
    public GradientColorSpace ColorSpace => colorSpace;

    /// <summary>Gets the angle, in degrees, as <see cref="GradientBrush.Angle"/>.</summary>
    public float Angle { get; private set; }

    /// <summary>Gets the center, as <see cref="GradientBrush.Center"/>.</summary>
    public Vector2 Center { get; private set; }

    /// <summary>Gets the radius, as <see cref="GradientBrush.Radius"/>.</summary>
    public float Radius { get; private set; }

    /// <summary>Gets the share of the picture this gradient is, 0 to 1; 0 for one that is not drawn.</summary>
    public float Weight { get; private set; }

    /// <summary>Gets the stops, in the order of their offsets.</summary>
    public ReadOnlySpan<GradientRow> Rows => _rows.AsSpan(0, _count);

    /// <summary>
    /// Takes the gradient out of the picture.
    /// </summary>
    public void Clear() => Weight = 0;

    /// <summary>
    /// Draws a brush's shape with the given stops.
    /// </summary>
    /// <param name="shape">The brush whose angle, center, and radius it takes.</param>
    /// <param name="rows">The stops.</param>
    /// <param name="weight">The share of the picture.</param>
    public void Show(GradientBrush shape, ReadOnlySpan<GradientRow> rows, float weight)
    {
        (Angle, Center, Radius, Weight) = (shape.Angle, shape.Center, shape.Radius, weight);
        _count = rows.Length;
        _mostStops = rows.Length;
        Grow(ref _rows, _count);
        rows.CopyTo(_rows);
    }

    /// <summary>
    /// Starts a move of the share alone: the gradient stays as it is now.
    /// </summary>
    /// <param name="weight">The share at the end.</param>
    public void MoveWeight(float weight)
    {
        (_weightFrom, _weightTo) = (Weight, weight);
        _moves = false;
    }

    /// <summary>
    /// Starts a move from what it draws now to a brush of its kind and color space, which is the whole picture at the end.
    /// </summary>
    /// <param name="target">The brush.</param>
    /// <param name="rows">The brush's stops.</param>
    public void MoveTo(GradientBrush target, ReadOnlySpan<GradientRow> rows)
    {
        MoveWeight(1);
        _moves = true;
        (_angleFrom, _angleTo) = (Angle, target.Angle);
        (_centerFrom, _centerTo) = (Center, target.Center);
        (_radiusFrom, _radiusTo) = (Radius, target.Radius);
        _mostStops = Math.Max(_mostStops, rows.Length);
        if (_count != rows.Length)
        {
            Thin(Math.Max(StopsKept, 2 * _mostStops));
        }

        Align(Rows, rows);
        Grow(ref _rows, _count);
    }

    /// <summary>
    /// Starts a move of every stop to one color; the shape and the share stay.
    /// </summary>
    /// <param name="color">The color.</param>
    public void MoveTo(Color color)
    {
        MoveWeight(Weight);
        _moves = true;
        (_angleFrom, _angleTo) = (Angle, Angle);
        (_centerFrom, _centerTo) = (Center, Center);
        (_radiusFrom, _radiusTo) = (Radius, Radius);
        Grow(ref _from, _count);
        Grow(ref _to, _count);
        Rows.CopyTo(_from);
        Vector4 end = GradientColors.Premultiplied(color, colorSpace == GradientColorSpace.Oklab);
        for (int i = 0; i < _count; i++)
        {
            _to[i] = new GradientRow(end, _from[i].Offset);
        }
    }

    /// <summary>
    /// Moves the gradient on. Past 0 to 1 (a curve that overshoots) the angle and the center go past their ends and back; the
    /// share, the radius, and the stops keep to theirs, so that the radius stays positive and the offsets in order.
    /// </summary>
    /// <param name="t">How far the move is.</param>
    public void Move(float t)
    {
        float within = Math.Clamp(t, 0, 1);
        Weight = float.Lerp(_weightFrom, _weightTo, within);
        if (!_moves)
        {
            return;
        }

        Angle = float.Lerp(_angleFrom, _angleTo, t);
        Center = Vector2.Lerp(_centerFrom, _centerTo, t);
        Radius = float.Lerp(_radiusFrom, _radiusTo, within);
        for (int i = 0; i < _count; i++)
        {
            ref readonly GradientRow from = ref _from[i];
            ref readonly GradientRow to = ref _to[i];
            _rows[i] = new GradientRow(Vector4.Lerp(from.Color, to.Color, within), float.Lerp(from.Offset, to.Offset, within));
        }
    }

    // Drops the stops the picture does not need before the target's are added to them: those nobody can see go, and past `most` the one
    // that changes the picture least. Without it a target that changes again and again before a move ends, each time with other
    // offsets, would add its stops every time and never lose one. `most` holds the stops of any two brushes given, so going back and
    // forth between two drops nothing that is seen.
    private void Thin(int most)
    {
        while (_count > 2)
        {
            int least = 0;
            float change = float.PositiveInfinity;
            for (int i = 0; i < _count; i++)
            {
                float without = ChangeWithout(i);
                if (without < change)
                {
                    (least, change) = (i, without);
                }
            }

            if (change > Unseen && _count <= most)
            {
                return;
            }

            _rows.AsSpan(least + 1, _count - least - 1).CopyTo(_rows.AsSpan(least));
            _count--;
        }
    }

    // How much a channel changes at most when a stop is dropped: past the ends the picture has the color of the first or the last
    // stop, and elsewhere the colors between the stops around the offset.
    private float ChangeWithout(int i)
    {
        GradientRow stop = _rows[i];
        GradientRow before = _rows[Math.Max(i - 1, 0)];
        GradientRow after = _rows[Math.Min(i + 1, _count - 1)];
        Vector4 instead =
            i == 0 ? after.Color
            : i == _count - 1 || after.Offset == before.Offset ? before.Color
            : Vector4.Lerp(before.Color, after.Color, (stop.Offset - before.Offset) / (after.Offset - before.Offset));
        var difference = Vector4.Abs(stop.Color - instead);
        return MathF.Max(MathF.Max(difference.X, difference.Y), MathF.Max(difference.Z, difference.W));
    }

    // Makes the pairs of stops the move goes between: as many stops pair in their order, so their offsets move; otherwise both take
    // the offsets of the two, each with its own color there (Flutter's _interpolateColorsAndStops), and only the colors move. A hard
    // edge, two stops at an offset, stays two.
    private void Align(ReadOnlySpan<GradientRow> from, ReadOnlySpan<GradientRow> to)
    {
        int most = from.Length == to.Length ? from.Length : from.Length + to.Length;
        Grow(ref _from, most);
        Grow(ref _to, most);
        if (from.Length == to.Length)
        {
            from.CopyTo(_from);
            to.CopyTo(_to);
            _count = most;
            return;
        }

        int a = 0;
        int b = 0;
        int count = 0;
        while (a < from.Length || b < to.Length)
        {
            float offset =
                a == from.Length ? to[b].Offset
                : b == to.Length ? from[a].Offset
                : MathF.Min(from[a].Offset, to[b].Offset);
            int fromHere = CountAt(from, a, offset);
            int toHere = CountAt(to, b, offset);
            for (int i = 0; i < Math.Max(fromHere, toHere); i++)
            {
                _from[count] = new GradientRow(ColorAt(from, a, fromHere, i, offset), offset);
                _to[count] = new GradientRow(ColorAt(to, b, toHere, i, offset), offset);
                count++;
            }

            a += fromHere;
            b += toHere;
        }

        _count = count;
    }

    private static int CountAt(ReadOnlySpan<GradientRow> rows, int first, float offset)
    {
        int end = first;
        while (end < rows.Length && rows[end].Offset == offset)
        {
            end++;
        }

        return end - first;
    }

    // The color of the i-th stop at an offset: the gradient's own stop there (its last for the rest), or its color between the stops
    // around the offset, `next` being the first after it.
    private static Vector4 ColorAt(ReadOnlySpan<GradientRow> rows, int next, int here, int i, float offset)
    {
        if (here > 0)
        {
            return rows[next + Math.Min(i, here - 1)].Color;
        }

        if (next == 0 || next == rows.Length)
        {
            return rows[Math.Max(next - 1, 0)].Color;
        }

        GradientRow before = rows[next - 1];
        GradientRow after = rows[next];
        return Vector4.Lerp(before.Color, after.Color, (offset - before.Offset) / (after.Offset - before.Offset));
    }

    // Keeps the stops written so far: the layer's own are read while the pairs are made.
    private static void Grow(ref GradientRow[] rows, int count)
    {
        if (rows.Length < count)
        {
            Array.Resize(ref rows, Math.Max(count, rows.Length * 2));
        }
    }
}
