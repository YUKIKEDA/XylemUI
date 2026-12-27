using XylemUI.Tests.Strings;

[assembly: XylemUI.Messages("XylemUI.Tests.Strings.TestStrings", Template = "en", Directory = "l10n")]

namespace XylemUI.Tests;

// The dictionary the generator writes from l10n/*.arb (row LC3, design §4.11, "メッセージの辞書"), as an app reads it: Use() under
// the tables a part of the screen is given, the texts of each locale and of its fallbacks, the placeholders and the select, and the
// writer form. The generator's diagnostics and its code are checked in XylemUI.Generators.Tests.
//
// The files: en (the template) with a title, a greeting of a string, a count of an int, a total of a num and a double, a reply with a
// select of a gender and a string, a quoted text, a version, and a page of an element and an int; en-GB with the title alone; ja
// with all but the version, which it lists in @@x-xylem-untranslated; zh with all; zh-TW with the title and the version.
[Collection(UiThreadGroup.Name)]
public sealed class MessagesTests(UiThreadFixture ui)
{
    private static readonly string[] EnglishReplies = ["He replied to Ann.", "She replied to Ann.", "They replied to Ann."];
    private static readonly string[] JapaneseReplies =
    [
        "Ann さんに彼が返信しました",
        "Ann さんに彼女が返信しました",
        "Ann さんにその人が返信しました",
    ];

    private static readonly string[] Version = ["version"];

    /// <summary>
    /// <c>Use()</c> returns the object of the provided tables: one object for one table, the same signal for the same signal of
    /// tables, and an object of the new locale when the tables change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A signal of the ja tables, provided with <see cref="Localization.Provide"/> around a body that calls <c>Use()</c> twice and
    ///   keeps both signals.
    ///
    /// Steps:
    /// - Read the title; set the signal to the en tables and read it; set it back to the ja tables and read the object.
    ///
    /// Expected:
    /// - The two calls gave the same signal. The titles are 設定 and Settings. The object of the ja tables the second time is the
    ///   one of the first time.
    /// </remarks>
    [Fact]
    public void Use_TablesChange_GivesTheObjectOfEachTable() =>
        ui.Invoke(() =>
        {
            Signal<LocaleData> tables = Signal.Create(CldrLocales.Ja);
            IReadOnlySignal<TestStrings>? first = null;
            IReadOnlySignal<TestStrings>? second = null;
            ScopeHandle root = Scope.Create(() => _ = Localization.Provide(tables, () =>
                {
                    first = TestStrings.Use();
                    second = TestStrings.Use();
                    return default;
                }));
            TestStrings ja = first!.Get();
            string japanese = ja.Title;
            tables.Set(CldrLocales.En);
            string english = first.Get().Title;
            tables.Set(CldrLocales.Ja);

            Assert.Same(first, second);
            Assert.Equal("設定", japanese);
            Assert.Equal("Settings", english);
            Assert.Same(ja, first.Get());
            Scope.Dispose(root);
        });

    /// <summary>
    /// A locale's object takes the messages of its region, then of its script, then of its language, then of the template, with its
    /// likely script filled in first (design §4.11, "束を探す順"); a locale the dictionary does not have falls back to the template.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The dictionary's files: zh-TW has the title and the version; zh has every message; en-GB has the title.
    ///
    /// Steps:
    /// - Read the title, the version, and the greeting of the objects of the tables of zh-TW (the entry of the supported locales),
    ///   zh-Hant-HK, zh, zh-Hant-TW (the zh-Hant tables under that tag), en-GB, en-AU, and de.
    ///
    /// Expected:
    /// - zh-TW and zh-Hant-TW: 設定, 版本號, and zh's greeting (zh-TW falls back to its language). zh-Hant-HK and zh: zh's title 设置
    ///   and version 版本 (no zh-Hant or zh-Hant-HK file). en-GB: Settings (UK) and the template's version. en-AU and de: the
    ///   template's texts.
    /// </remarks>
    [Fact]
    public void Object_OfEachLocale_TakesItsRegionScriptLanguageThenTemplate()
    {
        LocaleData zhTW = TestStrings.SupportedLocales[^1];
        Assert.Equal(("設定", "版本號", "你好，Ann！"), Read(zhTW));
        Assert.Equal(("设置", "版本", "你好，Ann！"), Read(CldrLocales.ZhHantHK));
        Assert.Equal(("设置", "版本", "你好，Ann！"), Read(CldrLocales.Zh));
        Assert.Equal(("設定", "版本號", "你好，Ann！"), Read(CldrLocales.ZhHant.WithLocale(Locale.Parse("zh-Hant-TW"))));
        Assert.Equal(("Settings (UK)", "Version", "Hello, Ann!"), Read(CldrLocales.EnGB));
        Assert.Equal(("Settings", "Version", "Hello, Ann!"), Read(CldrLocales.EnAU));
        Assert.Equal(("Settings", "Version", "Hello, Ann!"), Read(CldrLocales.De));
        Assert.Equal(("設定", "Version", "こんにちは、Ann さん"), Read(CldrLocales.Ja));

        (string, string, string) Read(LocaleData tables)
        {
            TestStrings strings = ObjectOf(tables);
            return (strings.Title, strings.Version, strings.Greeting("Ann"));
        }
    }

