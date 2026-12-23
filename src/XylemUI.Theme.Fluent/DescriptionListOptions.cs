using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// How a Fluent description list lays its items out (design §13.1, "残りの 5 つのテーマだけの部品", question 17).
/// </summary>
public sealed record DescriptionListOptions
{
    /// <summary>
    /// Gets where the values go; <see cref="DescriptionListLayout.Horizontal"/> by default. The list keeps it at any width.
    /// </summary>
    public DescriptionListLayout Layout { get; init; }

    /// <summary>
    /// Gets the largest width of the keys' column of <see cref="DescriptionListLayout.Horizontal"/>, in logical pixels, at which a
    /// longer key wraps, a word wider than it still whole; <see langword="null"/>, the default, for a column as wide as the longest
    /// key. <see cref="DescriptionListLayout.Stacked"/> has no such column and does not read it.
    /// </summary>
    public float? MaxKeyWidth { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DescriptionListOptions";
        }

        var text = RecordText.Begin("DescriptionListOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
