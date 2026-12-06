using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The stars, the step, and how a rating takes input (design §13.1, "The selection group", "Rating").
/// </summary>
public sealed record RatingOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "RatingOptions";
        }

        var text = RecordText.Begin("RatingOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the number of stars, which is the largest value; 5 by default (WinUI's <c>MaxRating</c>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 1.</exception>
    public int Max
    {
        get;
        init => field = value >= 1 ? value : throw new ArgumentOutOfRangeException(nameof(Max), value, "The Max of a rating is 1 or more.");
    } = 5;

    /// <summary>
    /// Gets the step of the values the user gives: 1, the default, for whole stars, or 0.5, for which the left half of a star gives
    /// half of it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is neither 1 nor 0.5.</exception>
    public double Step
    {
        get;
        init => field = value is 1 or 0.5 ? value : throw new ArgumentOutOfRangeException(nameof(Step), value, "The Step of a rating is 1 or 0.5.");
    } = 1;

    /// <summary>
    /// Gets a value indicating whether the user can take the value away: a press on the star of the value, Home, and Left or Down
    /// from the smallest value make it <see langword="null"/>. <see langword="true"/> by default (WinUI's <c>IsClearEnabled</c>).
    /// </summary>
    public bool AllowClear { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the rating only shows its value: it takes no press, no hover, no key, and no focus, and
    /// assistive technology reads it as read-only.
    /// </summary>
    public bool IsReadOnly { get; init; }

    /// <summary>
    /// Gets the value shown while the rating has none, such as the community's rating (WinUI's <c>PlaceholderValue</c>); with
    /// <see cref="RatingItemStates.Placeholder"/>, and read by assistive technology as the community's rating. <see langword="null"/>
    /// by default.
    /// </summary>
    public double? Placeholder { get; init; }
}
