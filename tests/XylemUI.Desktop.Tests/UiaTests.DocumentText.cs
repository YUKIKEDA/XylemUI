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
    /// A document's TextPattern is walked to its end line by line and paragraph by paragraph the way NVDA's reading all walks it, and a
    /// field of the same lines is walked the same: PR #2290's first CI run heard NVDA read the first two blocks alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA document text" of 400 x 300: a document of the heading "Notes", the paragraph "Before the quote.", a
    ///   quote of the paragraph "Quoted words.", and the paragraph "After the quote."; under it a field of many lines named "Field"
    ///   holding the same four lines.
    ///
    /// Steps:
    /// - On a thread of its own, the UIA client reads, of the document and of the field, by Line and by Paragraph: moving (from a
    ///   collapsed range at the start, move the end by one unit, read, collapse to the end, at most 8 times, as NVDA's
    ///   <c>sayAll.py</c> does); widening (widen a collapsed range to its unit, read, collapse to the end); and the count
    ///   Move(unit, 8) moves from the start. The UI thread runs the loop.
    ///
    /// Expected:
    /// - Moving gives the four lines in order, by Line and by Paragraph, and the document gives what the field gives.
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
                        // NVDA's reading all (sayAll.py, _TextReader.nextLine): from a collapsed range, move its end by one unit,
                        // read it, and collapse it to its end.
                        TextPatternRange at = text.DocumentRange.Clone();
                        at.MoveEndpointByRange(TextPatternRangeEndpoint.End, at, TextPatternRangeEndpoint.Start);
                        var walked = new List<string>();
                        for (int i = 0; i < 8 && at.MoveEndpointByUnit(TextPatternRangeEndpoint.End, unit, 1) > 0; i++)
                        {
                            walked.Add(at.GetText(-1).Replace("\n", "\\n", StringComparison.Ordinal));
                            at.MoveEndpointByRange(TextPatternRangeEndpoint.Start, at, TextPatternRangeEndpoint.End);
                        }

                        // Widening a collapsed range to its unit instead, as other readers do.
                        TextPatternRange widen = text.DocumentRange.Clone();
                        widen.MoveEndpointByRange(TextPatternRangeEndpoint.End, widen, TextPatternRangeEndpoint.Start);
                        var widened = new List<string>();
                        for (int i = 0; i < 8; i++)
                        {
                            widen.ExpandToEnclosingUnit(unit);
                            widened.Add(widen.GetText(-1).Replace("\n", "\\n", StringComparison.Ordinal));
                            widen.MoveEndpointByRange(TextPatternRangeEndpoint.Start, widen, TextPatternRangeEndpoint.End);
                            if (widen.CompareEndpoints(TextPatternRangeEndpoint.Start, text.DocumentRange, TextPatternRangeEndpoint.End) >= 0)
                            {
                                break;
                            }
                        }

                        TextPatternRange from = text.DocumentRange.Clone();
                        from.MoveEndpointByRange(TextPatternRangeEndpoint.End, from, TextPatternRangeEndpoint.Start);
                        int moved = from.Move(unit, 8);
                        seen.Add($"{name} {unit}: moving [{string.Join(" | ", walked)}], widening [{string.Join(" | ", widened)}], moved {moved}");
                    }
                }

                return seen;
            });

            string report = string.Join('\n', read);
            string moving = string.Join("\\n | ", lines);
            Assert.True(read.Count == 6, report);
            Assert.True(read[1].Contains($"moving [{moving}]", StringComparison.Ordinal), report);
            Assert.True(read[2].Contains($"moving [{moving}]", StringComparison.Ordinal), report);
            Assert.True(read[1]["document ".Length..] == read[4]["field ".Length..], report);
            Assert.True(read[2]["document ".Length..] == read[5]["field ".Length..], report);
        });
}
