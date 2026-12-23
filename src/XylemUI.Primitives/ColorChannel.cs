namespace XylemUI.Primitives;

/// <summary>
/// The channel of an <see cref="HsvColor"/> that a color slider moves (design §13.1, "選ぶ組の残り", "色の選択").
/// </summary>
public enum ColorChannel : byte
{
    /// <summary>The hue, from 0 to 359 degrees; an arrow at an end goes on from the other end.</summary>
    Hue,

    /// <summary>The saturation, from 0 to 100 percent.</summary>
    Saturation,

    /// <summary>The value, from 0 to 100 percent.</summary>
    Value,

    /// <summary>The alpha, from 0 to 100 percent.</summary>
    Alpha,
}
