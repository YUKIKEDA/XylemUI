using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// A color as hue, saturation, value, and alpha, in sRGB (design §13.1, "選ぶ組の残り", "色の選択"): the value of a color picker, which
/// keeps the hue of a gray that a <see cref="Color"/> loses.
/// </summary>
public readonly record struct HsvColor
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HsvColor"/> struct.
    /// </summary>
    /// <param name="hue">The hue in degrees, at least 0 and below 360.</param>
    /// <param name="saturation">The saturation, from 0 to 1.</param>
    /// <param name="value">The value (brightness), from 0 to 1.</param>
    /// <param name="alpha">The alpha, from 0 to 1; 1 is opaque.</param>
    /// <exception cref="ArgumentOutOfRangeException">A channel is out of its range or not a finite number.</exception>
    public HsvColor(float hue, float saturation, float value, float alpha = 1)
    {
        Hue = hue is >= 0 and < 360 ? hue : throw new ArgumentOutOfRangeException(nameof(hue), hue, "The hue is at least 0 and below 360.");
        Saturation = CheckUnit(saturation, nameof(saturation));
        Value = CheckUnit(value, nameof(value));
        Alpha = CheckUnit(alpha, nameof(alpha));
    }

    /// <summary>
    /// Gets the hue in degrees: 0 is red, 120 green, 240 blue.
    /// </summary>
    public float Hue { get; }

    /// <summary>
    /// Gets the saturation, from 0 (gray) to 1.
    /// </summary>
    public float Saturation { get; }

    /// <summary>
    /// Gets the value, from 0 (black) to 1.
    /// </summary>
    public float Value { get; }

    /// <summary>
    /// Gets the alpha, from 0 (transparent) to 1 (opaque).
    /// </summary>
    public float Alpha { get; }

    /// <summary>
    /// Returns the color of a <see cref="Color"/>; a gray's hue is 0.
    /// </summary>
    /// <param name="color">The color.</param>
    /// <returns>The color as hue, saturation, and value.</returns>
    public static HsvColor FromColor(Color color) => FromColor(color, 0);

    /// <summary>
    /// Returns the color of a <see cref="Color"/>, with a hue for a gray, which has none: a color picker keeps its hue when a
    /// channel's field makes a gray.
    /// </summary>
    /// <param name="color">The color.</param>
    /// <param name="hueAtGray">The hue a gray takes, at least 0 and below 360.</param>
    /// <returns>The color as hue, saturation, and value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="hueAtGray"/> is out of its range.</exception>
    public static HsvColor FromColor(Color color, float hueAtGray)
    {
        if (hueAtGray is not (>= 0 and < 360))
        {
            throw new ArgumentOutOfRangeException(nameof(hueAtGray), hueAtGray, "The hue is at least 0 and below 360.");
        }

        int r = color.R;
        int g = color.G;
        int b = color.B;
        int max = Math.Max(r, Math.Max(g, b));
        int min = Math.Min(r, Math.Min(g, b));
        int chroma = max - min;
        float hue = hueAtGray;
        if (chroma > 0)
        {
            float sector =
                max == r ? (float)(g - b) / chroma
                : max == g ? ((float)(b - r) / chroma) + 2
                : ((float)(r - g) / chroma) + 4;
            hue = sector * 60;
            if (hue < 0)
            {
                hue += 360;
            }

            // A value a float rounds up to 360 is red.
            if (hue >= 360)
            {
                hue = 0;
            }
        }

        float saturation = max == 0 ? 0 : (float)chroma / max;
        return new HsvColor(hue, saturation, max / 255f, color.A / 255f);
    }

    /// <summary>
    /// Returns the color as 8-bit channels, each rounded to the nearest.
    /// </summary>
    /// <returns>The color.</returns>
    public Color ToColor()
    {
        float chroma = Value * Saturation;
        float sector = Hue / 60;
        float x = chroma * (1 - MathF.Abs((sector % 2) - 1));
        (float r, float g, float b) = (int)sector switch
        {
            0 => (chroma, x, 0f),
            1 => (x, chroma, 0f),
            2 => (0f, chroma, x),
            3 => (0f, x, chroma),
            4 => (x, 0f, chroma),
            _ => (chroma, 0f, x),
        };
        float m = Value - chroma;
        return new Color(Byte(r + m), Byte(g + m), Byte(b + m), Byte(Alpha));
    }

    /// <summary>
    /// Returns the compiler's text of the channels, or the type's name in a NativeAOT publish (design §0.1, "record の文字").
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "HsvColor";
        }

        var text = RecordText.Begin("HsvColor");
        return RecordText.End(text, PrintMembers(text));
    }

    private static byte Byte(float unit) => (byte)Math.Clamp(MathF.Round(unit * 255, MidpointRounding.AwayFromZero), 0, 255);

    private static float CheckUnit(float value, string name) =>
        value is >= 0 and <= 1 ? value : throw new ArgumentOutOfRangeException(name, value, $"The {name} is from 0 to 1.");
}
