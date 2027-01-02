using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The text field's edit path (row B9, design §13.1, "編集の通り道") in a headless app: the formatters on each way in, the atomic
// ranges, the decorations, the lines of a field of many, and the frames before and after the text. Its text is the test font's "n"
// at 14 px, 8.54 px wide, on lines 20.272 px high.
public sealed class TextFieldEditPathTests
{
    private const float N = 0.61f * 14;
    private const float Line = 20.272f;

    /// <summary>
    /// The field's formatters, MaxLength after them, run on typing, pasting, the input method's commit, and SetValue; the text being
    /// composed is not formatted, and SetValue is one undo (design §13.1, "formatter", "a11y の SetValue").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line with DigitsOnly and a MaxLength of 4, empty, with the focus.
    ///
    /// Steps:
    /// - Type "1a2"; paste "x3"; compose "4b" at the end; commit "4b"; SetValue "98765z" as assistive technology does; Control+Z.
    ///
    /// Expected:
    /// - "12"; "123"; while composing the field holds "1234b" and the signal "123"; the commit leaves "1234"; SetValue "9876"; the
    ///   undo "1234".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Formatters_RunOnEachWayIn_NotOnTheComposition()
    {
        var text = Signal.Create(string.Empty);
        await using Field field = await Field.StartAsync(text, new TextFieldOptions { Formatters = [TextFormatters.DigitsOnly], MaxLength = 4 });
        var values = new List<string>();

        field.App.Keyboard.Type("1a2");
        values.Add(text.Get());
        field.App.Clipboard.Text = "x3";
        _ = field.App.Keyboard.Press(Key.V, KeyModifiers.Control);
        values.Add(text.Get());
        _ = field.App.Ime.Compose("4b", cursor: 2);
        (string, string) composing = (field.Text, text.Get());
        _ = field.App.Ime.Commit("4b");
        values.Add(text.Get());
        Assert.True(field.App.Tree.SetAccessibilityValueFromOutside(field.Edit, "98765z"));
        values.Add(text.Get());
        _ = field.App.Keyboard.Press(Key.Z, KeyModifiers.Control);
        values.Add(text.Get());

        Assert.Equal(("1234b", "123"), composing);
        Assert.Equal(["12", "123", "1234", "9876", "1234"], values);
    }

    /// <summary>
    /// A field that drops what goes over its MaxLength has the screen reader read it, however the text comes; an edit that fits, and a
    /// character a formatter of the app's drops, are not announced (design §4.4.1, "命令で読ませる口", the table of the parts' scenes).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line with DigitsOnly and a MaxLength of 3, empty, with the focus.
    ///
    /// Steps:
    /// - Type "1a23" and settle; type "4", "5", and "6" with no time between and settle; press Backspace, paste "78", and settle;
    ///   commit "9" from the input method and settle.
    ///
    /// Expected:
    /// - No announcement for "1a23"; then one for the three characters, one for the paste, and one for the commit, each "not added
    ///   because the maximum character count was reached.", of normal priority; the text is "127".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextOverTheMaxLength_IsAnnounced_OnEachWayIn()
    {
        var text = Signal.Create(string.Empty);
        await using Field field = await Field.StartAsync(text, new TextFieldOptions { Formatters = [TextFormatters.DigitsOnly], MaxLength = 3 });
        var counts = new List<int>();
        void Settle()
        {
            _ = field.App.PumpAndSettle();
            field.App.Pump(TimeSpan.FromSeconds(1));
            counts.Add(field.App.Announcements.Count);
        }

        field.App.Keyboard.Type("1a23");
        Settle();
        field.App.Keyboard.Type("456");
        Settle();
        _ = field.App.Keyboard.Press(Key.Back);
        field.App.Clipboard.Text = "78";
        _ = field.App.Keyboard.Press(Key.V, KeyModifiers.Control);
        Settle();
        _ = field.App.Ime.Commit("9");
        Settle();

        Assert.Equal("127", text.Get());
        Assert.Equal([0, 1, 2, 3], counts);
        Assert.All(field.App.Announcements, static said =>
            Assert.Equal(new HeadlessAnnouncement("not added because the maximum character count was reached.", AnnouncePriority.Normal), said)
        );
    }

    /// <summary>
    /// A commit the formatters refuse is told back to the input method, whose copy holds what it committed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line with DigitsOnly holding "1", the caret at its end, with the focus.
    ///
    /// Steps:
    /// - Clear the input method's record; commit "a" with no composition.
    ///
    /// Expected:
    /// - The text stays "1"; the input method is told the change of 1 to 2 back to 1 to 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RefusedCommit_IsToldBackToTheInputMethod()
    {
        var text = Signal.Create("1");
        await using Field field = await Field.StartAsync(text, new TextFieldOptions { Formatters = [TextFormatters.DigitsOnly] });
        field.Client.Select(TextSelection.Collapsed(1));
        field.App.Ime.ClearChanges();

        _ = field.App.Ime.Commit("a");

        Assert.Equal("1", text.Get());
        Assert.Equal([(1, 2, 1)], field.App.Ime.TextChanges);
    }

