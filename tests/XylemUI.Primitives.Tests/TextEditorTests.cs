using XylemUI.Text.Unicode;

namespace XylemUI.Primitives.Tests;

// The text field's editing model (row P02b, design §4.9): moves by cluster and by word, deletion, the selection's ends, the most
// clusters, the pasted text of a single-line field, a hidden text's words, and the undo's groups. It reads no font, so it runs on
// every OS.
public sealed class TextEditorTests
{
    private static readonly TimeSpan Start = TimeSpan.FromSeconds(1);

    /// <summary>
    /// A walk back by cluster over a long run of flags stops at each flag, reads the run once for the whole walk, and reads a new
    /// text afresh (Issue #1772).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10,000 regional indicators (U+1F1EF and U+1F1F5 in turn, 5,000 flags), then the same text with "a" before it.
    ///
    /// Steps:
    /// - From the end, one cluster back, one after another, to 0; then do the same on the new text.
    ///
    /// Expected:
    /// - Each step goes back one flag, 4 code units; the new text stops at 1 and then 0; in a debug build, which counts, the first walk
    ///   reads at most twice the text's code points looking back (one call a step without the kept runs reads about 25 million).
    /// </remarks>
    [Fact]
    public void Character_BackOverALongRunOfFlags_ReadsTheRunOnce()
    {
        var flags = new System.Text.StringBuilder();
        for (int i = 0; i < 5_000; i++)
        {
            _ = flags.Append("\U0001F1EF\U0001F1F5");
        }

        string text = flags.ToString();
        var editor = new TextEditor(multiline: false);
        editor.Reset(text);

#if DEBUG
        long before = Graphemes.LookedBack;
#endif
        var steps = new List<int>();
        for (int at = text.Length; at > 0; )
        {
            int back = editor.Character(at, forward: false);
            steps.Add(at - back);
            at = back;
        }

#if DEBUG
        long read = Graphemes.LookedBack - before;
#endif
        editor.Reset("a" + text);
        int last = editor.Character(1 + 4, forward: false);
        int first = editor.Character(1, forward: false);

        Assert.Equal(5_000, steps.Count);
        Assert.All(steps, step => Assert.Equal(4, step));
        Assert.Equal((1, 0), (last, first));
#if DEBUG
        Assert.InRange(read, 0, text.Length);
#endif
    }

    /// <summary>
    /// An edit inside a run of flags changes how the regional indicators after it pair: the runs kept from before the edit hold only up
    /// to its start, so a walk back after it stops where a fresh reading of the new text does (Issue #1772).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 20 regional indicators (U+1F1EF and U+1F1F5 in turn, 10 flags), walked back by cluster from the end to 0 to keep the runs.
    ///
    /// Steps:
    /// - Delete the tenth indicator (code units 18 to 20); walk back by cluster from the end to 0 again.
    ///
    /// Expected:
    /// - The walk stops at 36 (the last indicator stands alone now), then every 4 code units to 0: the stops of
    ///   <c>Graphemes.PreviousBoundary</c> on the new text with no runs kept.
    /// </remarks>
    [Fact]
    public void Character_BackAfterAnEditInsideARunOfFlags_StopsWhereTheNewTextBreaks()
    {
        string text = string.Concat(Enumerable.Repeat("\U0001F1EF\U0001F1F5", 10));
        var editor = new TextEditor(multiline: false);
        editor.Reset(text);
        for (int at = text.Length; at > 0; )
        {
            at = editor.Character(at, forward: false);
        }

        Assert.True(editor.ReplaceRange(18, 20, string.Empty, Start));
        string edited = editor.Text;
        var stops = new List<int>();
        var fresh = new List<int>();
        for (int at = edited.Length; at > 0; )
        {
            fresh.Add(Graphemes.PreviousBoundary(edited, at));
            at = editor.Character(at, forward: false);
            stops.Add(at);
        }

        Assert.Equal(38, edited.Length);
        Assert.Equal(fresh, stops);
        Assert.Equal([36, 32, 28, 24, 20, 16, 12, 8, 4, 0], stops);
    }

