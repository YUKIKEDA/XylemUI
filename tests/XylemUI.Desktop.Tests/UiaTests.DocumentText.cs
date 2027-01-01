using System.Windows.Automation;
using System.Windows.Automation.Text;
using TerraFX.Interop.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// PR #2290's probe: the text runs a document view gives from its document (Issue #1999, "文字だけ全部渡す"), walked through a real
// UIA client as NVDA's reading all walks them.
public sealed partial class UiaTests
{
    /// <summary>
    /// A document's TextPattern is walked line by line and paragraph by paragraph to its end, as a field's of the same lines is: each
    /// step widens a range to its unit, reads it, and moves on past it (NVDA's <c>sayAll.py</c> reads a chunk, collapses to its end,
    /// and widens again). NVDA's reading all of PR #2290's first run read the first two blocks alone; this tells whether the walk
    /// stops there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA document text" of 400 x 300: a document of the heading "Notes", the paragraph "Before the quote.", a
    ///   quote of the paragraph "Quoted words.", and the paragraph "After the quote."; under it a field of many lines named "Field"
    ///   holding the same four lines.
    ///
    /// Steps:
    /// - On a thread of its own, the UIA client reads, of the document and of the field, the document range's text, and the units
    ///   met by each walk: from the start, widen to the unit, read, collapse to the end, and widen again, until the end of the document or 8 times; and the
    ///   count that Move(unit, 8) moves from the start. The UI thread runs the loop.
    ///
    /// Expected:
    /// - Both give the four lines by Line and by Paragraph, and move 3 units.
    /// </remarks>
    [Fact]
    public void DocumentTextPattern_WalksEachLine_AsAFieldsDoes() =>
        ui.Invoke(() =>
        {
            string[] lines = ["Notes", "Before the quote.", "Quoted words.", "After the quote."];
            using var window = new TestWindow(
                () =>
                    Column(
                        DocumentView(
                                new Document(
                                    new HeadingBlock(1, new InlineText(lines[0])),
                                    new ParagraphBlock(new InlineText(lines[1])),
                                    new QuoteBlock(new ParagraphBlock(new InlineText(lines[2]))),
                                    new ParagraphBlock(new InlineText(lines[3]))
                                )
                            )
                            .Width(380)
                            .Height(160),
                        TextField(Signal.Create(string.Join('\n', lines)), new TextFieldOptions { Multiline = true })
                            .Width(380)
                            .Accessible(new AccessibilityInfo { Name = "Field" })
                    ),
                new WindowOptions("UIA document text", 400, 300),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;

            List<string> read = ReadByUia(() =>
            {
                AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
                var seen = new List<string>();
                AutomationElement document = root.FindFirst(
                    TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document)
                );
                AutomationElement field = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Field"));
                foreach (
                    (string name, AutomationElement element) in (ReadOnlySpan<(string, AutomationElement)>)[("document", document), ("field", field)]
                )
                {
                    var text = (TextPattern)element.GetCurrentPattern(TextPattern.Pattern);
                    seen.Add($"{name} all: {text.DocumentRange.GetText(-1).Replace("\n", "\\n", StringComparison.Ordinal)}");
                    foreach (TextUnit unit in (ReadOnlySpan<TextUnit>)[TextUnit.Line, TextUnit.Paragraph])
                    {
                        TextPatternRange at = text.DocumentRange.Clone();
                        at.MoveEndpointByRange(TextPatternRangeEndpoint.End, at, TextPatternRangeEndpoint.Start);
                        var walked = new List<string>();
                        for (int i = 0; i < 8; i++)
                        {
                            if (at.CompareEndpoints(TextPatternRangeEndpoint.Start, text.DocumentRange, TextPatternRangeEndpoint.End) >= 0)
                            {
                                break;
                            }

                            at.ExpandToEnclosingUnit(unit);
                            string chunk = at.GetText(-1);
                            if (chunk.Length == 0)
                            {
                                break;
                            }

                            walked.Add(chunk.Replace("\n", "\\n", StringComparison.Ordinal));
                            at.MoveEndpointByRange(TextPatternRangeEndpoint.Start, at, TextPatternRangeEndpoint.End);
                        }

                        TextPatternRange from = text.DocumentRange.Clone();
                        from.MoveEndpointByRange(TextPatternRangeEndpoint.End, from, TextPatternRangeEndpoint.Start);
                        int moved = from.Move(unit, 8);
                        seen.Add($"{name} {unit}: [{string.Join(" | ", walked)}] moved {moved}");
                    }
                }

                return seen;
            });

            TestContext.Current.TestOutputHelper?.WriteLine(string.Join('\n', read));
            string joined = string.Join("\\n", lines);
            string[] want =
            [
                $"document all: {joined}",
                $"document Line: [{string.Join("\\n | ", lines)}] moved 3",
                $"document Paragraph: [{string.Join("\\n | ", lines)}] moved 3",
                $"field all: {joined}",
                $"field Line: [{string.Join("\\n | ", lines)}] moved 3",
                $"field Paragraph: [{string.Join("\\n | ", lines)}] moved 3",
            ];
            Assert.Equal(want, read);
        });
}
