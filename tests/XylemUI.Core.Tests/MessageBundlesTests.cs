namespace XylemUI.Tests;

// The locales of the message dictionaries in a running app (design §4.11, "アセンブリをまたぐ辞書", "束を探す順"), with bundles written
// here. The locales of a dictionary are kept for the process, one store for each dictionary's type, so each test has a dictionary
// type of its own. How a generated dictionary reads them is checked in MessagesTests and MessagesAcrossAssembliesTests.
public sealed class MessageBundlesTests
{
    private static readonly Locale English = Locale.Parse("en");

    private static readonly string[] Keys = ["menuHint", "about"];

    /// <summary>
    /// <c>Find</c> takes, with the locale's likely script filled in, the added locale of its region, then of its script, then of its
    /// language, whatever order they were added in; a locale none fits gives none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dictionary of the template en with zh-Hant-MO (a region that names its script), zh-Hant, zh, zh-TW, and ja added in that
    ///   order: a locale of a later step comes before one of an earlier step.
    ///
    /// Steps:
    /// - Find the locales of zh-TW, zh-Hant-TW, zh-MO, zh-HK, zh-Hant, zh-CN, zh, ja-JP, and de.
    ///
    /// Expected:
    /// - zh-TW and zh-Hant-TW: zh-TW (the same with the likely script Hant). zh-MO: zh-Hant-MO. zh-HK (likely zh-Hant-HK) and
    ///   zh-Hant: zh-Hant, not zh-Hant-MO, which is of a region. zh-CN (likely zh-Hans-CN) and zh: zh, not zh-Hant, whose script
    ///   differs. ja-JP: ja. de: none.
    /// </remarks>
    [Fact]
    public void Find_TakesTheRegionThenTheScriptThenTheLanguage()
    {
        MessageBundles.Add(new Probe<Steps>("zh-Hant-MO"));
        MessageBundles.Add(new Probe<Steps>("zh-Hant"));
        MessageBundles.Add(new Probe<Steps>("zh"));
        MessageBundles.Add(new Probe<Steps>("zh-TW"));
        MessageBundles.Add(new Probe<Steps>("ja"));

        Assert.Equal("zh-TW", Found<Steps>("zh-TW"));
        Assert.Equal("zh-TW", Found<Steps>("zh-Hant-TW"));
        Assert.Equal("zh-Hant-MO", Found<Steps>("zh-MO"));
        Assert.Equal("zh-Hant", Found<Steps>("zh-HK"));
        Assert.Equal("zh-Hant", Found<Steps>("zh-Hant"));
        Assert.Equal("zh", Found<Steps>("zh-CN"));
        Assert.Equal("zh", Found<Steps>("zh"));
        Assert.Equal("ja", Found<Steps>("ja-JP"));
        Assert.Null(Found<Steps>("de"));
    }

    /// <summary>
    /// The template's locale is one of the locales <c>Find</c> chooses from, and comes first at its step: a locale it takes gives
    /// none, which is the template's messages, even where an added locale would fit at that step or a later one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three dictionaries: of the template pt-PT (a region) with pt added; of the template sr-Latn (a script) with sr and sr-Latn
    ///   added; of the template en (a language) with en and en-GB added.
    ///
    /// Steps:
    /// - Find pt-PT and pt-BR; sr-Latn-RS, sr-Latn, and sr-RS; en, en-US, and en-GB.
    ///
    /// Expected:
    /// - pt-PT: none; pt-BR: pt. sr-Latn-RS and sr-Latn: none; sr-RS (likely sr-Cyrl-RS): sr. en and en-US: none; en-GB: en-GB.
    /// </remarks>
    [Fact]
    public void Find_TakesTheTemplateFirstAtItsStep()
    {
        MessageBundles.Add(new Probe<RegionTemplate>("pt"));
        MessageBundles.Add(new Probe<ScriptTemplate>("sr"));
        MessageBundles.Add(new Probe<ScriptTemplate>("sr-Latn"));
        MessageBundles.Add(new Probe<LanguageTemplate>("en"));
        MessageBundles.Add(new Probe<LanguageTemplate>("en-GB"));

        Assert.Null(Found<RegionTemplate>("pt-PT", "pt-PT"));
        Assert.Equal("pt", Found<RegionTemplate>("pt-BR", "pt-PT"));
        Assert.Null(Found<ScriptTemplate>("sr-Latn-RS", "sr-Latn"));
        Assert.Null(Found<ScriptTemplate>("sr-Latn", "sr-Latn"));
        Assert.Equal("sr", Found<ScriptTemplate>("sr-RS", "sr-Latn"));
        Assert.Null(Found<LanguageTemplate>("en", "en"));
        Assert.Null(Found<LanguageTemplate>("en-US", "en"));
        Assert.Equal("en-GB", Found<LanguageTemplate>("en-GB", "en"));
    }

