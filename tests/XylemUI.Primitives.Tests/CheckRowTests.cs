using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The row with a check or a switch (row B4, design §13.1, "Rows with a check or a switch") in a headless window: the row is the part
// that takes the focus once and turns its value, a check box's keys or a switch's by its role (the answer to question 34). Each row
// holds a 200 × 40 box with a 20 × 20 box in it.
public sealed class CheckRowTests
{
    /// <summary>
    /// A check box's row turns at a press anywhere on it and at Space, leaves Enter to its ancestors, checks and unchecks with the plus
    /// and the minus keys, and is a check box with the checked pseudo-state to assistive technology.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row of a Signal&lt;bool&gt; at false with no options, in a box whose bubble handler counts Enter.
    ///
    /// Steps:
    /// - Click it; focus it and press Space; press Enter; press Shift and the plus key; press the minus key. Read the value after each,
    ///   and the role, the state, and the pseudo-state after setting true.
    ///
    /// Expected:
    /// - true, false, false (Enter counted once), true, false; CheckBox, Checked, the checked pseudo-state.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CheckBoxRow_TurnsAtAPressAndSpace_AndLeavesEnter()
    {
        var value = Signal.Create(false);
        int enters = 0;
        Element row = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(row = CheckRow(value, Content())).On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) => enters += e.Key == Key.Enter ? 1 : 0)
        );
        _ = app.PumpAndSettle();
        var seen = new List<bool>();

        app.Pointer.Click(row);
        seen.Add(value.Get());
        _ = app.Focus(row);
        _ = app.Keyboard.Press(Key.Space);
        seen.Add(value.Get());
        _ = app.Keyboard.Press(Key.Enter);
        seen.Add(value.Get());
        _ = app.Keyboard.Press(Key.OemPlus, KeyModifiers.Shift);
        seen.Add(value.Get());
        _ = app.Keyboard.Press(Key.OemMinus);
        seen.Add(value.Get());
        value.Set(true);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo node = app.AccessibilityOf(row);
        bool isChecked = (app.Tree.Nodes.GetRef(row.Node).Pseudo & PseudoState.Checked) != 0;

        Assert.Equal([true, false, false, true, false], seen);
        Assert.Equal(1, enters);
        Assert.Equal((SemanticsRole.CheckBox, SemanticsStates.Checked), (node.Role, node.States));
        Assert.True(isChecked);
    }

    /// <summary>
    /// A switch's row turns at a press, at Space, and at Enter, and is a switch to assistive technology.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row of a Signal&lt;bool&gt; at false with IsSwitch, in a box whose bubble handler counts Enter.
    ///
    /// Steps:
    /// - Click it; focus it and press Space; press Enter. Read the value after each, the role and the state, and the Enters counted.
    ///
    /// Expected:
    /// - true, false, true; Switch, Checked; no Enter reached the box.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SwitchRow_TurnsAtEnterToo_AndIsASwitch()
    {
        var value = Signal.Create(false);
        int enters = 0;
        Element row = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(row = CheckRow(value, Content(), new CheckRowOptions { IsSwitch = true }))
                .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) => enters += e.Key == Key.Enter ? 1 : 0)
        );
        _ = app.PumpAndSettle();
        var seen = new List<bool>();

        app.Pointer.Click(row);
        seen.Add(value.Get());
        _ = app.Focus(row);
        _ = app.Keyboard.Press(Key.Space);
        seen.Add(value.Get());
        _ = app.Keyboard.Press(Key.Enter);
        seen.Add(value.Get());
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo node = app.AccessibilityOf(row);

        Assert.Equal([true, false, true], seen);
        Assert.Equal((SemanticsRole.Switch, SemanticsStates.Checked), (node.Role, node.States));
        Assert.Equal(0, enters);
    }

    /// <summary>
    /// Tab stops once at a row, between the focusable boxes before and after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable box, a check box's row, a switch's row, and a focusable box; the first box focused.
    ///
    /// Steps:
    /// - Tab three times, reading the focused node after each.
    ///
    /// Expected:
    /// - The check box's row, the switch's row, the last box.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsOnceAtEachRow()
    {
        Element first = default;
        Element check = default;
        Element toggle = default;
        Element last = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                first = Box().Width(20).Height(20).Focusable(),
                check = CheckRow(Signal.Create(false), Content()),
                toggle = CheckRow(Signal.Create(false), Content(), new CheckRowOptions { IsSwitch = true }),
                last = Box().Width(20).Height(20).Focusable()
            )
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(first);
        var seen = new List<NodeHandle>();

        for (int i = 0; i < 3; i++)
        {
            _ = app.Keyboard.Press(Key.Tab);
            seen.Add(app.Tree.MainWindow.Focus.Focused);
        }

        _ = app.PumpAndSettle();

        Assert.Equal([check.Node, toggle.Node, last.Node], seen);
    }

    /// <summary>
    /// A row needs its value.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app.
    ///
    /// Steps:
    /// - Make a row of a null value.
    ///
    /// Expected:
    /// - ArgumentNullException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NullValue_Throws()
    {
        Exception? thrown = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thrown = Record.Exception(() => CheckRow(null!, Content()));
            return Box();
        });

        Assert.IsType<ArgumentNullException>(thrown);
    }

    // A row's content: a 200 × 40 box with a 20 × 20 box in it.
    private static Element Content() => Box(Box().Width(20).Height(20)).Width(200).Height(40);
}