    /// <summary>
    /// The app inserts an atomic range through TextEditing; the signal of the ranges follows each edit; Backspace after it takes all
    /// of it, undo brings it back with its tag, the arrows leave it on their side, a press inside goes to the nearer end, and the
    /// app's write takes all ranges away (design §13.1, "不可分の範囲の API").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line with a TextEditing, holding "nnnnnn", with the focus and the caret at the end.
    ///
    /// Steps:
    /// - InsertAtomic over 3 to 6 the text "nnnnn" tagged 7; type "x"; Backspace twice; Control+Z; put the caret at 3 and press
    ///   Right; press Left; press at 4.4 n (inside, nearer its start) and at 6.6 n (nearer its end); write "nnnnnnnnn" from the app.
    ///
    /// Expected:
    /// - "nnnnnnnn" with the range (3, 5, 7) and the caret at 8; after "x" the same range; the first Backspace takes the "x", the
    ///   second the range's text and the range; the undo gives "nnnnnnnn" and the range with its tag back; Right goes to 8, Left
    ///   back to 3; the presses put the caret at 3 and 8; the app's write leaves no range.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AtomicRange_MovesWithEdits_AndCaretsLeaveIt()
    {
        var text = Signal.Create("nnnnnn");
        var editing = new TextEditing();
        await using Field field = await Field.StartAsync(text, new TextFieldOptions { Editing = editing });
        field.Client.Select(TextSelection.Collapsed(6));

        editing.InsertAtomic(new TextSelection(3, 6), "nnnnn", 7);
        (string, AtomicRange, TextSelection) inserted = (text.Get(), Assert.Single(editing.AtomicRanges.Get()), field.Client.Selection);
        field.App.Keyboard.Type("x");
        AtomicRange afterTyping = Assert.Single(editing.AtomicRanges.Get());
        _ = field.App.Keyboard.Press(Key.Back);
        _ = field.App.Keyboard.Press(Key.Back);
        (string, int) deleted = (text.Get(), editing.AtomicRanges.Get().Count);
        _ = field.App.Keyboard.Press(Key.Z, KeyModifiers.Control);
        (string, AtomicRange) undone = (text.Get(), Assert.Single(editing.AtomicRanges.Get()));
        var carets = new List<int>();
        field.Client.Select(TextSelection.Collapsed(3));
        _ = field.App.Keyboard.Press(Key.Right);
        carets.Add(field.Client.Selection.Caret);
        _ = field.App.Keyboard.Press(Key.Left);
        carets.Add(field.Client.Selection.Caret);
        field.Click(4.4f * N, 10);
        carets.Add(field.Client.Selection.Caret);
        field.Click(6.6f * N, 10);
        carets.Add(field.Client.Selection.Caret);
        text.Set("nnnnnnnnn");
        _ = field.App.PumpAndSettle();

        Assert.Equal(("nnnnnnnn", new AtomicRange(3, 5, 7), TextSelection.Collapsed(8)), inserted);
        Assert.Equal(new AtomicRange(3, 5, 7), afterTyping);
        Assert.Equal(("nnn", 0), deleted);
        Assert.Equal(("nnnnnnnn", new AtomicRange(3, 5, 7)), undone);
        Assert.Equal([8, 3, 3, 8], carets);
        Assert.Empty(editing.AtomicRanges.Get());
    }

    /// <summary>
    /// A drag that ends inside an atomic range puts its moving end at the range's nearer end, whichever way the drag goes (design
    /// §13.1, "キャレットと選択の端"; PR #1272's question B-1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line with a TextEditing, holding "nnnnnnnn" with a range over 2 to 6, with the focus.
    ///
    /// Steps:
    /// - Press at 0.4 n and drag forward to 3.4 n (offset 3, nearer the range's start); release. Press at 7.6 n and drag back to
    ///   4.6 n (offset 5, nearer its end); release.
    ///
    /// Expected:
    /// - The forward drag selects 0 to 2, not 0 to 6; the drag back selects 8 to 6, not 8 to 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_IntoARange_EndsAtTheNearerEnd()
    {
        var text = Signal.Create("nnnnnnnn");
        var editing = new TextEditing();
        await using Field field = await Field.StartAsync(text, new TextFieldOptions { Editing = editing });
        editing.InsertAtomic(new TextSelection(2, 6), "nnnn", null);
        _ = field.App.PumpAndSettle();

        TextSelection forward = Drag(field, 0.4f * N, 3.4f * N);
        TextSelection back = Drag(field, 7.6f * N, 4.6f * N);

        Assert.Equal(new TextSelection(0, 2), forward);
        Assert.Equal(new TextSelection(8, 6), back);

        static TextSelection Drag(Field field, float from, float to)
        {
            field.App.Pointer.Move((int)MathF.Round(from), 10);
            field.App.Pointer.Down();
            field.App.Pointer.Move((int)MathF.Round(to), 10);
            field.App.Pointer.Up();
            _ = field.App.PumpAndSettle();
            return field.Client.Selection;
        }
    }

    /// <summary>
    /// A move up or down a line that lands inside an atomic range goes to the range's nearer end, not to the end the move points
    /// to (design §13.1, "キャレットと選択の端"; PR #1272's question B-1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of many lines holding "nnnnnnnn", a line break, and "nnnnnnnn", with a range over 1 to 6 on the first line and
    ///   one over 14 to 17 on the second, with the focus.
    ///
    /// Steps:
    /// - Put the caret at 6 and press Down (it lands at 15, nearer the second range's start); put the caret at 13 (x 4 n on the
    ///   second line, before its range) and press Up (it lands at 4, nearer the first range's end).
    ///
    /// Expected:
    /// - Down puts the caret at 14, not 17; Up puts it at 6, not 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task UpAndDown_IntoARange_GoToTheNearerEnd()
    {
        var text = Signal.Create("nnnnnnnn\nnnnnnnnn");
        var editing = new TextEditing();
        await using Field field = await Field.StartAsync(text, new TextFieldOptions { Editing = editing, Multiline = true });
        editing.InsertAtomic(new TextSelection(1, 6), "nnnnn", null);
        editing.InsertAtomic(new TextSelection(14, 17), "nnn", null);
        _ = field.App.PumpAndSettle();

        field.Client.Select(TextSelection.Collapsed(6));
        _ = field.App.Keyboard.Press(Key.Down);
        int down = field.Client.Selection.Caret;
        field.Client.Select(TextSelection.Collapsed(13));
        _ = field.App.Keyboard.Press(Key.Up);

        Assert.Equal(14, down);
        Assert.Equal(6, field.Client.Selection.Caret);
    }

