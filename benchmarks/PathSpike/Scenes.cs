using System.Numerics;

namespace PathSpike;

internal enum Motion
{
    /// <summary>Nothing changes: the caches hold.</summary>
    Still,

    /// <summary>The item moves by a part of a pixel each frame.</summary>
    Move,

    /// <summary>The item's scale goes between 0.75 and 1.25.</summary>
    Scale,

    /// <summary>The points change each frame.</summary>
    Morph,
}

/// <summary>One item in painting order: a box, or a path of lines in its own space, moved and scaled.</summary>
internal sealed class Item
{
    public readonly Buf<Seg> Segs = new();

    /// <summary>Of a stroked item: its middle line, and in <see cref="Width"/> its width. Segs is its outline.</summary>
    public readonly Buf<Vector2> Middle = new();
    public float Width;
    public bool IsBox;
    public Vector4 Box;
    public Vector4 Bounds;
    public Vector2 Position;
    public float Scale = 1;
    public uint Color = 0xFFFFFFFF;

    /// <summary>The path cuts every other item of the scene, and is not drawn itself. Only the first item.</summary>
    public bool IsClip;
}

internal sealed class Scene
{
    public const int Width = 1920;
    public const int Height = 1200;
    private const float Tolerance = 0.1f;

    private readonly Buf<Vector2> _points = new();
    private readonly Action<Scene, int> _shape;
    private readonly Vector2[] _home;

    private Scene(string name, Motion motion, int items, Action<Scene, int> shape)
    {
        Name = name;
        Motion = motion;
        _shape = shape;
        Items = new Item[items];
        for (int i = 0; i < items; i++)
        {
            Items[i] = new Item();
        }

        Shape(0);
        _home = Array.ConvertAll(Items, item => item.Position);
    }

    public string Name { get; }

    public Motion Motion { get; }

    public Item[] Items { get; }

    /// <summary>The five scenes of the report: small still shapes, chart lines that change, a large shape in four motions, lines between boxes, hard edges.</summary>
    public static IEnumerable<Scene> All()
    {
        yield return new Scene("1 icons 200", Motion.Still, 200, Icons);
        yield return new Scene("2 line 1000", Motion.Morph, 1, (s, f) => s.Line(f, 1000));
        yield return new Scene("2 line 10000", Motion.Morph, 1, (s, f) => s.Line(f, 10000));
        yield return new Scene("2 area+line 1000", Motion.Morph, 2, (s, f) => s.Area(f, 1000));
        yield return new Scene("2 area+line 10000", Motion.Morph, 2, (s, f) => s.Area(f, 10000));
        yield return new Scene("3 blob still", Motion.Still, 1, Blob);
        yield return new Scene("3 blob move", Motion.Move, 1, Blob);
        yield return new Scene("3 blob scale", Motion.Scale, 1, Blob);
        yield return new Scene("3 blob morph", Motion.Morph, 1, Blob);
        yield return new Scene("4 links+boxes still", Motion.Still, 1000, Links);
        yield return new Scene("4 links+boxes morph", Motion.Morph, 1000, Links);
        yield return new Scene("5 edges", Motion.Still, 10, Edges);
        yield return new Scene("6 clip still", Motion.Still, 602, Clip);
        yield return new Scene("6 clip move", Motion.Move, 602, Clip);
    }

    /// <summary>Sets the frame. Only a morph makes the points again.</summary>
    public void Update(int frame)
    {
        if (Motion == Motion.Move)
        {
            for (int i = 0; i < Items.Length; i++)
            {
                Items[i].Position = _home[i] + new Vector2(frame % 97 * 0.37f, frame % 89 * 0.23f);
            }
        }
        else if (Motion == Motion.Scale)
        {
            foreach (Item item in Items)
            {
                item.Scale = 1 + (0.25f * MathF.Sin(frame * 0.1f));
            }
        }
        else if (Motion == Motion.Morph)
        {
            Shape(frame);
        }
    }

    private void Shape(int frame)
    {
        foreach (Item item in Items)
        {
            item.Segs.Count = 0;
            item.Width = 0;
        }

        _shape(this, frame);
        foreach (Item item in Items)
        {
            item.Bounds = Geometry.Bounds(item.Segs.Span);
        }
    }

