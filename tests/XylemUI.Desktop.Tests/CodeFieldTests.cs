using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The code field (row DV3, design §13.1, "文書とコードの表示", "コードの欄") in a headless app: its keys, its size and scrolling, the
// pointer, the bar that goes to a line, an input method, its pixels, and what a frame allocates. Its text is the test font's "n" at
// 14 px, 8.54 px wide, on lines of 20 px. What its editor and its tokens do by themselves is in the tests of XylemUI.Primitives.
public sealed class CodeFieldTests
{
    private const float N = 0.61f * 14;
    private const float LineHeight = 20;

    /// <summary>
    /// Tab indents and Shift+Tab takes the indent back; after Control+M they move the focus, and after another they indent again. In a
    /// read-only field they always move the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field holding "n" with the caret at its start and the focus, and a focusable box after it.
    ///
    /// Steps:
    /// - Tab; Shift+Tab; Control+M; Tab; focus the field; Control+M; Tab. The same field read-only: Tab.
    ///
    /// Expected:
    /// - Four spaces and "n"; "n"; the box has the focus and the text is "n"; four spaces and "n" with the focus in the field. The box
    ///   has the focus and the text is "n".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_Indents_UntilControlMMakesItMoveTheFocus()
    {
        await using (Field field = await Field.StartAsync("n"))
        {
            _ = field.App.Keyboard.Press(Key.Tab);
            string indented = field.Text;
            _ = field.App.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
            string outdented = field.Text;
            _ = field.App.Keyboard.Press(Key.M, KeyModifiers.Control);
            _ = field.App.Keyboard.Press(Key.Tab);
            (string, NodeHandle) moved = (field.Text, field.App.Tree.MainWindow.Focus.Focused);
            Assert.True(field.App.Focus(field.Element));
            _ = field.App.Keyboard.Press(Key.M, KeyModifiers.Control);
            _ = field.App.Keyboard.Press(Key.Tab);

            _ = field.App.PumpAndSettle();
            Assert.Equal("    n", indented);
            Assert.Equal("n", outdented);
            Assert.Equal(("n", field.Other.Node), moved);
            Assert.Equal(("    n", field.Element.Node), (field.Text, field.App.Tree.MainWindow.Focus.Focused));
        }

        await using Field readOnly = await Field.StartAsync("n", new CodeFieldOptions { ReadOnly = true });
        _ = readOnly.App.Keyboard.Press(Key.Tab);
        Assert.Equal(("n", readOnly.Other.Node), (readOnly.Text, readOnly.App.Tree.MainWindow.Focus.Focused));
        _ = readOnly.App.PumpAndSettle();
    }

    /// <summary>
    /// The text field's keys work on the lines: Enter keeps the indent, Up and Down keep the column over a shorter line, Home goes to
    /// the first character and then to the start, Control+End goes to the end, and copy with nothing selected takes the line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field holding "  nnn", "n", "  nnnnn" on lines, with the focus and the caret at the start.
    ///
    /// Steps:
    /// - End, Down, Down, type "1"; Home, type "2"; Control+Home, Home, type "3"; Control+C; Control+End, Enter, type "4".
    ///
    /// Expected:
    /// - "  3nnn", "n", "  2nnn1nn", "  4": Down from the end of the first line goes to the end of the second, and in the third to where
    ///   the first ended; Home from the line's start goes to its first character. The clipboard holds the first line with its line break.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_WorkOnTheLines()
    {
        await using Field field = await Field.StartAsync("  nnn\nn\n  nnnnn");
        HeadlessKeyboard keys = field.App.Keyboard;

        _ = keys.Press(Key.End);
        _ = keys.Press(Key.Down);
        _ = keys.Press(Key.Down);
        _ = keys.Type("1");
        _ = keys.Press(Key.Home);
        _ = keys.Type("2");
        _ = keys.Press(Key.Home, KeyModifiers.Control);
        _ = keys.Press(Key.Home);
        _ = keys.Type("3");
        _ = keys.Press(Key.C, KeyModifiers.Control);
        _ = keys.Press(Key.End, KeyModifiers.Control);
        _ = keys.Press(Key.Enter);
        _ = keys.Type("4");
        _ = field.App.PumpAndSettle();

        Assert.Equal("  3nnn\nn\n  2nnn1nn\n  4", field.Text);
        Assert.Equal("  3nnn\n", field.App.Clipboard.Text);
    }

