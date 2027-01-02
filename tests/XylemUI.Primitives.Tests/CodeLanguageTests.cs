using System.Text.RegularExpressions;
using XylemUI.Text;

namespace XylemUI.Primitives.Tests;

// What a code field does as a language is typed (row CE1a, design §13.1, "本格的なコードエディタ"): the pairs it closes, types over, and
// deletes, the pairs it puts around a selection, and how Enter indents, as VS Code 1.151.1 does. It reads no font, so it runs on every OS.
public sealed class CodeLanguageTests
{
    private static readonly TimeSpan Start = TimeSpan.FromSeconds(1);

    /// <summary>
    /// An opening bracket or quote adds its closing one where the caret is at the line's end, before a character of AutoCloseBefore, or
    /// before a closing text, and not before other text; the caret stays between them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text and a caret; the language <see cref="CodeLanguage.CLike"/>; no tokenizer.
    ///
    /// Steps:
    /// - Type the character.
    ///
    /// Expected:
    /// - The text and the caret given.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="caret">The caret.</param>
    /// <param name="typed">The character typed.</param>
    /// <param name="expected">The text after.</param>
    /// <param name="after">The caret after.</param>
    [Theory]
    [InlineData("", 0, "(", "()", 1)]
    [InlineData("a;", 1, "[", "a[];", 2)]
    [InlineData("f)", 1, "(", "f())", 2)]
    [InlineData("x }", 2, "{", "x {}}", 3)]
    [InlineData("ab", 1, "(", "a(b", 2)]
    [InlineData("= ", 2, "\"", "= \"\"", 3)]
    [InlineData("a", 1, "\"", "a\"", 2)]
    [InlineData("a_", 2, "'", "a_'", 3)]
    public void Type_ClosesWhereTheTextAfterAllows(string text, int caret, string typed, string expected, int after)
    {
        (TextBuffer buffer, CodeEditor editor) = Make(text, TextSelection.Collapsed(caret), CodeLanguage.CLike);

        Assert.True(editor.Type(typed, Start));

        Assert.Equal(expected, TextOf(buffer));
        Assert.Equal(TextSelection.Collapsed(after), editor.Selection);
    }

    /// <summary>
    /// A pair whose NotIn names the kind of text at the caret is not closed; one whose place is not known yet is not either; a field
    /// without a tokenizer closes it anywhere.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty text; the pair "\"" with NotIn String; the places the tokenizer tells, or none.
    ///
    /// Steps:
    /// - Type "\"".
    ///
    /// Expected:
    /// - Closed where the caret is in no string and where no tokenizer is; not where it is in a string or the place is not known.
    /// </remarks>
    /// <param name="told">What the tokenizer tells: "none", "string", "comment", "unknown", or "no tokenizer".</param>
    /// <param name="expected">The text after.</param>
    [Theory]
    [InlineData("none", "\"\"")]
    [InlineData("comment", "\"\"")]
    [InlineData("string", "\"")]
    [InlineData("unknown", "\"")]
    [InlineData("no tokenizer", "\"\"")]
    public void Type_DoesNotCloseWhereNotInSays(string told, string expected)
    {
        var language = new CodeLanguage { AutoClose = [new AutoClosePair("\"", "\"", TokenPlaces.String)] };
        Func<int, char, TokenPlaces?>? places = told switch
        {
            "none" => static (_, _) => TokenPlaces.None,
            "comment" => static (_, _) => TokenPlaces.Comment,
            "string" => static (_, _) => TokenPlaces.String,
            "unknown" => static (_, _) => null,
            _ => null,
        };
        (TextBuffer buffer, CodeEditor editor) = Make(string.Empty, TextSelection.Collapsed(0), language, places);

        Assert.True(editor.Type("\"", Start));

        Assert.Equal(expected, TextOf(buffer));
    }

