using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The settings of a Fluent card (design §13.1, "Card"): Fluent v9's <c>appearance</c>, <c>orientation</c>, <c>size</c>, and
/// <c>selected</c>.
/// </summary>
public sealed record CardOptions
{
    /// <summary>
    /// Gets the look.
    /// </summary>
    public CardAppearance Appearance { get; init; }

    /// <summary>
    /// Gets which way the card lays out its children.
    /// </summary>
    public CardOrientation Orientation { get; init; }

    /// <summary>
    /// Gets the size, which sets the padding, the gap between the children, and the corners.
    /// </summary>
    public CardSize Size { get; init; }

    /// <summary>
    /// Gets whether the card is selected, which a press on the card turns; <see langword="null"/> for a card that cannot be
    /// selected. A card that can be selected is a check box (design §13.1, "選べるカード").
    /// </summary>
    public Signal<bool>? Selected { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CardOptions";
        }

        var text = RecordText.Begin("CardOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
