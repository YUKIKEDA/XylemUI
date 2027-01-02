using XylemUI;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace Code;

/// <summary>
/// A code field over 20,003 lines, whose comments are green and five near the start are long, that closes the brackets and quotes of C
/// and indents between brackets, with the bar that goes to a line, and a text field after it, which Tab reaches after Control+M. The
/// parts have no look of their own, so each is in a thin frame.
/// </summary>
public static class CodeApp
{
    private static readonly Color Edge = Color.FromRgb(0x8A8A8A);

    /// <summary>
    /// Makes the root: the code field, and the text field below it.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var buffer = new TextBuffer("first line\nsecond line\n" + string.Concat(Enumerable.Range(3, 20_000).Select(Middle)) + "final line");
        var options = new CodeFieldOptions
        {
            Tokenizer = new Comments(),
            Language = CodeLanguage.CLike,
            TokenStyle = kind => kind == TokenKind.Comment ? new SpanStyle(Color: Color.FromRgb(0x107C10)) : default,
            GoToLineBar = look =>
                Framed(TextField(look.Line).Width(80).Accessible(new AccessibilityInfo { Name = "Line" })).Background(Color.FromRgb(0xFFFFFF)),
        };
        return Column(
                Field(Text("Source"), () => Framed(CodeField(buffer, options).Height(360))),
                Framed(TextField(Signal.Create("notes")).Accessible(new AccessibilityInfo { Name = "Notes" }))
            )
            .Gap(12)
            .Padding(12);
    }

    // The lines between. Those after "second line" are so long that few of them are read around a caret at the start.
    private static string Middle(int line) => line < 8 ? $"// long {string.Concat(Enumerable.Repeat("word ", 1_200))}\n" : "// middle\n";

    private static Element Framed(Element part) => Column(part).Border(1, Edge).Padding(4);

    // Tells the lines that start with "//" as comments.
    private sealed class Comments : LineTokenizer
    {
        public override object? Tokenize(ReadOnlySpan<char> line, object? state, ref TokenWriter tokens)
        {
            if (line.StartsWith("//"))
            {
                tokens.Add(0, line.Length, TokenKind.Comment);
            }

            return state;
        }
    }
}