    /// <summary>
    /// The pair with the longest opening text that the character ends is taken, and its closing text is added after the caret.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "/"; the pairs "("/")" and "/*"/" */"; the caret at the end.
    ///
    /// Steps:
    /// - Type "*".
    ///
    /// Expected:
    /// - "/* */", the caret after "/*".
    /// </remarks>
    [Fact]
    public void Type_TakesTheLongestOpeningText()
    {
        var language = new CodeLanguage { AutoClose = [new AutoClosePair("(", ")"), new AutoClosePair("/*", " */")] };
        (TextBuffer buffer, CodeEditor editor) = Make("/", TextSelection.Collapsed(1), language);

        Assert.True(editor.Type("*", Start));

        Assert.Equal("/* */", TextOf(buffer));
        Assert.Equal(TextSelection.Collapsed(2), editor.Selection);
    }

    /// <summary>
    /// A closing character the editor added is typed over, and Backspace right after its opening character deletes both; one the editor
    /// did not add, or one the caret left, is not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <see cref="CodeLanguage.CLike"/>; "(" typed into an empty text, or "()" written by the app.
    ///
    /// Steps:
    /// - Type ")" or press Backspace, after the caret left the pair and came back where the case says so.
    ///
    /// Expected:
    /// - Over an added ")": "()" with the caret after it; Backspace: an empty text. Otherwise ")" is inserted and Backspace deletes "(".
    /// </remarks>
    /// <param name="added">Whether the editor added the ")".</param>
    /// <param name="left">Whether the caret left the pair and came back.</param>
    /// <param name="over">The text after typing ")".</param>
    /// <param name="deleted">The text after Backspace.</param>
    [Theory]
    [InlineData(true, false, "()", "")]
    [InlineData(false, false, "())", ")")]
    [InlineData(true, true, "())", ")")]
    public void TypeAndDelete_OnlyOverAClosingTextAdded(bool added, bool left, string over, string deleted)
    {
        foreach (bool typeOver in (ReadOnlySpan<bool>)[true, false])
        {
            (TextBuffer buffer, CodeEditor editor) = Make(added ? string.Empty : "()", TextSelection.Collapsed(added ? 0 : 1), CodeLanguage.CLike);
            if (added)
            {
                Assert.True(editor.Type("(", Start));
            }

            if (left)
            {
                editor.MoveTo(2, extend: false);
                editor.MoveTo(1, extend: false);
            }

            Assert.True(typeOver ? editor.Type(")", Start) : editor.Delete(forward: false, word: false, Start));

            Assert.Equal(typeOver ? over : deleted, TextOf(buffer));
            if (typeOver)
            {
                Assert.Equal(TextSelection.Collapsed(2), editor.Selection);
            }
        }
    }

    /// <summary>
    /// A quote after a backslash is not typed over: it is inserted.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <see cref="CodeLanguage.CLike"/>; "\"" typed at the end of "x = ", then "\\".
    ///
    /// Steps:
    /// - Type "\"".
    ///
    /// Expected:
    /// - <c>x = "\""</c>: the quote inserted before the added one.
    /// </remarks>
    [Fact]
    public void Type_DoesNotGoOverAQuoteAfterABackslash()
    {
        (TextBuffer buffer, CodeEditor editor) = Make("x = ", TextSelection.Collapsed(4), CodeLanguage.CLike);
        Assert.True(editor.Type("\"", Start));
        Assert.True(editor.Type("\\", Start));

        Assert.True(editor.Type("\"", Start));

        Assert.Equal("x = \"\\\"\"", TextOf(buffer));
    }

    /// <summary>
    /// The added closing texts are forgotten when the caret leaves the pair, when Enter splits it, and when the app changes the text;
    /// nested pairs are followed each.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <see cref="CodeLanguage.CLike"/>; "((" typed into an empty text.
    ///
    /// Steps:
    /// - Look at the count; move the caret out of the inner pair; press Enter in the outer one; type "[" at the end and let the app
    ///   write.
    ///
    /// Expected:
    /// - 2, then 1, then 0, then 1 and 0.
    /// </remarks>
    [Fact]
    public void AddedCloses_AreForgottenAsTheCaretLeavesOrTheAppWrites()
    {
        (TextBuffer buffer, CodeEditor editor) = Make(string.Empty, TextSelection.Collapsed(0), CodeLanguage.CLike);
        Assert.True(editor.Type("(", Start));
        Assert.True(editor.Type("(", Start));
        Assert.Equal(2, editor.AddedCloses);

        editor.MoveTo(3, extend: false);
        Assert.Equal(1, editor.AddedCloses);

        Assert.True(editor.Newline(Start));
        Assert.Equal(0, editor.AddedCloses);

        editor.MoveTo(buffer.Length, extend: false);
        Assert.True(editor.Type("[", Start));
        Assert.Equal(1, editor.AddedCloses);
        buffer.Replace(buffer.Length, 0, "x");
        Assert.Equal(0, editor.AddedCloses);
    }

