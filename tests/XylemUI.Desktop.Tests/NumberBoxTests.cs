using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The number box (row B9, design §13.1, "文字の入力の組", "NumberBox") in a headless window of the "en" locale: the reading of its
// text on Enter and on the focus leaving, the problems it reports, each row of its table of keys, the wheel, the buttons, the
// format, the expressions, and its accessibility. A focusable box comes before the number box and one after it, in a column that
// counts the Enter and the Esc that reach it.
public sealed class NumberBoxTests
{
    /// <summary>
    /// Enter and the focus leaving the field read its text: a number becomes the value and the text is written again in the format;
    /// empty text clears the value. Enter goes on to the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box with no value and the default options.
    ///
    /// Steps:
    /// - Focus the field, type "1,234", press Enter; read the value, the text, the focus, and the Enter the column saw.
    /// - Select all, type 7, press Tab; read the value and the focus.
    /// - Focus the field, select all, press Backspace and Enter; read the value and the text.
    ///
    /// Expected:
    /// - 1234, "1,234", the field focused, one Enter; 7 and the box after it; null and "".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Read_EnterAndLeaving_ReadTheText()
    {
        Signal<double?> value = Signal.Create<double?>(null);
        await using Scene scene = await Scene.StartAsync(() => NumberBox(value));

        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("1,234");
        _ = scene.App.Keyboard.Press(Key.Enter);
        (double? entered, string? text, bool stays, int enters) = (value.Peek(), scene.Text(), scene.Focused(scene.Field()), scene.Enters);
        ReplaceText(scene, "7");
        _ = scene.App.Keyboard.Press(Key.Tab);
        (double? left, bool after) = (value.Peek(), scene.Focused(scene.After));
        _ = scene.App.Focus(scene.Field());
        ReplaceText(scene, string.Empty);
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal((1234, "1,234", true, 1), (entered, text, stays, enters));
        Assert.Equal((7, true), (left, after));
        Assert.Equal((null, string.Empty), (value.Peek(), scene.Text()));
    }

    /// <summary>
    /// Text that is no number, a number outside the range, and an empty required box stay as typed, the value does not change, and
    /// the field is invalid; a number read then clears it. A number outside is not moved into the range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A required number box from 0 to 10 holding 5, in no form field.
    ///
    /// Steps:
    /// - Type each of "abc", "20", "-1", and "" and press Enter; read the value, the text, and the field's states. Type 3 and press
    ///   Enter.
    ///
    /// Expected:
    /// - The texts stay, the value stays 5 until the empty box clears it, and the field is invalid and required each time. After 3,
    ///   the value 3 and the field required, not invalid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Read_WrongText_StaysAndMarksTheFieldInvalid()
    {
        Signal<double?> value = Signal.Create<double?>(5);
        var options = new NumberBoxOptions
        {
            Min = 0,
            Max = 10,
            Required = true,
        };
        await using Scene scene = await Scene.StartAsync(() => NumberBox(value, options));
        _ = scene.App.Focus(scene.Field());
        var seen = new List<(double?, string?, SemanticsStates)>();

        foreach (string typed in new[] { "abc", "20", "-1", string.Empty })
        {
            ReplaceText(scene, typed);
            _ = scene.App.Keyboard.Press(Key.Enter);
            seen.Add((value.Peek(), scene.Text(), scene.States()));
        }

        ReplaceText(scene, "3");
        _ = scene.App.Keyboard.Press(Key.Enter);

        SemanticsStates wrong = SemanticsStates.Invalid | SemanticsStates.Required;
        Assert.Equal([(5, "abc", wrong), (5, "20", wrong), (5, "-1", wrong), (null, string.Empty, wrong)], seen);
        Assert.Equal((3, SemanticsStates.Required), (value.Peek(), scene.States()));
    }

