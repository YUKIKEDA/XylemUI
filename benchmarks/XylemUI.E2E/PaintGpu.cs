using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;
using XylemUI.Text;

namespace XylemUI.E2E;

// The GPU time of paints that do not move, with no window (row AN2): each case is one list drawn over and over in a 1920 x 1080
// texture on the hardware's device, timed by the renderer's timestamp queries. The fills are the size of the texture, so that the
// time is the pixels'. The cases take turns frame by frame, so that a change of the GPU's clock reaches them all; a pixel read back
// after each frame waits for the GPU. "text" has only grayscale glyphs, which the shapes' shader draws too.
internal static class PaintGpu
{
    private const int Width = 1920;
    private const int Height = 1080;
    private const int Fills = 20;

    private static readonly GradientStop[] _two = [new(0, Color.FromRgb(0xCC3333)), new(1, Color.FromRgb(0x3366CC))];
    private static readonly GradientStop[] _five =
    [
        new(0, Color.FromRgb(0xCC3333)),
        new(0.2f, Color.FromRgb(0xFFC080)),
        new(0.5f, Color.FromRgb(0x33AA66)),
        new(0.7f, Color.FromRgb(0x8040C0)),
        new(1, Color.FromRgb(0x3366CC)),
    ];

    public static int Run(int frames)
    {
        UiThread.Initialize();
        using var renderer = D3D11Renderer.CreateOffscreen(Width, Height, useWarp: false);
        using var atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
        renderer.StartMeasuringFrames();
        var linear = GradientBrush.Linear(135, _two);
        Paint line = Color.FromRgb(0xE8E8E8);
        var center = new Vector2(0.5f);
        (string Name, DisplayList List)[] cases =
        [
            ("linear", Filled(linear)),
            ("linear_five_oklab", Filled(GradientBrush.Linear(135, _five, GradientColorSpace.Oklab))),
            ("radial", Filled(GradientBrush.Radial(center, 1, _two))),
            ("conic", Filled(GradientBrush.Conic(center, 0, _two))),
            ("linear_bordered", Filled(linear, line)),
            ("linear_in_a_clip", Filled(linear, clipped: true)),
            ("linear_border", Filled(Color.FromRgb(0x3366CC), linear)),
            ("linear_and_linear_border", Filled(linear, linear)),
            ("small_linear", Small(linear)),
            ("rounded", Filled(Color.FromRgb(0x3366CC), line)),
            ("rounded_in_a_clip", Filled(Color.FromRgb(0x3366CC), line, clipped: true)),
            ("rectangle", Rectangles()),
            ("text", Text(atlas)),
            ("cross_fade", Filled(Halfway(linear, GradientBrush.Radial(center, 1, _two)))),
        ];

        var times = new List<double>[cases.Length];
        for (int c = 0; c < cases.Length; c++)
        {
            times[c] = new List<double>(frames);
        }

        // The first turns warm the caches and the clock.
        for (int i = -50; i < frames; i++)
        {
            for (int c = 0; c < cases.Length; c++)
            {
                renderer.Draw(cases[c].List, Color.FromRgb(0x202020), atlas);
                _ = renderer.ReadPixel(0, 0);
                double milliseconds;
                while (!renderer.TryReadGpuMilliseconds(out milliseconds))
                {
                    Thread.SpinWait(50);
                }

                if (i >= 0)
                {
                    times[c].Add(milliseconds * 1000);
                }
            }
        }

        using var report = new Report("paint-gpu");
        for (int c = 0; c < cases.Length; c++)
        {
            report.Series($"{cases[c].Name}_us", times[c]);
        }

        return 0;
    }

    private static DisplayList Filled(Paint paint, Paint? border = null, bool clipped = false)
    {
        var list = new DisplayList();
        if (clipped)
        {
            list.PushClip(0, 0, Width, Height, new CornerRadii(8));
        }

        Border? line = border is { } color ? new Border(new BorderWidths(2), color) : null;
        for (int i = 0; i < Fills; i++)
        {
            list.FillRect(0, 0, Width, Height, paint, new CornerRadii(8), line);
        }

        if (clipped)
        {
            list.Pop();
        }

        return list;
    }

    // 1,000 squares of 16 pixels, as the frames scene's with --shapes, without the shadows.
    private static DisplayList Small(Paint paint)
    {
        var list = new DisplayList();
        for (int i = 0; i < 1_000; i++)
        {
            list.FillRect((i % 50) * 20, (i / 50) * 20, 16, 16, paint, new CornerRadii(4), new Border(new BorderWidths(1), Color.FromRgb(0xE8E8E8)));
        }

        return list;
    }

    private static DisplayList Rectangles()
    {
        var list = new DisplayList();
        for (int i = 0; i < Fills; i++)
        {
            list.FillRect(0, 0, Width, Height, Color.FromRgb(0x3366CC));
        }

        return list;
    }

    private static DisplayList Text(GlyphAtlas atlas)
    {
        var list = new DisplayList();
        Font font = Scene.ReadFont();
        using var shaper = new TextShaper();
        ReadOnlySpan<ShapedGlyph> line = shaper.Shape(font, Scene.Line, TextLanguage.FromTag("ja"));
        for (int i = 0; i < 200; i++)
        {
            _ = list.DrawText(line, font, 24, atlas, 10 + ((i % 5) * 380), 26 + ((i / 5) * 26), Color.FromRgb(0xE8E8E8));
        }

        list.ResolveGlyphs(atlas);
        return list;
    }

    private static GradientBrush Halfway(GradientBrush from, GradientBrush to)
    {
        var mix = new GradientMix();
        mix.Start(from, to);
        mix.Move(0.5f);
        return mix.Brush;
    }
}
