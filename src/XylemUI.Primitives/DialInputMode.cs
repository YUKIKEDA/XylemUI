namespace XylemUI.Primitives;

/// <summary>
/// How a dial turns a drag into its value (design §13.1, "The selection group", "Dial"; Qt Quick's <c>Dial.inputMode</c>).
/// </summary>
public enum DialInputMode : byte
{
    /// <summary>
    /// By the angle of the pointer around the center: a press moves the value to it.
    /// </summary>
    Circular,

    /// <summary>
    /// By how far the pointer moves right or left from the press: twice the width moves the whole range, and a press alone does not
    /// move the value.
    /// </summary>
    Horizontal,

    /// <summary>
    /// By how far the pointer moves up or down from the press: twice the height moves the whole range, and a press alone does not
    /// move the value.
    /// </summary>
    Vertical,
}
