using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace XylemUI.Generators.Tests;

// How the locales of the dictionaries reach an app across assemblies (design §4.11, "アセンブリをまたぐ辞書"): a library names its
// locales with [assembly: MessageBundle], translations of another assembly's dictionary are read against its template, and an app adds
// the locales it declares in a module initializer. Each test compiles the assemblies here, each referencing the ones before it. What
// the added locales do in a running app is checked in XylemUI.Core.Tests (MessagesAcrossAssembliesTests).
public sealed partial class MessagesGeneratorTests
{
    private const string LibraryDeclaration = "[assembly: XylemUI.Messages(\"LibStrings\", Template = \"en\", Directory = \"l10n\")]";

    private const string Main = "public static class Program { public static void Main() { } }";

    // Translations of LibStrings with the template's copy in their own folder.
    private const string Translated =
        "[assembly: XylemUI.MessageTranslations(typeof(Lib.LibStrings), Directory = \"l10n\", TemplateDirectory = \"l10n\")]";

    // An app that declares a locale its references give.
    private const string Locales = "[assembly: XylemUI.MessageLocales(\"ja\")]\n" + Main;

    private static readonly string LibraryProject = Path.Combine(Path.GetTempPath(), "xylemui-messages", "Lib");

    private static readonly string TranslationsProject = Path.Combine(Path.GetTempPath(), "xylemui-messages", "Tr");

    // The library's template, in its folder as the translations' project names it.
    private static readonly (string, string) LibraryTemplate = ("../../Lib/l10n/lib_en.arb", Text("en", "Library"));