    /// <summary>
    /// <c>Add</c> refuses a locale of another class that is found by the same locales as one the dictionary has: the same tag, or a
    /// region that is the same with its likely script; it keeps the one added first. A language, its script, and a region of it are
    /// added side by side.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dictionary of the template en with ja and zh-TW added, then zh and zh-Hant.
    ///
    /// Steps:
    /// - Add ja of another class, and zh-Hant-TW; find ja and zh-Hant-TW.
    ///
    /// Expected:
    /// - Both throw <see cref="ArgumentException"/> for the parameter bundle, whose message names the locale the dictionary has.
    ///   ja and zh-Hant-TW still find the first ones, whose tags are ja and zh-TW.
    /// </remarks>
    [Fact]
    public void Add_ALocaleFoundByTheSameLocales_Throws()
    {
        var ja = new Probe<Twice>("ja");
        MessageBundles.Add(ja);
        MessageBundles.Add(new Probe<Twice>("zh-TW"));
        MessageBundles.Add(new Probe<Twice>("zh"));
        MessageBundles.Add(new Probe<Twice>("zh-Hant"));

        ArgumentException same = Assert.Throws<ArgumentException>("bundle", () => MessageBundles.Add(new OtherProbe<Twice>("ja")));
        ArgumentException likely = Assert.Throws<ArgumentException>("bundle", () => MessageBundles.Add(new Probe<Twice>("zh-Hant-TW")));

        Assert.Contains("the locale ja already", same.Message, StringComparison.Ordinal);
        Assert.Contains("the locale zh-TW already", likely.Message, StringComparison.Ordinal);
        Assert.Same(ja, MessageBundles.Find<Twice>(Locale.Parse("ja"), English));
        Assert.Equal("zh-TW", Found<Twice>("zh-Hant-TW"));
    }

    /// <summary>
    /// <c>Add</c> of a bundle of the class and the locale the dictionary has does nothing, as two executables that declare the same
    /// locale each add it (design §4.11, "ロケールの表"). The same class for another tag that the same locales find is still refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dictionary of the template en with ja and zh-TW added.
    ///
    /// Steps:
    /// - Add another bundle of the same class for ja; then one of the same class for zh-Hant-TW.
    ///
    /// Expected:
    /// - The first does not throw, and ja still finds the bundle added first. The second throws <see cref="ArgumentException"/> for
    ///   the parameter bundle.
    /// </remarks>
    [Fact]
    public void Add_TheSameClassForTheSameLocale_DoesNothing()
    {
        var ja = new Probe<Again>("ja");
        MessageBundles.Add(ja);
        MessageBundles.Add(new Probe<Again>("zh-TW"));

        MessageBundles.Add(new Probe<Again>("ja"));

        Assert.Same(ja, MessageBundles.Find<Again>(Locale.Parse("ja"), English));
        _ = Assert.Throws<ArgumentException>("bundle", () => MessageBundles.Add(new Probe<Again>("zh-Hant-TW")));
    }

