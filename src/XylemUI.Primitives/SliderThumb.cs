namespace XylemUI.Primitives;

/// <summary>
/// Which thumb of a slider an element is made for (design §13.1, "The selection group", "Primitives' places for the look").
/// </summary>
public enum SliderThumb : byte
{
    /// <summary>
    /// The one thumb of a slider of one value.
    /// </summary>
    Single,

    /// <summary>
    /// The thumb of a range slider's start.
    /// </summary>
    Start,

    /// <summary>
    /// The thumb of a range slider's end.
    /// </summary>
    End,
}
