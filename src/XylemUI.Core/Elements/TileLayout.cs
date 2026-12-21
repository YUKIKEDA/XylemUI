using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// How a virtualized list lays its items out as a grid of tiles of one size (design §3.4, "タイルの格子"): the items go into lines
/// across the axis that scrolls, a number of tiles to a line, item <c>i</c> at place <c>i % n</c> of line <c>i / n</c>, unless an item
/// takes a line of its own (<see cref="FullLine"/>). A line is a row of tiles in a grid that scrolls down and a column of them in one
/// that scrolls to the right. The tiles are not measured: the layout gives them their length across and along. The indices of the
/// list's state stay the items' (<see cref="VirtualListState.PositionOf"/> gives the start of the item's line).
/// </summary>
/// <remarks>
/// Give exactly one of <see cref="Columns"/> and <see cref="MinTileExtent"/>, and exactly one of <see cref="TileExtent"/> and
/// <see cref="AspectRatio"/>. <c>VirtualFor</c> throws <see cref="ArgumentException"/> otherwise, and when <see cref="Columns"/> comes
/// with <see cref="TileStretch.None"/>, which leaves no length across for the tiles.
/// </remarks>
public sealed record TileLayout
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TileLayout";
        }

        var text = RecordText.Begin("TileLayout");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the number of tiles in a line, from 1; with <see langword="null"/>, the number is counted from
    /// <see cref="MinTileExtent"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 1.</exception>
    public int? Columns
    {
        get;
        init =>
            field =
                value is not { } v || v >= 1
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(Columns), value, "A line holds at least one tile.");
    }

    /// <summary>
    /// Gets the least length of a tile across the axis that scrolls: a line holds as many tiles as fit,
    /// <c>floor((W + s) / (m + s))</c> for a content box <c>W</c> across and <see cref="CrossSpacing"/> <c>s</c>, at least 1 and at most
    /// <see cref="MaxColumns"/>, as WinUI's <c>UniformGridLayout</c> counts them.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite length above 0.</exception>
    public float? MinTileExtent
    {
        get;
        init => field = value is not { } v || (float.IsFinite(v) && v > 0) ? value : throw Length(nameof(MinTileExtent), value, "above 0");
    }

    /// <summary>
    /// Gets the most tiles a line holds when <see cref="MinTileExtent"/> counts them; no bound by default, as WinUI's
    /// <c>MaximumRowsOrColumns</c>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 1.</exception>
    public int MaxColumns
    {
        get;
        init => field = value >= 1 ? value : throw new ArgumentOutOfRangeException(nameof(MaxColumns), value, "A line holds at least one tile.");
    } = int.MaxValue;

    /// <summary>
    /// Gets the length of a tile along the axis that scrolls.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite length above 0.</exception>
    public float? TileExtent
    {
        get;
        init => field = value is not { } v || (float.IsFinite(v) && v > 0) ? value : throw Length(nameof(TileExtent), value, "above 0");
    }

    /// <summary>
    /// Gets a tile's length across divided by its length along the axis that scrolls, which gives the length along from the length
    /// across, as Flutter's <c>childAspectRatio</c> does.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number above 0.</exception>
    public float? AspectRatio
    {
        get;
        init => field = value is not { } v || (float.IsFinite(v) && v > 0) ? value : throw Length(nameof(AspectRatio), value, "above 0");
    }

    /// <summary>
    /// Gets the space between two lines; 0 by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a finite number.</exception>
    public float MainSpacing
    {
        get;
        init => field = float.IsFinite(value) && value >= 0 ? value : throw Length(nameof(MainSpacing), value, "at or above 0");
    }

    /// <summary>
    /// Gets the space between two tiles of a line; 0 by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a finite number.</exception>
    public float CrossSpacing
    {
        get;
        init => field = float.IsFinite(value) && value >= 0 ? value : throw Length(nameof(CrossSpacing), value, "at or above 0");
    }

    /// <summary>
    /// Gets what the tiles do with the length across a line leaves over; <see cref="TileStretch.Fill"/> by default, as Flutter's grid.
    /// </summary>
    public TileStretch Stretch { get; init; } = TileStretch.Fill;

    /// <summary>
    /// Gets where the tiles of a line go across it when they keep their length (<see cref="TileStretch.None"/>);
    /// <see cref="TileJustify.Start"/> by default. A last line with fewer tiles keeps the places of the other lines' tiles. When the
    /// tiles are longer than the content box, they start at its start.
    /// </summary>
    public TileJustify Justify { get; init; } = TileJustify.Start;

    /// <summary>
    /// Gets the function that names the items that take a line of their own, as long across as the content box and measured along
    /// the axis that scrolls as a row of a list is: a group's header. The line before such an item ends there, with fewer tiles, and
    /// the item after it starts a new line. With <see langword="null"/>, the default, every item is a tile. It is called for each item
    /// when the items change (for a list signal, for the items a splice puts in), on the frame path, so it reads what the app keeps
    /// for the item at the index.
    /// </summary>
    public Func<int, bool>? FullLine { get; init; }

    private static ArgumentOutOfRangeException Length(string name, float? value, string bound) =>
        new(name, value, $"The {name} option is a finite number {bound}.");
}

/// <summary>
/// What the tiles of a grid do with the length across a line leaves over (<see cref="TileLayout.Stretch"/>).
/// </summary>
public enum TileStretch : byte
{
    /// <summary>
    /// The tiles grow to fill the line: each takes <c>(W − s(n − 1)) / n</c>.
    /// </summary>
    Fill,

    /// <summary>
    /// The tiles keep <see cref="TileLayout.MinTileExtent"/>, and the line places them by <see cref="TileLayout.Justify"/>.
    /// </summary>
    None,
}

/// <summary>
/// Where the tiles of a line go across it when they keep their length (<see cref="TileLayout.Justify"/>), as WinUI's
/// <c>ItemsJustification</c>.
/// </summary>
public enum TileJustify : byte
{
    /// <summary>
    /// At the line's start.
    /// </summary>
    Start,

    /// <summary>
    /// At the line's middle.
    /// </summary>
    Center,

    /// <summary>
    /// At the line's end.
    /// </summary>
    End,

    /// <summary>
    /// With equal space around each tile, half of it at each end.
    /// </summary>
    SpaceAround,

    /// <summary>
    /// With equal space between the tiles and none at the ends; one tile at the start.
    /// </summary>
    SpaceBetween,

    /// <summary>
    /// With equal space between the tiles and at the ends.
    /// </summary>
    SpaceEvenly,
}