    /// <summary>
    /// <c>Add</c> from many threads at once keeps every locale, and <c>Find</c>, which reads without the lock, sees each locale either
    /// not yet added or whole while they are added.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dictionary of the template en with nothing added, and 32 locales of different languages.
    ///
    /// Steps:
    /// - Start one thread per locale, each adding its locale at the same moment, and one thread that finds fr until the others end.
    ///
    /// Expected:
    /// - No thread throws. The finding thread gets null or the bundle of fr each time. Afterwards each locale finds its own bundle.
    /// </remarks>
    [Fact]
    public void Add_FromManyThreads_KeepsEveryLocaleWhileFindReads()
    {
        string[] tags =
        [
            "de",
            "fr",
            "es",
            "it",
            "pt",
            "ru",
            "ko",
            "ar",
            "he",
            "hi",
            "th",
            "tr",
            "pl",
            "nl",
            "sv",
            "da",
            "fi",
            "nb",
            "cs",
            "el",
            "hu",
            "ro",
            "uk",
            "vi",
            "id",
            "ms",
            "bg",
            "hr",
            "sk",
            "sl",
            "lt",
            "lv",
        ];
        Probe<Many>[] bundles = [.. tags.Select(static tag => new Probe<Many>(tag))];
        using var start = new Barrier(tags.Length + 1);
        int adding = tags.Length;
        bool seenOther = false;
        var reader = TestThread.Start(() =>
        {
            start.SignalAndWait();
            while (Volatile.Read(ref adding) > 0)
            {
                MessageBundle<Many>? found = MessageBundles.Find<Many>(Locale.Parse("fr"), English);
                seenOther |= found is not null && !ReferenceEquals(found, bundles[1]);
            }
        });
        TestThread[] writers =
        [
            .. bundles.Select(bundle =>
                TestThread.Start(() =>
                {
                    start.SignalAndWait();
                    try
                    {
                        MessageBundles.Add(bundle);
                    }
                    finally
                    {
                        _ = Interlocked.Decrement(ref adding);
                    }
                })
            ),
        ];

        foreach (TestThread writer in writers)
        {
            writer.Join();
        }

        reader.Join();
        Assert.False(seenOther);
        for (int i = 0; i < tags.Length; i++)
        {
            Assert.Same(bundles[i], MessageBundles.Find<Many>(Locale.Parse(tags[i]), English));
        }
    }

    /// <summary>
    /// <c>Add</c> refuses <see langword="null"/>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Add <see langword="null"/>.
    ///
    /// Expected:
    /// - <see cref="ArgumentNullException"/> for the parameter bundle.
    /// </remarks>
    [Fact]
    public void Add_Null_Throws() => Assert.Throws<ArgumentNullException>("bundle", () => MessageBundles.Add<Steps>(null!));

    /// <summary>
    /// <c>UntranslatedFor</c> gives the keys of the locale <c>Find</c> takes, and none for the template, for a locale none fits, and
    /// for a locale whose file lists none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dictionary of the template en with ja, which lists menuHint and about, and zh, which lists none.
    ///
    /// Steps:
    /// - Read the keys of ja-JP, zh-TW, en, and de.
    ///
    /// Expected:
    /// - ja-JP: menuHint and about, in that order. zh-TW, en, and de: empty.
    /// </remarks>
    [Fact]
    public void UntranslatedFor_GivesTheKeysOfTheLocaleFound()
    {
        MessageBundles.Add(new Probe<Lists>("ja", Keys));
        MessageBundles.Add(new Probe<Lists>("zh"));

        Assert.Equal(Keys, MessageBundles.UntranslatedFor<Lists>(Locale.Parse("ja-JP"), English));
        Assert.Empty(MessageBundles.UntranslatedFor<Lists>(Locale.Parse("zh-TW"), English));
        Assert.Empty(MessageBundles.UntranslatedFor<Lists>(Locale.Parse("en"), English));
        Assert.Empty(MessageBundles.UntranslatedFor<Lists>(Locale.Parse("de"), English));
    }

    // The tag of the locale Find takes for a locale, or null for none.
    private static string? Found<TDictionary>(string locale, string template = "en")
        where TDictionary : class => MessageBundles.Find<TDictionary>(Locale.Parse(locale), Locale.Parse(template))?.Locale.ToString();

    private sealed class Steps;

    private sealed class RegionTemplate;

    private sealed class ScriptTemplate;

    private sealed class LanguageTemplate;

    private sealed class Twice;

    private sealed class Again;

    private sealed class Many;

    private sealed class Lists;

    // A locale of a dictionary that makes no object: the tests only find it.
    private sealed class Probe<TDictionary>(string tag, IReadOnlyList<string>? keys = null) : MessageBundle<TDictionary>(Locale.Parse(tag))
        where TDictionary : class
    {
        public override IReadOnlyList<string> Untranslated => keys ?? base.Untranslated;

        public override TDictionary Create(LocaleData tables, bool use24HourFormat) =>
            throw new NotSupportedException("The tests find the locale and make no object of it.");
    }

    // A locale of the same dictionary of another class, as another assembly would give it.
    private sealed class OtherProbe<TDictionary>(string tag) : MessageBundle<TDictionary>(Locale.Parse(tag))
        where TDictionary : class
    {
        public override TDictionary Create(LocaleData tables, bool use24HourFormat) =>
            throw new NotSupportedException("The tests find the locale and make no object of it.");
    }
}
