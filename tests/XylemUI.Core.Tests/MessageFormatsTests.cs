using XylemUI.Tests.Strings;

[assembly: XylemUI.Messages("XylemUI.Tests.Strings.HoursStrings", Template = "en", Directory = "l10n-hours")]

namespace XylemUI.Tests;

// The formats of the placeholders of a generated dictionary (row LC3's third pull request, design §4.11, "数値の書式", "日付の書式"),
// as an app reads them. TestStrings (l10n) has number formats and date formats with no skeleton of j; HoursStrings (l10n-hours) has
// skeletons of j, so its objects are made for the tables and the 24-hour setting. The generator's checks and code are in
// XylemUI.Generators.Tests.
//
// The values the formats write come from LC2's formatters with CLDR 49's tables; NumberFormatterTests and DateFormatterTests check
// those formatters. The texts below were read from a run and checked against the CLDR data the formatters read: en's EUR symbol €
// ja's CAD CA$ and its narrow $, zh's CNY ¥, zh-Hant's CN¥, en's medium date joined by "{1}, {0}", and en's 12-hour jm "h:mm a" with U+202F.
[Collection(UiThreadGroup.Name)]
public sealed class MessageFormatsTests(UiThreadFixture ui)
{
    private static readonly DateOnly Day = new(2026, 3, 4);
    private static readonly DateTime Moment = new(2026, 3, 4, 13, 5, 0);

    /// <summary>
    /// A number placeholder is written with the format its metadata gives, in the tables of the object: the template's format in a
    /// locale with no metadata of its own, the locale's own where it gives one, and its language's in a region that gives none
    /// (design §4.11, "数値の書式", "実装の 3 つ目が置いた形").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The template's price is a num of the currency EUR with 1 fraction digit, its share a double of decimalPercentPattern with 1
    ///   digit, and its visitors an int of compactLong; ja gives the price simpleCurrency of CAD, zh gives it the currency CNY, and
    ///   zh-TW translates the price with no metadata. The objects of en, de (no file: the template's texts), ja, zh, and zh-TW's
    ///   entry of the supported locales (the zh-Hant tables).
    ///
    /// Steps:
    /// - Write the price of 1234.56, the share of 0.1234, and the visitors of 1,234,567 in both forms.
    ///
    /// Expected:
    /// - en: Price: €1,234.6; 12.3% done; 1.2 million visitors. de: Price: 1.234,6 €; 12,3 % done; 1,2 Millionen visitors. ja:
    ///   価格: $1,234.56 (the narrow symbol of CAD, whose standard symbol in ja is CA$); 12.3% 完了; 訪問者 123万. zh: 价格：¥1,234.56. zh-TW: 價格：CN¥1,234.56, zh's
    ///   currency in the zh-Hant tables. Each writer form writes what its string form returns.
    /// </remarks>
    [Fact]
    public void Numbers_TakeTheFormatOfTheirMetadata()
    {
        TestStrings en = ObjectOf(CldrLocales.En);
        TestStrings de = ObjectOf(CldrLocales.De);
        TestStrings ja = ObjectOf(CldrLocales.Ja);
        TestStrings zh = ObjectOf(CldrLocales.Zh);
        TestStrings zhTW = ObjectOf(Assert.Single(TestStrings.SupportedLocales, static t => t.Locale == Locale.Parse("zh-TW")));

        Assert.Equal("Price: €1,234.6", Both(en, s => s.Price(1234.56m), (s, ref w) => s.Price(ref w, 1234.56m)));
        Assert.Equal("12.3% done", Both(en, s => s.Share(0.1234), (s, ref w) => s.Share(ref w, 0.1234)));
        Assert.Equal("1.2 million visitors", Both(en, s => s.Visitors(1_234_567), (s, ref w) => s.Visitors(ref w, 1_234_567)));
        Assert.Equal("Price: 1.234,6 €", Both(de, s => s.Price(1234.56m), (s, ref w) => s.Price(ref w, 1234.56m)));
        Assert.Equal("12,3 % done", Both(de, s => s.Share(0.1234), (s, ref w) => s.Share(ref w, 0.1234)));
        Assert.Equal("1,2 Millionen visitors", Both(de, s => s.Visitors(1_234_567), (s, ref w) => s.Visitors(ref w, 1_234_567)));
        Assert.Equal("価格: $1,234.56", Both(ja, s => s.Price(1234.56m), (s, ref w) => s.Price(ref w, 1234.56m)));
        Assert.Equal("12.3% 完了", Both(ja, s => s.Share(0.1234), (s, ref w) => s.Share(ref w, 0.1234)));
        Assert.Equal("訪問者 123万", Both(ja, s => s.Visitors(1_234_567), (s, ref w) => s.Visitors(ref w, 1_234_567)));
        Assert.Equal("价格：¥1,234.56", Both(zh, s => s.Price(1234.56m), (s, ref w) => s.Price(ref w, 1234.56m)));
        Assert.Equal("價格：CN¥1,234.56", Both(zhTW, s => s.Price(1234.56m), (s, ref w) => s.Price(ref w, 1234.56m)));
    }