    /// <summary>
    /// The class of a region derives from the class of its language; every locale's class is public and not sealed, with a
    /// protected constructor, protected internal for the template's, so that an app's override derives from it; the template's
    /// class overrides nothing (design §4.11, "子クラスの継ぎ方", "雛形のロケールの子クラス", "公開").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The generated classes.
    ///
    /// Steps:
    /// - Read their base classes, whether they are public or sealed, and their constructors' access; read the members the
    ///   template's class declares.
    ///
    /// Expected:
    /// - TestStringsZhTW derives from TestStringsZh, TestStringsEnGB from TestStringsEn, and TestStringsJa, TestStringsZh, and
    ///   TestStringsEn from TestStrings. All five are public and not sealed; the constructor of TestStringsEn is protected internal,
    ///   the others' protected. TestStringsEn declares no member of its own but its constructor. TestStrings is abstract.
    /// </remarks>
    [Fact]
    public void Classes_RegionsDeriveFromTheirLanguage()
    {
        Assert.Equal(typeof(TestStringsZh), typeof(TestStringsZhTW).BaseType);
        Assert.Equal(typeof(TestStringsEn), typeof(TestStringsEnGB).BaseType);
        Assert.Equal(typeof(TestStrings), typeof(TestStringsJa).BaseType);
        Assert.Equal(typeof(TestStrings), typeof(TestStringsZh).BaseType);
        Assert.Equal(typeof(TestStrings), typeof(TestStringsEn).BaseType);
        Type[] locales = [typeof(TestStringsZhTW), typeof(TestStringsEnGB), typeof(TestStringsJa), typeof(TestStringsZh), typeof(TestStringsEn)];
        Assert.All(locales, static t => Assert.True(t.IsPublic && !t.IsSealed));
        foreach (Type locale in locales)
        {
            Assert.Empty(locale.GetConstructors());
            System.Reflection.ConstructorInfo constructor = Assert.Single(
                locale.GetConstructors(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            );
            bool template = locale == typeof(TestStringsEn);
            Assert.Equal((template, !template), (constructor.IsFamilyOrAssembly, constructor.IsFamily));
        }

        Assert.True(typeof(TestStrings).IsAbstract);
        const System.Reflection.BindingFlags Own =
            System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.Static
            | System.Reflection.BindingFlags.DeclaredOnly;
        Assert.All(typeof(TestStringsEn).GetMembers(Own), member => Assert.Equal(System.Reflection.MemberTypes.Constructor, member.MemberType));
    }

    /// <summary>
    /// The supported locales are the tables of the files' locales, the template's first and the others in ordinal order of their tags;
    /// a locale whose entry of <c>CldrLocales</c> has another tag keeps its own on the entry's tables, and a window that supports
    /// them resolves the OS's zh-HK to it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The files of en, en-GB, ja, zh, and zh-TW; CLDR has no zh-TW entry, and puts it on zh-Hant.
    ///
    /// Steps:
    /// - Read <c>SupportedLocales</c>; resolve zh-HK against their locales.
    ///
    /// Expected:
    /// - CldrLocales.En, EnGB, Ja, and Zh themselves, then tables whose locale is zh-TW; the same read-only collection each time. zh-HK
    ///   resolves to zh-TW, whose likely script is Hant.
    /// </remarks>
    [Fact]
    public void SupportedLocales_AreTheFilesLocales_TheTemplateFirst()
    {
        IReadOnlyList<LocaleData> supported = TestStrings.SupportedLocales;

        Assert.Same(supported, TestStrings.SupportedLocales);

        // A read-only collection, which a caller cannot cast back to an array and write.
        _ = Assert.IsType<System.Collections.ObjectModel.ReadOnlyCollection<LocaleData>>(supported);
        Assert.Equal(5, supported.Count);
        Assert.Same(CldrLocales.En, supported[0]);
        Assert.Same(CldrLocales.EnGB, supported[1]);
        Assert.Same(CldrLocales.Ja, supported[2]);
        Assert.Same(CldrLocales.Zh, supported[3]);
        Assert.Equal(Locale.Parse("zh-TW"), supported[4].Locale);
        Locale resolved = Localization.Resolve([Locale.Parse("zh-HK")], [.. supported.Select(static t => t.Locale)]);
        Assert.Equal(Locale.Parse("zh-TW"), resolved);
    }

    /// <summary>
    /// The string form and the writer form of a message write the same text: a string placeholder as it is, a whole number, a num,
    /// and a double in the decimal format of the object's tables, and the select's message of the value, or other's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The objects of the en, de, and ja tables; a writer over a buffer.
    ///
    /// Steps:
    /// - Write the count 1234, the total of 1234.5 and 0.25, and the reply to Ann of the genders male, female, and none, in both forms:
    ///   the reply's parameters are the placeholder its metadata declares (name), then the one only its text uses (gender).
    ///
    /// Expected:
    /// - en: 1,234 items; Total: 1,234.5 and 0.25; He, She, and They replied to Ann. de (the template's texts): 1.234 items; Total:
    ///   1.234,5 and 0,25. ja: 1,234 個の項目; Ann さんに彼が返信しました (and 彼女, その人). Each writer form writes what its string
    ///   form returns.
    /// </remarks>
    [Fact]
    public void Placeholders_StringAndWriterForms_WriteTheSameText()
    {
        TestStrings en = ObjectOf(CldrLocales.En);
        TestStrings de = ObjectOf(CldrLocales.De);
        TestStrings ja = ObjectOf(CldrLocales.Ja);

        Assert.Equal("1,234 items", Both(en, s => s.ItemCount(1234), (s, ref w) => s.ItemCount(ref w, 1234)));
        Assert.Equal("Total: 1,234.5 and 0.25", Both(en, s => s.Total(1234.5m, 0.25), (s, ref w) => s.Total(ref w, 1234.5m, 0.25)));
        Assert.Equal("1.234 items", Both(de, s => s.ItemCount(1234), (s, ref w) => s.ItemCount(ref w, 1234)));
        Assert.Equal("Total: 1.234,5 and 0,25", Both(de, s => s.Total(1234.5m, 0.25), (s, ref w) => s.Total(ref w, 1234.5m, 0.25)));
        Assert.Equal("1,234 個の項目", Both(ja, s => s.ItemCount(1234), (s, ref w) => s.ItemCount(ref w, 1234)));
        string[] genders = ["male", "female", "none"];
        string[] english = genders.Select(g => Both(en, s => s.Reply("Ann", g), (s, ref w) => s.Reply(ref w, "Ann", g))).ToArray();
        string[] japanese = genders.Select(g => Both(ja, s => s.Reply("Ann", g), (s, ref w) => s.Reply(ref w, "Ann", g))).ToArray();
        Assert.Equal(EnglishReplies, english);
        Assert.Equal(JapaneseReplies, japanese);
    }

    /// <summary>
    /// A value is put between U+2068 and U+2069 where its direction can move the text around it (design §4.2, "文言に差し込む名前や数"):
    /// a string with a character written right to left in every locale, and each value in a locale written right to left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The objects of the en and ar tables; ar has no file, and takes the template's texts with its own tables.
    ///
    /// Steps:
    /// - Greet Ann, the Hebrew name שלום, and an empty name; write the guests of a host and 5, and the count 1234, in both forms.
    ///
    /// Expected:
    /// - In en, the Hebrew name alone is between the two characters, and the number after it is not. In ar, each name and number is; an
    ///   empty name writes nothing. Both forms write the same text.
    /// </remarks>
    [Fact]
    public void Values_ThatCanMoveTheTextAroundThem_AreIsolated()
    {
        const string name = "\u05E9\u05DC\u05D5\u05DD";
        TestStrings en = ObjectOf(CldrLocales.En);
        TestStrings ar = ObjectOf(CldrLocales.Ar);

        Assert.Equal("Hello, Ann!", Greeting(en, "Ann"));
        Assert.Equal($"Hello, \u2068{name}\u2069!", Greeting(en, name));
        Assert.Equal("Hello, !", Greeting(en, string.Empty));
        Assert.Equal("Hello, \u2068Ann\u2069!", Greeting(ar, "Ann"));
        Assert.Equal("Hello, !", Greeting(ar, string.Empty));
        Assert.Equal($"\u2068{name}\u2069 and 4 others came", Guests(en));
        string four = CldrLocales.Ar.DecimalFormat.Of(4).ToString()!;
        Assert.Equal($"\u2068{name}\u2069 and \u2068{four}\u2069 others came", Guests(ar));

        string Greeting(TestStrings strings, string who) => Both(strings, s => s.Greeting(who), (s, ref w) => s.Greeting(ref w, who));
        string Guests(TestStrings strings) => Both(strings, s => s.Guests(name, 5), (s, ref w) => s.Guests(ref w, name, 5));
    }

    /// <summary>
    /// A plural and a selectordinal choose their message by the locale's rules, after an =N equal to the value before the offset
    /// (design §4.11, "=N", "offset:n", "#"); # writes the value less the offset, in the decimal format of the object's tables, and a
    /// decimal's category is that of the number the format writes. Both forms write the same text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The template's items (=0, one, other), guests (offset:1, =0, =1, one, other, with the host), distance (a num, one and
    ///   other), and place (a selectordinal of one, two, few, other); ja's and de's objects (de has no file and takes the
    ///   template's texts with its own tables).
    ///
    /// Steps:
    /// - Write each with the row's values, in both forms.
    ///
    /// Expected:
    /// - The texts below.
    /// </remarks>
    [Fact]
    public void Plurals_ChooseByTheLocalesRules()
    {
        TestStrings en = ObjectOf(CldrLocales.En);
        TestStrings ja = ObjectOf(CldrLocales.Ja);
        TestStrings de = ObjectOf(CldrLocales.De);
        (TestStrings Strings, long Count, string Text)[] items =
        [
            (en, 0, "No items"),
            (en, 1, "1 item"),
            (en, 2, "2 items"),
            (en, 1234, "1,234 items"),
            (ja, 0, "項目はありません"),
            (ja, 1, "1 個の項目"),
            (de, 1234, "1.234 items"),
        ];
        foreach ((TestStrings strings, long count, string expected) in items)
        {
            Assert.Equal(expected, Both(strings, s => s.Items(count), (s, ref w) => s.Items(ref w, count)));
        }

        (long Count, string Text)[] guests = [(0, "Nobody came"), (1, "Ann came"), (2, "Ann and 1 other came"), (3, "Ann and 2 others came")];
        foreach ((long count, string expected) in guests)
        {
            Assert.Equal(expected, Both(en, s => s.Guests("Ann", count), (s, ref w) => s.Guests(ref w, "Ann", count)));
        }

        Assert.Equal("Ann さんとほか 4 人が来ました", Both(ja, s => s.Guests("Ann", 5), (s, ref w) => s.Guests(ref w, "Ann", 5)));
        (decimal Km, string Text)[] distances = [(1m, "1 kilometer"), (1.0m, "1 kilometer"), (1.5m, "1.5 kilometers"), (1.0004m, "1 kilometer")];
        foreach ((decimal km, string expected) in distances)
        {
            Assert.Equal(expected, Both(en, s => s.Distance(km), (s, ref w) => s.Distance(ref w, km)));
        }

        (long Place, string Text)[] places =
        [
            (1, "1st"),
            (2, "2nd"),
            (3, "3rd"),
            (4, "4th"),
            (11, "11th"),
            (12, "12th"),
            (21, "21st"),
            (102, "102nd"),
        ];
        foreach ((long place, string expected) in places)
        {
            Assert.Equal(expected, Both(en, s => s.Place(place), (s, ref w) => s.Place(ref w, place)));
        }

        Assert.Equal("3 番目", Both(ja, s => s.Place(3), (s, ref w) => s.Place(ref w, 3)));
    }

    /// <summary>
    /// The value less the offset is exact for every long, a negative offset and one on a selectordinal included, in the category and
    /// in #, where the difference is outside of a long (design §4.11, "offset: の値").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The template's rank (a selectordinal with offset:-14), spare (a plural with offset:-1), guests (a plural with offset:1),
    ///   reach (a plural with offset:-14, with the ru tables), trip (a decimal plural with offset:1),
    ///   after (a selectordinal with offset:14), and far (a selectordinal with offset:-9223372036854775808), of the en tables; far of
    ///   the fr tables too.
    ///
    /// Steps:
    /// - Write them with values near 0, long.MaxValue, and long.MinValue, in both forms.
    ///
    /// Expected:
    /// - The texts below, worked out by hand: 9223372036854775807 + 14 ends in 21 (st), 2 more in 23 (rd) with 9223372036854775809
    ///   passed; and 1 less than long.MinValue ends in 809.
    /// </remarks>
    [Fact]
    public void Offsets_AreExactForEveryLong()
    {
        TestStrings en = ObjectOf(CldrLocales.En);
        (long Value, string Text)[] ranks =
        [
            (7, "21st"),
            (8, "22nd"),
            (9, "23rd"),
            (10, "24th"),
            (-3, "11th"),
            (long.MaxValue - 14, "9,223,372,036,854,775,807th"),
            (long.MaxValue - 13, "9,223,372,036,854,775,808th"),
            (long.MaxValue - 2, "9,223,372,036,854,775,819th"),
            (long.MaxValue, "9,223,372,036,854,775,821st"),
            (long.MinValue, "-9,223,372,036,854,775,794th"),
        ];
        foreach ((long value, string expected) in ranks)
        {
            Assert.Equal(expected, Both(en, s => s.Rank(value), (s, ref w) => s.Rank(ref w, value)));
        }

        (long Value, string Text)[] spares =
        [
            (0, "1 spare"),
            (1, "2 spares"),
            (-2, "-1 spare"),
            (long.MaxValue - 1, "9,223,372,036,854,775,807 spares"),
            (long.MaxValue, "9,223,372,036,854,775,808 spares"),
            (long.MinValue, "-9,223,372,036,854,775,807 spares"),
        ];
        foreach ((long value, string expected) in spares)
        {
            Assert.Equal(expected, Both(en, s => s.Spare(value), (s, ref w) => s.Spare(ref w, value)));
        }

        (long Value, string Text)[] far =
        [
            (long.MinValue, "0th"),
            (long.MinValue + 2, "2nd"),
            (3, "9,223,372,036,854,775,811th"),
            (long.MaxValue, "18,446,744,073,709,551,615th"),
        ];
        foreach ((long value, string expected) in far)
        {
            Assert.Equal(expected, Both(en, s => s.Far(value), (s, ref w) => s.Far(ref w, value)));
        }

        Assert.Equal("7th", Both(en, s => s.After(21), (s, ref w) => s.After(ref w, 21)));
        Assert.Equal("-9,223,372,036,854,775,822nd", Both(en, s => s.After(long.MinValue), (s, ref w) => s.After(ref w, long.MinValue)));

        // The Russian rules, over the template's texts: ...821 is one, and neither the value (...807) nor a difference that wraps
        // round (-...795) is.
        TestStrings ru = ObjectOf(CldrLocales.Ru);
        Assert.EndsWith(" unit", ru.Reach(long.MaxValue), StringComparison.Ordinal);
        Assert.EndsWith(" units", ru.Reach(long.MaxValue - 14), StringComparison.Ordinal);
        Assert.EndsWith(" unit", ru.Reach(7), StringComparison.Ordinal);
        Assert.Equal("1 km", Both(en, s => s.Trip(2m), (s, ref w) => s.Trip(ref w, 2m)));
        Assert.Equal("1.5 kms", Both(en, s => s.Trip(2.5m), (s, ref w) => s.Trip(ref w, 2.5m)));

        // The French rules, over the template's texts: one is n = 1 alone, so 10^19 + 1 is other, and not the one of its remainder.
        TestStrings fr = ObjectOf(CldrLocales.Fr);
        Assert.EndsWith("th", fr.Far(776_627_963_145_224_193), StringComparison.Ordinal);
        Assert.EndsWith("st", fr.Far(long.MinValue + 1), StringComparison.Ordinal);

        Assert.Equal(
            "Ann and -9,223,372,036,854,775,809 others came",
            Both(en, s => s.Guests("Ann", long.MinValue), (s, ref w) => s.Guests(ref w, "Ann", long.MinValue))
        );
    }

    /// <summary>
    /// A decimal less its offset that is outside of a decimal throws OverflowException, in both forms: a negative offset at
    /// decimal.MaxValue and a positive one at decimal.MinValue (design §4.11, "offset: の値", decided by the owner). The values next to
    /// them write.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The template's lead (a decimal plural with offset:-1) and trip (offset:1), and ja's, whose plurals have other alone.
    ///
    /// Steps:
    /// - Write lead with decimal.MaxValue and trip with decimal.MinValue, in both forms, with the en and the ja objects; write lead
    ///   with decimal.MaxValue - 1 and trip with decimal.MinValue + 1.
    ///
    /// Expected:
    /// - The four writes at the ends throw OverflowException; the two next to them write.
    /// </remarks>
    [Fact]
    public void DecimalOffsets_ThrowOutsideADecimal()
    {
        foreach (TestStrings strings in new[] { ObjectOf(CldrLocales.En), ObjectOf(CldrLocales.Ja) })
        {
            _ = Assert.Throws<OverflowException>(() => strings.Lead(decimal.MaxValue));
            _ = Assert.Throws<OverflowException>(() => strings.Trip(decimal.MinValue));
            _ = Assert.Throws<OverflowException>(() =>
            {
                var writer = new NodeTextWriter(new char[64], new TextRangeWriter());
                strings.Lead(ref writer, decimal.MaxValue);
            });
            _ = Assert.Throws<OverflowException>(() =>
            {
                var writer = new NodeTextWriter(new char[64], new TextRangeWriter());
                strings.Trip(ref writer, decimal.MinValue);
            });
            Assert.NotEmpty(strings.Lead(decimal.MaxValue - 1));
            Assert.NotEmpty(strings.Trip(decimal.MinValue + 1));
        }
    }

    /// <summary>
    /// A difference outside of a long selects the ordinal category that 10^18 plus its remainder by 10^18 does, which the generated
    /// code counts on (design §4.11, "offset: の値").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The ordinal rules of each entry of <c>CldrLocales</c>.
    ///
    /// Steps:
    /// - Select with the operands of each number in 2,000 from 2^63, and from 10^19, 1.1 × 10^19, and 2^64 - 2,000, and with the number
    ///   the generated code passes for it.
    ///
    /// Expected:
    /// - The two categories are equal.
    /// </remarks>
    [Fact]
    public void OrdinalRules_SelectADifferenceOutsideALongByItsRemainder()
    {
        const decimal Unit = 1_000_000_000_000_000_000m;
        decimal[] starts = [9_223_372_036_854_775_808m, 10 * Unit, 11 * Unit, 18_446_744_073_709_549_616m];
        foreach (PluralRule rule in CldrLocales.All.Select(static data => data.Plurals.Ordinal).Distinct())
        {
            foreach (decimal start in starts)
            {
                for (int i = 0; i < 2000; i++)
                {
                    decimal n = start + i;
                    Assert.Equal(rule(PluralOperands.Of(n, 0)), rule(PluralOperands.Of(1_000_000_000_000_000_000L + (long)(n % Unit))));
                }
            }
        }
    }

    /// <summary>
    /// The apostrophes of a message follow ICU's rule: a quote before a curly brace is quoted text, a pair is one apostrophe, and
    /// any other apostrophe is itself (design §4.11, "エスケープ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The template's message <c>Write '{name}' as it is; don''t miss it, don't'</c>, and ja's <c>'{name}' はそのまま書く</c>.
    ///
    /// Steps:
    /// - Read the message of en and ja.
    ///
    /// Expected:
    /// - <c>Write {name} as it is; don't miss it, don't'</c> and <c>{name} はそのまま書く</c>: a property, since the text has no
    ///   placeholder.
    /// </remarks>
    [Fact]
    public void Quotes_FollowIcu()
    {
        Assert.Equal("Write {name} as it is; don't miss it, don't'", ObjectOf(CldrLocales.En).Quoted);
        Assert.Equal("{name} はそのまま書く", ObjectOf(CldrLocales.Ja).Quoted);
    }

    /// <summary>
    /// <c>UntranslatedFor</c> returns the keys the file the locale's messages come from lists in <c>@@x-xylem-untranslated</c>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - ja lists version; no other file lists a key.
    ///
    /// Steps:
    /// - Read the lists of ja, ja-JP, en, and zh-TW.
    ///
    /// Expected:
    /// - ja and ja-JP: version, in a read-only collection; en and zh-TW: empty.
    /// </remarks>
    [Fact]
    public void UntranslatedFor_GivesTheListOfTheLocalesFile()
    {
        Assert.Equal(Version, TestStrings.UntranslatedFor(Locale.Parse("ja")));
        _ = Assert.IsType<System.Collections.ObjectModel.ReadOnlyCollection<string>>(TestStrings.UntranslatedFor(Locale.Parse("ja")));
        Assert.Equal(Version, TestStrings.UntranslatedFor(Locale.Parse("ja-JP")));
        Assert.Empty(TestStrings.UntranslatedFor(Locale.Parse("en")));
        Assert.Empty(TestStrings.UntranslatedFor(Locale.Parse("zh-TW")));
    }

    /// <summary>
    /// The writer form allocates nothing (design §4.11, "確保とスレッド", §11.3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The objects of the en and ja tables; a writer's buffer, made before the measured runs.
    ///
    /// Steps:
    /// - 1,000 times, in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: write the greeting, the count of the run's index,
    ///   the total, the reply, and the plurals and the selectordinal of the run's index of each object into a new writer over the same
    ///   buffer.
    ///
    /// Expected:
    /// - No byte is allocated, and every run wrote.
    /// </remarks>
    [Fact]
    public void WriterForm_AllocatesNothing()
    {
        TestStrings en = ObjectOf(CldrLocales.En);
        TestStrings ja = ObjectOf(CldrLocales.Ja);
        char[] buffer = new char[1024];
        var ranges = new TextRangeWriter();
        int done = 0;

        int runs = PerformanceAssert.DoesNotAllocate(1_000, i =>
        {
            var writer = new NodeTextWriter(buffer, ranges);
            foreach (TestStrings strings in (ReadOnlySpan<TestStrings>)[en, ja])
            {
                strings.Greeting(ref writer, "Ann");
                strings.ItemCount(ref writer, i);
                strings.Total(ref writer, i + 0.5m, i * 0.25);
                strings.Reply(ref writer, "Ann", (i & 1) == 0 ? "male" : "other");
                strings.Items(ref writer, i);
                strings.Guests(ref writer, "Ann", i);
                strings.Distance(ref writer, i + 0.5m);
                strings.Place(ref writer, i);
                strings.Rank(ref writer, i);
                strings.Rank(ref writer, long.MaxValue - i);
                strings.Spare(ref writer, i);
                strings.Spare(ref writer, long.MaxValue);
                strings.Reach(ref writer, long.MaxValue);
                strings.Trip(ref writer, i + 0.5m);
                strings.Lead(ref writer, i + 0.5m);
                strings.After(ref writer, i);
                strings.After(ref writer, long.MinValue);
                strings.Guests(ref writer, "Ann", long.MinValue);
            }

            if (writer.Length > 0)
            {
                done++;
            }
        });

        Assert.Equal(runs, done);
    }

    /// <summary>
    /// The writer form of a message with an element placeholder places the element as an inline object of the text node where each
    /// locale's text puts it, and the string form writes the string it is given there (design §4.11, "要素の差し込み").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - pageOf: en's <c>Page {page} of {count}</c>, ja's <c>{page} / {count} ページ</c>, zh's <c>第 {page} 页，共 {count} 页</c>; a tree
    ///   with a node the text is written for and a box the element is.
    ///
    /// Steps:
    /// - Write pageOf with the box and 12 into a writer of a new range writer of that node, for the objects of en, ja, and zh; make
    ///   the string form with "3" and 12.
    ///
    /// Expected:
    /// - The texts <c>Page ￼ of 12</c>, <c>￼ / 12 ページ</c>, and <c>第 ￼ 页，共 12 页</c>, each with one inline object, the box at
    ///   5, 0, and 2 on the baseline; the strings <c>Page 3 of 12</c>, <c>3 / 12 ページ</c>, and <c>第 3 页，共 12 页</c>.
    /// </remarks>
    [Fact]
    public void Element_WriterFormPlacesIt_WhereEachLocalePutsIt()
    {
        TestStrings en = ObjectOf(CldrLocales.En);
        TestStrings ja = ObjectOf(CldrLocales.Ja);
        TestStrings zh = ObjectOf(CldrLocales.Zh);
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle owner = tree.CreateNode(new LayoutStyle());
            var box = new Element(tree, tree.CreateNode(new LayoutStyle()));
            foreach (
                (TestStrings strings, string text, int at) in new[]
                {
                    (en, "Page \uFFFC of 12", 5),
                    (ja, "\uFFFC / 12 ページ", 0),
                    (zh, "第 \uFFFC 页，共 12 页", 2),
                }
            )
            {
                var ranges = new TextRangeWriter { Tree = tree, Owner = owner };
                var writer = new NodeTextWriter(new char[8], ranges);
                strings.PageOf(ref writer, box, 12);

                Assert.Equal(text, new string(writer.Buffer, 0, writer.Length));
                InlineObject inline = Assert.Single(ranges.Ranges.Inlines.ToArray());
                Assert.Equal((box.Node, at, PlaceholderAlignment.Baseline), (inline.Child, inline.Position, inline.Alignment));
            }
        });

