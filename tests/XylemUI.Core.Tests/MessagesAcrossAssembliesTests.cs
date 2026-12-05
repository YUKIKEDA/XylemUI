using XylemUI.Fixtures;

namespace XylemUI.Tests;

// A dictionary of one assembly with locales of another (design §4.11, "アセンブリをまたぐ辞書"). XylemUI.Fixtures.Messages declares
// LibraryStrings with the files en (the template), fr, and ja (which lists menuHint); XylemUI.Fixtures.MessageTranslations
// translates it to de, en-GB, zh (which lists menuHint), and zh-TW. This app declares the locales of its own files, en, en-GB, ja, zh,
// and zh-TW (TestStrings), so its module initializer adds the ja, en-GB, zh, and zh-TW of LibraryStrings and not fr or de.
[Collection(UiThreadGroup.Name)]
public sealed class MessagesAcrossAssembliesTests(UiThreadFixture ui)
{
    private static readonly string[] MenuHint = ["menuHint"];

    // The assembly of the translations, found by the class its generator writes for the locales it gives.
    private static readonly System.Reflection.Assembly Translations = typeof(Generated.XylemUI_Fixtures_MessageTranslationsMessageBundles).Assembly;

    /// <summary>
    /// The app's module initializer adds the locales of the referenced assemblies that the locales it declares take, and no other: an
    /// object of a declared locale has the text of its file, and a locale the app does not declare falls back to the template, even
    /// though its class is in the referenced assembly.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The fixtures above; the app's initializer has run.
    ///
    /// Steps:
    /// - Read the title of the objects of the tables of en, ja, zh, zh-TW (the zh-Hant tables under that tag), en-GB, fr, and de.
    /// - Look for the classes of fr and de in their assemblies.
    ///
    /// Expected:
    /// - en: Library; ja: ライブラリ; zh: 函数库; zh-TW: 函式庫; en-GB: Library (UK); fr and de: Library.
    /// - Both classes are there.
    /// </remarks>
    [Fact]
    public void Use_LocalesTheAppDeclares_GiveTheirText()
    {
        Assert.Equal("Library", ObjectOf(CldrLocales.En).Title);
        Assert.Equal("ライブラリ", ObjectOf(CldrLocales.Ja).Title);
        Assert.Equal("函数库", ObjectOf(CldrLocales.Zh).Title);
        Assert.Equal("函式庫", ObjectOf(ZhTW).Title);
        Assert.Equal("Library (UK)", ObjectOf(CldrLocales.EnGB).Title);
        Assert.Equal("Library", ObjectOf(CldrLocales.Fr).Title);
        Assert.Equal("Library", ObjectOf(CldrLocales.De).Title);

        Assert.NotNull(typeof(LibraryStrings).Assembly.GetType("XylemUI.Fixtures.LibraryStringsFr"));
        Assert.NotNull(Translations.GetType("XylemUI.Fixtures.LibraryStringsDe"));
    }

    /// <summary>
    /// A translation's class derives from the dictionary's base, or from the class of its language when the translations have it, in
    /// the assembly of the translations.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The fixtures above.
    ///
    /// Steps:
    /// - Read the types of the objects of zh, zh-TW, en-GB, and ja, and their base types.
    ///
    /// Expected:
    /// - zh, zh-TW, and en-GB are classes of the translations' assembly, ja of the dictionary's. zh-TW derives from zh's class; zh,
    ///   en-GB (whose language is the template), and ja derive from LibraryStrings.
    /// </remarks>
    [Fact]
    public void Translations_DeriveFromTheBaseOrTheirLanguage()
    {
        Type zh = ObjectOf(CldrLocales.Zh).GetType();
        Type zhTW = ObjectOf(ZhTW).GetType();
        Type enGB = ObjectOf(CldrLocales.EnGB).GetType();
        Type ja = ObjectOf(CldrLocales.Ja).GetType();

        Assert.Equal(Translations, zh.Assembly);
        Assert.Equal(Translations, zhTW.Assembly);
        Assert.Equal(Translations, enGB.Assembly);
        Assert.Equal(typeof(LibraryStrings).Assembly, ja.Assembly);
        Assert.Equal(zh, zhTW.BaseType);
        Assert.Equal(typeof(LibraryStrings), zh.BaseType);
        Assert.Equal(typeof(LibraryStrings), enGB.BaseType);
        Assert.Equal(typeof(LibraryStrings), ja.BaseType);
    }

    /// <summary>
    /// A translation writes its numbers with the format of its own file, or with the template's format, which it keeps in a field of
    /// its own; a message it does not have is its language's, then the template's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The template writes size with the compact format; zh-TW gives it decimalPattern; zh and ja take the template's.
    ///
    /// Steps:
    /// - Write size of 12,345 and the greeting of Ann with the objects of en, ja, zh, zh-TW, and en-GB, in both forms.
    ///
    /// Expected:
    /// - Size: 12K (en), Size: 12k (en-GB, whose CLDR tables write the thousand k), サイズ: 1.2万 (ja), 大小：1.2万 (zh), and
    ///   大小：12,345 (zh-TW). Greeting: zh-TW takes zh's 你好，Ann！; en-GB takes the template's Hello, Ann!.
    /// </remarks>
    [Fact]
    public void Translations_WriteWithTheirFormats()
    {
        LibraryStrings en = ObjectOf(CldrLocales.En);
        LibraryStrings ja = ObjectOf(CldrLocales.Ja);
        LibraryStrings zh = ObjectOf(CldrLocales.Zh);
        LibraryStrings zhTW = ObjectOf(ZhTW);
        LibraryStrings enGB = ObjectOf(CldrLocales.EnGB);

        Assert.Equal("Size: 12K", Size(en));
        Assert.Equal("Size: 12k", Size(enGB));
        Assert.Equal("サイズ: 1.2万", Size(ja));
        Assert.Equal("大小：1.2万", Size(zh));
        Assert.Equal("大小：12,345", Size(zhTW));
        Assert.Equal("你好，Ann！", Greeting(zhTW));
        Assert.Equal("Hello, Ann!", Greeting(enGB));
    }

