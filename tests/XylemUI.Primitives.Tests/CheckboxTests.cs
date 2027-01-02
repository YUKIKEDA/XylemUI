using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The check box (row B2a, design §13.1, "The selection group", "Checkbox") in a headless window: how a press, Space, and the plus and
// minus keys turn its value, Enter, its pseudo-state, and what assistive technology reads. Each check box holds a 20 × 20 box.
public sealed class CheckboxTests
{
    /// <summary>
    /// A press anywhere on it and the up of Space turn the value of two states; Space has the pressed state while it is down.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A check box of a Signal&lt;bool&gt; at false, focused.
    ///
    /// Steps:
    /// - Click it; click it; Space down, read the pressed state and the value; Space up.
    ///
    /// Expected:
    /// - true, false; pressed and still false while Space is down; true after its up.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TwoStates_PressAndSpace_TurnTheValue()
    {
        var value = Signal.Create(false);
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(box = Checkbox(Content(), value)));
        _ = app.PumpAndSettle();
        var seen = new List<bool>();

        app.Pointer.Click(box);
        seen.Add(value.Get());
        app.Pointer.Click(box);
        seen.Add(value.Get());
        _ = app.Focus(box);
        _ = app.Keyboard.Down(Key.Space);
        bool pressed = (app.Tree.Nodes.GetRef(box.Node).Pseudo & PseudoState.Pressed) != 0;
        seen.Add(value.Get());
        _ = app.Keyboard.Up(Key.Space);
        seen.Add(value.Get());
        _ = app.PumpAndSettle();

