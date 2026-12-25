using XylemUI.Text;

namespace XylemUI.Primitives.Tests;

// The code field's editing model (row DV3, design §13.1, "文書とコードの表示", "コードの欄"): what it adds to the text field's (indents,
// Home, whole lines on the clipboard), its undo, the app's changes, and a composition. It reads no font, so it runs on every OS.
public sealed class CodeEditorTests
{
    private static readonly TimeSpan Start = TimeSpan.FromSeconds(1);

    // Longer than the time in which edits join one group of undo.
    private static readonly TimeSpan Later = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Enter copies the spaces and tabs the line starts with, up to the caret, and writes the line break the text has there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text; the caret at a position; spaces for indents.
    ///
    /// Steps:
    /// - Press Enter (<c>Newline</c>).
    ///
    /// Expected:
    /// - The new line starts with the indent before the caret; a text of CRLF gets CRLF, one of CR gets CR, and one with no line
    ///   break LF. The caret is after the indent.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="caret">The caret.</param>
    /// <param name="expected">The text after.</param>
    /// <param name="after">The caret after.</param>
    [Theory]
    [InlineData("  \tab", 5, "  \tab\n  \t", 9)]
    [InlineData("    ab", 2, "  \n    ab", 5)]
    [InlineData("  a\r\nb", 3, "  a\r\n  \r\nb", 7)]
    [InlineData("a\r\n  b", 6, "a\r\n  b\r\n  ", 10)]
    [InlineData("a\rb", 3, "a\rb\r", 4)]
    [InlineData("", 0, "\n", 1)]
    public void Newline_KeepsTheIndentAndTheTextsLineBreak(string text, int caret, string expected, int after)
    {
        (TextBuffer buffer, CodeEditor editor) = Make(text, new TextSelection(caret, caret));

        Assert.True(editor.Newline(Start));

        Assert.Equal(expected, TextOf(buffer));
        Assert.Equal(TextSelection.Collapsed(after), editor.Selection);
    }

    /// <summary>
    /// Tab in one line goes to the next tab stop, replacing the selection; over lines it indents each to its next tab stop, the empty
    /// ones left empty and a last line whose start the selection ends at left alone; the selection keeps its text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text and a selection; tab stops of 4; spaces, or tabs where <paramref name="spaces"/> is false.
    ///
    /// Steps:
    /// - Press Tab (<c>Indent</c>).
    ///
    /// Expected:
    /// - The text and the selection given.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="anchor">The selection's anchor.</param>
    /// <param name="caret">The selection's caret.</param>
    /// <param name="spaces">Whether Tab writes spaces.</param>
    /// <param name="expected">The text after.</param>
    /// <param name="newAnchor">The anchor after.</param>
    /// <param name="newCaret">The caret after.</param>
    [Theory]
    [InlineData("ab", 2, 2, true, "ab  ", 4, 4)]
    [InlineData("\ta", 1, 1, true, "\t    a", 5, 5)]
    [InlineData("漢a", 1, 1, true, "漢  a", 3, 3)]
    [InlineData("abcd", 1, 3, true, "a   d", 4, 4)]
    [InlineData("ab", 1, 1, false, "a\tb", 2, 2)]
    [InlineData("a\n\n  b\nc", 0, 7, true, "    a\n\n    b\nc", 0, 13)]
    [InlineData("a\nb", 3, 1, true, "    a\n    b", 11, 5)]
    [InlineData("a\nb", 1, 3, false, "\ta\n\tb", 2, 5)]
    public void Indent_GoesToTheNextTabStop(string text, int anchor, int caret, bool spaces, string expected, int newAnchor, int newCaret)
    {
        (TextBuffer buffer, CodeEditor editor) = Make(text, new TextSelection(anchor, caret), spaces);

        Assert.True(editor.Indent(Start));

        Assert.Equal(expected, TextOf(buffer));
        Assert.Equal(new TextSelection(newAnchor, newCaret), editor.Selection);
    }

