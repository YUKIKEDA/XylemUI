namespace XylemUI.Primitives.Tests;

// The edit path of a text field's editor (row B9, design §13.1, "編集の通り道"): the formatters every edit passes, the atomic ranges
// each edit moves, and the order of one edit. It reads no font, so it runs on every OS.
public sealed class TextEditorEditPathTests
{
    private static readonly TimeSpan Start = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Every user's edit passes the formatters: typing, pasting, deleting, cutting, an input method's committed text, its commit,
    /// and SetValue; the text being composed does not, and undo takes back the edit as the formatters left it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single-line editor whose one formatter turns the text upper case and records each call.
    ///
    /// Steps:
    /// - Type "ab"; paste "cd"; delete one cluster back; cut "AB" (all but the "C"); replace from the input method "e" at the end;
    ///   compose "f" at the end, then end the composition; SetValue "gh". Undo once.
    ///
    /// Expected:
    /// - "AB", "ABCD", "ABC", "C", "CE"; composing leaves "CEf" with no call; the commit gives "CEF"; SetValue "GH". Seven calls in
    ///   all. The undo gives "CEF", the text as formatted.
    /// </remarks>
    [Fact]
    public void Formatters_RunOnEveryEdit_NotWhileComposing()
    {
        int calls = 0;
        var editor = new TextEditor(multiline: false) { Formatters = [Upper] };
        editor.Reset(string.Empty);
        var texts = new List<string>();

        _ = editor.Type("ab", Start);
        texts.Add(editor.Text);
        _ = editor.Paste("cd", Start);
        texts.Add(editor.Text);
        _ = editor.Delete(forward: false, word: false, Start);
        texts.Add(editor.Text);
        editor.Select(new TextSelection(0, 2));
        _ = editor.Cut(Start);
        texts.Add(editor.Text);
        _ = editor.ReplaceRange(1, 1, "e", Start);
        texts.Add(editor.Text);
        string before = editor.Text;
        TextSelection selectionBefore = editor.Selection;
        editor.Compose(2, 2, "f", 3);
        texts.Add(editor.Text);
        int callsWhileComposing = calls;
        _ = editor.EndComposition(before, selectionBefore, 2, 3, Start);
        texts.Add(editor.Text);
        _ = editor.SetValue("gh", Start);
        texts.Add(editor.Text);
        _ = editor.Undo();

        Assert.Equal(["AB", "ABCD", "ABC", "C", "CE", "CEf", "CEF", "GH"], texts);
        Assert.Equal(5, callsWhileComposing);
        Assert.Equal(7, calls);
        Assert.Equal("CEF", editor.Text);

        TextEdit Upper(in TextEdit before, in TextEdit after)
        {
            calls++;
            return after with { Text = after.Text.ToUpperInvariant() };
        }
    }

    /// <summary>
    /// A formatter's value is checked: a selection past the text is clamped to it before the next formatter sees it, and a null text
    /// throws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editor whose first formatter returns its text with the caret at 99 and whose second records the selection it gets, and
    ///   one whose formatter returns a null text.
    ///
    /// Steps:
    /// - Type "ab" into each.
    ///
    /// Expected:
    /// - The second formatter gets the caret at 2, and the first editor holds "ab" with the caret at 2; the second editor throws
    ///   InvalidOperationException and keeps its text.
    /// </remarks>
    [Fact]
    public void FormatterValue_SelectionIsClamped_AndANullTextThrows()
    {
        TextSelection seen = default;
        var far = new TextEditor(multiline: false)
        {
            Formatters =
            [
                static (in TextEdit _, in TextEdit after) => after with { Selection = TextSelection.Collapsed(99) },
                (in TextEdit _, in TextEdit after) =>
                {
                    seen = after.Selection;
                    return after;
                },
            ],
        };
        far.Reset(string.Empty);
        var broken = new TextEditor(multiline: false) { Formatters = [static (in TextEdit _, in TextEdit _) => default] };
        broken.Reset("x");

        _ = far.Type("ab", Start);

        Assert.Equal(TextSelection.Collapsed(2), seen);
        Assert.Equal(("ab", TextSelection.Collapsed(2)), (far.Text, far.Selection));
        _ = Assert.Throws<InvalidOperationException>(() => broken.Type("ab", Start));
        Assert.Equal("x", broken.Text);
    }

