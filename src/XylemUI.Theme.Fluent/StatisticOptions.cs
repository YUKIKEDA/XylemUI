using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The settings of a Fluent statistic (design §13.1, "残りの 5 つのテーマだけの部品"): the text before its value and after it, written in
/// the value's text as Ant Design's <c>prefix</c> and <c>suffix</c>.
/// </summary>
public sealed record StatisticOptions
{
    /// <summary>
    /// Gets the text written just before the value, such as a currency's sign; <see langword="null"/> for none.
    /// </summary>
    public string? Prefix { get; init; }

    /// <summary>
    /// Gets the text written just after the value, such as a unit or "+12%"; <see langword="null"/> for none.
    /// </summary>
    public string? Suffix { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "StatisticOptions";
        }

        var text = RecordText.Begin("StatisticOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