    /// <summary>
    /// Typing an opening character of Surround with text selected puts the pair around it, keeps that text selected, and is one step
    /// of undo; spaces and line breaks alone, and a quote selected alone, are replaced instead.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <see cref="CodeLanguage.CLike"/>; a text and a selection.
    ///
    /// Steps:
    /// - Type the character; undo.
    ///
    /// Expected:
    /// - The text and the selection given; after the undo, the text before.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="anchor">The selection's anchor.</param>
    /// <param name="caret">The selection's caret.</param>
    /// <param name="typed">The character typed.</param>
    /// <param name="expected">The text after.</param>
    /// <param name="newAnchor">The anchor after.</param>
    /// <param name="newCaret">The caret after.</param>
    [Theory]
    [InlineData("a bc d", 2, 4, "(", "a (bc) d", 3, 5)]
    [InlineData("a bc d", 4, 2, "<", "a <bc> d", 5, 3)]
    [InlineData("x\ny", 0, 3, "\"", "\"x\ny\"", 1, 4)]
    [InlineData("a  b", 1, 3, "(", "a(b", 2, 2)]
    [InlineData("a\"b", 1, 2, "'", "a'b", 2, 2)]
    [InlineData("a\"b", 1, 2, "\"", "a\"b", 2, 2)]
    public void Type_SurroundsTheSelection(string text, int anchor, int caret, string typed, string expected, int newAnchor, int newCaret)
    {
        (TextBuffer buffer, CodeEditor editor) = Make(text, new TextSelection(anchor, caret), CodeLanguage.CLike);

        Assert.True(editor.Type(typed, Start));

        Assert.Equal(expected, TextOf(buffer));
        Assert.Equal(new TextSelection(newAnchor, newCaret), editor.Selection);
        Assert.True(editor.Undo());
        Assert.Equal(text, TextOf(buffer));
    }

    /// <summary>
    /// A closing text added is one step of undo with its opening character.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <see cref="CodeLanguage.CLike"/>; an empty text.
    ///
    /// Steps:
    /// - Type "(", undo.
    ///
    /// Expected:
    /// - An empty text.
    /// </remarks>
    [Fact]
    public void Undo_TakesThePairAway()
    {
        (TextBuffer buffer, CodeEditor editor) = Make(string.Empty, TextSelection.Collapsed(0), CodeLanguage.CLike);
        Assert.True(editor.Type("(", Start));

        Assert.True(editor.Undo());

        Assert.Equal(string.Empty, TextOf(buffer));
    }

    /// <summary>
    /// Enter between brackets indents the new line and puts the closing bracket on the line after it with the line's indent; after an
    /// opening bracket alone it indents the new line; elsewhere it keeps the indent. A bracket that starts with a word's character
    /// starts a word.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text and a caret; the brackets of <see cref="CodeLanguage.CLike"/> and "begin"/"end"; tab stops of 4; spaces, or tabs where
    ///   <paramref name="spaces"/> is false.
    ///
    /// Steps:
    /// - Press Enter.
    ///
    /// Expected:
    /// - The text and the caret given.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="caret">The caret.</param>
    /// <param name="spaces">Whether an indent is spaces.</param>
    /// <param name="expected">The text after.</param>
    /// <param name="after">The caret after.</param>
    [Theory]
    [InlineData("{}", 1, true, "{\n    \n}", 6)]
    [InlineData("  f( )", 4, true, "  f(\n    \n   )", 9)]
    [InlineData("\t{}", 2, false, "\t{\n\t\t\n\t}", 5)]
    [InlineData("{ ", 2, true, "{ \n    ", 7)]
    [InlineData("  x", 3, true, "  x\n  ", 6)]
    [InlineData("a begin", 7, true, "a begin\n    ", 12)]
    [InlineData("abegin", 6, true, "abegin\n", 7)]
    [InlineData("{}\r\n", 1, true, "{\r\n    \r\n}\r\n", 7)]
    public void Newline_IndentsAfterBrackets(string text, int caret, bool spaces, string expected, int after)
    {
        var language = CodeLanguage.CLike with { Brackets = [.. CodeLanguage.CLike.Brackets, new BracketPair("begin", "end")] };
        (TextBuffer buffer, CodeEditor editor) = Make(text, TextSelection.Collapsed(caret), language, spaces: spaces);

        Assert.True(editor.Newline(Start));

        Assert.Equal(expected, TextOf(buffer));
        Assert.Equal(TextSelection.Collapsed(after), editor.Selection);
    }