    /// <summary>
    /// A move by character goes by grapheme cluster: over a surrogate pair and a combining mark as one; a selection's end is moved to
    /// a cluster's start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "a😀éb": a, an emoji (two code units), e with a combining acute, b.
    ///
    /// Steps:
    /// - From 0, the positions one cluster forward, one after another; from the end, one back, one after another. Select from 0 to
    ///   2 (inside the emoji's pair).
    ///
    /// Expected:
    /// - 1, 3, 5, 6 forward; 5, 3, 1, 0 back; the selection's caret at 1.
    /// </remarks>
    [Fact]
    public void Character_GoesByGraphemeCluster_AndASelectionSnapsToOne()
    {
        var editor = new TextEditor(multiline: false);
        editor.Reset("a😀éb");

        var forward = new List<int>();
        for (int at = 0; at < editor.Text.Length; )
        {
            at = editor.Character(at, forward: true);
            forward.Add(at);
        }

        var back = new List<int>();
        for (int at = editor.Text.Length; at > 0; )
        {
            at = editor.Character(at, forward: false);
            back.Add(at);
        }

        editor.Select(new TextSelection(0, 2));

        Assert.Equal([1, 3, 5, 6], forward);
        Assert.Equal([5, 3, 1, 0], back);
        Assert.Equal(new TextSelection(0, 1), editor.Selection);
    }

    /// <summary>
    /// A move by word stops at the next word boundary whose word is not spaces and punctuation alone (Flutter's
    /// <c>moveByWordBoundary</c>); katakana in a row is one word, kanji are one each.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "hello, world  カタカナ漢字".
    ///
    /// Steps:
    /// - From 0, the positions one word forward, one after another; from the end, one word back, one after another.
    ///
    /// Expected:
    /// - Forward: 5 (after "hello"), 12 (after "world"), 18 (after the katakana), 19, 20. Back: 19, 18, 14, 7, 0.
    /// </remarks>
    [Fact]
    public void Word_SkipsSpacesAndPunctuation_AndTakesKatakanaTogether()
    {
        var editor = new TextEditor(multiline: false);
        editor.Reset("hello, world  カタカナ漢字");

        var forward = new List<int>();
        for (int at = 0; at < editor.Text.Length; )
        {
            at = editor.Word(at, forward: true);
            forward.Add(at);
        }

        var back = new List<int>();
        for (int at = editor.Text.Length; at > 0; )
        {
            at = editor.Word(at, forward: false);
            back.Add(at);
        }

        Assert.Equal([5, 12, 18, 19, 20], forward);
        Assert.Equal([19, 18, 14, 7, 0], back);
    }

    /// <summary>
    /// Backspace and Delete delete a cluster, or the selection; with Control, to the word's boundary; a hidden text's word moves and
    /// deletions go to its end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "one two three", the caret at its end.
    ///
    /// Steps:
    /// - Backspace; Control+Backspace; select "one" and Delete; then hide the text, put the caret at 1, and Control+Delete.
    ///
    /// Expected:
    /// - "one two thre"; "one two "; " two "; with the hidden text, " " is left of " two ": the deletion took the rest.
    /// </remarks>
    [Fact]
    public void Delete_ClusterWordOrSelection_AndAHiddenTextsWordIsTheRest()
    {
        var editor = new TextEditor(multiline: false);
        editor.Reset("one two three");

        _ = editor.Delete(forward: false, word: false, Start);
        string afterOne = editor.Text;
        _ = editor.Delete(forward: false, word: true, Start);
        string afterWord = editor.Text;
        editor.Select(new TextSelection(0, 3));
        _ = editor.Delete(forward: true, word: false, Start);
        string afterSelection = editor.Text;
        editor.Password = true;
        editor.MoveTo(1, extend: false);
        _ = editor.Delete(forward: true, word: true, Start);

        Assert.Equal(("one two thre", "one two ", " two "), (afterOne, afterWord, afterSelection));
        Assert.Equal(" ", editor.Text);
    }