    /// <summary>
    /// A plural's value with a format writes <c>{count}</c> in that format, and <c>#</c> and the category in the decimal format of
    /// the tables (design §4.11, "実装の 3 つ目が置いた形").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The template's files is <c>{count, plural, one {{count} file (#)} other {{count} files (#)}}</c> of an int with the format
    ///   compact; ja's has other alone. The objects of en and ja.
    ///
    /// Steps:
    /// - Write the files of 1 and 1234 in both forms.
    ///
    /// Expected:
    /// - en: 1 file (1); 1.2K files (1,234). ja: 1 個のファイル (1); 1234 個のファイル (1,234): ja's compact patterns start at 10,000.
    /// </remarks>
    [Fact]
    public void Plural_WritesItsPlaceholderInItsFormat_AndPoundInTheDecimalFormat()
    {
        TestStrings en = ObjectOf(CldrLocales.En);
        TestStrings ja = ObjectOf(CldrLocales.Ja);

        Assert.Equal("1 file (1)", Both(en, s => s.Files(1), (s, ref w) => s.Files(ref w, 1)));
        Assert.Equal("1.2K files (1,234)", Both(en, s => s.Files(1234), (s, ref w) => s.Files(ref w, 1234)));
        Assert.Equal("1 個のファイル (1)", Both(ja, s => s.Files(1), (s, ref w) => s.Files(ref w, 1)));
        Assert.Equal("1234 個のファイル (1,234)", Both(ja, s => s.Files(1234), (s, ref w) => s.Files(ref w, 1234)));
    }

    /// <summary>
    /// A date placeholder is written with its skeleton, and a format joined with + with the date skeleton and the time skeleton
    /// joined by the locale's pattern (design §4.11, "日付の書式", "+ の連結").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The template's due is a DateOnly of yMMMd, and its since a DateTime of yMMMEd+Hm. The objects of en and ja.
    ///
    /// Steps:
    /// - Write the due of 2026-03-04 and the since of 2026-03-04 13:05, in both forms.
    ///
    /// Expected:
    /// - en: Due Mar 4, 2026; Since Wed, Mar 4, 2026, 13:05. ja: 期限 2026年3月4日; 2026年3月4日(水) 13:05 から.
    /// </remarks>
    [Fact]
    public void Dates_TakeTheirSkeleton_AndTheJoinedOnes()
    {
        TestStrings en = ObjectOf(CldrLocales.En);
        TestStrings ja = ObjectOf(CldrLocales.Ja);

        Assert.Equal("Due Mar 4, 2026", Both(en, s => s.Due(Day), (s, ref w) => s.Due(ref w, Day)));
        Assert.Equal("Since Wed, Mar 4, 2026, 13:05", Both(en, s => s.Since(Moment), (s, ref w) => s.Since(ref w, Moment)));
        Assert.Equal("期限 2026年3月4日", Both(ja, s => s.Due(Day), (s, ref w) => s.Due(ref w, Day)));
        Assert.Equal("2026年3月4日(水) 13:05 から", Both(ja, s => s.Since(Moment), (s, ref w) => s.Since(ref w, Moment)));
    }

