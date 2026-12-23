using System.Numerics;
using System.Runtime.CompilerServices;

namespace PathSpike;

/// <summary>A growing array that a frame fills again without allocating.</summary>
internal sealed class Buf<T>
    where T : unmanaged
{
    public T[] Items = new T[256];
    public int Count;

    public Span<T> Span => Items.AsSpan(0, Count);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(in T item)
    {
        if (Count == Items.Length)
        {
            Array.Resize(ref Items, Count * 2);
        }

        Items[Count++] = item;
    }

    /// <summary>Makes room for <paramref name="count"/> items and sets the count; what was in them stays.</summary>
    public Span<T> Sized(int count)
    {
        if (Items.Length < count)
        {
            Array.Resize(ref Items, Math.Max(count, Items.Length * 2));
        }

        Count = count;
        return Items.AsSpan(0, count);
    }

    /// <summary>As <see cref="Sized"/>, and clears them.</summary>
    public Span<T> Zeroed(int count)
    {
        Span<T> span = Sized(count);
        span.Clear();
        return span;
    }
}

/// <summary>A directed line of a closed contour. Every way takes these, filled with the nonzero rule (the owner's default).</summary>
internal record struct Seg(float X0, float Y0, float X1, float Y1);

internal static class Geometry
{
    // The owner's default join on Issue #1736: miter with a limit of 4, a bevel past it.
    private const float MiterLimit = 4;

    public static Vector4 Bounds(ReadOnlySpan<Seg> segs)
    {
        if (segs.IsEmpty)
        {
            return default;
        }

        var low = new Vector2(float.MaxValue);
        var high = new Vector2(float.MinValue);
        foreach (ref readonly Seg s in segs)
        {
            // The contours are closed, so the first points are all the points.
            var p = new Vector2(s.X0, s.Y0);
            low = Vector2.Min(low, p);
            high = Vector2.Max(high, p);
        }

        return new Vector4(low, high.X, high.Y);
    }

    public static void Line(Buf<Seg> to, Vector2 a, Vector2 b)
    {
        if (a != b)
        {
            to.Add(new Seg(a.X, a.Y, b.X, b.Y));
        }
    }

    public static void Polygon(Buf<Seg> to, ReadOnlySpan<Vector2> points)
    {
        for (int i = 0; i < points.Length; i++)
        {
            Line(to, points[i], points[i + 1 == points.Length ? 0 : i + 1]);
        }
    }

    /// <summary>Adds the points of a quadratic curve after its first, no further than <paramref name="tolerance"/> from it.</summary>
    public static void Quad(Buf<Vector2> to, Vector2 a, Vector2 control, Vector2 b, float tolerance)
    {
        // The distance of a chord of 1/n of the curve is |a - 2c + b| / (4 n^2).
        float bend = (a - (2 * control) + b).Length() / 4;
        int n = Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(bend / tolerance)), 1, 256);
        for (int i = 1; i <= n; i++)
        {
            float t = (float)i / n;
            float u = 1 - t;
            to.Add(i == n ? b : (u * u * a) + (2 * u * t * control) + (t * t * b));
        }
    }

    /// <summary>The outline of an open polyline: flat caps, miter joins that turn to bevels past the limit.</summary>
    public static void Stroke(Buf<Seg> to, ReadOnlySpan<Vector2> points, float width)
    {
        if (points.Length < 2)
        {
            return;
        }

        float half = width / 2;
        Vector2 start = points[0] + (Normal(points[0], points[1]) * half);
        Vector2 at = Side(to, points, half, start, forward: true);
        Vector2 last = points[^1] - (Normal(points[^2], points[^1]) * half);
        Line(to, at, last);
        at = Side(to, points, half, last, forward: false);
        Line(to, at, start);
    }

    private static Vector2 Side(Buf<Seg> to, ReadOnlySpan<Vector2> points, float half, Vector2 at, bool forward)
    {
        int n = points.Length;
        for (int i = 0; i + 1 < n; i++)
        {
            Vector2 a = points[forward ? i : n - 1 - i];
            Vector2 b = points[forward ? i + 1 : n - 2 - i];
            Vector2 normal = Normal(a, b);
            Vector2 end = b + (normal * half);
            Line(to, at, end);
            at = end;
            if (i + 2 == n)
            {
                break;
            }

            Vector2 next = Normal(b, points[forward ? i + 2 : n - 3 - i]);
            Vector2 nextStart = b + (next * half);

            // The outline runs on the side of the normal, so a turn toward the normal leaves this side inside the bend.
            float turn = (normal.X * next.Y) - (normal.Y * next.X);
            float cos = Vector2.Dot(normal, next);
            if (turn < 0)
            {
                // Outer: the tip lies at half / cos(angle / 2), and the limit bounds 1 / cos(angle / 2).
                if ((1 + cos) / 2 * MiterLimit * MiterLimit >= 1)
                {
                    Vector2 tip = b + ((normal + next) * (half / (1 + cos)));
                    Line(to, at, tip);
                    at = tip;
                }
            }
            else if (turn > 0)
            {
                // Inner: through the point itself, which keeps the winding of the extra piece the same as the line's.
                Line(to, at, b);
                at = b;
            }

            Line(to, at, nextStart);
            at = nextStart;
        }

        return at;
    }

    private static Vector2 Normal(Vector2 a, Vector2 b)
    {
        Vector2 d = b - a;
        float length = d.Length();
        return length > 0 ? new Vector2(-d.Y, d.X) / length : Vector2.Zero;
    }
}
