using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The drawer (row B7's third PR, design §13.1, "The dialog and flyout group", "Drawer", "Closing", "Stacking", "a11y") in a headless
// window of 800 × 600.
public sealed class DrawerTests
{
    /// <summary>
    /// A drawer sits at its edge and takes the whole length of it; the content sets its other size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three closed drawers, one for each side, each of a box of 120 × 80.
    ///
    /// Steps:
    /// - Open each in turn, settle, read the bounds of the node of role Dialog, and close it.
    ///
    /// Expected:
    /// - Start: (0, 0, 120, 600). End: (680, 0, 120, 600). Bottom: (0, 520, 800, 80).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drawer_SitsAtItsEdge_AndTakesItsWholeLength()
    {
        DrawerSide[] sides = [DrawerSide.Start, DrawerSide.End, DrawerSide.Bottom];
        Signal<bool>[] open = [Signal.Create(false), Signal.Create(false), Signal.Create(false)];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Drawer(open[0], () => Box().Width(120).Height(80), new DrawerOptions { Side = sides[0] }),
                Drawer(open[1], () => Box().Width(120).Height(80), new DrawerOptions { Side = sides[1] }),
                Drawer(open[2], () => Box().Width(120).Height(80), new DrawerOptions { Side = sides[2] })
            )
        );
        var bounds = new List<(int X, int Y, int Width, int Height)>();
        foreach (Signal<bool> signal in open)
        {
            signal.Set(true);
            _ = app.PumpAndSettle();
            Rect rect = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog))).Bounds;
            bounds.Add(((int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height));
            signal.Set(false);
            _ = app.PumpAndSettle();
        }

        Assert.Equal([(0, 0, 120, 600), (680, 0, 120, 600), (0, 520, 800, 80)], bounds);
    }

    /// <summary>
    /// A press on a drawer's backdrop closes it by default and reaches nothing behind; with
    /// <see cref="DrawerOptions.DismissOnBackdropPress"/> off it stays; a press on the drawer never closes it; the window's
    /// deactivation does not close it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 200 × 200 box at (0, 0) whose clicks count; two closed drawers at the end edge, each of a box of 100 × 40: the first
    ///   with the defaults, the second with DismissOnBackdropPress off.
    ///
    /// Steps:
    /// - Open the first; click its content; make the window inactive and active again; read. Click (10, 10); read. Open the second;
    ///   click (10, 10); read. Settle after each step.
    ///
    /// Expected:
    /// - The first open after the click on its content and the deactivation, closed after the click on the backdrop. The second
    ///   still open. The box behind counted no click.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drawer_BackdropPress_ClosesByDefault_AndDeactivationDoesNot()
    {
        var first = Signal.Create(false);
        var second = Signal.Create(false);
        Element content = default;
        int behind = 0;
        var end = new DrawerOptions { Side = DrawerSide.End };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Box().Width(200).Height(200).OnClick(() => behind++),
                Drawer(first, () => content = Box().Width(100).Height(40), end),
                Drawer(second, () => Box().Width(100).Height(40), end with { DismissOnBackdropPress = false })
            )
        );
        var seen = new List<bool>();

        first.Set(true);
        _ = app.PumpAndSettle();
        app.Pointer.Click(content);
        _ = app.PumpAndSettle();
        app.SetActive(false);
        app.SetActive(true);
        _ = app.PumpAndSettle();
        seen.Add(first.Get());
        app.Pointer.Click(10, 10);
        _ = app.PumpAndSettle();
        seen.Add(first.Get());
        second.Set(true);
        _ = app.PumpAndSettle();
        app.Pointer.Click(10, 10);
        _ = app.PumpAndSettle();
        seen.Add(second.Get());

        Assert.Equal([true, false, true], seen);
        Assert.Equal(0, behind);
    }

    /// <summary>
    /// A drawer focuses its first focusable node, keeps the focus in it, and gives it back on Esc; assistive technology reads a modal
    /// dialog named "Dialog" when it has no title.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable opener, focused, and a closed drawer of two focusable boxes of 100 × 40.
    ///
    /// Steps:
    /// - Open it; read the focus and the node of role Dialog; Tab twice, reading the focus; try to focus the opener; Esc and settle.
    ///
    /// Expected:
    /// - The first box, the second, the first; the opener refused. The node: Dialog, Modal, named "Dialog". After Esc: no popup, the
    ///   signal false, the opener focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drawer_KeepsTheFocus_IsAModalDialog_AndClosesOnEsc()
    {
        var open = Signal.Create(false);
        Element opener = default;
        Element a = default;
        Element b = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                opener = Box().Width(100).Height(30).Focusable(),
                Drawer(open, () => Column(a = Box().Width(100).Height(40).Focusable(), b = Box().Width(100).Height(40).Focusable()))
            )
        );
        _ = app.Focus(opener);

        open.Set(true);
        _ = app.PumpAndSettle();
        var focused = new List<NodeHandle> { app.Tree.MainWindow.Focus.Focused };
        AccessibilityNodeInfo dialog = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog)));
        for (int tab = 0; tab < 2; tab++)
        {
            _ = app.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
            focused.Add(app.Tree.MainWindow.Focus.Focused);
        }

        bool openerTook = app.Focus(opener);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal([a.Node, b.Node, a.Node], focused);
        Assert.False(openerTook);
        Assert.Equal((SemanticsStates.Modal, "Dialog"), (dialog.States & SemanticsStates.Modal, dialog.Name));
        Assert.Empty(app.Popups);
        Assert.False(open.Get());
        Assert.Equal(opener.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// Of a drawer and a dialog stacked, the lowest open one paints its backdrop, in either order (design §13.1, "Stacking": the
    /// lowest modal dialog, a drawer included).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed drawer and a closed dialog, each of a box of 100 × 40 and a backdrop paint.
    ///
    /// Steps:
    /// - Open the drawer, then the dialog; settle; read whether each backdrop has a background. Close the drawer; settle; read the
    ///   dialog's. Close the dialog. Open the dialog, then the drawer; settle; read both.
    ///
    /// Expected:
    /// - Drawer first: the drawer's painted and the dialog's not; then the dialog's painted alone. Dialog first: the dialog's painted
    ///   and the drawer's not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drawer_AndADialog_TheLowestPaints_InEitherOrder()
    {
        var paint = new Paint(new Color(0, 0, 0, 0x66));
        var drawer = Signal.Create(false);
        var dialog = Signal.Create(false);
        Element drawerContent = default;
        Element dialogContent = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Drawer(drawer, () => drawerContent = Box().Width(100).Height(40), new DrawerOptions { Backdrop = paint }),
                Dialog(dialog, () => dialogContent = Box().Width(100).Height(40), new DialogOptions { Backdrop = paint })
            )
        );
        bool Painted(Element content) => app.Tree.Nodes.GetRef(BackdropOf(app, content)).Visual?.Background is not null;

        drawer.Set(true);
        _ = app.PumpAndSettle();
        dialog.Set(true);
        _ = app.PumpAndSettle();
        (bool Drawer, bool Dialog) drawerFirst = (Painted(drawerContent), Painted(dialogContent));
        drawer.Set(false);
        _ = app.PumpAndSettle();
        bool alone = Painted(dialogContent);
        dialog.Set(false);
        _ = app.PumpAndSettle();
        dialog.Set(true);
        _ = app.PumpAndSettle();
        drawer.Set(true);
        _ = app.PumpAndSettle();
        (bool Drawer, bool Dialog) dialogFirst = (Painted(drawerContent), Painted(dialogContent));

        Assert.Equal((true, false), drawerFirst);
        Assert.True(alone);
        Assert.Equal((false, true), dialogFirst);
    }

    /// <summary>
    /// A drawer's surface stops at the window in the direction its content sets, and its edge's direction stays the window's whole
    /// length (design §13.1, "Drawer": the content sets the other size, at most the window's).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Four closed drawers: at the start edge with content 2,000 × 80 and 120 × 2,000; at the bottom with content 2,000 × 80 and
    ///   120 × 2,000.
    ///
    /// Steps:
    /// - Open each in turn, settle, read the size of the node of role Dialog, and close it.
    ///
    /// Expected:
    /// - Every surface 800 × 600 at most: start 800 × 600 and 120 × 600; bottom 800 × 80 and 800 × 600.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drawer_ContentLargerThanTheWindow_StopsAtTheWindow()
    {
        (DrawerSide Side, int Width, int Height)[] cases =
        [
            (DrawerSide.Start, 2_000, 80),
            (DrawerSide.Start, 120, 2_000),
            (DrawerSide.Bottom, 2_000, 80),
            (DrawerSide.Bottom, 120, 2_000),
        ];
        Signal<bool>[] open = [.. cases.Select(_ => Signal.Create(false))];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var drawers = new Element[cases.Length];
            for (int i = 0; i < cases.Length; i++)
            {
                (DrawerSide side, int width, int height) = cases[i];
                drawers[i] = Drawer(open[i], () => Box().Width(width).Height(height), new DrawerOptions { Side = side });
            }

            return Column(drawers);
        });
        var sizes = new List<(int Width, int Height)>();
        foreach (Signal<bool> signal in open)
        {
            signal.Set(true);
            _ = app.PumpAndSettle();
            Rect rect = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog))).Bounds;
            sizes.Add(((int)rect.Width, (int)rect.Height));
            signal.Set(false);
            _ = app.PumpAndSettle();
        }

        Assert.Equal([(800, 600), (120, 600), (800, 80), (800, 600)], sizes);
    }

    /// <summary>
    /// A button row in a drawer works as in a dialog: Enter from the body presses the default button, and Esc the cancel button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed drawer of a focusable box of 100 × 40 and a row of "OK" (1, default) and "Cancel" (2, Cancel), whose buttons are
    ///   boxes of 40 × 20, and whose choice is recorded and closes the drawer.
    ///
    /// Steps:
    /// - Open it; the box is focused; Enter; settle. Open it; Esc; settle.
    ///
    /// Expected:
    /// - The choices 1, then 2; the drawer closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drawer_WithARow_EnterPressesTheDefault_AndEscTheCancel()
    {
        var open = Signal.Create(false);
        var chosen = new List<int>();
        DialogButton<int>[] buttons = [new("OK", 1) { IsDefault = true }, new("Cancel", 2, DialogButtonKind.Cancel)];
        var boxes = new DialogButtonsOptions { Button = (_, press) => Button(Box().Width(40).Height(20), press) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Drawer(open, () =>
                Column(
                    Box().Width(100).Height(40).Focusable(),
                    DialogButtons(
                        buttons,
                        value =>
                        {
                            chosen.Add(value);
                            open.Set(false);
                        },
                        boxes
                    )
                )
            )
        );

        open.Set(true);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        open.Set(true);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal([1, 2], chosen);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// A drawer's surface and backdrop each move with their own motion, and the drawer stays until both have left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed drawer of a box of 100 × 40, its surface fading in 100 ms and its backdrop in 300 ms, both linear.
    ///
    /// Steps:
    /// - Open it and pump 3 frames of 1/60 s; read both presences. Settle; close it; pump 9 frames; read both and the popups.
    ///
    /// Expected:
    /// - Opening: the surface between 0.3 and 0.7, the backdrop between 0.05 and 0.3. Closing: the surface gone (0), the backdrop
    ///   between 0.05 and 0.95, the popup still there; none after settling.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drawer_Motions_MoveTheSurfaceAndTheBackdropApart()
    {
        var open = Signal.Create(false);
        Element content = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Drawer(
                open,
                () => content = Box().Width(100).Height(40),
                new DrawerOptions
                {
                    Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear),
                    BackdropMotion = ShowMotion.Fade(TimeSpan.FromMilliseconds(300), Curve.Linear),
                }
            )
        );
        float PresenceOf(NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual?.Presence ?? 1;
        void Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                app.Pump(TimeSpan.FromSeconds(1.0 / 60));
            }
        }

        open.Set(true);
        Frames(3);
        NodeHandle surface = SurfaceOf(app, content);
        NodeHandle backdrop = BackdropOf(app, content);
        (float Surface, float Backdrop) opening = (PresenceOf(surface), PresenceOf(backdrop));
        _ = app.PumpAndSettle();
        open.Set(false);
        Frames(9);
        (float Surface, float Backdrop, int Popups) closing = (PresenceOf(surface), PresenceOf(backdrop), app.Popups.Count);
        _ = app.PumpAndSettle();

        Assert.InRange(opening.Surface, 0.3f, 0.7f);
        Assert.InRange(opening.Backdrop, 0.05f, 0.3f);
        Assert.Equal(0f, closing.Surface);
        Assert.InRange(closing.Backdrop, 0.05f, 0.95f);
        Assert.Equal(1, closing.Popups);
        Assert.Empty(app.Popups);
    }

    // The surface of the drawer or dialog the content is in: its nearest ancestor of role Dialog, found by role rather than by
    // counting parents. Read from the tree itself, which holds what a modal popup hides from assistive technology too.
    private static NodeHandle SurfaceOf(HeadlessApp app, Element content)
    {
        AccessibilityTree accessibility = app.AccessibilityTree();
        for (NodeHandle at = content.Node; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            if (accessibility.Find(at) is { Role: SemanticsRole.Dialog })
            {
                return at;
            }
        }

        throw new InvalidOperationException("The content is in no surface of role Dialog.");
    }

    // The backdrop holds the surface (Primitive.Backdrop in Dialog.cs).
    private static NodeHandle BackdropOf(HeadlessApp app, Element content) => app.Tree.Nodes.GetRef(SurfaceOf(app, content)).Parent;
}
