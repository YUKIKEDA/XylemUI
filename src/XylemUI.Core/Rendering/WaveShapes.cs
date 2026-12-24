using System.Numerics;

namespace XylemUI;

/// <summary>
/// The shapes of wavy lines under text (design §5.0, "Paths — wavy lines"): each half wave is a curve of the second degree, twice the
/// thickness long, whose control point is a thickness above or below the line, as SkParagraph draws them (<c>Decorations.cpp</c> lines 215
/// to 242). A shape is kept for the next frame, so a wavy line that only moves is not computed again.
/// </summary>
internal sealed class WaveShapes
{
    /// <summary>
    /// How many shapes are kept: more pieces of wavy lines than a page of text shows. All are let go when there are more.
    /// </summary>
    internal const int Most = 256;

    private readonly Dictionary<(float Thickness, float Phase, float Length), PathGeometry> _shapes = [];
    private readonly PathBuilder _builder = new();

    /// <summary>
    /// Gets the number of the shapes kept, for tests.
    /// </summary>
    internal int Count => _shapes.Count;

    /// <summary>
    /// Returns the middle of a piece of a wavy line, from (0, y) to the right; the line itself is at 0.
    /// </summary>
    /// <param name="thickness">The line's thickness, over 0.</param>
    /// <param name="start">How far after the start of the whole line the piece starts, so that pieces are parts of one wave.</param>
    /// <param name="length">The length of the piece, over 0.</param>
    /// <returns>The shape.</returns>
    internal PathGeometry Get(float thickness, float start, float length)
    {
        float half = 2 * thickness;
        float phase = start % (2 * half);
        var key = (thickness, phase, length);
        if (_shapes.TryGetValue(key, out PathGeometry? shape))
        {
            return shape;
        }

        if (_shapes.Count == Most)
        {
            _shapes.Clear();
        }

        _builder.Reset();
        bool isStarted = false;
        float end = phase + length;
        for (int i = (int)(phase / half); i * half < end; i++)
        {
            // The part of the half wave from t to u: x grows evenly with the parameter, so the ends are fractions of the half wave.
            float t = MathF.Max((phase / half) - i, 0);
            float u = MathF.Min((end / half) - i, 1);
            float side = (i & 1) == 0 ? -thickness : thickness;
            Vector2 At(float a, float b) => new(((i + ((a + b) / 2)) * half) - phase, side * (a + b - (2 * a * b)));
            if (u <= t)
            {
                continue;
            }

            if (!isStarted)
            {
                isStarted = true;
                Vector2 from = At(t, t);
                _ = _builder.MoveTo(from.X, from.Y);
            }

            Vector2 control = At(t, u);
            Vector2 to = At(u, u);
            _ = _builder.QuadTo(control.X, control.Y, to.X, to.Y);
        }

        shape = _builder.Build();
        _shapes.Add(key, shape);
        return shape;
    }
}
