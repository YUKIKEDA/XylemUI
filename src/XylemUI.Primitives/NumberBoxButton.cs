namespace XylemUI.Primitives;

/// <summary>
/// A button of a number box (design §13.1, "NumberBox", "増減のボタン").
/// </summary>
public enum NumberBoxButton : byte
{
    /// <summary>The button that increases the value.</summary>
    Increase,

    /// <summary>The button that decreases the value.</summary>
    Decrease,
}