    /// <summary>
    /// The app's selection that holds text widens over the atomic ranges it cuts, either way round; a caret the app puts inside a
    /// range goes to its nearer end (design §13.1, "キャレットと選択の端"; PR #1272's question B-2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line with a TextEditing and a selection signal, holding "nnnnnnnn" with a range over 2 to 6, with the focus.
    ///
    /// Steps:
    /// - Write to the selection signal, settling after each: 3 to 5; 5 to 3; 0 to 3; 4 to 8; the caret at 3; the caret at 5.
    ///
    /// Expected:
    /// - The field's selection: 2 to 6; 6 to 2; 0 to 6; 2 to 8; the caret at 2; the caret at 6.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppSelection_WidensOverRanges_AndACaretGoesToTheNearerEnd()
    {
        var text = Signal.Create("nnnnnnnn");
        var selection = Signal.Create(TextSelection.Collapsed(8));
        var editing = new TextEditing();
        await using Field field = await Field.StartAsync(text, new TextFieldOptions { Editing = editing, Selection = selection });
        editing.InsertAtomic(new TextSelection(2, 6), "nnnn", null);
        var seen = new List<TextSelection>();

        foreach (
            TextSelection value in new[]
            {
                new TextSelection(3, 5),
                new TextSelection(5, 3),
                new TextSelection(0, 3),
                new TextSelection(4, 8),
                TextSelection.Collapsed(3),
                TextSelection.Collapsed(5),
            }
        )
        {
            selection.Set(value);
            _ = field.App.PumpAndSettle();
            seen.Add(field.Client.Selection);
        }

        Assert.Equal(
            [
                new TextSelection(2, 6),
                new TextSelection(6, 2),
                new TextSelection(0, 6),
                new TextSelection(2, 8),
                TextSelection.Collapsed(2),
                TextSelection.Collapsed(6),
            ],
            seen
        );
    }

    /// <summary>
    /// A copy carries the ranges inside it to a paste of the same text in a field with ranges; a text that differs pastes plain
    /// (design §13.1, "コピーと貼り付け").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line with a TextEditing, holding "@nn" as a range tagged "t", with the focus.
    ///
    /// Steps:
    /// - Control+A, Control+C; press End and Control+V; then put "@nn" with another text "@nnn" on the clipboard and paste it.
    ///
    /// Expected:
    /// - After the first paste "@nn@nn" with the ranges (0, 3) and (3, 3), both tagged "t"; after the second, no new range.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CopyAndPaste_CarryTheRanges_OfTheSameText()
    {
        var text = Signal.Create(string.Empty);
        var editing = new TextEditing();
        await using Field field = await Field.StartAsync(text, new TextFieldOptions { Editing = editing });
        editing.InsertAtomic(new TextSelection(0, 0), "@nn", "t");

        _ = field.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = field.App.Keyboard.Press(Key.C, KeyModifiers.Control);
        _ = field.App.Keyboard.Press(Key.End);
        _ = field.App.Keyboard.Press(Key.V, KeyModifiers.Control);
        string carried = text.Get();
        AtomicRange[] carriedRanges = [.. editing.AtomicRanges.Get()];
        field.App.Clipboard.Text = "@nnn";
        _ = field.App.Keyboard.Press(Key.V, KeyModifiers.Control);

        Assert.Equal("@nn@nn", carried);
        Assert.Equal([new AtomicRange(0, 3, "t"), new AtomicRange(3, 3, "t")], carriedRanges);
        Assert.Equal(2, editing.AtomicRanges.Get().Count);
    }

    /// <summary>
    /// InsertAtomic checks its arguments and that a field took the TextEditing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A TextEditing no field took; a field of one line holding "ab" with another TextEditing.
    ///
    /// Steps:
    /// - InsertAtomic into the first; into the second with an empty text, with a null text, and over 1 to 3.
    ///
    /// Expected:
    /// - InvalidOperationException; ArgumentException; ArgumentNullException; ArgumentOutOfRangeException that names the range, thrown
    ///   before the edit; the text stays "ab".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InsertAtomic_ChecksItsArguments()
    {
        var text = Signal.Create("ab");
        var editing = new TextEditing();
        await using Field field = await Field.StartAsync(text, new TextFieldOptions { Editing = editing });

        _ = Assert.Throws<InvalidOperationException>(() => new TextEditing().InsertAtomic(default, "x", null));
        _ = Assert.Throws<ArgumentException>(() => editing.InsertAtomic(default, string.Empty, null));
        _ = Assert.Throws<ArgumentNullException>(() => editing.InsertAtomic(default, null!, null));
        var outside = Assert.Throws<ArgumentOutOfRangeException>(() => editing.InsertAtomic(new TextSelection(1, 3), "x", null));
        Assert.Equal("range", outside.ParamName);
        Assert.Equal("ab", text.Get());
    }

