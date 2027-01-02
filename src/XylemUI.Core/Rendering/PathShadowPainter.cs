using System.Numerics;

namespace XylemUI;

/// <summary>
/// Paints the shadow of a path on the CPU, as the renderer blurs it in its layers (design §5.0, "How the shadow of a path is drawn"): for the
/// draws until the paths' shaders are ready. The shape is painted in larger pixels, blurred along the rows and down the columns, stretched
/// back, and left out inside the shape.
/// </summary>
internal sealed class PathShadowPainter
{
    private float[] _shape = [];
    private float[] _rows = [];
    private float[] _picture = [];

    /// <summary>
    /// Returns the box around the shape that casts a shadow, in the frame's pixels.
    /// </summary>
    /// <param name="cast">The shape, moved by the shadow's offset.</param>
    /// <param name="scale">The list's scale.</param>
    /// <param name="transform">From the commands' physical pixels to those of the frame.</param>
    /// <returns>The box: left, top, right, and bottom.</returns>
    public static Vector4 BoxOf(in PathRecord cast, float scale, in Matrix3x2 transform)
    {
        Vector2 low = (cast.Low * scale) + cast.Offset;
        Vector2 high = (cast.High * scale) + cast.Offset;
        return DisplayList.Bounds(transform, new Vector4(low, high.X, high.Y));
    }

    /// <summary>
    /// Returns a box grown to each side and then to whole pixels.
    /// </summary>
    /// <param name="box">The box: left, top, right, and bottom.</param>
    /// <param name="x">How far it grows to the left and to the right.</param>
    /// <param name="y">How far it grows up and down.</param>
    /// <returns>The box.</returns>
    public static Vector4 Outward(Vector4 box, float x, float y) =>
        new(MathF.Floor(box.X - x), MathF.Floor(box.Y - y), MathF.Ceiling(box.Z + x), MathF.Ceiling(box.W + y));

    /// <summary>
    /// Returns the part two boxes share.
    /// </summary>
    /// <param name="a">A box: left, top, right, and bottom.</param>
    /// <param name="b">The other.</param>
    /// <returns>The part, whose right is not past its left when they share none.</returns>
    public static Vector4 Overlap(Vector4 a, Vector4 b)
    {
        var low = Vector4.Max(a, b);
        var high = Vector4.Min(a, b);
        return new Vector4(low.X, low.Y, high.Z, high.W);
    }

    /// <summary>
    /// Returns whether a box has no inside.
    /// </summary>
    /// <param name="box">The box: left, top, right, and bottom.</param>
    /// <returns><see langword="true"/> when it has none, or when an edge is not a number.</returns>
    public static bool IsEmpty(Vector4 box) => !(box.Z > box.X && box.W > box.Y);

    /// <summary>
    /// Paints the part of a shadow that is in a rectangle of the frame.
    /// </summary>
    /// <param name="shape">The shape the shadow is not drawn in.</param>
    /// <param name="shapePlace">From its logical pixels to those of the frame.</param>
    /// <param name="cast">The shape that is blurred.</param>
    /// <param name="castPlace">The same for the shape that is blurred.</param>
    /// <param name="blur">The blur.</param>
    /// <param name="list">The list the paths are in.</param>
    /// <param name="part">The left and top edges of the rectangle, in pixels of the frame, its width, and its height.</param>
    /// <param name="isExact">Whether a large shape is painted as its shaders would draw it, and not by its areas alone.</param>
    /// <param name="images">What paints the shapes.</param>
    /// <returns>The coverage of the rectangle's pixels, row by row, valid until <paramref name="images"/> paints again.</returns>
    public Span<byte> Paint(
        scoped in PathRecord shape,
        scoped in Matrix3x2 shapePlace,
        scoped in PathRecord cast,
        scoped in Matrix3x2 castPlace,
        scoped in PathBlur blur,
        DisplayList list,
        scoped in Vector4 part,
        bool isExact,
        PathImages images
    )
    {
        int width = (int)part.Z;
        int height = (int)part.W;
        var corner = new Vector2(part.X, part.Y);

        // The boxes of D3D11Renderer.WritePathShadow: what shows, and the part of the shape that reaches it, in the picture's pixels.
        float smaller = 1f / blur.Step;
        Vector4 box = BoxOf(cast, list.Scale, cast.Transform);
        Vector4 shown = Outward(new Vector4(part.X, part.Y, part.X + part.Z, part.Y + part.W) * smaller, 1, 1);
        int across = PathBlur.Taps(blur.Across, out float acrossRate);
        int down = PathBlur.Taps(blur.Down, out float downRate);
        float aside = (down + 1) * MathF.Abs(blur.Shear);
        Vector4 drawn = Overlap(Outward(box * smaller, 1, 1), Outward(shown, across + aside + 1, down + 1));
        bool isSeen = !IsEmpty(drawn) && float.IsFinite(Vector4.Dot(drawn, Vector4.One));
        if (isSeen)
        {
            Matrix3x2 toPicture = castPlace * Matrix3x2.CreateScale(smaller) * Matrix3x2.CreateTranslation(-drawn.X, -drawn.Y);
            ReadOnlySpan<byte> covered = images.PaintWhole(list, cast, toPicture, (int)(drawn.Z - drawn.X), (int)(drawn.W - drawn.Y), isExact);
            BlurCast(covered, drawn, shown, across, acrossRate, down, downRate, blur.Shear);
        }

        Matrix3x2 place = shapePlace * Matrix3x2.CreateTranslation(-corner);
        Span<byte> pixels = images.PaintWhole(list, shape, place, width, height, isExact);
        if (!isSeen)
        {
            pixels.Clear();
            return pixels;
        }

        Stretch(pixels, width, height, (corner * smaller) - new Vector2(shown.X, shown.Y), smaller, (int)(shown.Z - shown.X));
        return pixels;
    }

