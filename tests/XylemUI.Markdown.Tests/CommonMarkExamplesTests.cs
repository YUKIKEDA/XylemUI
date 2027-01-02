using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;

namespace XylemUI.Markdown.Tests;

// The 652 examples of CommonMark 0.31.2 (design §13.1, "確かめ方": "CommonMark の例の見える文字"): each example's Markdown reads as a
// document whose text is the text that the example's HTML shows. The examples are CommonMark/spec.json, unchanged (NOTICE.md).
public sealed partial class CommonMarkExamplesTests
{
    // The tags that the reader turns into blocks and marks (design §13.1, "HTML"), with those that a CommonMark renderer writes for
    // them; the HTML shows their content, not them. Any other tag shows in the document as text, as the design decides, so the
    // expected text keeps it as it stands in the HTML.
    // The examples that Markdig 1.8.0 reads otherwise than CommonMark 0.31.2. 540: the label [ẞ] matches the definition [SS] only
    // with Unicode case folding, which Markdig does not do.
    private static readonly HashSet<int> MarkdigDifferences = [540];

    private static readonly HashSet<string> Read =
    [
        "p",
        "h1",
        "h2",
        "h3",
        "h4",
        "h5",
        "h6",
        "blockquote",
        "ul",
        "ol",
        "li",
        "pre",
        "code",
        "hr",
        "br",
        "em",
        "strong",
        "i",
        "b",
        "del",
        "s",
        "u",
        "ins",
        "a",
        "img",
        "table",
        "thead",
        "tbody",
        "tfoot",
        "tr",
        "th",
        "td",
    ];

    /// <summary>
    /// Gets the numbers of the examples.
    /// </summary>
    public static TheoryData<int> Numbers => [.. Enumerable.Range(1, Examples.Value.Length)];

    private static Lazy<Example[]> Examples { get; } =
        new(() =>
            JsonSerializer.Deserialize(
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "CommonMark", "spec.json")),
                ExampleJson.Default.ExampleArray
            )!
        );

    /// <summary>
    /// An example's Markdown reads as a document whose text is the text its HTML shows.
    /// </summary>
    /// <param name="number">The example's number.</param>
    /// <remarks>
    /// Preconditions:
    /// - The example's Markdown and HTML from spec.json.
    ///
    /// Steps:
    /// - Read the Markdown; take the document's text (an image as its description), and the HTML's text (an image as its alt, a tag
    ///   that the reader does not know as it stands); make each run of white space one space.
    ///
    /// Expected:
    /// - The two texts are the same, except in the examples of MarkdigDifferences, where they differ.
    /// </remarks>
    [UiTheory]
    [MemberData(nameof(Numbers))]
    public void Example_ShowsTheTextOfItsHtml(int number)
    {
        Example example = Examples.Value[number - 1];

        string shown = Spaces(DocumentText(new MarkdownDocument(example.Markdown).Document));

        if (MarkdigDifferences.Contains(number))
        {
            // When Markdig follows the example, this fails: take the example out of the list.
            Assert.NotEqual(Spaces(HtmlText(example.Html)), shown);
        }
        else
        {
            Assert.Equal(Spaces(HtmlText(example.Html)), shown);
        }
    }

    private static string DocumentText(Document document)
    {
        var text = new StringBuilder();
        foreach (Block block in document.Blocks)
        {
            Add(block, text);
        }

        return text.ToString();

        static void Add(Block block, StringBuilder text)
        {
            switch (block)
            {
                case ParagraphBlock paragraph:
                    Inline(paragraph.Text, text);
                    break;
                case HeadingBlock heading:
                    Inline(heading.Text, text);
                    break;
                case TableCellBlock cell:
                    Inline(cell.Text, text);
                    break;
                case CodeBlock code:
                    _ = text.Append(code.Text);
                    break;
                case ListBlock list:
                    foreach (ListItemBlock item in list.Items)
                    {
                        Add(item, text);
                    }

                    break;
                case ListItemBlock item:
                    foreach (Block child in item.Blocks)
                    {
                        Add(child, text);
                    }

                    break;
                case QuoteBlock quote:
                    foreach (Block child in quote.Blocks)
                    {
                        Add(child, text);
                    }

                    break;
                case TableBlock table:
                    foreach (TableBlockRow row in table.Rows)
                    {
                        foreach (TableCellBlock cell in row.Cells)
                        {
                            Add(cell, text);
                        }
                    }

                    break;
                default:
                    break;
            }

            _ = text.Append(' ');
        }

        static void Inline(InlineText inline, StringBuilder text)
        {
            int at = 0;
            foreach (InlineRun run in inline.Runs)
            {
                if (run.Image is { } image)
                {
                    _ = text.Append(inline.Text, at, run.Start - at).Append(image.Alternative);
                    at = run.Start + 1;
                }
            }

            _ = text.Append(inline.Text, at, inline.Text.Length - at);
        }
    }

    private static string HtmlText(string html) =>
        WebUtility.HtmlDecode(
            Tag()
                .Replace(html, match =>
                {
                    if (match.Value.StartsWith("<!--", StringComparison.Ordinal))
                    {
                        return string.Empty;
                    }

                    string name = match.Groups["name"].Value.ToLowerInvariant();
                    if (!Read.Contains(name))
                    {
                        return match.Value;
                    }

                    return name switch
                    {
                        "img" => Alt().Match(match.Value).Groups["alt"].Value,
                        "em" or "strong" or "i" or "b" or "del" or "s" or "u" or "ins" or "a" or "code" => string.Empty,
                        _ => " ",
                    };
                })
        );

    private static string Spaces(string text) => Space().Replace(text, " ").Trim();

    [GeneratedRegex(@"<!--->|<!-->|<!--.*?-->|</?(?<name>[A-Za-z][A-Za-z0-9-]*)(?:[^>""']|""[^""]*""|'[^']*')*>", RegexOptions.Singleline)]
    private static partial Regex Tag();

    [GeneratedRegex(@"\salt=""(?<alt>[^""]*)""")]
    private static partial Regex Alt();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Space();
}

/// <summary>
/// One example of the CommonMark Spec.
/// </summary>
/// <param name="Markdown">The Markdown.</param>
/// <param name="Html">The HTML it renders as.</param>
internal sealed record Example(
    [property: System.Text.Json.Serialization.JsonPropertyName("markdown")] string Markdown,
    [property: System.Text.Json.Serialization.JsonPropertyName("html")] string Html
);

[System.Text.Json.Serialization.JsonSerializable(typeof(Example[]), TypeInfoPropertyName = "ExampleArray")]
internal sealed partial class ExampleJson : System.Text.Json.Serialization.JsonSerializerContext;