    /// <summary>
    /// The most clusters cut typing and pasting to fit, a replaced selection counted out; a single-line field keeps a pasted text's
    /// first line, and a multi-line one all of it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single-line editor with at most 4 clusters, empty; and a multi-line one with none.
    ///
    /// Steps:
    /// - Type "ab"; paste "c😀de"; select "a" and type "xyz". Paste "first\r\nsecond" into the multi-line one and into an empty
    ///   single-line one with no limit.
    ///
    /// Expected:
    /// - "ab"; "abc😀"; "xbc😀" (one cluster of room); the multi-line text holds both lines, the single-line one "first".
    /// </remarks>
    [Fact]
    public void MaxLengthAndSingleLinePaste_CutTheText()
    {
        var limited = new TextEditor(multiline: false) { MaxLength = 4 };
        limited.Reset(string.Empty);
        _ = limited.Type("ab", Start);
        string typed = limited.Text;
        _ = limited.Paste("c😀de", Start);
        string pasted = limited.Text;
        limited.Select(new TextSelection(0, 1));
        _ = limited.Type("xyz", Start);

        var many = new TextEditor(multiline: true);
        many.Reset(string.Empty);
        _ = many.Paste("first\r\nsecond", Start);
        var one = new TextEditor(multiline: false);
        one.Reset(string.Empty);
        _ = one.Paste("first\r\nsecond", Start);

        Assert.Equal(("ab", "abc😀", "xbc😀"), (typed, pasted, limited.Text));
        Assert.Equal(("first\r\nsecond", "first"), (many.Text, one.Text));
    }

    /// <summary>
    /// A single-line field keeps the text before the first line break of whatever the user puts in: typed, written by an input method
    /// into a range, or composed, as of a paste; a break already in the text that the app wrote stays (Issue #1191).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Single-line editors holding "ab", the caret at 1; one more holding "a\nb", the caret at its end; a multi-line one holding
    ///   "ab", the caret at 1.
    ///
    /// Steps:
    /// - Type "x\ny" into the first; replace the range 0 to 1 of the second with "x\r\ny"; compose "x\ny" at 1 of the third and end
    ///   the composition; type "\n" into the fourth; type "c" into the fifth; type "x\ny" into the multi-line one. Undo the first.
    ///
    /// Expected:
    /// - "axb", with the caret at 2 and the edit told as changed by the rules; "xb"; "axb"; "ab"; "a\nbc"; "ax\nyb". The undo gives
    ///   "ab".
    /// </remarks>
    [Fact]
    public void SingleLine_TypedAndComposedLineBreaks_CutTheText()
    {
        static TextEditor Holding(string text, int caret, bool multiline = false)
        {
            var editor = new TextEditor(multiline);
            editor.Reset(text);
            editor.MoveTo(caret, extend: false);
            return editor;
        }

        TextEditor typed = Holding("ab", 1);
        _ = typed.Type("x\ny", Start);
        (string, TextSelection, bool) first = (typed.Text, typed.Selection, typed.Reshaped);
        TextEditor replaced = Holding("ab", 1);
        _ = replaced.ReplaceRange(0, 1, "x\r\ny", Start);
        TextEditor composed = Holding("ab", 1);
        TextSelection before = composed.Selection;
        composed.Compose(1, 1, "x\ny", 4);
        _ = composed.EndComposition("ab", before, 1, 4, Start);
        TextEditor alone = Holding("ab", 1);
        _ = alone.Type("\n", Start);
        TextEditor apps = Holding("a\nb", 3);
        _ = apps.Type("c", Start);
        TextEditor many = Holding("ab", 1, multiline: true);
        _ = many.Type("x\ny", Start);
        _ = typed.Undo();

        Assert.Equal(("axb", TextSelection.Collapsed(2), true), first);
        Assert.Equal(("xb", "axb", "ab"), (replaced.Text, composed.Text, alone.Text));
        Assert.Equal(("a\nbc", "ax\nyb"), (apps.Text, many.Text));
        Assert.Equal("ab", typed.Text);
    }

