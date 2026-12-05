namespace XylemUI.Theme.Fluent;

/// <summary>
/// How much room a <see cref="FluentTheme"/> gives its parts (design §13.2, "密度").
/// </summary>
public enum Density
{
    /// <summary>
    /// Fluent's spacing and sizes; the default.
    /// </summary>
    Standard,

    /// <summary>
    /// Smaller spacing and parts. Its values are <see cref="Standard"/>'s: buttons keep their padding and size in it, as WinUI's
    /// do (design §13.1, "Compact の値").
    /// </summary>
    Compact,
}