    /// <summary>
    /// The field scrolls until its last line is at the top, and the caret a key moves is brought into view, down and across.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field 300 wide and 200 high over 100,000 lines of "n", without line numbers.
    ///
    /// Steps:
    /// - Read the range; Control+End; type 60 "n"; settle; Home; settle; Control+Home; settle.
    ///
    /// Expected:
    /// - The range down is 99,999 lines; the last line is the lowest in view, then the caret after 61 "n" is in view across; then the
    ///   text is at its left again; then at the top.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Scrolling_GoesToTheLastLineAtTheTop_AndFollowsTheCaret()
    {
        const int Lines = 100_000;
        await using Field field = await Field.StartAsync(
            string.Join('\n', Enumerable.Repeat("n", Lines)),
            new CodeFieldOptions { LineNumbers = false }
        );
        HeadlessKeyboard keys = field.App.Keyboard;

        Vector2 range = field.App.Tree.ScrollRangeOf(field.Element.Node);
        _ = keys.Press(Key.End, KeyModifiers.Control);
        _ = field.App.PumpAndSettle();
        Vector2 end = field.ScrollOffset;
        _ = keys.Type(new string('n', 60));
        _ = field.App.PumpAndSettle();
        Vector2 typed = field.ScrollOffset;
        _ = keys.Press(Key.Home);
        _ = field.App.PumpAndSettle();
        Vector2 home = field.ScrollOffset;
        _ = keys.Press(Key.Home, KeyModifiers.Control);
        _ = field.App.PumpAndSettle();

        Assert.Equal((Lines - 1) * LineHeight, range.Y);
        Assert.Equal(new Vector2(0, (Lines * LineHeight) - 200), end);
        Assert.InRange(typed.X, (61 * N) - 300, (61 * N) - 300 + 3);
        Assert.Equal(end.Y, typed.Y);
        Assert.Equal(end, home);
        Assert.Equal(Vector2.Zero, field.ScrollOffset);
    }

    /// <summary>
    /// A window that becomes active again leaves the field where it was scrolled and its selection as it was, also when the last input
    /// was a key; entering the field with the keyboard brings the caret into view.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field 200 high over 1,000 lines of "n", its first "n" selected with Shift+Right, then scrolled by 500 lines.
    ///
    /// Steps:
    /// - Make the window not active and active again; settle. Control+M, Tab, Shift+Tab; settle.
    ///
    /// Expected:
    /// - The field is still scrolled by 500 lines, and copying gives "n"; entered with Shift+Tab, it is at the top.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WindowActiveAgain_KeepsTheScrollAndTheSelection()
    {
        await using Field field = await Field.StartAsync(string.Join('\n', Enumerable.Repeat("n", 1_000)));
        HeadlessKeyboard keys = field.App.Keyboard;
        _ = keys.Press(Key.Right, KeyModifiers.Shift);
        _ = field.App.PumpAndSettle();
        field.App.Tree.ScrollStateOf(field.Element.Node)!.ScrollTo(new Vector2(0, 500 * LineHeight));
        _ = field.App.PumpAndSettle();
        Vector2 left = field.ScrollOffset;

        field.App.SetActive(false);
        _ = field.App.PumpAndSettle();
        field.App.SetActive(true);
        _ = field.App.PumpAndSettle();
        Vector2 back = field.ScrollOffset;
        _ = keys.Press(Key.C, KeyModifiers.Control);
        string? copied = field.App.Clipboard.Text;
        _ = keys.Press(Key.M, KeyModifiers.Control);
        _ = keys.Press(Key.Tab);
        _ = keys.Press(Key.Tab, KeyModifiers.Shift);
        _ = field.App.PumpAndSettle();

        Assert.Equal(new Vector2(0, 500 * LineHeight), left);
        Assert.Equal(left, back);
        Assert.Equal("n", copied);
        Assert.Equal((field.Element.Node, Vector2.Zero), (field.App.Tree.MainWindow.Focus.Focused, field.ScrollOffset));
    }

    /// <summary>
    /// A press puts the caret at the nearest place in the line under it, on a scrolled field and through the line numbers' room; a
    /// double press selects the word and a drag extends the selection.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field over 1,000 lines of "nnn nnn", with line numbers (4 digits and the room of 3 more), scrolled by 500 lines.
    ///
    /// Steps:
    /// - Press in line 502 after its second "n"; type "1". Double press the second word of line 503; type "2". Press at the start of
    ///   line 504, move to line 505 after its first "n", and release; Backspace.
    ///
    /// Expected:
    /// - "nn1n nnn"; "nnn 2"; lines 504 and 505 joined into "nn nnn".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Pointer_FindsTheLineAndThePlace()
    {
        await using Field field = await Field.StartAsync(string.Join('\n', Enumerable.Repeat("nnn nnn", 1_000)));
        field.App.Tree.ScrollStateOf(field.Element.Node)!.ScrollTo(new Vector2(0, 500 * LineHeight));
        _ = field.App.PumpAndSettle();
        float text = 7 * field.App.Tree.TextWidth(field.Element.Node, "0", TextLanguage.FromTag("en"));

        field.Press(text + (2.2f * N), 2.5f * LineHeight);
        field.App.Pointer.Up();
        _ = field.App.Keyboard.Type("1");
        field.Press(text + (5 * N), 3.5f * LineHeight, clicks: 2);
        field.App.Pointer.Up();
        _ = field.App.Keyboard.Type("2");
        field.Press(text, 4.5f * LineHeight);
        field.App.Pointer.Move((int)(text + (1.1f * N)), (int)(5.5f * LineHeight));
        field.App.Pointer.Up();
        _ = field.App.Keyboard.Press(Key.Back);
        _ = field.App.PumpAndSettle();

        string[] lines = field.Text.Split('\n');
        Assert.Equal(["nnn nnn", "nn1n nnn", "nnn 2", "nn nnn", "nnn nnn"], lines[501..506]);
        Assert.Equal(999, lines.Length);
    }