    /// <summary>
    /// A dictionary with a skeleton of j makes its object for the tables and the 24-hour setting under the window's keys (design
    /// §4.11, "24 時間表示の届け方"): a change of the setting gives the object of the new setting, the setting back gives the first
    /// object again, and a skeleton without j writes the same in both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - HoursStrings: time is a TimeOnly of jm, meeting a DateTime of yMd+jm, zone a DateTimeOffset of jmz, clock a TimeOnly of Hm,
    ///   and day a DateOnly of yMd. A signal of the en tables and a signal of false for the setting, provided around a body that calls
    ///   <c>Use()</c> twice.
    ///
    /// Steps:
    /// - Read the messages of 13:05 on 2026-03-04 (+09:00 for zone); set the setting to true and read them; set it back to false and
    ///   read the object; set the tables to ja and read the time with the setting false and true.
    ///
    /// Expected:
    /// - The two calls gave the same signal. False: Now 1:05 PM, Meet 3/4/2026, 1:05 PM, At 1:05 PM GMT+9 (U+202F before PM). True:
    ///   Now 13:05, Meet 3/4/2026, 13:05, At 13:05 GMT+9. clock and day the same in both: 13:05 sharp, On 3/4/2026. The object of
    ///   false the second time is the first one. ja: 現在 13:05 with either setting, its region's form being 24-hour.
    /// </remarks>
    [Fact]
    public void Use_TheSettingChanges_GivesTheObjectOfEach() =>
        ui.Invoke(() =>
        {
            Signal<LocaleData> tables = Signal.Create(CldrLocales.En);
            Signal<bool> setting = Signal.Create(false);
            IReadOnlySignal<HoursStrings>? first = null;
            IReadOnlySignal<HoursStrings>? second = null;
            ScopeHandle root = Scope.Create(() =>
                _ = Localization.Use24HourFormat.Provide(setting, () =>
                    Localization.Provide(tables, () =>
                    {
                        first = HoursStrings.Use();
                        second = HoursStrings.Use();
                        return default;
                    })
                )
            );
            var zone = new DateTimeOffset(Moment, TimeSpan.FromHours(9));
            HoursStrings twelve = first!.Get();
            string[] before =
            [
                twelve.Time(TimeOnly.FromDateTime(Moment)),
                twelve.Meeting(Moment),
                twelve.Zone(zone),
                twelve.Clock(new(13, 5)),
                twelve.Day(Day),
            ];
            setting.Set(true);
            HoursStrings full = first.Get();
            string[] after = [full.Time(TimeOnly.FromDateTime(Moment)), full.Meeting(Moment), full.Zone(zone), full.Clock(new(13, 5)), full.Day(Day)];
            setting.Set(false);
            HoursStrings again = first.Get();
            tables.Set(CldrLocales.Ja);
            string japanese = first.Get().Time(new(13, 5));
            setting.Set(true);
            string japaneseFull = first.Get().Time(new(13, 5));
            Scope.Dispose(root);

            Assert.Same(first, second);
            Assert.Equal(["Now 1:05 PM", "Meet 3/4/2026, 1:05 PM", "At 1:05 PM GMT+9", "13:05 sharp", "On 3/4/2026"], before);
            Assert.Equal(["Now 13:05", "Meet 3/4/2026, 13:05", "At 13:05 GMT+9", "13:05 sharp", "On 3/4/2026"], after);
            Assert.Same(twelve, again);
            Assert.NotSame(twelve, full);
            Assert.Equal("現在 13:05", japanese);
            Assert.Equal("現在 13:05", japaneseFull);
        });

    /// <summary>
    /// A dictionary without a skeleton of j does not read the 24-hour setting, so a change of the setting does not run its signal
    /// again; one with a skeleton of j reads it, and runs again (design §4.11, "24 時間表示の届け方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - TestStrings (no j) and HoursStrings (j), each under a signal of the en tables and a signal of false for the setting, both
    ///   provided through wrappers that count the reads of their values. The value of each Use() read once.
    ///
    /// Steps:
    /// - Set the setting to true, and read the value of each Use() again.
    ///
    /// Expected:
    /// - TestStrings: its signal read the tables once and the setting never, and read neither again after the change; its object is
    ///   the first one. HoursStrings: its signal read both once, and both once more after the change.
    /// </remarks>
    [Fact]
    public void Use_TheSettingChanges_RunsOnlyADictionaryWithJAgain() =>
        ui.Invoke(() =>
        {
            Counted<LocaleData> tables = new(Signal.Create(CldrLocales.En));
            Signal<bool> source = Signal.Create(false);
            Counted<bool> setting = new(source);
            IReadOnlySignal<TestStrings>? plain = null;
            IReadOnlySignal<HoursStrings>? hours = null;
            ScopeHandle root = Scope.Create(() =>
                _ = Localization.Use24HourFormat.Provide(setting, () =>
                    Localization.Provide(tables, () =>
                    {
                        plain = TestStrings.Use();
                        hours = HoursStrings.Use();
                        return default;
                    })
                )
            );
            TestStrings? first = null;
            TestStrings? again = null;
            (int, int) plainFirst = ReadsOf(() => first = plain!.Get());
            (int, int) hoursFirst = ReadsOf(() => _ = hours!.Get());
            source.Set(true);
            (int, int) plainAgain = ReadsOf(() => again = plain!.Get());
            (int, int) hoursAgain = ReadsOf(() => _ = hours!.Get());
            Scope.Dispose(root);

            Assert.Equal((1, 0), plainFirst);
            Assert.Equal((0, 0), plainAgain);
            Assert.Same(first, again);
            Assert.Equal((1, 1), hoursFirst);
            Assert.Equal((1, 1), hoursAgain);

            // The reads of the tables and of the setting that an action made.
            (int Tables, int Setting) ReadsOf(Action action)
            {
                (int t, int h) = (tables.Reads, setting.Reads);
                action();
                return (tables.Reads - t, setting.Reads - h);
            }
        });

