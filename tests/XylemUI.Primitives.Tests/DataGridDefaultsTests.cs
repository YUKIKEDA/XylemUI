namespace XylemUI.Primitives.Tests;

// The text a data grid writes for a column of a type it knows, the turn of a check box's value, and the arithmetic of a number box of
// a decimal (row DG1a, design §13.1, "列の型ごとの既定の編集の部品", and "NumberBox", "decimal の値"), apart from the nodes.
public sealed class DataGridDefaultsTests
{
    private static readonly LocaleData En = CldrLocales.All.First(data => data.Locale.ToLanguageTag() == "en");

    private static readonly LocaleData De = CldrLocales.All.First(data => data.Locale.ToLanguageTag() == "de");

    /// <summary>
    /// The numbers show with the locale's grouping, a double and a decimal with at most 3 fraction digits and no zeros at the end;
    /// null shows as no text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The "en" and the "de" locales.
    ///
    /// Steps:
    /// - Write 1234567 as an int, 1.23456 and 2.5 as doubles, 12345.6789 as a decimal, and null as an int? and a double?, in "en"; and
    ///   1234.5 as a double in "de".
    ///
    /// Expected:
    /// - "1,234,567", "1.235", "2.5", "12,345.679", "", ""; "1.234,5".
    /// </remarks>
    [Fact]
    public void Numbers_HaveTheGroupingAndAtMost3FractionDigits()
    {
        var formats = default(CellFormats);
        string[] en =
        [
            DataGridDefaults.Text(1234567, ref formats, En, false),
            DataGridDefaults.Text(1.23456, ref formats, En, false),
            DataGridDefaults.Text(2.5, ref formats, En, false),
            DataGridDefaults.Text(12345.6789m, ref formats, En, false),
            DataGridDefaults.Text((int?)null, ref formats, En, false),
            DataGridDefaults.Text((double?)null, ref formats, En, false),
        ];
        string de = DataGridDefaults.Text(1234.5, ref formats, De, false);

        Assert.Equal(["1,234,567", "1.235", "2.5", "12,345.679", string.Empty, string.Empty], en);
        Assert.Equal("1.234,5", de);
    }

    /// <summary>
    /// A day shows as a date picker writes it, and a day and a time as a date and time field writes it, in the form of the hours.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The "en" locale.
    ///
    /// Steps:
    /// - Write 2026-12-26 as a DateOnly, and 2026-12-26 14:30 as a DateTime with 12 hours and with 24.
    ///
    /// Expected:
    /// - The texts of DateFormatter.FromSkeleton(en, "yMd") and of FromSkeletons(en, "yMd", "jm") for each form.
    /// </remarks>
    [Fact]
    public void Dates_AreWrittenAsTheirPickersWriteThem()
    {
        var formats = default(CellFormats);
        var day = new DateOnly(2026, 12, 26);
        var time = new DateTime(2026, 12, 26, 14, 30, 0);

        string dayText = DataGridDefaults.Text(day, ref formats, En, false);
        string twelve = DataGridDefaults.Text(time, ref formats, En, false);
        string twentyFour = DataGridDefaults.Text((DateTime?)time, ref formats, En, true);

        Assert.Equal(DateFormatter.FromSkeleton(En, "yMd", use24HourFormat: false).Of(day).ToString(), dayText);
        Assert.Equal(DateFormatter.FromSkeletons(En, "yMd", "jm", use24HourFormat: false).Format(time), twelve);
        Assert.Equal(DateFormatter.FromSkeletons(En, "yMd", "jm", use24HourFormat: true).Format(time), twentyFour);
    }

    /// <summary>
    /// A bool turns to the other value; a bool? goes from off to on, from on to neither, and from neither to off.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Turn false and true as bools; turn false, true, and null as bool?.
    ///
    /// Expected:
    /// - True, false; true, null, false.
    /// </remarks>
    [Fact]
    public void Turned_FollowsTheCheckBoxsStates()
    {
        bool[] two = [DataGridDefaults.Turned(false), DataGridDefaults.Turned(true)];
        bool?[] three = [DataGridDefaults.Turned((bool?)false), DataGridDefaults.Turned((bool?)true), DataGridDefaults.Turned((bool?)null)];

        Assert.Equal([true, false], two);
        Assert.Equal([true, null, false], three);
    }

    /// <summary>
    /// A decimal box takes a double of its options as the decimal of the double's shortest text, and a double beyond a decimal's range
    /// as its end; it rounds half away from zero and does not round above 15 digits.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Take 0.1, 1e30, and -1e30; round 2.25 to 1 digit and 1.00000000000000000001 to 20.
    ///
    /// Expected:
    /// - 0.1, the largest decimal, the smallest; 2.3 and the number as it is.
    /// </remarks>
    [Fact]
    public void DecimalNumber_TakesTheShortestTextOfADouble()
    {
        decimal[] taken = [DecimalNumber.FromDouble(0.1), DecimalNumber.FromDouble(1e30), DecimalNumber.FromDouble(-1e30)];
        decimal fine = 1.00000000000000000001m;

        Assert.Equal([0.1m, decimal.MaxValue, decimal.MinValue], taken);
        Assert.Equal(2.3m, DecimalNumber.Round(2.25m, 1));
        Assert.Equal(fine, DecimalNumber.Round(fine, 20));
    }
}
