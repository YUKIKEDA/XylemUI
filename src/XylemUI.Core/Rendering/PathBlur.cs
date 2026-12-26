using System.Numerics;

namespace XylemUI;

/// <summary>
/// How a path's shadow is blurred (design §5.0, "How the shadow of a path is drawn"): in a picture of the shape whose pixels are
/// <see cref="Step"/> physical pixels wide, along its rows and then down its columns, whose taps a transform that turns and stretches
/// moves aside by <see cref="Shear"/> a row.
/// </summary>
/// <remarks>
/// From the density of a two-dimensional normal distribution with the covariance (a, b; b, c): down the columns it is one of variance c,
/// and in a row at the distance y from the center one of variance a - b²/c around y·b/c.
/// </remarks>
internal readonly struct PathBlur
{
    // A blur narrower than this many pixels squared cannot be seen in 8 bits.
    private const float LeastVariance = 1e-4f;

    // The standard deviation left in the smaller picture: at least 2 of its pixels where the blur is narrow, so that neither the smaller
    // picture nor its stretching shows, and at most 16 where it is wide, which bounds the taps when a transform stretches it.
    private const float LeastSigma = 2;
    private const float MostSigma = 16;

    private PathBlur(int step, float across, float down, float shear, Vector2 reach)
    {
        Step = step;
        Across = across;
        Down = down;
        Shear = shear;
        Reach = reach;
    }

    /// <summary>Gets how many physical pixels a pixel of the picture is wide and high: a power of 2.</summary>
    public int Step { get; }

    /// <summary>Gets the variance along the rows, in the picture's pixels; 0 for none.</summary>
    public float Across { get; }

    /// <summary>Gets the variance down the columns.</summary>
    public float Down { get; }

    /// <summary>Gets how far the taps of a column move aside from one row to the next.</summary>
    public float Shear { get; }

    /// <summary>Gets how far the shadow reaches past the shape, in physical pixels.</summary>
    public Vector2 Reach { get; }

    /// <summary>
    /// Returns the blur of a standard deviation under a transform.
    /// </summary>
    /// <param name="sigma">The standard deviation, in the pixels the transform takes.</param>
    /// <param name="transform">The transform to physical pixels.</param>
    /// <returns>The blur.</returns>
    public static PathBlur Of(float sigma, in Matrix3x2 transform)
    {
        float square = sigma * sigma;
        float a = square * ((transform.M11 * transform.M11) + (transform.M21 * transform.M21));
        float b = square * ((transform.M11 * transform.M12) + (transform.M21 * transform.M22));
        float c = square * ((transform.M12 * transform.M12) + (transform.M22 * transform.M22));
        float widest = MathF.Max(a, c);
        if (!(widest > LeastVariance) || !float.IsFinite(widest))
        {
            return new PathBlur(1, 0, 0, 0, Vector2.Zero);
        }

        float half = (a - c) / 2;
        float narrow = MathF.Sqrt(MathF.Max(((a + c) / 2) - MathF.Sqrt((half * half) + (b * b)), 0));
        float wide = MathF.Sqrt(widest);
        int step = 1;
        while (step < 1 << 20 && (narrow >= LeastSigma * 2 * step || wide > MostSigma * step))
        {
            step *= 2;
        }

        // The mean over the picture's larger pixels and the stretching of them blur by themselves.
        float square2 = (float)step * step;
        float own = step == 1 ? 0 : ((square2 - 1) / 12) + (square2 / 6);
        var reach = new Vector2(3 * MathF.Sqrt(a), 3 * MathF.Sqrt(c));
        a = MathF.Max(a - own, 0) / square2;
        c = MathF.Max(c - own, 0) / square2;
        b /= square2;
        float shear = c > LeastVariance ? b / c : 0;
        return new PathBlur(step, MathF.Max(a - (b * shear), 0), c, shear, reach);
    }

    /// <summary>
    /// Returns the weights of the taps for a variance: exp(-<paramref name="rate"/> · n²) for the n-th one on each side of the middle.
    /// </summary>
    /// <param name="variance">The variance, in pixels squared.</param>
    /// <param name="rate">The rate.</param>
    /// <returns>How many taps there are on each side.</returns>
    public static int Taps(float variance, out float rate)
    {
        if (variance <= LeastVariance)
        {
            rate = 0;
            return 0;
        }

        // A picture has only the mean of each pixel. Where the bell is narrower than a pixel, weights sampled from it blur a straight edge too
        // little, by up to 31 of 255; those of a wider one, fitted for the smallest difference at any place of the edge, by up to 11. The
        // widening is less than a hundredth from a standard deviation of 1.2 on.
        float wider = 0.15f * MathF.Exp(-2.2f * variance) * MathF.Min(variance / 0.015f, 1);
        rate = 1 / (2 * (variance + wider));
        return (int)MathF.Ceiling(3 * MathF.Sqrt(variance));
    }
}
