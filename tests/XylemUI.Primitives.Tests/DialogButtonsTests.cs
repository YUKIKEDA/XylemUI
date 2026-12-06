using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The dialog's button row, its keys, its first focus, its title and description, its motions, its size, and the window's title
// bar behind it (row B7's first PR, design §13.1, "The dialog and flyout group"), over a headless window of 800 × 600.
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
        Assert.SkipUnless(OperatingSystem.IsWindows() || order != DialogButtonOrder.Platform, "The platform's order is Windows' here.");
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
            focused.Add(app.Tree.Focus.Focused);
            expected.Add(wanted[i] == "body" ? body1.Node : made[wanted[i]].Node);
            open[i].Set(false);
            _ = app.PumpAndSettle();
        }

        Assert.Equal(expected, focused);
        Assert.False(body4.Node.IsNone);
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

    private static float PresenceOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual?.Presence ?? 1;

    private static bool HasBackground(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual?.Background is not null;
}
