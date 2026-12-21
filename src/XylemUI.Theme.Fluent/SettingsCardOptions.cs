using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The settings of a Fluent settings row (design §13.1, "設定の行"): the Windows Community Toolkit's SettingsCard's
/// <c>Description</c> and <c>IsClickEnabled</c> with its <c>Click</c>.
/// </summary>
public sealed record SettingsCardOptions
{
    /// <summary>
    /// Gets the description, below the title, which describes the row's part (its described-by) or the row when a click runs an
    /// action; <c>default</c> for none. A node of the current tree with no parent.
    /// </summary>
    public Element Description { get; init; }

    /// <summary>
    /// Gets what a click, Enter, or Space on the row runs; <see langword="null"/> for a row that is not a button. A row that runs one
    /// is a button named by its title and described by its description, with a chevron at its end.
    /// </summary>
    public Action? OnClick { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "SettingsCardOptions";
        }

        var text = RecordText.Begin("SettingsCardOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
