using System.Numerics;
using TerraFX.Interop.DirectX;
using XylemUI.Platform.Windows;

namespace XylemUI.Rendering.D3D11.Tests;

// Spike for row B2b (Issue #1595), not for merge: can a color picker's area and sliders be drawn with gradients alone, and how far
// is each pixel from the exact HSV color? Each case is drawn on WARP and every pixel inside is compared with HSV-to-RGB at the
// pixel's center, rounded to 8 bits. The figures go to the test's output.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed unsafe class ColorGradientSpike(UiThreadFixture ui)
{
    private const int Left = 20;
    private const int Top = 20;
    private const int Width = 200;
    private const int Height = 120;

    private static readonly GradientStop[] HueStops =
    [
        new(0, Color.FromRgb(0xFF0000)),
        new(1 / 6f, Color.FromRgb(0xFFFF00)),
        new(2 / 6f, Color.FromRgb(0x00FF00)),
        new(3 / 6f, Color.FromRgb(0x00FFFF)),
        new(4 / 6f, Color.FromRgb(0x0000FF)),
        new(5 / 6f, Color.FromRgb(0xFF00FF)),
        new(1, Color.FromRgb(0xFF0000)),
    ];

    [Theory]
    [InlineData(0f)]
    [InlineData(17f)]
    [InlineData(120f)]
    [InlineData(200f)]
    [InlineData(299f)]
    public void Area_SaturationAcrossValueDown_OverAHue(float hue)
    {
        // A solid fill of the hue at full saturation and value, white fading out to the right (saturation), and black fading in
        // to the bottom (value), as Fluent v9 layers its ColorArea (useColorAreaStyles.styles.ts line 26).
        Color pure = ToColor(Hsv(hue, 1, 1));
        GradientBrush white = GradientBrush.Linear(90, [new(0, new Color(255, 255, 255, 255)), new(1, new Color(255, 255, 255, 0))]);
        GradientBrush black = GradientBrush.Linear(180, [new(0, new Color(0, 0, 0, 0)), new(1, new Color(0, 0, 0, 255))]);
        Run(
            $"area hue {hue}",
            list =>
            {
                list.FillRect(Left, Top, Width, Height, pure);
                list.FillRect(Left, Top, Width, Height, white, default);
                list.FillRect(Left, Top, Width, Height, black, default);
            },
            p => Hsv(hue, (p.X - Left) / Width, 1 - ((p.Y - Top) / Height))
        );
    }

    [Fact]
    public void HueSlider_SevenStops()
    {
        GradientBrush brush = GradientBrush.Linear(90, HueStops);
        Run("hue slider", list => list.FillRect(Left, Top, Width, Height, brush, default), p => Hsv(360 * (p.X - Left) / Width, 1, 1));
    }

    [Fact]
    public void HueRing_ConicSevenStops()
    {
        // The square box's center; the angle clockwise from up is the hue (the ring's inner cut is a clip; every pixel is compared).
        GradientBrush brush = GradientBrush.Conic(new Vector2(0.5f), 0, HueStops);
        const int side = Height;
        Run(
            "hue ring (conic)",
            list => list.FillRect(Left, Top, side, side, brush, default),
            p =>
            {
                float dx = p.X - (Left + (side / 2f));
                float dy = p.Y - (Top + (side / 2f));
                float degrees = MathF.Atan2(dx, -dy) * 180 / MathF.PI;
                return Hsv(degrees < 0 ? degrees + 360 : degrees, 1, 1);
            },
            new Vector4(Left, Top, side, side),
            skipCenter: 3
        );
    }

    [Theory]
    [InlineData(40f, 0.8f)]
    [InlineData(250f, 0.35f)]
    public void SaturationSlider_TwoStops(float hue, float value)
    {
        GradientBrush brush = GradientBrush.Linear(90, [new(0, ToColor(Hsv(hue, 0, value))), new(1, ToColor(Hsv(hue, 1, value)))]);
        Run(
            $"saturation slider hue {hue} value {value}",
            list => list.FillRect(Left, Top, Width, Height, brush, default),
            p => Hsv(hue, (p.X - Left) / Width, value)
        );
    }

    [Theory]
    [InlineData(40f, 0.8f)]
    [InlineData(250f, 0.35f)]
    public void ValueSlider_TwoStops(float hue, float saturation)
    {
        GradientBrush brush = GradientBrush.Linear(90, [new(0, ToColor(Hsv(hue, saturation, 0))), new(1, ToColor(Hsv(hue, saturation, 1)))]);
        Run(
            $"value slider hue {hue} saturation {saturation}",
            list => list.FillRect(Left, Top, Width, Height, brush, default),
            p => Hsv(hue, saturation, (p.X - Left) / Width)
        );
    }

    [Fact]
    public void AreaInOklab_IsNotHsv()
    {
        // The same layers with Oklab interpolation, to show that the color space must be sRGB.
        Color pure = ToColor(Hsv(120, 1, 1));
        GradientBrush white = GradientBrush.Linear(
            90,
            [new(0, new Color(255, 255, 255, 255)), new(1, new Color(255, 255, 255, 0))],
            GradientColorSpace.Oklab
        );
        GradientBrush black = GradientBrush.Linear(180, [new(0, new Color(0, 0, 0, 0)), new(1, new Color(0, 0, 0, 255))], GradientColorSpace.Oklab);
        Run(
            "area hue 120, Oklab",
            list =>
            {
                list.FillRect(Left, Top, Width, Height, pure);
                list.FillRect(Left, Top, Width, Height, white, default);
                list.FillRect(Left, Top, Width, Height, black, default);
            },
            p => Hsv(120, (p.X - Left) / Width, 1 - ((p.Y - Top) / Height))
        );
    }

    private void Run(string name, Action<DisplayList> write, Func<Vector2, Vector3> exact, Vector4? box = null, int skipCenter = 0)
    {
        Vector4 area = box ?? new Vector4(Left, Top, Width, Height);
        string line = string.Empty;
        ui.Invoke(() =>
        {
            using var window = new Win32Window("color spike", 260, 180);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            var list = new DisplayList();
            write(list);
            renderer.Draw(list, Color.FromRgb(0x808080));
            ID3D11Texture2D* capture = renderer.CaptureBackBuffer();
            try
            {
                Color[] pixels = renderer.ReadCapturedPixels(capture, width, height);
                int largest = 0;
                long sum = 0;
                int count = 0;
                int over1 = 0;
                int over2 = 0;
                (int X, int Y) worst = default;
                float cx = area.X + (area.Z / 2);
                float cy = area.Y + (area.W / 2);
                for (int y = (int)area.Y; y < (int)(area.Y + area.W); y++)
                {
                    for (int x = (int)area.X; x < (int)(area.X + area.Z); x++)
                    {
                        var p = new Vector2(x + 0.5f, y + 0.5f);
                        if (skipCenter > 0 && MathF.Abs(p.X - cx) < skipCenter && MathF.Abs(p.Y - cy) < skipCenter)
                        {
                            continue;
                        }

                        Color expected = ToColor(exact(p));
                        Color actual = pixels[(y * width) + x];
                        int d = Math.Max(Math.Abs(expected.R - actual.R), Math.Max(Math.Abs(expected.G - actual.G), Math.Abs(expected.B - actual.B)));
                        if (d > largest)
                        {
                            (largest, worst) = (d, (x, y));
                        }

                        sum += d;
                        count++;
                        over1 += d > 1 ? 1 : 0;
                        over2 += d > 2 ? 1 : 0;
                    }
                }

                line =
                    $"{name}: pixels {count}, largest {largest} at ({worst.X}, {worst.Y}), mean {(double)sum / count:0.000}, over 1: {over1}, over 2: {over2}";
            }
            finally
            {
                _ = capture->Release();
            }
        });
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "color-spike.txt"), line + Environment.NewLine);
    }

    // HSV to RGB in 0..1, hue in degrees.
    private static Vector3 Hsv(float hue, float saturation, float value)
    {
        float h = (((hue % 360) + 360) % 360) / 60;
        float c = value * saturation;
        float x = c * (1 - MathF.Abs((h % 2) - 1));
        Vector3 rgb = (int)h switch
        {
            0 => new(c, x, 0),
            1 => new(x, c, 0),
            2 => new(0, c, x),
            3 => new(0, x, c),
            4 => new(x, 0, c),
            _ => new(c, 0, x),
        };
        return rgb + new Vector3(value - c);
    }

    private static Color ToColor(Vector3 rgb) =>
        new(
            (byte)MathF.Round(Math.Clamp(rgb.X, 0, 1) * 255),
            (byte)MathF.Round(Math.Clamp(rgb.Y, 0, 1) * 255),
            (byte)MathF.Round(Math.Clamp(rgb.Z, 0, 1) * 255),
            255
        );
}