    /// <summary>
    /// The decorator's looks go on the text's ranges and its ghost texts into the leaf's text, out of the value, the caret, and the
    /// copy; a selection draws over the ghosts at its start and not the ones at its end; a press on a ghost text goes to its position
    /// (design §13.1, "飾りの口", "Ghost の描き方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line holding "nn", with the focus, whose decorator colors the first character red and puts a ghost "n" in
    ///   gray at 1 (for a text of two characters or more) and a ghost "__" at the end.
    ///
    /// Steps:
    /// - Read the leaf's text and paint runs; press End; Control+A and read the leaf's selection; Control+C; select 1 to 2 and
    ///   read it; select 0 to 1 and read it; press at 1.6 n (on the ghost at 1) and at 2.6 n (past it).
    ///
    /// Expected:
    /// - The leaf "nnn__" with the runs red (0, 1), gray (1, 1), gray (3, 2); the signal "nn"; End puts the caret at 2; the leaf's
    ///   selection is 0 to 3 (the ghost inside, the ones at the end out), 1 to 3 for 1 to 2 (the ghost at its start in), and 0 to 1
    ///   for 0 to 1 (the ghost at its end out); the clipboard "nn"; the presses put the caret at 1 and 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Decorate_LooksAndGhosts_StayOutOfTheValueAndTheCaret()
    {
        Color red = Color.FromRgb(0xFF0000);
        Color gray = Color.FromRgb(0x808080);
        var text = Signal.Create("nn");
        await using Field field = await Field.StartAsync(
            text,
            new TextFieldOptions
            {
                Decorate = (string value, IReadOnlyList<AtomicRange> _, ref TextDecorationWriter writer) =>
                {
                    if (value.Length >= 2)
                    {
                        writer.Style(0, 1, new SpanStyle(Color: red));
                        writer.Ghost(1, "n", new SpanStyle(Color: gray));
                    }

                    writer.Ghost(value.Length, "__", new SpanStyle(Color: gray));
                },
            }
        );

        TextLeaf leaf = field.App.Tree.Nodes.GetRef(field.Leaf).Text!;
        string shown = leaf.Text.ToString();
        (int, int, Color?)[] runs =
        [
            .. leaf.Ranges!.Paint.ToArray().Where(run => run.Color is not null).Select(run => (run.Start, run.Length, run.Color)),
        ];
        _ = field.App.Keyboard.Press(Key.End);
        int end = field.Client.Selection.Caret;
        _ = field.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = field.App.PumpAndSettle();
        (int, int) selected = (leaf.Selection!.Start, leaf.Selection.End);
        _ = field.App.Keyboard.Press(Key.C, KeyModifiers.Control);
        field.Client.Select(new TextSelection(1, 2));
        _ = field.App.PumpAndSettle();
        (int, int) fromGhost = (leaf.Selection!.Start, leaf.Selection.End);
        field.Client.Select(new TextSelection(0, 1));
        _ = field.App.PumpAndSettle();
        (int, int) toGhost = (leaf.Selection!.Start, leaf.Selection.End);
        field.Click(1.6f * N, 10);
        int onGhost = field.Client.Selection.Caret;
        field.Click(2.6f * N, 10);

        Assert.Equal("nnn__", shown);
        Assert.Equal([(0, 1, red), (1, 1, gray), (3, 2, gray)], runs);
        Assert.Equal("nn", text.Get());
        Assert.Equal(2, end);
        Assert.Equal((0, 3), selected);
        Assert.Equal((1, 3), fromGhost);
        Assert.Equal((0, 1), toGhost);
        Assert.Equal("nn", field.App.Clipboard.Text);
        Assert.Equal((1, 2), (onGhost, field.Client.Selection.Caret));
    }

    /// <summary>
    /// A range the input method gives that cuts a character's two units in half is grown to all of it, committed and composed, and the
    /// input method, whose copy holds the other half, is told the text the field has.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line holding U+1F600 and "n", with the focus.
    ///
    /// Steps:
    /// - Replace the range 0 to 1, the character's first unit, with "x", or compose "x" there; end the composition.
    ///
    /// Expected:
    /// - The field holds "xn", the composition is 0 to 1 while it composes, the input method was told one change,
    ///   the half in its copy taken out (1 to 2), and the text is
    ///   "xn" after the composition.
    /// </remarks>
    /// <param name="compose">Whether the text is composed; otherwise it is committed.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InputMethodRange_InHalfOfACharacter_TakesAllOfItAndTellsBack(bool compose)
    {
        Signal<string> text = Signal.Create("\U0001F600n");
        await using Field field = await Field.StartAsync(text, new TextFieldOptions());
        int told = field.App.Ime.TextChanges.Count;

        if (compose)
        {
            field.Client.Compose(0, 1, "x", 1, []);
        }
        else
        {
            field.Client.Replace(0, 1, "x");
        }

        char[] shown = new char[field.Client.Length];
        field.Client.CopyText(0, shown);
        Assert.Equal("xn", new string(shown));
        Assert.Equal([(1, 2, 1)], field.App.Ime.TextChanges.Skip(told));
        Assert.Equal(compose ? (0, 1) : null, field.Client.Composition);
        field.Client.EndComposition();
        _ = field.App.PumpAndSettle();
        Assert.Equal("xn", text.Get());
    }

