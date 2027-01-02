namespace XylemUI;

/// <summary>
/// A straight line or a curve of a path in double precision (design §5.0, "Combining and transforming paths").
/// </summary>
/// <param name="degree">1 for a line, 2 for a quadratic curve, and 3 for a cubic one.</param>
/// <param name="a">The start.</param>
/// <param name="b">The next point: a line's end, or a control point.</param>
/// <param name="c">A quadratic curve's end, or a cubic one's second control point.</param>
/// <param name="d">A cubic curve's end.</param>
internal readonly struct CurveD(int degree, PointD a, PointD b, PointD c = default, PointD d = default)
{
    /// <summary>
    /// Gets 1 for a line, 2 for a quadratic curve, and 3 for a cubic one.
    /// </summary>
    public int Degree { get; } = degree;

    /// <summary>
    /// Gets the start.
    /// </summary>
    public PointD A { get; } = a;

    /// <summary>
    /// Gets the point after the start.
    /// </summary>
    public PointD B { get; } = b;

    /// <summary>
    /// Gets the third point; not used by a line.
    /// </summary>
    public PointD C { get; } = c;

    /// <summary>
    /// Gets the fourth point, which only a cubic curve uses.
    /// </summary>
    public PointD D { get; } = d;

    /// <summary>
    /// Gets the end.
    /// </summary>
    public PointD End =>
        Degree switch
        {
            1 => B,
            2 => C,
            _ => D,
        };

    /// <summary>
    /// Returns a point of the curve.
    /// </summary>
    /// <param name="t">Where, from 0 at the start to 1 at the end.</param>
    /// <returns>The point.</returns>
    public PointD At(double t)
    {
        PointD ab = PointD.Lerp(A, B, t);
        if (Degree == 1)
        {
            return ab;
        }

        PointD bc = PointD.Lerp(B, C, t);
        PointD abc = PointD.Lerp(ab, bc, t);
        return Degree == 2 ? abc : PointD.Lerp(abc, PointD.Lerp(bc, PointD.Lerp(C, D, t), t), t);
    }

    /// <summary>
    /// Returns how the point moves with <paramref name="t"/>.
    /// </summary>
    /// <param name="t">Where, from 0 to 1.</param>
    /// <returns>The derivative.</returns>
    public PointD Slope(double t)
    {
        PointD ab = B - A;
        if (Degree == 1)
        {
            return ab;
        }

        PointD bc = C - B;
        PointD abc = PointD.Lerp(ab, bc, t);
        return Degree == 2 ? abc * 2 : PointD.Lerp(abc, PointD.Lerp(bc, D - C, t), t) * 3;
    }

    /// <summary>
    /// Returns the part of the curve between two of its points. It runs backwards when <paramref name="to"/> is the smaller one.
    /// </summary>
    /// <param name="from">Where the part starts, from 0 to 1.</param>
    /// <param name="to">Where it ends.</param>
    /// <returns>The part, of the same degree.</returns>
    public CurveD Part(double from, double to)
    {
        if (from == 0 && to == 1)
        {
            return this;
        }

        PointD start = At(from);
        PointD end = At(to);
        return Degree switch
        {
            1 => new CurveD(1, start, end),
            2 => new CurveD(2, start, PointD.Lerp(PointD.Lerp(A, B, from), PointD.Lerp(B, C, from), to), end),
            _ => new CurveD(3, start, Blossom(from, from, to), Blossom(from, to, to), end),
        };
    }

    /// <summary>
    /// Returns the curve with its ends moved to two points close to them; the control points go along.
    /// </summary>
    /// <param name="from">The new start.</param>
    /// <param name="to">The new end.</param>
    /// <returns>The curve.</returns>
    public CurveD WithEnds(PointD from, PointD to) =>
        Degree switch
        {
            1 => new CurveD(1, from, to),
            2 => new CurveD(2, from, B + (((from - A) + (to - C)) * 0.5), to),
            _ => new CurveD(3, from, B + (from - A), C + (to - D), to),
        };

    /// <summary>
    /// Returns how far the curve is at most from the line between its ends. For a part of the curve, multiply it by the square of the
    /// part's length in <c>t</c>.
    /// </summary>
    /// <returns>The bound; 0 for a line.</returns>
    public double Bend()
    {
        if (Degree == 1)
        {
            return 0;
        }

        double most = ((A - B) + (C - B)).Length;
        if (Degree == 3)
        {
            most = Math.Max(most, ((B - C) + (D - C)).Length);
        }

        return Degree * (Degree - 1) / 8.0 * most;
    }

    /// <summary>
    /// Finds where the curve turns back in x or in y: between two of those places, and the ends, the curve is inside the box of its ends.
    /// </summary>
    /// <param name="turns">Takes the places in order, each between 0 and 1; four at most.</param>
    /// <returns>How many there are.</returns>
    public int Turns(Span<double> turns)
    {
        if (Degree == 1)
        {
            return 0;
        }

        PointD first = B - A;
        PointD second = C - B;
        PointD third = Degree == 3 ? D - C : default;
        int count = 0;
        if (Degree == 2)
        {
            Put(first.X / (first.X - second.X), turns, ref count);
            Put(first.Y / (first.Y - second.Y), turns, ref count);
        }
        else
        {
            PutRoots(first.X, second.X, third.X, turns, ref count);
            PutRoots(first.Y, second.Y, third.Y, turns, ref count);
        }

        HeapSort.Sort(turns[..count]);
        return count;
    }

    // Where the quadratic of these three Bernstein coefficients is 0. The sum and the product of the roots give both without taking
    // nearly equal numbers from each other. A single root, where the curve only stops, is no turn.
    private static void PutRoots(double first, double second, double third, Span<double> turns, ref int count)
    {
        double square = first - (2 * second) + third;
        double half = second - first;
        double discriminant = (half * half) - (square * first);
        if (discriminant <= 0)
        {
            return;
        }

        double sum = -(half + Math.CopySign(Math.Sqrt(discriminant), half));
        Put(sum / square, turns, ref count);
        Put(first / sum, turns, ref count);
    }

    // A quotient by 0 is infinite or not a number, and neither is between 0 and 1.
    private static void Put(double t, Span<double> turns, ref int count)
    {
        if (t > 0 && t < 1)
        {
            turns[count++] = t;
        }
    }

    // The point of de Casteljau's steps with another t in each.
    private PointD Blossom(double u, double v, double w)
    {
        PointD ab = PointD.Lerp(A, B, u);
        PointD bc = PointD.Lerp(B, C, u);
        PointD cd = PointD.Lerp(C, D, u);
        return PointD.Lerp(PointD.Lerp(ab, bc, v), PointD.Lerp(bc, cd, v), w);
    }
}
