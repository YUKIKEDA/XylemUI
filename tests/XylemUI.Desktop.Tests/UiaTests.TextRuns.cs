using System.Windows.Automation;
using System.Windows.Automation.Text;
using TerraFX.Interop.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The text runs of a text field through a real UIA client (row P02g2, design §4.4.1, "The shape P02g2 adds"): the TextPattern that
// AccessKit's adapter gives a field with runs, its document, its caret, its lines, and a hidden text's bullets.
public sealed unsafe partial class UiaTests
{
    /// <summary>
    /// A field's TextPattern reads its text by lines, and a caret after a last line break is on the empty line after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA text runs" of 300 x 200: a column of a field of many lines named "Lines" holding "ab\ncd\n", with the
    ///   caret at its end, and a field of one line named "Line" holding "hello world".
    ///
    /// Steps:
    /// - On a thread of its own, the UIA client reads each field's TextPattern: the document's text; the caret's range widened to
    ///   its line; the document's first line. The UI thread runs the loop.
    ///
    /// Expected:
    /// - "Lines": the document "ab\ncd\n", the caret's line empty, the first line "ab\n". "Line": the document "hello world", the
    ///   caret's line "hello world".
    /// </remarks>
    [Fact]
    public void TextPattern_ReadsLines_AndACaretAfterALastBreakIsOnAnEmptyLine() =>
        ui.Invoke(() =>
        {
            using var window = new TestWindow(
                () =>
                    Column(
                        TextField(Signal.Create("ab\ncd\n"), new TextFieldOptions { Multiline = true })
                            .Width(200)
                            .Accessible(new AccessibilityInfo { Name = "Lines" }),
                        TextField(Signal.Create("hello world")).Width(200).Accessible(new AccessibilityInfo { Name = "Line" })
                    ),
                new WindowOptions("UIA text runs", 300, 200),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;

            List<string> read = ReadByUia(() =>
            {
                AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
                var seen = new List<string>();
                foreach (string name in (string[])["Lines", "Line"])
                {
                    AutomationElement field = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name));
                    var text = (TextPattern)field.GetCurrentPattern(TextPattern.Pattern);
                    seen.Add(text.DocumentRange.GetText(-1));
                    TextPatternRange caret = text.GetSelection()[0];
                    caret.ExpandToEnclosingUnit(TextUnit.Line);
                    seen.Add(caret.GetText(-1));
                    TextPatternRange first = text.DocumentRange.Clone();
                    first.MoveEndpointByRange(TextPatternRangeEndpoint.End, first, TextPatternRangeEndpoint.Start);
                    first.ExpandToEnclosingUnit(TextUnit.Line);
                    seen.Add(first.GetText(-1));
                }

                return seen;
            });

            Assert.Equal(["ab\ncd\n", string.Empty, "ab\n", "hello world", "hello world", "hello world"], read);
        });

    /// <summary>
    /// A password field's TextPattern reads a bullet for each character, not the text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA hidden runs" of 300 x 200: a password field named "Secret" holding "pw!".
    ///
    /// Steps:
    /// - On a thread of its own, the UIA client reads the field's TextPattern's document; the UI thread runs the loop.
    ///
    /// Expected:
    /// - Three U+25CF bullets.
    /// </remarks>
    [Fact]
    public void TextPattern_OfAPassword_ReadsBullets() =>
        ui.Invoke(() =>
        {
            using var window = new TestWindow(
                () =>
                    TextField(Signal.Create("pw!"), new TextFieldOptions { Password = true })
                        .Width(200)
                        .Accessible(new AccessibilityInfo { Name = "Secret" }),
                new WindowOptions("UIA hidden runs", 300, 200),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;

            string read = ReadByUia(() =>
            {
                AutomationElement field = AutomationElement
                    .FromHandle((nint)hwnd)
                    .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Secret"));
                return ((TextPattern)field.GetCurrentPattern(TextPattern.Pattern)).DocumentRange.GetText(-1);
            });

            Assert.Equal(new string('\u25CF', 3), read);
        });
}
