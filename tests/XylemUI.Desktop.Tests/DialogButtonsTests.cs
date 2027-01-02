using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The dialog's button row, its keys, its first focus, its title and description, its motions, its size, and the window's title
// bar behind it (row B7's first PR, design §13.1, "The dialog and flyout group"), over a headless window of 800 × 600. The buttons'
// labels are text, which needs HarfBuzz (Windows only until rows P04 and P06), so these tests are here, not in
// XylemUI.Primitives.Tests, which CI runs on Linux and macOS.
public sealed class DialogButtonsTests
{
    private static readonly DialogButtonsOptions WindowsOrder = new() { Order = DialogButtonOrder.Windows };

    /// <summary>
    /// The row puts the buttons in the order of their kinds that each <see cref="DialogButtonOrder"/> names, buttons of one kind
    /// side by side in the order given, and the platform's order on this host is Windows'.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Five buttons given as negative "N1", cancel "C", affirmative "A1", negative "N2", affirmative "A2".
    ///
    /// Steps:
    /// - Make a row of them for each of the five orders, and read the labels of the row's buttons from left to right (their x).
    ///
    /// Expected:
    /// - Windows and KDE: A1 A2 N1 N2 C. macOS and GNOME: C N1 N2 A1 A2. The platform's order on Windows: Windows'.
    /// </remarks>
    /// <param name="order">The order.</param>
    /// <param name="expected">The labels from left to right.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(DialogButtonOrder.Windows, "A1 A2 N1 N2 C")]
    [InlineData(DialogButtonOrder.Kde, "A1 A2 N1 N2 C")]
    [InlineData(DialogButtonOrder.MacOS, "C N1 N2 A1 A2")]
    [InlineData(DialogButtonOrder.Gnome, "C N1 N2 A1 A2")]
    [InlineData(DialogButtonOrder.Platform, "A1 A2 N1 N2 C")]
    public async Task DialogButtons_Order_PlacesTheKinds_AndKeepsTheOrderGivenInAKind(DialogButtonOrder order, string expected)
    {
        DialogButton<int>[] buttons =
        [
            new("N1", 0, DialogButtonKind.Negative),
            new("C", 1, DialogButtonKind.Cancel),
            new("A1", 2),
            new("N2", 3, DialogButtonKind.Negative),
            new("A2", 4),
        ];
        var made = new List<(string Label, Element Node)>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            DialogButtons(
                buttons,
                _ => { },
                new DialogButtonsOptions
                {
                    Order = order,
                    Button = (look, press) =>
                    {
                        Element button = Button(Box().Width(20).Height(10), press);
                        made.Add((look.Label, button));
                        return button;
                    },
                }
            )
        );
        _ = app.PumpAndSettle();

        string labels = string.Join(' ', made.OrderBy(b => app.AccessibilityOf(b.Node).Bounds.X).Select(b => b.Label));

