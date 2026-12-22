namespace XylemUI.Primitives;

/// <summary>
/// The action of a command palette (design §13.1, "The command palette", "Opening and closing").
/// </summary>
public static class CommandPaletteActions
{
    /// <summary>
    /// Opens the window's command palette, or closes it. It has no key by default: an app binds one, such as Ctrl+Shift+P. The palette
    /// handles it wherever the focus is in its window.
    /// </summary>
    [Action("palette::Toggle")]
    public sealed class Toggle : IAction;
}