    private static void Icons(Scene scene, int frame)
    {
        for (int i = 0; i < scene.Items.Length; i++)
        {
            Item item = scene.Items[i];
            item.Position = new Vector2(20.3f + (i % 20 * 40), 20.6f + (i / 20 * 40));

            // A waved ring of 5 to 9 lobes, with a round hole turned the other way.
            scene.Ring(item.Segs, new Vector2(12), 10, 5 + (i % 5), 0.12f, i * 0.1f, reverse: false);
            scene.Ring(item.Segs, new Vector2(12), 4.5f, 8, 0, 0, reverse: true);
        }
    }

    private static void Blob(Scene scene, int frame)
    {
        Item item = scene.Items[0];
        item.Position = new Vector2(120.25f, 100.5f);
        float phase = frame * 0.02f;
        scene.Ring(item.Segs, new Vector2(400), 370, 24, 0.07f, phase, reverse: false);
        scene.Ring(item.Segs, new Vector2(400), 200, 12, 0.2f, -phase, reverse: true);
    }

    private static void Links(Scene scene, int frame)
    {
        for (int i = 0; i < scene.Items.Length; i++)
        {
            Item item = scene.Items[i];
            int n = i / 2;
            var cell = new Vector2(n % 25 * 74, n / 25 * 56);
            if ((i & 1) == 0)
            {
                item.Position = cell + new Vector2(10.5f, 10.5f);
                item.Color = 0xFFB0B0B0;
                float dip = 60 + (10 * MathF.Sin((frame * 0.05f) + n));
                scene._points.Count = 0;
                scene._points.Add(Vector2.Zero);
                Geometry.Quad(scene._points, Vector2.Zero, new Vector2(40, 0), new Vector2(50, dip / 2), Tolerance);
                Geometry.Quad(scene._points, new Vector2(50, dip / 2), new Vector2(60, dip), new Vector2(100, dip), Tolerance);
                Stroke(item, scene._points.Span, 1.5f);
            }
            else
            {
                item.IsBox = true;
                item.Box = new Vector4(cell.X + 30, cell.Y + 20, cell.X + 70, cell.Y + 44);
                item.Color = 0xFF806040;
            }
        }
    }

    // A picture and 600 boxes of a glyph's size over it, cut by a waved ring with a hole. The moving scene moves the clip alone.
    private static void Clip(Scene scene, int frame)
    {
        Item clip = scene.Items[0];
        clip.IsClip = true;
        clip.Position = new Vector2(100.25f, 100.5f);
        scene.Ring(clip.Segs, new Vector2(300), 270, 16, 0.08f, 0, reverse: false);
        scene.Ring(clip.Segs, new Vector2(300), 90, 8, 0, 0, reverse: true);
        Item picture = scene.Items[1];
        picture.IsBox = true;
        picture.Box = new Vector4(110, 110, 710, 710);
        picture.Color = 0xFF3060FF;
        for (int i = 2; i < scene.Items.Length; i++)
        {
            Item glyph = scene.Items[i];
            int n = i - 2;
            glyph.IsBox = true;
            glyph.Box = new Vector4(120 + (n % 40 * 14), 120 + (n / 40 * 38), 129 + (n % 40 * 14), 134 + (n / 40 * 38));
            glyph.Color = 0xFF202020;
        }
    }