    // No more than asked for, as the painter of paths: the largest picture is as large as the window.
    private static Span<float> Cleared(ref float[] items, int count)
    {
        if (items.Length < count)
        {
            items = new float[count];
            return items;
        }

        Span<float> cleared = items.AsSpan(0, count);
        cleared.Clear();
        return cleared;
    }

    // Adds `from`, whose first value is at the place `at` of `to`, times a weight; what is past an end is left out.
    private static void Add(ReadOnlySpan<float> from, int at, float weight, Span<float> to)
    {
        int start = Math.Max(at, 0);
        int end = Math.Min(at + from.Length, to.Length);
        if (start >= end || weight == 0)
        {
            return;
        }

        from = from[(start - at)..(end - at)];
        to = to[start..end];
        int x = 0;
        for (; x <= to.Length - Vector<float>.Count; x += Vector<float>.Count)
        {
            (new Vector<float>(to[x..]) + (new Vector<float>(from[x..]) * weight)).CopyTo(to[x..]);
        }

        for (; x < to.Length; x++)
        {
            to[x] += from[x] * weight;
        }
    }

    // The sum of a pass's weights.
    private static float Sum(int taps, float rate)
    {
        float sum = 1;
        for (int n = 1; n <= taps; n++)
        {
            sum += 2 * MathF.Exp(-rate * n * n);
        }

        return sum;
    }

    // Blurs the shape, drawn in the box `drawn`, into the picture of the box `shown`.
    private void BlurCast(
        ReadOnlySpan<byte> covered,
        in Vector4 drawn,
        in Vector4 shown,
        int across,
        float acrossRate,
        int down,
        float downRate,
        float shear
    )
    {
        int width = (int)(drawn.Z - drawn.X);
        int height = (int)(drawn.W - drawn.Y);
        Span<float> shape = Cleared(ref _shape, width * height);
        for (int i = 0; i < covered.Length; i++)
        {
            shape[i] = covered[i];
        }

        // Along the rows, with room for the taps on both sides.
        int wide = width + (2 * across);
        Span<float> rows = Cleared(ref _rows, wide * height);
        float share = 1 / Sum(across, acrossRate);
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<float> from = shape.Slice(y * width, width);
            Span<float> to = rows.Slice(y * wide, wide);
            for (int n = -across; n <= across; n++)
            {
                Add(from, across + n, share * MathF.Exp(-acrossRate * n * n), to);
            }
        }

        // Down the columns: the taps of the row n further down are `shear` times n to the side, between two pixels.
        int left = (int)(drawn.X - shown.X) - across;
        int top = (int)(drawn.Y - shown.Y);
        int pictureWidth = (int)(shown.Z - shown.X);
        int pictureHeight = (int)(shown.W - shown.Y);
        Span<float> picture = Cleared(ref _picture, pictureWidth * pictureHeight);
        share = 1 / Sum(down, downRate);
        for (int y = 0; y < pictureHeight; y++)
        {
            Span<float> to = picture.Slice(y * pictureWidth, pictureWidth);
            for (int n = Math.Max(-down, top - y); n <= Math.Min(down, top + height - 1 - y); n++)
            {
                ReadOnlySpan<float> from = rows.Slice((y + n - top) * wide, wide);
                float weight = share * MathF.Exp(-downRate * n * n);
                float aside = -shear * n;
                float whole = MathF.Floor(aside);
                Add(from, left + (int)whole, weight * (1 - (aside - whole)), to);
                Add(from, left + (int)whole + 1, weight * (aside - whole), to);
            }
        }
    }

    // Writes the picture, stretched to the frame's pixels, times what the shape leaves of each: `pixels` holds the shape's part.
    private void Stretch(Span<byte> pixels, int width, int height, Vector2 corner, float smaller, int pictureWidth)
    {
        for (int y = 0; y < height; y++)
        {
            float v = corner.Y + ((y + 0.5f) * smaller) - 0.5f;
            int row = (int)v;
            float low = v - row;
            ReadOnlySpan<float> above = _picture.AsSpan(row * pictureWidth, pictureWidth);
            ReadOnlySpan<float> below = low > 0 ? _picture.AsSpan((row + 1) * pictureWidth, pictureWidth) : above;
            Span<byte> line = pixels.Slice(y * width, width);
            for (int x = 0; x < line.Length; x++)
            {
                int inside = line[x];
                if (inside == byte.MaxValue)
                {
                    line[x] = 0;
                    continue;
                }

                float u = corner.X + ((x + 0.5f) * smaller) - 0.5f;
                int column = (int)u;
                float right = u - column;
                int next = right > 0 ? column + 1 : column;
                float upper = above[column] + ((above[next] - above[column]) * right);
                float lower = below[column] + ((below[next] - below[column]) * right);
                float share = upper + ((lower - upper) * low);
                line[x] = (byte)Math.Min((share * (1 - (inside / 255f))) + 0.5f, 255);
            }
        }
    }
}
