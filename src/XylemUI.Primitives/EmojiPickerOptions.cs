using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The options of an emoji picker (design §13.1, "絵文字の選択").
/// </summary>
public sealed record EmojiPickerOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "EmojiPickerOptions";
        }

        var text = RecordText.Begin("EmojiPickerOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the emoji picked before, the newest first, which the app saved (<see cref="OnUsed"/>). One that is no emoji of the
    /// picker's, or that the fonts do not draw, is not shown.
    /// </summary>
    public IReadOnlyList<string> Recent { get; init; } = [];

    /// <summary>
    /// Gets what runs when an emoji is picked, after the picker's own function, with the emoji: the app puts it first in what it
    /// saves for <see cref="Recent"/>.
    /// </summary>
    public Action<string>? OnUsed { get; init; }

    /// <summary>
    /// Gets the most emoji picked before that are shown; 0 shows none.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The number is negative.</exception>
    public int MaxRecent
    {
        get;
        init => field = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(MaxRecent), value, "The number is 0 or more.");
    } = 21;

    /// <summary>
    /// Gets what makes the look of an emoji's cell, or <see langword="null"/> for its text. The cell is named by the emoji's name.
    /// </summary>
    public Func<string, Element>? Cell { get; init; }

    /// <summary>
    /// Gets what wraps the list of an emoji's skin tones, or <see langword="null"/> for nothing.
    /// </summary>
    public Func<Element, Element>? Panel { get; init; }

    /// <summary>
    /// Gets what a theme makes and draws of the parts, or <see langword="null"/> for the primitive's.
    /// </summary>
    internal EmojiPickerDress? Dress { get; init; }
}
