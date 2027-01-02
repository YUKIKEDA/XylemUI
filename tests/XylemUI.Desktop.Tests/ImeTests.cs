using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The text field as the client of the OS's input method (row P02c, design §4.7) in a headless app: its composition, the
// underlines of the clauses, its commit and cancel, the maximum length and the undo of a commit, the focus, the app's writes, the
// keys while composing, the fields that take no input method, and what the field tells the input method.
public sealed class ImeTests
{
    private static readonly ImeAttributeRun Target = new(0, 2, DecorationStyle.Solid, Thick: true);

    /// <summary>
    /// A composition writes its text into the field at the selection, with the caret where the input method puts it, and its
    /// commit leaves the text; the text signal takes the committed text only.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line holding "ab", bound to a text signal, with the focus and the caret at 1.
    ///
    /// Steps:
    /// - Compose "にほんご" with the caret at 4; compose "日本語" with the caret at 3 and one thick clause over "日本"; commit
    ///   "日本語".
    ///
    /// Expected:
    /// - After the first: the field's text "aにほんごb", the composition 1 to 5, the caret at 5, the signal still "ab". After the
    ///   second: the composition 1 to 4, the caret at 4. After the commit: no composition, the signal "a日本語b", the caret at 4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Compose_UpdateAndCommit_PutTheTextAtTheSelection_AndTheSignalTakesTheCommit()
    {
        var text = Signal.Create("ab");
        await using Field field = await Field.StartAsync(text);
        field.Client.Select(TextSelection.Collapsed(1));

        _ = field.App.Ime.Compose("にほんご", cursor: 4);
        (string, (int, int)?, TextSelection, string) first = (field.Text, field.Client.Composition, field.Client.Selection, text.Get());
        _ = field.App.Ime.Compose("日本語", cursor: 3, clauses: [Target]);
        ((int, int)?, TextSelection) second = (field.Client.Composition, field.Client.Selection);
        _ = field.App.Ime.Commit("日本語");

        Assert.Equal(("aにほんごb", (1, 5), TextSelection.Collapsed(5), "ab"), first);
        Assert.Equal(((1, 4), TextSelection.Collapsed(4)), second);
        Assert.Null(field.Client.Composition);
        Assert.Equal("a日本語b", text.Get());
        Assert.Equal(TextSelection.Collapsed(4), field.Client.Selection);
    }

    /// <summary>
    /// A cancel puts back the text the composition replaced and the selection it started from, and leaves nothing to undo.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line holding "abc" with the focus, all selected (a field of one line selects all when it takes the focus).
    ///
    /// Steps:
    /// - Compose "にほ" over the selection; cancel; press Control+Z.
    ///
    /// Expected:
    /// - After the cancel, the text "abc", all of it selected again, no composition; the undo changes nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Cancel_PutsBackTheReplacedText_AndRecordsNoUndo()
    {
        var text = Signal.Create("abc");
        await using Field field = await Field.StartAsync(text);

        _ = field.App.Ime.Compose("にほ", cursor: 2).Cancel();
        string cancelled = field.Text;
        TextSelection selection = field.Client.Selection;
        _ = field.App.Keyboard.Press(Key.Z, KeyModifiers.Control);

        Assert.Equal("abc", cancelled);
        Assert.Equal(new TextSelection(0, 3), selection);
        Assert.Null(field.Client.Composition);
        Assert.Equal("abc", text.Get());
    }

