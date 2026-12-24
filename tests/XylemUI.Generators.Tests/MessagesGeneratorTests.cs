using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace XylemUI.Generators.Tests;

// The message generator (row LC3's first pull request, design §4.11, "メッセージの辞書"), run through the compiler's API on an
// attribute and ARB files written here. What the generated dictionary does in a running app is checked in XylemUI.Core.Tests
// (MessagesTests), whose project generates one from its own ARB files.
public sealed partial class MessagesGeneratorTests
{
    private const string Declaration = "[assembly: XylemUI.Messages(\"AppStrings\", Template = \"en\", Directory = \"l10n\")]";

    private const string English = """
        {
          "title": "Settings",
          "greeting": "Hello, {name}!",
          "@greeting": { "placeholders": { "name": { "type": "String" } } }
        }
        """;

    private const string Japanese = """
        {
          "title": "設定",
          "greeting": "こんにちは、{name} さん"
        }
        """;

    // One language version for the sources here and the generated ones: a compilation refuses trees of two.
    private static readonly CSharpParseOptions Options = new(LanguageVersion.Preview);

    // The project's folder the tests give the generator; the files are not read from the disk.
    private static readonly string Project = Path.Combine(Path.GetTempPath(), "xylemui-messages", "App");

    private static readonly string[] OutsideMethods = ["Select", "SelectOrdinal", "Of"];

    /// <summary>
    /// A dictionary of a template and a translation gets an abstract base whose members return the template's texts, a class of the
    /// template that overrides nothing, and a class of the translation that overrides what it translates, each in a file named by the
    /// namespace, the class, and the locale; the code compiles.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <c>[assembly: Messages("AppStrings", Template = "en", Directory = "l10n")]</c> in a project whose root namespace is Demo;
    ///   <c>l10n/app_en.arb</c> with a title and a greeting of a string, and <c>l10n/app_ja.arb</c> that translates both.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No diagnostic from the generator or the compiler. The files Demo.AppStrings.g.cs, Demo.AppStrings.En.g.cs, and
    ///   Demo.AppStrings.Ja.g.cs, and XylemUI.MessageBundles.g.cs, which names the locale ja for the apps (the project is a library;
    ///   its content is checked by <see cref="Library_NamesItsLocalesForTheApps"/>). The base is <c>public abstract partial class AppStrings</c> with the GeneratedCode attribute, a
    ///   protected constructor of the tables, the virtual property <c>Title</c> of the template's text, and the two virtual forms of
    ///   <c>Greeting</c>, the writer's first; the classes of en and ja are public and not sealed, with a protected constructor of the
    ///   tables (also internal for en, the template, which the base makes); the class of ja overrides both messages.
    /// </remarks>
    [Fact]
    public void Dictionary_OfATemplateAndATranslation_WritesABaseAndAClassForEachLocale()
    {
        Result result = Run(Declaration, ("app_en.arb", English), ("app_ja.arb", Japanese));

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        Assert.Equal(
            ["Demo.AppStrings.En.g.cs", "Demo.AppStrings.Ja.g.cs", "Demo.AppStrings.g.cs", "XylemUI.MessageBundles.g.cs"],
            result.Sources.Keys.Order(StringComparer.Ordinal)
        );
        string source = result.Sources["Demo.AppStrings.g.cs"];
        Assert.Contains("namespace Demo;", source, StringComparison.Ordinal);
        Assert.Contains(
            "[global::System.CodeDom.Compiler.GeneratedCode(\"XylemUI.Generators\", \"1\")]\npublic abstract partial class AppStrings",
            source,
            StringComparison.Ordinal
        );
        Assert.Contains("protected AppStrings(global::XylemUI.LocaleData tables)", source, StringComparison.Ordinal);
        Assert.Contains("public virtual string Title => \"Settings\";", source, StringComparison.Ordinal);
        Assert.Contains("public virtual string Greeting(string name)", source, StringComparison.Ordinal);
        Assert.Contains("public virtual void Greeting(ref global::XylemUI.NodeTextWriter writer, string name)", source, StringComparison.Ordinal);
        Assert.Equal(
            "public partial class AppStringsEn : AppStrings; protected internal AppStringsEn(global::XylemUI.LocaleData tables) : base(tables)",
            Shape(result.Sources["Demo.AppStrings.En.g.cs"], "AppStringsEn")
        );
        string ja = result.Sources["Demo.AppStrings.Ja.g.cs"];
        Assert.Equal(
            "public partial class AppStringsJa : AppStrings; protected AppStringsJa(global::XylemUI.LocaleData tables) : base(tables)",
            Shape(ja, "AppStringsJa")
        );
        Assert.Contains("public override string Title => \"設定\";", ja, StringComparison.Ordinal);
        Assert.Contains("public override string Greeting(string name)", ja, StringComparison.Ordinal);
        Assert.Contains("public override void Greeting(ref global::XylemUI.NodeTextWriter writer, string name)", ja, StringComparison.Ordinal);
    }