    private static void Edges(Scene scene, int frame)
    {
        Item[] items = scene.Items;
        Span<Vector2> star = stackalloc Vector2[5];
        for (int i = 0; i < 5; i++)
        {
            star[i] = new Vector2(100) + (Turn(i * 2 / 5f) * 90);
        }

        // Crosses itself; the nonzero rule fills the middle.
        Geometry.Polygon(items[0].Segs, star);

        // Two sharp angles, one inside and one past the miter limit.
        Stroke(items[1], [new(10, 150), new(60, 30), new(110, 150)], 8);
        Stroke(items[2], [new(10, 150), new(24, 30), new(38, 150)], 8);

        // Thinner than a pixel, at three slopes.
        Stroke(items[3], [new(5, 5), new(180, 12)], 0.5f);
        Stroke(items[4], [new(5, 5), new(180, 120)], 0.25f);
        Stroke(items[5], [new(5, 5), new(12, 180)], 0.5f);

        // A slope of 1 in 50, where steps show first; a thin wedge; a triangle; two squares that overlap.
        Stroke(items[6], [new(5, 5), new(255, 10)], 1.5f);
        Geometry.Polygon(items[7].Segs, [new(5, 5), new(200, 8), new(5, 11)]);
        Geometry.Polygon(items[8].Segs, [new(5.3f, 5.7f), new(150.2f, 40.1f), new(30.9f, 160.4f)]);
        Geometry.Polygon(items[9].Segs, [new(10.5f, 10.5f), new(110.5f, 10.5f), new(110.5f, 110.5f), new(10.5f, 110.5f)]);
        Geometry.Polygon(items[9].Segs, [new(60.5f, 60.5f), new(160.5f, 60.5f), new(160.5f, 160.5f), new(60.5f, 160.5f)]);
        for (int i = 0; i < items.Length; i++)
        {
            items[i].Position = new Vector2(20 + (i % 5 * 300), 20 + (i / 5 * 260));
        }
    }

    private static void Stroke(Item item, ReadOnlySpan<Vector2> points, float width)
    {
        Geometry.Stroke(item.Segs, points, width);
        points.CopyTo(item.Middle.Sized(points.Length));
        item.Width = width;
    }

    private void Line(int frame, int count)
    {
        Values(frame, count);
        Items[0].Position = new Vector2(200, 200);
        Stroke(Items[0], _points.Span, 1.5f);
    }

    private void Area(int frame, int count)
    {
        Values(frame, count);
        Items[0].Position = Items[1].Position = new Vector2(200, 200);
        Items[0].Color = 0xFF604020;
        Buf<Seg> area = Items[0].Segs;
        ReadOnlySpan<Vector2> points = _points.Span;
        for (int i = 0; i + 1 < points.Length; i++)
        {
            Geometry.Line(area, points[i], points[i + 1]);
        }

        var right = new Vector2(points[^1].X, 450);
        var left = new Vector2(points[0].X, 450);
        Geometry.Line(area, points[^1], right);
        Geometry.Line(area, right, left);
        Geometry.Line(area, left, points[0]);
        Stroke(Items[1], points, 1.5f);
    }

    /// <summary>A series over 1,200 by 450 pixels: two slow waves, and noise that differs for each point and moves with the frame.</summary>
    private void Values(int frame, int count)
    {
        _points.Count = 0;
        for (int i = 0; i < count; i++)
        {
            uint hash = (uint)(i + frame) * 2654435761u;
            float noise = ((hash >> 16) / 65535f) - 0.5f;
            float t = (float)(i + frame) / (count - 1);
            float y = 225 - (120 * MathF.Sin(t * 9)) - (50 * MathF.Sin(t * 31)) - (60 * noise);
            _points.Add(new Vector2(1200f * i / (count - 1), y));
        }
    }

    /// <summary>A closed ring of quadratic curves whose radius waves.</summary>
    private void Ring(Buf<Seg> to, Vector2 center, float radius, int lobes, float wave, float phase, bool reverse)
    {
        _points.Count = 0;
        int n = lobes * 2;
        Vector2 at = (Control(n - 1) + Control(0)) / 2;
        for (int i = 0; i < n; i++)
        {
            Vector2 control = Control(i);
            Vector2 end = (control + Control((i + 1) % n)) / 2;
            Geometry.Quad(_points, at, control, end, Tolerance);
            at = end;
        }

        if (reverse)
        {
            _points.Span.Reverse();
        }

        Geometry.Polygon(to, _points.Span);

        Vector2 Control(int i) => center + (Turn(((float)i / n) + phase) * radius * (1 + ((i & 1) == 0 ? wave : -wave)));
    }

    private static Vector2 Turn(float turns) => new(MathF.Sin(turns * MathF.Tau), -MathF.Cos(turns * MathF.Tau));
}
