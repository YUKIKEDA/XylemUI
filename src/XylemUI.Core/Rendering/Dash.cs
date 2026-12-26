using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// A dash pattern (design §5.0, "The API of lines, ellipses, arcs, and the paint of text"): <paramref name="On"/> is drawn, then
/// <paramref name="Off"/> is left, again and again from the start of the line. The lengths are logical pixels, as SVG's
/// <c>stroke-dasharray</c>, not multiples of the width. Each dash takes the stroke's caps, so a dash of length 0 with
/// <see cref="LineCap.Round"/> is a dot.
/// </summary>
/// <param name="On">The length drawn.</param>
/// <param name="Off">The length left between two dashes.</param>
/// <param name="Offset">How far into the pattern the line starts, as SVG's <c>stroke-dashoffset</c>.</param>
public readonly record struct Dash(float On, float Off, float Offset = 0)
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Dash"/> struct with a pattern of more lengths than two.
    /// </summary>
    /// <param name="pattern">The pattern; <see cref="On"/> and <see cref="Off"/> are its first two lengths.</param>
    /// <param name="offset">How far into the pattern the line starts.</param>
    public Dash(DashPattern pattern, float offset = 0)
        : this(FirstLength(pattern), pattern.Lengths[1], offset)
    {
        // A pattern of two lengths is the same as those two, and equal to them.
        Pattern = pattern.Lengths.Length > 2 ? pattern : null;
    }

    /// <summary>
    /// Gets the pattern of more lengths than two, which is drawn in place of <see cref="On"/> and <see cref="Off"/>, or
    /// <see langword="null"/> when those two are the pattern.
    /// </summary>
    public DashPattern? Pattern { get; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "Dash";
        }

        var text = RecordText.Begin("Dash");
        return RecordText.End(text, PrintMembers(text));
    }

    private static float FirstLength(DashPattern pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return pattern.Lengths[0];
    }
}