    /// <summary>
    /// Each clause is a range of the leaf with the underline its attribute asks for: its shape, twice the thickness when thick,
    /// its colors, and marked as a clause's (shortened at each end, not cut at the glyphs); a clause with no line has no underline,
    /// and the text around the composition has no range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field of one line with the focus.
    ///
    /// Steps:
    /// - Compose "日本語です" with three clauses: "日本" thick and solid, "語" dotted with a red line and a blue text, "です" with
    ///   no line.
    ///
    /// Expected:
    /// - The leaf's ranges of look: 0 to 2 a clause's solid underline, thickness 2; 2 to 3 a clause's dotted underline, thickness
    ///   1, red, and blue text; 3 to 5 no decoration.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Clauses_AreRangesWithTheirUnderlines()
    {
        Color red = Color.FromRgb(0xFF0000);
        Color blue = Color.FromRgb(0x0000FF);
        await using Field field = await Field.StartAsync(Signal.Create(string.Empty));

        _ = field.App.Ime.Compose(
            "日本語です",
            cursor: 5,
            clauses: [Target, new(2, 3, DecorationStyle.Dotted, Thick: false, LineColor: red, TextColor: blue), new(3, 5, null, Thick: false)]
        );
        _ = field.App.PumpAndSettle();
        TextRanges ranges = field.App.Tree.Nodes.GetRef(field.Leaf).Text!.Ranges!;
        var looks = new List<(int, int, TextDecoration?, Color?)>();
        foreach (PaintRun run in ranges.Paint)
        {
            looks.Add((run.Start, run.Start + run.Length, run.Decoration, run.Color));
        }

        var solid = TextDecoration.Clause(DecorationStyle.Solid, null, 2);
        var dotted = TextDecoration.Clause(DecorationStyle.Dotted, red, 1);
        Assert.Equal([(0, 2, solid, null), (2, 3, dotted, blue), (3, 5, null, null)], looks);
    }

    /// <summary>
    /// Two clauses side by side that look the same keep a range each, so that each underline is shortened at its own ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field of one line with the focus.
    ///
    /// Steps:
    /// - Compose "にほんご" with two clauses, "にほ" and "んご", both thin and dotted, as Google Japanese Input marks the text not
    ///   converted and the other clauses.
    ///
    /// Expected:
    /// - The leaf's ranges of look are 0 to 2 and 2 to 4, each a clause's dotted underline.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Clauses_ThatLookTheSame_KeepARangeEach()
    {
        await using Field field = await Field.StartAsync(Signal.Create(string.Empty));
        var dotted = new ImeAttributeRun(0, 2, DecorationStyle.Dotted, Thick: false);

        _ = field.App.Ime.Compose("にほんご", cursor: 4, clauses: [dotted, dotted with { Start = 2, End = 4 }]);
        _ = field.App.PumpAndSettle();
        var looks = new List<(int, int, TextDecoration?)>();
        foreach (PaintRun run in field.App.Tree.Nodes.GetRef(field.Leaf).Text!.Ranges!.Paint)
        {
            looks.Add((run.Start, run.Start + run.Length, run.Decoration));
        }

        TextDecoration line = TextDecoration.Clause(DecorationStyle.Dotted, null, 1);
        Assert.Equal([(0, 2, line), (2, 4, line)], looks);
    }

    /// <summary>
    /// While composing, the keys are the input method's: no key is a command of the field, and typed text does not go in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field of one line with the focus, composing "にほ" with the caret at 2.
    ///
    /// Steps:
    /// - Press Left, Back, Control+A, and Enter; type "x".
    ///
    /// Expected:
    /// - Each key was stopped; the text stays "にほ", the caret at 2, and the composition 0 to 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_WhileComposing_AreNoCommands()
    {
        await using Field field = await Field.StartAsync(Signal.Create(string.Empty));
        _ = field.App.Ime.Compose("にほ", cursor: 2);

        bool[] stopped =
        [
            field.App.Keyboard.Press(Key.Left),
            field.App.Keyboard.Press(Key.Back),
            field.App.Keyboard.Press(Key.A, KeyModifiers.Control),
            field.App.Keyboard.Press(Key.Enter),
        ];
        _ = field.App.Keyboard.Type("x");

        Assert.Equal([true, true, true, true], stopped);
        Assert.Equal("にほ", field.Text);
        Assert.Equal(TextSelection.Collapsed(2), field.Client.Selection);
        Assert.Equal((0, 2), field.Client.Composition);
    }

    /// <summary>
    /// The input method is on while a field has the focus and off when a node that takes no text takes it; moving the focus away
    /// commits the composition.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field of one line with the focus, and a focusable box beside it.
    ///
    /// Steps:
    /// - Compose "にほ"; focus the box; focus the field again.
    ///
    /// Expected:
    /// - Attached while the field has the focus; detached on the box, with the composition committed: the signal "にほ"; attached
    ///   again on the field.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Focus_AttachesTheField_AndMovingAwayCommits()
    {
        var text = Signal.Create(string.Empty);
        await using Field field = await Field.StartAsync(text, other: true);

        bool before = field.App.Ime.IsAttached;
        _ = field.App.Ime.Compose("にほ", cursor: 2);
        Assert.True(field.App.Focus(field.Other));
        bool onBox = field.App.Ime.IsAttached;
        string committed = text.Get();
        Assert.True(field.App.Focus(field.Element));

        Assert.True(before);
        Assert.False(onBox);
        Assert.Equal("にほ", committed);
        Assert.Null(field.Client.Composition);
        Assert.True(field.App.Ime.IsAttached);
    }

