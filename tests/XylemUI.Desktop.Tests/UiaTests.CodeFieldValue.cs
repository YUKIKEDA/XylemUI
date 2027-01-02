using System.Windows.Automation;
using System.Windows.Automation.Text;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// Spike for Issue #2551: what a UIA client reads from a code field with and without a value.
public sealed unsafe partial class UiaTests
{
    /// <summary>
    /// A code field gives no ValuePattern; with the caret's line as its value it gives one, and its TextPattern stays as it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA code value" of 300 x 300: a code field "Plain", a code field "Valued" whose node has "first line" as its
    ///   value, and a text field of many lines "Lines", all of "first line\nsecond line".
    ///
    /// Steps:
    /// - On a thread of its own, the UIA client reads each field's ValuePattern, and its TextPattern's document and first line.
    ///
    /// Expected:
    /// - "Plain" has no ValuePattern, "Valued" the value "first line", and "Lines" its whole text; the three documents are the whole
    ///   text, and the three first lines "first line\n".
    /// </remarks>
    [Fact]
    public void CodeField_WithAndWithoutAValue_IsReadByUia() =>
        ui.Invoke(() =>
        {
            const string Lines = "first line\nsecond line";
            using var window = new TestWindow(
                () =>
                {
                    Element valued = CodeField(new TextBuffer(Lines)).Height(60);
                    valued.Tree!.SetAccessibilityValue(valued.Node, Signal.Create("first line"));
                    return Column(
                        CodeField(new TextBuffer(Lines)).Height(60).Accessible(new AccessibilityInfo { Name = "Plain" }),
                        valued.Accessible(new AccessibilityInfo { Name = "Valued" }),
                        TextField(Signal.Create(Lines), new TextFieldOptions { Multiline = true })
                            .Width(200)
                            .Accessible(new AccessibilityInfo { Name = "Lines" })
                    );
                },
                new WindowOptions("UIA code value", 300, 300),
                useWarp: true
            );
            nint hwnd = (nint)window.Window.Hwnd;

            List<string> read = ReadByUia(() =>
            {
                AutomationElement root = AutomationElement.FromHandle(hwnd);
                var seen = new List<string>();
                foreach (string name in (string[])["Plain", "Valued", "Lines"])
                {
                    AutomationElement field = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name));
                    string value = field.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern)
                        ? ((ValuePattern)pattern).Current.Value
                        : "(no ValuePattern)";
                    var text = (TextPattern)field.GetCurrentPattern(TextPattern.Pattern);
                    TextPatternRange first = text.DocumentRange.Clone();
                    first.MoveEndpointByRange(TextPatternRangeEndpoint.End, first, TextPatternRangeEndpoint.Start);
                    first.ExpandToEnclosingUnit(TextUnit.Line);
                    seen.Add($"{name}|{value}|{text.DocumentRange.GetText(-1)}|{first.GetText(-1)}".ReplaceLineEndings("/"));
                }

                return seen;
            });

            Assert.Equal(
                [
                    "Plain|(no ValuePattern)|first line/second line|first line/",
                    "Valued|first line|first line/second line|first line/",
                    "Lines|first line/second line|first line/second line|first line/",
                ],
                read
            );
        });
}
