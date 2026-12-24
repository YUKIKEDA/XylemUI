using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a row of a command palette shows (design §13.1, "The command palette"): a signal for each value, since the palette uses a row
/// again for another action as the user types and scrolls. The values of a row change together: an effect that reads several of them
/// runs once, with all of them of the same action.
/// </summary>
/// <param name="Title">The action's title (<see cref="ActionRegistry.TitleOf"/>).</param>
/// <param name="Action">The action, with its default arguments.</param>
/// <param name="Keys">The row of the keymap whose keys ask for the action where the focus was before the palette opened;
/// <see langword="null"/> for none.</param>
/// <param name="Matches">The positions in <paramref name="Title"/>, in UTF-16 code units and in order, of the characters the typed text
/// matched; empty while nothing is typed, and when the text matched only the action's English name. The signal holds one list, which
/// the palette changes in place and then tells its readers of: a reader that keeps the positions past the next keystroke copies
/// them.</param>
/// <param name="IsSelected">Whether Enter chooses the action.</param>
public sealed record CommandPaletteRow(
    IReadOnlySignal<string> Title,
    IReadOnlySignal<IAction> Action,
    IReadOnlySignal<KeyBinding?> Keys,
    IReadOnlySignal<IReadOnlyList<int>> Matches,
    IReadOnlySignal<bool> IsSelected
)
{
    /// <summary>
    /// Gets the text of <see cref="Keys"/> in the window's locale, made when the palette opened, so that a row that shows it makes no
    /// text at a keystroke; <see langword="null"/> for none.
    /// </summary>
    internal IReadOnlySignal<string?>? KeysText { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CommandPaletteRow";
        }

        var text = RecordText.Begin("CommandPaletteRow");
        return RecordText.End(text, PrintMembers(text));
    }
}