    /// <summary>
    /// Enter looks at the rules before the brackets, as VS Code does: a rule that matches where a bracket also would is taken; a rule's
    /// After must match too; Outdent goes back to the tab stop before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The brackets of <see cref="CodeLanguage.CLike"/> and the rules: "{" before and "}" after keeps the indent; "return" before
    ///   outdents; "(" before with "x" after indents.
    ///
    /// Steps:
    /// - Press Enter.
    ///
    /// Expected:
    /// - The text and the caret given.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="caret">The caret.</param>
    /// <param name="expected">The text after.</param>
    /// <param name="after">The caret after.</param>
    [Theory]
    [InlineData("  {}", 3, "  {\n  }", 6)]
    [InlineData("      return", 12, "      return\n    ", 17)]
    [InlineData("(x", 1, "(\n    x", 6)]
    [InlineData("()", 1, "(\n    \n)", 6)]
    public void Newline_TakesARuleBeforeTheBrackets(string text, int caret, string expected, int after)
    {
        var language = CodeLanguage.CLike with
        {
            EnterRules =
            [
                new EnterRule(new Regex(@"\{\s*$"), new Regex(@"^\s*\}"), EnterAction.None),
                new EnterRule(new Regex(@"\breturn\s*$"), null, EnterAction.Outdent),
                new EnterRule(new Regex(@"\($"), new Regex("^x"), EnterAction.Indent),
            ],
        };
        (TextBuffer buffer, CodeEditor editor) = Make(text, TextSelection.Collapsed(caret), language);

        Assert.True(editor.Newline(Start));

        Assert.Equal(expected, TextOf(buffer));
        Assert.Equal(TextSelection.Collapsed(after), editor.Selection);
    }

    /// <summary>
    /// Enter in a comment writes "/// " or "// " on the next line as VS Code's C# settings do (design §13.1, the six points of the 11th
    /// round): after "///" always (a); after "//" only when text follows the caret (b); not when no character follows "//" (c); always
    /// with a space (d); at the indent of the line, and after code only with spaces around "//" (e); "///" before "//", and both before
    /// the brackets (f).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text and a caret; the language <see cref="CodeLanguage.CLike"/>.
    ///
    /// Steps:
    /// - Press Enter.
    ///
    /// Expected:
    /// - The text and the caret given.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="caret">The caret.</param>
    /// <param name="expected">The text after.</param>
    /// <param name="after">The caret after.</param>
    [Theory]
    [InlineData("/// ab", 6, "/// ab\n/// ", 11)]
    [InlineData("  /// ab", 6, "  /// \n  /// ab", 13)]
    [InlineData("// abcd", 5, "// ab\n// cd", 9)]
    [InlineData("// abcd", 7, "// abcd\n", 8)]
    [InlineData("//x", 2, "//\nx", 3)]
    [InlineData("// x", 3, "// \nx", 4)]
    [InlineData("//abcd", 4, "//ab\n// cd", 8)]
    [InlineData("    x = 1; // abcd", 16, "    x = 1; // ab\n    // cd", 24)]
    [InlineData("x=1;//abcd", 8, "x=1;//ab\ncd", 9)]
    [InlineData("// {}", 4, "// {\n// }", 8)]
    public void Newline_WritesTheCommentOnTheNextLine(string text, int caret, string expected, int after)
    {
        (TextBuffer buffer, CodeEditor editor) = Make(text, TextSelection.Collapsed(caret), CodeLanguage.CLike);

        Assert.True(editor.Newline(Start));

        Assert.Equal(expected, TextOf(buffer));
        Assert.Equal(TextSelection.Collapsed(after), editor.Selection);
    }