    /// <summary>
    /// A field that keeps the focus while disabled (row B1, design §13.1, "Focusable while disabled") takes no input method and no
    /// typed text then, and takes them again when enabled.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field of one line with the focus, and a focusable box beside it.
    ///
    /// Steps:
    /// - Mark the field <c>FocusableWhenDisabled</c> and disable it; type "a". Focus the box, then the field. Enable the field and
    ///   type "b".
    ///
    /// Expected:
    /// - The field keeps the focus, the input method is detached, and "a" does not reach the text; focusing it again while
    ///   disabled does not attach it; once enabled it is attached and "b" reaches the text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusableWhenDisabled_Field_TakesNoInputMethodWhileDisabled()
    {
        var text = Signal.Create(string.Empty);
        await using Field field = await Field.StartAsync(text, other: true);

        _ = field.Element.FocusableWhenDisabled().Disabled();
        _ = field.App.PumpAndSettle();
        bool focused = field.App.Tree.MainWindow.Focus.Focused == field.Element.Node;
        bool attached = field.App.Ime.IsAttached;
        _ = field.App.Keyboard.Type("a");
        string typed = text.Get();
        Assert.True(field.App.Focus(field.Other));
        Assert.True(field.App.Focus(field.Element));
        bool attachedAgain = field.App.Ime.IsAttached;
        _ = field.Element.Disabled(false);
        _ = field.App.PumpAndSettle();
        bool attachedEnabled = field.App.Ime.IsAttached;
        _ = field.App.Keyboard.Type("b");

        Assert.True(focused);
        Assert.False(attached);
        Assert.Equal(string.Empty, typed);
        Assert.False(attachedAgain);
        Assert.True(attachedEnabled);
        Assert.Equal("b", text.Get());
    }

    /// <summary>
    /// The client stays attached while the window is not active, as the OS keeps a window's input context, and is detached when
    /// the focused field is hidden, which commits the composition.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field of one line with the focus, composing "にほ".
    ///
    /// Steps:
    /// - Make the window not active; make it active; hide the field.
    ///
    /// Expected:
    /// - Attached and still composing while the window is not active; after the hide, detached, and the signal "にほ".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Attachment_StaysWhileTheWindowIsInactive_AndAHiddenFieldDetaches()
    {
        var text = Signal.Create(string.Empty);
        await using Field field = await Field.StartAsync(text);
        _ = field.App.Ime.Compose("にほ", cursor: 2);

        field.App.SetActive(false);
        (bool, bool) inactive = (field.App.Ime.IsAttached, field.App.Ime.IsComposing);
        field.App.SetActive(true);
        UiTree tree = field.App.Tree;
        tree.SetStyle(field.Element.Node, tree.Nodes.GetRef(field.Element.Node).Layout.Style with { Hidden = true });
        _ = field.App.PumpAndSettle();

        Assert.Equal((true, true), inactive);
        Assert.False(field.App.Ime.IsAttached);
        Assert.Equal("にほ", text.Get());
    }

    /// <summary>
    /// An app that writes the text while the input method composes has the composition committed first, then its value put.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line holding "a" with the caret at its end, composing "にほ".
    ///
    /// Steps:
    /// - The app writes "xyz" to the text signal.
    ///
    /// Expected:
    /// - The input method composes no more; the field holds "xyz".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppWrite_WhileComposing_CommitsFirst()
    {
        var text = Signal.Create("a");
        await using Field field = await Field.StartAsync(text);
        field.Client.Select(TextSelection.Collapsed(1));
        _ = field.App.Ime.Compose("にほ", cursor: 2);

        text.Set("xyz");
        _ = field.App.PumpAndSettle();

        Assert.False(field.App.Ime.IsComposing);
        Assert.Equal("xyz", field.Text);
    }