    /// <summary>
    /// The namespace is the part of the attribute's name before its last dot, or else the project's root namespace, or else none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The files of the first test.
    ///
    /// Steps:
    /// - Run the generator with the row's name and root namespace; compile the result.
    ///
    /// Expected:
    /// - The base's file is the row's, and holds the row's namespace line, or none; no diagnostic.
    /// </remarks>
    /// <param name="name">The attribute's name.</param>
    /// <param name="rootNamespace">The project's root namespace, or <see langword="null"/>.</param>
    /// <param name="file">The base's file.</param>
    /// <param name="line">The namespace line, or empty for none.</param>
    [Theory]
    [InlineData("MyApp.Strings.AppStrings", "Demo", "MyApp.Strings.AppStrings.g.cs", "namespace MyApp.Strings;")]
    [InlineData("AppStrings", "Demo", "Demo.AppStrings.g.cs", "namespace Demo;")]
    [InlineData("AppStrings", null, "AppStrings.g.cs", "")]
    public void Namespace_IsTheNamesOrTheRootNamespace(string name, string? rootNamespace, string file, string line)
    {
        string declaration = "[assembly: XylemUI.Messages(\"" + name + "\", Template = \"en\", Directory = \"l10n\")]";

        Result result = Run(declaration, Project, rootNamespace, ("app_en.arb", English));

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string source = result.Sources[file];
        if (line.Length == 0)
        {
            Assert.DoesNotContain("namespace", source, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains(line, source, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// An assembly with no attribute gets nothing, whatever ARB files it has; one with two attributes gets two dictionaries, each
    /// from its own folder.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - ARB files in l10n and in other/strings.
    ///
    /// Steps:
    /// - Run the generator with no attribute; then with one for AppStrings in l10n and one for OtherStrings in other/strings.
    ///
    /// Expected:
    /// - No file and no diagnostic; then the files of both, with no diagnostic, and OtherStrings has only the title of its folder.
    /// </remarks>
    [Fact]
    public void Attributes_EachDeclaresOneDictionary()
    {
        const string Other = """{ "@@locale": "en", "title": "Other" }""";
        Result none = Run("public static class Nothing;", ("app_en.arb", English), ("../other/strings/other_en.arb", Other));
        Result two = Run(
            Declaration + "\n[assembly: XylemUI.Messages(\"OtherStrings\", Template = \"en\", Directory = \"other/strings\")]",
            ("app_en.arb", English),
            ("../other/strings/other_en.arb", Other)
        );

        Assert.Empty(none.GeneratorDiagnostics);
        Assert.Empty(none.Sources);
        Assert.Empty(two.GeneratorDiagnostics);
        Assert.Empty(two.CompilerErrors);
        Assert.Contains("Demo.AppStrings.g.cs", two.Sources.Keys);
        Assert.Contains("public virtual string Title => \"Other\";", two.Sources["Demo.OtherStrings.g.cs"], StringComparison.Ordinal);
        Assert.DoesNotContain("Greeting", two.Sources["Demo.OtherStrings.g.cs"], StringComparison.Ordinal);
    }

    /// <summary>
    /// The generator reads a tag as XylemUI.Core's <c>Locale.TryParse</c> does (design §4.11, "生成器の中でタグを読む").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tags of each shape <c>Locale.Parse</c> knows: case, deprecated codes, extended languages, grandfathered and redundant tags
    ///   with and without extensions, variants, extensions, private use, and malformed ones.
    ///
    /// Steps:
    /// - Read each with the generator's reader and with <c>Locale.TryParse</c>.
    ///
    /// Expected:
    /// - The same tag, or both refuse it.
    /// </remarks>
    /// <param name="tag">The tag.</param>
    [Theory]
    [InlineData("en")]
    [InlineData("EN-us")]
    [InlineData("zh-hant-tw")]
    [InlineData("iw")]
    [InlineData("in-ID")]
    [InlineData("my-BU")]
    [InlineData("zh-yue")]
    [InlineData("zh-min")]
    [InlineData("zh-abc")]
    [InlineData("zh-min-nan")]
    [InlineData("i-klingon")]
    [InlineData("art-lojban")]
    [InlineData("sgn-BR")]
    [InlineData("sgn-BR-u-nu-latn")]
    [InlineData("sgn-BR-u")]
    [InlineData("en-GB-oed")]
    [InlineData("cel-gaulish")]
    [InlineData("i-default")]
    [InlineData("ca-ES-valencia")]
    [InlineData("de-CH-1901")]
    [InlineData("en-US-u-ca-gregory-x-mine")]
    [InlineData("en-US-u")]
    [InlineData("en-x-a")]
    [InlineData("x-foo")]
    [InlineData("es-419")]
    [InlineData("und")]
    [InlineData("ja_JP")]
    [InlineData("ja-")]
    [InlineData("-ja")]
    [InlineData("abcdefghi")]
    [InlineData("a")]
    [InlineData("1a")]
    public void LocaleTag_ReadsAsLocaleParse(string tag)
    {
        string? core = Locale.TryParse(tag, out Locale locale) ? locale.ToLanguageTag() : null;

        Assert.Equal(core, LocaleTag.TryParse(tag)?.Tag);
    }

    /// <summary>
    /// The generator's likely scripts are XylemUI.Core's, and its locale table is the tags and the names of <c>CldrLocales</c>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tables tools/CldrTableGen wrote for both.
    ///
    /// Steps:
    /// - For each entry of <c>CldrLocales.All</c>, each key of the likely scripts, and a few more tags, fill in the likely script with
    ///   the generator and with <c>Locale.WithLikelyScript</c>; compare the table's tags with the entries', and look up each name as a
    ///   property of <c>CldrLocales</c>.
    ///
    /// Expected:
    /// - The same tags; the table's tags are the entries' in their order, and each name is the property of its entry.
    /// </remarks>
    [Fact]
    public void Tables_AreCores()
    {
        string[] more = ["zh-TW", "zh-Zzzz-HK", "sr-ME", "en-AU", "tlh", "und", "und-TW", "pt-BR"];
        foreach (string tag in CldrLocaleTable.LikelyKeys.Concat(CldrLocaleTable.Tags).Concat(more))
        {
            string core = Locale.Parse(tag).WithLikelyScript().ToLanguageTag();
            Assert.Equal(core, CldrLocaleMap.WithLikelyScript(LocaleTag.TryParse(tag)!).Tag);
        }

        Assert.Equal(CldrLocales.All.Select(static t => t.Locale.ToLanguageTag()), CldrLocaleTable.Tags);
        for (int i = 0; i < CldrLocaleTable.Names.Length; i++)
        {
            object? tables = typeof(CldrLocales).GetProperty(CldrLocaleTable.Names[i])?.GetValue(null);
            Assert.Same(CldrLocales.All[i], tables);
        }
    }

    /// <summary>
    /// The entry a locale is put on is the one <c>Localization.Resolve</c> returns for it alone against every entry, when that one
    /// has its language; with no entry of its language, none (design §4.11, "ARB のロケールと CldrLocales").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Every entry's tag, and tags CLDR does not have: zh-TW, zh-HK, zh-Hant-TW, sr-ME, en-RU, pt-MZ, es-AR, tlh, xx-YY.
    ///
    /// Steps:
    /// - Put each on an entry; resolve it against the entries' locales.
    ///
    /// Expected:
    /// - The entry is the resolved one when its language is the tag's, and none otherwise; zh-TW is on zh-Hant and tlh on none.
    /// </remarks>
    [Fact]
    public void Map_ChoosesTheEntryResolveDoes()
    {
        Locale[] entries = [.. CldrLocales.All.Select(static t => t.Locale)];
        string[] more = ["zh-TW", "zh-HK", "zh-Hant-TW", "sr-ME", "en-RU", "pt-MZ", "es-AR", "tlh", "xx-YY"];
        foreach (string tag in CldrLocaleTable.Tags.Concat(more))
        {
            Locale locale = Locale.Parse(tag);
            Locale resolved = Localization.Resolve([locale], entries);
            int expected = resolved.Language == locale.Language ? Array.IndexOf(entries, resolved) : -1;
            Assert.Equal(expected, CldrLocaleMap.Map(LocaleTag.TryParse(tag)!));
        }

        Assert.Equal("zh-Hant", CldrLocaleTable.Tags[CldrLocaleMap.Map(LocaleTag.TryParse("zh-TW")!)]);
        Assert.Equal(-1, CldrLocaleMap.Map(LocaleTag.TryParse("tlh")!));
    }

    /// <summary>
    /// A file's locale is its <c>@@locale</c>, read with <c>_</c> as <c>-</c>, or else the end of its name after the first underscore
    /// whose rest is a tag of a language CLDR knows; deprecated codes are replaced in both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The template app_en.arb, and the row's file with the row's <c>@@locale</c> or none, and app_zh.arb for a locale of zh.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - No diagnostic, and the class's file of the row.
    /// </remarks>
    /// <param name="file">The file's name.</param>
    /// <param name="attribute">Its <c>@@locale</c>, or <see langword="null"/>.</param>
    /// <param name="expected">The file of its class.</param>
    [Theory]
    [InlineData("app_ja.arb", null, "Demo.AppStrings.Ja.g.cs")]
    [InlineData("my_strings_ja.arb", null, "Demo.AppStrings.Ja.g.cs")]
    [InlineData("app_zh_TW.arb", null, "Demo.AppStrings.ZhTW.g.cs")]
    [InlineData("app_zh_Hant.arb", null, "Demo.AppStrings.ZhHant.g.cs")]
    [InlineData("app_iw.arb", null, "Demo.AppStrings.He.g.cs")]
    [InlineData("strings.arb", "zh_Hant", "Demo.AppStrings.ZhHant.g.cs")]
    [InlineData("app_ja.arb", "ja-JP", null)]
    public void FileLocale_IsTheAttributeOrTheNamesEnd(string file, string? attribute, string? expected)
    {
        string text = attribute is null ? """{ "title": "x" }""" : "{ \"@@locale\": \"" + attribute + "\", \"title\": \"x\" }";
        Result result = Run(Declaration, ("app_en.arb", """{ "title": "Settings" }"""), (file, text), ("app_zh.arb", """{ "title": "设置" }"""));

        if (expected is null)
        {
            // A name's locale and an @@locale that differ.
            Assert.Equal("XYLEM013", Assert.Single(result.GeneratorDiagnostics).Id);
            return;
        }

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        Assert.Contains(expected, result.Sources.Keys);
    }

    /// <summary>
    /// The supported locales are the files' locales on entries of <c>CldrLocales</c>, the template's first: an entry of another tag
    /// keeps the file's tag, and a locale no entry has takes the root's tables with the warning XYLEM027.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The files of en (the template), ja, zh, zh-TW, en-RU, iw, and tlh, each with the title.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - One diagnostic, XYLEM027 for tlh, a warning. The list is En, En under en-RU, He, Ja, the root under tlh, Zh, and ZhHant under
    ///   zh-TW, in that order; the code compiles.
    /// </remarks>
    [Fact]
    public void SupportedLocales_PutTheFilesOnCldrLocales()
    {
        Result result = Run(
            Declaration,
            ("app_en.arb", """{ "title": "Settings" }"""),
            ("app_ja.arb", """{ "title": "設定" }"""),
            ("app_zh.arb", """{ "title": "设置" }"""),
            ("app_zh_TW.arb", """{ "title": "設定" }"""),
            ("app_en_RU.arb", """{ "title": "Settings" }"""),
            ("app_iw.arb", """{ "title": "הגדרות" }"""),
            ("app_tlh.arb", """{ "@@locale": "tlh", "title": "Settings" }""")
        );

        Diagnostic warning = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal(("XYLEM027", DiagnosticSeverity.Warning), (warning.Id, warning.Severity));
        Assert.Empty(result.CompilerErrors);
        string[] entries =
        [
            "global::XylemUI.CldrLocales.En,",
            "global::XylemUI.CldrLocales.En.WithLocale(global::XylemUI.Locale.Parse(\"en-RU\")),",
            "global::XylemUI.CldrLocales.He,",
            "global::XylemUI.CldrLocales.Ja,",
            "global::XylemUI.LocaleData.Root.WithLocale(global::XylemUI.Locale.Parse(\"tlh\")),",
            "global::XylemUI.CldrLocales.Zh,",
            "global::XylemUI.CldrLocales.ZhHant.WithLocale(global::XylemUI.Locale.Parse(\"zh-TW\")),",
        ];
        string expected = string.Concat(entries.Select(static e => "                " + e + "\n"));
        Assert.Contains(expected, result.Sources["Demo.AppStrings.g.cs"], StringComparison.Ordinal);
    }

    /// <summary>
    /// The text of a message is read with ICU's apostrophe rule (design §4.11, "エスケープ"): a pair is one apostrophe, a single one
    /// quotes only before a curly brace (no plural is read, so <c>'#</c> is two characters), a vertical bar does not start a quote,
    /// any other apostrophe is itself, and a quote that is not closed is an error.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read the row's text, and, when it does not end with an apostrophe, the text of a select's message.
    ///
    /// Expected:
    /// - The row's characters; an error for the unclosed quote.
    /// </remarks>
    /// <param name="text">The message's text.</param>
    /// <param name="expected">The characters, or <see langword="null"/> for an error.</param>
    [Theory]
    [InlineData("don''t", "don't")]
    [InlineData("don't", "don't")]
    [InlineData("'{name}'", "{name}")]
    [InlineData("'}'", "}")]
    [InlineData("'{a''b}' c", "{a'b} c")]
    [InlineData("'#'", "'#'")]
    [InlineData("a'|b", "a'|b")]
    [InlineData("end'", "end'")]
    [InlineData("''''", "''")]
    [InlineData("'{abc", null)]
    public void Apostrophes_FollowIcu(string text, string? expected)
    {
        if (expected is null)
        {
            MessageSyntaxException error = Assert.Throws<MessageSyntaxException>(() => MessagePattern.Parse(text));
            Assert.Equal((MessageError.Syntax, 0), (error.Kind, error.Position));
            return;
        }

        Assert.Equal(expected, Assert.IsType<TextPart>(Assert.Single(MessagePattern.Parse(text))).Text);
        if (text.EndsWith('\''))
        {
            // Before the brace that closes a select's message, the apostrophe would quote the brace, as ICU reads it.
            return;
        }

        SelectPart select = Assert.IsType<SelectPart>(Assert.Single(MessagePattern.Parse("{g, select, other {" + text + "}}")));
        Assert.Equal(expected, Assert.IsType<TextPart>(Assert.Single(Assert.Single(select.Cases).Message)).Text);
    }

    /// <summary>
    /// A placeholder whose name is a keyword, or the name of the writer or of the string's handler, still compiles: the keyword gets
    /// an @, and the generated names move aside.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message has the placeholders class, writer, and text, all strings.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No diagnostic; the writer form is <c>Line(ref global::XylemUI.NodeTextWriter writer1, string @class, string writer, string
    ///   text)</c>.
    /// </remarks>
    [Fact]
    public void Placeholders_NamedLikeGeneratedNames_Compile()
    {
        const string Template = """
            {
              "line": "{class} {writer} {text}",
              "@line": { "placeholders": { "class": { "type": "String" }, "writer": { "type": "String" }, "text": { "type": "String" } } }
            }
            """;

        Result result = Run(Declaration, ("app_en.arb", Template));

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        Assert.Contains(
            "public virtual void Line(ref global::XylemUI.NodeTextWriter writer1, string @class, string writer, string text)",
            result.Sources["Demo.AppStrings.g.cs"],
            StringComparison.Ordinal
        );
    }

    /// <summary>
    /// XYLEM012: an ARB file that cannot be read stops its dictionary, with the place of the first error: JSON that is malformed, a
    /// key given twice, a message that is not a string, metadata or placeholders of the wrong shape, a type that is not a string, and
    /// an <c>@@x-xylem-untranslated</c> or an <c>@@locale</c> that is not of strings, and the fields of a placeholder's format in a
    /// shape Flutter refuses.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template app_en.arb, and the row's text as app_ja.arb. The last five rows give a placeholder a format that is not a
    ///   string, optionalParameters that are not an object or hold an object, and an isCustomDateFormat that is neither true nor
    ///   false, as a number or as a string.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - One error XYLEM012, in app_ja.arb, at the row's line and column (both from 0), and no file written.
    /// </remarks>
    /// <param name="text">The text of app_ja.arb.</param>
    /// <param name="line">The error's line.</param>
    /// <param name="column">The error's column.</param>
    [Theory]
    [InlineData("{\n  \"title\": \"a\",\n  \"x\" 1\n}", 2, 6)]
    [InlineData("{ \"title\": \"a\", \"title\": \"b\" }", 0, 16)]
    [InlineData("{ \"title\": 1 }", 0, 11)]
    [InlineData("{ \"title\": \"a\" } x", 0, 17)]
    [InlineData("{ \"title\": \"a\\q\" }", 0, 13)]
    [InlineData("{ \"title\": \"a\", \"@title\": [] }", 0, 26)]
    [InlineData("{ \"title\": \"a\", \"@title\": { \"placeholders\": [] } }", 0, 44)]
    [InlineData("{ \"title\": \"a\", \"@title\": { \"placeholders\": { \"n\": 1 } } }", 0, 51)]
    [InlineData("{ \"title\": \"a\", \"@title\": { \"placeholders\": { \"n\": { \"type\": 1 } } } }", 0, 61)]
    [InlineData("{ \"@@x-xylem-untranslated\": \"title\" }", 0, 28)]
    [InlineData("{ \"@@x-xylem-untranslated\": [\"title\", 2] }", 0, 38)]
    [InlineData("{ \"@@locale\": 1 }", 0, 14)]
    [InlineData("[]", 0, 0)]
    [InlineData("{ \"title\": \"a\", \"@title\": { \"placeholders\": { \"n\": { \"format\": 1 } } } }", 0, 63)]
    [InlineData("{ \"title\": \"a\", \"@title\": { \"placeholders\": { \"n\": { \"optionalParameters\": 1 } } } }", 0, 75)]
    [InlineData("{ \"title\": \"a\", \"@title\": { \"placeholders\": { \"n\": { \"optionalParameters\": { \"name\": {} } } } } }", 0, 85)]
    [InlineData("{ \"title\": \"a\", \"@title\": { \"placeholders\": { \"n\": { \"isCustomDateFormat\": 1 } } } }", 0, 75)]
    [InlineData("{ \"title\": \"a\", \"@title\": { \"placeholders\": { \"n\": { \"isCustomDateFormat\": \"yes\" } } } }", 0, 75)]
    public void Xylem012_AnUnreadableFile(string text, int line, int column)
    {
        Result result = Run(Declaration, ("app_en.arb", English), ("app_ja.arb", text));

        Diagnostic error = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("XYLEM012", error.Id);
        FileLinePositionSpan span = error.Location.GetLineSpan();
        Assert.Equal("app_ja.arb", Path.GetFileName(span.Path));
        Assert.Equal(new LinePosition(line, column), span.StartLinePosition);
        Assert.Empty(result.Sources);
    }

    /// <summary>
    /// XYLEM013: a file with no locale, with an <c>@@locale</c> that is not a well-formed tag, or with an <c>@@locale</c> that differs
    /// from the end of its name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template app_en.arb, and the row's file.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - One error XYLEM013 whose message names the condition, and no file written.
    /// </remarks>
    /// <param name="file">The file's name.</param>
    /// <param name="text">Its text.</param>
    [Theory]
    [InlineData("strings.arb", """{ "title": "x" }""", "has no @@locale, and its name does not end with a locale")]
    [InlineData("app_ja.arb", """{ "@@locale": "ja_JP_", "title": "x" }""", "has the @@locale 'ja_JP_', which is not a well-formed language tag")]
    [InlineData("app_ja.arb", """{ "@@locale": "ko", "title": "x" }""", "has the @@locale 'ko', and its name ends with the locale 'ja'")]
    public void Xylem013_AFileWithNoLocaleOrAWrongOne(string file, string text, string part) =>
        AssertError("XYLEM013", part, Run(Declaration, ("app_en.arb", English), (file, text)));

    /// <summary>
    /// XYLEM014: two files of one locale, and two files of a region found by one locale once their likely script is filled in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template app_en.arb and app_zh.arb, and the row's two files.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - One error XYLEM014 whose message names the condition, and no file written.
    /// </remarks>
    /// <param name="first">The first file.</param>
    /// <param name="second">The second file, whose @@locale is the third argument.</param>
    /// <param name="locale">The second file's @@locale.</param>
    [Theory]
    [InlineData("app_ja.arb", "strings_ja.arb", "ja", "of the locale 'ja': 'app_ja.arb' and 'strings_ja.arb'")]
    [InlineData("app_zh_TW.arb", "strings.arb", "zh_Hant_TW", "(zh-TW and zh-Hant-TW, with their likely script)")]
    public void Xylem014_TwoFilesOfOneLocale(string first, string second, string locale, string part) =>
        AssertError(
            "XYLEM014",
            part,
            Run(
                Declaration,
                ("app_en.arb", """{ "title": "Settings" }"""),
                ("app_zh.arb", """{ "title": "设置" }"""),
                (first, """{ "title": "x" }"""),
                (second, "{ \"@@locale\": \"" + locale + "\", \"title\": \"y\" }")
            )
        );

    /// <summary>
    /// XYLEM015: a file of a region or a script with no file of its language alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template app_en.arb and the row's file, with no file of its language.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - One error XYLEM015 whose message names the condition, and no file written.
    /// </remarks>
    /// <param name="file">The file.</param>
    [Theory]
    [InlineData("app_zh_TW.arb", "of the locale 'zh-TW', and the dictionary has no ARB file of the language 'zh' alone")]
    [InlineData("app_sr_Latn.arb", "of the locale 'sr-Latn', and the dictionary has no ARB file of the language 'sr' alone")]
    public void Xylem015_ARegionWithNoLanguageFile(string file, string part) =>
        AssertError("XYLEM015", part, Run(Declaration, ("app_en.arb", """{ "title": "Settings" }"""), (file, """{ "title": "x" }""")));

    /// <summary>
    /// XYLEM016: an attribute whose name is not an identifier, with no Template or a malformed one, with no Directory, a Directory
    /// with no ARB file, a Template with no file, a name another dictionary has, or a project whose folder is not known.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The files of the first test in l10n.
    ///
    /// Steps:
    /// - Run the generator with each attribute.
    ///
    /// Expected:
    /// - An error XYLEM016 each time whose message names the condition (the second of the same name reports it once), and no file of
    ///   the wrong dictionary.
    /// </remarks>
    [Fact]
    public void Xylem016_AWrongAttribute()
    {
        (string Name, string Text)[] files = [("app_en.arb", English), ("app_ja.arb", Japanese)];
        const string Name = "has a name that is not a C# identifier, or one with a namespace before it";
        (string Attribute, string Part)[] attributes =
        [
            ("[assembly: XylemUI.Messages(\"1Strings\", Template = \"en\", Directory = \"l10n\")]", Name),
            ("[assembly: XylemUI.Messages(\"My.class.Strings\", Template = \"en\", Directory = \"l10n\")]", Name),
            ("[assembly: XylemUI.Messages(\"\", Template = \"en\", Directory = \"l10n\")]", Name),
            ("[assembly: XylemUI.Messages(\"AppStrings\", Directory = \"l10n\")]", "has no Template, the locale of the template's ARB file"),
            (
                "[assembly: XylemUI.Messages(\"AppStrings\", Template = \"e\", Directory = \"l10n\")]",
                "has the Template 'e', which is not a well-formed language tag"
            ),
            ("[assembly: XylemUI.Messages(\"AppStrings\", Template = \"en\")]", "has no Directory, the folder of its ARB files"),
            (
                "[assembly: XylemUI.Messages(\"AppStrings\", Template = \"en\", Directory = \"none\")]",
                "names the Directory 'none', which has no ARB file among the project's AdditionalFiles"
            ),
            (
                "[assembly: XylemUI.Messages(\"AppStrings\", Template = \"fr\", Directory = \"l10n\")]",
                "has the Template 'fr', and its Directory has no ARB file of that locale"
            ),
        ];
        foreach ((string attribute, string part) in attributes)
        {
            AssertError("XYLEM016", part, Run(attribute, files));
        }

        Result twice = Run(Declaration + "\n" + Declaration, files);
        Diagnostic second = Assert.Single(twice.GeneratorDiagnostics);
        Assert.Equal("XYLEM016", second.Id);
        Assert.Contains("names the class 'Demo.AppStrings' of another dictionary of the assembly", second.GetMessage(), StringComparison.Ordinal);
        AssertError("XYLEM016", "the project's folder (build_property.ProjectDir) is not known", Run(Declaration, null, "Demo", files));
    }

    /// <summary>
    /// XYLEM017: a key whose member name is not an identifier, is a member the class has (Use, SupportedLocales, UntranslatedFor,
    /// Tables, Override, those of object) or may have (Use24HourFormat, which a dictionary with a skeleton of j has), or the class's
    /// own name, or is the name of another key's member.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template with the row's keys.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - One error XYLEM017 whose message names the condition, and no file written.
    /// </remarks>
    /// <param name="keys">The template's members, as JSON.</param>
    [Theory]
    [InlineData("\"1st\": \"x\"", "makes the member name '1st', which is not a C# identifier")]
    [InlineData("\"a-b\": \"x\"", "makes the member name 'A-b', which is not a C# identifier")]
    [InlineData("\"\": \"x\"", "makes the member name '', which is not a C# identifier")]
    [InlineData("\"use\": \"x\"", "makes the member name 'Use', which the dictionary's class has already")]
    [InlineData("\"supportedLocales\": \"x\"", "makes the member name 'SupportedLocales', which the dictionary's class has already")]
    [InlineData("\"untranslatedFor\": \"x\"", "makes the member name 'UntranslatedFor', which the dictionary's class has already")]
    [InlineData("\"tables\": \"x\"", "makes the member name 'Tables', which the dictionary's class has already")]
    [InlineData("\"override\": \"x\"", "makes the member name 'Override', which the dictionary's class has already")]
    [InlineData("\"use24HourFormat\": \"x\"", "makes the member name 'Use24HourFormat', which the dictionary's class has already")]
    [InlineData("\"toString\": \"x\"", "makes the member name 'ToString', which the dictionary's class has already")]
    [InlineData("\"appStrings\": \"x\"", "makes the member name 'AppStrings', which the dictionary's class has already")]
    [InlineData("\"itemCount\": \"x\", \"ItemCount\": \"y\"", "makes the member name 'ItemCount', as the message 'itemCount' does")]
    public void Xylem017_AKeyThatMakesNoMember(string keys, string part) =>
        AssertError("XYLEM017", part, Run(Declaration, ("app_en.arb", "{ " + keys + " }")));

    /// <summary>
    /// XYLEM017: a key whose member would have the name of a translation's class (Issue #1192), which C# does not let the class
    /// override (CS0542). The template's class overrides nothing, and a key of its name is a message.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template of en and a translation of ja, both with the key appStringsJa, and both with the key appStringsEn.
    ///
    /// Steps:
    /// - Run the generator on each pair; compile the second.
    ///
    /// Expected:
    /// - appStringsJa gives one error XYLEM017 whose message names the member and the locale, and no file; appStringsEn gives no
    ///   diagnostic and no compiler error.
    /// </remarks>
    [Fact]
    public void Xylem017_AKeyNamedAsATranslationsClass()
    {
        Result translation = Run(Declaration, ("app_en.arb", """{ "appStringsJa": "x" }"""), ("app_ja.arb", """{ "appStringsJa": "y" }"""));
        Result template = Run(Declaration, ("app_en.arb", """{ "appStringsEn": "x" }"""), ("app_ja.arb", """{ "appStringsEn": "y" }"""));

        AssertError("XYLEM017", "makes the member name 'AppStringsJa', which the class of the locale 'ja' has already", translation);
        Assert.Empty(template.GeneratorDiagnostics);
        Assert.Empty(template.CompilerErrors);
    }

    /// <summary>
    /// XYLEM016: a dictionary named as a member of its own base class (Issue #1192), which C# does not allow (CS0542). Every other name
    /// the generator writes is no obstacle.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template of en with a time of a skeleton with j and a plural with an offset, and a translation of ja with another format and
    ///   without the plural: they make the generator write every member it has.
    ///
    /// Steps:
    /// - Run the generator on AppStrings, and take the names of the members of its base class but the messages.
    /// - Run it on a dictionary with each of the names, and with the names it writes elsewhere (localeBundle, untranslatedKeys, own0,
    ///   outsideOfLong).
    ///
    /// Expected:
    /// - AppStrings has format0, signals, and bySettingOf among its members. Each member's name gives one error XYLEM016 that names it
    ///   and no file; the other names compile with no error.
    /// </remarks>
    [Fact]
    public void Xylem016_ANameOfAMemberOfTheClass()
    {
        const string Template = """
            {
              "time": "{t}",
              "@time": { "placeholders": { "t": { "type": "DateTime", "format": "jm" } } },
              "count": "{n, plural, offset:1 one {a} other {#}}",
              "@count": { "placeholders": { "n": { "type": "int" } } }
            }
            """;
        const string Translation = """
            {
              "@@x-xylem-untranslated": ["count"],
              "time": "{t}",
              "@time": { "placeholders": { "t": { "format": "yMd" } } }
            }
            """;

        Result whole = Named("AppStrings");
        INamedTypeSymbol type = whole.Compilation.GetTypeByMetadataName("Demo.AppStrings")!;
        string[] members =
        [
            .. type.GetMembers()
                .Where(static m => !m.IsImplicitlyDeclared && m is not IMethodSymbol { MethodKind: not MethodKind.Ordinary })
                .Select(static m => m.Name)
                .Except(["Time", "Count"])
                .Distinct(StringComparer.Ordinal),
        ];

        Assert.Empty(whole.CompilerErrors);
        Assert.Contains("format0", members);
        Assert.Contains("signals", members);
        Assert.Contains("bySettingOf", members);
        foreach (string member in members)
        {
            AssertError("XYLEM016", "names the class '" + member + "' as the generator names a member of it", Named(member));
        }

        foreach (string other in new[] { "localeBundle", "untranslatedKeys", "own0", "outsideOfLong", "format" })
        {
            Result result = Named(other);
            Assert.DoesNotContain(result.GeneratorDiagnostics, static d => d.Severity == DiagnosticSeverity.Error);
            Assert.Empty(result.CompilerErrors);
        }

        static Result Named(string name) =>
            Run(
                "[assembly: XylemUI.Messages(\"" + name + "\", Template = \"en\", Directory = \"l10n\")]",
                ("app_en.arb", Template),
                ("app_ja.arb", Translation)
            );
    }

    /// <summary>
    /// XYLEM016: two dictionaries of one namespace of which one is named as the class of a locale of the other (CS0101).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The dictionaries App and AppJa of one folder, with the files of en and ja.
    ///
    /// Steps:
    /// - Run the generator with App declared first, then with AppJa first.
    ///
    /// Expected:
    /// - One error XYLEM016 each time, of the dictionary declared second, and no compiler error.
    /// </remarks>
    [Fact]
    public void Xylem016_ADictionaryNamedAsALocalesClassOfAnother()
    {
        const string App = "[assembly: XylemUI.Messages(\"App\", Template = \"en\", Directory = \"l10n\")]\n";
        const string AppJa = "[assembly: XylemUI.Messages(\"AppJa\", Template = \"en\", Directory = \"l10n\")]\n";
        (string, string)[] files = [("app_en.arb", English), ("app_ja.arb", Japanese)];

        Result first = Run(App + AppJa, files);
        Result last = Run(AppJa + App, files);

        Diagnostic named = Assert.Single(first.GeneratorDiagnostics);
        Assert.Equal("XYLEM016", named.Id);
        Assert.Contains("names the class 'Demo.AppJa' of another dictionary of the assembly", named.GetMessage(), StringComparison.Ordinal);
        Diagnostic locale = Assert.Single(last.GeneratorDiagnostics);
        Assert.Equal("XYLEM016", locale.Id);
        Assert.Contains(
            "has the locale 'ja', whose class 'Demo.AppJa' is one of another dictionary of the assembly",
            locale.GetMessage(),
            StringComparison.Ordinal
        );
        Assert.Empty(first.CompilerErrors);
        Assert.Empty(last.CompilerErrors);
    }

    /// <summary>
    /// Two dictionaries whose names differ in case alone, which C# takes, are both written: Roslyn takes no two files of a generator
    /// whose names do, and dropped every file of the generator at the second (CS8785).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The dictionaries App and APP of one folder, with the files of en and ja.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - No diagnostic and no compiler error. The classes of App and APP and of their two locales are there; the files of APP have _2
    ///   before their extension.
    /// </remarks>
    [Fact]
    public void Names_ThatDifferInCaseAlone_AreBothWritten()
    {
        const string Two =
            "[assembly: XylemUI.Messages(\"App\", Template = \"en\", Directory = \"l10n\")]\n"
            + "[assembly: XylemUI.Messages(\"APP\", Template = \"en\", Directory = \"l10n\")]\n";

        Result result = Run(Two, ("app_en.arb", English), ("app_ja.arb", Japanese));

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        Assert.All(["App", "AppEn", "AppJa", "APP", "APPEn", "APPJa"], name =>
            Assert.NotNull(result.Compilation.GetTypeByMetadataName("Demo." + name))
        );
        Assert.Equal(
            ["Demo.APP.En_2.g.cs", "Demo.APP.Ja_2.g.cs", "Demo.APP_2.g.cs", "Demo.App.En.g.cs", "Demo.App.Ja.g.cs", "Demo.App.g.cs"],
            result.Sources.Keys.Where(static name => name.StartsWith("Demo.", StringComparison.Ordinal)).Order(StringComparer.Ordinal)
        );
    }

    /// <summary>
    /// XYLEM018: a text that breaks the syntax, in the template or in a translation, with the character where it breaks.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose title is the row's text, or a translation whose title is.
    ///
    /// Steps:
    /// - Run the generator each way.
    ///
    /// Expected:
    /// - One error XYLEM018 naming the row's character, and no file written.
    /// </remarks>
    /// <param name="text">The message's text.</param>
    /// <param name="position">The character where it breaks.</param>
    [Theory]
    [InlineData("a } b", 2)]
    [InlineData("a {name", 7)]
    [InlineData("a {}", 3)]
    [InlineData("{1st}", 1)]
    [InlineData("{a-b}", 1)]
    [InlineData("{name x}", 6)]
    [InlineData("{name,}", 6)]
    [InlineData("{g, select male {x} other {y}}", 11)]
    [InlineData("{g, select, male {x}}", 0)]
    [InlineData("{g, select, male {x} male {y} other {z}}", 21)]
    [InlineData("{g, select, a-b {x} other {y}}", 12)]
    [InlineData("{g, select, male x}", 17)]
    [InlineData("{g, select, other {x}", 0)]
    [InlineData("{g, select, other {x", 20)]
    [InlineData("'{x", 0)]
    public void Xylem018_ATextThatBreaksTheSyntax(string text, int position)
    {
        string message = SymbolDisplay.FormatLiteral(text, quote: true);
        Result template = Run(Declaration, ("app_en.arb", "{ \"title\": " + message + " }"));
        Result translation = Run(Declaration, ("app_en.arb", """{ "title": "x" }"""), ("app_ja.arb", "{ \"title\": " + message + " }"));

        foreach (Result result in (Result[])[template, translation])
        {
            AssertError(
                "XYLEM018",
                "breaks the syntax at character " + position.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":",
                result
            );
            Assert.Contains(
                "at character " + position.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":",
                result.GeneratorDiagnostics[0].GetMessage(),
                StringComparison.Ordinal
            );
        }
    }

    /// <summary>
    /// XYLEM018: a placeholder that only the metadata declares, in the template or in a translation, whose name is not a C#
    /// identifier: the generator would make a parameter of it that does not compile.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message <c>m</c> is <c>hi</c> and whose metadata declares the row's name; or a template whose metadata
    ///   declares <c>name</c>, and a translation whose metadata declares the row's name.
    ///
    /// Steps:
    /// - Run the generator each way.
    ///
    /// Expected:
    /// - One error XYLEM018 that names the placeholder, and no file written.
    /// </remarks>
    /// <param name="name">The declared name.</param>
    [Theory]
    [InlineData("user name")]
    [InlineData("1st")]
    [InlineData("a-b")]
    public void Xylem018_ADeclaredPlaceholderThatIsNotAnIdentifier(string name)
    {
        string declared = SymbolDisplay.FormatLiteral(name, quote: true);
        Result template = Run(
            Declaration,
            ("app_en.arb", "{ \"m\": \"hi\", \"@m\": { \"placeholders\": { " + declared + ": { \"type\": \"String\" } } } }")
        );
        Result translation = Run(
            Declaration,
            ("app_en.arb", """{ "m": "{name}", "@m": { "placeholders": { "name": { "type": "String" } } } }"""),
            ("app_ja.arb", "{ \"m\": \"{name}\", \"@m\": { \"placeholders\": { " + declared + ": { \"type\": \"String\" } } } }")
        );

        AssertError("XYLEM018", "the placeholder name '" + name + "' is not an identifier", template);
        AssertError("XYLEM018", "the placeholder name '" + name + "' is not an identifier", translation);
    }

    /// <summary>
    /// XYLEM019: an argument type other than select, plural, and selectordinal, a format written in the text included.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose title is the row's text.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - One error XYLEM019 whose message names the condition, and no file written.
    /// </remarks>
    /// <param name="text">The message's text.</param>
    [Theory]
    [InlineData("{n, number}", "the argument type 'number' is not one of plural, select, and selectordinal")]
    [InlineData("{n, number, percent}", "the argument type 'number' is not one of plural, select, and selectordinal")]
    [InlineData("{d, date, short}", "the argument type 'date' is not one of plural, select, and selectordinal")]
    [InlineData("{t, time}", "the argument type 'time' is not one of plural, select, and selectordinal")]
    [InlineData("{n, choice, 0#none|1#one}", "the argument type 'choice' is not one of plural, select, and selectordinal")]
    [InlineData("{n, spellout}", "the argument type 'spellout' is not one of plural, select, and selectordinal")]
    public void Xylem019_AnArgumentTypeTheGeneratorDoesNotRead(string text, string part) =>
        AssertError("XYLEM019", part, Run(Declaration, ("app_en.arb", "{ \"title\": " + SymbolDisplay.FormatLiteral(text, quote: true) + " }")));

    /// <summary>
    /// XYLEM020: a type not in the design's table, the value of a select that is not a string, and a placeholder with no type
    /// that is not the value of a select (written as it is, or only declared); a translation's type not in the table too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message is the row's, or a translation that declares the type Object.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - One error XYLEM020 whose message names the condition, and no file written.
    /// </remarks>
    [Fact]
    public void Xylem020_ATypeThatCannotBeUsed()
    {
        (string Template, string Part)[] templates =
        [
            ("""{ "m": "{n}", "@m": { "placeholders": { "n": { "type": "Object" } } } }""", "has the type 'Object', which is not one of int,"),
            ("""{ "m": "{n}", "@m": { "placeholders": { "n": { "type": "Int" } } } }""", "has the type 'Int', which is not one of int,"),
            (
                """{ "m": "{n, select, a {x} other {y}}", "@m": { "placeholders": { "n": { "type": "int" } } } }""",
                "is the value of a select, which takes a string, and has the type 'int'"
            ),
            ("""{ "m": "{n}" }""", "has no type, which only the value of a select, a plural, or a selectordinal may leave out"),
            (
                """{ "m": "x", "@m": { "placeholders": { "n": {} } } }""",
                "has no type, which only the value of a select, a plural, or a selectordinal may leave out"
            ),
        ];
        foreach ((string template, string part) in templates)
        {
            AssertError("XYLEM020", part, Run(Declaration, ("app_en.arb", template)));
        }

        const string Translation = """{ "m": "{n}", "@m": { "placeholders": { "n": { "type": "Object" } } } }""";
        AssertError(
            "XYLEM020",
            "has the type 'Object', which is not one of int,",
            Run(
                Declaration,
                ("app_en.arb", """{ "m": "{n}", "@m": { "placeholders": { "n": { "type": "String" } } } }"""),
                ("app_ja.arb", Translation)
            )
        );
    }

    /// <summary>
    /// XYLEM021: a translation that uses a placeholder the template's message does not have, declares a type other than the
    /// template's, or uses as a select's value a placeholder that is not a string; a translation that leaves a placeholder out, or
    /// declares the template's type under another name of the table, is not an error.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message <c>m</c> has the string <c>name</c> and the int <c>count</c>, and the row's translation.
    ///
    /// Steps:
    /// - Run the generator with each translation.
    ///
    /// Expected:
    /// - One error XYLEM021 for the first three; no diagnostic for the last two.
    /// </remarks>
    [Fact]
    public void Xylem021_ATranslationThatDiffersFromTheTemplate()
    {
        const string Template = """
            { "m": "{name} {count}", "@m": { "placeholders": { "name": { "type": "String" }, "count": { "type": "int" } } } }
            """;
        (string Translation, string Part)[] wrong =
        [
            ("""{ "m": "{name} {other}" }""", "uses the placeholder 'other', which the template's message does not have"),
            (
                """{ "m": "{name} {count}", "@m": { "placeholders": { "count": { "type": "double" } } } }""",
                "gives the placeholder 'count' the type 'double', and the template's type of it is long"
            ),
            ("""{ "m": "{count, select, a {x} other {y}}" }""", "uses the placeholder 'count' as the value of a select, which takes a string"),
        ];
        foreach ((string translation, string part) in wrong)
        {
            AssertError("XYLEM021", part, Run(Declaration, ("app_en.arb", Template), ("app_ja.arb", translation)));
        }

        Result fewer = Run(Declaration, ("app_en.arb", Template), ("app_ja.arb", """{ "m": "{count}" }"""));
        Result renamed = Run(
            Declaration,
            ("app_en.arb", Template),
            ("app_ja.arb", """{ "m": "{name} {count}", "@m": { "placeholders": { "name": { "type": "string" }, "count": { "type": "long" } } } }""")
        );
        Assert.Empty(fewer.GeneratorDiagnostics);
        Assert.Empty(fewer.CompilerErrors);
        Assert.Empty(renamed.GeneratorDiagnostics);
    }

    /// <summary>
    /// XYLEM022: a format the generator cannot write (design §4.11, "数値の書式", "日付の書式"): intl's number formats and options
    /// that NumberFormatter has no counterpart of, a name that is no format, an option the format does not take or a value it cannot
    /// take, a currency with no name, isCustomDateFormat, a date or a time with no format, a skeleton that is not one of the 41, a
    /// join with + other than a date skeleton and a time skeleton, a skeleton whose fields the type has not, and a format on a type
    /// that takes none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message <c>{n}</c> has the row's placeholder.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - One error XYLEM022 whose message names the condition, at the placeholder's member in the metadata (where XYLEM020 points
    ///   too), and no file written.
    /// </remarks>
    /// <param name="placeholder">The placeholder's metadata, as JSON.</param>
    /// <param name="part">The part of the error's message that names the condition.</param>
    [Theory]
    [InlineData("""{ "type": "num", "format": "compactCurrency" }""", "the format \"compactCurrency\", which XylemUI's NumberFormatter has no")]
    [InlineData("""{ "type": "num", "format": "compactSimpleCurrency" }""", "the format \"compactSimpleCurrency\", which XylemUI's")]
    [InlineData("""{ "type": "double", "format": "scientificPattern" }""", "the format \"scientificPattern\", which XylemUI's")]
    [InlineData(
        """{ "type": "num", "format": "currency", "optionalParameters": { "name": "USD", "symbol": "$" } }""",
        "the optional parameter \"symbol\" of the format \"currency\", which XylemUI's NumberFormatter has no counterpart of"
    )]
    [InlineData(
        """{ "type": "num", "format": "currency", "optionalParameters": { "name": "USD", "customPattern": "0" } }""",
        "the optional parameter \"customPattern\" of the format \"currency\""
    )]
    [InlineData(
        """{ "type": "int", "format": "compact", "optionalParameters": { "explicitSign": true } }""",
        "the optional parameter \"explicitSign\" of the format \"compact\""
    )]
    [InlineData(
        """{ "type": "int", "format": "compactLong", "optionalParameters": { "explicitSign": true } }""",
        "the optional parameter \"explicitSign\" of the format \"compactLong\""
    )]
    [InlineData("""{ "type": "int", "format": "decimal" }""", "the format \"decimal\", which is not one of Flutter's number formats")]
    [InlineData("""{ "type": "int", "format": "" }""", "the format \"\", which is not one of Flutter's number formats")]
    [InlineData(
        """{ "type": "double", "format": "decimalPatternDigits", "optionalParameters": { "decimalDigit": 2 } }""",
        "the optional parameter \"decimalDigit\", which the format \"decimalPatternDigits\" does not take"
    )]
    [InlineData(
        """{ "type": "double", "format": "decimalPattern", "optionalParameters": { "decimalDigits": 2 } }""",
        "the optional parameter \"decimalDigits\", which the format \"decimalPattern\" does not take"
    )]
    [InlineData(
        """{ "type": "double", "format": "simpleCurrency", "optionalParameters": { "name": "USD", "symbol": "$" } }""",
        "the optional parameter \"symbol\", which the format \"simpleCurrency\" does not take"
    )]
    [InlineData(
        """{ "type": "double", "format": "currency", "optionalParameters": { "name": "USD", "locale": "en" } }""",
        "the optional parameter \"locale\", which the format \"currency\" does not take"
    )]
    [InlineData(
        """{ "type": "double", "format": "decimalPercentPattern", "optionalParameters": { "decimalDigits": "2" } }""",
        "the decimalDigits 2, which is not a whole number from 0 to 999"
    )]
    [InlineData(
        """{ "type": "double", "format": "decimalPatternDigits", "optionalParameters": { "decimalDigits": -1 } }""",
        "the decimalDigits -1, which is not a whole number from 0 to 999"
    )]
    [InlineData(
        """{ "type": "double", "format": "decimalPatternDigits", "optionalParameters": { "decimalDigits": 1000 } }""",
        "the decimalDigits 1000, which is not a whole number from 0 to 999"
    )]
    [InlineData(
        """{ "type": "double", "format": "currency", "optionalParameters": { "name": "USD", "decimalDigits": 2.0 } }""",
        "the decimalDigits 2.0, which is not a whole number from 0 to 999"
    )]
    [InlineData(
        """{ "type": "double", "format": "currency", "optionalParameters": { "name": "USD", "decimalDigits": null } }""",
        "the decimalDigits null, which is not a whole number from 0 to 999"
    )]
    [InlineData(
        """{ "type": "num", "format": "currency", "optionalParameters": { "name": "usd" } }""",
        "the currency name usd, which is not an ISO 4217 code of three upper-case letters"
    )]
    [InlineData(
        """{ "type": "num", "format": "simpleCurrency", "optionalParameters": { "name": 840 } }""",
        "the currency name 840, which is not an ISO 4217 code"
    )]
    [InlineData(
        """{ "type": "num", "format": "currency", "optionalParameters": { "name": "USDX" } }""",
        "the currency name USDX, which is not an ISO 4217 code of three upper-case letters"
    )]
    [InlineData(
        """{ "type": "num", "format": "currency", "optionalParameters": { "name": "US" } }""",
        "the currency name US, which is not an ISO 4217 code of three upper-case letters"
    )]
    [InlineData(
        """{ "type": "num", "format": "currency", "optionalParameters": { "name": "Usd" } }""",
        "the currency name Usd, which is not an ISO 4217 code of three upper-case letters"
    )]
    [InlineData(
        """{ "type": "num", "format": "currency", "optionalParameters": { "name": "ＵＳＤ" } }""",
        "the currency name ＵＳＤ, which is not an ISO 4217 code of three upper-case letters"
    )]
    [InlineData(
        """{ "type": "num", "format": "currency", "optionalParameters": { "name": false } }""",
        "the currency name false, which is not an ISO 4217 code of three upper-case letters"
    )]
    [InlineData(
        """{ "type": "double", "format": "decimalPatternDigits", "optionalParameters": { "decimalDigits": true } }""",
        "the decimalDigits true, which is not a whole number from 0 to 999"
    )]
    [InlineData("""{ "type": "num", "format": "currency" }""", "the format \"currency\" and no \"name\" in its optionalParameters")]
    [InlineData(
        """{ "type": "num", "format": "simpleCurrency", "optionalParameters": { "decimalDigits": 2 } }""",
        "the format \"simpleCurrency\" and no \"name\" in its optionalParameters"
    )]
    [InlineData("""{ "type": "num", "optionalParameters": { "decimalDigits": 2 } }""", "has \"optionalParameters\" and no \"format\"")]
    [InlineData("""{ "type": "int", "format": "yMd" }""", "has the type 'long' and the date format \"yMd\"")]
    [InlineData("""{ "type": "int", "format": "yMd+jm" }""", "has the type 'long' and the date format \"yMd+jm\"")]
    [InlineData("""{ "type": "DateTime", "isCustomDateFormat": "true", "format": "y" }""", "has \"isCustomDateFormat\": true, a date pattern")]
    [InlineData("""{ "type": "DateTime", "isCustomDateFormat": true, "format": "yyyy" }""", "has \"isCustomDateFormat\": true, a date pattern")]
    [InlineData("""{ "type": "DateTime", "isCustomDateFormat": true }""", "has \"isCustomDateFormat\": true, a date pattern")]
    [InlineData("""{ "type": "DateTime" }""", "has the type 'DateTime' and no \"format\", which a date or a time needs")]
    [InlineData("""{ "type": "DateOnly" }""", "has the type 'DateOnly' and no \"format\", which a date or a time needs")]
    [InlineData("""{ "type": "TimeOnly" }""", "has the type 'TimeOnly' and no \"format\", which a date or a time needs")]
    [InlineData("""{ "type": "DateTimeOffset" }""", "has the type 'DateTimeOffset' and no \"format\", which a date or a time needs")]
    [InlineData("""{ "type": "DateTime", "isCustomDateFormat": false }""", "has the type 'DateTime' and no \"format\"")]
    [InlineData(
        """{ "type": "DateTime", "format": "yMd", "optionalParameters": { "decimalDigits": 2 } }""",
        "has \"optionalParameters\", which no date format takes"
    )]
    [InlineData("""{ "type": "DateTime", "format": "yyyyMd" }""", "whose \"yyyyMd\" is not one of Flutter's 41 date skeletons")]
    [InlineData("""{ "type": "DateTime", "format": "yMd+hm" }""", "whose \"hm\" is not one of Flutter's 41 date skeletons")]
    [InlineData("""{ "type": "DateTime", "format": "yMd+" }""", "whose \"\" is not one of Flutter's 41 date skeletons")]
    [InlineData("""{ "type": "DateTime", "format": "decimalPattern" }""", "has the type 'DateTime' and the number format \"decimalPattern\"")]
    [InlineData("""{ "type": "DateTime", "format": "jm+yMd" }""", "which joins with + other than one date skeleton and one time skeleton")]
    [InlineData("""{ "type": "DateTime", "format": "yMd+MEd" }""", "which joins with + other than one date skeleton")]
    [InlineData("""{ "type": "DateTime", "format": "jm+Hm" }""", "which joins with + other than one date skeleton")]
    [InlineData("""{ "type": "DateTime", "format": "yMd+jm+s" }""", "which joins with + other than one date skeleton")]
    [InlineData("""{ "type": "DateOnly", "format": "jm" }""", "the format \"jm\", which writes a time, which a DateOnly has not")]
    [InlineData("""{ "type": "DateOnly", "format": "yMd+Hm" }""", "the format \"yMd+Hm\", which writes a time, which a DateOnly has not")]
    [InlineData("""{ "type": "TimeOnly", "format": "yMd" }""", "the format \"yMd\", which writes a date, which a TimeOnly has not")]
    [InlineData("""{ "type": "TimeOnly", "format": "yMd+jm" }""", "the format \"yMd+jm\", which writes a date, which a TimeOnly has not")]
    [InlineData("""{ "type": "TimeOnly", "format": "jz" }""", "the format \"jz\", which writes a time zone, which only a DateTimeOffset has")]
    [InlineData("""{ "type": "DateTime", "format": "jmv" }""", "the format \"jmv\", which writes a time zone, which only a DateTimeOffset")]
    [InlineData("""{ "type": "DateTime", "format": "yMd+jmz" }""", "the format \"yMd+jmz\", which writes a time zone")]
    [InlineData("""{ "type": "String", "format": "compact" }""", "has the type 'string' and a format, which only a number or a date takes")]
    [InlineData(
        """{ "type": "String", "optionalParameters": { "name": "USD" } }""",
        "has the type 'string' and a format, which only a number or a date takes"
    )]
    public void Xylem022_AFormatTheGeneratorCannotWrite(string placeholder, string part)
    {
        string template = "{ \"m\": \"{n}\", \"@m\": { \"placeholders\": { \"n\": " + placeholder + " } } }";

        Result result = Run(Declaration, ("app_en.arb", template));

        AssertError("XYLEM022", part, result);
        AssertAt(result, "app_en.arb", template.IndexOf("\"n\": ", StringComparison.Ordinal));
    }

    /// <summary>
    /// XYLEM022 in a translation: the format a translation's metadata gives a placeholder is checked as the template's is, by the
    /// template's type, and the error names the translation's locale.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message <c>{n}</c> has a num with the format currency of USD, and the row's translation, which gives
    ///   <c>n</c> no type.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - One error XYLEM022 whose message names the condition and the locale ja, at the placeholder's member in ja's metadata, and no
    ///   file written.
    /// </remarks>
    /// <param name="placeholder">The translation's metadata of the placeholder, as JSON.</param>
    /// <param name="part">The part of the error's message that names the condition.</param>
    [Theory]
    [InlineData("""{ "format": "currency" }""", "the format \"currency\" and no \"name\" in its optionalParameters")]
    [InlineData("""{ "format": "yMd" }""", "has the type 'decimal' and the date format \"yMd\"")]
    [InlineData("""{ "format": "scientificPattern" }""", "the format \"scientificPattern\", which XylemUI's")]
    [InlineData("""{ "type": "num", "format": "compactCurrency" }""", "the format \"compactCurrency\", which XylemUI's")]
    public void Xylem022_InATranslation_IsCheckedByTheTemplatesType(string placeholder, string part)
    {
        const string Template = """
            { "m": "{n}", "@m": { "placeholders": { "n": { "type": "num", "format": "currency", "optionalParameters": { "name": "USD" } } } } }
            """;
        string translation = "{ \"m\": \"{n} です\", \"@m\": { \"placeholders\": { \"n\": " + placeholder + " } } }";

        Result result = Run(Declaration, ("app_en.arb", Template), ("app_ja.arb", translation));

        AssertError("XYLEM022", part, result);
        Assert.Contains("(locale 'ja')", Assert.Single(result.GeneratorDiagnostics).GetMessage(), StringComparison.Ordinal);
        AssertAt(result, "app_ja.arb", translation.IndexOf("\"n\": ", StringComparison.Ordinal));
    }

    /// <summary>
    /// Fields of a translation's metadata that write no format, an empty optionalParameters and isCustomDateFormat false, are as
    /// none: the locale's class keeps the format it falls back to (design §4.11, "実装の 3 つ目が置いた形", "訳の書式").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message <c>{n}</c> has a num with the format currency of USD, and the row's translation ja.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No diagnostic. ja's class has no field of its own, and writes the value with the base's field of USD.
    /// </remarks>
    /// <param name="placeholder">The translation's metadata of the placeholder, as JSON.</param>
    [Theory]
    [InlineData("""{ "optionalParameters": {} }""")]
    [InlineData("""{ "isCustomDateFormat": false }""")]
    [InlineData("""{ "type": "num", "isCustomDateFormat": "false", "optionalParameters": {} }""")]
    public void EmptyFormat_InATranslation_KeepsTheTemplates(string placeholder)
    {
        const string Template = """
            { "m": "{n}", "@m": { "placeholders": { "n": { "type": "num", "format": "currency", "optionalParameters": { "name": "USD" } } } } }
            """;
        string translation = "{ \"m\": \"{n} です\", \"@m\": { \"placeholders\": { \"n\": " + placeholder + " } } }";

        Result result = Run(Declaration, ("app_en.arb", Template), ("app_ja.arb", translation));

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string ja = result.Sources["Demo.AppStrings.Ja.g.cs"];
        Assert.DoesNotContain("own0", ja, StringComparison.Ordinal);
        Assert.Contains("this.format0.Of(n)", ja, StringComparison.Ordinal);
    }

    /// <summary>
    /// Each number format of Flutter that NumberFormatter has makes its format from the object's tables, with the options its
    /// metadata gives (design §4.11, "数値の書式"); the code compiles.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message <c>{n}</c> has the row's placeholder.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No diagnostic. The members write the value with the row's format: the tables' decimal or percent format for the formats with
    ///   no digits, else a field of the base that the constructor makes with the row's call.
    /// </remarks>
    /// <param name="placeholder">The placeholder's metadata, as JSON.</param>
    /// <param name="written">The format the members write with.</param>
    /// <param name="made">The call that makes the field, or empty for none.</param>
    [Theory]
    [InlineData("""{ "type": "num", "format": "decimalPattern" }""", "this.Tables.DecimalFormat.Of(n)", "")]
    [InlineData("""{ "type": "num", "format": "decimalPatternDigits" }""", "this.Tables.DecimalFormat.Of(n)", "")]
    [InlineData(
        """{ "type": "double", "format": "decimalPatternDigits", "optionalParameters": { "decimalDigits": 2 } }""",
        "this.format0.Of(n)",
        "global::XylemUI.NumberFormatter.Decimal(tables, new global::XylemUI.NumberOptions { MinimumFractionDigits = 2, MaximumFractionDigits = 2 })"
    )]
    [InlineData("""{ "type": "int", "format": "percentPattern" }""", "this.Tables.PercentFormat.Of(n)", "")]
    [InlineData("""{ "type": "double", "format": "decimalPercentPattern" }""", "this.Tables.PercentFormat.Of(n)", "")]
    [InlineData(
        """{ "type": "double", "format": "decimalPatternDigits", "optionalParameters": { "decimalDigits": 999 } }""",
        "this.format0.Of(n)",
        "global::XylemUI.NumberFormatter.Decimal(tables, new global::XylemUI.NumberOptions { MinimumFractionDigits = 999, MaximumFractionDigits = 999 })"
    )]
    [InlineData(
        """{ "type": "double", "format": "decimalPercentPattern", "optionalParameters": { "decimalDigits": 0 } }""",
        "this.format0.Of(n)",
        "global::XylemUI.NumberFormatter.Percent(tables, new global::XylemUI.NumberOptions { MinimumFractionDigits = 0, MaximumFractionDigits = 0 })"
    )]
    [InlineData(
        """{ "type": "num", "format": "currency", "optionalParameters": { "name": "JPY" } }""",
        "this.format0.Of(n)",
        "global::XylemUI.NumberFormatter.Currency(tables, \"JPY\")"
    )]
    [InlineData(
        """{ "type": "num", "format": "currency", "optionalParameters": { "decimalDigits": 3, "name": "EUR" } }""",
        "this.format0.Of(n)",
        "global::XylemUI.NumberFormatter.Currency(tables, \"EUR\", new global::XylemUI.NumberOptions { MinimumFractionDigits = 3, MaximumFractionDigits = 3 })"
    )]
    [InlineData(
        """{ "type": "double", "format": "simpleCurrency", "optionalParameters": { "name": "USD" } }""",
        "this.format0.Of(n)",
        "global::XylemUI.NumberFormatter.Currency(tables, \"USD\", new global::XylemUI.NumberOptions { NarrowCurrencySymbol = true })"
    )]
    [InlineData(
        """{ "type": "double", "format": "simpleCurrency", "optionalParameters": { "name": "USD", "decimalDigits": 0 } }""",
        "this.format0.Of(n)",
        "global::XylemUI.NumberFormatter.Currency(tables, \"USD\", new global::XylemUI.NumberOptions { MinimumFractionDigits = 0, MaximumFractionDigits = 0, NarrowCurrencySymbol = true })"
    )]
    [InlineData(
        """{ "type": "int", "format": "compact" }""",
        "this.format0.Of(n)",
        "global::XylemUI.NumberFormatter.Compact(tables, global::XylemUI.CompactStyle.Short)"
    )]
    [InlineData(
        """{ "type": "int", "format": "compactLong" }""",
        "this.format0.Of(n)",
        "global::XylemUI.NumberFormatter.Compact(tables, global::XylemUI.CompactStyle.Long)"
    )]
    public void NumberFormats_MakeTheirFormatFromTheTables(string placeholder, string written, string made)
    {
        Result result = Run(Declaration, ("app_en.arb", "{ \"m\": \"{n}\", \"@m\": { \"placeholders\": { \"n\": " + placeholder + " } } }"));

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string source = result.Sources["Demo.AppStrings.g.cs"];
        Assert.Contains("AppendFormatted(" + written + ");", source, StringComparison.Ordinal);
        Assert.Contains("global::XylemUI.NodeTextWriterExtensions.Write(ref writer, " + written + ");", source, StringComparison.Ordinal);
        if (made.Length == 0)
        {
            Assert.DoesNotContain("format0", source, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("this.format0 = " + made + ";", source, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Each of Flutter's 41 date skeletons is accepted with each type whose fields it writes, and a date skeleton joined with + to a
    /// time skeleton with a DateTime and a DateTimeOffset (design §4.11, "日付の書式", "+ の連結"); the format reads the 24-hour setting
    /// only for a skeleton with j. The code compiles.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each of the 41 skeletons, a template whose message has a placeholder of the skeleton and the type: DateOnly for the 28
    ///   date skeletons, TimeOnly for the 9 time skeletons with no zone, and DateTimeOffset for the 4 of a zone; then DateTime and
    ///   DateTimeOffset for the date skeletons and for the time skeletons with no zone; then yMd+jm, yMMMMEEEEd+Hms, and E+jm with a
    ///   DateTime, and yMd+jmz with a DateTimeOffset.
    ///
    /// Steps:
    /// - Run the generator on each; compile the result.
    ///
    /// Expected:
    /// - No diagnostic and no compiler error. The base's constructor makes the field with FromSkeleton of the skeleton, or
    ///   FromSkeletons of the two, with use24HourFormat for a skeleton with j and false for the others.
    /// </remarks>
    [Fact]
    public void DateSkeletons_All41_AndJoined_MakeTheirFormat()
    {
        string[] dates =
        [
            "d",
            "E",
            "EEEE",
            "LLL",
            "LLLL",
            "M",
            "Md",
            "MEd",
            "MMM",
            "MMMd",
            "MMMEd",
            "MMMM",
            "MMMMd",
            "MMMMEEEEd",
            "QQQ",
            "QQQQ",
            "y",
            "yM",
            "yMd",
            "yMEd",
            "yMMM",
            "yMMMd",
            "yMMMEd",
            "yMMMM",
            "yMMMMd",
            "yMMMMEEEEd",
            "yQQQ",
            "yQQQQ",
        ];
        string[] times = ["H", "Hm", "Hms", "j", "jm", "jms", "m", "ms", "s"];
        string[] zones = ["jmv", "jmz", "jv", "jz"];
        var cases = new List<(string Format, string Type, string Made)>();
        foreach (string skeleton in dates.Concat(times).Concat(zones))
        {
            string type =
                Array.IndexOf(dates, skeleton) >= 0 ? "DateOnly"
                : Array.IndexOf(times, skeleton) >= 0 ? "TimeOnly"
                : "DateTimeOffset";
            string clock = skeleton.Contains('j', StringComparison.Ordinal) ? "use24HourFormat" : "false";
            string made = "global::XylemUI.DateFormatter.FromSkeleton(tables, \"" + skeleton + "\", " + clock + ")";
            cases.Add((skeleton, type, made));
            if (type != "DateTimeOffset")
            {
                cases.Add((skeleton, "DateTime", made));
                cases.Add((skeleton, "DateTimeOffset", made));
            }
        }

        cases.Add(("yMd+jm", "DateTime", "global::XylemUI.DateFormatter.FromSkeletons(tables, \"yMd\", \"jm\", use24HourFormat)"));
        cases.Add(("yMMMMEEEEd+Hms", "DateTime", "global::XylemUI.DateFormatter.FromSkeletons(tables, \"yMMMMEEEEd\", \"Hms\", false)"));
        cases.Add(("E+jm", "DateTime", "global::XylemUI.DateFormatter.FromSkeletons(tables, \"E\", \"jm\", use24HourFormat)"));
        cases.Add(("yMd+jmz", "DateTimeOffset", "global::XylemUI.DateFormatter.FromSkeletons(tables, \"yMd\", \"jmz\", use24HourFormat)"));
        Assert.Equal(41 + 37 + 37 + 4, cases.Count);

        foreach ((string format, string type, string made) in cases)
        {
            string template =
                "{ \"m\": \"{d}\", \"@m\": { \"placeholders\": { \"d\": { \"type\": \"" + type + "\", \"format\": \"" + format + "\" } } } }";

            Result result = Run(Declaration, ("app_en.arb", template));

            Assert.Empty(result.GeneratorDiagnostics);
            Assert.Empty(result.CompilerErrors);
            Assert.Contains("this.format0 = " + made + ";", result.Sources["Demo.AppStrings.g.cs"], StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A dictionary with a skeleton of j keeps an object for each of the tables and the 24-hour setting (design §4.11, "24 時間表示の
    /// 届け方"): its constructors take the setting, its Use() reads the setting's key, and it shows the setting to the classes that
    /// derive from it. A dictionary without one is as before: none of these.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message has a DateTime of the row's format, and the translations ja, zh, and zh-TW: zh-TW's class derives
    ///   from zh's, which derives from the base.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No diagnostic. For jm and yMd+jm: the base's constructor takes the tables and use24HourFormat, it has the protected property
    ///   Use24HourFormat, Use() reads Localization.Use24HourFormat, its Override (design §4.11, "差し替え") holds a function of the
    ///   tables and the setting, and the classes of en, ja, zh, and zh-TW take both and pass both to their base, zh-TW's to zh's. For
    ///   yMd and Hm: none of these, Override holds a function of the tables, and the classes take the tables alone and pass them on.
    ///   Use() reads Override in both. No ConditionalWeakTable holds another as its value: the values are the dictionary's classes,
    ///   whose constructors are internal (bySettingOf for jm and yMd+jm alone). The template's class has a protected internal
    ///   constructor, the others protected ones.
    /// </remarks>
    /// <param name="format">The DateTime's format.</param>
    /// <param name="hours">Whether the format has a j.</param>
    [Theory]
    [InlineData("jm", true)]
    [InlineData("yMd+jm", true)]
    [InlineData("yMd", false)]
    [InlineData("Hm", false)]
    public void Hours_OnlyADictionaryWithJ_ReadsTheSetting(string format, bool hours)
    {
        string template = "{ \"m\": \"{d}\", \"@m\": { \"placeholders\": { \"d\": { \"type\": \"DateTime\", \"format\": \"" + format + "\" } } } }";

        Result result = Run(
            Declaration,
            ("app_en.arb", template),
            ("app_ja.arb", """{ "m": "{d} に" }"""),
            ("app_zh.arb", """{ "m": "{d} 时" }"""),
            ("app_zh_TW.arb", """{ "m": "{d} 時" }""")
        );

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string source = result.Sources["Demo.AppStrings.g.cs"];
        string ja = result.Sources["Demo.AppStrings.Ja.g.cs"];
        string en = result.Sources["Demo.AppStrings.En.g.cs"];
        string zh = result.Sources["Demo.AppStrings.Zh.g.cs"];
        string zhTW = result.Sources["Demo.AppStrings.ZhTW.g.cs"];
        Assert.Equal(
            hours,
            source.Contains("protected AppStrings(global::XylemUI.LocaleData tables, bool use24HourFormat)", StringComparison.Ordinal)
        );
        Assert.Equal(hours, source.Contains("protected bool Use24HourFormat { get; }", StringComparison.Ordinal));
        Assert.Equal(hours, source.Contains("global::XylemUI.Localization.Use24HourFormat.Use()", StringComparison.Ordinal));
        Assert.Equal(!hours, source.Contains("protected AppStrings(global::XylemUI.LocaleData tables)", StringComparison.Ordinal));
        string function = "global::System.Func<global::XylemUI.LocaleData, " + (hours ? "bool, " : string.Empty) + "AppStrings?>";
        Assert.Contains("public static global::XylemUI.Context<" + function + "> Override { get; } = new();", source, StringComparison.Ordinal);
        Assert.Contains("_ = Override.TryUse(out " + function + "? function);", source, StringComparison.Ordinal);
        Assert.DoesNotContain(", global::System.Runtime.CompilerServices.ConditionalWeakTable<", source, StringComparison.Ordinal);
        Assert.Contains("internal overrideOf()", source, StringComparison.Ordinal);
        Assert.Contains("internal madeObject()", source, StringComparison.Ordinal);
        Assert.Equal(hours, source.Contains("internal bySettingOf()", StringComparison.Ordinal));
        string constructor = hours
            ? "(global::XylemUI.LocaleData tables, bool use24HourFormat) : base(tables, use24HourFormat)"
            : "(global::XylemUI.LocaleData tables) : base(tables)";
        Assert.Equal("public partial class AppStringsJa : AppStrings; protected AppStringsJa" + constructor, Shape(ja, "AppStringsJa"));
        Assert.Equal("public partial class AppStringsEn : AppStrings; protected internal AppStringsEn" + constructor, Shape(en, "AppStringsEn"));
        Assert.Equal("public partial class AppStringsZh : AppStrings; protected AppStringsZh" + constructor, Shape(zh, "AppStringsZh"));
        Assert.Equal("public partial class AppStringsZhTW : AppStringsZh; protected AppStringsZhTW" + constructor, Shape(zhTW, "AppStringsZhTW"));
    }

    /// <summary>
    /// A skeleton of j of a placeholder that no text writes makes no format (design §4.11, "実装の 3 つ目が置いた形", "書式のオブジェクトの
    /// 持ち方"), and so does not make the dictionary read the 24-hour setting.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message <c>x</c> declares a DateTime of jm that its text does not write, and ja, which gives it jm too.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No diagnostic. The base's constructor takes the tables alone, the base has no Use24HourFormat and no field, and ja's class
    ///   takes the tables alone.
    /// </remarks>
    [Fact]
    public void Hours_OfAPlaceholderNoTextWrites_IsNotRead()
    {
        const string Template = """{ "m": "x", "@m": { "placeholders": { "d": { "type": "DateTime", "format": "jm" } } } }""";
        const string Japanese = """{ "m": "y", "@m": { "placeholders": { "d": { "format": "jm" } } } }""";

        Result result = Run(Declaration, ("app_en.arb", Template), ("app_ja.arb", Japanese));

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string source = result.Sources["Demo.AppStrings.g.cs"];
        Assert.Contains("protected AppStrings(global::XylemUI.LocaleData tables)", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Use24HourFormat", source, StringComparison.Ordinal);
        Assert.DoesNotContain("format0", source, StringComparison.Ordinal);
        Assert.Equal(
            "public partial class AppStringsJa : AppStrings; protected AppStringsJa(global::XylemUI.LocaleData tables) : base(tables)",
            Shape(result.Sources["Demo.AppStrings.Ja.g.cs"], "AppStringsJa")
        );
    }

    /// <summary>
    /// A skeleton of j that a translation alone gives makes the dictionary one that reads the 24-hour setting: the base takes it, and
    /// the translation's class makes its own format with it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message has a DateTime of yMd, and ja, which gives it jm.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No diagnostic. The base's constructor takes use24HourFormat and makes yMd with false; ja's class takes both and makes its
    ///   own jm with use24HourFormat.
    /// </remarks>
    [Fact]
    public void Hours_ATranslationsJ_MakesTheDictionaryReadTheSetting()
    {
        const string Template = """{ "m": "{d}", "@m": { "placeholders": { "d": { "type": "DateTime", "format": "yMd" } } } }""";
        const string Japanese = """{ "m": "{d} に", "@m": { "placeholders": { "d": { "format": "jm" } } } }""";

        Result result = Run(Declaration, ("app_en.arb", Template), ("app_ja.arb", Japanese));

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string source = result.Sources["Demo.AppStrings.g.cs"];
        Assert.Contains("protected AppStrings(global::XylemUI.LocaleData tables, bool use24HourFormat)", source, StringComparison.Ordinal);
        Assert.Contains("this.format0 = global::XylemUI.DateFormatter.FromSkeleton(tables, \"yMd\", false);", source, StringComparison.Ordinal);
        string ja = result.Sources["Demo.AppStrings.Ja.g.cs"];
        Assert.Equal(
            "public partial class AppStringsJa : AppStrings; protected AppStringsJa(global::XylemUI.LocaleData tables, bool use24HourFormat) : base(tables, use24HourFormat)",
            Shape(ja, "AppStringsJa")
        );
        Assert.Contains("own0 = global::XylemUI.DateFormatter.FromSkeleton(tables, \"jm\", use24HourFormat);", ja, StringComparison.Ordinal);
    }

    /// <summary>
    /// The base makes one field for each format its members write a value with, however many write with it; a locale's class reads a
    /// format the base keeps from the base's field, and makes a field of its own only for a format its metadata, or its language's,
    /// gives (design §4.11, "確保する所", "実装の 3 つ目が置いた形").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template with two messages whose placeholders take the currency EUR, and a third whose metadata declares a placeholder of
    ///   yMd that its text does not write; ja translates the first two and gives the second's placeholder the currency JPY; zh translates the
    ///   first and gives it the format compact, and zh-TW translates the first with no metadata.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No diagnostic. The base has the field format0 of EUR alone, which both of its members write with, and no field of yMd. ja's
    ///   first member writes with format0, and its second with its own field own0 of JPY. zh's class has the field own0 of compact;
    ///   zh-TW's has one of compact too, which its member writes with: a region takes its language's format.
    /// </remarks>
    [Fact]
    public void Fields_OneForEachFormat_SharedWithTheBase()
    {
        const string Template = """
            {
              "a": "{n}", "@a": { "placeholders": { "n": { "type": "num", "format": "currency", "optionalParameters": { "name": "EUR" } } } },
              "b": "{n}!", "@b": { "placeholders": { "n": { "type": "num", "format": "currency", "optionalParameters": { "name": "EUR" } } } },
              "c": "x", "@c": { "placeholders": { "d": { "type": "DateTime", "format": "yMd" } } }
            }
            """;
        const string Japanese = """
            {
              "a": "{n} だ", "b": "{n} です", "c": "x",
              "@b": { "placeholders": { "n": { "format": "currency", "optionalParameters": { "name": "JPY" } } } }
            }
            """;
        const string Chinese = """
            { "a": "{n} 元", "b": "{n}!", "c": "x", "@a": { "placeholders": { "n": { "format": "compact" } } } }
            """;

        Result result = Run(
            Declaration,
            ("app_en.arb", Template),
            ("app_ja.arb", Japanese),
            ("app_zh.arb", Chinese),
            ("app_zh_TW.arb", """{ "a": "{n} 圓" }""")
        );

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string source = result.Sources["Demo.AppStrings.g.cs"];
        Assert.Contains("this.format0 = global::XylemUI.NumberFormatter.Currency(tables, \"EUR\");", source, StringComparison.Ordinal);
        Assert.DoesNotContain("format1", source, StringComparison.Ordinal);
        Assert.Equal(4, Count(source, "this.format0.Of(n)"));
        string ja = result.Sources["Demo.AppStrings.Ja.g.cs"];
        Assert.Contains("this.own0 = global::XylemUI.NumberFormatter.Currency(tables, \"JPY\");", ja, StringComparison.Ordinal);
        Assert.Equal(2, Count(ja, "this.format0.Of(n)"));
        Assert.Equal(2, Count(ja, "this.own0.Of(n)"));
        Assert.DoesNotContain("own1", ja, StringComparison.Ordinal);
        string compact = "own0 = global::XylemUI.NumberFormatter.Compact(tables, global::XylemUI.CompactStyle.Short);";
        Assert.Contains(compact, result.Sources["Demo.AppStrings.Zh.g.cs"], StringComparison.Ordinal);
        string zhTW = result.Sources["Demo.AppStrings.ZhTW.g.cs"];
        Assert.Contains(compact, zhTW, StringComparison.Ordinal);
        Assert.Equal(2, Count(zhTW, "this.own0.Of(n)"));

        static int Count(string text, string part) => (text.Length - text.Replace(part, string.Empty, StringComparison.Ordinal).Length) / part.Length;
    }

    /// <summary>
    /// A plural's value with a format writes <c>{count}</c> in that format, and <c>#</c> and the category as before, in the decimal
    /// format (design §4.11, "実装の 3 つ目が置いた形"); isCustomDateFormat false is no error.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose plural of an int with the format compact writes <c>{count}</c> and <c>#</c>; a second message with a
    ///   DateTime of yMd and isCustomDateFormat false.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No diagnostic. <c>{count}</c> is written with the field of compact, <c>#</c> with the tables' decimal format, and the category
    ///   is selected from the value.
    /// </remarks>
    [Fact]
    public void Plural_WithAFormat_WritesThePlaceholderInIt()
    {
        const string Template = """
            {
              "m": "{count, plural, one {{count} file (#)} other {{count} files (#)}}",
              "@m": { "placeholders": { "count": { "type": "int", "format": "compact" } } },
              "d": "{when}",
              "@d": { "placeholders": { "when": { "type": "DateTime", "format": "yMd", "isCustomDateFormat": false } } }
            }
            """;

        Result result = Run(Declaration, ("app_en.arb", Template));

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string source = result.Sources["Demo.AppStrings.g.cs"];
        Assert.Contains(
            "this.format0 = global::XylemUI.NumberFormatter.Compact(tables, global::XylemUI.CompactStyle.Short);",
            source,
            StringComparison.Ordinal
        );
        Assert.Contains("AppendFormatted(this.format0.Of(count));", source, StringComparison.Ordinal);
        Assert.Contains("AppendFormatted(this.Tables.DecimalFormat.Of(count));", source, StringComparison.Ordinal);
        Assert.Contains("switch (this.Tables.Plurals.Select(count))", source, StringComparison.Ordinal);
    }

    /// <summary>
    /// The warnings of the translations (XYLEM025, XYLEM026): a message the template does not have, a key of
    /// <c>@@x-xylem-untranslated</c> the template does not have, and a message a language does not translate; a message it lists in
    /// <c>@@x-xylem-untranslated</c>, one a region leaves to its language, and one a region of the template's language leaves to the
    /// template are not warned of. The files are still written.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template with the title and the version; ja with the title, the message extra, and a list of the version and the key
    ///   gone; zh with the title alone; zh-TW and en-GB with no message.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - Three warnings: XYLEM025 for ja's extra, XYLEM025 for ja's listed gone, and XYLEM026 for zh's version. The files are
    ///   written and compile.
    /// </remarks>
    [Fact]
    public void Warnings_OfTheTranslations()
    {
        Result result = Run(
            Declaration,
            ("app_en.arb", """{ "title": "Settings", "version": "Version" }"""),
            ("app_ja.arb", """{ "@@x-xylem-untranslated": ["version", "gone"], "title": "設定", "extra": "余分" }"""),
            ("app_zh.arb", """{ "title": "设置" }"""),
            ("app_zh_TW.arb", "{}"),
            ("app_en_GB.arb", "{}")
        );

        string[] found = [.. result.GeneratorDiagnostics.Select(static d => d.Id + " " + d.Severity + " " + d.GetMessage())];
        Assert.Equal(3, found.Length);
        Assert.Contains(found, static d =>
            d.StartsWith("XYLEM025 Warning", StringComparison.Ordinal) && d.Contains("'extra'", StringComparison.Ordinal)
        );
        Assert.Contains(found, static d =>
            d.StartsWith("XYLEM025 Warning", StringComparison.Ordinal) && d.Contains("'gone'", StringComparison.Ordinal)
        );
        Assert.Contains(found, static d =>
            d.StartsWith("XYLEM026 Warning", StringComparison.Ordinal) && d.Contains("'zh'", StringComparison.Ordinal)
        );
        Assert.Empty(result.CompilerErrors);
        Assert.Contains("Demo.AppStrings.ZhTW.g.cs", result.Sources.Keys);
    }

    /// <summary>
    /// A template's message that an error leaves out gets no XYLEM025 in its translation beside the template's error: the dictionary
    /// stops after the template's errors, before it reads a translation.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message <c>m</c> breaks the syntax (XYLEM018), whose key makes no member (XYLEM017), or whose placeholder
    ///   has no type (XYLEM020), and a translation of <c>m</c>.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - The template's error alone each time.
    /// </remarks>
    /// <param name="key">The message's key.</param>
    /// <param name="text">The template's text.</param>
    /// <param name="id">The template's error.</param>
    [Theory]
    [InlineData("m", "a } b", "XYLEM018")]
    [InlineData("use", "x", "XYLEM017")]
    [InlineData("m", "{n}", "XYLEM020")]
    public void TemplateError_IsNotFollowedByAWarningOfItsTranslation(string key, string text, string id)
    {
        string message = SymbolDisplay.FormatLiteral(key, quote: true) + ": " + SymbolDisplay.FormatLiteral(text, quote: true);
        Result result = Run(
            Declaration,
            ("app_en.arb", "{ " + message + " }"),
            ("app_ja.arb", "{ " + SymbolDisplay.FormatLiteral(key, quote: true) + ": \"x\" }")
        );

        Assert.Equal(id, Assert.Single(result.GeneratorDiagnostics).Id);
    }

    /// <summary>
    /// A Directory is read with either separator and with <c>..</c>, relative to the project's folder, and compares with the files'
    /// folders without case on Windows and macOS; two dictionaries may read one folder.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The files of the first test in sub/strings under the project's folder.
    ///
    /// Steps:
    /// - Run the generator with the Directory <c>sub\strings</c>, <c>sub/./x/../strings/</c>, and <c>SUB/Strings</c>; then with two
    ///   attributes of the Directory <c>sub/strings</c>.
    ///
    /// Expected:
    /// - No diagnostic for the first two, and the base's file. The third finds the files on Windows and macOS, and is XYLEM016 on the
    ///   other systems. The two attributes give two dictionaries of the same messages.
    /// </remarks>
    [Fact]
    public void Directory_TakesEitherSeparatorAndTheFileSystemsCase()
    {
        (string Name, string Text)[] files = [("../sub/strings/app_en.arb", English), ("../sub/strings/app_ja.arb", Japanese)];
        foreach (string directory in (string[])["sub\\\\strings", "sub/./x/../strings/"])
        {
            Result result = Run("[assembly: XylemUI.Messages(\"AppStrings\", Template = \"en\", Directory = \"" + directory + "\")]", files);
            Assert.Empty(result.GeneratorDiagnostics);
            Assert.Contains("Demo.AppStrings.g.cs", result.Sources.Keys);
        }

        Result cased = Run("[assembly: XylemUI.Messages(\"AppStrings\", Template = \"en\", Directory = \"SUB/Strings\")]", files);
        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
        {
            Assert.Empty(cased.GeneratorDiagnostics);
        }
        else
        {
            AssertError("XYLEM016", "names the Directory 'SUB/Strings', which has no ARB file", cased);
        }

        Result two = Run(
            "[assembly: XylemUI.Messages(\"AppStrings\", Template = \"en\", Directory = \"sub/strings\")]\n"
                + "[assembly: XylemUI.Messages(\"OtherStrings\", Template = \"en\", Directory = \"sub/strings\")]",
            files
        );
        Assert.Empty(two.GeneratorDiagnostics);
        Assert.Empty(two.CompilerErrors);
        Assert.Contains("public virtual string Title => \"Settings\";", two.Sources["Demo.AppStrings.g.cs"], StringComparison.Ordinal);
        Assert.Contains("public virtual string Title => \"Settings\";", two.Sources["Demo.OtherStrings.g.cs"], StringComparison.Ordinal);
    }

    /// <summary>
    /// The JSON reader takes a byte order mark and a surrogate pair written as two escapes, and refuses a surrogate alone and an
    /// escape of fewer than 4 hexadecimal digits (XYLEM012).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template with a byte order mark and the title <c>\ud83d\ude00</c>; templates whose title is <c>\ud83d</c>, <c>\ude00x</c>,
    ///   and <c>\u12G4</c>.
    ///
    /// Steps:
    /// - Run the generator on each.
    ///
    /// Expected:
    /// - The first gives the title 😀 and no diagnostic; each other gives one XYLEM012.
    /// </remarks>
    [Fact]
    public void Json_SurrogatesAndTheByteOrderMark()
    {
        Result emoji = Run(Declaration, ("app_en.arb", "\uFEFF{ \"title\": \"\\ud83d\\ude00\" }"));
        Assert.Empty(emoji.GeneratorDiagnostics);
        Assert.Contains("public virtual string Title => \"\U0001F600\";", emoji.Sources["Demo.AppStrings.g.cs"], StringComparison.Ordinal);
        foreach (string title in (string[])["\\ud83d", "\\ude00x", "\\u12G4"])
        {
            Result result = Run(Declaration, ("app_en.arb", "{ \"title\": \"" + title + "\" }"));
            Assert.Equal("XYLEM012", Assert.Single(result.GeneratorDiagnostics).Id);
        }
    }

    /// <summary>
    /// The JSON and the selects nest 64 levels at most: a deeper file is XYLEM012 and a deeper text XYLEM018, and a file or a text
    /// nested 100,000 levels deep reports the same error and does not overflow the stack.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Files nested 64, 65, and 100,000 levels deep (the file's object and the arrays in it); texts of 64, 65, and 100,000 nested
    ///   selects.
    ///
    /// Steps:
    /// - Run the generator on each.
    ///
    /// Expected:
    /// - 64 levels: no error of the nesting (an array is no message, XYLEM012 for that; a text of 64 selects compiles). 65 and
    ///   100,000: the error of the nesting.
    /// </remarks>
    [Fact]
    public void Nesting_StopsAt64Levels()
    {
        foreach (int depth in (int[])[64, 65, 100_000])
        {
            Result json = Run(Declaration, ("app_en.arb", "{ \"title\": " + new string('[', depth - 1) + new string(']', depth - 1) + " }"));
            Diagnostic error = Assert.Single(json.GeneratorDiagnostics);
            Assert.Equal("XYLEM012", error.Id);
            Assert.Equal(depth > 64, error.GetMessage().Contains("deeper than 64 levels", StringComparison.Ordinal));

            string text = string.Concat(Enumerable.Repeat("{g, select, other {", depth)) + "x" + new string('}', 2 * depth);
            Result select = Run(Declaration, ("app_en.arb", "{ \"m\": \"" + text + "\" }"));
            if (depth > 64)
            {
                AssertError("XYLEM018", "the selects nest deeper than 64 levels", select);
            }
            else
            {
                Assert.Empty(select.GeneratorDiagnostics);
                Assert.Empty(select.CompilerErrors);
            }
        }
    }

    /// <summary>
    /// A plural's message reads # as its number, ''# and '# quoted as the character, and # in a select inside it, or anywhere outside a
    /// plural or a selectordinal, as the character (design §4.11, "#", "入れ子の select の中の #", "エスケープ"); the selectors are
    /// =N, read as a number, and the categories' keywords.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read <c>{n, plural, offset:2 =0 {none} =1.5 {x} one {# '#' ''#} other {{g, select, other {#}}}}</c>, and <c>a # b</c>.
    ///
    /// Expected:
    /// - A plural of n with the offset 2, not ordinal, and four cases: =0, =1.5, one, other. one's message is a # of n less 2, then
    ///   the text " # '" and a # of n; other's is a select whose message is the text "#". The text outside is the characters.
    /// </remarks>
    [Fact]
    public void Plural_ReadsNumbersSelectorsAndPounds()
    {
        PluralPart plural = Assert.IsType<PluralPart>(
            Assert.Single(MessagePattern.Parse("{n, plural, offset:2 =0 {none} =1.5 {x} one {# '#' ''#} other {{g, select, other {#}}}}"))
        );

        Assert.Equal(("n", false, 2L), (plural.Name, plural.Ordinal, plural.Offset));
        Assert.Equal([0m, 1.5m, null, null], plural.Cases.Select(static c => c.Exact));
        Assert.Equal([null, null, "one", "other"], plural.Cases.Select(static c => c.Category));
        List<MessagePart> one = plural.Cases[2].Message;
        Assert.Equal(3, one.Count);
        Assert.Equal(("n", 2L), (Assert.IsType<PoundPart>(one[0]).Name, ((PoundPart)one[0]).Offset));
        Assert.Equal(" # '", Assert.IsType<TextPart>(one[1]).Text);
        _ = Assert.IsType<PoundPart>(one[2]);
        SelectPart select = Assert.IsType<SelectPart>(Assert.Single(plural.Cases[3].Message));
        Assert.Equal("#", Assert.IsType<TextPart>(Assert.Single(Assert.Single(select.Cases).Message)).Text);
        Assert.Equal("a # b", Assert.IsType<TextPart>(Assert.Single(MessagePattern.Parse("a # b"))).Text);
    }

    /// <summary>
    /// A plural compiles to the =N comparisons with the value before the offset, then a switch on the category of the value less the
    /// offset; a decimal's category is that of its Round; a selectordinal selects with the ordinal rules; # writes the value less the
    /// offset with the decimal format. An untyped placeholder of a plural or a selectordinal is a long.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template with guests (offset:1, =0, one, other), distance (a num: one, other), and place (an untyped selectordinal).
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No diagnostic; the parameters long count, decimal km, long n; the code holds the lines below.
    /// </remarks>
    [Fact]
    public void Plural_CompilesToComparisonsAndASwitch()
    {
        const string Template = """
            {
              "guests": "{count, plural, offset:1 =0 {nobody} one {# guest} other {# guests}}",
              "distance": "{km, plural, one {# km} other {# kms}}",
              "@distance": { "placeholders": { "km": { "type": "num" } } },
              "place": "{n, selectordinal, one {#st} two {#nd} few {#rd} other {#th}}"
            }
            """;

        Result result = Run(Declaration, ("app_en.arb", Template));

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string source = result.Sources["Demo.AppStrings.g.cs"];
        string[] lines =
        [
            "public virtual string Guests(long count)",
            "if (count == 0L)",
            "switch ((count >= -9223372036854775807L ? this.Tables.Plurals.Select(count - 1L) : outsideOfLong.Select(this.Tables.Plurals, count, 1L)))",
            "case global::XylemUI.PluralCategory.One:",
            "text.AppendFormatted((count >= -9223372036854775807L ? this.Tables.DecimalFormat.Of(count - 1L)"
                + " : outsideOfLong.Of(this.Tables.DecimalFormat, count, 1L)));",
            "file static class outsideOfLong",
            "public virtual string Distance(decimal km)",
            "switch (this.Tables.Plurals.Select(this.Tables.DecimalFormat.Round(km)))",
            "public virtual void Place(ref global::XylemUI.NodeTextWriter writer, long n)",
            "switch (this.Tables.Plurals.SelectOrdinal(n))",
        ];
        foreach (string line in lines)
        {
            Assert.Contains(line, source, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// XYLEM018 for a plural or a selectordinal: white space after the = of =N, a selector that is neither =N nor a category's
    /// keyword, an =N or a keyword given twice, an =N with an exponent or of infinity, no other, and an offset that is not a whole
    /// number of a long (a fraction, an exponent, none, one out of range). ICU's grammar takes some of them (design §4.11).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message is the row's text.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - One error XYLEM018 whose message names the condition, and no file written.
    /// </remarks>
    /// <param name="text">The message's text.</param>
    /// <param name="part">The condition the message names.</param>
    [Theory]
    [InlineData("{n, plural, = 1 {a} other {b}}", "which is no =N with a number after the = and no white space")]
    [InlineData("{n, plural, =x {a} other {b}}", "which is no =N with a number after the = and no white space")]
    [InlineData("{n, plural, foo {a} other {b}}", "which is no =N and none of zero, one, two, few, many, and other")]
    [InlineData("{n, plural, =1 {a} =1.0 {b} other {c}}", "has the value =1.0 twice")]
    [InlineData("{n, plural, one {a} one {b} other {c}}", "has the selector 'one' twice")]
    [InlineData("{n, plural, one {a}}", "has no selector 'other'")]
    [InlineData("{n, plural, on {a} other {b}}", "which is no =N and none of zero, one, two, few, many, and other")]
    [InlineData("{n, selectordinal, foo {a} other {b}}", "which is no =N and none of zero, one, two, few, many, and other")]
    [InlineData("{n, plural, =1e3 {a} other {b}}", "which is no =N with a number after the = and no white space")]
    [InlineData("{n, plural, =\u221E {a} other {b}}", "which is no =N with a number after the = and no white space")]
    [InlineData("{n, plural, offset:1.5 other {a}}", "is not a whole number of a long")]
    [InlineData("{n, plural, offset:1.0 other {a}}", "is not a whole number of a long")]
    [InlineData("{n, plural, offset:1e1 other {a}}", "is not a whole number of a long")]
    [InlineData("{n, plural, offset: other {a}}", "is not a whole number of a long")]
    [InlineData("{n, plural, offset:9223372036854775808 other {a}}", "is not a whole number of a long")]
    [InlineData("{n, selectordinal, offset:-1.5 other {a}}", "is not a whole number of a long")]
    [InlineData("{n, plural other {a}}", "has no ',' before its selectors")]
    public void Xylem018_APluralThatBreaksTheSyntax(string text, string part) =>
        AssertError("XYLEM018", part, Run(Declaration, ("app_en.arb", "{ \"m\": " + SymbolDisplay.FormatLiteral(text, quote: true) + " }")));

    /// <summary>
    /// XYLEM020 for a plural or a selectordinal: a plural takes a whole number or a decimal, a selectordinal a whole number; and a
    /// placeholder that a select and a plural both use.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message is the row's, with the row's type for n.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - One error XYLEM020 whose message names the condition, and no file written.
    /// </remarks>
    /// <param name="text">The message's text.</param>
    /// <param name="type">The type of n, or empty for none.</param>
    /// <param name="part">The condition the message names.</param>
    [Theory]
    [InlineData("{n, plural, other {a}}", "String", "is the value of a plural, which takes a whole number or a decimal, and has the type 'String'")]
    [InlineData("{n, plural, other {a}}", "double", "is the value of a plural, which takes a whole number or a decimal, and has the type 'double'")]
    [InlineData("{n, selectordinal, other {a}}", "num", "is the value of a selectordinal, which takes a whole number, and has the type 'num'")]
    [InlineData("{n, select, a {x} other {y}} {n, plural, other {z}}", "", "is the value of a select, which takes a string, and has the type 'long'")]
    public void Xylem020_APluralOfAWrongType(string text, string type, string part)
    {
        string metadata = type.Length == 0 ? string.Empty : ", \"@m\": { \"placeholders\": { \"n\": { \"type\": \"" + type + "\" } } }";
        AssertError(
            "XYLEM020",
            part,
            Run(Declaration, ("app_en.arb", "{ \"m\": " + SymbolDisplay.FormatLiteral(text, quote: true) + metadata + " }"))
        );
    }

    /// <summary>
    /// XYLEM021 for a plural: a translation that chooses by the template's plural value with a selectordinal or a select, and one
    /// that uses a decimal plural's value in a selectordinal.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message m is a plural of n, of the row's type, and a translation whose m is the row's.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - One error XYLEM021 whose message names the condition, and no file written.
    /// </remarks>
    /// <param name="type">The type of n.</param>
    /// <param name="translation">The translation's text.</param>
    /// <param name="part">The condition the message names.</param>
    [Theory]
    [InlineData("int", "{n, selectordinal, other {a}}", "as the value of a selectordinal, and the template uses it as the value of a plural")]
    [InlineData("int", "{n, select, a {x} other {y}}", "as the value of a select, which takes a string")]
    [InlineData("num", "{n, selectordinal, other {a}}", "as the value of a selectordinal, which takes a whole number")]
    public void Xylem021_ATranslationThatChoosesAnotherWay(string type, string translation, string part)
    {
        string template = "{ \"m\": \"{n, plural, one {#} other {#}}\", \"@m\": { \"placeholders\": { \"n\": { \"type\": \"" + type + "\" } } } }";
        string text = "{ \"m\": " + SymbolDisplay.FormatLiteral(translation, quote: true) + " }";
        AssertError("XYLEM021", part, Run(Declaration, ("app_en.arb", template), ("app_ja.arb", text)));
    }

    /// <summary>
    /// XYLEM023 and XYLEM024: a plural or a selectordinal that writes a category the locale's rules never select, and one that leaves
    /// out a category they select; other and =N count as no category, and the code is still written. Root's rules (other alone) go
    /// with a locale no entry of CLDR has.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The template en with a plural of one, few, and other, and a selectordinal of one and other; pl, whose cardinal rules select
    ///   one, few, many, and other, translating the plural with one and other alone and the selectordinal with other.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - Warnings only: XYLEM023 for en's few (en selects one and other); XYLEM024 for en's ordinal two and few; XYLEM024 for pl's few
    ///   and many. The files are written and compile.
    /// </remarks>
    [Fact]
    public void Categories_WarnOfWhatTheLocaleDoesNotSelectOrNeeds()
    {
        Result result = Run(
            Declaration,
            ("app_en.arb", """{ "m": "{n, plural, =0 {z} one {a} few {b} other {c}}", "o": "{n, selectordinal, one {#st} other {#th}}" }"""),
            ("app_pl.arb", """{ "m": "{n, plural, one {a} other {c}}", "o": "{n, selectordinal, other {#.}}" }""")
        );

        string[] found =
        [
            .. result.GeneratorDiagnostics.Select(static d => d.Id + " " + d.Severity + " " + d.GetMessage()).Order(StringComparer.Ordinal),
        ];
        Assert.Equal(5, found.Length);
        Assert.Contains(found, static d =>
            d.StartsWith("XYLEM023 Warning", StringComparison.Ordinal)
            && d.Contains("locale 'en' gives the plural of 'n' the category 'few'", StringComparison.Ordinal)
        );
        Assert.Contains(found, static d =>
            d.StartsWith("XYLEM024 Warning", StringComparison.Ordinal)
            && d.Contains("locale 'en' gives the selectordinal of 'n' no category 'two'", StringComparison.Ordinal)
        );
        Assert.Contains(found, static d =>
            d.StartsWith("XYLEM024 Warning", StringComparison.Ordinal)
            && d.Contains("locale 'en' gives the selectordinal of 'n' no category 'few'", StringComparison.Ordinal)
        );
        Assert.Contains(found, static d =>
            d.StartsWith("XYLEM024 Warning", StringComparison.Ordinal)
            && d.Contains("locale 'pl' gives the plural of 'n' no category 'few'", StringComparison.Ordinal)
        );
        Assert.Contains(found, static d =>
            d.StartsWith("XYLEM024 Warning", StringComparison.Ordinal)
            && d.Contains("locale 'pl' gives the plural of 'n' no category 'many'", StringComparison.Ordinal)
        );
        Assert.Empty(result.CompilerErrors);
        Assert.Contains("Demo.AppStrings.Pl.g.cs", result.Sources.Keys);
    }

    /// <summary>
    /// The plural categories the generator's table gives each entry of <c>CldrLocales</c> are the ones Core's <c>PluralRules</c>
    /// selects (design §4.11, "区分の一覧").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table tools/CldrTableGen wrote.
    ///
    /// Steps:
    /// - For each entry, select the cardinal category of the whole numbers 0 to 1,000, the powers of 10 to 10^18, and the decimals 0.0
    ///   to 10.0 with 1 to 3 fraction digits, and the ordinal category of the whole numbers 0 to 1,000 and the powers of 10.
    ///
    /// Expected:
    /// - The categories selected are the table's, for each entry, cardinal and ordinal.
    /// </remarks>
    [Fact]
    public void CategoryTables_AreCoresRules()
    {
        for (int i = 0; i < CldrLocaleTable.Tags.Length; i++)
        {
            PluralRules rules = CldrLocales.All[i].Plurals;
            var cardinal = new HashSet<PluralCategory>();
            var ordinal = new HashSet<PluralCategory>();
            for (long n = 0; n <= 1000; n++)
            {
                _ = cardinal.Add(rules.Select(n));
                _ = ordinal.Add(rules.SelectOrdinal(n));
            }

            for (long n = 10; n <= 1_000_000_000_000_000_000; n *= 10)
            {
                _ = cardinal.Add(rules.Select(n));
                _ = ordinal.Add(rules.SelectOrdinal(n));
            }

            for (int scale = 1; scale <= 3; scale++)
            {
                for (int n = 0; n <= 10 * (int)Math.Pow(10, scale); n++)
                {
                    _ = cardinal.Add(rules.Select(new decimal(n, 0, 0, false, (byte)scale)));
                }
            }

            Assert.Equal(CldrLocaleTable.CardinalCategories[i], Names(cardinal));
            Assert.Equal(CldrLocaleTable.OrdinalCategories[i], Names(ordinal));
        }

        static string Names(HashSet<PluralCategory> categories) =>
            string.Join(" ", categories.Order().Select(static c => c.ToString().ToLowerInvariant()));
    }

    /// <summary>
    /// An offset is a whole number of a long, with or without a sign, on a plural and on a selectordinal, and the code of the greatest
    /// and the least compiles; so does an =N out of a long's range (design §4.11, "offset: の値").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message has the row's kind and offset, and an =N over long.MaxValue.
    ///
    /// Steps:
    /// - Read the message; run the generator and compile the result.
    ///
    /// Expected:
    /// - The offset is the row's number, and nothing is reported.
    /// </remarks>
    /// <param name="kind">plural or selectordinal.</param>
    /// <param name="text">The offset's text.</param>
    /// <param name="offset">The offset.</param>
    [Theory]
    [InlineData("plural", "-1", -1)]
    [InlineData("plural", "+2", 2)]
    [InlineData("plural", "-9223372036854775808", long.MinValue)]
    [InlineData("plural", "9223372036854775807", long.MaxValue)]
    [InlineData("selectordinal", "1", 1)]
    [InlineData("selectordinal", " -1", -1)]
    [InlineData("selectordinal", "-9223372036854775808", long.MinValue)]
    [InlineData("selectordinal", "9223372036854775807", long.MaxValue)]
    public void Offset_IsAnyWholeNumberOfALong(string kind, string text, long offset)
    {
        string message = "{n, " + kind + ", offset:" + text + " =99999999999999999999 {a} one {#} two {#} few {#} other {#}}";
        PluralPart plural = Assert.IsType<PluralPart>(Assert.Single(MessagePattern.Parse(message)));
        Assert.Equal(offset, plural.Offset);

        Result result = Run(Declaration, ("app_en.arb", "{ \"m\": \"" + message.Replace("two {#} few {#} ", Extra(kind)) + "\" }"));
        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);

        // English selects no two and no few of a plural.
        static string Extra(string kind) => kind == "plural" ? string.Empty : "two {#} few {#} ";
    }

    /// <summary>
    /// A file has the class of the differences outside of a long only when a member calls it, with the methods called and a name that
    /// no placeholder has; a decimal's difference is not a long's, and calls none of it (design §4.11, "offset: の値").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template with the row's message, and a translation of it without a placeholder's choice.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - The template's file has the row's methods in the class of the row's name, or no class; the translation's file has none.
    /// </remarks>
    /// <param name="text">The template's message.</param>
    /// <param name="type">The type of the placeholder.</param>
    /// <param name="methods">The methods, or empty.</param>
    /// <param name="name">The name of the class.</param>
    [Theory]
    [InlineData("{n, plural, one {a} other {b}}", "int", "", "outsideOfLong")]
    [InlineData("{n, plural, offset:0 one {#} other {#}}", "int", "", "outsideOfLong")]
    [InlineData("{n, plural, offset:1 one {#} other {#}}", "num", "", "outsideOfLong")]
    [InlineData("{n, plural, offset:1 one {a} other {b}}", "int", "Select", "outsideOfLong")]
    [InlineData("{n, plural, offset:1 one {a} other {#}}", "int", "Select Of", "outsideOfLong")]
    [InlineData("{n, selectordinal, offset:1 one {a} two {a} few {a} other {a}}", "int", "SelectOrdinal", "outsideOfLong")]
    [InlineData("{outsideOfLong, plural, offset:1 one {a} other {#}}", "int", "Select Of", "outsideOfLong1")]
    public void Offset_WritesTheClassOfWhatItCalls(string text, string type, string methods, string name)
    {
        string value = text[1..text.IndexOf(',', StringComparison.Ordinal)];
        string metadata = "\", \"@m\": { \"placeholders\": { \"" + value + "\": { \"type\": \"" + type + "\" } } } }";
        Result result = Run(Declaration, ("app_en.arb", "{ \"m\": \"" + text + metadata), ("app_ja.arb", "{ \"m\": \"{" + value + "}\" }"));

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string source = result.Sources["Demo.AppStrings.g.cs"];
        Assert.Equal(methods.Length > 0, source.Contains("file static class " + name + "\n", StringComparison.Ordinal));
        string[] found = [.. OutsideMethods.Where(m => source.Contains(" " + m + "(global::", StringComparison.Ordinal))];
        Assert.Equal(methods, string.Join(" ", found));
        Assert.DoesNotContain("file static class", result.Sources["Demo.AppStrings.Ja.g.cs"], StringComparison.Ordinal);
    }

    /// <summary>
    /// The generated code of an offset takes the long's path for the last value whose difference a long holds, and the other path for
    /// the next value (design §4.11, "offset: の値").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template with a plural of the row's offset.
    ///
    /// Steps:
    /// - Run the generator; compare the bound in the code with the one BigInteger gives.
    ///
    /// Expected:
    /// - The bound's value less the offset is in a long, and the next value's is not.
    /// </remarks>
    /// <param name="offset">The offset.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(14)]
    [InlineData(long.MaxValue)]
    [InlineData(-1)]
    [InlineData(-14)]
    [InlineData(long.MinValue)]
    public void Offset_TakesALongUpToTheLastDifferenceItHolds(long offset)
    {
        string number = offset.ToString(CultureInfo.InvariantCulture);
        Result result = Run(Declaration, ("app_en.arb", "{ \"m\": \"{n, plural, offset:" + number + " one {a} other {b}}\" }"));

        // A code of Select, "(n >= -9223372036854775807L ? ...": the bound is the third word.
        string source = result.Sources["Demo.AppStrings.g.cs"];
        string[] words = source[source.IndexOf("switch ((n ", StringComparison.Ordinal)..].Split(' ');
        Assert.Equal(offset > 0 ? ">=" : "<=", words[2]);
        var bound = System.Numerics.BigInteger.Parse(words[3].TrimEnd('L'), CultureInfo.InvariantCulture);
        Assert.InRange(bound - offset, long.MinValue, long.MaxValue);
        System.Numerics.BigInteger next = bound + (offset > 0 ? -1 : 1) - offset;
        Assert.True(next < long.MinValue || next > long.MaxValue, "The long's path ends before " + bound + ".");
    }

    /// <summary>
    /// The numbers the reader takes where ICU's grammar takes a number (design §4.11, "実装の 2 つ目が置いた形"): an =N with a sign, a
    /// leading zero, or a point at either end; an offset with white space after the colon or a plus sign.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read the row's message.
    ///
    /// Expected:
    /// - The plural's first =N, or its offset, is the row's number.
    /// </remarks>
    /// <param name="text">The message.</param>
    /// <param name="exact">The first =N, or null for none.</param>
    /// <param name="offset">The offset.</param>
    [Theory]
    [InlineData("{n, plural, =+1 {a} other {b}}", "1", 0)]
    [InlineData("{n, plural, =01 {a} other {b}}", "1", 0)]
    [InlineData("{n, plural, =.5 {a} other {b}}", "0.5", 0)]
    [InlineData("{n, plural, =1. {a} other {b}}", "1", 0)]
    [InlineData("{n, plural, =-1 {a} other {b}}", "-1", 0)]
    [InlineData("{n, plural, offset: 1 other {b}}", null, 1)]
    [InlineData("{n, plural, offset:+1 other {b}}", null, 1)]
    public void Numbers_ReadAsTheDesignSays(string text, string? exact, long offset)
    {
        PluralPart plural = Assert.IsType<PluralPart>(Assert.Single(MessagePattern.Parse(text)));
        Assert.Equal(exact is null ? null : decimal.Parse(exact, CultureInfo.InvariantCulture), plural.Cases[0].Exact);
        Assert.Equal(offset, plural.Offset);
    }

    /// <summary>
    /// The category warnings point at the message's text, not at the selector, and a locale CLDR does not have takes root's
    /// categories, other alone, so that its one is XYLEM023 beside the locale's XYLEM027 (design §4.11, "実装の 2 つ目が置いた形").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template en whose m is a plural of one, few, and other on line 2; a translation zxx whose m is a plural of one and other.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - XYLEM023 for en's few, at line 2, column 8 (the 0-based 7), the quote that opens the message's text, not the selector's place;
    ///   XYLEM027 for zxx, and XYLEM023 for zxx's one.
    /// </remarks>
    [Fact]
    public void CategoryWarnings_PointAtTheTextAndTakeRootsCategories()
    {
        Result result = Run(
            Declaration,
            ("app_en.arb", "{\n  \"m\": \"{n, plural, one {a} few {b} other {c}}\"\n}"),
            ("app_zxx.arb", "{ \"@@locale\": \"zxx\", \"m\": \"{n, plural, one {a} other {c}}\" }")
        );

        string[] found = [.. result.GeneratorDiagnostics.Select(static d => d.Id + " " + d.GetMessage()).Order(StringComparer.Ordinal)];
        Assert.Equal(3, found.Length);
        Assert.Contains(found, static d => d.StartsWith("XYLEM023", StringComparison.Ordinal) && d.Contains("'en'", StringComparison.Ordinal));
        Assert.Contains(found, static d => d.StartsWith("XYLEM023", StringComparison.Ordinal) && d.Contains("'zxx'", StringComparison.Ordinal));
        Assert.Contains(found, static d => d.StartsWith("XYLEM027", StringComparison.Ordinal) && d.Contains("'zxx'", StringComparison.Ordinal));
        Diagnostic english = result.GeneratorDiagnostics.Single(d => d.Id == "XYLEM023" && d.GetMessage().Contains("'en'", StringComparison.Ordinal));
        FileLinePositionSpan span = english.Location.GetLineSpan();
        Assert.Equal(("app_en.arb", new LinePosition(1, 7)), (Path.GetFileName(span.Path), span.StartLinePosition));
    }

    /// <summary>
    /// A plural or a selectordinal with no category but other selects none and rounds nothing: the values the =N leave write other's
    /// message (design §4.11, "other だけの複数形"). One with another category selects.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template of the row's locale whose message is the row's, with the row's type for n.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No diagnostic. The code calls Select, SelectOrdinal, and Round only when the row says it does.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    /// <param name="text">The message.</param>
    /// <param name="type">The type of n.</param>
    /// <param name="selects">Whether the code selects a category.</param>
    [Theory]
    [InlineData("ja", "{n, plural, other {#}}", "int", false)]
    [InlineData("ja", "{n, plural, =0 {z} =1 {o} other {#}}", "int", false)]
    [InlineData("ja", "{n, plural, offset:1 =0 {z} other {#}}", "int", false)]
    [InlineData("ja", "{n, plural, other {#}}", "num", false)]
    [InlineData("ja", "{n, selectordinal, other {#}}", "int", false)]
    [InlineData("ja", "{g, select, a {{n, plural, other {#}}} other {b}}", "int", false)]
    [InlineData("en", "{n, plural, one {a} other {#}}", "num", true)]
    [InlineData("en", "{n, plural, =0 {z} one {a} other {#}}", "int", true)]
    [InlineData("en", "{n, selectordinal, one {a} two {b} few {c} other {#}}", "int", true)]
    public void OtherAlone_SelectsNoCategory(string locale, string text, string type, bool selects)
    {
        string types = "\", \"@m\": { \"placeholders\": { \"n\": { \"type\": \"" + type + "\" } } } }";
        Result result = Run(
            Declaration.Replace("\"en\"", "\"" + locale + "\""),
            ("app_" + locale + ".arb", "{ \"@@locale\": \"" + locale + "\", \"m\": \"" + text + types)
        );

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string source = result.Sources["Demo.AppStrings.g.cs"];
        Assert.Equal(selects, source.Contains("this.Tables.Plurals.Select", StringComparison.Ordinal));
        Assert.Equal(selects && type == "num", source.Contains(".Round(", StringComparison.Ordinal));
    }

    /// <summary>
    /// A member whose text, the template's or a translation's, takes an offset from a decimal says in its XML docs that it throws
    /// <see cref="OverflowException"/>; one of a long, or of a decimal with no offset, does not (design §4.11, "offset: の値").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template en and a translation ja of the row's messages, with the row's type for n.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - Both members of the base (the string and the writer forms) have the exception when the row names placeholders, and it names
    ///   them; otherwise neither has it.
    /// </remarks>
    /// <param name="template">The template's message.</param>
    /// <param name="translation">The translation's message.</param>
    /// <param name="type">The type of n.</param>
    /// <param name="names">The placeholders the exception names, or empty for none.</param>
    [Theory]
    [InlineData("{n, plural, offset:1 one {a} other {b}}", "{n, plural, other {b}}", "num", "n")]
    [InlineData("{n, plural, offset:-1 one {a} other {b}}", "{n, plural, other {b}}", "num", "n")]
    [InlineData("{n, plural, one {a} other {b}}", "{n, plural, offset:2 other {#}}", "num", "n")]
    [InlineData("{g, select, a {{n, plural, offset:1 one {a} other {b}}} other {c}}", "{n}", "num", "n")]
    [InlineData("{n, plural, one {a} other {b}}", "{n, plural, other {#}}", "num", "")]
    [InlineData("{n, plural, offset:1 one {a} other {b}}", "{n, plural, other {b}}", "int", "")]
    [InlineData("{n, plural, one {a} other {b}} {k, plural, offset:1 one {a} other {b}}", "{n}", "num", "k")]
    [InlineData("{k, plural, one {{n, plural, offset:1 one {a} other {b}}} other {c}}", "{n}", "num", "n")]
    [InlineData("{n, plural, offset:1 one {a} other {b}} {k, plural, offset:1 one {a} other {b}}", "{n}", "num", "n k")]
    [InlineData("{n, plural, offset:1 other {b}}", "{n}", "num", "")]
    [InlineData("{n, plural, offset:1 other {#}}", "{n}", "num", "n")]
    public void DecimalOffset_DocumentsTheOverflow(string template, string translation, string type, string names)
    {
        string types =
            "\", \"@m\": { \"placeholders\": { \"n\": { \"type\": \""
            + type
            + "\" }, \"k\": { \"type\": \"num\" }, \"g\": { \"type\": \"String\" } } } }";
        Result result = Run(Declaration, ("app_en.arb", "{ \"m\": \"" + template + types), ("app_ja.arb", "{ \"m\": \"" + translation + "\" }"));

        Assert.Empty(result.CompilerErrors);
        string source = result.Sources["Demo.AppStrings.g.cs"];
        string named = string.Join(", ", names.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static n => "<c>" + n + "</c>"));
        string line = "/// <exception cref=\"global::System.OverflowException\">The value of " + named + " less its offset";
        Assert.Equal(names.Length == 0 ? 0 : 2, source.Split("OverflowException").Length - 1);
        Assert.Equal(names.Length == 0 ? 0 : 2, source.Split(line).Length - 1);
        Assert.DoesNotContain("OverflowException", result.Sources["Demo.AppStrings.Ja.g.cs"], StringComparison.Ordinal);
    }

    /// <summary>
    /// XYLEM024 is not reported for a category all of whose values are an =N: the whole numbers of 0 or more whose difference from the
    /// offset, whatever its sign, is of the category. A decimal's category has no value that an =N takes whole, and is left out
    /// silently only when the offset puts it out of reach (design §4.11, "区分に届く値").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose only message is the row's, of the row's locale, with the row's type for n.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - A warning XYLEM024 for each of the row's categories, and nothing else.
    /// </remarks>
    /// <param name="locale">The locale.</param>
    /// <param name="type">The type of n.</param>
    /// <param name="style">The kind and the style before other.</param>
    /// <param name="missing">The categories warned of.</param>
    [Theory]
    [InlineData("en", "int", "plural,", "one")]
    [InlineData("en", "int", "plural, =0 {a}", "one")]
    [InlineData("en", "int", "plural, =1 {a}", "")]
    [InlineData("en", "int", "plural, =1.0 {a}", "")]
    [InlineData("en", "int", "plural, =0 {a} =1 {b}", "")]
    [InlineData("en", "int", "plural, offset:1 =1 {a}", "one")]
    [InlineData("en", "int", "plural, offset:1 =2 {a}", "one")]
    [InlineData("en", "int", "plural, offset:1 =0 {a} =2 {b}", "")]
    [InlineData("en", "int", "plural, offset:2 =3 {a}", "one")]
    [InlineData("en", "int", "plural, offset:2 =1 {a} =3 {b}", "")]
    [InlineData("en", "int", "plural, offset:-1", "one")]
    [InlineData("en", "int", "plural, offset:-1 =0 {a}", "")]
    [InlineData("en", "int", "plural, offset:-2", "")]
    [InlineData("en", "int", "plural, offset:9223372036854775807 =9223372036854775806 {a}", "")]
    [InlineData("en", "int", "plural, offset:9223372036854775807", "one")]
    [InlineData("en", "int", "plural, offset:-9223372036854775808", "")]
    [InlineData("en", "num", "plural, =0 {a} =1 {b}", "one")]
    [InlineData("en", "num", "plural, offset:-1 =0 {a}", "one")]
    [InlineData("en", "num", "plural, offset:-2", "")]
    [InlineData("fr", "int", "plural, =0 {a} =1 {b}", "many")]
    [InlineData("fr", "int", "plural, =1 {b}", "many one")]
    [InlineData("fr", "num", "plural, =0 {a} =1 {b}", "many one")]
    [InlineData("fr", "num", "plural, offset:-1", "many one")]
    [InlineData("fr", "num", "plural, offset:-2", "many")]
    [InlineData("cs", "int", "plural, one {a} few {b}", "")]
    [InlineData("cs", "num", "plural, one {a} few {b}", "many")]
    [InlineData("cs", "int", "plural, one {a} =2 {b} =3 {c}", "few")]
    [InlineData("cs", "int", "plural, one {a} =2 {b} =3 {c} =4 {d}", "")]
    [InlineData("ru", "int", "plural, =0 {a} =1 {b}", "few many one")]
    [InlineData("ar", "int", "plural, =0 {a} =1 {b} =2 {c}", "few many")]
    [InlineData("it", "int", "selectordinal, =8 {a} =11 {b} =80 {c}", "many")]
    [InlineData("it", "int", "selectordinal, =8 {a} =11 {b} =80 {c} =800 {d}", "")]
    [InlineData("en", "int", "selectordinal, offset:1 =0 {a} =1 {b} =2 {c} =3 {d}", "few one two")]
    public void Xylem024_IsOnlyOfACategoryTheExactValuesLeave(string locale, string type, string style, string missing)
    {
        const string Types = "\", \"@m\": { \"placeholders\": { \"n\": { \"type\": \"";
        string text = "{ \"@@locale\": \"" + locale + "\", \"m\": \"{n, " + style + " other {o}}" + Types + type + "\" } } } }";
        Result result = Run(Declaration.Replace("\"en\"", "\"" + locale + "\""), ("app_" + locale + ".arb", text));

        Assert.All(result.GeneratorDiagnostics, static d => Assert.Equal("XYLEM024", d.Id));
        string[] found =
        [
            .. result.GeneratorDiagnostics.Select(static d => d.GetMessage().Split("no category '")[1].Split('\'')[0]).Order(StringComparer.Ordinal),
        ];
        Assert.Equal(missing, string.Join(" ", found));
        Assert.Empty(result.CompilerErrors);
    }

    /// <summary>
    /// The numbers the generator's table gives each category of each entry are the ones for which Core's <c>PluralRules</c> select it
    /// (design §4.11, "区分に届く値"), for a whole number and for a decimal as the decimal format rounds it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table tools/CldrTableGen wrote.
    ///
    /// Steps:
    /// - For each entry, select the cardinal and the ordinal category of the whole numbers 0 to 20,000, and of those within 1,000 of
    ///   the multiples 1 to 3 of 10^6 and of 10^18; select the cardinal category of every decimal of up to 3 fraction digits, without
    ///   trailing zeros, over the integers 0 to 30, 100 to 130, 1,000, 1,001, and 10^6.
    /// - Round 1.23456 and 1.0 with each entry's decimal format.
    ///
    /// Expected:
    /// - A category with a list is selected for the listed whole numbers and no other; one with * for a number over 20,000. A greatest
    ///   decimal is the greatest selected; * is one selected for a number over 100; an empty side is none.
    /// - The formats show at most 3 fraction digits and no trailing zero, which the table counts on.
    /// </remarks>
    [Fact]
    public void ReachTables_AreCoresRules()
    {
        List<long> whole = [.. Enumerable.Range(0, 20_001).Select(static n => (long)n)];
        foreach (long step in (long[])[1_000_000, 1_000_000_000_000_000_000])
        {
            for (long n = step; n <= 3 * step; n += step)
            {
                whole.AddRange(Enumerable.Range(-1000, 2001).Select(d => n + d));
            }
        }

        List<decimal> decimals = [];
        foreach (int integer in (int[])[.. Enumerable.Range(0, 31), .. Enumerable.Range(100, 31), 1000, 1001, 1_000_000])
        {
            decimals.Add(integer);
            for (int scale = 1; scale <= 3; scale++)
            {
                int power = (int)Math.Pow(10, scale);
                decimals.AddRange(
                    Enumerable.Range(1, power - 1).Where(static f => f % 10 != 0).Select(f => integer + new decimal(f, 0, 0, false, (byte)scale))
                );
            }
        }

        for (int i = 0; i < CldrLocaleTable.Tags.Length; i++)
        {
            LocaleData data = CldrLocales.All[i];
            PluralRules rules = data.Plurals;
            Assert.Equal((3, 0), ((int)data.DecimalFormat.Round(1.23456m).Scale, (int)data.DecimalFormat.Round(1.0m).Scale));
            Check(CldrLocaleTable.Tags[i], CldrLocaleTable.CardinalCategories[i], CldrLocaleTable.CardinalReach[i], rules.Select, rules.Select);
            Check(CldrLocaleTable.Tags[i], CldrLocaleTable.OrdinalCategories[i], CldrLocaleTable.OrdinalReach[i], rules.SelectOrdinal, null);
        }

        void Check(string tag, string categories, string reach, Func<long, PluralCategory> ofWhole, Func<decimal, PluralCategory>? ofDecimal)
        {
            int count = Enum.GetValues<PluralCategory>().Length;
            var numbers = new List<long>[count];
            decimal?[] greatest = new decimal?[count];
            for (int c = 0; c < count; c++)
            {
                numbers[c] = [];
            }

            foreach (long n in whole)
            {
                numbers[(int)ofWhole(n)].Add(n);
            }

            foreach (decimal n in ofDecimal is null ? [] : decimals)
            {
                ref decimal? known = ref greatest[(int)ofDecimal!(n)];
                known = Math.Max(known ?? 0, n);
            }

            string[] names = categories.Split(' ');
            string[] reaches = reach.Length == 0 ? [] : reach.Split(' ');
            Assert.Equal(names.Length - 1, reaches.Length);
            for (int c = 0; c < reaches.Length; c++)
            {
                int category = (int)Enum.Parse<PluralCategory>(names[c], ignoreCase: true);
                string[] sides = reaches[c].Split('/');
                string at = tag + " " + names[c] + " " + reaches[c];
                string listed = numbers[category].Exists(static n => n > 20_000) ? "*" : string.Join(",", numbers[category]);
                Assert.Equal(at + " " + sides[0], at + " " + listed);
                if (ofDecimal is not null)
                {
                    string last = greatest[category] > 100 ? "*" : greatest[category]?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                    Assert.Equal(at + " " + sides[1], at + " " + last);
                }
            }
        }
    }

    // One error of the id, whose message holds the part that names its condition, and no file written.
    // The one diagnostic starts in the file at the offset, on its first line.
    private static void AssertAt(Result result, string file, int offset)
    {
        FileLinePositionSpan span = Assert.Single(result.GeneratorDiagnostics).Location.GetLineSpan();
        Assert.Equal(file, Path.GetFileName(span.Path));
        Assert.Equal(new LinePosition(0, offset), span.StartLinePosition);
    }

    private static void AssertError(string id, string part, Result result)
    {
        Diagnostic error = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal((id, DiagnosticSeverity.Error), (error.Id, error.Severity));
        Assert.Contains(part, error.GetMessage(), StringComparison.Ordinal);
        Assert.Empty(result.Sources);
    }

    private static Result Run(string source, params (string Name, string Text)[] files) => Run(source, Project, "Demo", files);

    // The declaration of a locale's class and its constructor, on one line: "public partial class X : P; protected X(...) : base(...)".
    private static string Shape(string source, string name)
    {
        string[] lines = source.Split('\n');
        string declaration = lines.Single(l => l.Contains("class " + name + " ", StringComparison.Ordinal)).Trim();
        int constructor = Array.FindIndex(lines, l => l.Contains(" " + name + "(", StringComparison.Ordinal));
        return declaration + "; " + lines[constructor].Trim() + " " + lines[constructor + 1].Trim();
    }

    private static Result Run(string source, string? project, string? rootNamespace, params (string Name, string Text)[] files) =>
        Run("Demo.App", OutputKind.DynamicallyLinkedLibrary, source, project, rootNamespace, files, []);

    // The generator run on an assembly of the name and the kind, which references the assemblies given, and its files in the
    // project's l10n folder (in the folder of the tests' project when the project's folder is not given).
    private static Result Run(
        string assembly,
        OutputKind kind,
        string source,
        string? project,
        string? rootNamespace,
        (string Name, string Text)[] files,
        MetadataReference[] references
    )
    {
        CSharpCompilation compilation = Compile(assembly, kind, source, references);
        GeneratorDriver driver = Driver(project, rootNamespace, files, track: false);
        driver = driver.RunGeneratorsAndUpdateCompilation(
            compilation,
            out Compilation updated,
            out ImmutableArray<Diagnostic> diagnostics,
            TestContext.Current.CancellationToken
        );
        GeneratorDriverRunResult run = driver.GetRunResult();
        return new Result(
            diagnostics,
            run.Results.SelectMany(static r => r.GeneratedSources)
                .ToDictionary(static s => s.HintName, static s => s.SourceText.ToString(), StringComparer.Ordinal),
            [.. updated.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity == DiagnosticSeverity.Error)],
            updated
        );
    }

    // An assembly of the name and the kind, of the source, which references the framework's assemblies, XylemUI.Core with the
    // attributes and what the generated code calls, and the assemblies given.
    private static CSharpCompilation Compile(string assembly, OutputKind kind, string source, MetadataReference[] references)
    {
        string trusted = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        IEnumerable<MetadataReference> platform = trusted
            .Split(Path.PathSeparator)
            .Where(static path =>
                Path.GetFileName(path) is "System.Runtime.dll" or "System.Private.CoreLib.dll" or "netstandard.dll" or "System.Collections.dll"
            )
            .Select(static path => (MetadataReference)MetadataReference.CreateFromFile(path));
        MetadataReference core = MetadataReference.CreateFromFile(typeof(Locale).Assembly.Location);
        return CSharpCompilation.Create(
            assembly,
            [CSharpSyntaxTree.ParseText(source, Options)],
            [.. platform, core, .. references],
            new CSharpCompilationOptions(kind, nullableContextOptions: NullableContextOptions.Enable)
        );
    }

    // The generator's driver with the project's build properties and its files, which tracks the steps when asked.
    private static CSharpGeneratorDriver Driver(string? project, string? rootNamespace, (string Name, string Text)[] files, bool track)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        if (project is not null)
        {
            options.Add("build_property.ProjectDir", project + Path.DirectorySeparatorChar);
        }

        if (rootNamespace is not null)
        {
            options.Add("build_property.RootNamespace", rootNamespace);
        }

        AdditionalText[] texts =
        [
            .. files.Select(f => (AdditionalText)new TestText(Path.GetFullPath(Path.Combine(project ?? Project, "l10n", f.Name)), f.Text)),
        ];
        return CSharpGeneratorDriver.Create(
            [new MessagesGenerator().AsSourceGenerator()],
            texts,
            Options,
            new TestOptionsProvider(new TestOptions(options)),
            new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: track)
        );
    }

    private sealed record Result(
        ImmutableArray<Diagnostic> GeneratorDiagnostics,
        Dictionary<string, string> Sources,
        ImmutableArray<Diagnostic> CompilerErrors,
        Compilation Compilation
    );

    private sealed class TestText(string path, string text) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }

    private sealed class TestOptions(Dictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value) => values.TryGetValue(key, out value);
    }

    private sealed class TestOptionsProvider(AnalyzerConfigOptions global) : AnalyzerConfigOptionsProvider
    {
        private static readonly TestOptions Empty = new([]);

        public override AnalyzerConfigOptions GlobalOptions { get; } = global;

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => Empty;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => Empty;
    }
}
