namespace XylemUI;

/// <summary>
/// The CLDR tables of one locale (design §4.11, "Formats"): its plural rules, its week, its number formats, and its date names and
/// formats. An app takes them from
/// <see cref="CldrLocales"/>, and only the tables it references stay in a NativeAOT binary.
/// </summary>
/// <remarks>
/// Apps cannot derive from the class. An instance does not change, so any thread may read it; the values made when first read are
/// made once (design §4.11, "Allocation and threads").
/// </remarks>
public abstract class LocaleData
{
    private PluralRules? _plurals;
    private NumberSymbols? _numbers;
    private NumberFormatter? _decimalFormat;
    private NumberFormatter? _percentFormat;
    private DateNames? _names;

    /// <summary>
    /// Initializes a new instance of the <see cref="LocaleData"/> class.
    /// </summary>
    /// <param name="locale">The locale the tables are for.</param>
    /// <param name="firstDayOfWeek">The first day of the week.</param>
    /// <param name="minimalDaysInFirstWeek">The days of the new year that the first week of a year holds at least (1 to 7).</param>
    /// <param name="weekendStart">The first day of the weekend.</param>
    /// <param name="weekendEnd">The last day of the weekend.</param>
    internal LocaleData(Locale locale, DayOfWeek firstDayOfWeek, int minimalDaysInFirstWeek, DayOfWeek weekendStart, DayOfWeek weekendEnd)
    {
        Locale = locale;
        IsRightToLeft = Localization.DirectionOf(locale) == Direction.Rtl;
        FirstDayOfWeek = firstDayOfWeek;
        MinimalDaysInFirstWeek = minimalDaysInFirstWeek;
        WeekendStart = weekendStart;
        WeekendEnd = weekendEnd;
    }

    /// <summary>
    /// Gets the tables of CLDR's root locale (design §4.11, "When there is no table"). Its locale is the undetermined one, and its
    /// week is the one CLDR gives the world (region 001).
    /// </summary>
    public static LocaleData Root => CldrRoot.Instance;

    /// <summary>
    /// Gets the locale the tables are for.
    /// </summary>
    public Locale Locale { get; }

    /// <summary>
    /// Gets a value indicating whether the locale's language is written right to left (<see cref="Localization.DirectionOf"/>).
    /// </summary>
    internal bool IsRightToLeft { get; }

    /// <summary>
    /// Gets the plural rules, made when first read.
    /// </summary>
    public PluralRules Plurals => Once(ref _plurals, static data => data.CreatePlurals());

    /// <summary>
    /// Gets the locale's decimal format with no options (<see cref="NumberFormatter.Decimal"/>), made when first read.
    /// </summary>
    public NumberFormatter DecimalFormat => Once(ref _decimalFormat, static data => NumberFormatter.Decimal(data));

    /// <summary>
    /// Gets the locale's percent format with no options (<see cref="NumberFormatter.Percent"/>), made when first read.
    /// </summary>
    public NumberFormatter PercentFormat => Once(ref _percentFormat, static data => NumberFormatter.Percent(data));

    /// <summary>
    /// Gets the names of the months, the weekdays, the quarters, the eras, and the day periods, read from the tables when first read
    /// (design §4.11, "Names and the week").
    /// </summary>
    public DateNames Names => Once(ref _names, static data => DateNames.Read(data.DateNameTable));

    /// <summary>
    /// Gets the first day of the week, CLDR's value for the locale's region, or for its likely region when the tag has none
    /// (<c>ja</c> takes Japan's).
    /// </summary>
    public DayOfWeek FirstDayOfWeek { get; }

    /// <summary>
    /// Gets the days of the new year that the first week of a year holds at least, from 1 to 7 (CLDR's <c>minDays</c> of the same
    /// region).
    /// </summary>
    public int MinimalDaysInFirstWeek { get; }

    /// <summary>
    /// Gets the first day of the weekend (CLDR's <c>weekendStart</c> of the same region).
    /// </summary>
    public DayOfWeek WeekendStart { get; }

    /// <summary>
    /// Gets the last day of the weekend (CLDR's <c>weekendEnd</c> of the same region); the same day as <see cref="WeekendStart"/>
    /// when the weekend is one day.
    /// </summary>
    public DayOfWeek WeekendEnd { get; }

    /// <summary>
    /// Returns the week of the year a date is in, as UTS #35 part 4 ("Week Data") counts it: the weeks start on
    /// <see cref="FirstDayOfWeek"/>, and the first week of a year is the first that holds at least
    /// <see cref="MinimalDaysInFirstWeek"/> days of it. Days before it are in the last week of the year before, and days of a week
    /// that is the first of the next year are in that year. A year has 52 or 53 weeks.
    /// </summary>
    /// <param name="date">The date.</param>
    /// <param name="year">The year the week belongs to: the date's year, the year before, or the year after. It is 0 for a date in
    /// the last week of the year before 1, and 10000 for one in the first week of the year after 9999.</param>
    /// <returns>The week's number, from 1 to 53.</returns>
    public int WeekOfYear(DateOnly date, out int year)
    {
        int day = date.DayNumber;
        year = date.Year;
        int start = FirstWeekStart(year);
        if (day < start)
        {
            year--;
            start = FirstWeekStart(year);
        }
        else
        {
            int next = FirstWeekStart(year + 1);
            if (day >= next)
            {
                year++;
                start = next;
            }
        }

        return ((day - start) / 7) + 1;
    }