    /// <summary>
    /// An edit the formatters refuse (they return the value before it) changes nothing and records no undo; one they change reports
    /// itself reshaped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editor with DigitsOnly, holding "1".
    ///
    /// Steps:
    /// - Type "a"; then type "2b".
    ///
    /// Expected:
    /// - "a" returns false, leaves "1", is reshaped, and leaves nothing to undo; "2b" leaves "12", reshaped, with one undo.
    /// </remarks>
    [Fact]
    public void RefusedEdit_ChangesNothing_AndARewrittenOneIsReshaped()
    {
        var editor = new TextEditor(multiline: false) { Formatters = [TextFormatters.DigitsOnly] };
        editor.Reset("1");

        bool refused = editor.Type("a", Start);
        (string, bool, bool) afterRefused = (editor.Text, editor.Reshaped, editor.CanUndo);
        _ = editor.Type("2b", Start);

        Assert.False(refused);
        Assert.Equal(("1", true, false), afterRefused);
        Assert.Equal(("12", true, true), (editor.Text, editor.Reshaped, editor.CanUndo));
    }

    /// <summary>
    /// An edit over a selection that the formatters refuse changes nothing either: the text, the selection, and the atomic range
    /// inside the selection stay, and no undo is recorded, whichever way the edit came in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "abcdefg" with a range over "cd" (2 to 4) tagged 1, "c" to "e" (2 to 5) selected, and a formatter that returns the value
    ///   before the edit.
    ///
    /// Steps:
    /// - One of: type "x"; Backspace; Delete; cut; compose "x" over the selection and end the composition.
    ///
    /// Expected:
    /// - "abcdefg", the selection 2 to 5, the range (2, 2, 1), no undo, and the ranges not told of a change.
    /// </remarks>
    /// <param name="way">The way the edit comes in.</param>
    [Theory]
    [InlineData("type")]
    [InlineData("backspace")]
    [InlineData("delete")]
    [InlineData("cut")]
    [InlineData("commit")]
    public void RefusedEdit_OverASelection_ChangesNothing(string way)
    {
        (TextEditor editor, List<AtomicRange> ranges) = WithRange("abcdefg", 2, 2, 1);
        editor.Formatters = [static (in TextEdit before, in TextEdit _) => before];
        int told = 0;
        editor.RangesChanged = () => told++;
        var selected = new TextSelection(2, 5);
        editor.Select(selected);

        switch (way)
        {
            case "type":
                _ = editor.Type("x", Start);
                break;
            case "backspace":
                _ = editor.Delete(forward: false, word: false, Start);
                break;
            case "delete":
                _ = editor.Delete(forward: true, word: false, Start);
                break;
            case "cut":
                _ = editor.Cut(Start);
                break;
            default:
                editor.Compose(2, 5, "x", 3);
                _ = editor.EndComposition("abcdefg", selected, 2, 3, Start);
                break;
        }

        Assert.Equal(("abcdefg", selected, false, 0), (editor.Text, editor.Selection, editor.CanUndo, told));
        Assert.Equal(new AtomicRange(2, 2, 1), Assert.Single(ranges));
    }

    /// <summary>
    /// MaxLength runs after the formatters: digits first, then the limit, turn a pasted "123-456" into "123456" (design §13.1,
    /// "formatter の順", PR #1212's question 9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty editor with DigitsOnly as its formatter and a MaxLength of 6.
    ///
    /// Steps:
    /// - Paste "123-456".
    ///
    /// Expected:
    /// - "123456".
    /// </remarks>
    [Fact]
    public void MaxLength_RunsAfterTheFormatters()
    {
        var editor = new TextEditor(multiline: false) { Formatters = [TextFormatters.DigitsOnly], MaxLength = 6 };
        editor.Reset(string.Empty);

        _ = editor.Paste("123-456", Start);

        Assert.Equal("123456", editor.Text);
    }

