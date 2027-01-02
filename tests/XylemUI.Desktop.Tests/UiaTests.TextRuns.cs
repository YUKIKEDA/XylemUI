using System.Numerics;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using TerraFX.Interop.Windows;
using XylemUI.Primitives;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The text runs of a text field through a real UIA client (row P02g2, design §4.4.1, "The shape P02g2 adds"): the TextPattern that
// AccessKit's adapter gives a field with runs, its document, its caret, its lines, the boxes of its characters, and a hidden text's
// bullets.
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

    /// <summary>
    /// UIA gets the box of each character where the field draws it, on a line, on wrapped lines, in a scrolled field, and at 125 %, the
    /// caret's place for an empty range, and the character under a point.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA text boxes" of 300 x 200 at the DPI given: a field of one line named "Line" holding "hello world", and one
    ///   of many lines 80 wide and 2 lines high named "Lines" holding "hello wide world\nof lines", which wraps, scrolled to its end, and
    ///   one of one line named "Both" holding "ab שלום 12 cd", whose Hebrew word is drawn right to left. The caret of each is at its end.
    ///
    /// Steps:
    /// - On a thread of its own, the UIA client reads from each field's TextPattern: the boxes of the ranges of its first, seventh, and
    ///   last characters; the boxes of the caret's range, by the COM client, which keeps a box of no width; the character at the
    ///   middle of the last character's box; the number of boxes of the document. The UI thread runs the loop.
    ///
    /// Expected:
    /// - Each character has one box, the one the field gives the input method for it, in the screen's pixels; the caret one of no width at
    ///   the end of the last character; the character at the point is the last; the document has one box for "Line", several for "Lines", and
    ///   one for each part of one direction of "Both".
    /// </remarks>
    /// <param name="dpi">The window's DPI.</param>
    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    public void TextPattern_GivesTheBoxesOfTheCharacters(uint dpi) =>
        ui.Invoke(() =>
        {
            string[] texts = ["hello world", "hello wide world\nof lines", "ab \u05E9\u05DC\u05D5\u05DD 12 cd"];
            string[] names = ["Line", "Lines", "Both"];
            Element[] fields = new Element[3];
            using var window = new TestWindow(
                () =>
                {
                    fields[0] = TextField(Signal.Create(texts[0])).Width(200).Accessible(new AccessibilityInfo { Name = names[0] });
                    fields[1] = TextField(Signal.Create(texts[1]), new TextFieldOptions { Multiline = true, MaxLines = 2 })
                        .Width(80)
                        .Accessible(new AccessibilityInfo { Name = names[1] });
                    fields[2] = TextField(Signal.Create(texts[2])).Width(200).Accessible(new AccessibilityInfo { Name = names[2] });
                    return Column(fields);
                },
                new WindowOptions("UIA text boxes", 300, 200),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            var suggested = new RECT
            {
                left = 0,
                top = 0,
                right = (int)(400 * dpi / 96),
                bottom = (int)(300 * dpi / 96),
            };
            _ = SendMessageW(hwnd, WM.WM_DPICHANGED, (nuint)((dpi << 16) | dpi), (nint)(&suggested));
            Assert.Equal(dpi / 96f, window.Window.ScaleFactor);
            for (int i = 0; i < fields.Length; i++)
            {
                window.Tree.TextInputClientOf(fields[i].Node)!.Select(TextSelection.Collapsed(texts[i].Length));
            }

            RunAccessibilityStage(window);
            window.Tree.ScrollStateOf(fields[1].Node)!.ScrollTo(new Vector2(0, 1_000));
            RunAccessibilityStage(window);
            Assert.True(window.Tree.ScrollOffsetOf(fields[1].Node).Y > 0, "The field of many lines is not scrolled.");

            List<TextBoxes> read = ReadByUia(() =>
            {
                AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
                using var com = new UiaComClient((nint)hwnd);
                var seen = new List<TextBoxes>();
                for (int i = 0; i < names.Length; i++)
                {
                    AutomationElement field = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, names[i]));
                    var text = (TextPattern)field.GetCurrentPattern(TextPattern.Pattern);
                    TextPatternRange CharacterAt(int index)
                    {
                        TextPatternRange range = text.DocumentRange.Clone();
                        range.MoveEndpointByRange(TextPatternRangeEndpoint.End, range, TextPatternRangeEndpoint.Start);
                        _ = range.Move(TextUnit.Character, index);
                        range.ExpandToEnclosingUnit(TextUnit.Character);
                        return range;
                    }

                    System.Windows.Rect[][] characters =
                    [
                        CharacterAt(0).GetBoundingRectangles(),
                        CharacterAt(6).GetBoundingRectangles(),
                        CharacterAt(texts[i].Length - 1).GetBoundingRectangles(),
                    ];
                    string? under = null;
                    if (characters[2].Length == 1)
                    {
                        System.Windows.Rect last = characters[2][0];
                        TextPatternRange at = text.RangeFromPoint(new System.Windows.Point(last.X + (last.Width / 2), last.Y + (last.Height / 2)));
                        at.ExpandToEnclosingUnit(TextUnit.Character);
                        under = at.GetText(-1) + "@" + Before(text, at);
                    }

                    seen.Add(new TextBoxes(characters, com.ReadSelectionBoxes(names[i]), under, text.DocumentRange.GetBoundingRectangles().Length));
                }

                return seen;
            });

            for (int i = 0; i < names.Length; i++)
            {
                int length = texts[i].Length;
                int[] places = [0, 6, length - 1];
                for (int c = 0; c < places.Length; c++)
                {
                    AssertBox(TextBox(window, fields[i], places[c], places[c] + 1), Assert.Single(read[i].Characters[c]));
                }

                System.Windows.Rect end = TextBox(window, fields[i], length, length);
                double[] caret = read[i].Caret;
                Assert.Equal(4, caret.Length);
                AssertBox(new System.Windows.Rect(end.X, end.Y, 0, end.Height), new System.Windows.Rect(caret[0], caret[1], caret[2], caret[3]));
                Assert.Equal($"{texts[i][^1]}@{length - 1}", read[i].UnderPoint);
            }

            Assert.Equal(1, read[0].DocumentBoxes);
            Assert.True(read[1].DocumentBoxes > 2, $"The wrapped text has {read[1].DocumentBoxes} boxes.");

            // "ab ", the Hebrew word and the space after it, "12", and " cd".
            Assert.Equal(4, read[2].DocumentBoxes);
        });

    // The number of characters before a range's start.
    private static int Before(TextPattern text, TextPatternRange range)
    {
        TextPatternRange before = text.DocumentRange.Clone();
        before.MoveEndpointByRange(TextPatternRangeEndpoint.End, range, TextPatternRangeEndpoint.Start);
        return before.GetText(-1).Length;
    }

    // Where a field draws a part of its text, as it tells the input method, on the screen in physical pixels.
    private static System.Windows.Rect TextBox(TestWindow window, Element field, int start, int end)
    {
        Assert.True(window.Tree.TextInputClientOf(field.Node)!.BoundsOf(start, end, out Rect bounds));
        float scale = window.Window.ScaleFactor;
        POINT origin = default;
        _ = ClientToScreen(window.Window.Hwnd, &origin);
        return new System.Windows.Rect(origin.x + (bounds.X * scale), origin.y + (bounds.Y * scale), bounds.Width * scale, bounds.Height * scale);
    }

    // What the client read of a field's text: the boxes of three characters and of the caret, the character under a point with its
    // place, and the number of boxes of the whole text.
    private sealed record TextBoxes(System.Windows.Rect[][] Characters, double[] Caret, string? UnderPoint, int DocumentBoxes);
}
