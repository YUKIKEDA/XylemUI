namespace XylemUI.Primitives;

/// <summary>
/// The number a color's number field edits (design §13.1, "選ぶ組の残り", "色の選択"): a channel of the color in sRGB or in HSV.
/// </summary>
public enum ColorComponent : byte
{
    /// <summary>The red channel, from 0 to 255.</summary>
    Red,

    /// <summary>The green channel, from 0 to 255.</summary>
    Green,

    /// <summary>The blue channel, from 0 to 255.</summary>
    Blue,

    /// <summary>The hue, from 0 to 359 degrees.</summary>
    Hue,

    /// <summary>The saturation, from 0 to 100 percent.</summary>
    Saturation,

    /// <summary>The value, from 0 to 100 percent.</summary>
    Value,

    /// <summary>The alpha, from 0 to 100 percent.</summary>
    Alpha,
}