    /// <summary>
    /// An edit moves the atomic ranges (design §13.1, "不可分の範囲の API"): one before it stays, one after it moves by the change of
    /// length, an insertion at a range's start moves it, and one at its end leaves it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "ab @yy cd" with a range over "@yy" (2 to 5) tagged 1.
    ///
    /// Steps:
    /// - Type "x" at 9 (after); type "xx" at 0 (before); type "z" at the range's start (5 now); type "w" at its end (9 now).
    ///
    /// Expected:
    /// - The range at 3 after the first; at 5 after the second; at 6 after the third; still at 6 after the fourth, its tag 1 and
    ///   its length 3 throughout. The ranges told of a change twice: the two moves, not the edits after the range.
    /// </remarks>
    [Fact]
    public void Edits_MoveTheRanges_BeforeTheEditStay()
    {
        (TextEditor editor, List<AtomicRange> ranges) = WithRange("ab @yy cd", 3, 3, 1);
        int told = 0;
        editor.RangesChanged = () => told++;
        var starts = new List<int>();

        TypeAt(editor, 9, "x");
        starts.Add(ranges[0].Start);
        TypeAt(editor, 0, "xx");
        starts.Add(ranges[0].Start);
        TypeAt(editor, 5, "z");
        starts.Add(ranges[0].Start);
        TypeAt(editor, 9, "w");
        starts.Add(ranges[0].Start);

        Assert.Equal([3, 5, 6, 6], starts);
        Assert.Equal(new AtomicRange(6, 3, 1), Assert.Single(ranges));
        Assert.Equal(2, told);
    }

    /// <summary>
    /// A composition that takes text that was there (a reconversion) and changes one side of an atomic range in it keeps the range: what
    /// it left as it was at its ends is no part of the edit (Issue #1164).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "ab @yy cd" with a range over "@yy" (3, 3).
    ///
    /// Steps:
    /// - Compose the text of the case over the whole text, and end the composition.
    ///
    /// Expected:
    /// - The text of the case, with the range where "@yy" is now; no range where the composition changed the inside of it.
    /// </remarks>
    /// <param name="composed">The text composed.</param>
    /// <param name="start">Where the range is after it; -1 for none.</param>
    [Theory]
    [InlineData("ab @yy ce", 3)]
    [InlineData("a @yy cd", 2)]
    [InlineData("ab @yz cd", -1)]
    public void Composition_OverARangeItLeavesAsItWas_KeepsTheRange(string composed, int start)
    {
        const string Text = "ab @yy cd";
        (TextEditor editor, List<AtomicRange> ranges) = WithRange(Text, 3, 3, 1);
        TextSelection selection = editor.Selection;

        editor.Compose(0, Text.Length, composed, composed.Length);
        _ = editor.EndComposition(Text, selection, 0, composed.Length, TimeSpan.Zero);

        Assert.Equal(composed, editor.Text);
        Assert.Equal(start < 0 ? [] : [new AtomicRange(start, 3, 1)], ranges);
    }

    /// <summary>
    /// A character typed at a range's start that is the range's first character moves the range: the edit is found where it was
    /// typed, not past the characters it shares with the range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "a @b" with a range over "@b" (2, 2).
    ///
    /// Steps:
    /// - Type "@" at 2.
    ///
    /// Expected:
    /// - "a @@b" with the range at 3.
    /// </remarks>
    [Fact]
    public void TypingTheRangesFirstCharacterBeforeIt_MovesTheRange()
    {
        (TextEditor editor, List<AtomicRange> ranges) = WithRange("a @b", 2, 2, null);

        TypeAt(editor, 2, "@");

        Assert.Equal(("a @@b", new AtomicRange(3, 2, null)), (editor.Text, Assert.Single(ranges)));
    }

