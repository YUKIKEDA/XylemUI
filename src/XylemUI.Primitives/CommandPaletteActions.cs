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
    /// <remarks>
    /// Bind the key with the condition <c>Window</c>, the shallowest context, so that a part of the window with a row of its own for
    /// the same keys takes them first. A row with no condition counts as the deepest and wins over the part's, and
    /// a part that takes the keys in a key handler, not in a row, gets them only when the palette does not: the keymap is tried
    /// before the handlers (<see cref="Keymap"/>).
    /// </remarks>
    [Action("palette::Toggle")]
    public sealed class Toggle : IAction;
}