        Assert.Equal([true, false, false, true], seen);
        Assert.True(pressed);
    }

    /// <summary>
    /// Enter is not the check box's: it goes on to its ancestors, and the value is kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A check box at false, focused, in a box whose bubble handler counts Enter.
    ///
    /// Steps:
    /// - Press Enter.
    ///
    /// Expected:
    /// - The ancestor counted 1; the value is false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Enter_GoesOnToTheAncestors()
    {
        var value = Signal.Create(false);
        int enters = 0;
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(box = Checkbox(Content(), value))
                .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) =>
                {
                    if (e.Key == Key.Enter)
                    {
                        enters++;
                    }
                })
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(box);

        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        Assert.Equal(1, enters);
        Assert.False(value.Get());
    }

    /// <summary>
    /// With three states, a press turns the value unchecked, checked, mixed, and unchecked again; without, a press from a mixed value
    /// the app wrote checks it, and the value then turns between unchecked and checked.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two check boxes of a Signal&lt;bool?&gt;: one with ThreeState at false, one without at null.
    ///
    /// Steps:
    /// - Click the first three times, reading the value after each; click the second twice, reading it after each.
    ///
    /// Expected:
    /// - true, null, false; true, false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_TurnsThroughMixed_OnlyWithThreeStates()
    {
        var three = Signal.Create<bool?>(false);
        var two = Signal.Create<bool?>(null);
        Element first = default;
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(first = Checkbox(Content(), three, new CheckboxOptions { ThreeState = true }), second = Checkbox(Content(), two))
        );
        _ = app.PumpAndSettle();
        var seen = new List<bool?>();

        for (int i = 0; i < 3; i++)
        {
            app.Pointer.Click(first);
            seen.Add(three.Get());
        }

        for (int i = 0; i < 2; i++)
        {
            app.Pointer.Click(second);
            seen.Add(two.Get());
        }

        _ = app.PumpAndSettle();

        Assert.Equal([true, null, false, true, false], seen);
    }

    /// <summary>
    /// Without three states, the plus and the equals character check the box and the minus character unchecks it, with Shift or no
    /// modifier, from the keys of a US layout and the keypad; with Alt they do nothing. A key with Control carries no character, on
    /// Windows and in the headless keyboard, so no test makes that path.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A check box of a Signal&lt;bool?&gt; without ThreeState at null, focused.
    ///
    /// Steps:
    /// - The minus key; the plus key (its "="); the minus key; Shift and the plus key (its "+"); the keypad's subtract; the keypad's
    ///   add. Set the value to false; Alt and Shift and the plus key. Set it to true; Alt and the minus key. Read the value after
    ///   each.
    ///
    /// Expected:
    /// - false, true, false, true, false, true; false; true.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PlusAndMinus_CheckAndUncheck_WithShiftOrNoModifier()
    {
        var value = Signal.Create<bool?>(null);
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(box = Checkbox(Content(), value)));
        _ = app.PumpAndSettle();
        _ = app.Focus(box);
        var seen = new List<bool?>();

        void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = app.Keyboard.Press(key, modifiers);
            seen.Add(value.Get());
        }

        Press(Key.OemMinus);
        Press(Key.OemPlus);
        Press(Key.OemMinus);
        Press(Key.OemPlus, KeyModifiers.Shift);
        Press(Key.Subtract);
        Press(Key.Add);
        value.Set(false);
        Press(Key.OemPlus, KeyModifiers.Alt | KeyModifiers.Shift);
        value.Set(true);
        Press(Key.OemMinus, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        Assert.Equal([false, true, false, true, false, true, false, true], seen);
    }

    /// <summary>
    /// With three states, the plus and the minus keys do nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A check box with ThreeState at null, focused.
    ///
    /// Steps:
    /// - Shift and the plus key; the minus key.
    ///
    /// Expected:
    /// - The value is null after each.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PlusAndMinus_DoNothing_WithThreeStates()
    {
        var value = Signal.Create<bool?>(null);
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(box = Checkbox(Content(), value, new CheckboxOptions { ThreeState = true }))
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(box);

        _ = app.Keyboard.Press(Key.OemPlus, KeyModifiers.Shift);
        bool? afterPlus = value.Get();
        _ = app.Keyboard.Press(Key.OemMinus);
        _ = app.PumpAndSettle();

        Assert.Null(afterPlus);
        Assert.Null(value.Get());
    }

    /// <summary>
    /// The checked pseudo-state is on only while the value is true, and assistive technology reads a check box, checked or mixed by
    /// the value.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A check box of a Signal&lt;bool?&gt; at false, named "Agree".
    ///
    /// Steps:
    /// - Read its pseudo-state and its node; set true, settle, read; set null, settle, read.
    ///
    /// Expected:
    /// - Unchecked: no Checked, role CheckBox, no state. Checked: Checked, state Checked. Mixed: no Checked, state Mixed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CheckedState_AndAccessibility_FollowTheValue()
    {
        var value = Signal.Create<bool?>(false);
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(box = Checkbox(Content(), value).Accessible(new AccessibilityInfo { Name = "Agree" }))
        );
        _ = app.PumpAndSettle();
        var seen = new List<(bool, SemanticsRole, SemanticsStates)>();

        void Read()
        {
            AccessibilityNodeInfo node = app.AccessibilityOf(box);
            seen.Add(((app.Tree.Nodes.GetRef(box.Node).Pseudo & PseudoState.Checked) != 0, node.Role, node.States));
        }

        Read();
        value.Set(true);
        _ = app.PumpAndSettle();
        Read();
        value.Set(null);
        _ = app.PumpAndSettle();
        Read();

        Assert.Equal(
            [
                (false, SemanticsRole.CheckBox, SemanticsStates.None),
                (true, SemanticsRole.CheckBox, SemanticsStates.Checked),
                (false, SemanticsRole.CheckBox, SemanticsStates.Mixed),
            ],
            seen
        );
    }

    /// <summary>
    /// Space turns a check box of three states through mixed, as a press does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A check box with ThreeState at false, focused.
    ///
    /// Steps:
    /// - Press Space three times, reading the value after each.
    ///
    /// Expected:
    /// - true, null, false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Space_TurnsThroughMixed_WithThreeStates()
    {
        var value = Signal.Create<bool?>(false);
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(box = Checkbox(Content(), value, new CheckboxOptions { ThreeState = true }))
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(box);
        var seen = new List<bool?>();

        for (int i = 0; i < 3; i++)
        {
            _ = app.Keyboard.Press(Key.Space);
            seen.Add(value.Get());
        }

        _ = app.PumpAndSettle();

        Assert.Equal([true, null, false], seen);
    }

    /// <summary>
    /// The plus and the minus keys check and uncheck a check box of a Signal&lt;bool&gt; too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A check box of a Signal&lt;bool&gt; at false, focused.
    ///
    /// Steps:
    /// - Shift and the plus key twice; the minus key twice. Read the value after each.
    ///
    /// Expected:
    /// - true, true, false, false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PlusAndMinus_OnATwoStateSignal_CheckAndUncheck()
    {
        var value = Signal.Create(false);
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(box = Checkbox(Content(), value)));
        _ = app.PumpAndSettle();
        _ = app.Focus(box);
        var seen = new List<bool>();

        void Press(Key key, KeyModifiers modifiers)
        {
            _ = app.Keyboard.Press(key, modifiers);
            seen.Add(value.Get());
        }

        Press(Key.OemPlus, KeyModifiers.Shift);
        Press(Key.OemPlus, KeyModifiers.Shift);
        Press(Key.OemMinus, KeyModifiers.None);
        Press(Key.OemMinus, KeyModifiers.None);
        _ = app.PumpAndSettle();

        Assert.Equal([true, true, false, false], seen);
    }

    /// <summary>
    /// Space and the plus and minus keys of a focused descendant are not the check box's: its value is kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A check box at false whose content holds a focusable box, which is focused.
    ///
    /// Steps:
    /// - Press Space; Shift and the plus key.
    ///
    /// Expected:
    /// - The value is false; the box keeps the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_OfAFocusedDescendant_DoNotTurnIt()
    {
        var value = Signal.Create<bool?>(false);
        Element inner = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Checkbox(Box(inner = Box().Width(10).Height(10).Focusable()), value))
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(inner);

        _ = app.Keyboard.Press(Key.Space);
        _ = app.Keyboard.Press(Key.OemPlus, KeyModifiers.Shift);
        _ = app.PumpAndSettle();

        Assert.False(value.Get());
        Assert.Equal(inner.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A disabled check box takes no press, no Space, no plus key, and no focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A disabled check box at false after a focusable box, which is focused.
    ///
    /// Steps:
    /// - Click the check box; press Space; Shift and the plus key; Tab.
    ///
    /// Expected:
    /// - The value is false; the check box has no focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Disabled_TakesNoPressNoSpaceAndNoPlus()
    {
        var value = Signal.Create(false);
        Element box = default;
        Element start = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(start = Content().Focusable(), box = Checkbox(Content(), value).Disabled(true))
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(start);

        app.Pointer.Click(box);
        _ = app.Keyboard.Press(Key.Space);
        _ = app.Keyboard.Press(Key.OemPlus, KeyModifiers.Shift);
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        Assert.False(value.Get());
        Assert.NotEqual(box.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// Turning a check box with Space and the plus and minus keys allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A check box of a Signal&lt;bool?&gt; without ThreeState at false, focused; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: press Space, Shift and the plus key, or the
    ///   minus key by the iteration's number, and settle.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_SpaceAndKeys_AllocateNothing()
    {
        var value = Signal.Create<bool?>(false);
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(box = Checkbox(Content(), value)));
        _ = app.PumpAndSettle();
        _ = app.Focus(box);

        void Step(int i)
        {
            Key key = (i % 3) switch
            {
                0 => Key.Space,
                1 => Key.OemPlus,
                _ => Key.OemMinus,
            };
            _ = app.Keyboard.Press(key, key == Key.OemPlus ? KeyModifiers.Shift : KeyModifiers.None);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    private static Element Content() => Box().Width(20).Height(20);
}