    /// <summary>
    /// A range is taken away when an edit removes its first character or replaces part of it; its text stays as plain text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "@ab @cd" with ranges over "@ab" (0, 3) and "@cd" (4, 3).
    ///
    /// Steps:
    /// - Replace 1 to 2 (the first's "a") with "X", as an input method's committed text; then replace 3 to 5 (the space and the
    ///   second's "@") with "Y".
    ///
    /// Expected:
    /// - "@Xb @cd" with only the second range; then "@XbYcd" with none.
    /// </remarks>
    [Fact]
    public void Edits_DropARangeTheyOverlap()
    {
        var editor = new TextEditor(multiline: false) { Ranges = [new AtomicRange(0, 3, "a"), new AtomicRange(4, 3, "c")] };
        SetText(editor, "@ab @cd");

        _ = editor.ReplaceRange(1, 2, "X", Start);
        AtomicRange[] afterFirst = [.. editor.Ranges];
        _ = editor.ReplaceRange(3, 5, "Y", Start);

        Assert.Equal("@XbYcd", editor.Text);
        Assert.Equal([new AtomicRange(4, 3, "c")], afterFirst);
        Assert.Empty(editor.Ranges);
    }

    /// <summary>
    /// The order of one edit (design §13.1, "1 つの編集の順"): Backspace, Delete, and a word's deletion that touch a range widen to all
    /// of it before the formatters see the edit, so that a formatter sees the whole range removed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "a @yy b" with a range over "@yy" (2, 3), and a formatter that records the text after each edit.
    ///
    /// Steps:
    /// - With the caret at 5 (after the range), Backspace. Reset, the caret at 2, Delete. Reset, the caret at 5, Control+Backspace.
    ///
    /// Expected:
    /// - Each leaves "a  b" with no range, and the formatter saw "a  b" each time (never "a @y b").
    /// </remarks>
    [Fact]
    public void DeletionTouchingARange_TakesAllOfIt_BeforeTheFormatters()
    {
        var seen = new List<string>();
        var results = new List<(string, int)>();
        foreach ((int caret, bool forward, bool word) in new[] { (5, false, false), (2, true, false), (5, false, true) })
        {
            var editor = new TextEditor(multiline: false)
            {
                Formatters = [(in TextEdit _, in TextEdit after) => Record(seen, after)],
                Ranges = [new AtomicRange(2, 3, null)],
            };
            SetText(editor, "a @yy b");
            editor.Select(TextSelection.Collapsed(caret));
            _ = editor.Delete(forward, word, Start);
            results.Add((editor.Text, editor.Ranges!.Count));
        }

        Assert.Equal([("a  b", 0), ("a  b", 0), ("a  b", 0)], results);
        Assert.Equal(["a  b", "a  b", "a  b"], seen);
    }

    /// <summary>
    /// The caret and the selection's ends do not stop inside a range (design §13.1, "キャレットと選択の端"): a move forward leaves at
    /// its end, one back at its start, and a position put there (a press) goes to the nearer end, its start when both are as near; a
    /// double click's word widens to hold the range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "a @yyy b" with a range over "@yyy" (2, 4).
    ///
    /// Steps:
    /// - From 2, move one cluster forward (to 3) as a move forward; from 6, one back (to 5) as a move back; put the caret at 3, at 5,
    ///   and at 4; take the word at 3.
    ///
    /// Expected:
    /// - 6; 2; 2, 6, and 2 (as near); the word from 2 to 6.
    /// </remarks>
    [Fact]
    public void Caret_LeavesARangeOnItsSide_OrAtTheNearerEnd()
    {
        (TextEditor editor, _) = WithRange("a @yyy b", 2, 4, null);
        var carets = new List<int>();

        editor.Select(TextSelection.Collapsed(2));
        editor.MoveTo(editor.Character(2, forward: true), extend: false, side: 1);
        carets.Add(editor.Selection.Caret);
        editor.MoveTo(editor.Character(6, forward: false), extend: false, side: -1);
        carets.Add(editor.Selection.Caret);
        foreach (int at in new[] { 3, 5, 4 })
        {
            editor.Select(TextSelection.Collapsed(at));
            carets.Add(editor.Selection.Caret);
        }

        Assert.Equal([6, 2, 2, 6, 2], carets);
        Assert.Equal(new TextSelection(2, 6), editor.WordAt(3));
    }

