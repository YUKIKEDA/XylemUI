namespace XylemUI.Primitives;

/// <summary>
/// The state of a cell of a calendar (design §13.1, "The date and time group", "Calendar"): of a day in the month view, of a month
/// in the year view, and of a year in the decade view. A look reads it to draw the cell; it is one byte, passed with no allocation.
/// </summary>
public readonly struct CalendarDayState
{
    private readonly Flags _flags;

    /// <summary>
    /// Initializes a new instance of the <see cref="CalendarDayState"/> struct from its bits.
    /// </summary>
    /// <param name="flags">The bits.</param>
    internal CalendarDayState(Flags flags) => _flags = flags;

    /// <summary>
    /// The bits of a <see cref="CalendarDayState"/>.
    /// </summary>
    [Flags]
    internal enum Flags : byte
    {
        /// <summary>No state.</summary>
        None = 0,

        /// <summary>The cell holds today.</summary>
        Today = 1,

        /// <summary>The day is a weekend day of the locale.</summary>
        Weekend = 2,

        /// <summary>The cell is outside the month, the year, or the decade the view shows.</summary>
        OutsideMonth = 4,

        /// <summary>The cell cannot be chosen.</summary>
        Disabled = 8,

        /// <summary>The cell is chosen.</summary>
        Selected = 16,

        /// <summary>The day starts the range chosen.</summary>
        RangeStart = 32,

        /// <summary>The day is inside the range chosen, past its start and before its end.</summary>
        RangeMiddle = 64,

        /// <summary>The day ends the range chosen.</summary>
        RangeEnd = 128,
    }

    /// <summary>
    /// Gets a value indicating whether the cell holds today: the day, the month of today in the year view, or its year in the decade
    /// view.
    /// </summary>
    public bool IsToday => (_flags & Flags.Today) != 0;

    /// <summary>
    /// Gets a value indicating whether the day is a weekend day of the locale; always <see langword="false"/> in the year and the
    /// decade view.
    /// </summary>
    public bool IsWeekend => (_flags & Flags.Weekend) != 0;

    /// <summary>
    /// Gets a value indicating whether the cell is outside what the view shows: a day of the month before or after, or a year
    /// before or after the decade. Such a cell is shown and cannot be chosen.
    /// </summary>
    public bool IsOutsideMonth => (_flags & Flags.OutsideMonth) != 0;

    /// <summary>
    /// Gets a value indicating whether the cell cannot be chosen: outside the calendar's least and greatest date, or a day that
    /// <see cref="CalendarOptions.DayDisabled"/> disables.
    /// </summary>
    public bool IsDisabled => (_flags & Flags.Disabled) != 0;

    /// <summary>
    /// Gets a value indicating whether the cell is chosen: the day chosen, a day of the range chosen, or one of the days chosen.
    /// </summary>
    public bool IsSelected => (_flags & Flags.Selected) != 0;

    /// <summary>
    /// Gets a value indicating whether the day is the first of the range chosen.
    /// </summary>
    public bool IsRangeStart => (_flags & Flags.RangeStart) != 0;

    /// <summary>
    /// Gets a value indicating whether the day is inside the range chosen, neither its first nor its last day.
    /// </summary>
    public bool IsRangeMiddle => (_flags & Flags.RangeMiddle) != 0;

    /// <summary>
    /// Gets a value indicating whether the day is the last of the range chosen.
    /// </summary>
    public bool IsRangeEnd => (_flags & Flags.RangeEnd) != 0;

    /// <summary>
    /// Gets the bits.
    /// </summary>
    internal Flags Bits => _flags;
}