    /// <summary>
    /// An app's write of the value the text signal has already, while text is composed, ends the composition and puts that value, as a
    /// write of another value does (Issue #1164). With nothing composed, such a write tells no reader.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field holding the text of the case with the caret at its end, and an effect that notes the text; composing "にほ".
    ///
    /// Steps:
    /// - Write the same text to the signal, twice. Then write it once more, and commit "日" as text that follows.
    ///
    /// Expected:
    /// - After the first write the field shows the text of the case and composes nothing, and the input method was told to end. Each
    ///   value the effect noted is that text, and the later writes note none. The commit adds "日" after it.
    /// </remarks>
    /// <param name="held">The text the field holds and the app writes.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("")]
    [InlineData("a")]
    public async Task AppWrite_OfTheSameValueWhileComposing_EndsTheComposition(string held)
    {
        var text = Signal.Create(held);
        await using Field field = await Field.StartAsync(text);
        List<string> seen = [];
        Effect? reader = null;
        ReactiveRuntime.Batch(() => reader = Effect.Create(() => seen.Add(text.Get())));
        field.Client.Select(TextSelection.Collapsed(held.Length));
        _ = field.App.Ime.Compose("にほ", cursor: 2);
        _ = field.App.PumpAndSettle();
        string composing = field.Text;
        seen.Clear();

        text.Set(new string(held));
        _ = field.App.PumpAndSettle();
        (string, bool, string) after = (field.Text, field.App.Ime.IsComposing, string.Join(",", seen.Distinct()));
        seen.Clear();
        text.Set(held);
        text.Set(held);
        int more = seen.Count;
        reader!.Dispose();
        _ = field.App.Ime.Commit("日");
        _ = field.App.PumpAndSettle();

        Assert.Equal(held + "にほ", composing);
        Assert.Equal((held, false, held), after);
        Assert.Equal(0, more);
        Assert.Equal(held + "日", text.Get());
    }

    /// <summary>
    /// The field's own write of its text does not end the composition that begins before the signal's readers run (Issue #1164).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field.
    ///
    /// Steps:
    /// - In one batch, compose and commit "日" and compose "ほ".
    ///
    /// Expected:
    /// - The signal has "日"; the field shows "日ほ" and still composes.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnWrite_BeforeAComposition_DoesNotEndIt()
    {
        var text = Signal.Create(string.Empty);
        await using Field field = await Field.StartAsync(text);

        ReactiveRuntime.Batch(() =>
        {
            _ = field.App.Ime.Compose("にち", cursor: 2);
            _ = field.App.Ime.Commit("日");
            _ = field.App.Ime.Compose("ほ", cursor: 1);
        });
        _ = field.App.PumpAndSettle();

        Assert.Equal(("日", "日ほ", true), (text.Get(), field.Text, field.App.Ime.IsComposing));
    }