    /// <summary>
    /// Control+G opens the bar, which takes the focus; each line typed is shown at once; Escape goes back to where the text was, and
    /// Enter moves the caret to the line's start. A number past the end is the last line, and a text that is no number shows nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field 200 high over 1,000 lines with a bar made of a text field, the caret in line 1.
    ///
    /// Steps:
    /// - Control+G; type "500"; Escape. Control+G; type "x"; Enter; Control+A, type "9999"; Enter; type "1".
    /// - Control+G; press in the text.
    ///
    /// Expected:
    /// - Line 500 in the middle; back at the top with the focus in the field, and the caret still in line 1. The bar stays open with "x";
    ///   then "1" is at the start of the last line, the focus in the field. The press closes the bar.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GoToLine_ShowsEachLineTyped_AndEscapeGoesBack()
    {
        Element input = default;
        await using Field field = await Field.StartAsync(
            string.Join('\n', Enumerable.Repeat("n", 1_000)),
            new CodeFieldOptions { GoToLineBar = look => input = TextField(look.Line).Width(60) }
        );
        HeadlessApp app = field.App;

        _ = app.Keyboard.Press(Key.G, KeyModifiers.Control);
        _ = app.PumpAndSettle();
        bool focused = app.Tree.MainWindow.Focus.Focused == input.Node;
        _ = app.Keyboard.Type("500");
        _ = app.PumpAndSettle();
        float shown = field.ScrollOffset.Y;
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        (float, NodeHandle) back = (field.ScrollOffset.Y, app.Tree.MainWindow.Focus.Focused);

        _ = app.Keyboard.Press(Key.G, KeyModifiers.Control);
        _ = app.Keyboard.Type("x");
        _ = app.Keyboard.Press(Key.Enter);
        bool open = app.Tree.MainWindow.Focus.Focused == input.Node;
        _ = app.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = app.Keyboard.Type("9999");
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Type("1");

        Assert.True(focused);
        Assert.Equal((499.5f * LineHeight) - 100, shown);
        Assert.Equal((0f, field.Element.Node), back);
        Assert.True(open);
        Assert.EndsWith("\n1n", field.Text, StringComparison.Ordinal);
        Assert.StartsWith("n\n", field.Text, StringComparison.Ordinal);

        _ = app.Keyboard.Press(Key.G, KeyModifiers.Control);
        _ = app.PumpAndSettle();
        field.Press(100, 50);
        app.Pointer.Up();
        _ = app.PumpAndSettle();
        Assert.False(app.Tree.Nodes.IsAlive(input.Node));
        Assert.Equal(field.Element.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// Control+F opens the bar on the word at the caret, all of it selected. Each text typed goes to its first match from there, Enter
    /// and Shift+Enter go on past the ends of the text, and Escape leaves the last match selected, with the focus in the text. F3 then
    /// shows the bar again on the same text, and the focus stays in the text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field of 300 lines "foo bar", with the caret at the end of line 1's "foo".
    ///
    /// Steps:
    /// - Control+F. Type "BAR". Enter; Shift+Enter three times. Escape. F3.
    ///
    /// Expected:
    /// - "foo", 2 of 300, with the focus in the bar. "BAR", 2 of 300. 3; then 2, 1, and 300, with line 299 on the screen. The bar is
    ///   gone, and the field has the focus. The bar is there, at 1 of 300, and what is typed takes the place of the first "bar".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Find_GoesThroughTheMatches_AndLeavesTheLastOneSelected()
    {
        FindBarLook look = null!;
        Element input = default;
        await using Field field = await Field.StartAsync(
            string.Join('\n', Enumerable.Repeat("foo bar", 300)),
            FindOptions(made => (look, input) = made)
        );
        HeadlessApp app = field.App;
        _ = app.Keyboard.Press(Key.Down);
        _ = app.Keyboard.Press(Key.Right, KeyModifiers.Control);

        _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
        _ = app.PumpAndSettle();
        (string, int, int, bool) opened = (look.Query.Peek(), look.Current.Get(), look.Count.Get(), app.Tree.MainWindow.Focus.Focused == input.Node);
        _ = app.Keyboard.Type("BAR");
        _ = app.PumpAndSettle();
        (string, int, int) typed = (look.Query.Peek(), look.Current.Get(), look.Count.Get());
        List<int> steps = [];
        foreach (KeyModifiers modifiers in (KeyModifiers[])[default, KeyModifiers.Shift, KeyModifiers.Shift, KeyModifiers.Shift])
        {
            _ = app.Keyboard.Press(Key.Enter, modifiers);
            _ = app.PumpAndSettle();
            steps.Add(look.Current.Get());
        }

        float shown = field.ScrollOffset.Y;
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        (bool, NodeHandle) closed = (app.Tree.Nodes.IsAlive(input.Node), app.Tree.MainWindow.Focus.Focused);
        _ = app.Keyboard.Press(Key.F3);
        _ = app.PumpAndSettle();

        Assert.Equal(("foo", 2, 300, true), opened);
        Assert.Equal(("BAR", 2, 300), typed);
        Assert.Equal([3, 2, 1, 300], steps);
        Assert.InRange(shown, (300 * LineHeight) - 200, 299 * LineHeight);
        Assert.Equal((false, field.Element.Node), closed);
        Assert.True(app.Tree.Nodes.IsAlive(input.Node));
        Assert.Equal((1, 300, field.Element.Node), (look.Current.Get(), look.Count.Get(), app.Tree.MainWindow.Focus.Focused));
        _ = app.Keyboard.Type("x");
        Assert.StartsWith("foo x\n", field.Text, StringComparison.Ordinal);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// With no word at the caret the bar opens on the text from before, and the field stays; a press in the text leaves the bar open;
    /// the count follows what is typed in the text; and Alt+C and Alt+W look again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field of "", "ab abc", and "AB".
    ///
    /// Steps:
    /// - Control+F; type "ab"; Escape; Control+Home; Control+F. Alt+C; Alt+W. Press the field's first line, and type "ab ".
    ///
    /// Expected:
    /// - "ab" again, with no current match among 3, and the field's selection at the start. 2; 1. The bar stays, and there are 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Find_KeepsItsText_ItsOptions_AndItsBarWhileTheTextIsEdited()
    {
        FindBarLook look = null!;
        Element input = default;
        await using Field field = await Field.StartAsync("\nab abc\nAB", FindOptions(made => (look, input) = made));
        HeadlessApp app = field.App;
        _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Type("ab");
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.Keyboard.Press(Key.Home, KeyModifiers.Control);
        _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
        _ = app.PumpAndSettle();
        (string, int, int) again = (look.Query.Peek(), look.Current.Get(), look.Count.Get());
        _ = app.Keyboard.Press(Key.C, KeyModifiers.Alt);
        _ = app.PumpAndSettle();
        int matchCase = look.Count.Get();
        _ = app.Keyboard.Press(Key.W, KeyModifiers.Alt);
        _ = app.PumpAndSettle();
        int wholeWord = look.Count.Get();
        field.Press(100, 5);
        app.Pointer.Up();
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Type("ab ");
        _ = app.PumpAndSettle();

        Assert.Equal(("ab", 0, 3), again);
        Assert.Equal((2, 1), (matchCase, wholeWord));
        Assert.Equal("ab \nab abc\nAB", field.Text);
        Assert.True(app.Tree.Nodes.IsAlive(input.Node));
        Assert.Equal(2, look.Count.Get());
    }

    /// <summary>
    /// Each time the bar opens with no word at the caret, the text typed is looked for from the caret, not from where the bar was last.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field of "ab", "", "ab", "", "ab", with the caret on line 2, which is empty.
    ///
    /// Steps:
    /// - Control+F; type "ab". Escape; Down, to line 4, which is empty; Control+F; type "ab".
    ///
    /// Expected:
    /// - The second of 3; then the third.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Find_OpenedWithNoWord_LooksFromTheCaret()
    {
        FindBarLook look = null!;
        await using Field field = await Field.StartAsync("ab\n\nab\n\nab", FindOptions(made => look = made.Look));
        HeadlessApp app = field.App;
        _ = app.Keyboard.Press(Key.Down);

        _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Type("ab");
        _ = app.PumpAndSettle();
        (int, int) first = (look.Current.Get(), look.Count.Get());
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Down);
        _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Type("ab");
        _ = app.PumpAndSettle();

        Assert.Equal((2, 3), first);
        Assert.Equal((3, 3), (look.Current.Get(), look.Count.Get()));
    }

    /// <summary>
    /// The bar opens on the text selected in one line, and keeps the text it has for a selection of more lines or of more than 1,000
    /// characters.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field of "foo bar" twice and a line of 1,001 "n", with "foo b" of the first line selected.
    ///
    /// Steps:
    /// - Control+F. Escape; select all; Control+F. Escape; select the last line; Control+F. Escape; select 1,000 characters of it;
    ///   Control+F.
    ///
    /// Expected:
    /// - "foo b", the first of 2. "foo b" two times more, with none of the 2 current. The 1,000 characters, 1 of 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Find_OpensOnTheSelectionOfOneLine()
    {
        FindBarLook look = null!;
        await using Field field = await Field.StartAsync("foo bar\nfoo bar\n" + new string('n', 1_001), FindOptions(made => look = made.Look));
        HeadlessApp app = field.App;
        for (int i = 0; i < 5; i++)
        {
            _ = app.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        }

        List<(string, int, int)> opened = [Open()];
        _ = app.Keyboard.Press(Key.A, KeyModifiers.Control);
        opened.Add(Open());
        _ = app.Keyboard.Press(Key.End, KeyModifiers.Control);
        _ = app.Keyboard.Press(Key.Home, KeyModifiers.Shift);
        opened.Add(Open());
        _ = app.Keyboard.Press(Key.End, KeyModifiers.Control);
        _ = app.Keyboard.Press(Key.Home, KeyModifiers.Shift);
        _ = app.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        opened.Add(Open());

        Assert.Equal([("foo b", 1, 2), ("foo b", 0, 2), ("foo b", 0, 2), (new string('n', 1_000), 1, 1)], opened);

        (string Query, int Current, int Count) Open()
        {
            _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
            _ = app.PumpAndSettle();
            (string, int, int) bar = (look.Query.Peek(), look.Current.Get(), look.Count.Get());
            _ = app.Keyboard.Press(Key.Escape);
            _ = app.PumpAndSettle();
            return bar;
        }
    }

    /// <summary>
    /// The bar that finds a text and the one that goes to a line are never both there: each closes the other, and takes the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field of "foo foo" with both bars.
    ///
    /// Steps:
    /// - Control+F; Control+G in the bar; Control+F in that bar.
    ///
    /// Expected:
    /// - The one opened last is there alone, with the focus in it. The matches go with the first bar, and are found again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Find_AndGoToLine_CloseEachOther()
    {
        FindBarLook look = null!;
        Element find = default;
        Element goTo = default;
        await using Field field = await Field.StartAsync(
            "foo foo",
            FindOptions(made => (look, find) = made) with
            {
                GoToLineBar = look => goTo = TextField(look.Line).Width(60),
            }
        );
        HeadlessApp app = field.App;

        _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
        _ = app.PumpAndSettle();
        (bool, bool, int) finding = (app.Tree.MainWindow.Focus.Focused == find.Node, app.Tree.Nodes.IsAlive(goTo.Node), look.Count.Get());
        Element closed = find;
        _ = app.Keyboard.Press(Key.G, KeyModifiers.Control);
        _ = app.PumpAndSettle();
        (bool, bool, int) going = (app.Tree.MainWindow.Focus.Focused == goTo.Node, app.Tree.Nodes.IsAlive(closed.Node), look.Count.Get());
        _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
        _ = app.PumpAndSettle();

        Assert.Equal((true, false, 2), finding);
        Assert.Equal((true, false, 0), going);
        Assert.Equal((true, false, 2), (app.Tree.MainWindow.Focus.Focused == find.Node, app.Tree.Nodes.IsAlive(goTo.Node), look.Count.Get()));
    }

    /// <summary>
    /// A search that is done after the user moved the caret in the text, or typed there, leaves the selection: the matches are counted and
    /// marked, and what is typed next takes the place of no match. One that is done while the user is in the bar goes to the first match.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field of "foo bar foo" whose searches the test runs, focused, with the bar open by F3, which leaves the focus in the text.
    ///
    /// Steps:
    /// - Look for "foo"; press Right; run the searches; type "x". Look for "bar" and type "y" before the searches run; type "z" after.
    ///   Control+F; look for "foo"; run the searches.
    ///
    /// Expected:
    /// - "fxoo bar foo" with 2 matches found; then "fxyzoo bar foo" with 1; then the match "foo" at the end is the one gone to.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Find_DoneAfterTheUserWentOnInTheText_LeavesTheSelection()
    {
        FindBarLook look = null!;
        var works = new Queue<Action>();
        await using Field field = await Field.StartAsync("foo bar foo", FindOptions(made => look = made.Look) with { FindWorker = works.Enqueue });
        HeadlessApp app = field.App;
        _ = app.Keyboard.Press(Key.Right);
        _ = app.Keyboard.Press(Key.Left);
        _ = app.Keyboard.Press(Key.F3);
        RunSearches();
        _ = app.Keyboard.Press(Key.Home);

        look.Query.Set("foo");
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Right);
        int found = RunSearches();
        _ = app.Keyboard.Type("x");
        _ = RunSearches();
        Assert.Equal(("fxoo bar foo", 2), (field.Text, found));

        look.Query.Set("bar");
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Type("y");
        found = RunSearches();
        _ = app.Keyboard.Type("z");
        _ = RunSearches();
        Assert.Equal(("fxyzoo bar foo", 1), (field.Text, found));

        _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
        look.Query.Set("foo");
        _ = app.PumpAndSettle();
        _ = RunSearches();
        Assert.Equal((1, 1), (look.Current.Get(), look.Count.Get()));

        int RunSearches()
        {
            while (works.TryDequeue(out Action? work))
            {
                work();
                _ = app.PumpAndSettle();
            }

            _ = app.PumpAndSettle();
            return look.Count.Get();
        }
    }

    /// <summary>
    /// The match gone to and the number of matches are announced when the bar opens on a word, when the text changes, and on each step.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field of "foo foo bar", with the caret at its start.
    ///
    /// Steps:
    /// - Control+F; Enter; type "zz"; a second after each.
    ///
    /// Expected:
    /// - "1/2"; "2/2"; "No results found", each once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Find_AnnouncesTheMatchAndTheirNumber()
    {
        await using Field field = await Field.StartAsync("foo foo bar", FindOptions(static _ => { }));
        HeadlessApp app = field.App;

        _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
        _ = app.PumpAndSettle();
        app.Pump(TimeSpan.FromSeconds(1));
        _ = app.Keyboard.Press(Key.Enter);
        app.Pump(TimeSpan.FromSeconds(1));
        _ = app.Keyboard.Type("zz");
        _ = app.PumpAndSettle();
        app.Pump(TimeSpan.FromSeconds(1));

        Assert.Equal(["1/2", "2/2", "No results found"], app.Announcements.Select(static said => said.Message));
    }

    private static CodeFieldOptions FindOptions(Action<(FindBarLook Look, Element Input)> made) =>
        new()
        {
            FindWorker = static work => work(),
            FindBar = look =>
            {
                Element input = TextField(look.Query).Width(60);
                made((look, input));
                return input;
            },
        };

    /// <summary>
    /// An input method writes what it composes into the text and is told of the changes it did not make; what it composed is one undo.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field holding "nn" on two lines, the caret at the start of the second, attached to the headless input method.
    ///
    /// Steps:
    /// - Compose "k"; commit "蚊"; ask for the box of its character; Control+Z; write "n" at the start from the app.
    ///
    /// Expected:
    /// - The text with "k", then with "蚊" and no composition; the box on the second line; the text as it was; a change told at 0 for the
    ///   app's write.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InputMethod_ComposesInTheText()
    {
        await using Field field = await Field.StartAsync("nn\nnn", new CodeFieldOptions { LineNumbers = false });
        _ = field.App.Keyboard.Press(Key.Down);
        HeadlessIme ime = field.App.Ime;

        _ = ime.Compose("k", 1);
        (string, bool) composing = (field.Text, ime.IsComposing);
        _ = ime.Commit("蚊");
        (string, bool) committed = (field.Text, ime.IsComposing);
        Rect? box = ime.BoundsOf(3, 4);
        _ = field.App.Keyboard.Press(Key.Z, KeyModifiers.Control);
        string undone = field.Text;
        ime.ClearChanges();
        field.Buffer.Replace(0, 0, "n");
        _ = field.App.PumpAndSettle();

        Assert.Equal(("nn\nknn", true), composing);
        Assert.Equal(("nn\n蚊nn", false), committed);
        Assert.Equal((0, LineHeight, LineHeight), (box!.Value.X, box.Value.Y, box.Value.Height));
        Assert.Equal("nn\nnn", undone);
        Assert.Equal([(0, 0, 1)], ime.TextChanges);
    }

    /// <summary>
    /// With a language, the keys typed into the field close pairs, and Enter between brackets indents the line and puts the closing
    /// bracket on the next (row CE1a).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty code field with <see cref="CodeLanguage.CLike"/> and the focus.
    ///
    /// Steps:
    /// - Type "f(" and "{"; Enter; type "n"; settle.
    ///
    /// Expected:
    /// - "f({", "    n", "})".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Language_ClosesPairsAndIndentsBetweenBrackets()
    {
        await using Field field = await Field.StartAsync(string.Empty, new CodeFieldOptions { LineNumbers = false, Language = CodeLanguage.CLike });
        HeadlessKeyboard keys = field.App.Keyboard;

        _ = keys.Type("f(");
        _ = keys.Type("{");
        _ = keys.Press(Key.Enter);
        _ = keys.Type("n");
        _ = field.App.PumpAndSettle();

        Assert.Equal("f({\n    n\n})", field.Text);
    }

    /// <summary>
    /// A tokenizer that throws is reported once, and the text stays, with no color; the field takes keys as before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field over ten lines whose tokenizer throws at a line that holds "!".
    ///
    /// Steps:
    /// - Type "!"; settle; type "n"; settle.
    ///
    /// Expected:
    /// - One report, of the paint, that names the tokenizer; "!n" at the start of the text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AThrowingTokenizer_IsReportedOnce()
    {
        await using Field field = await Field.StartAsync(
            string.Join('\n', Enumerable.Repeat("n", 10)),
            new CodeFieldOptions { Tokenizer = new Words() }
        );

        _ = field.App.Keyboard.Type("!");
        _ = field.App.PumpAndSettle();
        _ = field.App.Keyboard.Type("n");
        _ = field.App.PumpAndSettle();

        ErrorReport report = Assert.Single(field.App.TakeExceptions());
        Assert.Equal((ExceptionSource.Paint, nameof(Words)), (report.Source, report.Owner));
        Assert.StartsWith("!nn\n", field.Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The selection of a line with a part read right to left covers the characters it holds, in each place they are drawn, and the line
    /// break's room right of them all.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with the lines "nAB" and "n", where A and B are the Hebrew letters alef and bet; the first is drawn "nBA". It has the
    ///   focus.
    ///
    /// Steps:
    /// - Select "nA" with Shift and the right arrow; then the whole first line with its line break, with Shift and the down arrow from the
    ///   line's start.
    ///
    /// Expected:
    /// - Two backgrounds, with a gap between them as wide as bet; then the parts together reach from the line's left without a gap.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Selection_OfALineWithBothDirections_CoversItsParts()
    {
        await using Field field = await Field.StartAsync("n\u05D0\u05D1\nn");
        Color background = field.App.Tree.TextEditing.SelectionBackground;
        for (int i = 0; i < 2; i++)
        {
            _ = field.App.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        }

        _ = field.App.PumpAndSettle();
        FillRectCommand[] parts = Backgrounds();

        Assert.Equal(2, parts.Length);
        Assert.InRange(parts[1].X - (parts[0].X + parts[0].Width), 1, 20);

        float left = parts[0].X;
        float right = parts[1].X + parts[1].Width;
        _ = field.App.Keyboard.Press(Key.Home);
        _ = field.App.Keyboard.Press(Key.Down, KeyModifiers.Shift);
        _ = field.App.PumpAndSettle();
        parts = Backgrounds();

        Assert.Equal(left, parts[0].X, 0.01f);
        for (int i = 1; i < parts.Length; i++)
        {
            Assert.Equal(parts[i - 1].X + parts[i - 1].Width, parts[i].X, 0.01f);
        }

        Assert.True(parts[^1].X + parts[^1].Width > right + 1);

        FillRectCommand[] Backgrounds()
        {
            var found = new List<FillRectCommand>();
            DisplayListReader reader = field.App.Frames.List.GetReader();
            while (reader.TryNext(out CommandTag tag))
            {
                switch (tag)
                {
                    case CommandTag.FillRect:
                        FillRectCommand fill = reader.ReadFillRect();
                        if (fill.Color == background)
                        {
                            found.Add(fill);
                        }

                        break;
                    case CommandTag.GlyphRun:
                        _ = reader.ReadGlyphRun();
                        break;
                    case CommandTag.Line:
                        _ = reader.ReadCurve();
                        break;
                    case CommandTag.PushState:
                        _ = reader.ReadState(out _);
                        break;
                    case CommandTag.Pop:
                        reader.ReadPop();
                        break;
                    default:
                        Assert.Fail($"The field draws a {tag}.");
                        break;
                }
            }

            return [.. found.OrderBy(f => f.X)];
        }
    }

    /// <summary>
    /// The pixels: the numbers at the right of their room with the caret's line's in its own color, the tokens' colors, a tab's room, a
    /// selection over a line break, and the border around the caret's line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two fields of 11 lines side by side, 300 x 240 each, with colors for keywords and numbers, on WARP: the first with the focus
    ///   and lines 2 to 4 selected in part, the second with its caret in line 1.
    ///
    /// Steps:
    /// - Settle.
    ///
    /// Expected:
    /// - The picture code-field.png.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Pixels_ShowNumbersColorsAndTheSelection()
    {
        const string Code = "if x\n\tfor 12\n\n    if (y) 3\nx\nx\nx\nx\nx\nfor\nlast 9";
        Element first = default;
        var options = new CodeFieldOptions
        {
            Tokenizer = new Words(),
            TokenStyle = static kind =>
                kind switch
                {
                    TokenKind.Keyword => new SpanStyle(Color: Color.FromRgb(0x0F6CBD)),
                    TokenKind.Number => new SpanStyle(Color: Color.FromRgb(0xB10E1C)),
                    _ => default,
                },
            Colors = static () => new CodeFieldColors(Color.FromRgb(0x707070), Color.FromRgb(0x242424), Color.FromRgb(0xE0E0E0)),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        first = CodeField(new TextBuffer(Code), options).Width(300).Height(240),
                        CodeField(new TextBuffer(Code), options).Width(300).Height(240)
                    )
                    .FontSize(14)
                    .LineHeight(LineHeight),
            new HeadlessOptions
            {
                Width = 600,
                Height = 240,
                Renderer = static () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(first));
        _ = app.Keyboard.Press(Key.Down);
        _ = app.Keyboard.Press(Key.End);
        for (int i = 0; i < 2; i++)
        {
            _ = app.Keyboard.Press(Key.Left);
        }

        _ = app.Keyboard.Press(Key.Down, KeyModifiers.Shift);
        _ = app.Keyboard.Press(Key.Down, KeyModifiers.Shift);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync("code-field.png");
    }

    /// <summary>
    /// The pixels of what the bar found: a light mark on each match, a strong one on the one that is selected, over the parts of a line
    /// with both directions too, and after a tab; the bar lies over the top right.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 5 lines, 300 x 120, on WARP, whose bar is a box with a field of 60, with colors for the marks.
    ///
    /// Steps:
    /// - Control+F, and type "ab".
    ///
    /// Expected:
    /// - The picture code-field-find.png.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Pixels_ShowWhatWasFound()
    {
        Element field = default;
        var options = new CodeFieldOptions
        {
            Colors = static () => new CodeFieldColors(Match: Color.FromRgb(0xFFF2B8), CurrentMatch: Color.FromRgb(0xF7B267)),
            FindWorker = static work => work(),
            FindBar = static look => Box(TextField(look.Query).Width(60)).Background(Color.FromRgb(0xE0E0E0)).Padding(4),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                (field = CodeField(new TextBuffer("ab abab\n\tAB x\n\u05d0\u05d1 ab \u05d2\nx\nlab"), options))
                    .Width(300)
                    .Height(120)
                    .FontSize(14)
                    .LineHeight(LineHeight),
            new HeadlessOptions
            {
                Width = 300,
                Height = 120,
                Renderer = static () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(new Element(app.Tree, app.Tree.Nodes.GetRef(field.Node).FirstChild)));
        _ = app.Keyboard.Press(Key.F, KeyModifiers.Control);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Type("ab");
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync("code-field-find.png");
    }

    /// <summary>
    /// A frame that draws the lines again, and a scroll by lines seen before, allocate nothing, also with the marks of a text found on
    /// each line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field over 1,000 lines with tokens and line numbers, all lines read; when told, with the bar open on a text that each
    ///   line has; warmed up.
    ///
    /// Steps:
    /// - 1,000 iterations: mark the field to be drawn again and pump 16 ms. Then 1,000 iterations: scroll by 3 lines, down for 50
    ///   iterations and up for 50, and pump 16 ms.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <param name="find">Whether the bar that finds a text is open.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DrawingAndScrolling_AllocateNothing(bool find)
    {
        FindBarLook? look = null;
        await using Field field = await Field.StartAsync(
            string.Join('\n', Enumerable.Repeat("if n 12", 1_000)),
            new CodeFieldOptions
            {
                Tokenizer = new Words(),
                TokenStyle = static kind => kind == TokenKind.Keyword ? new SpanStyle(Color: Color.FromRgb(0x0F6CBD)) : default,
                FindWorker = static work => work(),
                FindBar = find ? made => TextField((look = made).Query).Width(60) : null,
            }
        );
        if (find)
        {
            // F3 opens the bar and leaves the focus in the text.
            _ = field.App.Keyboard.Press(Key.F3);
            _ = field.App.PumpAndSettle();
            look!.Query.Set("f");
            _ = field.App.PumpAndSettle();
            Assert.Equal(1_000, look.Count.Get());
        }

        _ = field.App.PumpAndSettle();
        ScrollState scroll = field.App.Tree.ScrollStateOf(field.Element.Node)!;

        void Draw(int i)
        {
            Invalidation.Invalidate(field.App.Tree, field.Element.Node, ChangeKind.Color);
            field.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        void Scroll(int i)
        {
            int step = ((i % 100) + 100) % 100;
            scroll.ScrollTo(new Vector2(0, (step < 50 ? step : 100 - step) * 3 * LineHeight));
            field.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        for (int i = 0; i < 200; i++)
        {
            Draw(i);
            Scroll(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Draw);
        _ = PerformanceAssert.DoesNotAllocate(1_000, Scroll);
        _ = field.App.PumpAndSettle();
    }

    // Tells "if" and "for" as keywords and digits as numbers, and throws at "!".
    private sealed class Words : LineTokenizer
    {
        public override object? Tokenize(ReadOnlySpan<char> line, object? state, ref TokenWriter tokens)
        {
            for (int at = 0; at < line.Length; )
            {
                if (line[at] == '!')
                {
                    throw new FormatException("The test's tokenizer takes no \"!\".");
                }

                int end = at + 1;
                while (end < line.Length && char.IsLetterOrDigit(line[at]) && char.IsLetterOrDigit(line[end]))
                {
                    end++;
                }

                ReadOnlySpan<char> word = line[at..end];
                if (word is "if" or "for")
                {
                    tokens.Add(at, end - at, TokenKind.Keyword);
                }
                else if (char.IsAsciiDigit(word[0]))
                {
                    tokens.Add(at, end - at, TokenKind.Number);
                }

                at = end;
            }

            return state;
        }
    }

    // A headless app of 400 x 200 with a code field 300 wide and as high as the window, and a focusable box after it. The field has the
    // focus, and its caret is at the start.
    private sealed class Field : IAsyncDisposable
    {
        private Field(HeadlessApp app, TextBuffer buffer, Element field, Element other) =>
            (App, Buffer, Element, Other) = (app, buffer, field, other);

        public HeadlessApp App { get; }

        public TextBuffer Buffer { get; }

        public Element Element { get; }

        public Element Other { get; }

        public string Text => Buffer.GetText(0, Buffer.Length);

        public Vector2 ScrollOffset => App.Tree.ScrollOffsetOf(Element.Node);

        public static async Task<Field> StartAsync(string text, CodeFieldOptions? options = null)
        {
            var buffer = new TextBuffer(text);
            Element part = default;
            Element other = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    part = CodeField(buffer, options).Width(300).Height(200);
                    return Row(part, other = Box().Width(20).Height(20).Focusable()).FontSize(14).LineHeight(LineHeight);
                },
                new HeadlessOptions { Width = 400, Height = 200 }
            );
            _ = app.PumpAndSettle();

            // With a bar, the part is the box around the field.
            Element field = options is not ({ GoToLineBar: not null } or { FindBar: not null })
                ? part
                : new Element(app.Tree, app.Tree.Nodes.GetRef(part.Node).FirstChild);
            Assert.True(app.Focus(field));
            _ = app.PumpAndSettle();
            return new Field(app, buffer, field, other);
        }

        // Presses the left button at a point of the field, whose top left is the window's.
        public void Press(float x, float y, int clicks = 1)
        {
            App.Pointer.Move((int)MathF.Round(x), (int)MathF.Round(y));
            App.Pointer.Down(clickCount: clicks);
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
