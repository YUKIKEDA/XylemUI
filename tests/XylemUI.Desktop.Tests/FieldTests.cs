using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The form frame (row B9's first implementation PR, design §13.1, "文字の入力の組", "フォームの枠"): the field's relations and states,
// the order of the message it shows, the required value, when a validation runs, the form, the reset, and the parts its layout gets.
// The labels and the messages are text, which needs HarfBuzz (Windows only until rows P04 and P06), so these tests are here, not in
// XylemUI.Primitives.Tests, which CI runs on Linux and macOS.
public sealed class FieldTests
{
    /// <summary>
    /// The field relates the control to its label and describes it with a message that is not an error, then the help; an error is
    /// the control's error message alone and makes it invalid, and a later message that is not an error describes it again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field labelled "Name" around a text field, with the help "Help" and the app's message, a warning "Weak".
    ///
    /// Steps:
    /// - Read the text field. Set the message to an error "Bad", read it; to a success "Good", read it; to none, read it.
    ///
    /// Expected:
    /// - Labelled by the label; described by the message, then the help; no error message; not invalid.
    /// - With the error: described by the help alone; the error message is the message's node; invalid; the description starts "Bad".
    /// - With the success: as the warning. With none: described by the help alone, no error message, not invalid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Relations_DescribeBeforeTheHelp_AndAnErrorIsTheErrorMessageAlone()
    {
        var message = Signal.Create<FieldMessage?>(new FieldMessage(FieldMessageKind.Warning, "Weak"));
        FieldParts parts = default;
        Element control = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Field(
                Elements.Text("Name"),
                () => control = TextField(Signal.Create(string.Empty)),
                new FieldOptions
                {
                    Help = Elements.Text("Help"),
                    Message = message,
                    Layout = p => Stack(parts = p),
                }
            )
        );
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo warning = app.AccessibilityOf(control);
        message.Set(new FieldMessage(FieldMessageKind.Error, "Bad"));
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo error = app.AccessibilityOf(control);
        message.Set(new FieldMessage(FieldMessageKind.Success, "Good"));
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo success = app.AccessibilityOf(control);
        message.Set(null);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo none = app.AccessibilityOf(control);

        Element messageNode = parts.Message!.Value;
        Element help = parts.Help!.Value;
        Assert.Equal([parts.Label!.Value], warning.LabelledBy);
        Assert.Equal([messageNode, help], warning.DescribedBy);
        Assert.True(warning.ErrorMessage.IsNone);
        Assert.False(warning.States.HasFlag(SemanticsStates.Invalid));
        Assert.Equal([help], error.DescribedBy);
        Assert.Equal(messageNode, error.ErrorMessage);
        Assert.True(error.States.HasFlag(SemanticsStates.Invalid));
        Assert.StartsWith("Bad", error.Description, StringComparison.Ordinal);
        Assert.Equal([messageNode, help], success.DescribedBy);
        Assert.True(success.ErrorMessage.IsNone);
        Assert.False(success.States.HasFlag(SemanticsStates.Invalid));
        Assert.Equal([help], none.DescribedBy);
        Assert.True(none.ErrorMessage.IsNone);
        Assert.False(none.States.HasFlag(SemanticsStates.Invalid));
    }

    /// <summary>
    /// A part that attaches its node gets the field's relations and states in place of the control's node; a field with no label
    /// relates no label, and its parts hold none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A required field labelled "Name" whose control is a row of a box and a focusable box that a part attaches, with an error
    ///   message. A second field with no label around a text field.
    ///
    /// Steps:
    /// - Read the attached box, the row, and the second text field.
    ///
    /// Expected:
    /// - The attached box: labelled by the label, Required and Invalid, with the error message. The row: no relation, no state.
    /// - The second field's parts: no label; its text field labelled by nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Attach_RelatesTheAttachedNode_AndNoLabelRelatesNone()
    {
        Element row = default;
        Element inner = default;
        Element bare = default;
        FieldParts unlabelled = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Field(
                    Elements.Text("Name"),
                    () =>
                    {
                        inner = Box().Width(10).Height(10).Focusable();
                        FieldContext.Current.Use()!.Attach(inner);
                        return row = Row(Box().Width(10).Height(10), inner);
                    },
                    new FieldOptions { Required = true, Message = Signal.Create<FieldMessage?>(new FieldMessage(FieldMessageKind.Error, "Bad")) }
                ),
                Field(default, () => bare = TextField(Signal.Create(string.Empty)), new FieldOptions { Layout = p => Stack(unlabelled = p) })
            )
        );
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo attached = app.AccessibilityOf(inner);
        Assert.Single(attached.LabelledBy);
        Assert.Equal(SemanticsStates.Required | SemanticsStates.Invalid, attached.States & (SemanticsStates.Required | SemanticsStates.Invalid));
        Assert.False(attached.ErrorMessage.IsNone);
        Assert.False(app.Tree.AccessibilityRelationsOf(row.Node) is not null);
        Assert.Equal(SemanticsStates.None, app.Tree.AddedAccessibilityStatesOf(row.Node));
        Assert.Null(unlabelled.Label);
        Assert.Empty(app.AccessibilityOf(bare).LabelledBy);
    }

    /// <summary>
    /// A part attaches one node to a field, while the field's control is made, and reports its errors then too; a validation is given
    /// to one field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Five fields, each made in a root function that records what it throws.
    ///
    /// Steps:
    /// - A part attaches twice. Two parts attach once each. A part keeps the context and attaches after the field is made. A part
    ///   keeps it and reports an error after. One validation is given to two fields.
    ///
    /// Expected:
    /// - Each throws <see cref="InvalidOperationException"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Attach_Twice_AfterTheField_OrASharedValidation_Throws()
    {
        var thrown = new List<Exception?>();
        FieldContext? kept = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thrown.Add(Record.Exception(() => Field(default, () =>
                    {
                        Element a = Box().Focusable();
                        FieldContext.Current.Use()!.Attach(a);
                        FieldContext.Current.Use()!.Attach(a);
                        return a;
                    })));
            thrown.Add(Record.Exception(() => Field(default, () =>
                    {
                        Element a = Box().Focusable();
                        Element b = Box().Focusable();
                        FieldContext.Current.Use()!.Attach(a);
                        FieldContext.Current.Use()!.Attach(b);
                        return Row(a, b);
                    })));
            Element made = Field(default, () =>
            {
                kept = FieldContext.Current.Use();
                return Box().Focusable();
            });
            thrown.Add(Record.Exception(() => kept!.Attach(made)));
            thrown.Add(Record.Exception(() => kept!.ReportProblem(Signal.Create<string?>(null))));
            var validation = new FieldValidation<string>(Signal.Create(string.Empty), _ => null);
            Element first = Field(default, () => Box(), new FieldOptions { Validation = validation });
            thrown.Add(Record.Exception(() => Field(default, () => Box(), new FieldOptions { Validation = validation })));
            return Column(made, first);
        });

        Assert.Equal(5, thrown.Count);
        Assert.All(thrown, e => Assert.IsType<InvalidOperationException>(e));
    }

    /// <summary>
    /// The field shows the first error a part reports, in the order the parts reported them, before the validation's error, before
    /// the app's error, and the kind of what it shows is the parts' message kind; a message that is not an error shows without one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field whose control reports two errors "P1" and "P2", with a validation whose rule says "Rule" for "bad", and the app's
    ///   error "App".
    ///
    /// Steps:
    /// - With all four, read the message's text and kind. Clear "P1"; read. Clear "P2"; read. Validate "good"; read. Set the app's
    ///   message to a warning "Note"; read.
    ///
    /// Expected:
    /// - "P1", Error; "P2", Error; "Rule", Error; "App", Error; "Note", Warning.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Message_PartErrorsFirst_InTheirOrder_ThenTheRule_ThenTheApps()
    {
        var p1 = Signal.Create<string?>("P1");
        var p2 = Signal.Create<string?>("P2");
        var value = Signal.Create("bad");
        var validation = new FieldValidation<string>(value, v => v == "bad" ? "Rule" : null);
        var message = Signal.Create<FieldMessage?>(new FieldMessage(FieldMessageKind.Error, "App"));
        FieldParts parts = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Field(
                Elements.Text("Name"),
                () =>
                {
                    FieldContext context = FieldContext.Current.Use()!;
                    context.ReportProblem(p1);
                    context.ReportProblem(p2);
                    return Box().Focusable();
                },
                new FieldOptions
                {
                    Validation = validation,
                    Message = message,
                    Layout = p => Stack(parts = p),
                }
            )
        );
        _ = validation.Validate();
        var seen = new List<(string?, FieldMessageKind)>();
        void Read()
        {
            _ = app.PumpAndSettle();
            seen.Add((app.AccessibilityOf(parts.Message!.Value).Name, parts.MessageKind.Get()));
        }

        Read();
        p1.Set(null);
        Read();
        p2.Set(null);
        Read();
        value.Set("good");
        Read();
        message.Set(new FieldMessage(FieldMessageKind.Warning, "Note"));
        Read();

        Assert.Equal(
            [
                ("P1", FieldMessageKind.Error),
                ("P2", FieldMessageKind.Error),
                ("Rule", FieldMessageKind.Error),
                ("App", FieldMessageKind.Error),
                ("Note", FieldMessageKind.Warning),
            ],
            seen
        );
    }

    /// <summary>
    /// A required field marks its node Required and tells the parts; its validation finds an empty value (null or a string of length
    /// 0) an error of the locale's strings without calling the rule, and gives a string of spaces to the rule. A field that does not
    /// need a value gives an empty value to the rule.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A required field over a value of "" whose rule counts its calls and says "Rule" for "  "; a required field over a value of
    ///   null; a field that does not need a value over "", whose rule says "Empty" for "". English, then Japanese strings.
    ///
    /// Steps:
    /// - Read the first field's node and what its part read. Validate the three; read the errors and the calls. Set the first value to
    ///   "  ", which runs its validation again after its error. Switch the window to Japanese; validate the second.
    ///
    /// Expected:
    /// - Required on the node; the part read true. "This field is required." twice, no call of the rule; "Empty". Then "Rule" with one
    ///   call. In Japanese: "この項目は必須です。".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Required_MarksTheNode_AndAnEmptyValueIsTheLocalesError()
    {
        var first = Signal.Create(string.Empty);
        int calls = 0;
        var a = new FieldValidation<string>(first, v =>
        {
            calls++;
            return v == "  " ? "Rule" : null;
        });
        var b = new FieldValidation<string?>(Signal.Create<string?>(null), _ => "Never");
        var c = new FieldValidation<string>(Signal.Create(string.Empty), v => v.Length == 0 ? "Empty" : null);
        bool partRead = false;
        Element control = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Field(
                        default,
                        () =>
                        {
                            partRead = FieldContext.Current.Use()!.Required;
                            return control = Box().Focusable();
                        },
                        new FieldOptions { Required = true, Validation = a }
                    ),
                    Field(default, () => Box(), new FieldOptions { Required = true, Validation = b }),
                    Field(default, () => Box(), new FieldOptions { Validation = c })
                ),
            new HeadlessOptions { SupportedLocales = [CldrLocales.En, CldrLocales.Ja], SystemLocales = ["en"] }
        );

        bool required = app.AccessibilityOf(control).States.HasFlag(SemanticsStates.Required);
        (bool, bool, bool) passed = (a.Validate(), b.Validate(), c.Validate());
        (string?, string?, string?, int) errors = (a.Error.Get(), b.Error.Get(), c.Error.Get(), calls);
        first.Set("  ");
        (string?, int) spaces = (a.Error.Get(), calls);
        app.SetSystemLocales(["ja"]);
        _ = app.PumpAndSettle();
        _ = b.Validate();
        _ = app.PumpAndSettle();

        Assert.True(required);
        Assert.True(partRead);
        Assert.Equal((false, false, false), passed);
        Assert.Equal(("This field is required.", "This field is required.", "Empty", 0), errors);
        Assert.Equal(("Rule", 1), spaces);
        Assert.Equal("この項目は必須です。", b.Error.Get());
    }

    /// <summary>
    /// By default a validation runs when sent: a change does not run it until a validation finds an error, and each change after
    /// that runs it; a validation that passes leaves the changes alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with no form over "", whose rule says "Short" below 3 characters; a second like it over "abcd".
    ///
    /// Steps:
    /// - Set the first to "a"; read the error. Validate; read. Set "abc"; read. Set "ab"; read. Validate the second, set it to "a",
    ///   read its error.
    ///
    /// Expected:
    /// - null; "Short"; null; "Short". The second: null.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OnSubmit_RunsAtEachChange_OnlyAfterAnError()
    {
        var value = Signal.Create(string.Empty);
        var other = Signal.Create("abcd");
        FieldValidation<string> a = Short(value);
        FieldValidation<string> b = Short(other);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Field(default, () => Box(), new FieldOptions { Validation = a }), Field(default, () => Box(), new FieldOptions { Validation = b }))
        );

        var seen = new List<string?>();
        value.Set("a");
        seen.Add(a.Error.Get());
        _ = a.Validate();
        seen.Add(a.Error.Get());
        value.Set("abc");
        seen.Add(a.Error.Get());
        value.Set("ab");
        seen.Add(a.Error.Get());
        _ = b.Validate();
        other.Set("a");
        _ = app.PumpAndSettle();

        Assert.Equal([null, "Short", null, "Short"], seen);
        Assert.Null(b.Error.Get());
    }

    /// <summary>
    /// A validation of <see cref="ValidationTiming.OnChange"/> runs at each change and not when made; the form's timing is the default
    /// of its fields' validations, and a validation's own timing wins over it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A form of <see cref="ValidationTiming.OnChange"/> with two fields over "": one whose validation gives no timing, one whose
    ///   validation gives <see cref="ValidationTiming.OnSubmit"/>. Each rule says "Short" below 3 characters.
    ///
    /// Steps:
    /// - Read both errors. Set both values to "a"; read both.
    ///
    /// Expected:
    /// - null and null; then "Short" and null.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OnChange_RunsAtEachChange_AndTheValidationsTimingWins()
    {
        var x = Signal.Create(string.Empty);
        var y = Signal.Create(string.Empty);
        FieldValidation<string> a = Short(x);
        FieldValidation<string> b = Short(y, ValidationTiming.OnSubmit);
        var form = new FormState(ValidationTiming.OnChange);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Form(form, () =>
                Column(
                    Field(default, () => Box(), new FieldOptions { Validation = a }),
                    Field(default, () => Box(), new FieldOptions { Validation = b })
                )
            )
        );

        (string?, string?) made = (a.Error.Get(), b.Error.Get());
        x.Set("a");
        y.Set("a");
        _ = app.PumpAndSettle();

        Assert.Equal((null, null), made);
        Assert.Equal(("Short", null), (a.Error.Get(), b.Error.Get()));
    }

    /// <summary>
    /// A validation of <see cref="ValidationTiming.OnBlur"/> runs when the focus leaves the node the field relates to, not when it
    /// moves inside it, and at each change after it ran so (the first implementation's question 4).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of <see cref="ValidationTiming.OnBlur"/> over "" whose control is a row of two focusable boxes, with a focusable box
    ///   after the field. The rule says "Short" below 3 characters and passes from 3.
    ///
    /// Steps:
    /// - Focus the first box; set "a"; read the error. Focus the second box; read. Focus the box after; read. Set "abc"; read.
    /// - Reset the validation (back to "", no error). Focus the first box; set "abc"; focus the box after; read. Set "a"; read.
    ///
    /// Expected:
    /// - null; null; "Short"; null.
    /// - null after the blur that passed; "Short" at the change after it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OnBlur_RunsWhenTheFocusLeaves_ThenAtEachChange()
    {
        var value = Signal.Create(string.Empty);
        FieldValidation<string> validation = Short(value, ValidationTiming.OnBlur);
        Element one = default;
        Element two = default;
        Element after = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Field(
                    default,
                    () => Row(one = Box().Width(10).Height(10).Focusable(), two = Box().Width(10).Height(10).Focusable()),
                    new FieldOptions { Validation = validation }
                ),
                after = Box().Width(10).Height(10).Focusable()
            )
        );

        var seen = new List<string?>();
        _ = app.Focus(one);
        _ = app.PumpAndSettle();
        value.Set("a");
        seen.Add(validation.Error.Get());
        _ = app.Focus(two);
        _ = app.PumpAndSettle();
        seen.Add(validation.Error.Get());
        _ = app.Focus(after);
        _ = app.PumpAndSettle();
        seen.Add(validation.Error.Get());
        value.Set("abc");
        seen.Add(validation.Error.Get());
        validation.Reset();
        _ = app.Focus(one);
        _ = app.PumpAndSettle();
        value.Set("abc");
        _ = app.Focus(after);
        _ = app.PumpAndSettle();
        seen.Add(validation.Error.Get());
        value.Set("a");
        seen.Add(validation.Error.Get());
        _ = app.PumpAndSettle();

        Assert.Equal([null, null, "Short", null, null, "Short"], seen);
    }

    /// <summary>
    /// <see cref="FormState.Validate"/> runs every field in the order of the tree, a field with no validation and an error of a part
    /// included, returns false, and moves the focus to the node of the first field with an error; with none, it returns true.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A form whose column holds, in this order, a field "c" over "abcd" (passes), a field "b" over "a", a field with no validation
    ///   whose part reports "Unreadable", and a field "a" over "a"; "a" is made before "b" and "b" before the others, so they register
    ///   out of the tree's order. Each rule says "Short" below 3 characters. Each control is a focusable box.
    ///
    /// Steps:
    /// - Validate; read the result, the errors, and the focus. Set "a" and "b" to "abc"; validate; read the result and the focus. Clear
    ///   the part's error; validate; read the result.
    ///
    /// Expected:
    /// - false; "a" and "b" "Short", "c" null; the focus on "b"'s box. Then false, the focus on the part's box. Then true.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FormValidate_RunsAllInTreeOrder_AndFocusesTheFirstError()
    {
        var va = Signal.Create("a");
        var vb = Signal.Create("a");
        FieldValidation<string> a = Short(va);
        FieldValidation<string> b = Short(vb);
        FieldValidation<string> c = Short(Signal.Create("abcd"));
        var problem = Signal.Create<string?>("Unreadable");
        var form = new FormState();
        Element boxA = default;
        Element boxB = default;
        Element boxPart = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Form(form, () =>
            {
                Element fieldA = Field(default, () => boxA = Box().Width(10).Height(10).Focusable(), new FieldOptions { Validation = a });
                Element fieldB = Field(default, () => boxB = Box().Width(10).Height(10).Focusable(), new FieldOptions { Validation = b });
                Element fieldC = Field(default, () => Box().Width(10).Height(10).Focusable(), new FieldOptions { Validation = c });
                Element part = Field(default, () =>
                {
                    FieldContext.Current.Use()!.ReportProblem(problem);
                    return boxPart = Box().Width(10).Height(10).Focusable();
                });
                return Column(fieldC, fieldB, part, fieldA);
            }));

        bool first = form.Validate();
        _ = app.PumpAndSettle();
        (string?, string?, string?) errors = (a.Error.Get(), b.Error.Get(), c.Error.Get());
        NodeHandle focusFirst = app.Tree.MainWindow.Focus.Focused;
        va.Set("abc");
        vb.Set("abc");
        bool second = form.Validate();
        _ = app.PumpAndSettle();
        NodeHandle focusSecond = app.Tree.MainWindow.Focus.Focused;
        problem.Set(null);
        bool third = form.Validate();
        _ = app.PumpAndSettle();

        Assert.False(first);
        Assert.Equal(("Short", "Short", null), errors);
        Assert.Equal(boxB.Node, focusFirst);
        Assert.False(second);
        Assert.Equal(boxPart.Node, focusSecond);
        Assert.True(third);
        Assert.NotEqual(boxA.Node, focusSecond);
    }

    /// <summary>
    /// A field registers with the nearest form only, and leaves it when it is disposed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An outer form with a field over "" whose rule says "Outer" and that a signal shows, and an inner form with a field whose rule
    ///   says "Inner". Both rules fail.
    ///
    /// Steps:
    /// - Validate the inner form; read the outer field's error. Validate the outer form; read the inner field's error after clearing it.
    ///   Hide the outer field; clear its error; validate the outer form.
    ///
    /// Expected:
    /// - false and null; false and null; true and null.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NestedForms_FieldsRegisterWithTheNearest_AndLeaveWhenDisposed()
    {
        var outerShown = Signal.Create(true);
        var outerValidation = new FieldValidation<string>(Signal.Create(string.Empty), _ => "Outer");
        var innerValidation = new FieldValidation<string>(Signal.Create(string.Empty), _ => "Inner");
        var outer = new FormState();
        var inner = new FormState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Form(outer, () =>
                Column(
                    Show(outerShown, () => Field(default, () => Box(), new FieldOptions { Validation = outerValidation })),
                    Form(inner, () => Field(default, () => Box(), new FieldOptions { Validation = innerValidation }))
                )
            )
        );

        bool innerResult = inner.Validate();
        string? outerAfterInner = outerValidation.Error.Get();
        innerValidation.Reset();
        bool outerResult = outer.Validate();
        string? innerAfterOuter = innerValidation.Error.Get();
        outerShown.Set(false);
        _ = app.PumpAndSettle();
        outerValidation.Reset();
        bool afterHide = outer.Validate();
        _ = app.PumpAndSettle();

        Assert.Equal((false, (string?)null), (innerResult, outerAfterInner));
        Assert.Equal((false, (string?)null), (outerResult, innerAfterOuter));
        Assert.True(afterHide);
    }

    /// <summary>
    /// Outside a form, Enter in a text field inside the field runs the validation and then calls the field's handler whatever it found
    /// (the first implementation's question 3); inside a form, Enter runs no validation. <see cref="FieldValidation.Validate"/> is
    /// false while a part shows an error, though the rule passes (question 6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Outside a form: a field over a text field of "a" whose rule says "Short" below 3 characters, whose OnSubmit records the error
    ///   then. Inside a form: the same with a second validation. A third field with no form whose part reports "Unreadable" and whose
    ///   rule passes.
    ///
    /// Steps:
    /// - Focus the first text field; press Enter. Focus the second; press Enter. Validate the third.
    ///
    /// Expected:
    /// - OnSubmit called once, with "Short" already there. The second OnSubmit called once, its error null. The third: false, its own
    ///   error null.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Enter_OutsideAForm_ValidatesThenSubmits_AndPartErrorsFailValidate()
    {
        var outside = Short(Signal.Create("a"));
        var text = Signal.Create("a");
        var insideValue = Signal.Create("a");
        var inside = Short(insideValue);
        var partOnly = new FieldValidation<string>(Signal.Create("x"), _ => null);
        var submitted = new List<string?>();
        var insideSubmitted = new List<string?>();
        Element first = default;
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Field(
                    default,
                    () => first = TextField(text, new TextFieldOptions { OnSubmit = _ => submitted.Add(outside.Error.Get()) }),
                    new FieldOptions { Validation = outside }
                ),
                Form(new FormState(), () =>
                    Field(
                        default,
                        () => second = TextField(insideValue, new TextFieldOptions { OnSubmit = _ => insideSubmitted.Add(inside.Error.Get()) }),
                        new FieldOptions { Validation = inside }
                    )
                ),
                Field(
                    default,
                    () =>
                    {
                        FieldContext.Current.Use()!.ReportProblem(Signal.Create<string?>("Unreadable"));
                        return Box();
                    },
                    new FieldOptions { Validation = partOnly }
                )
            )
        );

        _ = app.Focus(first);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.Focus(second);
        _ = app.Keyboard.Press(Key.Enter);
        bool partPassed = partOnly.Validate();
        _ = app.PumpAndSettle();

        Assert.Equal(["Short"], submitted);
        Assert.Equal([null], insideSubmitted);
        Assert.False(partPassed);
        Assert.Null(partOnly.Error.Get());
    }

    /// <summary>
    /// <see cref="FieldValidation.Reset"/> writes the value it was made with, takes away the error, and stops the validation at each
    /// change; its own write runs no validation of <see cref="ValidationTiming.OnChange"/>. <see cref="FormState.Reset"/> resets every
    /// field, and <see cref="FormState.ClearErrors"/> clears them with the values kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A form with a field "a" made over "a" (Short below 3 characters) and a field "b" of <see cref="ValidationTiming.OnChange"/>
    ///   made over "" (Short below 3 characters).
    ///
    /// Steps:
    /// - Validate the form; set "a" to "ab"; read its error. Reset "a"; read its value and error; set it to "x"; read its error.
    /// - Set "b" to "abcd", then reset it in a batch, as a click's handler does, so that its write's effects run after the reset; read
    ///   its value and error.
    /// - Validate the form, set both to "q", clear the errors; read the values and errors; set "a" to "qq"; read its error.
    /// - Reset the form in a batch; read the values and errors.
    /// - Set "b" to "abcd" (no error); then, in one batch, reset it (a write back to "") and set it to "x"; read its error.
    ///
    /// Expected:
    /// - "Short"; "a" and null; null.
    /// - "" and null.
    /// - "q", "q", null, null; null.
    /// - "a", "", null, null.
    /// - "Short": the write after the reset is a change, and "b" runs its validation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Reset_WritesTheFirstValue_AndClearErrorsKeepsTheValues()
    {
        var x = Signal.Create("a");
        var y = Signal.Create(string.Empty);
        FieldValidation<string> a = Short(x);
        FieldValidation<string> b = Short(y, ValidationTiming.OnChange);
        var form = new FormState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Form(form, () =>
                Column(
                    Field(default, () => Box(), new FieldOptions { Validation = a }),
                    Field(default, () => Box(), new FieldOptions { Validation = b })
                )
            )
        );

        _ = form.Validate();
        x.Set("ab");
        string? touched = a.Error.Get();
        a.Reset();
        (string, string?) reset = (x.Get(), a.Error.Get());
        x.Set("x");
        string? afterReset = a.Error.Get();
        y.Set("abcd");
        ReactiveRuntime.Batch(b.Reset);
        (string, string?) resetOnChange = (y.Get(), b.Error.Get());
        _ = form.Validate();
        x.Set("q");
        y.Set("q");
        form.ClearErrors();
        (string, string, string?, string?) cleared = (x.Get(), y.Get(), a.Error.Get(), b.Error.Get());
        x.Set("qq");
        string? afterClear = a.Error.Get();
        ReactiveRuntime.Batch(form.Reset);
        (string, string, string?, string?) formReset = (x.Get(), y.Get(), a.Error.Get(), b.Error.Get());
        y.Set("abcd");
        ReactiveRuntime.Batch(() =>
        {
            b.Reset();
            y.Set("x");
        });
        string? resetThenWrite = b.Error.Get();
        _ = app.PumpAndSettle();

        Assert.Equal("Short", touched);
        Assert.Equal(("a", (string?)null), reset);
        Assert.Null(afterReset);
        Assert.Equal((string.Empty, (string?)null), resetOnChange);
        Assert.Equal(("q", "q", (string?)null, (string?)null), cleared);
        Assert.Null(afterClear);
        Assert.Equal(("a", string.Empty, (string?)null, (string?)null), formReset);
        Assert.Equal("Short", resetThenWrite);
    }

    /// <summary>
    /// The field gives its layout the label, the control, the node of the message (a polite live region), the help, the kind of the
    /// message shown, and whether it needs a value; with no layout it stacks them in that order; a field that can show no message has
    /// no node of one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A required field with a label, a focusable box, a validation, and a help, laid out by default; a field with a label and a box only,
    ///   whose layout records its parts.
    ///
    /// Steps:
    /// - Read the first field's children , its message's live setting, and what describes the box. Read the second field's parts.
    ///
    /// Expected:
    /// - Four children: the label, the box, the message, the help; the message is Polite and, with no text, out of the layout; the
    ///   box, with no message shown, is described by the help alone. The second: no message, no help, not required, its kind None.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Parts_StackByDefault_AndTheMessageIsAPoliteLiveRegion()
    {
        Element label = default;
        Element control = default;
        Element help = default;
        Element field = default;
        FieldParts bare = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                field = Field(
                    label = Elements.Text("Name"),
                    () => control = Box().Width(10).Height(10).Focusable(),
                    new FieldOptions
                    {
                        Required = true,
                        Help = help = Elements.Text("Help"),
                        Validation = new FieldValidation<string>(Signal.Create(string.Empty), _ => null),
                    }
                ),
                Field(Elements.Text("Other"), () => Box().Width(10).Height(10), new FieldOptions { Layout = p => Stack(bare = p) })
            )
        );
        _ = app.PumpAndSettle();

        var children = new List<NodeHandle>();
        for (NodeHandle at = app.Tree.Nodes.GetRef(field.Node).FirstChild; !at.IsNone; at = app.Tree.Nodes.GetRef(at).NextSibling)
        {
            children.Add(at);
        }

        Assert.Equal(4, children.Count);
        Assert.Equal([help], app.AccessibilityOf(control).DescribedBy);
        Assert.Equal([label.Node, control.Node, help.Node], [children[0], children[1], children[3]]);
        Assert.Equal(SemanticsLive.Polite, app.Tree.AccessibilityInfoOf(children[2])?.Live);
        Assert.True(app.Tree.WrittenStyleOf(children[2]).Hidden);
        Assert.Null(bare.Message);
        Assert.Null(bare.Help);
        Assert.False(bare.Required);
        Assert.Equal(FieldMessageKind.None, bare.MessageKind.Get());
    }

    /// <summary>
    /// With no layout, the message keeps no line while the field shows none: the help follows the control, and the message takes its
    /// place between them while it shows (Issue #2410).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of a 10-high box, a validation whose rule fails on "bad", and a help, laid out by default; the value empty.
    ///
    /// Steps:
    /// - Read the help's y. Set the value "bad" and validate; read the help's y and the message's height. Set the value "good" and
    ///   validate; read the help's y.
    ///
    /// Expected:
    /// - The help at the box's bottom; lower by the message's height, which is more than 0; at the box's bottom again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Stacked_NoMessageShown_TakesNoLine()
    {
        Element control = default;
        Element help = default;
        var value = Signal.Create(string.Empty);
        var validation = new FieldValidation<string>(value, v => v == "bad" ? "Rule" : null);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Field(
                default,
                () => control = Box().Width(10).Height(10).Focusable(),
                new FieldOptions { Help = help = Elements.Text("Help"), Validation = validation }
            )
        );
        _ = app.PumpAndSettle();
        Rect BoxOf(Element element) => app.Tree.Nodes.GetRef(element.Node).Layout.Rect;

        float bottom = BoxOf(control).Y + BoxOf(control).Height;
        float before = BoxOf(help).Y;
        value.Set("bad");
        _ = validation.Validate();
        _ = app.PumpAndSettle();
        float shown = BoxOf(help).Y;
        float message = BoxOf(new Element(app.Tree, app.Tree.Nodes.GetRef(control.Node).NextSibling)).Height;
        value.Set("good");
        _ = validation.Validate();
        _ = app.PumpAndSettle();
        float after = BoxOf(help).Y;

        Assert.Equal(bottom, before);
        Assert.True(message > 0, $"{message} > 0");
        Assert.Equal(bottom + message, shown);
        Assert.Equal(bottom, after);
    }

    /// <summary>
    /// The methods of a form and of a validation throw off the UI thread, and the functions and constructors check their arguments.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A form and a validation made on the UI thread.
    ///
    /// Steps:
    /// - On a pool thread, call Validate, Reset, and ClearErrors of the form and Validate and Reset of the validation. On the UI thread,
    ///   pass null to each argument that takes a reference.
    ///
    /// Expected:
    /// - <see cref="InvalidOperationException"/> five times, before the rule runs; <see cref="ArgumentNullException"/> for each null.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Methods_OffTheUiThread_AndNullArguments_Throw()
    {
        var form = new FormState();
        int calls = 0;
        var validation = new FieldValidation<string>(Signal.Create(string.Empty), _ =>
        {
            calls++;
            return null;
        });
        Exception?[] off = await Task.Run(() =>
            new[]
            {
                Record.Exception(() => form.Validate()),
                Record.Exception(form.Reset),
                Record.Exception(form.ClearErrors),
                Record.Exception(() => validation.Validate()),
                Record.Exception(validation.Reset),
            }
        );
        var nulls = new List<Exception?>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            nulls.Add(Record.Exception(() => Field(default, null!)));
            nulls.Add(Record.Exception(() => Form(null!, () => Box())));
            nulls.Add(Record.Exception(() => Form(new FormState(), null!)));
            nulls.Add(Record.Exception(() => Field(default, () =>
                    {
                        FieldContext.Current.Use()!.ReportProblem(null!);
                        return Box();
                    })));
            return Box();
        });
        nulls.Add(Record.Exception(() => new FieldValidation<string>(null!, _ => null)));
        nulls.Add(Record.Exception(() => new FieldValidation<string>(Signal.Create(string.Empty), null!)));

        Assert.All(off, e => Assert.IsType<InvalidOperationException>(e));
        Assert.Equal(0, calls);
        Assert.All(nulls, e => Assert.IsType<ArgumentNullException>(e));
    }

    /// <summary>
    /// The signals a rule reads do not run the validation again: only a change of the value does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of <see cref="ValidationTiming.OnChange"/> over "a" whose rule reads a second signal and counts its calls.
    ///
    /// Steps:
    /// - Set the value to "b"; read the calls. Set the second signal; read the calls. Set the value to "c"; read the calls.
    ///
    /// Expected:
    /// - 1; 1; 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rule_TheSignalsItReads_DoNotRunItAgain()
    {
        var value = Signal.Create("a");
        var other = Signal.Create(0);
        int calls = 0;
        var validation = new FieldValidation<string>(
            value,
            _ =>
            {
                calls++;
                return other.Get() > 0 ? "Other" : null;
            },
            ValidationTiming.OnChange
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Field(default, () => Box(), new FieldOptions { Validation = validation }));

        value.Set("b");
        int afterValue = calls;
        other.Set(1);
        int afterOther = calls;
        value.Set("c");
        _ = app.PumpAndSettle();

        Assert.Equal((1, 1, 2), (afterValue, afterOther, calls));
    }

    /// <summary>
    /// A validation of <see cref="ValidationTiming.OnBlur"/> does not run when the window only stops being active, though the focused
    /// node gets a focus-out: the window keeps the node focused (PR #1231's question 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of <see cref="ValidationTiming.OnBlur"/> over "" around a focusable box, with a focusable box after it; the rule says
    ///   "Short" below 3 characters.
    ///
    /// Steps:
    /// - Focus the field's box; set "a". Make the window inactive; read the error. Make it active; read the error. Focus the box after;
    ///   read the error.
    ///
    /// Expected:
    /// - null; null; "Short".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OnBlur_TheWindowGoingInactive_RunsNoValidation()
    {
        var value = Signal.Create(string.Empty);
        FieldValidation<string> validation = Short(value, ValidationTiming.OnBlur);
        Element box = default;
        Element after = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Field(default, () => box = Box().Width(10).Height(10).Focusable(), new FieldOptions { Validation = validation }),
                after = Box().Width(10).Height(10).Focusable()
            )
        );

        _ = app.Focus(box);
        _ = app.PumpAndSettle();
        value.Set("a");
        app.SetActive(false);
        _ = app.PumpAndSettle();
        string? inactive = validation.Error.Get();
        app.SetActive(true);
        _ = app.PumpAndSettle();
        string? active = validation.Error.Get();
        _ = app.Focus(after);
        _ = app.PumpAndSettle();

        Assert.Equal((null, null, "Short"), (inactive, active, validation.Error.Get()));
    }

    /// <summary>
    /// A field that is disposed gives its validation back: a field made after it takes the validation, which then reads that field's
    /// part errors (PR #1231's question 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A validation whose rule passes, given to a field that a signal shows; when made again, the field's part reports "Unreadable".
    ///
    /// Steps:
    /// - Hide the field; show it again (a new field with the same validation); validate; read the result and the app's exceptions.
    ///
    /// Expected:
    /// - No exception; the field made twice; false, as the new field shows its part's error.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DisposedField_GivesItsValidationToTheNextField()
    {
        var shown = Signal.Create(true);
        int made = 0;
        var validation = new FieldValidation<string>(Signal.Create("x"), _ => null);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Show(shown, () =>
                Field(
                    default,
                    () =>
                    {
                        if (made++ > 0)
                        {
                            FieldContext.Current.Use()!.ReportProblem(Signal.Create<string?>("Unreadable"));
                        }

                        return Box();
                    },
                    new FieldOptions { Validation = validation }
                )
            )
        );

        shown.Set(false);
        _ = app.PumpAndSettle();
        shown.Set(true);
        _ = app.PumpAndSettle();
        bool passed = validation.Validate();
        _ = app.PumpAndSettle();

        Assert.Empty(app.TakeExceptions());
        Assert.Equal(2, made);
        Assert.False(passed);
    }

    /// <summary>
    /// <see cref="FormState.Validate"/> orders two fields of no common root, one in a popup, by the order they registered in (PR
    /// #1231's question 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A form holding a field "b" in a flyout open from the start, and a field "a" in the window's tree that a signal shows only
    ///   after the flyout opened, so that "b" registers first. Both rules fail. Each control is a focusable box.
    ///
    /// Steps:
    /// - Show "a"; validate; read the result and the focus.
    ///
    /// Expected:
    /// - false; the focus on "b"'s box, the field registered first.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FormValidate_FieldsOfNoCommonRoot_GoInTheOrderTheyRegistered()
    {
        var form = new FormState();
        var open = Signal.Create(true);
        var showA = Signal.Create(false);
        var a = new FieldValidation<string>(Signal.Create("x"), _ => "A");
        var b = new FieldValidation<string>(Signal.Create("x"), _ => "B");
        Element boxB = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Form(form, () =>
                Column(
                    Box()
                        .Width(10)
                        .Height(10)
                        .Flyout(open, () => Field(default, () => boxB = Box().Width(10).Height(10).Focusable(), new FieldOptions { Validation = b })),
                    Show(showA, () => Field(default, () => Box().Width(10).Height(10).Focusable(), new FieldOptions { Validation = a }))
                )
            )
        );
        _ = app.PumpAndSettle();
        bool opened = !boxB.IsNone;

        showA.Set(true);
        _ = app.PumpAndSettle();
        bool passed = form.Validate();
        _ = app.PumpAndSettle();

        Assert.True(opened);
        Assert.False(passed);
        Assert.Equal(boxB.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// An error that comes and goes changes no relation: the field's node keeps its message as its error message, the tree hands it on
    /// only while the node is invalid, and the map of the targets below each node is not made again (PR #1231's question 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field over "" whose rule says "Short" below 3 characters, validated once (so its validation runs at each change); the
    ///   accessibility tree made.
    ///
    /// Steps:
    /// - Set "abc" and "a" by turns, 10 times, settling after each; read the error message after each of the first two, and the maps
    ///   made and the targets kept after the second. Read the maps made and the targets kept again at the end.
    ///
    /// Expected:
    /// - The error message: none after "abc", the message's node after "a". The maps made and the targets kept do not change over the
    ///   last 8 changes.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Relate_AnErrorThatComesAndGoes_ChangesNoRelation()
    {
        var value = Signal.Create(string.Empty);
        FieldValidation<string> validation = Short(value);
        Element control = default;
        FieldParts parts = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Field(
                Elements.Text("Name"),
                () => control = Box().Width(10).Height(10).Focusable(),
                new FieldOptions { Validation = validation, Layout = p => Stack(parts = p) }
            )
        );
        _ = validation.Validate();
        _ = app.PumpAndSettle();
        _ = app.AccessibilityOf(control);
        AccessibilityTree tree = app.AccessibilityTree();
        var errors = new List<Element>();
        (int Maps, int Targets) before = default;
        for (int i = 0; i < 10; i++)
        {
            value.Set(i % 2 == 0 ? "abc" : "a");
            _ = app.PumpAndSettle();
            if (i < 2)
            {
                errors.Add(app.AccessibilityOf(control).ErrorMessage);
            }

            if (i == 1)
            {
                before = (tree.TargetMapsMade, tree.RelationTargetCount);
            }
        }

        Assert.Equal([default, parts.Message!.Value], errors);
        Assert.Equal(before, (tree.TargetMapsMade, tree.RelationTargetCount));
    }

    private static FieldValidation<string> Short(Signal<string> value, ValidationTiming? timing = null) =>
        new(value, v => v.Length < 3 ? "Short" : null, timing);

    // A layout that stacks the parts it is given, as the default does.
    private static Element Stack(FieldParts parts)
    {
        var children = new List<Element>();
        if (parts.Label is { } label)
        {
            children.Add(label);
        }

        children.Add(parts.Control);
        if (parts.Message is { } message)
        {
            children.Add(message);
        }

        if (parts.Help is { } help)
        {
            children.Add(help);
        }

        return Column([.. children]);
    }
}
