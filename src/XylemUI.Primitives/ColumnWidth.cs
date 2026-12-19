using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The width of a table's column (design §13.1, "Table"; round 9 and round 3's question 8): a number of logical pixels, a share of
/// the room the other columns leave, or the widest content of the cells made. The column's <see cref="TableColumn{T, TColumnKey}.MinWidth"/>
/// and <see cref="TableColumn{T, TColumnKey}.MaxWidth"/> bound each kind.
/// </summary>
public readonly record struct ColumnWidth
{
    private ColumnWidth(ColumnWidthKind kind, float value) => (Kind, Value) = (kind, value);

    /// <summary>
    /// Gets the width that fits the widest content of the column's cells the table has made, its header's included (design §13.1,
    /// "列の仮想化"): it only grows while the table makes more rows, and before any cell is measured it is 120 logical pixels, as
    /// WinUI's table view's is (<c>TableViewColumn.h</c> line 20).
    /// </summary>
    public static ColumnWidth Fit { get; } = new(ColumnWidthKind.Fit, 0);

    /// <summary>
    /// Gets the number the width was made with: the logical pixels of a fixed width, the weight of a share, and 0 for
    /// <see cref="Fit"/>.
    /// </summary>
    public float Value { get; }

    /// <summary>
    /// Gets a value indicating whether the width is a number of logical pixels (<see cref="Fixed"/>).
    /// </summary>
    public bool IsFixed => Kind == ColumnWidthKind.Fixed;

    /// <summary>
    /// Gets a value indicating whether the width is a share of the room left (<see cref="Ratio"/>).
    /// </summary>
    public bool IsRatio => Kind == ColumnWidthKind.Ratio;

    /// <summary>
    /// Gets a value indicating whether the width fits the cells' content (<see cref="Fit"/>).
    /// </summary>
    public bool IsFit => Kind == ColumnWidthKind.Fit;

    /// <summary>
    /// Gets the kind; the default value of the type is a fixed width of 0.
    /// </summary>
    internal ColumnWidthKind Kind { get; }

    /// <summary>
    /// Makes a width of a number of logical pixels.
    /// </summary>
    /// <param name="pixels">The width, in logical pixels.</param>
    /// <returns>The width.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width is negative or not a finite number.</exception>
    public static ColumnWidth Fixed(float pixels) =>
        float.IsFinite(pixels) && pixels >= 0
            ? new(ColumnWidthKind.Fixed, pixels)
            : throw new ArgumentOutOfRangeException(nameof(pixels), pixels, "A column's width is a finite number of at least 0.");

    /// <summary>
    /// Makes a share of the room the table's viewport has across after the columns that are not shares (design §13.1, round 1's
    /// question 16): the shares divide it by their weights, a share held at its column's minimum or maximum is taken out, and the others
    /// divide what is left again, as WinUI's table view does. When no room is left, each share is its column's minimum, and the table
    /// scrolls across.
    /// </summary>
    /// <param name="weight">The weight, a finite number above 0.</param>
    /// <returns>The width.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The weight is 0, negative, or not a finite number.</exception>
    public static ColumnWidth Ratio(float weight) =>
        float.IsFinite(weight) && weight > 0
            ? new(ColumnWidthKind.Ratio, weight)
            : throw new ArgumentOutOfRangeException(nameof(weight), weight, "The weight of a column's share is a finite number above 0.");

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ColumnWidth";
        }

        var text = RecordText.Begin("ColumnWidth");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The kind of a <see cref="ColumnWidth"/>.
/// </summary>
internal enum ColumnWidthKind : byte
{
    /// <summary>A number of logical pixels.</summary>
    Fixed,

    /// <summary>A share of the room left.</summary>
    Ratio,

    /// <summary>The widest content of the cells made.</summary>
    Fit,
}