    /// <summary>
    /// Shift+Tab takes each line the selection touches back to the tab stop before, and does nothing to lines with no indent.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text and a selection; tab stops of 4.
    ///
    /// Steps:
    /// - Press Shift+Tab (<c>Outdent</c>).
    ///
    /// Expected:
    /// - The text and the selection given; no change is told for a text with no indent.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="anchor">The selection's anchor.</param>
    /// <param name="caret">The selection's caret.</param>
    /// <param name="expected">The text after.</param>
    /// <param name="newAnchor">The anchor after.</param>
    /// <param name="newCaret">The caret after.</param>
    [Theory]
    [InlineData("      a", 7, 7, "    a", 5, 5)]
    [InlineData("    a", 5, 5, "a", 1, 1)]
    [InlineData("    a", 2, 2, "a", 0, 0)]
    [InlineData("\t\ta", 3, 3, "\ta", 2, 2)]
    [InlineData("    a\n  b\nc", 5, 11, "a\nb\nc", 1, 5)]
    [InlineData("a", 1, 1, "a", 1, 1)]
    public void Outdent_GoesToTheTabStopBefore(string text, int anchor, int caret, string expected, int newAnchor, int newCaret)
    {
        (TextBuffer buffer, CodeEditor editor) = Make(text, new TextSelection(anchor, caret));

        bool changed = editor.Outdent(Start);

        Assert.Equal(text != expected, changed);
        Assert.Equal(expected, TextOf(buffer));
        Assert.Equal(new TextSelection(newAnchor, newCaret), editor.Selection);
    }

    /// <summary>
    /// Backspace in the spaces a line starts with goes back to the tab stop before; after other text it deletes one character, a line
    /// break as one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text; the caret at a position; tab stops of 4.
    ///
    /// Steps:
    /// - Press Backspace.
    ///
    /// Expected:
    /// - The text given.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="caret">The caret.</param>
    /// <param name="expected">The text after.</param>
    [Theory]
    [InlineData("        a", 8, "    a")]
    [InlineData("      a", 6, "    a")]
    [InlineData("\t  a", 3, "\ta")]
    [InlineData("\ta", 1, "a")]
    [InlineData("a    ", 5, "a   ")]
    [InlineData("a\r\nb", 3, "ab")]
    [InlineData("a", 0, "a")]
    public void Backspace_InTheIndent_GoesToTheTabStop(string text, int caret, string expected)
    {
        (TextBuffer buffer, CodeEditor editor) = Make(text, new TextSelection(caret, caret));

        _ = editor.Delete(forward: false, word: false, Start);

        Assert.Equal(expected, TextOf(buffer));
    }

    /// <summary>
    /// Home goes to the line's first character that is no space, and from there to the line's start and back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "a", "  \tbc", "   " on three lines.
    ///
    /// Steps:
    /// - Where Home goes from: the end of the second line, its first character, its start, inside its indent; the end of the third.
    ///
    /// Expected:
    /// - The first character; the start; the first character; the first character; the third line's start.
    /// </remarks>
    [Fact]
    public void Home_GoesToTheFirstCharacter_ThenToTheStart()
    {
        (_, CodeEditor editor) = Make("a\n  \tbc\n   ", default);

        int[] homes = [editor.Home(7), editor.Home(5), editor.Home(2), editor.Home(3), editor.Home(11)];

        Assert.Equal([5, 2, 5, 5, 8], homes);
    }