    /// <summary>
    /// In a form field, the box reports its problems in the window locale's strings and its format: the unreadable text, the three
    /// forms of a number outside the range, and the empty box the form field requires.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Number boxes in required form fields: from 1 to 1,000, from 1, and up to 1,000.
    ///
    /// Steps:
    /// - In the first, type "x" and press Enter, then 5000 and Enter, then empty it and press Enter; read its description each time.
    /// - In the second, type -2 and Enter; in the third, 2000 and Enter; read their descriptions.
    ///
    /// Expected:
    /// - "Enter a number.", "5,000 is outside the range 1 to 1,000.", "This field is required."; "-2 is less than the minimum 1.";
    ///   "2,000 is greater than the maximum 1,000.".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Problems_InAFormField_AreTheLocalesStrings()
    {
        await using Scene scene = await Scene.StartAsync(() =>
            Column(
                Field(
                    Elements.Text("Both"),
                    () => NumberBox(Signal.Create<double?>(null), new NumberBoxOptions { Min = 1, Max = 1000 }),
                    new FieldOptions { Required = true }
                ),
                Field(Elements.Text("Min"), () => NumberBox(Signal.Create<double?>(null), new NumberBoxOptions { Min = 1 })),
                Field(Elements.Text("Max"), () => NumberBox(Signal.Create<double?>(null), new NumberBoxOptions { Max = 1000 }))
            )
        );
        var seen = new List<string?>();
        _ = scene.App.Focus(scene.Field());
        foreach (string typed in new[] { "x", "5000", string.Empty })
        {
            ReplaceText(scene, typed);
            _ = scene.App.Keyboard.Press(Key.Enter);
            seen.Add(scene.Problem());
        }

        _ = scene.App.Focus(scene.Field(1));
        ReplaceText(scene, "-2");
        _ = scene.App.Keyboard.Press(Key.Enter);
        seen.Add(scene.Problem(1));
        _ = scene.App.Focus(scene.Field(2));
        ReplaceText(scene, "2000");
        _ = scene.App.Keyboard.Press(Key.Enter);
        seen.Add(scene.Problem(2));

        Assert.Equal(
            [
                "Enter a number.",
                "5,000 is outside the range 1 to 1,000.",
                "This field is required.",
                "-2 is less than the minimum 1.",
                "2,000 is greater than the maximum 1,000.",
            ],
            seen
        );
    }

    /// <summary>
    /// Up and Down move by the step and PageUp and PageDown by the large step (10 steps by default), whatever the modifiers; they
    /// start from the text that reads, else from the value, write the value at once, write the text in the format, and stop at the
    /// range's ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box from -100 to 100 with a step of 2, holding 0.
    ///
    /// Steps:
    /// - Press Up, Shift+Up, Control+Down, Alt+PageUp, PageDown, Control+Shift+PageUp; read the value after each.
    /// - Type 7 over the text and press Up; type "x" and press Up; read the value and the text.
    /// - Press PageUp 20 times; read the value.
    ///
    /// Expected:
    /// - 2, 4, 2, 22, 2, 22; 9 and "9"; 11 and "11" (from the value); 100.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ArrowsAndPages_MoveByTheSteps()
    {
        Signal<double?> value = Signal.Create<double?>(0);
        await using Scene scene = await Scene.StartAsync(() =>
            NumberBox(
                value,
                new NumberBoxOptions
                {
                    Min = -100,
                    Max = 100,
                    Step = 2,
                }
            )
        );
        _ = scene.App.Focus(scene.Field());
        var seen = new List<double?>();
        foreach (
            (Key key, KeyModifiers modifiers) in new[]
            {
                (Key.Up, KeyModifiers.None),
                (Key.Up, KeyModifiers.Shift),
                (Key.Down, KeyModifiers.Control),
                (Key.PageUp, KeyModifiers.Alt),
                (Key.PageDown, KeyModifiers.None),
                (Key.PageUp, KeyModifiers.Control | KeyModifiers.Shift),
            }
        )
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            seen.Add(value.Peek());
        }

        ReplaceText(scene, "7");
        _ = scene.App.Keyboard.Press(Key.Up);
        (double?, string?) fromText = (value.Peek(), scene.Text());
        ReplaceText(scene, "x");
        _ = scene.App.Keyboard.Press(Key.Up);
        (double?, string?) fromValue = (value.Peek(), scene.Text());
        for (int i = 0; i < 20; i++)
        {
            _ = scene.App.Keyboard.Press(Key.PageUp);
        }

