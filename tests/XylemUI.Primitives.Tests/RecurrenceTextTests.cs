namespace XylemUI.Primitives.Tests;

// The sentence of a recurrence rule (design §13.1, "予定表の繰り返し", "文"). The Japanese sentences are tested in
// PrimitiveTranslationsTests (Desktop.Tests), whose project has the translations.
public sealed class RecurrenceTextTests
{
    /// <summary>
    /// Each kind of rule has its sentence in English.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strings and the locale "en".
    ///
    /// Steps:
    /// - Read a rule from the RRULE text and write its sentence.
    ///
    /// Expected:
    /// - The sentence of the design: the number of units from two on, the weekdays joined, "Every weekday" for Monday to Friday at
    ///   interval 1 only, the date, the week, or the last day, the month for a year, and the end after a comma; one sentence for a
    ///   rule the fields cannot show; no day for a rule that leaves it to the start. A day its month never has is the rule's own.
    /// </remarks>
    /// <param name="rrule">The rule's text.</param>
    /// <param name="expected">The sentence.</param>
    [Theory]
    [InlineData("FREQ=DAILY", "Every day")]
    [InlineData("FREQ=DAILY;INTERVAL=3", "Every 3 days")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO", "Every week on Monday")]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO;COUNT=10", "Every 2 weeks on Monday, 10 times")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,WE", "Every week on Monday and Wednesday")]
    [InlineData("FREQ=WEEKLY;BYDAY=FR,MO,WE", "Every week on Monday, Wednesday and Friday")]
    [InlineData("FREQ=WEEKLY;BYDAY=SU,MO;WKST=SU;INTERVAL=2", "Every 2 weeks on Sunday and Monday")]
    [InlineData("FREQ=WEEKLY;BYDAY=SU,MO", "Every week on Monday and Sunday")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR", "Every weekday")]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,TU,WE,TH,FR", "Every 2 weeks on Monday, Tuesday, Wednesday, Thursday and Friday")]
    [InlineData("FREQ=WEEKLY;BYDAY=TU,WE,TH,FR,SA", "Every week on Tuesday, Wednesday, Thursday, Friday and Saturday")]
    [InlineData("FREQ=WEEKLY", "Every week")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=15", "Every month on day 15")]
    [InlineData("FREQ=MONTHLY;INTERVAL=2;BYMONTHDAY=-1", "Every 2 months on the last day")]
    [InlineData("FREQ=MONTHLY;BYDAY=2MO", "Every month on the second Monday")]
    [InlineData("FREQ=MONTHLY;BYDAY=-1FR", "Every month on the last Friday")]
    [InlineData("FREQ=MONTHLY", "Every month")]
    [InlineData("FREQ=YEARLY;BYMONTH=1;BYMONTHDAY=15", "Every year on January 15")]
    [InlineData("FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=29", "Every year on February 29")]
    [InlineData("FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=30", "Every year on February 30")]
    [InlineData("FREQ=YEARLY;BYMONTH=4;BYMONTHDAY=31", "Every year on April 31")]
    [InlineData("FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=-1", "Every year on the last day of February")]
    [InlineData("FREQ=YEARLY;INTERVAL=4;BYMONTH=1;BYDAY=2MO", "Every 4 years on the second Monday of January")]
    [InlineData("FREQ=YEARLY", "Every year")]
    [InlineData("FREQ=DAILY;COUNT=1", "Every day, 1 time")]
    [InlineData("FREQ=DAILY;UNTIL=20270115", "Every day, until Jan 15, 2027")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=1,15", "A repeat that cannot be changed here")]
    [InlineData("FREQ=HOURLY", "A repeat that cannot be changed here")]
    public void RecurrenceText_EachKind_IsTheDesignsSentence(string rrule, string expected) =>
        Assert.Equal(expected, Primitive.RecurrenceText(RecurrenceRule.Parse(rrule), new PrimitiveStringsEn(CldrLocales.En), CldrLocales.En));

    /// <summary>
    /// The locale's own weekend decides which five days are "every weekday".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The locale "ar-EG", whose weekend is Friday and Saturday, with the English strings.
    ///
    /// Steps:
    /// - Write the sentences of the rules of Sunday to Thursday and of Monday to Friday.
    ///
    /// Expected:
    /// - "Every weekday" for the first; the five days for the second.
    /// </remarks>
    [Fact]
    public void RecurrenceText_WeekendOfTheLocale_DecidesEveryWeekday()
    {
        var strings = new PrimitiveStringsEn(CldrLocales.En);

        Assert.Equal("Every weekday", Primitive.RecurrenceText(RecurrenceRule.Parse("FREQ=WEEKLY;BYDAY=SU,MO,TU,WE,TH"), strings, CldrLocales.Ar));
        Assert.Equal(
            "Every week on Monday, Tuesday, Wednesday, Thursday and Friday",
            Primitive.RecurrenceText(RecurrenceRule.Parse("FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR"), strings, CldrLocales.Ar)
        );
    }

    /// <summary>
    /// A rule whose fields name no one day has no sentence.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A monthly rule of a weekday without its week, and a daily rule with a weekday.
    ///
    /// Steps:
    /// - Write their sentences.
    ///
    /// Expected:
    /// - <see cref="InvalidOperationException"/>, as from <see cref="RecurrenceRule.GetDates"/>.
    /// </remarks>
    [Fact]
    public void RecurrenceText_FieldsThatNameNoDay_Throws()
    {
        var strings = new PrimitiveStringsEn(CldrLocales.En);
        var noWeek = new RecurrenceRule(RecurrenceFrequency.Monthly) { DaysOfWeek = [DayOfWeek.Monday] };
        var unused = new RecurrenceRule(RecurrenceFrequency.Daily) { DaysOfWeek = [DayOfWeek.Monday] };

        _ = Assert.Throws<InvalidOperationException>(() => Primitive.RecurrenceText(noWeek, strings, CldrLocales.En));
        _ = Assert.Throws<InvalidOperationException>(() => Primitive.RecurrenceText(unused, strings, CldrLocales.En));
    }
}