    /// <summary>
    /// While the input method composes, the decorator gets the committed text and its looks move past the composition.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line holding "nn", the caret at 1, with the focus, whose decorator records the text it gets and colors
    ///   the last character red.
    ///
    /// Steps:
    /// - Compose "xx" at the caret.
    ///
    /// Expected:
    /// - The decorator got "nn"; the leaf "nxxn" with red at (3, 1).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Decorate_WhileComposing_TakesTheCommittedText()
    {
        Color red = Color.FromRgb(0xFF0000);
        string? got = null;
        await using Field field = await Field.StartAsync(
            Signal.Create("nn"),
            new TextFieldOptions
            {
                Decorate = (string value, IReadOnlyList<AtomicRange> _, ref TextDecorationWriter writer) =>
                {
                    got = value;
                    if (value.Length > 0)
                    {
                        writer.Style(value.Length - 1, 1, new SpanStyle(Color: red));
                    }
                },
            }
        );
        field.Client.Select(TextSelection.Collapsed(1));

        _ = field.App.Ime.Compose("xx", cursor: 2);
        _ = field.App.PumpAndSettle();

        TextLeaf leaf = field.App.Tree.Nodes.GetRef(field.Leaf).Text!;
        Assert.Equal("nn", got);
        Assert.Equal("nxxn", leaf.Text.ToString());
        Assert.Contains(leaf.Ranges!.Paint.ToArray(), run => run is { Start: 3, Length: 1 } && run.Color == red);
    }

    /// <summary>
    /// A field of many lines is as high as its lines between MinLines and MaxLines, and scrolls past MaxLines; a field of one line
    /// reads neither, and one of many with the defaults gives its leaf no limit (design §13.1, "内容で伸びる複数行の欄"; PR #1272's
    /// question 9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of many lines with MinLines 2 and MaxLines 3, empty, with the focus; a field of one line with MinLines 3; a field of
    ///   many lines with the defaults (MinLines 1, no MaxLines).
    ///
    /// Steps:
    /// - Read the height; type "n", Enter, "n" (two lines), and read it; type Enter, "n", Enter, "n" (four lines), pump, and read
    ///   the height and the scroll offset. Read the height of the field of one line, and the line limits of the third field's leaf.
    ///
    /// Expected:
    /// - 2 lines high empty and with two lines; 3 lines high with four, scrolled down one line to show the caret; the field of one
    ///   line is one line high; the third leaf's limits are 0 and 0 (none).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Lines_HoldTheHeight_AndScrollPastTheMost()
    {
        await using Field field = await Field.StartAsync(
            Signal.Create(string.Empty),
            new TextFieldOptions
            {
                Multiline = true,
                MinLines = 2,
                MaxLines = 3,
            }
        );
        var heights = new List<float>();

        heights.Add(field.Height);
        field.App.Keyboard.Type("n");
        _ = field.App.Keyboard.Press(Key.Enter);
        field.App.Keyboard.Type("n");
        _ = field.App.PumpAndSettle();
        heights.Add(field.Height);
        for (int i = 0; i < 2; i++)
        {
            _ = field.App.Keyboard.Press(Key.Enter);
            field.App.Keyboard.Type("n");
        }

        _ = field.App.PumpAndSettle();
        heights.Add(field.Height);
        float offset = field.App.Tree.ScrollOffsetOf(field.Edit).Y;

        await using Field single = await Field.StartAsync(Signal.Create("n"), new TextFieldOptions { MinLines = 3 });
        await using Field plain = await Field.StartAsync(Signal.Create("n"), new TextFieldOptions { Multiline = true });
        TextLeaf leaf = plain.App.Tree.Nodes.GetRef(plain.Leaf).Text!;

        Assert.Equal([2 * Line, 2 * Line, 3 * Line], heights, new FloatComparer(0.01f));
        Assert.Equal(Line, offset, 0.01f);
        Assert.Equal(Line, single.Height, 0.01f);
        Assert.Equal((0, 0), (leaf.MinLines, leaf.MaxLines));
    }