    /// <summary>
    /// Undo brings back the ranges an edit took away, with their tags, and redo takes them away again; an edit that touches no range
    /// records none (design §13.1, "取り消しとやり直し").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "x @yy" with a range over "@yy" (2, 3) tagged "id".
    ///
    /// Steps:
    /// - With the caret at the end, Backspace (the range goes); undo; redo; undo.
    ///
    /// Expected:
    /// - After the Backspace "x " with none; after the undo "x @yy" with the range (2, 3, "id"); after the redo none; after the
    ///   second undo the range again.
    /// </remarks>
    [Fact]
    public void Undo_BringsBackTheRanges_AndRedoTakesThemAgain()
    {
        (TextEditor editor, List<AtomicRange> ranges) = WithRange("x @yy", 2, 3, "id");
        var counts = new List<int>();

        _ = editor.Delete(forward: false, word: false, Start);
        counts.Add(ranges.Count);
        _ = editor.Undo();
        AtomicRange[] undone = [.. ranges];
        string undoneText = editor.Text;
        _ = editor.Redo();
        counts.Add(ranges.Count);
        _ = editor.Undo();

        Assert.Equal([0, 0], counts);
        Assert.Equal(("x @yy", new AtomicRange(2, 3, "id")), (undoneText, Assert.Single(undone)));
        Assert.Equal(new AtomicRange(2, 3, "id"), Assert.Single(ranges));
    }

    /// <summary>
    /// InsertAtomic replaces a range with text that becomes an atomic range, in one undo of its own, passing no formatter; undo takes
    /// the text and the range back, and redo puts both again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editor holding "hi @ya" with no range, a formatter that turns the text upper case.
    ///
    /// Steps:
    /// - Type "!" (a group of typing); InsertAtomic over "@ya" (3 to 6) the text "@yamada" tagged 7; undo; redo.
    ///
    /// Expected:
    /// - "HI @YA!" after typing; then "HI @yamada!" with the range (3, 7, 7) and the caret at 10; the undo gives "HI @YA!" with no
    ///   range; the redo the range again.
    /// </remarks>
    [Fact]
    public void InsertAtomic_IsOneUndo_AndPassesNoFormatter()
    {
        var editor = new TextEditor(multiline: false)
        {
            Formatters = [static (in TextEdit _, in TextEdit after) => after with { Text = after.Text.ToUpperInvariant() }],
            Ranges = [],
        };
        SetText(editor, "hi @ya");
        editor.Select(TextSelection.Collapsed(6));
        _ = editor.Type("!", Start);
        string typed = editor.Text;

        editor.InsertAtomic(3, 6, "@yamada", string.Empty, 7, Start + TimeSpan.FromSeconds(1));
        (string, AtomicRange, TextSelection) inserted = (editor.Text, Assert.Single(editor.Ranges!), editor.Selection);
        _ = editor.Undo();
        (string, int) undone = (editor.Text, editor.Ranges!.Count);
        _ = editor.Redo();

        Assert.Equal("HI @YA!", typed);
        Assert.Equal(("HI @yamada!", new AtomicRange(3, 7, 7), TextSelection.Collapsed(10)), inserted);
        Assert.Equal(("HI @YA!", 0), undone);
        Assert.Equal(new AtomicRange(3, 7, 7), Assert.Single(editor.Ranges!));
    }

