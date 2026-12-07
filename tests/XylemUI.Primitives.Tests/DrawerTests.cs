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
        var focused = new List<NodeHandle> { app.Tree.Focus.Focused };
        AccessibilityNodeInfo dialog = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog)));
        for (int tab = 0; tab < 2; tab++)
        {
            _ = app.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
            focused.Add(app.Tree.Focus.Focused);
        }

        bool openerTook = app.Focus(opener);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal([a.Node, b.Node, a.Node], focused);
        Assert.False(openerTook);
        Assert.Equal((SemanticsStates.Modal, "Dialog"), (dialog.States & SemanticsStates.Modal, dialog.Name));
        Assert.Empty(app.Popups);
        Assert.False(open.Get());
        Assert.Equal(opener.Node, app.Tree.Focus.Focused);
    }

    /// <summary>
    /// A dialog opened over a drawer paints no backdrop of its own; the drawer, the lowest, does (design §13.1, "Stacking").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed drawer and a closed dialog, each of a box of 100 × 40 and a backdrop paint.
    ///
    /// Steps:
    /// - Open the drawer, then the dialog; settle; read whether each backdrop has a background. Close the drawer; settle; read the
    ///   dialog's.
    ///
    /// Expected:
    /// - The drawer's painted and the dialog's not; then the dialog's painted.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drawer_UnderADialog_IsTheOneThatPaints()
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
        NodeHandle BackdropOf(Element content) => app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(content.Node).Parent).Parent;
        bool Painted(Element content) => app.Tree.Nodes.GetRef(BackdropOf(content)).Visual?.Background is not null;

        drawer.Set(true);
        _ = app.PumpAndSettle();
        dialog.Set(true);
        _ = app.PumpAndSettle();
        (bool Drawer, bool Dialog) stacked = (Painted(drawerContent), Painted(dialogContent));
        drawer.Set(false);
        _ = app.PumpAndSettle();
        bool alone = Painted(dialogContent);

        Assert.Equal((true, false), stacked);
        Assert.True(alone);
    }
}
