using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The look of one kind of mark on a Fluent annotated scroll bar (design §13.1, "Theme.Fluent's look of the annotated scroll bar"),
/// drawn as zed draws its markers: in a column of the track, at least 5 long, or across the whole track and 2 long.
/// </summary>
/// <param name="Color">The named color of the marks.</param>
/// <param name="Column">The column of the track the marks are drawn in, from 0 at the content's side; <see langword="null"/> for the
/// whole track. The track has as many columns as the largest column of the kinds plus 1.</param>
/// <param name="Custom">A color of the app's own, drawn instead of <paramref name="Color"/>; <see langword="null"/> for the named
/// color. In high contrast the marks are CanvasText either way.</param>
public readonly record struct FluentScrollMark(ScrollMarkColor Color, int? Column = null, Color? Custom = null)
{
    /// <summary>
    /// Gets the named color of the marks.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a value of its enum.</exception>
    public ScrollMarkColor Color
    {
        get;
        init =>
            field =
                value <= ScrollMarkColor.Neutral
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(Color), value, "The color of a scroll mark is a value of ScrollMarkColor.");
    } =
        Color <= ScrollMarkColor.Neutral
            ? Color
            : throw new ArgumentOutOfRangeException(nameof(Color), Color, "The color of a scroll mark is a value of ScrollMarkColor.");

    /// <summary>
    /// Gets the column of the track the marks are drawn in; <see langword="null"/> for the whole track.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int? Column
    {
        get;
        init =>
            field = value is null or >= 0
                ? value
                : throw new ArgumentOutOfRangeException(nameof(Column), value, "The column of a scroll mark is 0 or more.");
    } = Column is null or >= 0 ? Column : throw new ArgumentOutOfRangeException(nameof(Column), Column, "The column of a scroll mark is 0 or more.");

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FluentScrollMark";
        }

        var text = RecordText.Begin("FluentScrollMark");
        return RecordText.End(text, PrintMembers(text));
    }
}
