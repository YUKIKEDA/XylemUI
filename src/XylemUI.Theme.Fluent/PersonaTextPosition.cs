namespace XylemUI.Theme.Fluent;

/// <summary>
/// Where a Fluent persona's text is beside its avatar or presence badge (design §13.1, "Persona と在席の印"): the
/// <c>textPosition</c> of Fluent v9's persona.
/// </summary>
public enum PersonaTextPosition
{
    /// <summary>
    /// The default: after it, on its right.
    /// </summary>
    After,

    /// <summary>
    /// Before it, on its left, each line ending at the same place.
    /// </summary>
    Before,

    /// <summary>
    /// Below it, each line centered under it.
    /// </summary>
    Below,
}