    /// <summary>
    /// The writer forms of formatted placeholders allocate nothing (design §4.11, "確保とスレッド", §11.3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The objects of TestStrings for en and ja, and of HoursStrings for en with the setting false and true; a writer's buffer, made
    ///   before the measured runs.
    ///
    /// Steps:
    /// - 1,000 times, in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: write the price, the share, the visitors, the files,
    ///   the due, and the since of the run's index with each TestStrings, and every message of each HoursStrings, into a new writer over
    ///   the same buffer.
    ///
    /// Expected:
    /// - No byte is allocated, and every run wrote.
    /// </remarks>
    [Fact]
    public void WriterForm_OfFormats_AllocatesNothing()
    {
        TestStrings en = ObjectOf(CldrLocales.En);
        TestStrings ja = ObjectOf(CldrLocales.Ja);
        HoursStrings twelve = HoursOf(CldrLocales.En, false);
        HoursStrings full = HoursOf(CldrLocales.En, true);
        char[] buffer = new char[2048];
        var ranges = new TextRangeWriter();
        int done = 0;

        int runs = PerformanceAssert.DoesNotAllocate(1_000, i =>
        {
            int n = i & 0x3FFF;
            var writer = new NodeTextWriter(buffer, ranges);
            foreach (TestStrings strings in (ReadOnlySpan<TestStrings>)[en, ja])
            {
                strings.Price(ref writer, n + 0.25m);
                strings.Share(ref writer, n * 0.001);
                strings.Visitors(ref writer, n * 1_000L);
                strings.Files(ref writer, n);
                strings.Due(ref writer, Day.AddDays(n));
                strings.Since(ref writer, Moment.AddMinutes(n));
            }

            foreach (HoursStrings strings in (ReadOnlySpan<HoursStrings>)[twelve, full])
            {
                strings.Time(ref writer, TimeOnly.FromDateTime(Moment.AddMinutes(n)));
                strings.Meeting(ref writer, Moment.AddMinutes(n));
                strings.Zone(ref writer, new DateTimeOffset(Moment.AddMinutes(n), TimeSpan.FromHours(9)));
                strings.Clock(ref writer, TimeOnly.FromDateTime(Moment.AddMinutes(n)));
                strings.Day(ref writer, Day.AddDays(n));
            }

            if (writer.Length > 0)
            {
                done++;
            }
        });

        Assert.Equal(runs, done);
    }

    // The object TestStrings.Use() gives under the tables, read in a scope of its own: the dictionary has no skeleton of j, so it
    // reads no 24-hour setting, and none is provided.
    private TestStrings ObjectOf(LocaleData tables)
    {
        TestStrings? strings = null;
        ui.Invoke(() =>
        {
            ScopeHandle root = Scope.Create(() => _ = Localization.Provide(Signal.Create(tables), () =>
                {
                    strings = TestStrings.Use().Get();
                    return default;
                }));
            Scope.Dispose(root);
        });
        return strings!;
    }

    // The object HoursStrings.Use() gives under the tables and the setting.
    private HoursStrings HoursOf(LocaleData tables, bool use24HourFormat)
    {
        HoursStrings? strings = null;
        ui.Invoke(() =>
        {
            ScopeHandle root = Scope.Create(() =>
                _ = Localization.Use24HourFormat.Provide(Signal.Create(use24HourFormat), () =>
                    Localization.Provide(Signal.Create(tables), () =>
                    {
                        strings = HoursStrings.Use().Get();
                        return default;
                    })
                )
            );
            Scope.Dispose(root);
        });
        return strings!;
    }

    // The string form's text, after checking that the writer form writes the same.
    private static string Both(TestStrings strings, Func<TestStrings, string> make, WriteMessage write)
    {
        var writer = new NodeTextWriter(new char[8], new TextRangeWriter());
        write(strings, ref writer);
        string written = new(writer.Buffer, 0, writer.Length);
        string made = make(strings);
        Assert.Equal(made, written);
        return made;
    }

    private delegate void WriteMessage(TestStrings strings, ref NodeTextWriter writer);

    // A signal that counts the reads of its value, and reads the signal it wraps, so that a computed value that reads it depends on
    // that signal.
    private sealed class Counted<T>(IReadOnlySignal<T> signal) : IReadOnlySignal<T>
    {
        public int Reads { get; private set; }

        public T Get()
        {
            Reads++;
            return signal.Get();
        }
    }
}
