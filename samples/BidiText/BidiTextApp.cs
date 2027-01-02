using XylemUI;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace BidiText;

/// <summary>
/// Four fields whose text has Hebrew words (design §4.2): one line with English, Hebrew, and a number; one line of Hebrew alone, longer
/// than its field; three lines; and a code field with a Hebrew comment. Each is in a thin frame, as the parts have no look of their own.
/// </summary>
public static class BidiTextApp
{
    private const string Shalom = "\u05E9\u05DC\u05D5\u05DD";
    private const string Olam = "\u05E2\u05D5\u05DC\u05DD";
    private static readonly Color Edge = Color.FromRgb(0x8A8A8A);

    /// <summary>
    /// Makes the root: the four fields, each with its label.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var mixed = Signal.Create($"ab {Shalom} 12 cd");
        var hebrew = Signal.Create(string.Join(' ', Enumerable.Repeat($"{Shalom} {Olam}", 30)));
        var lines = Signal.Create($"first line\n{Olam} {Shalom} 12\nlast {Shalom}");
        var source = new TextBuffer($"first line\nint x; // {Shalom} 12\nend");
        return Column(
                Field(Text("Mixed"), () => Framed(TextField(mixed))),
                Field(Text("Hebrew"), () => Framed(TextField(hebrew))),
                Field(Text("Lines"), () => Framed(TextField(lines, new TextFieldOptions { Multiline = true }).Height(70))),
                Field(Text("Source"), () => Framed(CodeField(source).Height(90)))
            )
            .Gap(12)
            .Padding(12);
    }

    private static Element Framed(Element part) => Column(part).Border(1, Edge).Padding(4);
}
