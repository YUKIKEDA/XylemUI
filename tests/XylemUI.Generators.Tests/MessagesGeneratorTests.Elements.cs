using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace XylemUI.Generators.Tests;

// The element placeholder (row B5, design §4.11, "要素の差し込み"): a placeholder of the type Element, which the writer form puts in
// the text as an inline object and the string form takes as a string, and XYLEM031. What the writer form writes into a real
// NodeTextWriter is checked in XylemUI.Core.Tests (MessagesTests).
public sealed partial class MessagesGeneratorTests
{
    private const string PageMetadata = "\"@m\": { \"placeholders\": { \"page\": { \"type\": \"Element\" }, \"count\": { \"type\": \"int\" } } }";

    /// <summary>
    /// A placeholder of the type Element is an Element in the writer form, whose body places it with <c>Inline</c> where each
    /// locale's text puts it, and a string in the string form, which writes it there as text; a translation keeps its own order, and
    /// may still leave out a placeholder that is not an element. The members of each form allocate no string and box no value on the
    /// writer's path, and an app's class overrides both forms.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The template en with <c>pageOf</c> <c>Page {page} of {count}</c>, page of the type Element and count an int; ja with
    ///   <c>{page} / {count} ページ</c>; zh with <c>第 {page} 页</c>, which leaves count out. An app's class that derives from the base
    ///   and overrides both forms of PageOf.
    ///
    /// Steps:
    /// - Run the generator; compile the result; read the bodies of the two forms in the base and in the class of ja.
    ///
    /// Expected:
    /// - No diagnostic. The base has <c>public virtual string PageOf(string page, long count)</c> and
    ///   <c>public virtual void PageOf(ref global::XylemUI.NodeTextWriter writer, global::XylemUI.Element page, long count)</c>,
    ///   whose docs say what page is in each form and name the exceptions of Inline in the writer form. The writer form of en writes
    ///   "Page ", places page, writes " of " and count; that of ja places page, writes " / ", count, and " ページ". The string forms
    ///   append the string page at the same places. The values go through MessageValues, and the element does not.
    /// </remarks>
    [Fact]
    public void Element_WriterFormPlacesIt_AndTheStringFormWritesTheString()
    {
        string template = "{ \"pageOf\": \"Page {page} of {count}\", " + PageMetadata.Replace("@m", "@pageOf") + " }";
        const string Override = """
            [assembly: XylemUI.Messages("AppStrings", Template = "en", Directory = "l10n")]

            namespace Demo;

            public sealed class Mine : AppStrings
            {
                public Mine(global::XylemUI.LocaleData tables) : base(tables)
                {
                }

                public override string PageOf(string page, long count) => page;

                public override void PageOf(ref global::XylemUI.NodeTextWriter writer, global::XylemUI.Element page, long count) =>
                    global::XylemUI.NodeTextWriterExtensions.Inline(ref writer, page);
            }
            """;

        Result result = Run(
            Override,
            ("app_en.arb", template),
            ("app_ja.arb", "{ \"pageOf\": \"{page} / {count} ページ\" }"),
            ("app_zh.arb", "{ \"pageOf\": \"第 {page} 页\" }")
        );

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string source = result.Sources["Demo.AppStrings.g.cs"];
        string writer = "public virtual void PageOf(ref global::XylemUI.NodeTextWriter writer, global::XylemUI.Element page, long count)";
        Assert.Contains(
            "/// <param name=\"page\">The text written at the placeholder <c>page</c>, in the element's place.</param>",
            source,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "/// <param name=\"page\">The element the text shows at the placeholder <c>page</c>, as an inline object.</param>",
            source,
            StringComparison.Ordinal
        );
        Assert.Contains("/// <exception cref=\"global::System.ArgumentException\">", source, StringComparison.Ordinal);
        Assert.Contains("/// <exception cref=\"global::System.InvalidOperationException\">", source, StringComparison.Ordinal);
        const string Inline = "global::XylemUI.NodeTextWriterExtensions.Inline(ref writer, page);";
        const string Open = "global::XylemUI.MessageValues.Open(ref writer, this.Tables);";
        const string Close = "global::XylemUI.MessageValues.Close(ref writer, this.Tables);";
        const string Count = "global::XylemUI.NodeTextWriterExtensions.Write(ref writer, this.Tables.DecimalFormat.Of(count));";
        Assert.Equal(
            [
                "global::XylemUI.NodeTextWriterExtensions.Write(ref writer, \"Page \");",
                Inline,
                "global::XylemUI.NodeTextWriterExtensions.Write(ref writer, \" of \");",
                Open,
                Count,
                Close,
            ],
            Body(source, writer)
        );
        Assert.Equal(
            [
                "var text = new global::System.Runtime.CompilerServices.DefaultInterpolatedStringHandler(9, 2);",
                "text.AppendLiteral(\"Page \");",
                "global::XylemUI.MessageValues.Write(ref text, this.Tables, page);",
                "text.AppendLiteral(\" of \");",
                "global::XylemUI.MessageValues.Open(ref text, this.Tables);",
                "text.AppendFormatted(this.Tables.DecimalFormat.Of(count));",
                "global::XylemUI.MessageValues.Close(ref text, this.Tables);",
                "return text.ToStringAndClear();",
            ],
            Body(source, "public virtual string PageOf(string page, long count)")
        );
        string ja = result.Sources["Demo.AppStrings.Ja.g.cs"];
        Assert.Equal(
            [
                Inline,
                "global::XylemUI.NodeTextWriterExtensions.Write(ref writer, \" / \");",
                Open,
                Count,
                Close,
                "global::XylemUI.NodeTextWriterExtensions.Write(ref writer, \" ページ\");",
            ],
            Body(ja, writer.Replace("virtual", "override"))
        );
        Assert.Equal(
            [
                "var text = new global::System.Runtime.CompilerServices.DefaultInterpolatedStringHandler(7, 2);",
                "global::XylemUI.MessageValues.Write(ref text, this.Tables, page);",
                "text.AppendLiteral(\" / \");",
                "global::XylemUI.MessageValues.Open(ref text, this.Tables);",
                "text.AppendFormatted(this.Tables.DecimalFormat.Of(count));",
                "global::XylemUI.MessageValues.Close(ref text, this.Tables);",
                "text.AppendLiteral(\" ページ\");",
                "return text.ToStringAndClear();",
            ],
            Body(ja, "public override string PageOf(string page, long count)")
        );
        Assert.Equal(
            [
                "global::XylemUI.NodeTextWriterExtensions.Write(ref writer, \"第 \");",
                Inline,
                "global::XylemUI.NodeTextWriterExtensions.Write(ref writer, \" 页\");",
            ],
            Body(result.Sources["Demo.AppStrings.Zh.g.cs"], writer.Replace("virtual", "override"))
        );
    }

