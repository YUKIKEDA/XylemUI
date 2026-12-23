namespace XylemUI.Primitives;

/// <summary>
/// The names of colors that assistive technology reads for a color area (design §13.1, "選ぶ組の残り", "色の名前"; Issue #1595's
/// decisions 5, 8, and 9): 8 hues, each also light and dark, and 5 colors without hue, 29 in all, in English and Japanese. Each is
/// one message, not an adjective joined to a hue, so that a language that inflects the adjective can write it.
/// </summary>
internal static class ColorNames
{
    // A color whose saturation or value is below this has no hue to name.
    private const float NoHue = 0.15f;

    /// <summary>
    /// Returns what assistive technology reads for a color area's value: the name, the hue in degrees, the saturation and value in
    /// percent.
    /// </summary>
    /// <param name="color">The color.</param>
    /// <param name="strings">The primitives' strings of the window's locale.</param>
    /// <returns>The text.</returns>
    public static string ValueText(HsvColor color, PrimitiveStrings strings) =>
        strings.ColorAreaValueLabel(
            NameOf(color, strings),
            (int)Math.Round(color.Hue) % 360,
            (int)Math.Round(color.Saturation * 100),
            (int)Math.Round(color.Value * 100)
        );

    /// <summary>
    /// Returns the name of a color: black below 15 percent of value; without hue below 15 percent of saturation, by the value (dark
    /// gray below 40, gray below 65, light gray below 85, then white); else the hue's, light at a value of 80 percent and more with
    /// a saturation below 50, dark below a value of 45.
    /// </summary>
    /// <param name="color">The color.</param>
    /// <param name="strings">The primitives' strings of the window's locale.</param>
    /// <returns>The name.</returns>
    public static string NameOf(HsvColor color, PrimitiveStrings strings)
    {
        float s = color.Saturation;
        float v = color.Value;
        if (v < NoHue)
        {
            return strings.ColorNameBlack;
        }

        if (s < NoHue)
        {
            return v >= 0.85f ? strings.ColorNameWhite
                : v >= 0.65f ? strings.ColorNameLightGray
                : v >= 0.40f ? strings.ColorNameGray
                : strings.ColorNameDarkGray;
        }

        Tone tone =
            v >= 0.8f && s < 0.5f ? Tone.Light
            : v < 0.45f ? Tone.Dark
            : Tone.Plain;
        return HueOf(color.Hue) switch
        {
            0 => Pick(tone, strings.ColorNameRed, strings.ColorNameLightRed, strings.ColorNameDarkRed),
            1 => Pick(tone, strings.ColorNameOrange, strings.ColorNameLightOrange, strings.ColorNameDarkOrange),
            2 => Pick(tone, strings.ColorNameYellow, strings.ColorNameLightYellow, strings.ColorNameDarkYellow),
            3 => Pick(tone, strings.ColorNameGreen, strings.ColorNameLightGreen, strings.ColorNameDarkGreen),
            4 => Pick(tone, strings.ColorNameCyan, strings.ColorNameLightCyan, strings.ColorNameDarkCyan),
            5 => Pick(tone, strings.ColorNameBlue, strings.ColorNameLightBlue, strings.ColorNameDarkBlue),
            6 => Pick(tone, strings.ColorNamePurple, strings.ColorNameLightPurple, strings.ColorNameDarkPurple),
            _ => Pick(tone, strings.ColorNamePink, strings.ColorNameLightPink, strings.ColorNameDarkPink),
        };
    }

    /// <summary>
    /// Returns the hue's name, from 0 for red to 7 for pink, by its degrees: red from 345 to 15, orange to 45, yellow to 70, green
    /// to 165, cyan to 195, blue to 255, purple to 290, and pink to 345.
    /// </summary>
    /// <param name="hue">The hue in degrees.</param>
    /// <returns>The hue's name.</returns>
    internal static int HueOf(float hue) =>
        hue switch
        {
            >= 345 or < 15 => 0,
            < 45 => 1,
            < 70 => 2,
            < 165 => 3,
            < 195 => 4,
            < 255 => 5,
            < 290 => 6,
            _ => 7,
        };

    private static string Pick(Tone tone, string plain, string light, string dark) =>
        tone switch
        {
            Tone.Light => light,
            Tone.Dark => dark,
            _ => plain,
        };

    private enum Tone : byte
    {
        Plain,
        Light,
        Dark,
    }
}
