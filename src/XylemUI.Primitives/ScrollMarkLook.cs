using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How an annotated scroll bar draws the marks of one kind (design §13.1, "The shape of the annotated scroll bar", PR #1378's
/// question 1): a rectangle of a color, across the track from an edge, and along it at least and at most a length. The theme gives it
/// for each kind (<see cref="AnnotatedScrollBarOptions.Mark"/>) and puts the kinds in columns with the cross start and length.
/// </summary>
/// <param name="Color">The color of the marks.</param>
/// <param name="CrossStart">Where the marks start across the track, in logical pixels from the track's edge on the content's side: the
/// left edge of a vertical bar, the right edge where the text runs right to left, and the top edge of a horizontal bar.</param>
/// <param name="CrossLength">How far the marks reach across the track, in logical pixels.</param>
/// <param name="MinLength">The least length of a mark along the track, in logical pixels.</param>
/// <param name="MaxLength">The most length of a mark along the track, in logical pixels; where it is below
/// <paramref name="MinLength"/>, the least length wins.</param>
public readonly record struct ScrollMarkLook(
    Color Color,
    float CrossStart,
    float CrossLength,
    float MinLength,
    float MaxLength = float.PositiveInfinity
)
{
    /// <summary>
    /// Gets where the marks start across the track.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number.</exception>
    public float CrossStart
    {
        get;
        init => field = Finite(value, nameof(CrossStart));
    } = Finite(CrossStart, nameof(CrossStart));

    /// <summary>
    /// Gets how far the marks reach across the track.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a finite number.</exception>
    public float CrossLength
    {
        get;
        init => field = Length(value, nameof(CrossLength));
    } = Length(CrossLength, nameof(CrossLength));

    /// <summary>
    /// Gets the least length of a mark along the track.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a finite number.</exception>
    public float MinLength
    {
        get;
        init => field = Length(value, nameof(MinLength));
    } = Length(MinLength, nameof(MinLength));

    /// <summary>
    /// Gets the most length of a mark along the track.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a number.</exception>
    public float MaxLength
    {
        get;
        init =>
            field =
                value >= 0
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(MaxLength), value, "The MaxLength of a scroll mark's look is 0 or more.");
    } =
        MaxLength >= 0
            ? MaxLength
            : throw new ArgumentOutOfRangeException(nameof(MaxLength), MaxLength, "The MaxLength of a scroll mark's look is 0 or more.");

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScrollMarkLook";
        }

        var text = RecordText.Begin("ScrollMarkLook");
        return RecordText.End(text, PrintMembers(text));
    }

    private static float Finite(float value, string name) =>
        float.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(name, value, "A length of a scroll mark's look is a finite number.");

    private static float Length(float value, string name) =>
        float.IsFinite(value) && value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(name, value, "A length of a scroll mark's look is 0 or a finite number above 0.");
}