    /// <summary>
    /// A text set from outside takes all the ranges away and tells of it (design §13.1, "アプリが文字を書いた時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "@a" with a range over it.
    ///
    /// Steps:
    /// - Reset the text to "@a" (the same text) from outside.
    ///
    /// Expected:
    /// - No range, and one call of RangesChanged.
    /// </remarks>
    [Fact]
    public void Reset_TakesAllRangesAway()
    {
        (TextEditor editor, List<AtomicRange> ranges) = WithRange("@a", 0, 2, null);
        int told = 0;
        editor.RangesChanged = () => told++;

        editor.Reset("@a");

        Assert.Empty(ranges);
        Assert.Equal(1, told);
    }

    /// <summary>
    /// A paste of the text a field copied last brings its ranges back where it is pasted, into an editor with ranges; another text,
    /// a text the formatters change, and an editor with no ranges get none (design §13.1, "コピーと貼り付け").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "@a b" remembered as copied, with a range over "@a" (0, 2) tagged "t".
    ///
    /// Steps:
    /// - Paste "@a b" at 1 into "xy" with ranges; paste "@a c" into an editor with ranges; paste "@a b" into an editor whose formatter
    ///   turns the text upper case; paste "@a b" into an editor with no ranges.
    ///
    /// Expected:
    /// - "x@a by" with the range (1, 2, "t"); the other three hold no range.
    /// </remarks>
    [Fact]
    public void Paste_OfTheTextCopiedLast_BringsItsRangesBack()
    {
        AtomicClipboard.Remember("@a b", [new AtomicRange(0, 2, "t")]);
        var same = new TextEditor(multiline: false) { Ranges = [] };
        SetText(same, "xy");
        same.Select(TextSelection.Collapsed(1));
        var other = new TextEditor(multiline: false) { Ranges = [] };
        SetText(other, string.Empty);
        var formatted = new TextEditor(multiline: false)
        {
            Ranges = [],
            Formatters = [static (in TextEdit _, in TextEdit after) => after with { Text = after.Text.ToUpperInvariant() }],
        };
        SetText(formatted, string.Empty);
        var none = new TextEditor(multiline: false);
        SetText(none, string.Empty);

        _ = same.Paste("@a b", Start);
        _ = other.Paste("@a c", Start);
        _ = formatted.Paste("@a b", Start);
        _ = none.Paste("@a b", Start);
        AtomicClipboard.Remember(string.Empty, null);

        Assert.Equal(("x@a by", new AtomicRange(1, 2, "t")), (same.Text, Assert.Single(same.Ranges!)));
        Assert.Empty(other.Ranges!);
        Assert.Empty(formatted.Ranges!);
        Assert.Null(none.Ranges);
    }

    /// <summary>
    /// The ranges a copy carries are those wholly inside the copied part, from its start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "@a @b @c" with ranges (0, 2), (3, 2), and (6, 2).
    ///
    /// Steps:
    /// - Take the ranges in 1 to 8, in 3 to 5 (from a range's start to its end), and in 4 to 5.
    ///
    /// Expected:
    /// - The ranges (2, 2) and (5, 2) from 1; (0, 2) from 3; none from 4.
    /// </remarks>
    [Fact]
    public void RangesIn_AreTheRangesWhollyInsideFromItsStart()
    {
        var editor = new TextEditor(multiline: false)
        {
            Ranges = [new AtomicRange(0, 2, null), new AtomicRange(3, 2, null), new AtomicRange(6, 2, null)],
        };
        SetText(editor, "@a @b @c");

        Assert.Equal([new AtomicRange(2, 2, null), new AtomicRange(5, 2, null)], editor.RangesIn(1, 8)!);
        Assert.Equal([new AtomicRange(0, 2, null)], editor.RangesIn(3, 5)!);
        Assert.Null(editor.RangesIn(4, 5));
    }

