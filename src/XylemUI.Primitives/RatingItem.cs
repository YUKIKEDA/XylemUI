using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What one star of a rating shows (design §13.1, "The selection group", "Rating"): the element of the star reads it to draw itself.
/// </summary>
/// <param name="Index">The star's place, from 0.</param>
/// <param name="Fill">How much of the star is filled, from 0 to 1: the value shown less the star's place, within those.</param>
/// <param name="States">Whether the value shown is the hovered one or the placeholder.</param>
public readonly record struct RatingItem(int Index, double Fill, RatingItemStates States)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "RatingItem";
        }

        var text = RecordText.Begin("RatingItem");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// What value a star of a rating shows (design §13.1, "Rating"). Disabled and pressed are the pseudo-states of the star's element.
/// </summary>
[Flags]
public enum RatingItemStates : byte
{
    /// <summary>
    /// The rating's value.
    /// </summary>
    None = 0,

    /// <summary>
    /// The value under the pointer, which a press would give.
    /// </summary>
    Preview = 1,

    /// <summary>
    /// The placeholder, while the rating has no value (<see cref="RatingOptions.Placeholder"/>).
    /// </summary>
    Placeholder = 2,
}