    /// <summary>
    /// With nothing selected, copy and cut take the caret's whole line with its line break, and a paste of it goes above the caret's
    /// line; text from elsewhere is pasted at the caret, with the text's line breaks.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "one", "two", "three" on lines of CRLF, the caret in "two".
    ///
    /// Steps:
    /// - Copy; cut; move into "three" (now the second line) and paste what was cut; undo the paste; paste "x", LF, "y".
    /// - Cut the last line of a text of two.
    ///
    /// Expected:
    /// - "two" with CRLF from both; the lines "one", "two", "three" with the caret one character into "three"; then "txCRLFyhree".
    /// - The first line alone, with no line break left after it.
    /// </remarks>
    [Fact]
    public void CopyAndCut_WithNoSelection_TakeTheLine()
    {
        (TextBuffer buffer, CodeEditor editor) = Make("one\r\ntwo\r\nthree", TextSelection.Collapsed(6));

        string copied = editor.Copied();
        Assert.True(editor.Cut(Start));
        string cut = TextOf(buffer);
        editor.MoveTo(6, extend: false);
        Assert.True(editor.Paste(copied, Start));
        (string, TextSelection) pasted = (TextOf(buffer), editor.Selection);
        Assert.True(editor.Undo());
        Assert.True(editor.Paste("x\ny", Start));

        Assert.Equal("two\r\n", copied);
        Assert.Equal("one\r\nthree", cut);
        Assert.Equal(("one\r\ntwo\r\nthree", TextSelection.Collapsed(11)), pasted);
        Assert.Equal("one\r\ntx\r\nyhree", TextOf(buffer));

        (TextBuffer two, CodeEditor last) = Make("a\nb", TextSelection.Collapsed(3));
        Assert.Equal("b\n", last.Copied());
        Assert.True(last.Cut(Start));
        Assert.Equal("a", TextOf(two));
        Assert.Equal(TextSelection.Collapsed(1), last.Selection);
    }

    /// <summary>
    /// An undo and a redo bring the text and the selection back; typing joins one group, an indent is a group of its own; the app's
    /// change forgets them and moves the selection with its text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty text.
    ///
    /// Steps:
    /// - Type "a", "b"; select both; indent as one line (it replaces them); undo twice; redo twice.
    /// - Write "xx" at the start from the app; undo.
    ///
    /// Expected:
    /// - "ab" with it selected, "", "ab", then four spaces.
    /// - The caret two further, and nothing to undo.
    /// </remarks>
    [Fact]
    public void Undo_BringsTheTextAndTheSelectionBack_AndTheAppsChangeForgetsIt()
    {
        (TextBuffer buffer, CodeEditor editor) = Make(string.Empty, default);

        Assert.True(editor.Type("a", Start));
        Assert.True(editor.Type("b", Start));
        editor.Select(new TextSelection(0, 2));
        Assert.True(editor.Indent(Later));
        Assert.True(editor.Undo());
        (string, TextSelection) first = (TextOf(buffer), editor.Selection);
        Assert.True(editor.Undo());
        string second = TextOf(buffer);
        Assert.True(editor.Redo());
        string redone = TextOf(buffer);
        Assert.True(editor.Redo());
        string again = TextOf(buffer);
        TextSelection caret = editor.Selection;
        buffer.Replace(0, 0, "xx");

        Assert.Equal(("ab", new TextSelection(0, 2)), first);
        Assert.Equal((string.Empty, "ab", "    "), (second, redone, again));
        Assert.Equal(TextSelection.Collapsed(caret.Caret + 2), editor.Selection);
        Assert.False(editor.CanUndo);
        Assert.False(editor.Undo());
    }

