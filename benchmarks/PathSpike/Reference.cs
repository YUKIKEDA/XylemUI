using System.Numerics;

namespace PathSpike;

/// <summary>
/// The true coverage: the nonzero spans of many lines within each pixel row, each with its exact ends in x. It counts a point that is
/// covered twice once, unlike a sum of signed areas. <see cref="Check"/> holds it against points tested one by one.
/// </summary>
internal sealed class Reference
{
    private readonly Buf<(float X, int Turn)> _crossings = new();
    private readonly Buf<int> _starts = new();
    private readonly Buf<float> _row = new();
    private readonly Buf<Seg> _moved = new();

    /// <summary>Draws the red channel of the scene's items over black, as the renderer's blend does, from 0 to 1.</summary>
    public float[] Draw(Scene scene, int lines)
    {
        var image = new float[Scene.Width * Scene.Height];
        foreach (Item item in scene.Items)
        {
            if (item.IsClip)
            {
                continue;
            }

            _moved.Count = 0;
            if (item.IsBox)
            {
                Vector4 b = item.Box;
                Geometry.Polygon(_moved, [new(b.X, b.Y), new(b.Z, b.Y), new(b.Z, b.W), new(b.X, b.W)]);
            }
            else
            {
                MaskWay.Place(item, _moved);
            }

            Fill(_moved.Span, lines, (item.Color & 0xFF) / 255f, image);
        }

        // The group is cut as a whole: what the content is, times how much of the pixel the path covers.
        if (scene.Items[0].IsClip)
        {
            var cut = new float[image.Length];
            MaskWay.Place(scene.Items[0], _moved);
            Fill(_moved.Span, lines, 1, cut);
            for (int i = 0; i < image.Length; i++)
            {
                image[i] *= cut[i];
            }
        }

        return image;
    }

    /// <summary>A star that crosses itself, against 128 by 128 points in each pixel.</summary>
    public static void Check()
    {
        var segs = new Buf<Seg>();
        Geometry.Polygon(segs, [new(2.3f, 1.2f), new(28.7f, 9.4f), new(4.1f, 25.6f), new(17.9f, 0.3f), new(21.2f, 29.8f)]);
        var image = new float[Scene.Width * Scene.Height];
        new Reference().Fill(segs.Span, 64, 1, image);
        float worst = 0;
        const int Side = 128;
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                int inside = 0;
                for (int i = 0; i < Side * Side; i++)
                {
                    float px = x + (((i % Side) + 0.5f) / Side);
                    float py = y + (((i / Side) + 0.5f) / Side);
                    int winding = 0;
                    foreach (ref readonly Seg s in segs.Span)
                    {
                        if ((s.Y0 <= py) != (s.Y1 <= py) && s.X0 + ((py - s.Y0) / (s.Y1 - s.Y0) * (s.X1 - s.X0)) < px)
                        {
                            winding += s.Y1 > s.Y0 ? 1 : -1;
                        }
                    }

                    inside += winding != 0 ? 1 : 0;
                }

                worst = Math.Max(worst, Math.Abs(((float)inside / (Side * Side)) - image[(y * Scene.Width) + x]));
            }
        }

        Console.WriteLine($"reference against {Side * Side} points a pixel: at most {worst * 255:F2}/255 apart");
    }

    private void Fill(ReadOnlySpan<Seg> segs, int lines, float color, float[] image)
    {
        int rows = Scene.Height * lines;
        Span<int> starts = _starts.Zeroed(rows + 2);
        foreach (ref readonly Seg s in segs)
        {
            (int from, int to) = Rows(s, lines, rows);
            for (int r = from; r < to; r++)
            {
                starts[r + 2]++;
            }
        }

        for (int r = 2; r < starts.Length; r++)
        {
            starts[r] += starts[r - 1];
        }

        Span<(float X, int Turn)> crossings = _crossings.Sized(starts[^1]);
        foreach (ref readonly Seg s in segs)
        {
            (int from, int to) = Rows(s, lines, rows);
            double slope = (s.X1 - (double)s.X0) / (s.Y1 - (double)s.Y0);
            for (int r = from; r < to; r++)
            {
                double y = (r + 0.5) / lines;
                crossings[starts[r + 1]++] = ((float)(s.X0 + ((y - s.Y0) * slope)), s.Y1 > s.Y0 ? 1 : -1);
            }
        }

        // The scatter moved each start to its line's end, so line r is now starts[r]..starts[r + 1].
        for (int y = 0; y < Scene.Height; y++)
        {
            if (starts[y * lines] == starts[(y + 1) * lines])
            {
                continue;
            }

            Span<float> row = _row.Zeroed(Scene.Width);
            for (int r = y * lines; r < (y + 1) * lines; r++)
            {
                Span<(float X, int Turn)> line = crossings[starts[r]..starts[r + 1]];
                line.Sort(static (a, b) => a.X.CompareTo(b.X));
                int winding = 0;
                float open = 0;
                foreach ((float x, int turn) in line)
                {
                    if (winding == 0)
                    {
                        open = x;
                    }

                    winding += turn;
                    if (winding == 0)
                    {
                        AddSpan(row, open, x);
                    }
                }
            }

            for (int x = 0; x < Scene.Width; x++)
            {
                float coverage = Math.Min(row[x] / lines, 1);
                ref float at = ref image[(y * Scene.Width) + x];
                at += (color - at) * coverage;
            }
        }
    }

    private static void AddSpan(Span<float> row, float from, float to)
    {
        from = Math.Clamp(from, 0, row.Length);
        to = Math.Clamp(to, 0, row.Length);
        for (int x = (int)from; x < to; x++)
        {
            row[x] += Math.Min(to, x + 1) - Math.Max(from, x);
        }
    }

    // The lines whose middle lies in [top, bottom) of the segment.
    private static (int From, int To) Rows(in Seg s, int lines, int rows)
    {
        double top = Math.Min(s.Y0, s.Y1);
        double bottom = Math.Max(s.Y0, s.Y1);
        return (Math.Clamp((int)Math.Ceiling((top * lines) - 0.5), 0, rows), Math.Clamp((int)Math.Ceiling((bottom * lines) - 0.5), 0, rows));
    }
}