        Assert.Equal(expected, labels);
    }

    /// <summary>
    /// A row refuses no button, two cancel buttons, and two default buttons, before it makes anything.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three lists: empty; two of the kind Cancel; two marked IsDefault.
    ///
    /// Steps:
    /// - Make a row of each, and ask a host to show each.
    ///
    /// Expected:
    /// - ArgumentException each time, and no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DialogButtons_BrokenRules_Throw()
    {
        DialogButton<int>[][] broken =
        [
            [],
            [new("a", 0, DialogButtonKind.Cancel), new("b", 1, DialogButtonKind.Cancel)],
            [new("a", 0) { IsDefault = true }, new("b", 1) { IsDefault = true }],
        ];
        var thrown = new List<Type>();
        DialogHost? host = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            host = Dialogs.Use();
            foreach (DialogButton<int>[] buttons in broken)
            {
                try
                {
                    _ = DialogButtons(buttons, _ => { });
                }
                catch (ArgumentException e)
                {
                    thrown.Add(e.GetType());
                }
            }

            return Box();
        });
        foreach (DialogButton<int>[] buttons in broken)
        {
            thrown.Add(
                Assert
                    .ThrowsAny<ArgumentException>(() =>
                    {
                        _ = host!.ShowAsync(new DialogRequest<int>("t", buttons));
                    })
                    .GetType()
            );
        }

        _ = app.PumpAndSettle();

        Assert.Equal(Enumerable.Repeat(typeof(ArgumentException), 6), thrown);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// Enter presses the default button from the dialog's body; a focused button that takes Enter, a push button or a repeat
    /// button, presses itself instead (A1);
    /// a single-line field with no submit leaves Enter to the default button; a field of many lines takes it for a new line; and a
    /// default button that is not enabled takes no Enter.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dialog of a focusable box, a single-line field, a field of many lines, a repeat button "More", and a row of OK
    ///   (affirmative, default, enabled by a signal) and Cancel, in Windows' order; the presses and the repeats are logged.
    ///
    /// Steps:
    /// - Focus each of the box, the single-line field, the field of many lines, the Cancel button, the OK button, and the repeat
    ///   button, and press Enter each time; then disable OK, focus the box, and press Enter.
    ///
    /// Expected:
    /// - The log: ok (box), ok (single line), nothing (many lines, whose text gained a line), cancel (Cancel focused), ok (OK
    ///   focused), more (the repeat button focused), and nothing once OK is disabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Enter_PressesTheDefault_UnlessTheFocusedNodeTakesIt()
    {
        var open = Signal.Create(true);
        var enabled = Signal.Create(true);
        var many = Signal.Create(string.Empty);
        var log = new List<string>();
        Element box = default;
        Element one = default;
        Element lines = default;
        Element more = default;
        var buttons = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Dialog(open, () =>
                Column(
                    box = Box().Width(40).Height(20).Focusable(),
                    one = TextField(Signal.Create(string.Empty)).Width(100),
                    lines = TextField(many, new TextFieldOptions { Multiline = true }).Width(100),
                    more = RepeatButton("More", () => log.Add("more")),
                    DialogButtons<string>(
                        [new("OK", "ok") { IsDefault = true, Enabled = enabled }, new("Cancel", "cancel", DialogButtonKind.Cancel)],
                        log.Add,
                        new DialogButtonsOptions
                        {
                            Order = DialogButtonOrder.Windows,
                            Button = (look, press) => buttons[look.Label] = Button(look.Label, press),
                        }
                    )
                )
            )
        );
        _ = app.PumpAndSettle();
        var steps = new List<string>();
        foreach (Element target in new[] { box, one, lines, buttons["Cancel"], buttons["OK"], more })
        {
            _ = app.Focus(target);
            _ = app.PumpAndSettle();
            _ = app.Keyboard.Press(Key.Enter);
            _ = app.PumpAndSettle();
            steps.Add(string.Join(',', log));
            log.Clear();
        }

        enabled.Set(false);
        _ = app.Focus(box);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        steps.Add(string.Join(',', log));

        Assert.Equal(["ok", "ok", string.Empty, "cancel", "ok", "more", string.Empty], steps);
        Assert.Equal("\n", many.Get().Replace("\r", string.Empty, StringComparison.Ordinal));
    }

    /// <summary>
    /// Esc presses the cancel button; with no cancel button, the only button; with several and no cancel button, nothing, and the
    /// dialog stays open; a disabled cancel button is not pressed and the dialog stays open; a dialog with no row closes as before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Five dialogs, opened one at a time: OK and Cancel; OK alone; Yes and No (negative); OK and a disabled Cancel; no row. The
    ///   presses are logged.
    ///
    /// Steps:
    /// - Open each, press Esc, settle, and read the log, the popups, and its signal.
    ///
    /// Expected:
    /// - cancel; ok; nothing, the dialog still open and its signal true; the same for the disabled cancel; nothing, no popup, and
    ///   its signal false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Esc_PressesTheCancel_OrTheOnlyButton_OrNothing()
    {
        var log = new List<string>();
        Signal<bool>[] open = [Signal.Create(false), Signal.Create(false), Signal.Create(false), Signal.Create(false), Signal.Create(false)];
        DialogButton<string>[][] rows =
        [
            [new("OK", "ok"), new("Cancel", "cancel", DialogButtonKind.Cancel)],
            [new("OK", "ok")],
            [new("Yes", "yes"), new("No", "no", DialogButtonKind.Negative)],
            [new("OK", "ok"), new("Cancel", "cancel", DialogButtonKind.Cancel) { Enabled = Signal.Create(false) }],
        ];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Dialog(open[0], () => DialogButtons(rows[0], log.Add)),
                Dialog(open[1], () => DialogButtons(rows[1], log.Add)),
                Dialog(open[2], () => DialogButtons(rows[2], log.Add)),
                Dialog(open[3], () => DialogButtons(rows[3], log.Add)),
                Dialog(open[4], () => Box().Width(10).Height(10))
            )
        );
        var seen = new List<(string Log, int Popups, bool Open)>();
        for (int i = 0; i < open.Length; i++)
        {
            open[i].Set(true);
            _ = app.PumpAndSettle();
            _ = app.Keyboard.Press(Key.Escape);
            _ = app.PumpAndSettle();
            seen.Add((string.Join(',', log), app.Popups.Count, open[i].Get()));
            log.Clear();
            open[i].Set(false);
            _ = app.PumpAndSettle();
        }

        Assert.Equal([("cancel", 1, true), ("ok", 1, true), (string.Empty, 1, true), (string.Empty, 1, true), (string.Empty, 0, false)], seen);
    }

    /// <summary>
    /// A press on the backdrop of a dialog that closes on it does not close it while the button Esc presses (its cancel button) is
    /// disabled, as Esc does not (PR #1107's question 2); once the button is enabled, it closes, and no button is pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open dialog with <see cref="DialogOptions.DismissOnBackdropPress"/>, of OK and a Cancel enabled by a signal that is false.
    ///   The presses are logged.
    ///
    /// Steps:
    /// - Click the backdrop at (5, 5) and settle; read the signal and the popups. Enable Cancel, click again, and settle.
    ///
    /// Expected:
    /// - Still open with one popup; then closed with no popup; the log empty.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BackdropPress_WhileTheCancelIsDisabled_KeepsTheDialogOpen()
    {
        var open = Signal.Create(true);
        var enabled = Signal.Create(false);
        var log = new List<string>();
        DialogButton<string>[] buttons = [new("OK", "ok"), new("Cancel", "cancel", DialogButtonKind.Cancel) { Enabled = enabled }];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Dialog(open, () => DialogButtons(buttons, log.Add), new DialogOptions { DismissOnBackdropPress = true })
        );
        _ = app.PumpAndSettle();
        app.Pointer.Click(5, 5);
        _ = app.PumpAndSettle();
        (bool Open, int Popups) kept = (open.Get(), app.Popups.Count);
        enabled.Set(true);
        _ = app.PumpAndSettle();
        app.Pointer.Click(5, 5);
        _ = app.PumpAndSettle();

        Assert.Equal((true, 1), kept);
        Assert.False(open.Get());
        Assert.Empty(app.Popups);
        Assert.Empty(log);
    }

    /// <summary>
    /// Of two rows in one dialog, the one made last takes the keys, and when it goes, the one made before takes them again; a row
    /// that a <c>Show</c> swaps in takes them at once (PR #1107's question 10).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Dialog 1: a row One, Cancel 1, and under a shown part a row Two, Cancel 2. Dialog 2: a <c>Show</c> of a row A, Cancel A, or
    ///   a row B, Cancel B. The presses are logged; a press does not close the dialog.
    ///
    /// Steps:
    /// - Open dialog 1, press Esc; hide the part with the second row, settle, press Esc; close dialog 1. Open dialog 2, press Esc;
    ///   swap the row, settle, press Tab (the swap took the focus with the old row) and Esc.
    ///
    /// Expected:
    /// - cancel-2, cancel-1, cancel-a, cancel-b.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rows_TheLastMadeTakesTheKeys_AndTheOneBeforeTakesThemBack()
    {
        var first = Signal.Create(false);
        var second = Signal.Create(false);
        var secondRow = Signal.Create(true);
        var rowA = Signal.Create(true);
        var log = new List<string>();
        Element Row(string name) =>
            DialogButtons<string>([new(name, name), new("Cancel " + name, "cancel-" + name, DialogButtonKind.Cancel)], log.Add);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Dialog(first, () => Column(Row("1"), Show(secondRow, () => Row("2")))),
                Dialog(second, () => Show(rowA, () => Row("a"), () => Row("b")))
            )
        );
        void Esc()
        {
            _ = app.Keyboard.Press(Key.Escape);
            _ = app.PumpAndSettle();
        }

        first.Set(true);
        _ = app.PumpAndSettle();
        Esc();
        secondRow.Set(false);
        _ = app.PumpAndSettle();
        Esc();
        first.Set(false);
        second.Set(true);
        _ = app.PumpAndSettle();
        Esc();
        rowA.Set(false);
        _ = app.PumpAndSettle();

        // The swap took the focus away with the old row's button; Tab brings it back into the dialog.
        _ = app.Keyboard.Press(Key.Tab);
        Esc();

        Assert.Equal(["cancel-2", "cancel-1", "cancel-a", "cancel-b"], log);
    }

    /// <summary>
    /// The first focus of a dialog with a row: the first node of the body that Tab stops at; with none, the default button; with no
    /// default, the first button shown; and a row with a destructive button puts it on the least harmful button, the cancel button,
    /// else the negative one, else one that destroys nothing, before the body.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Six dialogs, opened one at a time, in Windows' order: (1) a focusable box in the body and OK, Cancel; (2) OK, Cancel (OK
    ///   default); (3) No (negative), Cancel, no default; (4) a focusable box, Remove (destructive), Cancel; (5) Remove
    ///   (destructive), Keep (negative); (6) Remove (destructive, default), Keep (affirmative).
    ///
    /// Steps:
    /// - Open each, settle, and read the focused node.
    ///
    /// Expected:
    /// - (1) the box; (2) OK; (3) No, the first shown; (4) Cancel; (5) Keep; (6) Keep.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FirstFocus_Body_Default_First_AndTheLeastHarmfulWhenDestructive()
    {
        var made = new Dictionary<string, Element>();
        Element body1 = default;
        Element body4 = default;
        Signal<bool>[] open = [.. Enumerable.Range(0, 6).Select(_ => Signal.Create(false))];
        var options = new DialogButtonsOptions
        {
            Order = DialogButtonOrder.Windows,
            Button = (look, press) => made[look.Label] = Button(look.Label, press),
        };
        Element Row(params DialogButton<int>[] buttons) => DialogButtons(buttons, _ => { }, options);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Dialog(open[0], () =>
                    Column(body1 = Box().Width(10).Height(10).Focusable(), Row(new("OK", 0), new("Cancel", 1, DialogButtonKind.Cancel)))
                ),
                Dialog(open[1], () => Row(new("OK", 0) { IsDefault = true }, new("Cancel", 1, DialogButtonKind.Cancel))),
                Dialog(open[2], () => Row(new("Cancel", 1, DialogButtonKind.Cancel), new("No", 0, DialogButtonKind.Negative))),
                Dialog(open[3], () =>
                    Column(
                        body4 = Box().Width(10).Height(10).Focusable(),
                        Row(new("Remove", 0) { IsDestructive = true }, new("Cancel", 1, DialogButtonKind.Cancel))
                    )
                ),
                Dialog(open[4], () => Row(new("Remove", 0) { IsDestructive = true }, new("Keep", 1, DialogButtonKind.Negative))),
                Dialog(open[5], () => Row(new("Remove", 0) { IsDestructive = true, IsDefault = true }, new("Keep", 1)))
            )
        );
        var focused = new List<NodeHandle>();
        var expected = new List<NodeHandle>();
        string[] wanted = ["body", "OK", "No", "Cancel", "Keep", "Keep"];
        for (int i = 0; i < open.Length; i++)
        {
            open[i].Set(true);
            _ = app.PumpAndSettle();
            focused.Add(app.Tree.MainWindow.Focus.Focused);
            expected.Add(wanted[i] == "body" ? body1.Node : made[wanted[i]].Node);
            open[i].Set(false);
            _ = app.PumpAndSettle();
        }

        Assert.Equal(expected, focused);
        Assert.False(body4.Node.IsNone);
    }

    /// <summary>
    /// A dialog that destroys something never focuses the destructive button first: a least harmful button that cannot be pressed
    /// gives the place to the next, then to the body, and with none of them the dialog itself takes the focus, so that Esc and Tab
    /// work (Issue #1191).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three dialogs, opened one at a time, each with Remove (destructive): (1) Keep (negative), and Cancel, not enabled; (2) a
    ///   focusable box in the body, and Cancel, not enabled; (3) Cancel, not enabled, alone.
    ///
    /// Steps:
    /// - Open each, settle, and read the focused node; in the third, press Tab and read it again.
    ///
    /// Expected:
    /// - (1) Keep; (2) the box; (3) a node that is not Remove; after Tab, Remove.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FirstFocus_LeastHarmfulNotEnabled_PassesTheDestructive()
    {
        var made = new Dictionary<string, Element>();
        Element body = default;
        Signal<bool>[] open = [.. Enumerable.Range(0, 3).Select(_ => Signal.Create(false))];
        Signal<bool> off = Signal.Create(false);
        var options = new DialogButtonsOptions
        {
            Order = DialogButtonOrder.Windows,
            Button = (look, press) => made[look.Label] = Button(look.Label, press),
        };
        Element Row(params DialogButton<int>[] buttons) => DialogButtons(buttons, _ => { }, options);
        DialogButton<int> remove = new("Remove", 0) { IsDestructive = true };
        DialogButton<int> cancel = new("Cancel", 1, DialogButtonKind.Cancel) { Enabled = off };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Dialog(open[0], () => Row(remove, new("Keep", 2, DialogButtonKind.Negative), cancel)),
                Dialog(open[1], () => Column(body = Box().Width(10).Height(10).Focusable(), Row(remove, cancel))),
                Dialog(open[2], () => Row(remove, cancel))
            )
        );
        var focused = new List<NodeHandle>();
        var expected = new List<NodeHandle>();
        for (int i = 0; i < open.Length; i++)
        {
            open[i].Set(true);
            _ = app.PumpAndSettle();
            focused.Add(app.Tree.MainWindow.Focus.Focused);
            expected.Add(i == 0 ? made["Keep"].Node : body.Node);
            if (i < 2)
            {
                open[i].Set(false);
                _ = app.PumpAndSettle();
            }
        }

        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        Assert.Equal(expected[..2], focused[..2]);
        Assert.NotEqual(made["Remove"].Node, focused[2]);
        Assert.Equal(made["Remove"].Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A dialog is a modal dialog to assistive technology, or an alert dialog by its kind, named by its title and described by its
    /// description; with no title its name is the primitives' "Dialog" or "Alert"; the row has no role and its buttons are buttons.
    /// A title outside a dialog marks nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three dialogs, opened one at a time: (1) a title "Save changes?", a description "Your edits will be lost.", and a row;
    ///   (2) a row alone; (3) a row alone, of the kind Alert. A title outside any dialog.
    ///
    /// Steps:
    /// - Open each, settle, and read the surface found by its role.
    ///
    /// Expected:
    /// - (1) Dialog, Modal, named "Save changes?", described "Your edits will be lost.", labelled by the title and described by the
    ///   description; (2) Dialog named "Dialog"; (3) AlertDialog named "Alert". The row's box has no role; its button is a Button.
    ///   The title outside is its text, returned as it was, with no relation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_RoleModalNameAndDescription()
    {
        Signal<bool>[] open = [Signal.Create(false), Signal.Create(false), Signal.Create(false)];
        Element title = default;
        Element description = default;
        Element row = default;
        Element outside = default;
        Element outsideText = default;
        Element Ok() => DialogButtons<int>([new("OK", 0)], _ => { });
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                outside = DialogTitle(outsideText = Elements.Text("Outside")),
                Dialog(open[0], () =>
                    Column(
                        title = DialogTitle(Elements.Text("Save changes?")),
                        description = DialogDescription(Elements.Text("Your edits will be lost.")),
                        row = Ok()
                    )
                ),
                Dialog(open[1], Ok),
                Dialog(open[2], Ok, new DialogOptions { Kind = DialogKind.Alert })
            )
        );
        var read = new List<AccessibilityNodeInfo>();
        bool rowRead = true;
        int buttons = 0;
        for (int i = 0; i < open.Length; i++)
        {
            open[i].Set(true);
            _ = app.PumpAndSettle();
            SemanticsRole role = i == 2 ? SemanticsRole.AlertDialog : SemanticsRole.Dialog;
            read.Add(app.AccessibilityOf(Assert.Single(app.FindByRole(role))));
            if (i == 0)
            {
                rowRead = Record.Exception(() => app.AccessibilityOf(row)) is null;
                buttons = app.FindByRole(SemanticsRole.Button).Count;
            }

            open[i].Set(false);
            _ = app.PumpAndSettle();
        }

        Assert.Equal(SemanticsRole.Dialog, read[0].Role);
        Assert.Equal(SemanticsStates.Modal, read[0].States & SemanticsStates.Modal);
        Assert.Equal("Save changes?", read[0].Name);
        Assert.Equal("Your edits will be lost.", read[0].Description);
        Assert.Equal([title], read[0].LabelledBy);
        Assert.Equal([description], read[0].DescribedBy);
        Assert.Equal(("Dialog", SemanticsStates.Modal), (read[1].Name, read[1].States & SemanticsStates.Modal));
        Assert.Equal((SemanticsRole.AlertDialog, "Alert"), (read[2].Role, read[2].Name));
        Assert.Equal((false, 1), (rowRead, buttons));
        Assert.Equal(outsideText, outside);
        Assert.Empty(app.AccessibilityOf(outside).LabelledBy);
    }

    /// <summary>
    /// A flyout and a popconfirm are dialogs that are not modal, named by their title and described by their description; the
    /// popconfirm's buttons are the default presenter's text buttons (row B7's second PR, design §13.1, "a11y").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button "Open" with a closed flyout of a title "Share" and a description "Anyone with the link can see it.", and a button
    ///   "Delete" with a closed popconfirm of a title "Remove it?" and "Remove" (true, default) and "Cancel" (false, Cancel).
    ///
    /// Steps:
    /// - Open the flyout, settle, and read the node of role Dialog; close it. Open the popconfirm, settle, and read the node of role
    ///   Dialog and the buttons named "Remove" and "Cancel"; press Esc and settle.
    ///
    /// Expected:
    /// - The flyout: Dialog without Modal, named "Share", described "Anyone with the link can see it.", labelled by the title. The
    ///   popconfirm: Dialog without Modal, named "Remove it?"; its buttons are there, the default "Remove" focused (the title takes no focus, and nothing is destructive); Esc chooses
    ///   false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_FlyoutAndPopconfirm_AreNamedDialogsThatAreNotModal()
    {
        var flyout = Signal.Create(false);
        var popconfirm = Signal.Create(false);
        var chosen = new List<bool>();
        Element title = default;
        DialogButton<bool>[] buttons = [new("Remove", true) { IsDefault = true }, new("Cancel", false, DialogButtonKind.Cancel)];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Button("Open", () => flyout.Set(true))
                    .Flyout(flyout, () =>
                        Column(title = DialogTitle(Elements.Text("Share")), DialogDescription(Elements.Text("Anyone with the link can see it.")))
                    ),
                Button("Delete", () => popconfirm.Set(true))
                    .Popconfirm(popconfirm, () => DialogTitle(Elements.Text("Remove it?")), buttons, chosen.Add)
            )
        );

        flyout.Set(true);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo shown = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog)));
        flyout.Set(false);
        popconfirm.Set(true);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo asked = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog)));
        _ = Assert.Single(app.FindByRole(SemanticsRole.Button, "Cancel"));
        Element remove = Assert.Single(app.FindByRole(SemanticsRole.Button, "Remove"));
        bool defaultFocused = app.Tree.MainWindow.Focus.Focused == remove.Node;
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal((SemanticsRole.Dialog, SemanticsStates.None), (shown.Role, shown.States & SemanticsStates.Modal));
        Assert.Equal(("Share", "Anyone with the link can see it."), (shown.Name, shown.Description));
        Assert.Equal([title], shown.LabelledBy);
        Assert.Equal(("Remove it?", SemanticsStates.None), (asked.Name, asked.States & SemanticsStates.Modal));
        Assert.True(defaultFocused);
        Assert.Equal([false], chosen);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// Over a custom title bar, the dialog's backdrop leaves the bar's marks to the window, while the surface stops the point; and a
    /// press on the backdrop does not reach the nodes behind it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose title bar is the app's (<see cref="TitleBarKind.Custom"/>): an 800 × 32 box marked <see cref="WindowControlArea.Drag"/> that holds a 40 × 32 box marked
    ///   <see cref="WindowControlArea.Close"/> at the right; an open dialog with a margin of 24 whose content is a 200 × 100 box with
    ///   no handler, and a row.
    ///
    /// Steps:
    /// - Ask the window's control at (100, 10), (780, 10), the surface's center, and (100, 300) on the backdrop, as the OS's hit test
    ///   would.
    ///
    /// Expected:
    /// - Drag, Close, the client area (null), and the client area (null: the window's tree under it has no mark).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Backdrop_LeavesTheTitleBarToTheWindow_AndTheSurfaceStopsThePoint()
    {
        var open = Signal.Create(true);
        Element surface = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Row(Box().Width(760).Height(32), Box().Width(40).Height(32).WindowControlArea(WindowControlArea.Close))
                        .Width(800)
                        .Height(32)
                        .WindowControlArea(WindowControlArea.Drag),
                    Dialog(
                        open,
                        () => Column(surface = Box().Width(200).Height(100), DialogButtons<int>([new("OK", 0)], _ => { })),
                        new DialogOptions { Margin = 24 }
                    )
                ),
            new HeadlessOptions { TitleBar = TitleBarKind.Custom }
        );
        _ = app.PumpAndSettle();
        (int X, int Y) center = app.CenterOf(surface);

        WindowControlArea?[] areas =
        [
            app.WindowControlAt(100, 10),
            app.WindowControlAt(780, 10),
            app.WindowControlAt(center.X, center.Y),
            app.WindowControlAt(100, 300),
        ];

        Assert.Equal([WindowControlArea.Drag, WindowControlArea.Close, null, null], areas);
    }

    /// <summary>
    /// The surface is at most the window less the margin on each side, also when its content asks for more, and the backdrop fills
    /// the window around it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open dialog with a margin of 24 whose content is a box of 2,000 × 2,000.
    ///
    /// Steps:
    /// - Settle and read the dialog's bounds.
    ///
    /// Expected:
    /// - (24, 24, 752, 552).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Margin_LimitsTheSurfaceToTheWindow()
    {
        var open = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Dialog(open, () => Box().Width(2000).Height(2000), new DialogOptions { Margin = 24 })
        );
        _ = app.PumpAndSettle();

        Rect bounds = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog))).Bounds;

        Assert.Equal(new Rect(24, 24, 752, 552), bounds);
    }

    /// <summary>
    /// The surface and the backdrop move each with its own motion, the popup is gone only once both have left, and a dialog over
    /// another modal dialog paints no backdrop.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A dialog whose surface comes in over 100 ms and whose backdrop over 300 ms, linear, with a backdrop paint; a second dialog
    ///   with a paint, closed.
    ///
    /// Steps:
    /// - Open the first; pump 50 ms in frames of 1/60 s and read both presences. Settle; open the second; read whether its backdrop
    ///   has a background. Close the second, settle; close the first, pump 150 ms and read the popups; settle.
    ///
    /// Expected:
    /// - At 50 ms the surface about 0.5 and the backdrop about 1/6. The second's backdrop has no paint. At 150 ms of the closing, the
    ///   surface has left but the backdrop has not, and the popup is still there; after settling, no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Motions_MoveTheSurfaceAndTheBackdropApart_AndAStackedBackdropIsNotPainted()
    {
        var first = Signal.Create(false);
        var second = Signal.Create(false);
        Element firstContent = default;
        Element secondContent = default;
        var paint = new Paint(new Color(0, 0, 0, 0x80));
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Dialog(
                    first,
                    () => firstContent = Box().Width(100).Height(40),
                    new DialogOptions
                    {
                        Backdrop = paint,
                        Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear),
                        BackdropMotion = ShowMotion.Fade(TimeSpan.FromMilliseconds(300), Curve.Linear),
                    }
                ),
                Dialog(second, () => secondContent = Box().Width(100).Height(40), new DialogOptions { Backdrop = paint })
            )
        );
        first.Set(true);
        for (int i = 0; i < 3; i++)
        {
            app.Pump(TimeSpan.FromSeconds(1.0 / 60));
        }

        NodeHandle surface = app.Tree.Nodes.GetRef(firstContent.Node).Parent;
        NodeHandle backdrop = app.Tree.Nodes.GetRef(surface).Parent;
        (float Surface, float Backdrop) opening = (PresenceOf(app, surface), PresenceOf(app, backdrop));
        _ = app.PumpAndSettle();
        second.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle secondBackdrop = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(secondContent.Node).Parent).Parent;
        bool stackedPainted = HasBackground(app, secondBackdrop);
        bool firstPainted = HasBackground(app, backdrop);
        second.Set(false);
        _ = app.PumpAndSettle();
        first.Set(false);
        for (int i = 0; i < 9; i++)
        {
            app.Pump(TimeSpan.FromSeconds(1.0 / 60));
        }

        (float Surface, float Backdrop, int Popups) closing = (PresenceOf(app, surface), PresenceOf(app, backdrop), app.Popups.Count);
        _ = app.PumpAndSettle();

        Assert.InRange(opening.Surface, 0.3f, 0.7f);
        Assert.InRange(opening.Backdrop, 0.05f, 0.3f);
        Assert.True(firstPainted);
        Assert.False(stackedPainted);
        Assert.Equal(0f, closing.Surface);
        Assert.InRange(closing.Backdrop, 0.05f, 0.95f);
        Assert.Equal(1, closing.Popups);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// Of stacked dialogs, the lowest one open paints its backdrop, by the order they opened in: when the lowest closes first, or its
    /// owner goes, the one above it paints at once and the closing one's paint goes; a dialog that opens while the last one fades out
    /// paints, and the fading one keeps its paint until it has left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three dialogs A, B, C with the same backdrop paint, A's backdrop leaving over 300 ms, linear; A is in a part that a signal
    ///   shows.
    ///
    /// Steps:
    /// - (1) Open A, then B, settle; close A by its signal and pump one frame; settle. (2) Close B, settle; open A, settle; close A,
    ///   pump 50 ms; open C, pump one frame; settle. (3) Close C, settle; open A, then B, settle; remove A's part, settle. Read which
    ///   backdrops have a background at each point.
    ///
    /// Expected:
    /// - (1) A painted, B not; after A's closing starts, B painted and A not; after settling, B painted.
    ///   (2) While A fades, C painted and A still painted; after settling, C painted. (3) A painted, B not; after the removal, B
    ///   painted.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Stacked_TheLowestOpenOnePaints_InTheOrderTheyOpened()
    {
        var a = Signal.Create(false);
        var b = Signal.Create(false);
        var c = Signal.Create(false);
        var aShown = Signal.Create(true);
        Element aContent = default;
        Element bContent = default;
        Element cContent = default;
        var paint = new Paint(new Color(0, 0, 0, 0x80));
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Show(aShown, () =>
                    Dialog(
                        a,
                        () => aContent = Box().Width(100).Height(40),
                        new DialogOptions { Backdrop = paint, BackdropMotion = ShowMotion.Fade(TimeSpan.FromMilliseconds(300), Curve.Linear) }
                    )
                ),
                Dialog(b, () => bContent = Box().Width(100).Height(40), new DialogOptions { Backdrop = paint }),
                Dialog(c, () => cContent = Box().Width(100).Height(40), new DialogOptions { Backdrop = paint })
            )
        );
        NodeHandle BackdropOf(Element content) => app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(content.Node).Parent).Parent;
        bool Painted(Element content) => HasBackground(app, BackdropOf(content));
        void Frame() => app.Pump(TimeSpan.FromSeconds(1.0 / 60));

        a.Set(true);
        _ = app.PumpAndSettle();
        b.Set(true);
        _ = app.PumpAndSettle();
        (bool A, bool B) stacked = (Painted(aContent), Painted(bContent));
        Element aLeaving = aContent;
        a.Set(false);
        Frame();
        (bool A, bool B) aClosing = (Painted(aLeaving), Painted(bContent));
        _ = app.PumpAndSettle();
        bool bAlone = Painted(bContent);

        b.Set(false);
        _ = app.PumpAndSettle();
        a.Set(true);
        _ = app.PumpAndSettle();
        aLeaving = aContent;
        a.Set(false);
        for (int i = 0; i < 3; i++)
        {
            Frame();
        }

        c.Set(true);
        Frame();
        (bool A, bool C, int Popups) cOverFading = (Painted(aLeaving), Painted(cContent), app.Popups.Count);
        _ = app.PumpAndSettle();
        bool cAlone = Painted(cContent);

        c.Set(false);
        _ = app.PumpAndSettle();
        a.Set(true);
        _ = app.PumpAndSettle();
        b.Set(true);
        _ = app.PumpAndSettle();
        (bool A, bool B) again = (Painted(aContent), Painted(bContent));
        aShown.Set(false);
        _ = app.PumpAndSettle();
        bool bAfterOwner = Painted(bContent);

        Assert.Equal((true, false), stacked);
        Assert.Equal((false, true), aClosing);
        Assert.True(bAlone);
        Assert.Equal((true, true, 2), cOverFading);
        Assert.True(cAlone);
        Assert.Equal((true, false), again);
        Assert.True(bAfterOwner);
    }

    private static float PresenceOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual?.Presence ?? 1;

    private static bool HasBackground(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual?.Background is not null;
}