    /// <summary>
    /// A composition writes the text while it runs and is one undo when it ends; one the app's change came into has nothing to undo.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "a" and "b" with the caret between them.
    ///
    /// Steps:
    /// - Compose "k", then "か" over it, commit "蚊" over it, and end; undo.
    /// - Compose "k"; write "x" at the start from the app; end.
    ///
    /// Expected:
    /// - "a蚊b" while and after; "ab" with the caret at 1 after the undo.
    /// - The composition moved by one, "xakb", and nothing to undo.
    /// </remarks>
    [Fact]
    public void Composition_IsOneUndo()
    {
        (TextBuffer buffer, CodeEditor editor) = Make("ab", TextSelection.Collapsed(1));

        editor.Compose(1, 1, "k", 2);
        editor.Compose(1, 2, "か", 2);
        Assert.True(editor.ReplaceRange(1, 2, "蚊", Start));
        (int Start, int End)? composing = editor.Composition;
        editor.EndComposition(Start);
        string composed = TextOf(buffer);
        Assert.True(editor.Undo());
        (string, TextSelection) undone = (TextOf(buffer), editor.Selection);
        editor.Compose(1, 1, "k", 2);
        buffer.Replace(0, 0, "x");
        (int Start, int End)? moved = editor.Composition;
        editor.EndComposition(Start);

        Assert.Equal((1, 2), composing);
        Assert.Equal("a蚊b", composed);
        Assert.Equal(("ab", TextSelection.Collapsed(1)), undone);
        Assert.Equal((2, 3), moved);
        Assert.Equal("xakb", TextOf(buffer));
        Assert.False(editor.CanUndo);
    }

    /// <summary>
    /// The moves by character and by word give the positions the text field's editor gives on the same text, over line breaks and a
    /// line longer than the part read at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of three lines of LF, the second 5,000 characters long, with words, punctuation, an emoji, and a combining mark; the
    ///   text field's editor and the code field's over it.
    ///
    /// Steps:
    /// - From the start to the end and back, by character and by word.
    ///
    /// Expected:
    /// - The same positions.
    /// </remarks>
    [Fact]
    public void Moves_AreTheTextFields()
    {
        string text = "one, two\n" + string.Concat(Enumerable.Repeat("ab 😀e\u0301. ", 556)) + "\n  end";
        (_, CodeEditor editor) = Make(text, default);
        var field = new TextEditor(multiline: true);
        field.Reset(text);

        foreach (bool forward in new[] { true, false })
        {
            int from = forward ? 0 : text.Length;
            int to = text.Length - from;
            for (int at = from; at != to; at = field.Character(at, forward))
            {
                Assert.Equal(field.Character(at, forward), editor.Character(at, forward));
            }

            for (int at = from; at != to; at = field.Word(at, forward))
            {
                Assert.Equal(field.Word(at, forward), editor.Word(at, forward));
            }
        }
    }

    /// <summary>
    /// In a very long line, whose clusters and words are read from the part near the caret, the moves and Backspace work right after a
    /// space that no other is near.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line of 5,000 "n", a space, and "nn", after a line "a"; the caret after the space.
    ///
    /// Steps:
    /// - Go one character and one word back, and one character on; press Backspace.
    ///
    /// Expected:
    /// - The place before the space; a place inside the same line before it; the place after the next "n". Backspace takes the space.
    /// </remarks>
    [Fact]
    public void VeryLongLine_AfterItsOnlySpace_MovesAndDeletes()
    {
        string word = new('n', 5_000);
        int caret = 2 + word.Length + 1;
        (TextBuffer buffer, CodeEditor editor) = Make("a\n" + word + " nn", TextSelection.Collapsed(caret));

        Assert.Equal(caret - 1, editor.Character(caret, forward: false));
        Assert.InRange(editor.Word(caret, forward: false), 2, caret - 2);
        Assert.Equal(caret + 1, editor.Character(caret, forward: true));
        Assert.True(editor.Delete(forward: false, word: false, Start));

        Assert.Equal("a\n" + word + "nn", TextOf(buffer));
        Assert.Equal(TextSelection.Collapsed(caret - 1), editor.Selection);
    }

    private static (TextBuffer Buffer, CodeEditor Editor) Make(string text, TextSelection selection, bool spaces = true)
    {
        var buffer = new TextBuffer(text);
        var editor = new CodeEditor(buffer, tabSize: 4, spaces, static _ => { });
        editor.Select(selection);
        return (buffer, editor);
    }

    private static string TextOf(TextBuffer buffer) => buffer.GetText(0, buffer.Length);
}