    /// <summary>
    /// Returns these tables under another tag, for a locale that CLDR does not have (<c>en-RU</c>; design §4.11, "Locales that CLDR
    /// does not have"): their <see cref="Locale"/> is <paramref name="locale"/>, and every value, the week included, is that of
    /// these tables, not read again for the tag's region.
    /// </summary>
    /// <param name="locale">The tag the tables are given.</param>
    /// <returns>The tables under the tag.</returns>
    public LocaleData WithLocale(Locale locale) => new TaggedLocaleData(locale, this);

    /// <summary>
    /// Gets the number symbols and patterns, read from <see cref="NumberTable"/> when first read.
    /// </summary>
    internal NumberSymbols Numbers => Once(ref _numbers, static data => NumberSymbols.Read(data.NumberTable));

    /// <summary>
    /// Gets the table of the number symbols and the standard patterns, which <see cref="NumberSymbols.Read"/> reads. Locales with the
    /// same data share one table.
    /// </summary>
    internal abstract ReadOnlySpan<byte> NumberTable { get; }

    /// <summary>
    /// Gets the table of the compact decimal patterns, which <see cref="CompactPattern.Read"/> reads. A binary that makes no compact
    /// format keeps no such table.
    /// </summary>
    internal abstract ReadOnlySpan<byte> CompactTable { get; }

    /// <summary>
    /// Gets the table of the currency symbols that differ from the currency's code, which <see cref="NumberFormatter.Currency"/>
    /// reads. A binary that makes no currency format keeps no such table.
    /// </summary>
    internal abstract ReadOnlySpan<byte> CurrencyTable { get; }

    /// <summary>
    /// Gets the table of the date names, which <see cref="DateNames.Read"/> reads. A binary that reads no name and makes no date format
    /// keeps no such table.
    /// </summary>
    internal abstract ReadOnlySpan<byte> DateNameTable { get; }

    /// <summary>
    /// Gets the table of the date patterns of the 41 skeletons, the patterns that join a date and a time, and the time zone's offset
    /// formats, which <see cref="DateFormatter"/> reads. A binary that makes no date format keeps no such table.
    /// </summary>
    internal abstract ReadOnlySpan<byte> DatePatternTable { get; }

    /// <summary>
    /// Gets the table of how the skeletons write a range of two dates (CLDR's <c>intervalFormats</c>, design §4.11, "Interval
    /// formats"), which <see cref="DateRangeFormat.Read"/> reads. A binary that formats no range keeps no such table.
    /// </summary>
    internal abstract ReadOnlySpan<byte> DateIntervalTable { get; }

    /// <summary>
    /// Makes the plural rules of the tables, which <see cref="Plurals"/> keeps.
    /// </summary>
    /// <returns>The rules.</returns>
    internal abstract PluralRules CreatePlurals();

    // The day number (DateOnly.DayNumber) of the first day of the first week of a year. Years 0 and 10000 are outside DateOnly, so
    // the day number of a year's first day is computed in the proleptic Gregorian calendar, with floor division.
    private int FirstWeekStart(int year)
    {
        int before = year - 1;
        int january1 = (365 * before) + FloorDivide(before, 4) - FloorDivide(before, 100) + FloorDivide(before, 400);

        // Day number 0, the 1st of January of the year 1, is a Monday; DayOfWeek counts from Sunday.
        int dayOfWeek = Modulo(january1 + 1, 7);
        int offset = Modulo(dayOfWeek - (int)FirstDayOfWeek, 7);
        int weekStart = january1 - offset;
        return 7 - offset >= MinimalDaysInFirstWeek ? weekStart : weekStart + 7;
    }

    // A value made when first read and kept (design §4.11, "Allocation and threads"): two threads that read it first at once may
    // both make one; the first stored is the one both return.
    private T Once<T>(ref T? field, Func<LocaleData, T> make)
        where T : class
    {
        T? value = Volatile.Read(ref field);
        if (value is null)
        {
            value = make(this);
            value = Interlocked.CompareExchange(ref field, value, null) ?? value;
        }

        return value;
    }

    private static int FloorDivide(int value, int divisor) => (value >= 0 ? value : value - divisor + 1) / divisor;

    private static int Modulo(int value, int divisor) => ((value % divisor) + divisor) % divisor;

    // The tables of another LocaleData under another tag: its week is copied, and its plural rules are the same instance.
    private sealed class TaggedLocaleData : LocaleData
    {
        private readonly LocaleData _tables;

        public TaggedLocaleData(Locale locale, LocaleData tables)
            : base(locale, tables.FirstDayOfWeek, tables.MinimalDaysInFirstWeek, tables.WeekendStart, tables.WeekendEnd)
        {
            _tables = tables;
        }

        internal override ReadOnlySpan<byte> NumberTable => _tables.NumberTable;

        internal override ReadOnlySpan<byte> CompactTable => _tables.CompactTable;

        internal override ReadOnlySpan<byte> CurrencyTable => _tables.CurrencyTable;

        internal override ReadOnlySpan<byte> DateNameTable => _tables.DateNameTable;

        internal override ReadOnlySpan<byte> DatePatternTable => _tables.DatePatternTable;

        internal override ReadOnlySpan<byte> DateIntervalTable => _tables.DateIntervalTable;

        internal override PluralRules CreatePlurals() => _tables.Plurals;
    }
}