    /// <summary>
    /// A value with no text of the message around it is written as it is, as there is nothing its direction could move, and one beside text
    /// written right to left is always isolated (design §4.2, "文言に差し込む名前や数").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dictionary of en with "{name}", with "{name} ש" (a Hebrew letter), and with a plural whose =0 is "{name}", whose one has no value, and whose other is "# of {name}".
    ///
    /// Steps:
    /// - Run the generator; compile the result; read the lines of the string forms that write a value.
    ///
    /// Expected:
    /// - The first writes the name with AppendFormatted alone. "{name} ש" writes it between U+2068 and U+2069, whatever the name is, as
    ///   the message's own text is written right to left. The plural writes it alone in its =0, and writes both values of its other with
    ///   MessageValues.
    /// </remarks>
    [Fact]
    public void Value_IsIsolatedByTheTextAroundIt()
    {
        const string template = """
            {
              "only": "{name}",
              "beside": "{name} \u05E9",
              "@beside": { "placeholders": { "name": { "type": "String" } } },
              "@only": { "placeholders": { "name": { "type": "String" } } },
              "some": "{count, plural, =0 {{name}} one {one of} other {# of {name}}}",
              "@some": { "placeholders": { "count": { "type": "int" }, "name": { "type": "String" } } }
            }
            """;

        Result result = Run("[assembly: XylemUI.Messages(\"AppStrings\", Template = \"en\", Directory = \"l10n\")]", ("app_en.arb", template));

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string source = result.Sources.Single(static s => s.Key.EndsWith("AppStrings.g.cs", StringComparison.Ordinal)).Value;
        string[] values = ["AppendFormatted", "MessageValues"];
        Assert.Equal(["text.AppendFormatted(name);"], Values("public virtual string Only(string name)"));
        Assert.Contains(
            "text.AppendLiteral(\"\\u2068\");\n        text.AppendFormatted(name);\n        text.AppendLiteral(\"\\u2069\");",
            source,
            StringComparison.Ordinal
        );
        Assert.Equal(
            [
                "text.AppendFormatted(name);",
                "global::XylemUI.MessageValues.Open(ref text, this.Tables);",
                "text.AppendFormatted(this.Tables.DecimalFormat.Of(count));",
                "global::XylemUI.MessageValues.Close(ref text, this.Tables);",
                "global::XylemUI.MessageValues.Write(ref text, this.Tables, name);",
            ],
            Values("public virtual string Some(long count, string name)")
        );

        // The lines of the member that write a value, those of its blocks too.
        string[] Values(string member)
        {
            int start = source.IndexOf(member, StringComparison.Ordinal);
            string body = source[start..source.IndexOf("ToStringAndClear", start, StringComparison.Ordinal)];
            return [.. body.Split('\n').Select(static l => l.Trim()).Where(l => values.Any(v => l.Contains(v, StringComparison.Ordinal)))];
        }
    }