        Assert.Equal([2, 4, 2, 22, 2, 22], seen);
        Assert.Equal((9, "9"), fromText);
        Assert.Equal((11, "11"), fromValue);
        Assert.Equal(100, value.Peek());
    }

    /// <summary>
    /// Home and End without Shift set the range's ends when there are; with none they move the caret to the line's ends, and with
    /// Shift they select, as in a text field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box from 1 to 9 holding 5; a number box with no range holding 1234.
    ///
    /// Steps:
    /// - In the first, press End, then Home; read the value.
    /// - In the second, press Home, type 5, press Enter; press End, Shift+Home, type 6 and Enter; read the value each time.
    ///
    /// Expected:
    /// - 9, then 1; 51,234 (the 5 at the start), then 6 (the selection replaced).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HomeAndEnd_SetTheEnds_OrMoveInTheLine()
    {
        Signal<double?> bounded = Signal.Create<double?>(5);
        Signal<double?> free = Signal.Create<double?>(1234);
        await using Scene scene = await Scene.StartAsync(() =>
            Column(NumberBox(bounded, new NumberBoxOptions { Min = 1, Max = 9 }), NumberBox(free))
        );
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.End);
        double? end = bounded.Peek();
        _ = scene.App.Keyboard.Press(Key.Home);
        double? home = bounded.Peek();
        _ = scene.App.Focus(scene.Field(1));
        _ = scene.App.Keyboard.Press(Key.Home);
        _ = scene.App.Keyboard.Type("5");
        _ = scene.App.Keyboard.Press(Key.Enter);
        double? typedAtStart = free.Peek();
        _ = scene.App.Keyboard.Press(Key.End);
        _ = scene.App.Keyboard.Press(Key.Home, KeyModifiers.Shift);
        _ = scene.App.Keyboard.Type("6");
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal((9, 1), (end, home));
        Assert.Equal((51234, 6), (typedAtStart, free.Peek()));
    }

    /// <summary>
    /// A move from an empty box starts at Min, or at 0 with none; a move clears a problem the text had.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box with no value and no range; one from 5 to 50 with no value.
    ///
    /// Steps:
    /// - In the first, press Up; in the second, press Up, then type "x", press Enter, and press Up; read the values, and the
    ///   second's text and states.
    ///
    /// Expected:
    /// - 1; 6 (from Min, not from 0, which the range would raise to 5), then 7 with the text "7" and the field not invalid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EmptyBox_MovesFromMinOrZero()
    {
        Signal<double?> free = Signal.Create<double?>(null);
        Signal<double?> bounded = Signal.Create<double?>(null);
        await using Scene scene = await Scene.StartAsync(() =>
            Column(NumberBox(free), NumberBox(bounded, new NumberBoxOptions { Min = 5, Max = 50 }))
        );
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.Up);
        _ = scene.App.Focus(scene.Field(1));
        _ = scene.App.Keyboard.Press(Key.Up);
        double? up = bounded.Peek();
        ReplaceText(scene, "x");
        _ = scene.App.Keyboard.Press(Key.Enter);
        SemanticsStates wrong = scene.States(1);
        _ = scene.App.Keyboard.Press(Key.Up);

        Assert.Equal((1, 6), (free.Peek(), up));
        Assert.Equal(SemanticsStates.Invalid, wrong);
        Assert.Equal((7, "7", SemanticsStates.None), (bounded.Peek(), scene.Text(1), scene.States(1)));
    }

    /// <summary>
    /// With Wrap and both ends, a move past an end goes on from the other; Wrap with one end stops there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapping number box from 0 to 3 holding 3; a wrapping number box with only Max 3 holding 3.
    ///
    /// Steps:
    /// - In the first, press Up, then Down; in the second, press Up.
    ///
    /// Expected:
    /// - 0, then 3; 3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Wrap_GoesOnFromTheOtherEnd()
    {
        Signal<double?> both = Signal.Create<double?>(3);
        Signal<double?> one = Signal.Create<double?>(3);
        await using Scene scene = await Scene.StartAsync(() =>
            Column(
                NumberBox(
                    both,
                    new NumberBoxOptions
                    {
                        Min = 0,
                        Max = 3,
                        Wrap = true,
                    }
                ),
                NumberBox(one, new NumberBoxOptions { Max = 3, Wrap = true })
            )
        );
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.Up);
        double? up = both.Peek();
        _ = scene.App.Keyboard.Press(Key.Down);
        _ = scene.App.Focus(scene.Field(1));
        _ = scene.App.Keyboard.Press(Key.Up);

        Assert.Equal((0, 3, 3), (up, both.Peek(), one.Peek()));
    }

    /// <summary>
    /// Esc puts the value's text back over text typed and not read, and stops; with none, it goes on to the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box holding 4.
    ///
    /// Steps:
    /// - Type 9 over the text; press Esc; read the text, the value, and the Esc the column saw. Press Esc again; read the count.
    ///
    /// Expected:
    /// - "4", 4, and none; one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Escape_RevertsTypedText_ElseGoesOn()
    {
        Signal<double?> value = Signal.Create<double?>(4);
        await using Scene scene = await Scene.StartAsync(() => NumberBox(value));
        _ = scene.App.Focus(scene.Field());
        ReplaceText(scene, "9");
        _ = scene.App.Keyboard.Press(Key.Escape);
        (string?, double?, int) reverted = (scene.Text(), value.Peek(), scene.Escapes);
        _ = scene.App.Keyboard.Press(Key.Escape);

        Assert.Equal(("4", 4, 0), reverted);
        Assert.Equal(1, scene.Escapes);
    }

    /// <summary>
    /// A notch of the wheel moves the value by a step while the field has the focus, up for a turn away; without the focus, it
    /// does not change it. Smaller deltas add up to a notch.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box holding 10.
    ///
    /// Steps:
    /// - Turn the wheel one notch away over the field without the focus; focus the field; turn one notch away, one toward, then
    ///   two deltas of 20 toward.
    ///
    /// Expected:
    /// - 10; 11, 10, 9.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Wheel_MovesOnlyWithTheFocus()
    {
        Signal<double?> value = Signal.Create<double?>(10);
        await using Scene scene = await Scene.StartAsync(() => NumberBox(value));
        scene.Wheel(-100);
        double? unfocused = value.Peek();
        _ = scene.App.Focus(scene.Field());
        scene.Wheel(-100);
        double? away = value.Peek();
        scene.Wheel(100);
        double? toward = value.Peek();
        scene.Wheel(20);
        scene.Wheel(20);

        Assert.Equal((10, 11, 10, 9), (unfocused, away, toward, value.Peek()));
    }

    /// <summary>
    /// The buttons increase and decrease the value, keep the focus in the field, take no focus from Tab, are named, and are disabled
    /// at the end they move to; with Wrap they stay enabled. The look gets each button with which it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box from 0 to 2 holding 1 whose SpinButton look records which buttons it gets; a wrapping one from 0 to 2 holding
    ///   2; one with no buttons.
    ///
    /// Steps:
    /// - Read the buttons the look got and the names. Focus the field and click Increase; read the value, the focus, and whether
    ///   each button is disabled. Click Decrease twice. Press Tab from the box before; read the focus.
    /// - Read whether the wrapping box's Increase is disabled; count the buttons of the box with none.
    ///
    /// Expected:
    /// - Increase and Decrease; "Increase" and "Decrease". 2, the field focused, Increase disabled and Decrease not; 0 with Decrease
    ///   disabled. The field. Not disabled. 4 buttons in all (two boxes with two).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SpinButtons_MoveAndStopAtTheEnds()
    {
        Signal<double?> value = Signal.Create<double?>(1);
        var looked = new List<NumberBoxButton>();
        var options = new NumberBoxOptions
        {
            Min = 0,
            Max = 2,
            SpinButton = (which, button) =>
            {
                looked.Add(which);
                return button;
            },
        };
        await using Scene scene = await Scene.StartAsync(() =>
            Column(
                NumberBox(value, options),
                NumberBox(
                    Signal.Create<double?>(2),
                    new NumberBoxOptions
                    {
                        Min = 0,
                        Max = 2,
                        Wrap = true,
                    }
                ),
                NumberBox(Signal.Create<double?>(0), new NumberBoxOptions { SpinButtons = false })
            )
        );
        Element increase = scene.App.FindByRole(SemanticsRole.Button, "Increase")[0];
        Element decrease = scene.App.FindByRole(SemanticsRole.Button, "Decrease")[0];
        _ = scene.App.Focus(scene.Field());
        scene.App.Pointer.Click(increase);
        _ = scene.App.PumpAndSettle();
        (double?, bool, bool, bool) atMax = (value.Peek(), scene.Focused(scene.Field()), scene.Disabled(increase), scene.Disabled(decrease));
        scene.App.Pointer.Click(decrease);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(decrease);
        _ = scene.App.PumpAndSettle();
        (double?, bool) atMin = (value.Peek(), scene.Disabled(decrease));
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.Keyboard.Press(Key.Tab);
        bool tabbed = scene.Focused(scene.Field());

        Assert.Equal([NumberBoxButton.Increase, NumberBoxButton.Decrease], looked);
        Assert.Equal((2, true, true, false), atMax);
        Assert.Equal((0, true), atMin);
        Assert.True(tabbed);
        Assert.False(scene.Disabled(scene.App.FindByRole(SemanticsRole.Button, "Increase")[1]));
        Assert.Equal(4, scene.App.FindByRole(SemanticsRole.Button).Count);
    }

    /// <summary>
    /// The box is a spin button with its range, its steps, its value, and its text as the value's text; a box with no range has the
    /// largest range of a double; the field's name comes from the form field around it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box from 0 to 1 with a step of 0.01, a percent format, holding 0.5, in a form field "Ratio"; one with no range and
    ///   no value.
    ///
    /// Steps:
    /// - Read the first's role, name, range, and value; press Up and read the value again. Read the second's range.
    ///
    /// Expected:
    /// - A spin button named "Ratio", from 0 to 1 by 0.01 and 0.1 at 0.5, the value "50%"; then "51%" and 0.51. The second: from
    ///   double.MinValue to double.MaxValue at 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_IsASpinButtonWithItsText()
    {
        Signal<double?> value = Signal.Create<double?>(0.5);
        await using Scene scene = await Scene.StartAsync(() =>
            Column(
                Field(Elements.Text("Ratio"), () =>
                    NumberBox(
                        value,
                        new NumberBoxOptions
                        {
                            Min = 0,
                            Max = 1,
                            Step = 0.01,
                            Formatter = NumberFormatter.Percent(CldrLocales.En),
                        }
                    )
                ),
                NumberBox(Signal.Create<double?>(null))
            )
        );
        AccessibilityNodeInfo before = scene.App.AccessibilityOf(scene.Field());
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.Up);
        AccessibilityNodeInfo after = scene.App.AccessibilityOf(scene.Field());

        Assert.Equal((SemanticsRole.SpinButton, "Ratio", "50%"), (before.Role, before.Name, before.Value));
        Assert.Equal(new SemanticsRange(0, 1, 0.5, 0.01, 0.1), before.Range);
        Assert.Equal(("51%", 0.51), (after.Value, after.Range!.Value.Value));
        Assert.Equal(new SemanticsRange(double.MinValue, double.MaxValue, 0, 1, 10), scene.App.AccessibilityOf(scene.Field(1)).Range);
    }

    /// <summary>
    /// The default format shows the step's fraction digits, and a value read or moved is rounded to them; a percent and a currency
    /// format read their own text; the app's Parse and Format win over the format.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box with a step of 0.1 holding 0.2; a percent box with a step of 0.01; a US dollar box with a step of 0.01; a box
    ///   that reads "12 px" and writes "{n} px".
    ///
    /// Steps:
    /// - In the first, read the text; press Up; type 1.26 and Enter. Type "12.5%" in the second, "$1,234.50" in the third, and
    ///   "30px" in the fourth, each with Enter; read the values and the texts.
    ///
    /// Expected:
    /// - "0.2"; 0.3 (not 0.30000000000000004) and "0.3"; 1.3 and "1.3". 0.13 and "13%"; 1234.5 and "$1,234.50"; 30 and "30 px".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Format_StepDigitsAndAppFunctions()
    {
        Signal<double?> plain = Signal.Create<double?>(0.2);
        Signal<double?> percent = Signal.Create<double?>(null);
        Signal<double?> dollars = Signal.Create<double?>(null);
        Signal<double?> pixels = Signal.Create<double?>(null);
        await using Scene scene = await Scene.StartAsync(() =>
            Column(
                NumberBox(plain, new NumberBoxOptions { Step = 0.1 }),
                NumberBox(percent, new NumberBoxOptions { Step = 0.01, Formatter = NumberFormatter.Percent(CldrLocales.En) }),
                NumberBox(dollars, new NumberBoxOptions { Step = 0.01, Formatter = NumberFormatter.Currency(CldrLocales.En, "USD") }),
                NumberBox(
                    pixels,
                    new NumberBoxOptions
                    {
                        Parse = static text => double.TryParse(text.TrimEnd("px").Trim(), out double n) ? n : null,
                        Format = static n => n + " px",
                    }
                )
            )
        );
        string? shown = scene.Text();
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.Up);
        (double?, string?) up = (plain.Peek(), scene.Text());
        ReplaceText(scene, "1.26");
        _ = scene.App.Keyboard.Press(Key.Enter);
        (double?, string?) typed = (plain.Peek(), scene.Text());
        var read = new List<(double?, string?)>();
        foreach ((int index, string text, Signal<double?> signal) in new[] { (1, "12.5%", percent), (2, "$1,234.50", dollars), (3, "30px", pixels) })
        {
            _ = scene.App.Focus(scene.Field(index));
            ReplaceText(scene, text);
            _ = scene.App.Keyboard.Press(Key.Enter);
            read.Add((signal.Peek(), scene.Text(index)));
        }

        Assert.Equal("0.2", shown);
        Assert.Equal((0.3, "0.3"), up);
        Assert.Equal((1.3, "1.3"), typed);
        Assert.Equal([(0.13, "13%"), (1234.5, "$1,234.50"), (30, "30 px")], read);
    }

    /// <summary>
    /// With expressions on, the text is computed when it is read; a division by 0 is unreadable. With them off, an expression is
    /// unreadable.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box with expressions on; one with them off.
    ///
    /// Steps:
    /// - In the first, type "2*(3+4)^2" and Enter; read the value and the text; type "1/0" and Enter; read the states. In the
    ///   second, type "1+1" and Enter; read the value and the states.
    ///
    /// Expected:
    /// - 98 and "98"; invalid; null and invalid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Expressions_AreComputedWhenOn()
    {
        Signal<double?> on = Signal.Create<double?>(null);
        Signal<double?> off = Signal.Create<double?>(null);
        await using Scene scene = await Scene.StartAsync(() =>
            Column(NumberBox(on, new NumberBoxOptions { AcceptsExpression = true }), NumberBox(off))
        );
        _ = scene.App.Focus(scene.Field());
        ReplaceText(scene, "2*(3+4)^2");
        _ = scene.App.Keyboard.Press(Key.Enter);
        (double?, string?) computed = (on.Peek(), scene.Text());
        ReplaceText(scene, "1/0");
        _ = scene.App.Keyboard.Press(Key.Enter);
        SemanticsStates byZero = scene.States();
        _ = scene.App.Focus(scene.Field(1));
        ReplaceText(scene, "1+1");
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal((98, "98"), computed);
        Assert.Equal(SemanticsStates.Invalid, byZero);
        Assert.Equal((null, SemanticsStates.Invalid), (off.Peek(), scene.States(1)));
    }

    /// <summary>
    /// A value the app writes shows in the field and clears what the last reading found wrong.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box holding 1.
    ///
    /// Steps:
    /// - Type "x" and Enter; write 42 to the value; read the text and the states.
    ///
    /// Expected:
    /// - "42", not invalid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppWrite_ShowsAndClearsTheProblem()
    {
        Signal<double?> value = Signal.Create<double?>(1);
        await using Scene scene = await Scene.StartAsync(() => NumberBox(value));
        _ = scene.App.Focus(scene.Field());
        ReplaceText(scene, "x");
        _ = scene.App.Keyboard.Press(Key.Enter);
        value.Set(42);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("42", SemanticsStates.None), (scene.Text(), scene.States()));
    }

    /// <summary>
    /// Leaving or entering in text the user has not changed reads nothing: an app's value with more digits than the format shows, or
    /// outside the range, stays as written and is not reported. An empty required box is still reported.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box holding 3.14159 with the default options; one from 0 to 100 holding 150; a required one with no value.
    ///
    /// Steps:
    /// - Focus the first and press Tab; read its value and text. Focus the second, press Tab, then focus it again and press Enter;
    ///   read its value, text, states, and problem. Focus the third and press Tab; read its states.
    ///
    /// Expected:
    /// - 3.14159 and "3"; 150, "150", not invalid, no problem; required and invalid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Read_TextLeftAsTheValues_KeepsTheAppsValue()
    {
        Signal<double?> pi = Signal.Create<double?>(3.14159);
        Signal<double?> over = Signal.Create<double?>(150);
        Signal<double?> empty = Signal.Create<double?>(null);
        await using Scene scene = await Scene.StartAsync(() =>
            Column(
                NumberBox(pi),
                NumberBox(over, new NumberBoxOptions { Min = 0, Max = 100 }),
                NumberBox(empty, new NumberBoxOptions { Required = true })
            )
        );
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.Tab);
        (double?, string?) first = (pi.Peek(), scene.Text());
        _ = scene.App.Focus(scene.Field(1));
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.Focus(scene.Field(1));
        _ = scene.App.Keyboard.Press(Key.Enter);
        (double?, string?, SemanticsStates, string?) second = (over.Peek(), scene.Text(1), scene.States(1), scene.Problem(1));
        _ = scene.App.Focus(scene.Field(2));
        _ = scene.App.Keyboard.Press(Key.Tab);

        Assert.Equal((3.14159, "3"), first);
        Assert.Equal((150, "150", SemanticsStates.None, null), second);
        Assert.Equal(SemanticsStates.Required | SemanticsStates.Invalid, scene.States(2));
    }

    /// <summary>
    /// A large step with more fraction digits than the step sets the digits the format shows and a move rounds to; a step too large
    /// for <see langword="decimal"/> makes a box with no fraction digits.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box with Step 1 and LargeStep 0.5 holding 0; one with Step 1e30 holding 0.
    ///
    /// Steps:
    /// - In the first, press Page Up twice and Up; read the value and the text after each. In the second, press Up; read the value.
    ///
    /// Expected:
    /// - 0.5 and "0.5", 1 and "1.0", 2 and "2.0"; 1e30.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Digits_FollowTheLargeStep_AndAHugeStepHasNone()
    {
        Signal<double?> half = Signal.Create<double?>(0);
        Signal<double?> huge = Signal.Create<double?>(0);
        await using Scene scene = await Scene.StartAsync(() =>
            Column(NumberBox(half, new NumberBoxOptions { Step = 1, LargeStep = 0.5 }), NumberBox(huge, new NumberBoxOptions { Step = 1e30 }))
        );
        var seen = new List<(double?, string?)>();
        _ = scene.App.Focus(scene.Field());
        foreach (Key key in new[] { Key.PageUp, Key.PageUp, Key.Up })
        {
            _ = scene.App.Keyboard.Press(key);
            seen.Add((half.Peek(), scene.Text()));
        }

        _ = scene.App.Focus(scene.Field(1));
        _ = scene.App.Keyboard.Press(Key.Up);

        Assert.Equal([(0.5, "0.5"), (1, "1.0"), (2, "2.0")], seen);
        Assert.Equal(1e30, huge.Peek());
    }

    /// <summary>
    /// A step of which ten are above the largest double gives a finite large step (Issue #1181).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box holding 0 with Step 5e307 and no large step.
    ///
    /// Steps:
    /// - Read the accessibility range.
    ///
    /// Expected:
    /// - The step 5e307, and the largest double as the large step.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HugeStep_HasAFiniteLargeStep()
    {
        await using Scene scene = await Scene.StartAsync(() => Column(NumberBox(Signal.Create<double?>(0), new NumberBoxOptions { Step = 5e307 })));

        Assert.Equal(new SemanticsRange(double.MinValue, double.MaxValue, 0, 5e307, double.MaxValue), scene.App.AccessibilityOf(scene.Field()).Range);
        _ = scene.App.PumpAndSettle();
    }

    /// <summary>
    /// The options refuse a step or a large step that is not above 0 and finite, and the part a Min above Max.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Set Step to 0, -1, NaN, and infinity, and LargeStep to 0; make a number box with Min 2 and Max 1.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_RefuseBadStepsAndRange()
    {
        foreach (double step in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => new NumberBoxOptions { Step = step });
        }

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new NumberBoxOptions { LargeStep = 0 });
        Exception? thrown = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thrown = Record.Exception(() => NumberBox(Signal.Create<double?>(null), new NumberBoxOptions { Min = 2, Max = 1 }));
            return Box();
        });

        _ = Assert.IsType<ArgumentOutOfRangeException>(thrown);
    }

    /// <summary>
    /// A range given as a signal changes in place: the box keeps its field, its focus, and text typed and not read yet; the value is
    /// moved into a smaller range; the buttons, the reading, and assistive technology use the new ends (design §13.1, "NumberBox",
    /// question 20 of PR #1504; WinUI's NumberBox.cpp lines 277 to 293 and 459 to 476).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box holding 3 with a range from 0 to 10 as a signal, focused.
    ///
    /// Steps:
    /// - Type 7 over the text without Enter. Make the range 0 to 20; read the focus, the text, and the range's top; press Enter and
    ///   read the value. Make the range 0 to 5; read the value, the text, and whether Increase is disabled. Type 6 and press Enter;
    ///   read the value and the states.
    ///
    /// Expected:
    /// - The field focused, "7", 20; 7. 5, "5", disabled. 5, invalid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_AsASignal_ChangesInPlace_AndKeepsTheEdit()
    {
        Signal<double?> value = Signal.Create<double?>(3);
        Signal<NumberBoxRange> range = Signal.Create(new NumberBoxRange(0, 10));
        await using Scene scene = await Scene.StartAsync(() => NumberBox(value, new NumberBoxOptions { Range = range }));
        Element field = scene.Field();
        _ = scene.App.Focus(field);
        ReplaceText(scene, "7");
        range.Set(new NumberBoxRange(0, 20));
        _ = scene.App.PumpAndSettle();
        (bool, string?, double) grown = (scene.Focused(field), scene.Text(), scene.App.AccessibilityOf(field).Range!.Value.Maximum);
        _ = scene.App.Keyboard.Press(Key.Enter);
        double? read = value.Peek();
        range.Set(new NumberBoxRange(0, 5));
        _ = scene.App.PumpAndSettle();
        (double?, string?, bool) shrunk = (value.Peek(), scene.Text(), scene.Disabled(scene.App.FindByRole(SemanticsRole.Button, "Increase")[0]));
        ReplaceText(scene, "6");
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, "7", 20d), grown);
        Assert.Equal(7, read);
        Assert.Equal((5, "5", true), shrunk);
        Assert.Equal((5, SemanticsStates.Invalid), (value.Peek(), scene.States()));
    }

    /// <summary>
    /// A range refuses an end that is no number and a Min above its Max, and the part a range given both ways.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make a range with Min NaN, with Max NaN, and from 2 to 1; make a number box with a Range and a Min.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException three times; ArgumentException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_RefusesBadEnds_AndBothWays()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new NumberBoxRange(double.NaN, null));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new NumberBoxRange(null, double.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new NumberBoxRange(2, 1));
        Exception? thrown = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thrown = Record.Exception(() =>
                NumberBox(Signal.Create<double?>(null), new NumberBoxOptions { Range = Signal.Create(new NumberBoxRange(0, 1)), Min = 0 })
            );
            return Box();
        });

        _ = Assert.IsType<ArgumentException>(thrown);
    }

    /// <summary>
    /// A number box of a decimal reads, keeps, and moves a value with more digits than a double holds (design §13.1, "NumberBox",
    /// "decimal の値"): Enter with the text unchanged keeps the value as it is, Up moves it by the step, and a typed value of 20
    /// significant digits is read as typed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box of a decimal whose value is 0.12345678901234567890123, with a step of 0.01, which writes 2 fraction digits.
    ///
    /// Steps:
    /// - Focus the field; read the text; Enter; read the value. Up; read the value and the text. Type "12345678901234567.89"
    ///   over the text; Tab; read the value. Make a box with a Format; read the exception's type.
    ///
    /// Expected:
    /// - "0.12"; 0.12345678901234567890123. 0.13, "0.13". 12345678901234567.89. ArgumentException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Decimal_LosesNoDigit()
    {
        Signal<decimal?> value = Signal.Create<decimal?>(0.12345678901234567890123m);
        Type? refused = null;
        await using Scene scene = await Scene.StartAsync(() =>
        {
            try
            {
                _ = NumberBox(Signal.Create<decimal?>(null), new NumberBoxOptions { Format = n => n.ToString() });
            }
            catch (ArgumentException e)
            {
                refused = e.GetType();
            }

            return NumberBox(value, new NumberBoxOptions { Step = 0.01 });
        });

        _ = scene.App.Focus(scene.Field());
        _ = scene.App.PumpAndSettle();
        string? shown = scene.Text();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        decimal? unchanged = value.Peek();
        _ = scene.App.Keyboard.Press(Key.Up);
        _ = scene.App.PumpAndSettle();
        (decimal?, string?) moved = (value.Peek(), scene.Text());
        ReplaceText(scene, "12345678901234567.89");
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("0.12", shown);
        Assert.Equal(0.12345678901234567890123m, unchanged);
        Assert.Equal((0.13m, "0.13"), moved);
        Assert.Equal(12345678901234567.89m, value.Peek());
        Assert.Equal(typeof(ArgumentException), refused);
    }

    /// <summary>
    /// A step of a number box of a decimal past the decimal's end stops at the end, as the box's range stops a step: Up and Page Up
    /// at decimal.MaxValue, and Down and Page Down at decimal.MinValue, keep the value and throw nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box of a decimal with no range, whose value is decimal.MaxValue.
    ///
    /// Steps:
    /// - Focus the field; Up; read the value; Page Up; read the value. Write decimal.MinValue; Down; read the value; Page Down; read
    ///   the value.
    ///
    /// Expected:
    /// - decimal.MaxValue twice; decimal.MinValue twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Decimal_StepsAtItsEnds_StopThere()
    {
        Signal<decimal?> value = Signal.Create<decimal?>(decimal.MaxValue);
        await using Scene scene = await Scene.StartAsync(() => NumberBox(value));

        _ = scene.App.Focus(scene.Field());
        var read = new List<decimal?>();
        foreach (Key key in new[] { Key.Up, Key.PageUp })
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            read.Add(value.Peek());
        }

        value.Set(decimal.MinValue);
        _ = scene.App.PumpAndSettle();
        foreach (Key key in new[] { Key.Down, Key.PageDown })
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            read.Add(value.Peek());
        }

        Assert.Equal([decimal.MaxValue, decimal.MaxValue, decimal.MinValue, decimal.MinValue], read);
    }

    private static void ReplaceText(Scene scene, string text)
    {
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Back);
        if (text.Length > 0)
        {
            _ = scene.App.Keyboard.Type(text);
        }
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly StrongBox<int> _enters;
        private readonly StrongBox<int> _escapes;

        private Scene(HeadlessApp app, Element before, Element after, StrongBox<int> enters, StrongBox<int> escapes) =>
            (App, Before, After, _enters, _escapes) = (app, before, after, enters, escapes);

        public HeadlessApp App { get; }

        public Element Before { get; }

        public Element After { get; }

        // The Enter and the Esc keys that reached the column around the box.
        public int Enters => _enters.Value;

        public int Escapes => _escapes.Value;

        public static async Task<Scene> StartAsync(Func<Element> box)
        {
            Element before = default;
            Element after = default;
            var enters = new StrongBox<int>();
            var escapes = new StrongBox<int>();
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    before = Box().Width(20).Height(20).Focusable();
                    Element made = box();
                    after = Box().Width(20).Height(20).Focusable();
                    return Column(before, made, after)
                        .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) =>
                        {
                            if (e.Key == Key.Escape)
                            {
                                escapes.Value++;
                            }
                        })
                        .OnAction<TextActions.Submit>((in ActionEvent<TextActions.Submit> e) => enters.Value++);
                },
                new HeadlessOptions
                {
                    SupportedLocales = [CldrLocales.En],
                    Width = 900,
                    Height = 700,
                }
            );
            _ = app.PumpAndSettle();
            return new Scene(app, before, after, enters, escapes);
        }

        // The number boxes' fields in the order of the tree.
        public Element Field(int index = 0) => App.FindByRole(SemanticsRole.SpinButton)[index];

        public string? Text(int index = 0) => App.AccessibilityOf(Field(index)).Value;

        public string? Problem(int index = 0) => App.AccessibilityOf(Field(index)).Description;

        public SemanticsStates States(int index = 0) =>
            App.AccessibilityOf(Field(index)).States & (SemanticsStates.Invalid | SemanticsStates.Required);

        public bool Focused(Element element) => App.Tree.MainWindow.Focus.Focused == element.Node;

        public bool Disabled(Element element) => (App.Tree.Nodes.GetRef(element.Node).Pseudo & PseudoState.Disabled) != 0;

        public void Wheel(float delta)
        {
            (int x, int y) = App.CenterOf(Field());
            App.Input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    App.Time.Elapsed,
                    PointerType.Mouse,
                    new Vector2(0, delta)
                )
            );
            _ = App.PumpAndSettle();
        }

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