    /// <summary>
    /// A library names each locale of its own but the template for the apps: an attribute of the dictionary, the locale, and a public
    /// method that adds it, in a public class named by the assembly; it writes no module initializer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A library Demo.Lib of the root namespace Lib with LibStrings of en (the template), ja, zh, and zh_TW.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No diagnostic. XylemUI.MessageBundles.g.cs has, among others, the attributes of ja and zh-TW, each naming its method of
    ///   <c>XylemUI.Generated.Demo_LibMessageBundles</c>, and those methods add <c>LibStringsJa.localeBundle</c> and
    ///   <c>LibStringsZhTW.localeBundle</c>; no attribute names en, and nothing is a module initializer. The class of ja nests the
    ///   bundle of the locale ja; the class of en nests none.
    /// </remarks>
    [Fact]
    public void Library_NamesItsLocalesForTheApps()
    {
        Result result = Library(
            ("lib_en.arb", Text("en", "Library")),
            ("lib_ja.arb", Text("ja", "ライブラリ")),
            ("lib_zh.arb", Text("zh", "库")),
            ("lib_zh_TW.arb", Text("zh_TW", "庫"))
        );

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string source = result.Sources["XylemUI.MessageBundles.g.cs"];
        Assert.Contains(
            "[assembly: global::XylemUI.MessageBundleAttribute(typeof(global::Lib.LibStrings), \"ja\", typeof(global::XylemUI.Generated.Demo_LibMessageBundles), \"Lib_LibStrings_Ja\")]",
            source,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "[assembly: global::XylemUI.MessageBundleAttribute(typeof(global::Lib.LibStrings), \"zh-TW\", typeof(global::XylemUI.Generated.Demo_LibMessageBundles), \"Lib_LibStrings_ZhTW\")]",
            source,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("\"en\"", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ModuleInitializer", source, StringComparison.Ordinal);
        Assert.Contains("public static class Demo_LibMessageBundles", source, StringComparison.Ordinal);
        Assert.Contains(
            "public static void Lib_LibStrings_Ja() =>\n            global::XylemUI.MessageBundles.Add(new global::Lib.LibStringsJa.localeBundle());",
            source,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "public static void Lib_LibStrings_ZhTW() =>\n            global::XylemUI.MessageBundles.Add(new global::Lib.LibStringsZhTW.localeBundle());",
            source,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "internal sealed class localeBundle() : global::XylemUI.MessageBundle<global::Lib.LibStrings>(global::XylemUI.Locale.Parse(\"ja\"))",
            result.Sources["Lib.LibStrings.Ja.g.cs"],
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("localeBundle", result.Sources["Lib.LibStrings.En.g.cs"], StringComparison.Ordinal);
    }

    /// <summary>
    /// A region's bundle hides the bundle of its language's class, which it derives from, with <c>new</c>; the language's does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A library with LibStrings of en (the template), zh, and zh_TW, whose class derives from zh's.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No diagnostic. zh-TW's bundle is <c>internal new sealed class localeBundle()</c>; zh's is <c>internal sealed class
    ///   localeBundle()</c>.
    /// </remarks>
    [Fact]
    public void Bundle_OfAClassWithABundledParent_HidesItsParents()
    {
        Result result = Library(("lib_en.arb", Text("en", "Library")), ("lib_zh.arb", Text("zh", "库")), ("lib_zh_TW.arb", Text("zh_TW", "庫")));

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        Assert.Contains("internal new sealed class localeBundle()", result.Sources["Lib.LibStrings.ZhTW.g.cs"], StringComparison.Ordinal);
        Assert.Contains("internal sealed class localeBundle()", result.Sources["Lib.LibStrings.Zh.g.cs"], StringComparison.Ordinal);
    }

    /// <summary>
    /// An app adds, in its module initializer, every locale of its own dictionaries but the template, then the locales of a
    /// referenced library that the locales it declares take by the search of the running app: those of its own ARB files and of its
    /// <c>[assembly: MessageLocales]</c>. A declared locale that takes the template or none adds nothing, and no locale is added twice.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template), ja, fr, pt, zh, and zh_TW.
    /// - The app Demo.App (an executable) with AppStrings of en, ja, and ja_JP, and <c>[assembly: MessageLocales("zh-Hant-TW",
    ///   "pt_BR", "en-US", "de")]</c>.
    ///
    /// Steps:
    /// - Run the generator on the app; compile the result.
    ///
    /// Expected:
    /// - No diagnostic. The initializer <c>[ModuleInitializer] internal static void AddDeclared()</c> of
    ///   <c>Demo_AppMessageBundles</c> adds AppStrings' ja and ja-JP, then calls Lib_LibStrings_Ja (ja and ja-JP take ja),
    ///   Lib_LibStrings_ZhTW (zh-Hant-TW is zh-TW with its likely script), and Lib_LibStrings_Pt (pt-BR falls back to pt), in that
    ///   order and once each; it does not add fr or zh, nor anything for en, en-US, and de.
    /// </remarks>
    [Fact]
    public void App_AddsItsOwnLocalesAndTheReferencedOnesItDeclares()
    {
        Result library = Library(
            ("lib_en.arb", Text("en", "Library")),
            ("lib_ja.arb", Text("ja", "ライブラリ")),
            ("lib_fr.arb", Text("fr", "Bibliothèque")),
            ("lib_pt.arb", Text("pt", "Biblioteca")),
            ("lib_zh.arb", Text("zh", "库")),
            ("lib_zh_TW.arb", Text("zh_TW", "庫"))
        );

        Result app = App(
            Declaration + "\n[assembly: XylemUI.MessageLocales(\"zh-Hant-TW\", \"pt_BR\", \"en-US\", \"de\")]",
            [("app_en.arb", English), ("app_ja.arb", Japanese), ("app_ja_JP.arb", Text("ja_JP", "設定"))],
            library
        );

        Assert.Empty(app.GeneratorDiagnostics);
        Assert.Empty(app.CompilerErrors);
        Assert.Equal(
            [
                "global::XylemUI.MessageBundles.Add(new global::Demo.AppStringsJa.localeBundle());",
                "global::XylemUI.MessageBundles.Add(new global::Demo.AppStringsJaJP.localeBundle());",
                "global::XylemUI.Generated.Demo_LibMessageBundles.Lib_LibStrings_Ja();",
                "global::XylemUI.Generated.Demo_LibMessageBundles.Lib_LibStrings_ZhTW();",
                "global::XylemUI.Generated.Demo_LibMessageBundles.Lib_LibStrings_Pt();",
            ],
            Added(app)
        );
        string source = app.Sources["XylemUI.MessageBundles.g.cs"];
        Assert.Contains(
            "[global::System.Runtime.CompilerServices.ModuleInitializer]\n        internal static void AddDeclared()",
            source,
            StringComparison.Ordinal
        );
        Assert.Contains("internal static class Demo_AppMessageBundles", source, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBundleAttribute", source, StringComparison.Ordinal);
    }

    /// <summary>
    /// The app's search keeps the steps of the running app's: a region that names its script is no locale of its script, and a locale
    /// of a script is no locale of its language, whatever order the library gives them in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template), sr_Latn (in aa_sr_Latn.arb, so that it comes first), sr, zh, and
    ///   zh_Hant_MO.
    ///
    /// Steps:
    /// - Run the generator on an app with <c>[assembly: MessageLocales("zh-HK", "sr-RS", "zh-MO")]</c>.
    ///
    /// Expected:
    /// - No diagnostic. zh-HK (likely zh-Hant-HK) takes zh, not zh-Hant-MO; sr-RS (likely sr-Cyrl-RS) takes sr, not sr-Latn; zh-MO
    ///   takes zh-Hant-MO.
    /// </remarks>
    [Fact]
    public void App_SearchesByTheSteps()
    {
        Result library = Library(
            ("lib_en.arb", Text("en", "Library")),
            ("aa_sr_Latn.arb", Text("sr_Latn", "Biblioteka")),
            ("lib_sr.arb", Text("sr", "Библиотека")),
            ("lib_zh.arb", Text("zh", "库")),
            ("lib_zh_Hant_MO.arb", Text("zh_Hant_MO", "庫"))
        );

        Result app = App("[assembly: XylemUI.MessageLocales(\"zh-HK\", \"sr-RS\", \"zh-MO\")]", [], library);

        Assert.Empty(app.GeneratorDiagnostics);
        Assert.Empty(app.CompilerErrors);
        Assert.Equal(
            [
                "global::XylemUI.Generated.Demo_LibMessageBundles.Lib_LibStrings_Zh();",
                "global::XylemUI.Generated.Demo_LibMessageBundles.Lib_LibStrings_Sr();",
                "global::XylemUI.Generated.Demo_LibMessageBundles.Lib_LibStrings_ZhHantMO();",
            ],
            Added(app)
        );
    }

    /// <summary>
    /// The template takes its step in the app's search too: a declared locale that the template of a script fits takes the template,
    /// which adds nothing, not the locale of its language at the next step.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of sr_Latn (the template), sr, and ja.
    ///
    /// Steps:
    /// - Run the generator on an app with <c>[assembly: MessageLocales("sr-Latn-RS", "ja")]</c>.
    ///
    /// Expected:
    /// - No diagnostic. The initializer adds only ja: sr-Latn-RS takes the template sr-Latn at the step of its script, so sr is not
    ///   added.
    /// </remarks>
    [Fact]
    public void App_TakesTheTemplateAtItsStep()
    {
        Result library = Run(
            "Demo.Lib",
            OutputKind.DynamicallyLinkedLibrary,
            "[assembly: XylemUI.Messages(\"LibStrings\", Template = \"sr_Latn\", Directory = \"l10n\")]",
            LibraryProject,
            "Lib",
            [("lib_sr_Latn.arb", Text("sr_Latn", "Biblioteka")), ("lib_sr.arb", Text("sr", "Библиотека")), ("lib_ja.arb", Text("ja", "ライブラリ"))],
            []
        );
        Assert.Empty(library.GeneratorDiagnostics);
        Assert.Empty(library.CompilerErrors);

        Result app = App("[assembly: XylemUI.MessageLocales(\"sr-Latn-RS\", \"ja\")]", [], library);

        Assert.Empty(app.GeneratorDiagnostics);
        Assert.Empty(app.CompilerErrors);
        Assert.Equal(["global::XylemUI.Generated.Demo_LibMessageBundles.Lib_LibStrings_Ja();"], Added(app));
    }

    /// <summary>
    /// An app with no dictionary of its own adds the locales its <c>[assembly: MessageLocales]</c> declares; with neither, it gets no
    /// file.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template), ja, and fr.
    ///
    /// Steps:
    /// - Run the generator on an app with <c>[assembly: MessageLocales("fr-CA")]</c> and no ARB file; then on an app with neither.
    ///
    /// Expected:
    /// - No diagnostic. The first adds only fr; the second gets no file.
    /// </remarks>
    [Fact]
    public void App_WithNoDictionary_AddsTheLocalesOfItsAttribute()
    {
        Result library = Library(
            ("lib_en.arb", Text("en", "Library")),
            ("lib_ja.arb", Text("ja", "ライブラリ")),
            ("lib_fr.arb", Text("fr", "Bibliothèque"))
        );

        Result declared = App("[assembly: XylemUI.MessageLocales(\"fr-CA\")]", [], library);
        Result none = App("public static class Nothing;", [], library);

        Assert.Empty(declared.GeneratorDiagnostics);
        Assert.Empty(declared.CompilerErrors);
        Assert.Equal(["global::XylemUI.Generated.Demo_LibMessageBundles.Lib_LibStrings_Fr();"], Added(declared));
        Assert.Empty(none.GeneratorDiagnostics);
        Assert.Empty(none.CompilerErrors);
        Assert.Empty(none.Sources);
    }

    /// <summary>
    /// A tag of <c>[assembly: MessageLocales]</c> that is not well formed is XYLEM029; the app adds what its other locales take.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template) and ja.
    ///
    /// Steps:
    /// - Run the generator on an app with <c>[assembly: MessageLocales("ja", "not a tag")]</c>.
    ///
    /// Expected:
    /// - One error XYLEM029 that names "not a tag"; the initializer adds ja.
    /// </remarks>
    [Fact]
    public void DeclaredLocale_NotWellFormed_IsXYLEM029()
    {
        Result library = Library(("lib_en.arb", Text("en", "Library")), ("lib_ja.arb", Text("ja", "ライブラリ")));

        Result app = App("[assembly: XylemUI.MessageLocales(\"ja\", \"not a tag\")]", [], library);

        Diagnostic error = Assert.Single(app.GeneratorDiagnostics);
        Assert.Equal(("XYLEM029", DiagnosticSeverity.Error), (error.Id, error.Severity));
        Assert.Contains("'not a tag'", error.GetMessage(), StringComparison.Ordinal);
        Assert.Equal(["global::XylemUI.Generated.Demo_LibMessageBundles.Lib_LibStrings_Ja();"], Added(app));
    }

    /// <summary>
    /// Translations of another assembly's dictionary write no base: each locale's class derives from the base, or from the class of
    /// its language among the translations, keeps each format it writes with in a field of its own, and is named for the apps.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template), whose size is written in the compact format, and ja.
    /// - Translations Demo.Tr with <c>[assembly: MessageTranslations(typeof(Lib.LibStrings), Directory = "l10n", TemplateDirectory =
    ///   "../Lib/l10n")]</c> and the files zh, zh_TW (whose size is written with decimalPattern), and en_GB, and the library's
    ///   template file among its AdditionalFiles.
    ///
    /// Steps:
    /// - Run the generator on the translations; compile the result.
    ///
    /// Expected:
    /// - No diagnostic. The files Lib.LibStrings.EnGB.g.cs, Lib.LibStrings.Zh.g.cs, and Lib.LibStrings.ZhTW.g.cs, and
    ///   XylemUI.MessageBundles.g.cs; no base and no class of en. zh and en-GB derive from LibStrings, zh-TW from zh's class. zh makes
    ///   its own compact format in <c>own0</c>; zh-TW writes with the tables' decimal format and keeps no field; the attributes name
    ///   en-GB, zh, and zh-TW for the apps.
    /// </remarks>
    [Fact]
    public void Translations_WriteTheirClassesAgainstTheBase()
    {
        Result library = Library(("lib_en.arb", Sized("en", "Size: {bytes}", "compact")), ("lib_ja.arb", Sized("ja", "サイズ: {bytes}", null)));

        Result translations = Translations(
            library,
            ("../../Lib/l10n/lib_en.arb", Sized("en", "Size: {bytes}", "compact")),
            ("tr_zh.arb", Sized("zh", "大小：{bytes}", null)),
            ("tr_zh_TW.arb", Sized("zh_TW", "大小：{bytes}", "decimalPattern")),
            ("tr_en_GB.arb", Text("en_GB", "Library (UK)"))
        );

        Assert.Empty(translations.GeneratorDiagnostics);
        Assert.Empty(translations.CompilerErrors);
        Assert.Equal(
            ["Lib.LibStrings.EnGB.g.cs", "Lib.LibStrings.Zh.g.cs", "Lib.LibStrings.ZhTW.g.cs", "XylemUI.MessageBundles.g.cs"],
            translations.Sources.Keys.Order(StringComparer.Ordinal)
        );
        string zh = translations.Sources["Lib.LibStrings.Zh.g.cs"];
        string zhTW = translations.Sources["Lib.LibStrings.ZhTW.g.cs"];
        Assert.Equal(
            "public partial class LibStringsZh : LibStrings; protected LibStringsZh(global::XylemUI.LocaleData tables) : base(tables)",
            Shape(zh, "LibStringsZh")
        );
        Assert.Contains(
            "this.own0 = global::XylemUI.NumberFormatter.Compact(tables, global::XylemUI.CompactStyle.Short);",
            zh,
            StringComparison.Ordinal
        );
        Assert.Equal(
            "public partial class LibStringsZhTW : LibStringsZh; protected LibStringsZhTW(global::XylemUI.LocaleData tables) : base(tables)",
            Shape(zhTW, "LibStringsZhTW")
        );
        Assert.Contains("this.Tables.DecimalFormat.Of(bytes)", zhTW, StringComparison.Ordinal);
        Assert.DoesNotContain("own0", zhTW, StringComparison.Ordinal);
        Assert.Equal(
            "public partial class LibStringsEnGB : LibStrings; protected LibStringsEnGB(global::XylemUI.LocaleData tables) : base(tables)",
            Shape(translations.Sources["Lib.LibStrings.EnGB.g.cs"], "LibStringsEnGB")
        );
        string named = translations.Sources["XylemUI.MessageBundles.g.cs"];
        foreach (string locale in (string[])["en-GB", "zh", "zh-TW"])
        {
            Assert.Contains(
                "typeof(global::Lib.LibStrings), \"" + locale + "\", typeof(global::XylemUI.Generated.Demo_TrMessageBundles)",
                named,
                StringComparison.Ordinal
            );
        }
    }

    /// <summary>
    /// An app that references a library and translations of its dictionary takes, for each locale it declares, the locale the search
    /// takes among the locales of both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template), ja, and fr; the translations Demo.Tr with zh, zh_TW, and de.
    ///
    /// Steps:
    /// - Run the generator on an app with <c>[assembly: MessageLocales("ja", "zh-HK", "zh-Hant-TW")]</c>.
    ///
    /// Expected:
    /// - No diagnostic. The initializer calls Lib_LibStrings_Ja of the library, then Lib_LibStrings_Zh (zh-HK, whose likely script is
    ///   Hant, has no region or script of its own and takes zh) and Lib_LibStrings_ZhTW of the translations; not fr or de.
    /// </remarks>
    [Fact]
    public void App_TakesTheLocalesOfTheLibraryAndTheTranslations()
    {
        Result library = Library(
            ("lib_en.arb", Text("en", "Library")),
            ("lib_ja.arb", Text("ja", "ライブラリ")),
            ("lib_fr.arb", Text("fr", "Bibliothèque"))
        );
        Result translations = Translations(
            library,
            LibraryTemplate,
            ("tr_zh.arb", Text("zh", "库")),
            ("tr_zh_TW.arb", Text("zh_TW", "庫")),
            ("tr_de.arb", Text("de", "Bibliothek"))
        );

        Result app = App("[assembly: XylemUI.MessageLocales(\"ja\", \"zh-HK\", \"zh-Hant-TW\")]", [], library, translations);

        Assert.Empty(app.GeneratorDiagnostics);
        Assert.Empty(app.CompilerErrors);
        Assert.Equal(
            [
                "global::XylemUI.Generated.Demo_LibMessageBundles.Lib_LibStrings_Ja();",
                "global::XylemUI.Generated.Demo_TrMessageBundles.Lib_LibStrings_Zh();",
                "global::XylemUI.Generated.Demo_TrMessageBundles.Lib_LibStrings_ZhTW();",
            ],
            Added(app)
        );
    }

    /// <summary>
    /// Two assemblies that give a dictionary one locale, or two regions that are the same with their likely script, are XYLEM030 in
    /// the app, which then adds the first assembly's; so is an app's own translation of a locale a referenced assembly gives.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template), ja, and en_GB; translations Demo.Tr with ja and en_Latn_GB.
    ///
    /// Steps:
    /// - Run the generator on an app that references both, the translations first, and declares ja and en-GB; then on an app that references the library and
    ///   translates LibStrings to ja itself.
    ///
    /// Expected:
    /// - Two errors XYLEM030, which name Demo.Lib and Demo.Tr and LibStrings: en-Latn-GB with "en-GB and en-Latn-GB, with their
    ///   likely script", and ja. The library's ja and en-GB are added: the assemblies are read in the order of their names, not of
    ///   the references. Then one XYLEM030 that names Demo.App and Demo.Lib; the app adds
    ///   its own ja and not the library's.
    /// </remarks>
    [Fact]
    public void TwoAssemblies_GiveOneLocale_IsXYLEM030()
    {
        Result library = Library(
            ("lib_en.arb", Text("en", "Library")),
            ("lib_ja.arb", Text("ja", "ライブラリ")),
            ("lib_en_GB.arb", Text("en_GB", "Library (UK)"))
        );
        Result translations = Translations(
            library,
            LibraryTemplate,
            ("tr_ja.arb", Text("ja", "書庫")),
            ("tr_en_Latn_GB.arb", Text("en_Latn_GB", "Library (GB)"))
        );
        const string Own =
            "[assembly: XylemUI.MessageTranslations(typeof(Lib.LibStrings), Directory = \"l10n\", TemplateDirectory = \"../Lib/l10n\")]";

        Result both = App("[assembly: XylemUI.MessageLocales(\"ja\", \"en-GB\")]", [], translations, library);
        Result own = App(Own, [("../../Lib/l10n/lib_en.arb", Text("en", "Library")), ("tr_ja.arb", Text("ja", "書庫"))], library);

        string[] found = [.. both.GeneratorDiagnostics.Select(static d => d.Id + " " + d.GetMessage()).Order(StringComparer.Ordinal)];
        Assert.Equal(
            [
                "XYLEM030 The assemblies 'Demo.Lib' and 'Demo.Tr' give the dictionary 'Lib.LibStrings' the locale 'en-Latn-GB' (en-GB and en-Latn-GB, with their likely script); the app could not tell which to take",
                "XYLEM030 The assemblies 'Demo.Lib' and 'Demo.Tr' give the dictionary 'Lib.LibStrings' the locale 'ja'; the app could not tell which to take",
            ],
            found
        );
        Assert.Equal(
            [
                "global::XylemUI.Generated.Demo_LibMessageBundles.Lib_LibStrings_Ja();",
                "global::XylemUI.Generated.Demo_LibMessageBundles.Lib_LibStrings_EnGB();",
            ],
            Added(both)
        );
        Diagnostic error = Assert.Single(own.GeneratorDiagnostics);
        Assert.Equal("XYLEM030", error.Id);
        Assert.Contains("'Demo.App' and 'Demo.Lib'", error.GetMessage(), StringComparison.Ordinal);
        Assert.Equal(["global::XylemUI.MessageBundles.Add(new global::Lib.LibStringsJa.localeBundle());"], Added(own));
    }

    /// <summary>
    /// An attribute of translations that the generator cannot read them from is XYLEM028, and nothing is written.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template) and ja; the files of the template and of zh in the translations'
    ///   project.
    ///
    /// Steps:
    /// - Run the generator on translations whose attribute is the row's.
    ///
    /// Expected:
    /// - One error XYLEM028 whose message holds the row's part; no file.
    /// </remarks>
    /// <param name="attribute">The attribute's arguments after the type.</param>
    /// <param name="part">A part of the message that names the condition.</param>
    [Theory]
    [InlineData(", Directory = \"l10n\"", "has no TemplateDirectory")]
    [InlineData(", TemplateDirectory = \"../Lib/l10n\"", "has no Directory")]
    [InlineData(", Directory = \"l10n\", TemplateDirectory = \"l10n\"", "which has no ARB file of the template's locale 'en'")]
    [InlineData(", Directory = \"other\", TemplateDirectory = \"../Lib/l10n\"", "names the Directory 'other', which has no ARB file")]
    public void Translations_AnAttributeNotRead_IsXYLEM028(string attribute, string part)
    {
        Result library = Library(("lib_en.arb", Text("en", "Library")), ("lib_ja.arb", Text("ja", "ライブラリ")));

        Result translations = Translations(
            "[assembly: XylemUI.MessageTranslations(typeof(Lib.LibStrings)" + attribute + ")]",
            library,
            LibraryTemplate,
            ("tr_zh.arb", Text("zh", "库"))
        );

        AssertError("XYLEM028", part, translations);
    }

    /// <summary>
    /// The template's file may sit in the folder of the translations: it is read once, as the template, and gets no class.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template); in the translations' l10n, a copy of the template's file and zh.
    ///
    /// Steps:
    /// - Run the generator on translations whose Directory and TemplateDirectory are both l10n; compile the result.
    ///
    /// Expected:
    /// - No diagnostic; the files Lib.LibStrings.Zh.g.cs and XylemUI.MessageBundles.g.cs only.
    /// </remarks>
    [Fact]
    public void Translations_WithTheTemplateInTheirFolder_ReadItOnce()
    {
        Result library = Library(("lib_en.arb", Text("en", "Library")));

        Result translations = Translations(
            "[assembly: XylemUI.MessageTranslations(typeof(Lib.LibStrings), Directory = \"l10n\", TemplateDirectory = \"l10n\")]",
            library,
            ("tr_en.arb", Text("en", "Library")),
            ("tr_zh.arb", Text("zh", "库"))
        );

        Assert.Empty(translations.GeneratorDiagnostics);
        Assert.Empty(translations.CompilerErrors);
        Assert.Equal(["Lib.LibStrings.Zh.g.cs", "XylemUI.MessageBundles.g.cs"], translations.Sources.Keys.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Translations of a type that is not a generated dictionary, or of one dictionary twice, are XYLEM028.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template); the files of the template and of zh in the translations' project.
    ///
    /// Steps:
    /// - Run the generator on translations of <c>System.String</c>; then on two attributes of LibStrings.
    ///
    /// Expected:
    /// - XYLEM028 that says the type is no base of a dictionary; then XYLEM028 that says another attribute names the dictionary.
    /// </remarks>
    [Fact]
    public void Translations_OfNoDictionaryOrTwice_IsXYLEM028()
    {
        Result library = Library(("lib_en.arb", Text("en", "Library")));
        const string Attribute =
            "[assembly: XylemUI.MessageTranslations(typeof(Lib.LibStrings), Directory = \"l10n\", TemplateDirectory = \"../Lib/l10n\")]";

        Result other = Translations(
            "[assembly: XylemUI.MessageTranslations(typeof(string), Directory = \"l10n\", TemplateDirectory = \"../Lib/l10n\")]",
            library,
            LibraryTemplate,
            ("tr_zh.arb", Text("zh", "库"))
        );
        Result twice = Translations(Attribute + "\n" + Attribute, library, LibraryTemplate, ("tr_zh.arb", Text("zh", "库")));

        Diagnostic notDictionary = Assert.Single(other.GeneratorDiagnostics);
        Assert.Equal("XYLEM028", notDictionary.Id);
        Assert.Contains("names no base class of a message dictionary", notDictionary.GetMessage(), StringComparison.Ordinal);
        Assert.Contains(twice.GeneratorDiagnostics, static d =>
            d.Id == "XYLEM028" && d.GetMessage().Contains("another [assembly: MessageTranslations]", StringComparison.Ordinal)
        );
    }

    /// <summary>
    /// XYLEM028: translations whose class of a locale is the class of a dictionary the assembly declares, or of a locale of one
    /// (Issue #1192): both would be parts of one type, which C# does not take (CS0260 and others).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template); translations of it into zh_TW and zh in an assembly that declares a
    ///   dictionary of its own in the namespace Lib.
    ///
    /// Steps:
    /// - Run the generator with the dictionary named LibStringsZh, of en; then with it named LibStrings, of en and zh.
    ///
    /// Expected:
    /// - One error XYLEM028 each time, which names the locale zh and its class, and no compiler error.
    /// </remarks>
    /// <param name="name">The name of the assembly's own dictionary.</param>
    /// <param name="files">The file names of its locales.</param>
    [Theory]
    [InlineData("LibStringsZh", "en")]
    [InlineData("LibStrings", "en,zh")]
    public void Translations_WithTheClassOfADictionaryOfTheAssembly_IsXYLEM028(string name, string files)
    {
        Result library = Library(("lib_en.arb", Text("en", "Library")));
        (string, string)[] own = [.. files.Split(',').Select(static locale => ("../own/own_" + locale + ".arb", Text(locale, "Own")))];

        Result result = Translations(
            "[assembly: XylemUI.Messages(\"Lib." + name + "\", Template = \"en\", Directory = \"own\")]\n" + Translated,
            library,
            [("tr_en.arb", Text("en", "Library")), ("tr_zh.arb", Text("zh", "库")), ("tr_zh_TW.arb", Text("zh_TW", "庫")), .. own]
        );

        Diagnostic diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("XYLEM028", diagnostic.Id);
        Assert.Contains(
            "has the locale 'zh', whose class 'Lib.LibStringsZh' is one of a dictionary the assembly declares",
            diagnostic.GetMessage(),
            StringComparison.Ordinal
        );
        Assert.Empty(result.CompilerErrors);
    }

    /// <summary>
    /// Translations are read against the template as a dictionary's own files are: a file of the template's locale is XYLEM014, a
    /// region whose language has no file is XYLEM015, and a message a translation leaves out is XYLEM026.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template) with a title and a subtitle.
    ///
    /// Steps:
    /// - Run the generator on translations with a file of en; with a file of zh_TW and none of zh; with a file of zh that has only
    ///   the title.
    ///
    /// Expected:
    /// - XYLEM014 that names the locale en; XYLEM015 that names zh-TW and zh; the warning XYLEM026 that names zh and subtitle, and the
    ///   files are written.
    /// </remarks>
    [Fact]
    public void Translations_AreReadAgainstTheTemplate()
    {
        const string Template = """{ "@@locale": "en", "title": "Library", "subtitle": "Books" }""";
        Result library = Library(("lib_en.arb", Template));
        (string, string) template = ("../../Lib/l10n/lib_en.arb", Template);

        Result english = Translations(library, template, ("tr_en.arb", """{ "@@locale": "en", "title": "Lib", "subtitle": "B" }"""));
        Result region = Translations(library, template, ("tr_zh_TW.arb", """{ "@@locale": "zh_TW", "title": "庫", "subtitle": "書" }"""));
        Result missing = Translations(library, template, ("tr_zh.arb", Text("zh", "库")));

        Assert.Contains(english.GeneratorDiagnostics, static d => d.Id == "XYLEM014" && d.GetMessage().Contains("'en'", StringComparison.Ordinal));
        Assert.Contains(region.GeneratorDiagnostics, static d =>
            d.Id == "XYLEM015"
            && d.GetMessage().Contains("'zh-TW'", StringComparison.Ordinal)
            && d.GetMessage().Contains("'zh'", StringComparison.Ordinal)
        );
        Diagnostic untranslated = Assert.Single(missing.GeneratorDiagnostics);
        Assert.Equal(("XYLEM026", DiagnosticSeverity.Warning), (untranslated.Id, untranslated.Severity));
        Assert.Contains("'zh' does not translate the message 'subtitle'", untranslated.GetMessage(), StringComparison.Ordinal);
        Assert.Empty(missing.CompilerErrors);
        Assert.Contains("Lib.LibStrings.Zh.g.cs", missing.Sources.Keys);
    }

    /// <summary>
    /// Translations declared with <c>MissingKeysAreUntranslated</c> list no keys (design §4.11, "未翻訳の一覧を求める"): the generator
    /// finds the untranslated keys of each locale from the files, as Flutter's gen-l10n does, warns of none of them, and warns of a
    /// file that still lists keys (XYLEM032), whose list it does not read.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template) with a title, a subtitle, and a caption, in that order.
    /// - Translations with <c>MissingKeysAreUntranslated = true</c> and the files zh (the title), zh_TW (the subtitle), en_GB (the
    ///   title), ja (all three), and fr (the title, and <c>"@@x-xylem-untranslated": ["caption"]</c>).
    ///
    /// Steps:
    /// - Run the generator on the translations; compile the result.
    ///
    /// Expected:
    /// - One diagnostic: the warning XYLEM032 that names fr, at its list. No XYLEM026; no compiler error.
    /// - The untranslated keys, in the template's order: zh the subtitle and the caption; zh_TW the caption alone (zh's class gives
    ///   the title, its own file the subtitle); fr the subtitle and the caption, not its list; en_GB and ja none, so their bundles
    ///   keep no list.
    /// </remarks>
    [Fact]
    public void Translations_WhoseMissingKeysAreUntranslated_FindTheKeysFromTheFiles()
    {
        const string Template = """{ "@@locale": "en", "title": "Library", "subtitle": "Books", "caption": "Shelf" }""";
        Result library = Library(("lib_en.arb", Template));

        Result translations = Translations(
            "[assembly: XylemUI.MessageTranslations(typeof(Lib.LibStrings), Directory = \"l10n\", TemplateDirectory = \"../Lib/l10n\", "
                + "MissingKeysAreUntranslated = true)]",
            library,
            ("../../Lib/l10n/lib_en.arb", Template),
            ("tr_zh.arb", Text("zh", "库")),
            ("tr_zh_TW.arb", """{ "@@locale": "zh_TW", "subtitle": "書" }"""),
            ("tr_en_GB.arb", Text("en_GB", "Library (UK)")),
            ("tr_ja.arb", """{ "@@locale": "ja", "title": "ライブラリ", "subtitle": "本", "caption": "棚" }"""),
            ("tr_fr.arb", """{ "@@locale": "fr", "@@x-xylem-untranslated": ["caption"], "title": "Bibliothèque" }""")
        );

        Diagnostic listed = Assert.Single(translations.GeneratorDiagnostics);
        Assert.Equal(("XYLEM032", DiagnosticSeverity.Warning), (listed.Id, listed.Severity));
        Assert.Contains("'fr'", listed.GetMessage(), StringComparison.Ordinal);
        Assert.EndsWith("tr_fr.arb", listed.Location.GetLineSpan().Path, StringComparison.Ordinal);
        Assert.Empty(translations.CompilerErrors);
        Assert.Equal(["\"subtitle\", \"caption\""], Listed(translations.Sources["Lib.LibStrings.Zh.g.cs"]));
        Assert.Equal(["\"caption\""], Listed(translations.Sources["Lib.LibStrings.ZhTW.g.cs"]));
        Assert.Equal(["\"subtitle\", \"caption\""], Listed(translations.Sources["Lib.LibStrings.Fr.g.cs"]));
        Assert.Empty(Listed(translations.Sources["Lib.LibStrings.EnGB.g.cs"]));
        Assert.Empty(Listed(translations.Sources["Lib.LibStrings.Ja.g.cs"]));
    }

    /// <summary>
    /// The primitives' translations, which list no keys, give each locale the untranslated keys that the design defines (§4.11,
    /// "未翻訳の一覧を求める"), found here from the files apart from the generator: the template's keys that the locale's file does not
    /// have and, for a region or a script, that its language's file does not have either; none for a region of English. The
    /// expected keys are found from the files when the test runs, not written in it, so that two pull requests that add keys do not
    /// change the same lines.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of src/XylemUI.Primitives/l10n/primitives_en.arb as its template.
    /// - Translations with <c>MissingKeysAreUntranslated = true</c> and every file of src/XylemUI.Primitives.Translations/l10n.
    ///
    /// Steps:
    /// - Run the generator on the translations; for each file, read the keys its locale's bundle lists; find the keys the file and
    ///   the file of its language do not have.
    ///
    /// Expected:
    /// - No diagnostic. For each of the files, more than 100, the bundle's keys are the keys found, in the template's order, and no
    ///   file has @@x-xylem-untranslated.
    /// </remarks>
    [Fact]
    public void PrimitiveTranslations_GiveEachLocaleTheKeysItsFilesDoNotHave()
    {
        string root = RepositoryRoot();
        string template = File.ReadAllText(Path.Combine(root, "src", "XylemUI.Primitives", "l10n", "primitives_en.arb"));
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFiles(Path.Combine(root, "src", "XylemUI.Primitives.Translations", "l10n"), "*.arb"))
        {
            files[Path.GetFileNameWithoutExtension(path)["primitives_".Length..]] = File.ReadAllText(path);
        }

        Result library = Library(("lib_en.arb", template));
        Result translations = Translations(
            "[assembly: XylemUI.MessageTranslations(typeof(Lib.LibStrings), Directory = \"l10n\", TemplateDirectory = \"../Lib/l10n\", "
                + "MissingKeysAreUntranslated = true)]",
            library,
            [("../../Lib/l10n/lib_en.arb", template), .. files.Select(static file => ("tr_" + file.Key + ".arb", file.Value))]
        );

        Assert.Empty(translations.GeneratorDiagnostics);
        Assert.True(files.Count > 100, files.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        string[] keys = Keys(template);
        foreach ((string locale, string text) in files)
        {
            Assert.DoesNotContain("@@x-xylem-untranslated", text, StringComparison.Ordinal);
            string language = locale.Split('_')[0];
            string[] own = Keys(text);
            string[] languages = language == locale || !files.TryGetValue(language, out string? file) ? [] : Keys(file);
            string[] expected = language == "en" ? [] : [.. keys.Where(key => !own.Contains(key) && !languages.Contains(key))];
            string source = Assert.Single(translations.Sources.Values, source =>
                source.Contains(".Parse(\"" + locale.Replace('_', '-') + "\"))", StringComparison.Ordinal)
            );
            string[] listed = Listed(source);
            Assert.True(
                expected.Length == 0
                    ? listed.Length == 0
                    : listed.SequenceEqual([string.Join(", ", expected.Select(static key => "\"" + key + "\""))]),
                locale + ": " + string.Join(" | ", listed)
            );
        }
    }

    /// <summary>
    /// A translation's format that reads the 24-hour setting is XYLEM022 when the base in the other assembly does not take it, and is
    /// written when it does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A library whose template writes a time with Hm (no 24-hour setting), and one whose template writes it with jm.
    ///
    /// Steps:
    /// - Run the generator on translations to ja that write the time with jm, against each library.
    ///
    /// Expected:
    /// - Against the first, one error XYLEM022 that says the base does not take the setting; against the second, no diagnostic, and
    ///   ja's class passes the setting to its format.
    /// </remarks>
    [Fact]
    public void Translations_ReadingTheHourSettingTheBaseLacks_IsXYLEM022()
    {
        Result fixedHours = Library(("lib_en.arb", Timed("en", "Hm")));
        Result settingHours = Library(("lib_en.arb", Timed("en", "jm")));

        Result misfit = Translations(fixedHours, ("../../Lib/l10n/lib_en.arb", Timed("en", "Hm")), ("tr_ja.arb", Timed("ja", "jm")));
        Result fit = Translations(settingHours, ("../../Lib/l10n/lib_en.arb", Timed("en", "jm")), ("tr_ja.arb", Timed("ja", "jm")));

        Diagnostic error = Assert.Single(misfit.GeneratorDiagnostics);
        Assert.Equal("XYLEM022", error.Id);
        Assert.Contains("the dictionary's base in another assembly does not take it", error.GetMessage(), StringComparison.Ordinal);
        Assert.Empty(fit.GeneratorDiagnostics);
        Assert.Empty(fit.CompilerErrors);
        Assert.Contains("use24HourFormat", fit.Sources["Lib.LibStrings.Ja.g.cs"], StringComparison.Ordinal);
    }

    /// <summary>
    /// Translations take the 24-hour setting when the base in the other assembly takes it, though neither the template nor any
    /// translation reads it: the base's constructor, not the files read here, decides.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A library whose template writes a time with Hm and whose ko writes it with jm, so that its base takes the setting.
    ///
    /// Steps:
    /// - Run the generator on translations to de that write the time with Hm; compile the result.
    ///
    /// Expected:
    /// - No diagnostic and no compiler error; de's class takes the setting and passes it to its base.
    /// </remarks>
    [Fact]
    public void Translations_OfABaseThatTakesTheHourSetting_TakeIt()
    {
        Result library = Library(("lib_en.arb", Timed("en", "Hm")), ("lib_ko.arb", Timed("ko", "jm")));

        Result translations = Translations(library, ("../../Lib/l10n/lib_en.arb", Timed("en", "Hm")), ("tr_de.arb", Timed("de", "Hm")));

        Assert.Empty(translations.GeneratorDiagnostics);
        Assert.Empty(translations.CompilerErrors);
        Assert.Contains("use24HourFormat", translations.Sources["Lib.LibStrings.De.g.cs"], StringComparison.Ordinal);
    }

    /// <summary>
    /// Two assemblies that give a dictionary one locale are XYLEM030 even when the app does not declare it, so that which assembly's
    /// locale is taken does not change when the app's declaration does (design §4.11, decided as question 5 of PR #1044).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template), ja, and fr; translations Demo.Tr with fr.
    ///
    /// Steps:
    /// - Run the generator on an app that references both and declares only ja.
    ///
    /// Expected:
    /// - One error XYLEM030 that names Demo.Lib, Demo.Tr, and the locale fr; the initializer adds only the library's ja.
    /// </remarks>
    [Fact]
    public void TwoAssemblies_GiveALocaleTheAppDoesNotDeclare_IsXYLEM030()
    {
        Result library = Library(
            ("lib_en.arb", Text("en", "Library")),
            ("lib_ja.arb", Text("ja", "ライブラリ")),
            ("lib_fr.arb", Text("fr", "Bibliothèque"))
        );
        Result translations = Translations(library, LibraryTemplate, ("tr_fr.arb", Text("fr", "Librairie")));

        Result app = App("[assembly: XylemUI.MessageLocales(\"ja\")]", [], library, translations);

        Diagnostic error = Assert.Single(app.GeneratorDiagnostics);
        Assert.Equal(
            "XYLEM030 The assemblies 'Demo.Lib' and 'Demo.Tr' give the dictionary 'Lib.LibStrings' the locale 'fr'; the app could not tell which to take",
            error.Id + " " + error.GetMessage()
        );
        Assert.Equal(["global::XylemUI.Generated.Demo_LibMessageBundles.Lib_LibStrings_Ja();"], Added(app));
    }

    /// <summary>
    /// A library's <c>[assembly: MessageLocales]</c> does nothing: only an app declares locales, and a library's tags are not read.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template) and ja, once with <c>[assembly: MessageLocales("fr", "not a
    ///   tag")]</c> and once without.
    ///
    /// Steps:
    /// - Run the generator on both; compile the results.
    ///
    /// Expected:
    /// - No diagnostic, no compiler error, and the same files with the same text: no XYLEM029, and no module initializer.
    /// </remarks>
    [Fact]
    public void Library_WithMessageLocales_DoesNothing()
    {
        (string, string)[] files = [("lib_en.arb", Text("en", "Library")), ("lib_ja.arb", Text("ja", "ライブラリ"))];

        Result declaring = Run(
            "Demo.Lib",
            OutputKind.DynamicallyLinkedLibrary,
            LibraryDeclaration + "\n[assembly: XylemUI.MessageLocales(\"fr\", \"not a tag\")]",
            LibraryProject,
            "Lib",
            files,
            []
        );
        Result plain = Library(files);

        Assert.Empty(declaring.GeneratorDiagnostics);
        Assert.Empty(declaring.CompilerErrors);
        Assert.Equal(plain.Sources, declaring.Sources);
        Assert.DoesNotContain("ModuleInitializer", declaring.Sources["XylemUI.MessageBundles.g.cs"], StringComparison.Ordinal);
    }

    /// <summary>
    /// An empty tag and a null one in <c>[assembly: MessageLocales]</c> are XYLEM029; a null array declares nothing and is no error.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template) and ja.
    ///
    /// Steps:
    /// - Run the generator on an app with <c>[assembly: MessageLocales("ja", "", null)]</c>; then on one with
    ///   <c>[assembly: MessageLocales(null)]</c>. Compile both.
    ///
    /// Expected:
    /// - The first: two errors XYLEM029, each naming the empty tag '', and the initializer adds ja. The second: no diagnostic, no
    ///   compiler error, and no file, as it declares nothing and has no dictionary.
    /// </remarks>
    [Fact]
    public void DeclaredLocale_EmptyOrNull_IsXYLEM029AndANullListDeclaresNothing()
    {
        Result library = Library(("lib_en.arb", Text("en", "Library")), ("lib_ja.arb", Text("ja", "ライブラリ")));

        Result tags = App("[assembly: XylemUI.MessageLocales(\"ja\", \"\", null)]", [], library);
        Result none = App("[assembly: XylemUI.MessageLocales(null)]", [], library);

        Assert.Equal(2, tags.GeneratorDiagnostics.Length);
        Assert.All(tags.GeneratorDiagnostics, static d =>
        {
            Assert.Equal("XYLEM029", d.Id);
            Assert.Contains("the locale ''", d.GetMessage(), StringComparison.Ordinal);
        });
        Assert.Equal(["global::XylemUI.Generated.Demo_LibMessageBundles.Lib_LibStrings_Ja();"], Added(tags));
        Assert.Empty(none.GeneratorDiagnostics);
        Assert.Empty(none.CompilerErrors);
        Assert.Empty(none.Sources);
    }

    /// <summary>
    /// Translations of a dictionary of their own assembly, of one whose assembly gives no well-formed template, or in a project whose
    /// folder is not known, are XYLEM028, and nothing is written.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A library whose class Lib.LibStrings has the generator's mark and constructor but no <c>[assembly: Messages]</c> gives its
    ///   template; the library Demo.Lib with LibStrings of en (the template).
    ///
    /// Steps:
    /// - Run the generator on translations of the first library's LibStrings; on an assembly that declares its own LibStrings and
    ///   translates it; and on translations of Demo.Lib's LibStrings with no project folder.
    ///
    /// Expected:
    /// - Each gives one error XYLEM028 whose message names its condition, and no file.
    /// </remarks>
    [Fact]
    public void Translations_OfAnUnreadableBaseOrWithNoProjectFolder_IsXYLEM028()
    {
        const string Attribute =
            "[assembly: XylemUI.MessageTranslations(typeof(Lib.LibStrings), Directory = \"l10n\", TemplateDirectory = \"../Lib/l10n\")]";
        Result untemplated = Run(
            "Demo.Lib",
            OutputKind.DynamicallyLinkedLibrary,
            "namespace Lib { [System.CodeDom.Compiler.GeneratedCode(\"XylemUI.Generators\", \"1\")] public abstract class LibStrings { protected LibStrings(XylemUI.LocaleData tables) { } } }",
            LibraryProject,
            "Lib",
            [],
            []
        );
        Result library = Library(("lib_en.arb", Text("en", "Library")));

        Result noTemplate = Translations(untemplated, LibraryTemplate, ("tr_zh.arb", Text("zh", "库")));
        Result own = Run(
            "Demo.Tr",
            OutputKind.DynamicallyLinkedLibrary,
            "[assembly: XylemUI.Messages(\"Lib.LibStrings\", Template = \"en\", Directory = \"l10n\")]\n" + Attribute,
            TranslationsProject,
            "Tr",
            [("tr_en.arb", Text("en", "Library")), LibraryTemplate],
            []
        );
        Result noFolder = Run(
            "Demo.Tr",
            OutputKind.DynamicallyLinkedLibrary,
            Attribute,
            null,
            "Tr",
            [LibraryTemplate, ("tr_zh.arb", Text("zh", "库"))],
            [library.Compilation.ToMetadataReference()]
        );

        AssertError("XYLEM028", "names a dictionary whose assembly gives it no well-formed Template", noTemplate);
        Assert.Contains(own.GeneratorDiagnostics, static d =>
            d.Id == "XYLEM028"
            && d.GetMessage().Contains("names no base class of a message dictionary that another assembly declares", StringComparison.Ordinal)
        );
        AssertError("XYLEM028", "the project's folder (build_property.ProjectDir) is not known", noFolder);
    }

    /// <summary>
    /// Two dictionaries whose full names and locale give the same method name (A.B with C, and A with B_C) get two methods: the later
    /// takes the suffix _2, the attributes name each, and an app calls both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with the dictionaries Lib.B.C (in l10n/one) and Lib.B_C (in l10n/two), each of en (the template) and ja.
    ///
    /// Steps:
    /// - Run the generator on the library and on an app that references it and declares ja; compile both.
    ///
    /// Expected:
    /// - No diagnostic and no compiler error. The library names Lib_B_C_Ja for Lib.B.C and Lib_B_C_Ja_2 for Lib.B_C; the app calls
    ///   both.
    /// </remarks>
    [Fact]
    public void MethodNames_ThatWouldBeTheSame_TakeASuffix()
    {
        const string Declarations =
            "[assembly: XylemUI.Messages(\"Lib.B.C\", Template = \"en\", Directory = \"l10n/one\")]\n"
            + "[assembly: XylemUI.Messages(\"Lib.B_C\", Template = \"en\", Directory = \"l10n/two\")]";
        Result library = Run(
            "Demo.Lib",
            OutputKind.DynamicallyLinkedLibrary,
            Declarations,
            LibraryProject,
            "Lib",
            [
                ("one/c_en.arb", Text("en", "One")),
                ("one/c_ja.arb", Text("ja", "一")),
                ("two/c_en.arb", Text("en", "Two")),
                ("two/c_ja.arb", Text("ja", "二")),
            ],
            []
        );

        Result app = App("[assembly: XylemUI.MessageLocales(\"ja\")]", [], library);

        Assert.Empty(library.GeneratorDiagnostics);
        Assert.Empty(library.CompilerErrors);
        string source = library.Sources["XylemUI.MessageBundles.g.cs"];
        Assert.Contains(
            "(typeof(global::Lib.B.C), \"ja\", typeof(global::XylemUI.Generated.Demo_LibMessageBundles), \"Lib_B_C_Ja\")",
            source,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "(typeof(global::Lib.B_C), \"ja\", typeof(global::XylemUI.Generated.Demo_LibMessageBundles), \"Lib_B_C_Ja_2\")",
            source,
            StringComparison.Ordinal
        );
        Assert.Empty(app.GeneratorDiagnostics);
        Assert.Empty(app.CompilerErrors);
        Assert.Equal(
            ["global::XylemUI.Generated.Demo_LibMessageBundles.Lib_B_C_Ja();", "global::XylemUI.Generated.Demo_LibMessageBundles.Lib_B_C_Ja_2();"],
            Added(app).Order(StringComparer.Ordinal)
        );
    }

    /// <summary>
    /// An edit of the app that does not touch what the generator reads leaves its steps cached: the locales read from the referenced
    /// assemblies compare equal from one run to the next.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library Demo.Lib with LibStrings of en (the template), ja, and fr; an app that references it and declares ja.
    ///
    /// Steps:
    /// - Run the generator on the app with the steps tracked; add a syntax tree with an unrelated class; run it again.
    ///
    /// Expected:
    /// - The first run's initializer calls Lib_LibStrings_Ja. The second run's output steps are <c>Cached</c> or <c>Unchanged</c>,
    ///   not <c>Modified</c> or <c>New</c>.
    /// </remarks>
    [Fact]
    public void UnrelatedEdit_ToAnAppThatAddsReferencedLocales_DoesNotWriteItAgain()
    {
        Result library = Library(
            ("lib_en.arb", Text("en", "Library")),
            ("lib_ja.arb", Text("ja", "ライブラリ")),
            ("lib_fr.arb", Text("fr", "Bibliothèque"))
        );
        CSharpCompilation compilation = Compile(
            "Demo.App",
            OutputKind.ConsoleApplication,
            "[assembly: XylemUI.MessageLocales(\"ja\")]\n" + Main,
            [library.Compilation.ToMetadataReference()]
        );
        GeneratorDriver driver = Driver(Project, "Demo", [], track: true);
        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        string first = Assert.Single(driver.GetRunResult().GeneratedTrees).GetText(TestContext.Current.CancellationToken).ToString();
        Assert.Contains("global::XylemUI.Generated.Demo_LibMessageBundles.Lib_LibStrings_Ja();", first, StringComparison.Ordinal);
        CSharpCompilation edited = compilation.AddSyntaxTrees(
            CSharpSyntaxTree.ParseText("public sealed class Unrelated;", Options, cancellationToken: TestContext.Current.CancellationToken)
        );

        driver = driver.RunGenerators(edited, TestContext.Current.CancellationToken);

        GeneratorRunResult run = Assert.Single(driver.GetRunResult().Results);
        IncrementalStepRunReason[] reasons =
        [
            .. run.TrackedOutputSteps.SelectMany(static step => step.Value).SelectMany(static step => step.Outputs).Select(static o => o.Reason),
        ];
        Assert.NotEmpty(reasons);
        Assert.All(reasons, static reason =>
            Assert.True(reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged, reason.ToString())
        );
    }

    /// <summary>
    /// A second run after an edit above an assembly's attribute of the messages, which moves it and changes nothing the output
    /// says, gives the output from the cache: what the output reads holds no place in the source.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each row, with the generator's steps tracked: the library Demo.Lib with <c>[assembly: Messages]</c> of LibStrings of
    ///   en (the template) and ja; translations Demo.Tr with <c>[assembly: MessageTranslations]</c> of LibStrings, of en and zh;
    ///   the app Demo.App with <c>[assembly: MessageLocales("ja")]</c> that references the library of en and ja.
    ///
    /// Steps:
    /// - Run the generator; put a comment line above the attribute; run it again.
    ///
    /// Expected:
    /// - The first run reports nothing. The second run's output steps are <c>Cached</c> or <c>Unchanged</c>, not
    ///   <c>Modified</c> or <c>New</c>.
    /// </remarks>
    /// <param name="attribute">The attribute's name.</param>
    [Theory]
    [InlineData("Messages")]
    [InlineData("MessageTranslations")]
    [InlineData("MessageLocales")]
    public void EditAboveTheAttribute_DoesNotWriteItAgain(string attribute)
    {
        (string Name, string Text)[] english = [("lib_en.arb", Text("en", "Library"))];
        (string Name, string Text)[] both = [.. english, ("lib_ja.arb", Text("ja", "ライブラリ"))];
        (string Source, CSharpCompilation Compilation, GeneratorDriver Driver) setup = attribute switch
        {
            "Messages" => (
                LibraryDeclaration,
                Compile("Demo.Lib", OutputKind.DynamicallyLinkedLibrary, LibraryDeclaration, []),
                Driver(LibraryProject, "Lib", both, track: true)
            ),
            "MessageTranslations" => (
                Translated,
                Compile("Demo.Tr", OutputKind.DynamicallyLinkedLibrary, Translated, [Library(english).Compilation.ToMetadataReference()]),
                Driver(TranslationsProject, "Tr", [("tr_en.arb", Text("en", "Library")), ("tr_zh.arb", Text("zh", "库"))], track: true)
            ),
            _ => (
                Locales,
                Compile("Demo.App", OutputKind.ConsoleApplication, Locales, [Library(both).Compilation.ToMetadataReference()]),
                Driver(Project, "Demo", [], track: true)
            ),
        };
        GeneratorDriver driver = setup.Driver.RunGenerators(setup.Compilation, TestContext.Current.CancellationToken);
        Assert.Empty(driver.GetRunResult().Diagnostics);
        CSharpCompilation edited = setup.Compilation.ReplaceSyntaxTree(
            Assert.Single(setup.Compilation.SyntaxTrees),
            CSharpSyntaxTree.ParseText("// A comment.\n" + setup.Source, Options, cancellationToken: TestContext.Current.CancellationToken)
        );

        driver = driver.RunGenerators(edited, TestContext.Current.CancellationToken);

        GeneratorRunResult run = Assert.Single(driver.GetRunResult().Results);
        IncrementalStepRunReason[] reasons =
        [
            .. run.TrackedOutputSteps.SelectMany(static step => step.Value).SelectMany(static step => step.Outputs).Select(static o => o.Reason),
        ];
        Assert.NotEmpty(reasons);
        Assert.All(reasons, static reason =>
            Assert.True(reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged, reason.ToString())
        );
    }

    // An ARB file of the locale with only a title.
    private static string Text(string locale, string title) => "{ \"@@locale\": \"" + locale + "\", \"title\": \"" + title + "\" }";

    // An ARB file of the locale with a size, written in the format given, or in the template's when null.
    private static string Sized(string locale, string size, string? format) =>
        "{ \"@@locale\": \""
        + locale
        + "\", \"title\": \"Library\", \"size\": \""
        + size
        + "\""
        + (format is null ? string.Empty : ", \"@size\": { \"placeholders\": { \"bytes\": { \"type\": \"int\", \"format\": \"" + format + "\" } } }")
        + " }";

    // An ARB file of the locale with a time written with the skeleton.
    private static string Timed(string locale, string skeleton) =>
        "{ \"@@locale\": \""
        + locale
        + "\", \"time\": \"Now {t}\", \"@time\": { \"placeholders\": { \"t\": { \"type\": \"TimeOnly\", \"format\": \""
        + skeleton
        + "\" } } } }";

    // The library Demo.Lib, of the root namespace Lib, with LibStrings of the files, which it reads with no diagnostic.
    private static Result Library(params (string Name, string Text)[] files)
    {
        Result result = Run("Demo.Lib", OutputKind.DynamicallyLinkedLibrary, LibraryDeclaration, LibraryProject, "Lib", files, []);
        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        return result;
    }

    // The translations Demo.Tr of LibStrings in the folder l10n against the library's template in ../Lib/l10n.
    private static Result Translations(Result library, params (string Name, string Text)[] files) =>
        Translations(
            "[assembly: XylemUI.MessageTranslations(typeof(Lib.LibStrings), Directory = \"l10n\", TemplateDirectory = \"../Lib/l10n\")]",
            library,
            files
        );

    private static Result Translations(string source, Result library, params (string Name, string Text)[] files) =>
        Run("Demo.Tr", OutputKind.DynamicallyLinkedLibrary, source, TranslationsProject, "Tr", files, [library.Compilation.ToMetadataReference()]);

    // The app Demo.App, an executable of the root namespace Demo, that references the assemblies.
    private static Result App(string source, (string Name, string Text)[] files, params Result[] references) =>
        Run(
            "Demo.App",
            OutputKind.ConsoleApplication,
            source + "\n" + Main,
            Project,
            "Demo",
            files,
            [.. references.Select(static r => r.Compilation.ToMetadataReference())]
        );

    // The keys of each list of untranslated keys a source writes, as the list's initializer writes them.
    private static string[] Listed(string source) =>
        [.. source.Split("Value = new(new string[] { ").Skip(1).Select(static part => part.Split(" });")[0])];

    // The keys of the messages of an ARB file, in its order.
    private static string[] Keys(string arb)
    {
        using JsonDocument document = JsonDocument.Parse(arb);
        return [.. document.RootElement.EnumerateObject().Select(static p => p.Name).Where(static name => !name.StartsWith('@'))];
    }

    // The folder of the repository, which holds XylemUI.slnx.
    private static string RepositoryRoot()
    {
        for (DirectoryInfo? at = new(AppContext.BaseDirectory); at is not null; at = at.Parent)
        {
            if (File.Exists(Path.Combine(at.FullName, "XylemUI.slnx")))
            {
                return at.FullName;
            }
        }

        throw new InvalidOperationException("No XylemUI.slnx above " + AppContext.BaseDirectory + ".");
    }

    // The lines of the app's module initializer.
    private static string[] Added(Result app)
    {
        string source = app.Sources["XylemUI.MessageBundles.g.cs"];
        string body = source.Split("AddDeclared()\n        {\n")[1].Split("\n        }")[0];
        return [.. body.Split('\n').Select(static line => line.Trim())];
    }
}
