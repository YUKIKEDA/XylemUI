using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How a swatch picker lays its swatches out, which can be chosen, and their names (design §13.1, "The selection group", "Pick
/// from swatches").
/// </summary>
/// <typeparam name="T">The type of a swatch's value.</typeparam>
public sealed record SwatchPickerOptions<T>
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "SwatchPickerOptions";
        }

        var text = RecordText.Begin("SwatchPickerOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the number of the grid's columns: 0, the default, lays the swatches out in one row, where Up and Down move as Left and
    /// Right; above 0, in a grid of that many columns, where Up and Down move by a column.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int Columns
    {
        get;
        init =>
            field =
                value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(Columns), value, "The Columns of a swatch picker are 0 or more.");
    }

    /// <summary>
    /// Gets whether a swatch can be chosen; <see langword="null"/>, the default, lets every swatch be chosen. A swatch that cannot is
    /// disabled: it takes no focus, and the arrows pass it. The function runs in a computation of its own for each swatch, so the
    /// signals it reads enable and disable the swatch again.
    /// </summary>
    public Func<T, bool>? Enabled { get; init; }

    /// <summary>
    /// Gets the name of a swatch to assistive technology, read once when the picker is made; <see langword="null"/>, the default,
    /// names it by the text of its element.
    /// </summary>
    public Func<T, string>? NameOf { get; init; }
}
