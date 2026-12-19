namespace XylemUI.Theme.Fluent;

/// <summary>
/// How a Fluent persona's avatar or presence badge and its text line up from top to bottom when the text is beside it (design §13.1,
/// "Persona と在席の印"): the <c>textAlignment</c> of Fluent v9's persona.
/// </summary>
public enum PersonaTextAlignment
{
    /// <summary>
    /// The default: at the top. A presence badge alone, below <see cref="PersonaSize.ExtraLarge"/>, is centered on the first line
    /// instead, and the other lines start under the first.
    /// </summary>
    Start,

    /// <summary>
    /// Centered on each other.
    /// </summary>
    Center,
}
