namespace XylemUI.Tests;

// The color as hue, saturation, and value (row B2b, design §13.1, "選ぶ組の残り", "色の選択"): its conversions to and from a Color,
// the hue a gray keeps, and the checks of its channels.
public sealed class HsvColorTests
{
    /// <summary>
    /// The six sectors of the hue convert to the colors of their corners and back, and every color of 8-bit channels comes back the
    /// same after a round trip.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Convert the hues 0, 60, 120, 180, 240, and 300 at full saturation and value to a Color; convert each 8-bit color of a grid
    ///   of steps of 15 to an HsvColor and back.
    ///
    /// Expected:
    /// - Red, yellow, green, cyan, blue, magenta; each color of the grid unchanged.
    /// </remarks>
    [Fact]
    public void Conversions_RoundTrip()
    {
        Assert.Equal(
            [
                new Color(255, 0, 0),
                new Color(255, 255, 0),
                new Color(0, 255, 0),
                new Color(0, 255, 255),
                new Color(0, 0, 255),
                new Color(255, 0, 255),
            ],
            new float[] { 0, 60, 120, 180, 240, 300 }.Select(h => new HsvColor(h, 1, 1).ToColor())
        );
        for (int r = 0; r <= 255; r += 15)
        {
            for (int g = 0; g <= 255; g += 15)
            {
                for (int b = 0; b <= 255; b += 15)
                {
                    var color = new Color((byte)r, (byte)g, (byte)b, (byte)((r + g) / 2));
                    Assert.Equal(color, HsvColor.FromColor(color).ToColor());
                }
            }
        }
    }

    /// <summary>
    /// A gray has the hue 0, or the hue it is given to keep; a color with hue ignores that hue.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Convert a gray, black, and an orange, with and without a hue to keep.
    ///
    /// Expected:
    /// - The gray and black at the hue 0 without one, and at 200 with it, at the saturation 0; the orange at its own hue 30.
    /// </remarks>
    [Fact]
    public void Gray_KeepsTheHueItIsGiven()
    {
        var gray = new Color(128, 128, 128);
        var orange = new Color(255, 128, 0);

        Assert.Equal((0f, 0f), (HsvColor.FromColor(gray).Hue, HsvColor.FromColor(gray).Saturation));
        Assert.Equal((200f, 0f), (HsvColor.FromColor(gray, 200).Hue, HsvColor.FromColor(gray, 200).Saturation));
        Assert.Equal((200f, 0f), (HsvColor.FromColor(new Color(0, 0, 0), 200).Hue, HsvColor.FromColor(new Color(0, 0, 0), 200).Value));
        Assert.Equal(30f, HsvColor.FromColor(orange, 200).Hue, 0.2f);
    }

    /// <summary>
    /// A channel out of its range, or no finite number, is refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make colors of the hue 360 and -1, the saturation 1.5, the value NaN, the alpha -0.1; convert a gray with the hue 360 to keep.
    ///
    /// Expected:
    /// - Each throws <see cref="ArgumentOutOfRangeException"/> naming its channel.
    /// </remarks>
    [Fact]
    public void Channels_OutOfTheirRange_AreRefused()
    {
        Assert.Equal("hue", Assert.Throws<ArgumentOutOfRangeException>(() => new HsvColor(360, 0, 0)).ParamName);
        Assert.Equal("hue", Assert.Throws<ArgumentOutOfRangeException>(() => new HsvColor(-1, 0, 0)).ParamName);
        Assert.Equal("saturation", Assert.Throws<ArgumentOutOfRangeException>(() => new HsvColor(0, 1.5f, 0)).ParamName);
        Assert.Equal("value", Assert.Throws<ArgumentOutOfRangeException>(() => new HsvColor(0, 0, float.NaN)).ParamName);
        Assert.Equal("alpha", Assert.Throws<ArgumentOutOfRangeException>(() => new HsvColor(0, 0, 0, -0.1f)).ParamName);
        Assert.Equal("hueAtGray", Assert.Throws<ArgumentOutOfRangeException>(() => HsvColor.FromColor(default, 360)).ParamName);
    }
}
