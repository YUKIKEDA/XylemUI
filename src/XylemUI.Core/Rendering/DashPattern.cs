namespace XylemUI;

/// <summary>
/// The lengths of a dash pattern with any number of dashes (design §5.0, "The API of paths"), made once and not changed: drawn, left,
/// drawn, and so on, as SVG's <c>stroke-dasharray</c>. Two patterns are equal when their lengths are.
/// </summary>
public sealed class DashPattern : IEquatable<DashPattern>
{
    private readonly float[] _lengths;

    /// <summary>
    /// Initializes a new instance of the <see cref="DashPattern"/> class.
    /// </summary>
    /// <param name="lengths">
    /// The lengths, in logical pixels, the first of a dash and the second of the space after it. An odd number of them is repeated
    /// once, so that a dash of the first round is a space of the second.
    /// </param>
    /// <exception cref="ArgumentException">
    /// There is no length, a length is negative or not a finite number, or all of them are 0.
    /// </exception>
    public DashPattern(params ReadOnlySpan<float> lengths)
    {
        double period = 0;
        foreach (float length in lengths)
        {
            if (!(length >= 0) || !float.IsFinite(length))
            {
                throw new ArgumentException("A length of a dash pattern is a finite number at or above 0.", nameof(lengths));
            }

            period += length;
        }

        if (period == 0)
        {
            throw new ArgumentException("A dash pattern has a length above 0.", nameof(lengths));
        }

        bool isOdd = (lengths.Length & 1) != 0;
        _lengths = new float[isOdd ? lengths.Length * 2 : lengths.Length];
        lengths.CopyTo(_lengths);
        if (isOdd)
        {
            lengths.CopyTo(_lengths.AsSpan(lengths.Length));
        }
    }

    /// <summary>
    /// Gets the lengths, an even number of them: of a dash, of the space after it, and so on.
    /// </summary>
    public ReadOnlySpan<float> Lengths => _lengths;

    /// <inheritdoc/>
    public bool Equals(DashPattern? other) => other is not null && Lengths.SequenceEqual(other.Lengths);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as DashPattern);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        foreach (float length in _lengths)
        {
            hash.Add(length);
        }

        return hash.ToHashCode();
    }
}
