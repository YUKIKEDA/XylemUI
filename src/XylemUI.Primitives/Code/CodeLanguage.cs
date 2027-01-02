using System.Text.RegularExpressions;
using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a code field does as a language is typed (design §13.1, "本格的なコードエディタ", row CE1a): the pairs it closes, the pairs it
/// puts around a selection, and how Enter indents. The shape is that of VS Code's language configuration.
/// </summary>
public sealed record CodeLanguage
{
    /// <summary>
    /// Gets the pairs whose closing text is added when their opening text is typed. The closing text is added only where the caret is
    /// at the line's end or before a character of <see cref="AutoCloseBefore"/> or a closing text. Typed over, a closing text that was
    /// added moves the caret past it, and Backspace right after the opening text deletes both.
    /// </summary>
    public IReadOnlyList<AutoClosePair> AutoClose { get; init; } = [];

    /// <summary>
    /// Gets the pairs put around the selection when the opening text, of one character, is typed with text selected.
    /// </summary>
    public IReadOnlyList<BracketPair> Surround { get; init; } = [];

    /// <summary>
    /// Gets the brackets that Enter indents after, where no rule of <see cref="EnterRules"/> matches: between a pair it indents the new
    /// line and puts the closing bracket on the line after it, and after an opening bracket alone it indents the new line.
    /// </summary>
    public IReadOnlyList<BracketPair> Brackets { get; init; } = [];

    /// <summary>
    /// Gets the rules Enter follows before it looks at <see cref="Brackets"/>; the first that matches is taken.
    /// </summary>
    public IReadOnlyList<EnterRule> EnterRules { get; init; } = [];

    /// <summary>
    /// Gets the characters before which a closing text is added; at the end of a line it always is.
    /// </summary>
    public string AutoCloseBefore { get; init; } = ";:.,=}])> \n\t";

    /// <summary>
    /// Gets the settings of the languages written like C: <c>{}</c>, <c>[]</c>, and <c>()</c> closed, indented after, and put around a
    /// selection; <c>""</c> and <c>''</c> closed outside strings and comments and put around a selection; <c>&lt;&gt;</c> put around
    /// a selection; and <c>/// </c> or <c>// </c> written on the next line by Enter in a comment, as VS Code's C# settings write them
    /// (<c>extensions/csharp/language-configuration.json</c>, lines 103 to 122): after <c>///</c> always, and after <c>//</c> and a
    /// character when text follows the caret.
    /// </summary>
    public static CodeLanguage CLike { get; } =
        new()
        {
            AutoClose =
            [
                new("{", "}"),
                new("[", "]"),
                new("(", ")"),
                new("'", "'", TokenPlaces.String | TokenPlaces.Comment),
                new("\"", "\"", TokenPlaces.String | TokenPlaces.Comment),
            ],
            Surround = [new("{", "}"), new("[", "]"), new("(", ")"), new("<", ">"), new("'", "'"), new("\"", "\"")],
            Brackets = [new("{", "}"), new("[", "]"), new("(", ")")],

            // The patterns are made without RegexOptions: a constructor that takes options, even a literal one, keeps the NonBacktracking
            // engine in the executable, which Enter never runs (PR #2521, .cursor/rules/aot.mdc).
            EnterRules =
            [
                new(new Regex(@"^\s*///"), null, EnterAction.None, "/// "),
                new(new Regex(@"^\s*//\s*\S|\s//\s+\S"), new Regex(@"^(?!\s*$)"), EnterAction.None, "// "),
            ],
        };

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CodeLanguage";
        }

        var text = RecordText.Begin("CodeLanguage");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// An opening text and its closing text (design §13.1, "本格的なコードエディタ").
/// </summary>
/// <param name="Open">The opening text.</param>
/// <param name="Close">The closing text.</param>
public readonly record struct BracketPair(string Open, string Close)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "BracketPair";
        }

        var text = RecordText.Begin("BracketPair");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// A pair that a code field closes as its opening text is typed (design §13.1, "本格的なコードエディタ").
/// </summary>
/// <param name="Open">The opening text; its last character is the one typed.</param>
/// <param name="Close">The closing text added after the caret.</param>
/// <param name="NotIn">Where the pair is not closed, by the kind of the text at the caret; in a field without a tokenizer it always is.</param>
public readonly record struct AutoClosePair(string Open, string Close, TokenPlaces NotIn = TokenPlaces.None)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AutoClosePair";
        }

        var text = RecordText.Begin("AutoClosePair");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// Kinds of text a caret can be in, as the tokenizer tells them (design §13.1, "本格的なコードエディタ").
/// </summary>
[Flags]
public enum TokenPlaces : byte
{
    /// <summary>Nowhere.</summary>
    None = 0,

    /// <summary>In a string: <see cref="TokenKind.String"/> or <see cref="TokenKind.Escape"/>.</summary>
    String = 1,

    /// <summary>In a comment: <see cref="TokenKind.Comment"/>.</summary>
    Comment = 2,
}

/// <summary>
/// A rule for Enter (design §13.1, "本格的なコードエディタ"): where the text before the caret in its line matches <paramref name="Before"/>
/// and the text after it matches <paramref name="After"/>, the new line is indented by <paramref name="Action"/> and starts with
/// <paramref name="AppendText"/> after its indent (VS Code's <c>appendText</c>).
/// </summary>
/// <param name="Before">What the line's text before the caret matches.</param>
/// <param name="After">What the line's text after the caret matches; <see langword="null"/> for any.</param>
/// <param name="Action">How the new line is indented.</param>
/// <param name="AppendText">The text written on the new line after its indent.</param>
public sealed record EnterRule(Regex Before, Regex? After, EnterAction Action, string AppendText = "")
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "EnterRule";
        }

        var text = RecordText.Begin("EnterRule");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// How Enter indents the new line (design §13.1, "本格的なコードエディタ"), as VS Code's <c>IndentAction</c>.
/// </summary>
public enum EnterAction : byte
{
    /// <summary>With the indent of the line the caret is in.</summary>
    None,

    /// <summary>One tab stop more.</summary>
    Indent,

    /// <summary>One tab stop more, and the text after the caret on a line after it, with the indent of the caret's line.</summary>
    IndentOutdent,

    /// <summary>One tab stop less.</summary>
    Outdent,
}
