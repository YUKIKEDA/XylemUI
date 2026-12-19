namespace XylemUI.Primitives;

/// <summary>
/// What moves an annotated scroll bar's position, which <see cref="AnnotatedScrollBarOptions.Scrolling"/> is told before the bar
/// writes it (design §13.1, "The shape of the annotated scroll bar").
/// </summary>
public enum AnnotatedScrollBarScrollKind : byte
{
    /// <summary>
    /// A press on the bar, which jumps to the place pressed.
    /// </summary>
    Press,

    /// <summary>
    /// A move of the pointer that holds the bar after a press.
    /// </summary>
    Drag,

    /// <summary>
    /// The arrow at the bar's start, the top or the left, once or repeated.
    /// </summary>
    ArrowStart,

    /// <summary>
    /// The arrow at the bar's end, the bottom or the right, once or repeated.
    /// </summary>
    ArrowEnd,
}