    /// <summary>
    /// A field of many lines puts a vertical scroll bar over its text, as its options say, and the wheel scrolls it; a field of one
    /// line has no bar, and the wheel does not scroll it (design §13.1, "The parts that take scroll bars", question 3 of the fifth PR
    /// of row B10). The bar is no node of the accessibility tree: an edit holds no children there (design §4.4.1), as WinUI's
    /// TextBox keeps its scroll viewer out of UI Automation.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of many lines with MaxLines 3 holding six lines of "n" (largest position 3 lines): with no bar options, and with a
    ///   bar that never shows. A field of one line holding 60 "n" (wider than its 300 px).
    ///
    /// Steps:
    /// - Read the edit's pinned children (the bars) of each field, and the scroll bars in each accessibility tree. Put the caret at the
    ///   start of each field of many lines and scroll it to the top. Send a wheel of 20 down at (100, 20) over each field, pump, and read its position.
    ///
    /// Expected:
    /// - Many lines: one pinned child, the bar, in the accessibility tree of the role ScrollBar nowhere, and the position 20 after
    ///   the wheel; with the bar that never shows, the same (the bar is there, not shown), and the position 20 all the same. One
    ///   line: no pinned child, and the position the same before and after the wheel.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ManyLines_HaveABar_AndScrollWithTheWheel()
    {
        const string Six = "n\nn\nn\nn\nn\nn";
        await using Field many = await Field.StartAsync(Signal.Create(Six), new TextFieldOptions { Multiline = true, MaxLines = 3 });
        await using Field never = await Field.StartAsync(
            Signal.Create(Six),
            new TextFieldOptions
            {
                Multiline = true,
                MaxLines = 3,
                ScrollBars = new ScrollBarOptions { Visibility = ScrollBarVisibility.Never },
            }
        );
        await using Field single = await Field.StartAsync(Signal.Create(new string('n', 60)));
        (int Pinned, int Accessible) manyBars = Bars(many);
        (int Pinned, int Accessible) neverBars = Bars(never);
        (int Pinned, int Accessible) singleBars = Bars(single);

        Vector2 singleBefore = single.App.Tree.ScrollOffsetOf(single.Edit);
        float manyAfter = Wheeled(many, top: true);
        float neverAfter = Wheeled(never, top: true);
        _ = Wheeled(single, top: false);

        Assert.Equal((1, 0), manyBars);
        Assert.Equal((1, 0), neverBars);
        Assert.Equal((0, 0), singleBars);
        Assert.Equal(20, manyAfter, 0.01f);
        Assert.Equal(20, neverAfter, 0.01f);
        Assert.Equal(singleBefore, single.App.Tree.ScrollOffsetOf(single.Edit));

        static (int Pinned, int Accessible) Bars(Field field)
        {
            int pinned = 0;
            UiTree tree = field.App.Tree;
            for (NodeHandle child = tree.Nodes.GetRef(field.Edit).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
            {
                pinned += tree.Nodes.GetRef(child).Layout.Style.Pinned ? 1 : 0;
            }

            return (pinned, field.App.FindByRole(SemanticsRole.ScrollBar).Count);
        }

        static float Wheeled(Field field, bool top)
        {
            if (top)
            {
                // The caret at the start, so that keeping it in view holds the text at the top.
                field.Client.Select(TextSelection.Collapsed(0));
                field.App.Tree.ScrollStateOf(field.Edit)!.ScrollTo(Vector2.Zero);
                _ = field.App.PumpAndSettle();
            }

            field.App.Input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    100,
                    20,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    field.App.Time.Elapsed,
                    PointerType.Mouse,
                    Delta: new Vector2(0, 20)
                )
            );
            _ = field.App.PumpAndSettle();
            return field.App.Tree.ScrollOffsetOf(field.Edit).Y;
        }
    }

    /// <summary>
    /// A key that moves the caret brings the text a wheel moved away back to the caret, even where the caret stays; the wheel alone
    /// leaves the text where it moved it (design §4.9, "Scroll"; Flutter's _updateSelection brings the caret into view on each such
    /// key).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused field of many lines with MaxLines 3 holding six lines of "n" (largest position 3 lines), its caret at the start
    ///   and its text at the top.
    ///
    /// Steps:
    /// - Send a wheel of 20 down over it; pump; read the position. Press Left (the caret stays at the start); pump; read the
    ///   position and the caret.
    ///
    /// Expected:
    /// - After the wheel: 20. After Left: 0, and the caret still at 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ManyLines_ACaretKey_BringsTheTextBackToTheCaret()
    {
        await using Field field = await Field.StartAsync(Signal.Create("n\nn\nn\nn\nn\nn"), new TextFieldOptions { Multiline = true, MaxLines = 3 });
        field.Client.Select(TextSelection.Collapsed(0));
        field.App.Tree.ScrollStateOf(field.Edit)!.ScrollTo(Vector2.Zero);
        _ = field.App.PumpAndSettle();

        field.App.Input.Handle(
            new PointerInput(
                PointerInputKind.Wheel,
                100,
                20,
                PointerButton.None,
                PointerButtons.None,
                KeyModifiers.None,
                0,
                field.App.Time.Elapsed,
                PointerType.Mouse,
                Delta: new Vector2(0, 20)
            )
        );
        _ = field.App.PumpAndSettle();
        float wheeled = field.App.Tree.ScrollOffsetOf(field.Edit).Y;
        _ = field.App.Keyboard.Press(Key.Left);
        _ = field.App.PumpAndSettle();

        Assert.Equal(20, wheeled, 0.01f);
        Assert.Equal(0, field.App.Tree.ScrollOffsetOf(field.Edit).Y, 0.01f);
        Assert.Equal(0, field.Client.Selection.Caret);
    }

    /// <summary>
    /// The frames before and after the text sit beside the edit in a row with no role; a press on a frame gives the edit the focus,
    /// and one on a focusable node in a frame focuses that node; a field around it relates to the edit (design §13.1, "欄の前後の
    /// 付属物").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In a field labelled "Name", a text field 300 px wide with a 10 px box before and a focusable 10 px box after; a focusable box
    ///   beside it has the focus.
    ///
    /// Steps:
    /// - Read the row's children; press the box before; focus the other box; press the box after.
    ///
    /// Expected:
    /// - The children are the box before, the edit (280 px wide), and the box after; the edit has one labelled-by and the row none;
    ///   the first press focuses the edit, the second the box after.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frames_SitBesideTheEdit_AndAPressFocusesIt()
    {
        Element row = default;
        Element before = default;
        Element after = default;
        Element other = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    Field(Elements.Text("Name"), () =>
                        row = TextField(
                                Signal.Create(string.Empty),
                                new TextFieldOptions
                                {
                                    Leading = () => before = Box().Width(10).Height(10),
                                    Trailing = () => after = Box().Width(10).Height(10).Focusable(),
                                }
                            )
                            .Width(300)
                    ),
                    other = Box().Width(20).Height(20).Focusable()
                ),
            new HeadlessOptions { Width = 400, Height = 200 }
        );
        _ = app.PumpAndSettle();
        UiTree tree = app.Tree;
        NodeHandle edit = tree.Nodes.GetRef(before.Node).NextSibling;
        Assert.True(app.Focus(other));

        NodeHandle[] children = [tree.Nodes.GetRef(row.Node).FirstChild, edit, tree.Nodes.GetRef(edit).NextSibling];
        Click(app, before.Node);
        NodeHandle pressedBefore = tree.MainWindow.Focus.Focused;
        Assert.True(app.Focus(other));
        Click(app, after.Node);
        _ = app.PumpAndSettle();

        Assert.Equal([before.Node, edit, after.Node], children);
        Assert.Equal(280, tree.Nodes.GetRef(edit).Layout.Rect.Width, 0.01f);
        Assert.Single(app.AccessibilityOf(new Element(tree, edit)).LabelledBy);
        Assert.Null(tree.AccessibilityRelationsOf(row.Node));
        Assert.Equal(edit, pressedBefore);
        Assert.Equal(after.Node, tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A frame on one side alone sits on that side of the edit, which takes the rest of the width (design §13.1, "欄の前後の付属物").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two text fields 300 px wide: one with a 10 px box before the text alone, one with a 10 px box after it alone.
    ///
    /// Steps:
    /// - Read each row's children and the edit's width.
    ///
    /// Expected:
    /// - The first row holds the box, then the edit; the second the edit, then the box; each edit is 290 px wide.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frames_OnOneSide_SitOnThatSide()
    {
        Element leadingRow = default;
        Element trailingRow = default;
        Element before = default;
        Element after = default;
        var leading = new TextFieldOptions { Leading = () => before = Box().Width(10).Height(10) };
        var trailing = new TextFieldOptions { Trailing = () => after = Box().Width(10).Height(10) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    leadingRow = TextField(Signal.Create(string.Empty), leading).Width(300),
                    trailingRow = TextField(Signal.Create(string.Empty), trailing).Width(300)
                ),
            new HeadlessOptions { Width = 400, Height = 200 }
        );
        _ = app.PumpAndSettle();
        UiTree tree = app.Tree;
        NodeHandle first = tree.Nodes.GetRef(leadingRow.Node).FirstChild;
        NodeHandle second = tree.Nodes.GetRef(trailingRow.Node).FirstChild;

        Assert.Equal(before.Node, first);
        Assert.Equal(after.Node, tree.Nodes.GetRef(second).NextSibling);
        Assert.True(tree.Nodes.GetRef(tree.Nodes.GetRef(first).NextSibling).NextSibling.IsNone);
        Assert.Equal(290, tree.Nodes.GetRef(tree.Nodes.GetRef(first).NextSibling).Layout.Rect.Width, 0.01f);
        Assert.Equal(290, tree.Nodes.GetRef(second).Layout.Rect.Width, 0.01f);
    }

    // Presses and releases the left button at the middle of a node, which no scroll moves.
    private static void Click(HeadlessApp app, NodeHandle node)
    {
        Rect rect = app.Tree.Nodes.GetRef(node).Layout.Rect;
        Vector2 at = new(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2));
        for (NodeHandle parent = app.Tree.Nodes.GetRef(node).Parent; !parent.IsNone; parent = app.Tree.Nodes.GetRef(parent).Parent)
        {
            at += new Vector2(app.Tree.Nodes.GetRef(parent).Layout.Rect.X, app.Tree.Nodes.GetRef(parent).Layout.Rect.Y);
        }

        app.Pointer.Move((int)MathF.Round(at.X), (int)MathF.Round(at.Y));
        app.Pointer.Down();
        app.Pointer.Up();
    }

    private sealed class FloatComparer(float tolerance) : IEqualityComparer<float>
    {
        public bool Equals(float x, float y) => MathF.Abs(x - y) <= tolerance;

        public int GetHashCode(float obj) => 0;
    }

    // A headless app of one text field at the top left, with the focus.
    /// <summary>
    /// A field with a TextEditing that a Show hides and shows again takes it again: the text, the atomic ranges, and InsertAtomic work in
    /// the second field; while no field has it, it keeps the text and the ranges and refuses InsertAtomic (Issue #1903).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Show of a field with a TextEditing, holding "nn", with the focus; InsertAtomic put "nnn" tagged 7 at 2.
    ///
    /// Steps:
    /// - Hide the field; read the value and the ranges, and call InsertAtomic. Show it; read them; insert "n" tagged 8 at 0; focus the
    ///   field and press Backspace with the caret at 6. Hide it; write "n" to the text signal; read the value; show it; read the value
    ///   and the ranges. Hide it; write the empty text; show it; read the value.
    ///
    /// Expected:
    /// - Hidden: "nnnnn" with the range (2, 3, 7), and InvalidOperationException. Shown: the same; after the insert, the ranges
    ///   (0, 1, 8) and (3, 3, 7); Backspace takes the second range and its text, which leaves "nnn". Hidden again: still "nnn" after the
    ///   write; shown: "n" and no range; at the last, the empty text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Editing_OfAFieldHiddenAndShownAgain_GoesOnInTheNewField()
    {
        var text = Signal.Create("nn");
        var editing = new TextEditing();
        Signal<bool> shown = Signal.Create(true);
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(Show(shown, () => field = TextField(text, new TextFieldOptions { Editing = editing }).Width(300)))
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(field);
        editing.InsertAtomic(TextSelection.Collapsed(2), "nnn", 7);

        Set(false);
        (TextEditingValue, AtomicRange) hidden = (editing.Value.Get(), Assert.Single(editing.AtomicRanges.Get()));
        Exception? refused = Record.Exception(() => editing.InsertAtomic(TextSelection.Collapsed(0), "n", 8));
        Set(true);
        (TextEditingValue, AtomicRange) back = (editing.Value.Get(), Assert.Single(editing.AtomicRanges.Get()));
        editing.InsertAtomic(TextSelection.Collapsed(0), "n", 8);
        AtomicRange[] inserted = [.. editing.AtomicRanges.Get()];
        _ = app.Focus(field);
        app.Tree.TextInputClientOf(field.Node)!.Select(TextSelection.Collapsed(6));
        _ = app.Keyboard.Press(Key.Back);
        string deleted = editing.Value.Get().Text;
        Set(false);
        text.Set("n");
        string stale = editing.Value.Get().Text;
        Set(true);
        (string, int) changed = (editing.Value.Get().Text, editing.AtomicRanges.Get().Count);
        Set(false);
        text.Set(string.Empty);
        Set(true);

        Assert.Equal((new TextEditingValue("nnnnn", null), new AtomicRange(2, 3, 7)), hidden);
        _ = Assert.IsType<InvalidOperationException>(refused);
        Assert.Equal(hidden, back);
        Assert.Equal([new AtomicRange(0, 1, 8), new AtomicRange(3, 3, 7)], inserted);
        Assert.Equal(("nnn", "nnn"), (deleted, stale));
        Assert.Equal(("n", 0), changed);
        Assert.Equal(new TextEditingValue(string.Empty, null), editing.Value.Get());

        void Set(bool value)
        {
            shown.Set(value);
            _ = app.PumpAndSettle();
        }
    }

    /// <summary>
    /// A field hidden while the input method composes leaves its TextEditing with the text of the field's signal and no composition.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Show of a field with a TextEditing, holding "n", with the focus and the caret at the end.
    ///
    /// Steps:
    /// - Compose "にほ"; read the value; hide the field; read the value and the text; show it; type "x" and read the value.
    ///
    /// Expected:
    /// - "nにほ" composing 1 to 3; then "nにほ" with no composition, in the value and the text; then "nにほx".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Editing_OfAFieldHiddenWhileComposing_HoldsNoComposition()
    {
        var text = Signal.Create("n");
        var editing = new TextEditing();
        Signal<bool> shown = Signal.Create(true);
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(Show(shown, () => field = TextField(text, new TextFieldOptions { Editing = editing }).Width(300)))
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(field);
        _ = app.Keyboard.Press(Key.End);
        _ = app.Ime.Compose("にほ", cursor: 2);
        TextEditingValue composing = editing.Value.Get();

        shown.Set(false);
        _ = app.PumpAndSettle();
        (TextEditingValue, string) hidden = (editing.Value.Get(), text.Get());
        shown.Set(true);
        _ = app.PumpAndSettle();
        _ = app.Focus(field);
        _ = app.Keyboard.Press(Key.End);
        app.Keyboard.Type("x");

        Assert.Equal(new TextEditingValue("nにほ", new TextSelection(1, 3)), composing);
        Assert.Equal((new TextEditingValue("nにほ", null), "nにほ"), hidden);
        Assert.Equal(new TextEditingValue("nにほx", null), editing.Value.Get());
        app.Tree.MainWindow.Focus.Lose(field.Node);
        _ = app.PumpAndSettle();
    }

    private sealed class Field : IAsyncDisposable
    {
        private Field(HeadlessApp app, Element field)
        {
            App = app;
            Element = field;
        }

        public HeadlessApp App { get; }

        public Element Element { get; }

        // The node that takes the focus and the text.
        public NodeHandle Edit => Element.Node;

        public ITextInputClient Client => App.Tree.TextInputClientOf(Edit)!;

        // The field's text, the text being composed included.
        public string Text
        {
            get
            {
                var chars = new char[Client.Length];
                Client.CopyText(0, chars);
                return new string(chars);
            }
        }

        public float Height => App.Tree.Nodes.GetRef(Edit).Layout.Rect.Height;

        // The field's text leaf, the first child of the box it shares with the placeholder.
        public NodeHandle Leaf => App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(Edit).FirstChild).FirstChild;

        public static async Task<Field> StartAsync(Signal<string> text, TextFieldOptions? options = null)
        {
            Element field = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () => Row(field = TextField(text, options).Width(300).TestId("field")),
                new HeadlessOptions
                {
                    Width = 400,
                    Height = 200,
                    CaretBlink = false,
                }
            );

            _ = app.PumpAndSettle();
            Assert.True(app.Focus(field));
            _ = app.PumpAndSettle();
            return new Field(app, field);
        }

        // Presses and releases the left button at a point of the field (the window's scale is 1).
        public void Click(float x, float y)
        {
            App.Pointer.Move((int)MathF.Round(x), (int)MathF.Round(y));
            App.Pointer.Down();
            App.Pointer.Up();
        }

        public async ValueTask DisposeAsync()
        {
            App.Tree.MainWindow.Focus.Lose(Edit);
            _ = App.PumpAndSettle();
            await App.DisposeAsync();
        }
    }
}