    /// <summary>
    /// A composition that replaces an emoji by another whose UTF-16 code units start or end the same passes the formatters as whole
    /// characters: what they drop or cut leaves no half of a character (Issue #1164).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An editor holding "a" and U+1F600 with the caret at its end, and one of: a formatter that keeps the ASCII letters alone; a
    ///   formatter that drops U+1F601; a MaxLength of 1, which the app's text is already over.
    ///
    /// Steps:
    /// - Compose U+1F601, which shares its first code unit with U+1F600, in the place of U+1F600; end the composition.
    ///
    /// Expected:
    /// - "a" with the caret at 1 in each, and the editor reports itself reshaped.
    /// </remarks>
    /// <param name="formatter">What cuts the emoji.</param>
    [Theory]
    [InlineData("allow")]
    [InlineData("deny")]
    [InlineData("length")]
    public void Composition_OverAnEmoji_ThatIsCut_LeavesNoHalf(string formatter)
    {
        const string before = "a\U0001F600";
        var editor = new TextEditor(multiline: false)
        {
            Formatters = formatter switch
            {
                "allow" => [TextFormatters.Allow(static rune => rune.IsAscii)],
                "deny" => [TextFormatters.Deny(static rune => rune.Value == 0x1F601)],
                _ => null,
            },
            MaxLength = formatter == "length" ? 1 : null,
        };
        editor.Reset(before);

        editor.Compose(1, 3, "\U0001F601", 3);
        bool reshaped = editor.EndComposition(before, TextSelection.Collapsed(3), 1, 3, Start);

        Assert.Equal(("a", TextSelection.Collapsed(1), true), (editor.Text, editor.Selection, reshaped));
    }

    /// <summary>
    /// A composition at an atomic range's start moves the range, as typing there does, also when its text starts as the range does:
    /// the edit is found where the input method composed (Issue #1164).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text that is one atomic range tagged 1: "@yy", or U+1F600.
    ///
    /// Steps:
    /// - Compose at 0, with the caret there, a text whose first code unit is the range's ("@", or U+1F601); end the composition; undo.
    ///
    /// Expected:
    /// - The range moved by the text's length, and back at 0 after the undo.
    /// </remarks>
    /// <param name="text">The text of the range.</param>
    /// <param name="composed">The text composed before it.</param>
    [Theory]
    [InlineData("@yy", "@")]
    [InlineData("\U0001F600", "\U0001F601")]
    public void Composition_AtARangesStart_ThatStartsAsTheRange_MovesIt(string text, string composed)
    {
        (TextEditor editor, List<AtomicRange> ranges) = WithRange(text, 0, text.Length, 1);
        editor.Select(TextSelection.Collapsed(0));

        editor.Compose(0, 0, composed, composed.Length);
        _ = editor.EndComposition(text, TextSelection.Collapsed(0), 0, composed.Length, Start);
        AtomicRange[] after = [.. ranges];
        _ = editor.Undo();

        Assert.Equal([new AtomicRange(composed.Length, text.Length, 1)], after);
        Assert.Equal(text, editor.Text);
        Assert.Equal([new AtomicRange(0, text.Length, 1)], ranges);
    }

    private static (TextEditor Editor, List<AtomicRange> Ranges) WithRange(string text, int start, int length, object? tag)
    {
        List<AtomicRange> ranges = [];
        var editor = new TextEditor(multiline: false) { Ranges = ranges };
        editor.Reset(text);
        ranges.Add(new AtomicRange(start, length, tag));
        editor.Select(TextSelection.Collapsed(text.Length));
        return (editor, ranges);
    }

    // Sets the text and keeps the ranges given (a reset takes them away).
    private static void SetText(TextEditor editor, string text)
    {
        List<AtomicRange>? ranges = editor.Ranges;
        AtomicRange[] kept = ranges is null ? [] : [.. ranges];
        editor.Reset(text);
        ranges?.AddRange(kept);
        editor.Select(TextSelection.Collapsed(text.Length));
    }

    private static void TypeAt(TextEditor editor, int at, string text)
    {
        editor.Select(TextSelection.Collapsed(at));
        _ = editor.Type(text, Start);
    }

    private static TextEdit Record(List<string> seen, in TextEdit after)
    {
        seen.Add(after.Text);
        return after;
    }
}