        Assert.Equal("Page 3 of 12", en.PageOf("3", 12));
        Assert.Equal("3 / 12 ページ", ja.PageOf("3", 12));
        Assert.Equal("第 3 页，共 12 页", zh.PageOf("3", 12));
    }

    /// <summary>
    /// The writer form of a message with an element placeholder allocates nothing (design §4.11, "確保とスレッド", §11.3): the element
    /// is not boxed and no string is made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The objects of en, ja, and zh; a tree with a node the text is written for and a box; a range writer of that node and a
    ///   writer's buffer, made before the measured runs.
    ///
    /// Steps:
    /// - 1,000 times, in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: for each object, start the range writer again and
    ///   write pageOf with the box and the run's index into a new writer over the same buffer.
    ///
    /// Expected:
    /// - No byte is allocated, and every write placed the box.
    /// </remarks>
    [Fact]
    public void ElementWriterForm_AllocatesNothing()
    {
        TestStrings en = ObjectOf(CldrLocales.En);
        TestStrings ja = ObjectOf(CldrLocales.Ja);
        TestStrings zh = ObjectOf(CldrLocales.Zh);
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle owner = tree.CreateNode(new LayoutStyle());
            var box = new Element(tree, tree.CreateNode(new LayoutStyle()));
            var ranges = new TextRangeWriter { Tree = tree, Owner = owner };
            char[] buffer = new char[256];
            int done = 0;

            int runs = PerformanceAssert.DoesNotAllocate(1_000, i =>
            {
                foreach (TestStrings strings in (ReadOnlySpan<TestStrings>)[en, ja, zh])
                {
                    ranges.Reset();
                    var writer = new NodeTextWriter(buffer, ranges);
                    strings.PageOf(ref writer, box, i);
                    if (ranges.Ranges.Inlines.Length == 1)
                    {
                        done++;
                    }
                }
            });

            Assert.Equal(runs * 3, done);
        });
    }

    // The object Use() gives under the tables, read in a scope of its own.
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
}