    /// <summary>
    /// <c>UntranslatedFor</c> gives the list of the file of a locale the app adds, from either assembly, and none for a locale it does
    /// not add.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - ja and zh list menuHint; fr, de, and zh-TW list none.
    ///
    /// Steps:
    /// - Read the lists of ja-JP, zh-CN, zh-TW, en, fr, and de.
    ///
    /// Expected:
    /// - ja-JP and zh-CN: menuHint, in a read-only collection. zh-TW, en, fr, and de: empty.
    /// </remarks>
    [Fact]
    public void UntranslatedFor_GivesTheListsOfTheLocalesAdded()
    {
        Assert.Equal(MenuHint, LibraryStrings.UntranslatedFor(Locale.Parse("ja-JP")));
        Assert.Equal(MenuHint, LibraryStrings.UntranslatedFor(Locale.Parse("zh-CN")));
        _ = Assert.IsType<System.Collections.ObjectModel.ReadOnlyCollection<string>>(LibraryStrings.UntranslatedFor(Locale.Parse("zh-CN")));
        Assert.Empty(LibraryStrings.UntranslatedFor(Locale.Parse("zh-TW")));
        Assert.Empty(LibraryStrings.UntranslatedFor(Locale.Parse("en")));
        Assert.Empty(LibraryStrings.UntranslatedFor(Locale.Parse("fr")));
        Assert.Empty(LibraryStrings.UntranslatedFor(Locale.Parse("de")));
    }

    /// <summary>
    /// The writer form of a translation allocates nothing (design §4.11, "確保とスレッド", §11.3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The objects of zh, zh-TW, and en-GB; a writer's buffer, made before the measured runs.
    ///
    /// Steps:
    /// - 1,000 times, in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: write the title, the greeting, the files and the
    ///   size of the run's index, and the menu hint of each object into a new writer over the same buffer.
    ///
    /// Expected:
    /// - No byte is allocated, and every run wrote.
    /// </remarks>
    [Fact]
    public void WriterForm_AllocatesNothing()
    {
        LibraryStrings zh = ObjectOf(CldrLocales.Zh);
        LibraryStrings zhTW = ObjectOf(ZhTW);
        LibraryStrings enGB = ObjectOf(CldrLocales.EnGB);
        char[] buffer = new char[1024];
        var ranges = new TextRangeWriter();
        int done = 0;

        int runs = PerformanceAssert.DoesNotAllocate(1_000, i =>
        {
            var writer = new NodeTextWriter(buffer, ranges);
            foreach (LibraryStrings strings in (ReadOnlySpan<LibraryStrings>)[zh, zhTW, enGB])
            {
                NodeTextWriterExtensions.Write(ref writer, strings.Title);
                strings.Greeting(ref writer, "Ann");
                strings.Files(ref writer, i);
                strings.Size(ref writer, i * 1_000L);
                NodeTextWriterExtensions.Write(ref writer, strings.MenuHint);
            }

            if (writer.Length > 0)
            {
                done++;
            }
        });

        Assert.Equal(runs, done);
    }

    // The zh-Hant tables under the tag zh-TW, as SupportedLocales gives them for a file zh_TW.
    private static LocaleData ZhTW => CldrLocales.ZhHant.WithLocale(Locale.Parse("zh-TW"));

    // The size of 12,345, after checking that the writer form writes the same.
    private static string Size(LibraryStrings strings)
    {
        var writer = new NodeTextWriter(new char[8], new TextRangeWriter());
        strings.Size(ref writer, 12_345);
        string made = strings.Size(12_345);
        Assert.Equal(made, new string(writer.Buffer, 0, writer.Length));
        return made;
    }

    // The greeting of Ann, after checking that the writer form writes the same.
    private static string Greeting(LibraryStrings strings)
    {
        var writer = new NodeTextWriter(new char[8], new TextRangeWriter());
        strings.Greeting(ref writer, "Ann");
        string made = strings.Greeting("Ann");
        Assert.Equal(made, new string(writer.Buffer, 0, writer.Length));
        return made;
    }

    // The object Use() gives under the tables, read in a scope of its own.
    private LibraryStrings ObjectOf(LocaleData tables)
    {
        LibraryStrings? strings = null;
        ui.Invoke(() =>
        {
            ScopeHandle root = Scope.Create(() => _ = Localization.Provide(Signal.Create(tables), () =>
                {
                    strings = LibraryStrings.Use().Get();
                    return default;
                }));
            Scope.Dispose(root);
        });
        return strings!;
    }
}