    /// <summary>
    /// A range an input method gives is written as told, inside a grapheme too, and grows only where the edit would leave half of a
    /// character: one unit of a surrogate pair. An empty range in a pair moves to the pair's start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editor holding the text given; "X" is a letter, U+1F600 a character of two units, and U+0301 a combining accent.
    ///
    /// Steps:
    /// - Replace the range with the inserted text; in another editor with the same text, compose it there with the caret at its end.
    ///
    /// Expected:
    /// - Both hold the text expected. The caret is after the inserted text, or at the end of the grapheme it is in after a
    ///   replacement.
    /// </remarks>
    /// <param name="text">The text before.</param>
    /// <param name="start">The start of the range.</param>
    /// <param name="end">The end of the range.</param>
    /// <param name="inserted">The text inserted.</param>
    /// <param name="expected">The text after.</param>
    /// <param name="caret">The caret after.</param>
    [Theory]
    [InlineData("a\uD83D\uDE00b", 2, 4, "X", "aX", 2)]
    [InlineData("a\uD83D\uDE00b", 0, 2, "X", "Xb", 1)]
    [InlineData("a\uD83D\uDE00b", 2, 2, "X", "aX\uD83D\uDE00b", 2)]
    [InlineData("\uD83D\uDE00\uD83D\uDE01", 1, 3, "", "", 0)]
    [InlineData("a\uD83D\uDE00b", 1, 3, "X", "aXb", 2)]
    [InlineData("ae\u0301b", 2, 3, "\u0300", "ae\u0300b", 3)]
    public void InputMethodRange_KeepsSurrogatePairsWhole(string text, int start, int end, string inserted, string expected, int caret)
    {
        var replaced = new TextEditor(multiline: false);
        replaced.Reset(text);
        _ = replaced.ReplaceRange(start, end, inserted, Start);
        var composed = new TextEditor(multiline: false);
        composed.Reset(text);
        composed.Compose(start, end, inserted, start + inserted.Length);

        Assert.Equal((expected, expected), (replaced.Text, composed.Text));
        Assert.Equal((caret, caret), (replaced.Selection.Caret, composed.Selection.Caret));
    }

    /// <summary>
    /// A range that cuts a character in half stays as told when the text put there brings the missing half, as an input method that
    /// composes over the text that is there does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Editors holding "a", U+1F600 (D83D DE00), and "b".
    ///
    /// Steps:
    /// - Compose DE01 over the character's second unit (2 to 3); in another, compose D83D over its first (1 to 2).
    ///
    /// Expected:
    /// - "a", U+1F601, "b"; and the text as it was.
    /// </remarks>
    [Fact]
    public void InputMethodRange_WithTheMissingHalf_StaysAsTold()
    {
        var second = new TextEditor(multiline: false);
        second.Reset("a\uD83D\uDE00b");
        second.Compose(2, 3, "\uDE01", 3);
        var first = new TextEditor(multiline: false);
        first.Reset("a\uD83D\uDE00b");
        first.Compose(1, 2, "\uD83D", 2);

        Assert.Equal(("a\uD83D\uDE01b", "a\uD83D\uDE00b"), (second.Text, first.Text));
    }

    /// <summary>
    /// Edits less than 300 ms apart are one group of undo; a move, a paste, and a cut each start a group; an edit after an undo
    /// forgets the redo; a text set from outside forgets the undo.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty editor.
    ///
    /// Steps:
    /// - Type "a", "b", "c" 100 ms apart; type "d" 400 ms later; move the caret to 0 and type "x"; paste "P". Undo four times, redo
    ///   once, type "z"; then reset the text from outside.
    ///
    /// Expected:
    /// - After each undo: "xabcd" (the paste), "abcd" (the "x"), "abc" (the "d"), "" (the "abc"); the redo gives "abc"; "z" leaves
    ///   no redo; the reset leaves no undo.
    /// </remarks>
    [Fact]
    public void Undo_GroupsEditsCloseInTime_AndAMoveOrAPasteStartsAGroup()
    {
        var editor = new TextEditor(multiline: false);
        editor.Reset(string.Empty);
        _ = editor.Type("a", Start);
        _ = editor.Type("b", Start + TimeSpan.FromMilliseconds(100));
        _ = editor.Type("c", Start + TimeSpan.FromMilliseconds(200));
        _ = editor.Type("d", Start + TimeSpan.FromMilliseconds(600));
        editor.MoveTo(0, extend: false);
        _ = editor.Type("x", Start + TimeSpan.FromMilliseconds(650));
        _ = editor.Paste("P", Start + TimeSpan.FromMilliseconds(700));

        var undone = new List<string>();
        for (int i = 0; i < 4; i++)
        {
            _ = editor.Undo();
            undone.Add(editor.Text);
        }

        _ = editor.Redo();
        string redone = editor.Text;
        _ = editor.Type("z", Start + TimeSpan.FromSeconds(5));
        bool redoAfterEdit = editor.CanRedo;
        editor.Reset("outside");

        Assert.Equal(["xabcd", "abcd", "abc", string.Empty], undone);
        Assert.Equal("abc", redone);
        Assert.False(redoAfterEdit);
        Assert.False(editor.CanUndo);
        Assert.Equal(TextSelection.Collapsed(7), editor.Selection);
    }

