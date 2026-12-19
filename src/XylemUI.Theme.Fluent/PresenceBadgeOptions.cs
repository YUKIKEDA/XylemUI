using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The settings of a Fluent presence badge (design §13.1, "Persona と在席の印"): the <c>size</c> and <c>outOfOffice</c> of Fluent
/// v9's presence badge.
/// </summary>
public sealed record PresenceBadgeOptions
{
    /// <summary>
    /// Gets the size.
    /// </summary>
    public PresenceBadgeSize Size { get; init; } = PresenceBadgeSize.Medium;

    /// <summary>
    /// Gets whether the badge shows the out-of-office form of its presence, which it follows; <see langword="null"/> for never.
    /// </summary>
    public IReadOnlySignal<bool>? OutOfOffice { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PresenceBadgeOptions";
        }

        var text = RecordText.Begin("PresenceBadgeOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
