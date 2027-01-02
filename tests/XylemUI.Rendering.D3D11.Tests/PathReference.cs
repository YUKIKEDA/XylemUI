using System.Numerics;

namespace XylemUI.Rendering.D3D11.Tests;

// The share of a pixel inside an outline, from the definition of the winding number and not from the renderer's sums: each pixel is cut
// into 256 rows, and in each row the parts of the pixel with turns inside are measured from the sorted crossings.
internal sealed class PathReference(FillRule fillRule = FillRule.NonZero)
{
    private const int Rows = 256;

    private readonly List<(Vector2 From, Vector2 To)> _edges = [];

    public PathReference Polygon(params ReadOnlySpan<Vector2> corners)
    {
        for (int i = 0; i < corners.Length; i++)
        {
            _edges.Add((corners[i], corners[(i + 1) % corners.Length]));
        }

        return this;
    }

    public PathReference Ellipse(Vector2 center, Vector2 radii, bool reversed = false)
    {
        var corners = new Vector2[2048];
        for (int i = 0; i < corners.Length; i++)
        {
            (double sin, double cos) = Math.SinCos(Math.Tau * (reversed ? -i : i) / corners.Length);
            corners[i] = center + new Vector2((float)(radii.X * cos), (float)(radii.Y * sin));
        }

        return Polygon(corners);
    }

    // The shares of all the pixels of a window.
    public float[] Coverage(int width, int height)
    {
        var shares = new float[width * height];
        var crossings = new List<(double X, int Turn)>();
        for (int row = 0; row < height * Rows; row++)
        {
            double y = (row + 0.5) / Rows;
            crossings.Clear();
            foreach ((Vector2 a, Vector2 b) in _edges)
            {
                if (a.Y <= y != b.Y <= y)
                {
                    crossings.Add((a.X + ((y - a.Y) * (b.X - a.X) / (b.Y - a.Y)), b.Y > a.Y ? 1 : -1));
                }
            }

            crossings.Sort((a, b) => a.X.CompareTo(b.X));
            int turns = 0;
            for (int i = 0; i + 1 < crossings.Count; i++)
            {
                turns += crossings[i].Turn;
                if (fillRule == FillRule.EvenOdd ? (turns & 1) != 0 : turns != 0)
                {
                    Add(shares.AsSpan(row / Rows * width, width), crossings[i].X, crossings[i + 1].X);
                }
            }
        }

        return shares;
    }

    private static void Add(Span<float> pixels, double from, double to)
    {
        from = Math.Clamp(from, 0, pixels.Length);
        to = Math.Clamp(to, 0, pixels.Length);
        for (int x = (int)from; x < pixels.Length && x < to; x++)
        {
            pixels[x] += (float)((Math.Min(to, x + 1) - Math.Max(from, x)) / Rows);
        }
    }
}