    /// <summary>
    /// A formatter that asks to forget the undo forgets the edit it formats with the edits before it, also when it turns the edit
    /// back to the text it started from; the next edit is recorded again. Asked outside a formatter, the undo and the redo are
    /// forgotten at once. A formatter that throws after asking leaves the undo as it was (design §13.1, "区切りの字").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty editor whose formatter asks to forget the undo when the edit holds "," and then empties the text, and throws on
    ///   "!" after asking.
    ///
    /// Steps:
    /// - Type "ab" 100 ms apart, then "," 1 s later; read whether there is an undo. Type "c"; undo; read the text and the undo. Type
    ///   "," into the empty text; read the undo and the redo. Type "d" and "e" 1 s apart, undo once; ask to forget outside a formatter; read the
    ///   undo and the redo. Type "f", then "!"; read the text and undo once.
    ///
    /// Expected:
    /// - No undo after ","; "" and no undo after the undo of "c"; no undo and no redo (of "c") after the refused ","; no undo and
    ///   no redo after the forget; "df" after the throw, and "d" after the undo.
    /// </remarks>
    [Fact]
    public void ForgetUndo_FromAFormatter_ForgetsTheEditItFormats()
    {
        var editor = new TextEditor(multiline: false);
        editor.Formatters =
        [
            (in TextEdit before, in TextEdit after) =>
            {
                if (after.Text.Contains(',', StringComparison.Ordinal))
                {
                    editor.ForgetUndo();
                    return new TextEdit(string.Empty, TextSelection.Collapsed(0));
                }

                if (after.Text.Contains('!', StringComparison.Ordinal))
                {
                    editor.ForgetUndo();
                    throw new InvalidOperationException("refused");
                }

                return after;
            },
        ];
        editor.Reset(string.Empty);
        _ = editor.Type("a", Start);
        _ = editor.Type("b", Start + TimeSpan.FromMilliseconds(100));
        _ = editor.Type(",", Start + TimeSpan.FromSeconds(1));
        bool undoAfterSeparator = editor.CanUndo;
        _ = editor.Type("c", Start + TimeSpan.FromSeconds(2));
        _ = editor.Undo();
        (string, bool) afterUndo = (editor.Text, editor.CanUndo);
        _ = editor.Type(",", Start + TimeSpan.FromSeconds(3));
        (bool, bool) afterRefused = (editor.CanUndo, editor.CanRedo);
        _ = editor.Type("d", Start + TimeSpan.FromSeconds(4));
        _ = editor.Type("e", Start + TimeSpan.FromSeconds(5));
        _ = editor.Undo();
        editor.ForgetUndo();
        (bool, bool) afterForget = (editor.CanUndo, editor.CanRedo);
        _ = editor.Type("f", Start + TimeSpan.FromSeconds(6));
        _ = Assert.Throws<InvalidOperationException>(() => editor.Type("!", Start + TimeSpan.FromSeconds(7)));
        string afterThrow = editor.Text;
        _ = editor.Undo();

        Assert.False(undoAfterSeparator);
        Assert.Equal((string.Empty, false), afterUndo);
        Assert.Equal((false, false), afterRefused);
        Assert.Equal((false, false), afterForget);
        Assert.Equal("df", afterThrow);
        Assert.Equal("d", editor.Text);
    }

    /// <summary>
    /// A double click's word is the word boundaries around the position.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "hello world".
    ///
    /// Steps:
    /// - The word at 2, at 5 (the space), and at 8.
    ///
    /// Expected:
    /// - 0 to 5, 5 to 6, 6 to 11.
    /// </remarks>
    [Fact]
    public void WordAt_IsTheBoundariesAroundThePosition()
    {
        var editor = new TextEditor(multiline: false);
        editor.Reset("hello world");

        Assert.Equal(new TextSelection(0, 5), editor.WordAt(2));
        Assert.Equal(new TextSelection(5, 6), editor.WordAt(5));
        Assert.Equal(new TextSelection(6, 11), editor.WordAt(8));
    }
}