    /// <summary>
    /// Enter and the comment it writes on the next line are undone in one step (design §13.1, 導いた: one key's edit).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "// abcd" with the caret after "ab"; the language <see cref="CodeLanguage.CLike"/>.
    ///
    /// Steps:
    /// - Press Enter; undo.
    ///
    /// Expected:
    /// - "// abcd" again, with the caret after "ab".
    /// </remarks>
    [Fact]
    public void Newline_UndoesTheCommentWithEnter()
    {
        (TextBuffer buffer, CodeEditor editor) = Make("// abcd", TextSelection.Collapsed(5), CodeLanguage.CLike);
        Assert.True(editor.Newline(Start));

        Assert.True(editor.Undo());

        Assert.Equal("// abcd", TextOf(buffer));
        Assert.Equal(TextSelection.Collapsed(5), editor.Selection);
    }

    /// <summary>
    /// Without a language, typing, Backspace, and Enter do what they did before row CE1a.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No language; the texts "a" with the caret at the end, "{}" with the caret between, and "ab" selected.
    ///
    /// Steps:
    /// - Type "(", press Enter, and type "(".
    ///
    /// Expected:
    /// - "a(", "{\n}", and the selection replaced.
    /// </remarks>
    [Fact]
    public void NoLanguage_ChangesNothing()
    {
        (TextBuffer buffer, CodeEditor editor) = Make("a", TextSelection.Collapsed(1), language: null);
        Assert.True(editor.Type("(", Start));
        Assert.Equal("a(", TextOf(buffer));

        (buffer, editor) = Make("{}", TextSelection.Collapsed(1), language: null);
        Assert.True(editor.Newline(Start));
        Assert.Equal("{\n}", TextOf(buffer));

        (buffer, editor) = Make("ab", new TextSelection(0, 2), language: null);
        Assert.True(editor.Type("(", Start));
        Assert.Equal("(", TextOf(buffer));
    }

    /// <summary>
    /// The tokens tell the kind of text a character typed at a position is in: that of the character before it and that of the character
    /// typed, as VS Code reads them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tokenizer of strings between quotes and comments after "//"; a line and a position.
    ///
    /// Steps:
    /// - Ask the kinds at the position.
    ///
    /// Expected:
    /// - The kinds given: none in code and in an empty line, a string inside an open string and right after a closed one, a comment
    ///   after "//".
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="offset">The position.</param>
    /// <param name="expected">The kinds.</param>
    [Theory]
    [InlineData("x = ", 4, TokenPlaces.None)]
    [InlineData("", 0, TokenPlaces.None)]
    [InlineData("x = \"ab", 7, TokenPlaces.String)]
    [InlineData("x = \"ab\"", 8, TokenPlaces.String)]
    [InlineData("x = \"ab\" ", 9, TokenPlaces.None)]
    [InlineData("x // a", 6, TokenPlaces.Comment)]
    [InlineData("a\n\"b", 4, TokenPlaces.String)]
    public void PlacesIfTyped_ReadsTheTokens(string text, int offset, TokenPlaces expected)
    {
        var buffer = new TextBuffer(text);
        var tokens = new CodeTokens(buffer, new Strings(), new TokenizeLimit(1_000_000, 1_000), static () => { });

        Assert.Equal(expected, tokens.PlacesIfTyped(offset, '0'));
    }

    /// <summary>
    /// The kind of the character typed decides where the character before the caret does not: at the start of a line inside a comment
    /// opened on a line before, the caret is in a comment.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tokenizer of comments from "/*" over lines; the text "/*" and "x" on two lines.
    ///
    /// Steps:
    /// - Ask the kinds at the start of the second line.
    ///
    /// Expected:
    /// - A comment, which only the character typed there tells: there is no character before the caret in its line.
    /// </remarks>
    [Fact]
    public void PlacesIfTyped_ReadsTheCharacterTyped()
    {
        var buffer = new TextBuffer("/*\nx");
        var tokens = new CodeTokens(buffer, new BlockComments(), new TokenizeLimit(1_000_000, 1_000), static () => { });

        Assert.Equal(TokenPlaces.Comment, tokens.PlacesIfTyped(3, '0'));
    }