    /// <summary>
    /// XYLEM031: an element placeholder that a locale's text, the template's or a translation's, writes inside a plural, a select,
    /// or a selectordinal, does not write, or writes twice or more; the message names the key, the locale, and the placeholder.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message m has page of the type Element and count an int, and the row's text; for the rows of a
    ///   translation, the template's text is <c>{page} {count}</c> and ja's is the row's.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - One error XYLEM031 whose message is the row's, and no file written.
    /// </remarks>
    /// <param name="template">The template's text.</param>
    /// <param name="translation">ja's text, or <see langword="null"/> for no translation.</param>
    /// <param name="message">The error's message.</param>
    [Theory]
    [InlineData(
        "{count, plural, one {{page}} other {{page}}}",
        null,
        "The message 'm' of the locale 'en' writes the element placeholder 'page' inside a plural; an element is written only at the text's top level"
    )]
    [InlineData(
        "{count, select, a {{page}} other {x}} {page}",
        null,
        "The message 'm' of the locale 'en' writes the element placeholder 'page' inside a select; an element is written only at the text's top level"
    )]
    [InlineData(
        "{count, selectordinal, other {{page}}}",
        null,
        "The message 'm' of the locale 'en' writes the element placeholder 'page' inside a selectordinal; an element is written only at the text's top level"
    )]
    [InlineData(
        "Page of {count}",
        null,
        "The message 'm' of the locale 'en' does not write the element placeholder 'page', which each locale's text writes once"
    )]
    [InlineData(
        "{page} of {count} {page}",
        null,
        "The message 'm' of the locale 'en' writes the element placeholder 'page' 2 times; an element is written once"
    )]
    [InlineData(
        "{page} {count}",
        "{count, plural, other {{page}}}",
        "The message 'm' of the locale 'ja' writes the element placeholder 'page' inside a plural; an element is written only at the text's top level"
    )]
    [InlineData(
        "{page} {count}",
        "{count, selectordinal, other {# {page}}}",
        "The message 'm' of the locale 'ja' writes the element placeholder 'page' inside a selectordinal; an element is written only at the text's top level"
    )]
    [InlineData(
        "{page} {count}",
        "{count} ページ",
        "The message 'm' of the locale 'ja' does not write the element placeholder 'page', which each locale's text writes once"
    )]
    [InlineData(
        "{page} {count}",
        "{page} {page} {page} {count}",
        "The message 'm' of the locale 'ja' writes the element placeholder 'page' 3 times; an element is written once"
    )]
    public void Xylem031_AnElementNotWrittenOnceAtTheTopLevel(string template, string? translation, string message)
    {
        // A select needs a string: the select row selects by a placeholder of its own.
        string metadata = template.Contains("select,", StringComparison.Ordinal)
            ? "\"@m\": { \"placeholders\": { \"page\": { \"type\": \"Element\" }, \"count\": { \"type\": \"String\" } } }"
            : PageMetadata;
        string en = "{ \"m\": " + SymbolDisplay.FormatLiteral(template, quote: true) + ", " + metadata + " }";
        Result result = translation is null
            ? Run(Declaration, ("app_en.arb", en))
            : Run(Declaration, ("app_en.arb", en), ("app_ja.arb", "{ \"m\": " + SymbolDisplay.FormatLiteral(translation, quote: true) + " }"));

        AssertError("XYLEM031", message, result);
        Assert.Equal(message, Assert.Single(result.GeneratorDiagnostics).GetMessage(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// An element placeholder takes no format and chooses nothing: XYLEM022 for one with a format, XYLEM020 for one that a select or
    /// a plural chooses by, and XYLEM021 for a translation that gives it another type.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A template whose message m is the row's text, page of the type Element with the row's format; for the XYLEM021 row, the
    ///   template's text is <c>{page}</c> and ja's metadata gives page the type String.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - One error of the row's id whose message names the condition, and no file written.
    /// </remarks>
    /// <param name="text">The template's text.</param>
    /// <param name="format">The members after page's type in its metadata, or empty for none.</param>
    /// <param name="id">The error.</param>
    /// <param name="part">The condition the message names.</param>
    [Theory]
    [InlineData("{page}", ", \"format\": \"compact\"", "XYLEM022", "has the type 'Element' and a format, which only a number or a date takes")]
    [InlineData("{page, select, a {x} other {y}}", "", "XYLEM020", "is the value of a select, which takes a string, and has the type 'Element'")]
    [InlineData(
        "{page, plural, other {y}}",
        "",
        "XYLEM020",
        "is the value of a plural, which takes a whole number or a decimal, and has the type 'Element'"
    )]
    [InlineData("{page}", "", "XYLEM021", "gives the placeholder 'page' the type 'String', and the template's type of it is Element")]
    public void Element_TakesNoFormatAndChoosesNothing(string text, string format, string id, string part)
    {
        string en =
            "{ \"m\": "
            + SymbolDisplay.FormatLiteral(text, quote: true)
            + ", \"@m\": { \"placeholders\": { \"page\": { \"type\": \"Element\""
            + format
            + " } } } }";
        Result result =
            id == "XYLEM021"
                ? Run(
                    Declaration,
                    ("app_en.arb", en),
                    ("app_ja.arb", "{ \"m\": \"{page}\", \"@m\": { \"placeholders\": { \"page\": { \"type\": \"String\" } } } }")
                )
                : Run(Declaration, ("app_en.arb", en));

        AssertError(id, part, result);
    }

    // The statements of a member's body, trimmed: the lines between the line after its signature and its closing brace.
    private static string[] Body(string source, string signature)
    {
        string[] lines = source.Split('\n');
        int start = Array.FindIndex(lines, l => l.Trim() == signature);
        Assert.True(start >= 0, signature);
        int end = Array.FindIndex(lines, start + 2, l => l.Trim() == "}");
        return [.. lines[(start + 2)..end].Select(static l => l.Trim())];
    }
}