    /// <summary>
    /// An app's write while the input method composes tells the signals' readers the app's value alone: the text committed to make
    /// room for it is never in the text signal, nor its caret in the selection signal (Issue #1164).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line holding "a" with the caret at its end, with a selection signal, and effects that note each value of the
    ///   text and of the selection, made before the field and after it; composing "にほ".
    ///
    /// Steps:
    /// - The app writes "xyz" to the text signal. In the second case, it writes the caret 0 to the selection signal.
    ///
    /// Expected:
    /// - Every value the effects note after that is "xyz" and the caret 3; in the second case the committed text "aにほ" and the
    ///   caret 0.
    /// </remarks>
    /// <param name="writesText">Whether the app writes the text; the selection otherwise.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AppWrite_WhileComposing_ReadersSeeNoComposedValue(bool writesText)
    {
        var text = Signal.Create("a");
        var selection = Signal.Create(TextSelection.Collapsed(1));
        List<string> texts = [];
        List<string> lateTexts = [];
        List<TextSelection> selections = [];
        List<TextSelection> lateSelections = [];
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                _ = Effect.Create(() => texts.Add(text.Get()));
                _ = Effect.Create(() => selections.Add(selection.Get()));
                field = TextField(text, new TextFieldOptions { Selection = selection }).Width(300);
                _ = Effect.Create(() => lateTexts.Add(text.Get()));
                _ = Effect.Create(() => lateSelections.Add(selection.Get()));
                return Row(field);
            },
            new HeadlessOptions { CaretBlink = false }
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(field));
        app.Tree.TextInputClientOf(field.Node)!.Select(TextSelection.Collapsed(1));
        _ = app.Ime.Compose("にほ", cursor: 2);
        _ = app.PumpAndSettle();
        texts.Clear();
        lateTexts.Clear();
        selections.Clear();
        lateSelections.Clear();

        if (writesText)
        {
            text.Set("xyz");
        }
        else
        {
            selection.Set(TextSelection.Collapsed(0));
        }

        _ = app.PumpAndSettle();

        string expected = writesText ? "xyz" : "aにほ";
        var caret = TextSelection.Collapsed(writesText ? 3 : 0);
        Assert.Equal([expected], texts.Distinct());
        Assert.Equal([expected], lateTexts.Distinct());
        Assert.Equal([caret], selections.Distinct());
        Assert.Equal([caret], lateSelections.Distinct());
    }

    /// <summary>
    /// The position under a point of the window is the field's, the nearest one beside the text, for an input method that asks
    /// for a press on the text being composed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line holding "abc", 300 wide at the window's left, with the focus.
    ///
    /// Steps:
    /// - Ask the client for the position under the window's 0, 5, and under 290, 5.
    ///
    /// Expected:
    /// - 0, then 3: the end of the text, the nearest to a point past it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PositionAt_IsTheFieldsPositionUnderAPoint()
    {
        await using Field field = await Field.StartAsync(Signal.Create("abc"));

        Assert.True(field.Client.PositionAt(new Vector2(0, 5), out int start));
        Assert.True(field.Client.PositionAt(new Vector2(290, 5), out int end));

        Assert.Equal((0, 3), (start, end));
    }

    /// <summary>
    /// The touch keyboard shows when a press of a finger or a pen gives the field the focus, not a mouse's or a key's, and hides
    /// when the focus goes to a node that takes no text (design §4.7, "The touch keyboard").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line, 300 wide, and a focusable box beside it; the box has the focus.
    ///
    /// Steps:
    /// - Click the field with the mouse; focus the box; press the field with a finger and lift it; focus the box; press the field
    ///   with a pen; focus the box.
    ///
    /// Expected:
    /// - The mouse's click shows nothing; the finger's press shows it and the box hides it; the pen's press shows it and the box
    ///   hides it: 2 shows and 2 hides.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TouchKeyboard_ShowsForAFingerOrAPen_AndHidesOffTheFields()
    {
        await using Field field = await Field.StartAsync(Signal.Create(string.Empty), other: true);
        HeadlessApp app = field.App;
        Assert.True(app.Focus(field.Other));

        app.Pointer.Click(field.Element);
        bool byMouse = app.Ime.IsKeyboardShown;
        Assert.True(app.Focus(field.Other));
        Press(app, PointerType.Touch);
        bool byFinger = app.Ime.IsKeyboardShown;
        Assert.True(app.Focus(field.Other));
        bool afterBox = app.Ime.IsKeyboardShown;
        Press(app, PointerType.Pen);
        bool byPen = app.Ime.IsKeyboardShown;
        Assert.True(app.Focus(field.Other));

        Assert.Equal((false, true, false, true), (byMouse, byFinger, afterBox, byPen));
        Assert.Equal((2, 2), (app.Ime.KeyboardShows, app.Ime.KeyboardHides));

        // A press and a lift at the field's left, 10 down, with the pointer's kind.
        static void Press(HeadlessApp app, PointerType kind)
        {
            foreach (PointerInputKind step in (ReadOnlySpan<PointerInputKind>)[PointerInputKind.Down, PointerInputKind.Up])
            {
                PointerButtons held = step == PointerInputKind.Down ? PointerButtons.Left : PointerButtons.None;
                var input = new PointerInput(step, 10, 10, PointerButton.Left, held, KeyModifiers.None, 1, app.Time.Elapsed, kind, PointerId: 7);
                app.Input.Handle(input);
            }

            _ = app.PumpAndSettle();
        }
    }

    /// <summary>
    /// The field's kind of input is its client's, and a field that hides its text is a password field whatever its kind says.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with <see cref="TextFieldOptions.InputKind"/> of email, then one of number that also hides its text.
    ///
    /// Steps:
    /// - Read each client's kind.
    ///
    /// Expected:
    /// - Email; then Password.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InputKind_IsTheClients_AndAHiddenFieldIsAPassword()
    {
        await using (Field email = await Field.StartAsync(Signal.Create(string.Empty), new TextFieldOptions { InputKind = TextInputKind.Email }))
        {
            Assert.Equal(TextInputKind.Email, email.Client.Kind);
        }

        await using Field hidden = await Field.StartAsync(
            Signal.Create(string.Empty),
            new TextFieldOptions { InputKind = TextInputKind.Number, Password = true }
        );
        Assert.Equal(TextInputKind.Password, hidden.Client.Kind);
    }

    /// <summary>
    /// A press in the field while the input method composes commits the composition before it moves the caret.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field of one line, 300 wide, with the focus, composing "にほ".
    ///
    /// Steps:
    /// - Click the field's center, past the end of its text.
    ///
    /// Expected:
    /// - The input method composes no more; the signal "にほ"; the caret at 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_WhileComposing_CommitsFirst()
    {
        var text = Signal.Create(string.Empty);
        await using Field field = await Field.StartAsync(text);
        _ = field.App.Ime.Compose("にほ", cursor: 2);

        field.App.Pointer.Click(field.Element);

        Assert.False(field.App.Ime.IsComposing);
        Assert.Equal("にほ", text.Get());
        Assert.Equal(TextSelection.Collapsed(2), field.Client.Selection);
    }

    /// <summary>
    /// A field that hides its text and a read-only field take no input method: a composition into either throws. The read-only
    /// field's client is still attached, read-only.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with <see cref="TextFieldOptions.Password"/>, then a field with <see cref="TextFieldOptions.ReadOnly"/>, each with
    ///   the focus.
    ///
    /// Steps:
    /// - Compose "にほ" into each.
    ///
    /// Expected:
    /// - <see cref="InvalidOperationException"/> both times; the password field's kind is Password; the read-only field's client is
    ///   read-only; neither text changed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PasswordAndReadOnly_TakeNoInputMethod()
    {
        await using (Field hidden = await Field.StartAsync(Signal.Create("pw"), new TextFieldOptions { Password = true }))
        {
            _ = Assert.Throws<InvalidOperationException>(() => hidden.App.Ime.Compose("にほ", cursor: 2));
            Assert.Equal(TextInputKind.Password, hidden.Client.Kind);
            Assert.Equal("pw", hidden.Text);
        }

        await using Field readOnly = await Field.StartAsync(Signal.Create("ro"), new TextFieldOptions { ReadOnly = true });
        _ = Assert.Throws<InvalidOperationException>(() => readOnly.App.Ime.Compose("にほ", cursor: 2));
        Assert.True(readOnly.App.Ime.IsAttached);
        Assert.True(readOnly.Client.ReadOnly);
        Assert.Equal("ro", readOnly.Text);
    }

    /// <summary>
    /// A composition may go past the maximum length; its commit is cut to the room, and the cut is told to the input method, text
    /// and selection both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line with a maximum length of 3, holding "a" with the caret at its end, with the focus.
    ///
    /// Steps:
    /// - Compose "にほんご" (5 clusters in the field while composing); clear the told changes; commit "にほんご".
    ///
    /// Expected:
    /// - While composing, the field holds "aにほんご"; after the commit, "aにほ" with the caret at 3; the input method was told one
    ///   change of the text, from 3 to 5 becoming 3 to 3, and one change of the selection.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MaxLength_CutsTheCommit_AndTellsTheInputMethod()
    {
        var text = Signal.Create("a");
        await using Field field = await Field.StartAsync(text, new TextFieldOptions { MaxLength = 3 });
        field.Client.Select(TextSelection.Collapsed(1));

        _ = field.App.Ime.Compose("にほんご", cursor: 4);
        string composing = field.Text;
        field.App.Ime.ClearChanges();
        _ = field.App.Ime.Commit("にほんご");

        Assert.Equal("aにほんご", composing);
        Assert.Equal("aにほ", text.Get());
        Assert.Equal(TextSelection.Collapsed(3), field.Client.Selection);
        Assert.Equal([(3, 5, 3)], field.App.Ime.TextChanges);
        Assert.Equal(1, field.App.Ime.SelectionChanges);
    }

    /// <summary>
    /// One composition is one undo, apart from the typing just before it; the text in between is never in the history.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field of one line with the focus.
    ///
    /// Steps:
    /// - Type "ab"; compose "に", then "にほ", then "日本"; commit "日本"; press Control+Z; press Control+Z.
    ///
    /// Expected:
    /// - "ab日本"; the first undo gives "ab", the second "".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Undo_OneCompositionIsOneStep_ApartFromTheTypingBefore()
    {
        var text = Signal.Create(string.Empty);
        await using Field field = await Field.StartAsync(text);

        _ = field.App.Keyboard.Type("ab");
        _ = field.App.Ime.Compose("に", cursor: 1).Compose("にほ", cursor: 2).Compose("日本", cursor: 2, clauses: [Target]).Commit("日本");
        string committed = text.Get();
        _ = field.App.Keyboard.Press(Key.Z, KeyModifiers.Control);
        string first = text.Get();
        _ = field.App.Keyboard.Press(Key.Z, KeyModifiers.Control);

        Assert.Equal("ab日本", committed);
        Assert.Equal("ab", first);
        Assert.Equal(string.Empty, text.Get());
    }

    /// <summary>
    /// The field tells the input method what changed without it: typing, a paste, an undo, a move of the caret by a key, and an
    /// app's write; and not what the input method changed itself.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty field of one line with the focus; "z" on the clipboard.
    ///
    /// Steps:
    /// - Clear the told changes; type "ab"; press Left; press Control+V; press Control+Z; the app writes "q"; then clear, compose
    ///   "に" and commit it.
    ///
    /// Expected:
    /// - The text changes 0 to 0 becoming 0 to 1, 1 to 1 becoming 1 to 2, 1 to 1 becoming 1 to 2 (the paste), 1 to 2 becoming 1 to
    ///   1 (the undo), 0 to 2 becoming 0 to 1 (the write); a change of the selection with each step but the write, whose caret
    ///   stays at 1. After the composition, none of either.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Changes_WithoutTheInputMethod_AreTold_AndItsOwnAreNot()
    {
        var text = Signal.Create(string.Empty);
        await using Field field = await Field.StartAsync(text);
        _ = field.App.Clipboard.SetText("z");

        field.App.Ime.ClearChanges();
        _ = field.App.Keyboard.Type("ab");
        _ = field.App.Keyboard.Press(Key.Left);
        _ = field.App.Keyboard.Press(Key.V, KeyModifiers.Control);
        _ = field.App.Keyboard.Press(Key.Z, KeyModifiers.Control);
        text.Set("q");
        _ = field.App.PumpAndSettle();
        (int, int, int)[] told = [.. field.App.Ime.TextChanges];
        int selections = field.App.Ime.SelectionChanges;
        field.App.Ime.ClearChanges();
        _ = field.App.Ime.Compose("に", cursor: 1).Commit("に");

        Assert.Equal([(0, 0, 1), (1, 1, 2), (1, 1, 2), (1, 2, 1), (0, 2, 1)], told);
        Assert.Equal(5, selections);
        Assert.Empty(field.App.Ime.TextChanges);
        Assert.Equal(0, field.App.Ime.SelectionChanges);
    }

    /// <summary>
    /// The box of a range is where its text is in the window, for the candidate window; a move of the field on the screen is told to
    /// the input method after the frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of one line under a box 10 high, with the focus, composing "にほ".
    ///
    /// Steps:
    /// - Read the box of 0 to 2; clear the told changes; make the box 30 high and pump.
    ///
    /// Expected:
    /// - The box starts at the field's left and 10 down, and is wider than 0; after the move, one change of the layout was told,
    ///   and the box of 0 to 2 is 20 lower.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BoundsOf_IsInTheWindow_AndAMoveIsToldAfterTheFrame()
    {
        await using Field field = await Field.StartAsync(Signal.Create(string.Empty), above: true);
        _ = field.App.Ime.Compose("にほ", cursor: 2);
        _ = field.App.PumpAndSettle();

        Rect before = field.App.Ime.BoundsOf(0, 2)!.Value;
        field.App.Ime.ClearChanges();
        UiTree tree = field.App.Tree;
        tree.SetStyle(field.Above.Node, tree.Nodes.GetRef(field.Above.Node).Layout.Style with { Height = Length.Px(30) });
        _ = field.App.PumpAndSettle();
        Rect after = field.App.Ime.BoundsOf(0, 2)!.Value;

        Assert.Equal(0, before.X, 3);
        Assert.Equal(10, before.Y, 3);
        Assert.True(before.Width > 0);
        Assert.Equal(1, field.App.Ime.LayoutChanges);
        Assert.Equal(before.Y + 20, after.Y, 3);
    }

    /// <summary>
    /// The bounds the input method reads follow the field as the frame draws it: a field pinned in a scroll container stays where
    /// it is when the container scrolls, and a field in a box that zooms is moved and scaled with the content (row I2, design §7,
    /// "Gestures"; PR #1917's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 400 x 100 that scrolls down over 1,000, zooms from 0.5 to 4, and holds a field 300 wide pinned at its top left
    ///   holding "abc", with the focus, and a second field 300 wide not pinned at the content's (0, 40).
    ///
    /// Steps:
    /// - Read the bounds of the first field's text from 0 to 2; scroll the box to 50 and read them again.
    /// - Scroll back to 0, zoom the box to 2 about its start, and ask the second field's client for the position under the window's
    ///   point where its third character is drawn.
    ///
    /// Expected:
    /// - The bounds after the scroll are those before.
    /// - The position is 2, as at the factor 1 under the same point of the content.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Bounds_FollowAPinnedField_AndAZoomedOne()
    {
        Element pinned = default;
        Element moving = default;
        Element box = default;
        var state = new ScrollState();
        HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                pinned = TextField(Signal.Create("abc")).Width(300).Pinned(left: 0, top: 0);
                moving = TextField(Signal.Create("abc")).Width(300).Absolute(left: 0, top: 40);
                box = Column(pinned, moving, Box().Width(10).Height(1000))
                    .Width(400)
                    .Height(100)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .ScrollState(state)
                    .Zoom(0.5f, 4);
                return box;
            },
            new HeadlessOptions
            {
                Width = 400,
                Height = 200,
                CaretBlink = false,
            }
        );
        await using (app)
        {
            _ = app.PumpAndSettle();
            Assert.True(app.Focus(pinned));
            _ = app.PumpAndSettle();
            ITextInputClient pinnedClient = app.Tree.TextInputClientOf(pinned.Node)!;
            ITextInputClient movingClient = app.Tree.TextInputClientOf(moving.Node)!;
            Assert.True(movingClient.PositionAt(new Vector2(0, 45), out _));
            int third = Enumerable.Range(0, 300).First(x => movingClient.PositionAt(new Vector2(x, 45), out int at) && at == 2);

            Assert.True(pinnedClient.BoundsOf(0, 2, out Rect before));
            state.ScrollTo(new Vector2(0, 50));
            _ = app.PumpAndSettle();
            Assert.True(pinnedClient.BoundsOf(0, 2, out Rect after));
            state.ScrollTo(Vector2.Zero);
            state.ZoomTo(2, Vector2.Zero);
            _ = app.PumpAndSettle();
            Assert.True(movingClient.PositionAt(new Vector2((third * 2) + 1, 90), out int zoomed));

            Assert.Equal(before, after);
            Assert.Equal(2, zoomed);
            app.Tree.MainWindow.Focus.Lose(pinned.Node);
            _ = app.PumpAndSettle();
        }
    }

    // A field in a headless app, with the focus, a focusable box beside it when asked, and a box 10 high above it when asked.
    private sealed class Field : IAsyncDisposable
    {
        private Field(HeadlessApp app, Element field, Element other, Element above)
        {
            App = app;
            Element = field;
            Other = other;
            Above = above;
        }

        public HeadlessApp App { get; }

        public Element Element { get; }

        public Element Other { get; }

        public Element Above { get; }

        // The field's client of the text input, which the input method reads.
        public ITextInputClient Client => App.Tree.TextInputClientOf(Element.Node)!;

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

        // The field's text leaf, the first child of the box it shares with the placeholder.
        public NodeHandle Leaf => App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(Element.Node).FirstChild).FirstChild;

        public static async Task<Field> StartAsync(Signal<string> text, TextFieldOptions? options = null, bool other = false, bool above = false)
        {
            Element field = default;
            Element box = default;
            Element top = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    field = TextField(text, options).Width(300).TestId("field");
                    Element row = other ? Row(field, box = Box().Width(20).Height(20).Focusable()) : Row(field);
                    return above ? Column(top = Box().Width(10).Height(10), row) : row;
                },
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
            return new Field(app, field, box, top);
        }

        public async ValueTask DisposeAsync()
        {
            App.Tree.MainWindow.Focus.Lose(Element.Node);
            _ = App.PumpAndSettle();
            await App.DisposeAsync();
        }
    }
}