    /// <summary>
    /// Where the state a line is read from is not known yet, because the lines before it are more than a frame reads, a pair with NotIn
    /// is not closed; once they are read, it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field's editor and tokens over 30 lines of 1,000 characters and an empty last line, the caret on that line; the pair "\"" with
    ///   NotIn String; no lines read yet.
    ///
    /// Steps:
    /// - Type "\""; undo; read every line; type "\"" again.
    ///
    /// Expected:
    /// - The kinds are not known at first and the quote stays alone; after all the lines are read, it is closed.
    /// </remarks>
    [Fact]
    public void Type_DoesNotCloseWhereTheStateIsNotReadYet()
    {
        var buffer = new TextBuffer(string.Concat(Enumerable.Repeat(new string('a', 1_000) + "\n", 30)));
        var tokens = new CodeTokens(buffer, new Strings(), new TokenizeLimit(1_000_000, 1_000), static () => { });
        var language = new CodeLanguage { AutoClose = [new AutoClosePair("\"", "\"", TokenPlaces.String)] };
        var editor = new CodeEditor(buffer, tabSize: 4, spaces: true, static _ => { }, language, tokens.PlacesIfTyped);
        editor.Select(TextSelection.Collapsed(buffer.Length));
        int last = buffer.LineCount - 1;

        Assert.False(tokens.TryStateBefore(last, out _));
        Assert.True(editor.Type("\"", Start));
        string alone = TextOf(buffer);
        Assert.True(editor.Undo());
        while (!tokens.TryStateBefore(last, out _))
        {
            tokens.Advance(last);
        }

        Assert.True(editor.Type("\"", Start));

        Assert.EndsWith("\n\"", alone, StringComparison.Ordinal);
        Assert.EndsWith("\n\"\"", TextOf(buffer), StringComparison.Ordinal);
    }

    private static (TextBuffer Buffer, CodeEditor Editor) Make(
        string text,
        TextSelection selection,
        CodeLanguage? language,
        Func<int, char, TokenPlaces?>? places = null,
        bool spaces = true
    )
    {
        var buffer = new TextBuffer(text);
        var editor = new CodeEditor(buffer, tabSize: 4, spaces, static _ => { }, language, places);
        editor.Select(selection);
        return (buffer, editor);
    }

    private static string TextOf(TextBuffer buffer) => buffer.GetText(0, buffer.Length);

    // Comments from "/*" to the line's end and on over the lines after it; the rest is text. Nothing closes a comment.
    private sealed class BlockComments : LineTokenizer
    {
        private static readonly object Open = true;

        public override object? Tokenize(ReadOnlySpan<char> line, object? state, ref TokenWriter tokens)
        {
            int open = state is null ? line.IndexOf("/*") : 0;
            if (open < 0)
            {
                tokens.Add(0, line.Length, TokenKind.Text);
                return null;
            }

            tokens.Add(0, open, TokenKind.Text);
            tokens.Add(open, line.Length - open, TokenKind.Comment);
            return Open;
        }
    }

    // Strings from a quote to the next, or to the line's end, and comments from "//" to the line's end; nothing runs over lines.
    private sealed class Strings : LineTokenizer
    {
        public override object? Tokenize(ReadOnlySpan<char> line, object? state, ref TokenWriter tokens)
        {
            for (int i = 0; i < line.Length; )
            {
                if (line[i] == '"')
                {
                    int close = line[(i + 1)..].IndexOf('"');
                    int end = close < 0 ? line.Length : i + close + 2;
                    tokens.Add(i, end - i, TokenKind.String);
                    i = end;
                }
                else if (line[i..].StartsWith("//"))
                {
                    tokens.Add(i, line.Length - i, TokenKind.Comment);
                    break;
                }
                else
                {
                    tokens.Add(i, 1, TokenKind.Text);
                    i++;
                }
            }

            return state;
        }
    }
}
