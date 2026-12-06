using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The toggle button, the switch, and the hyperlink button (row B1, design §13.1, "The button group") in a headless window of
// 800 × 600. Each part holds a box of 100 × 30 at the top left, so that (50, 15) is on it.
public sealed class ToggleButtonTests
{
    /// <summary>
    /// A click turns the toggle button's value and then runs its click, which reads the new value; while the value is true the
    /// button has the checked pseudo-state, and assistive technology reads a button that can be checked, checked or not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A toggle button at false whose click records the value it reads.
    ///
    /// Steps:
    /// - Read the states; click it; read them; click it again; read them.
    ///
    /// Expected:
    /// - Unchecked with Checkable alone; then the value true, the click saw true, Checked and Checkable; then false and Checkable
    ///   alone, the click saw false. The role is a button throughout.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToggleButton_Click_TurnsTheValueThenRunsTheClick()
    {
        var isChecked = Signal.Create(false);
        var seen = new List<bool>();
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            button = ToggleButton(Box().Width(100).Height(30), isChecked, () => seen.Add(isChecked.Peek()))
        );
        _ = app.PumpAndSettle();
        var states = new List<(bool, SemanticsStates)>();
        void Read() => states.Add((Checked(app, button), app.AccessibilityOf(button).States));

        Read();
        app.Pointer.Click(button);
        _ = app.PumpAndSettle();
        Read();
        app.Pointer.Click(button);
        _ = app.PumpAndSettle();
        Read();

        Assert.Equal(
            [(false, SemanticsStates.Checkable), (true, SemanticsStates.Checkable | SemanticsStates.Checked), (false, SemanticsStates.Checkable)],
            states
        );
        Assert.Equal([true, false], seen);
        Assert.Equal(SemanticsRole.Button, app.AccessibilityOf(button).Role);
    }

    /// <summary>
    /// A value the app writes moves the checked pseudo-state and the accessibility, and runs no click.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A toggle button at false whose click counts.
    ///
    /// Steps:
    /// - Write true to the signal; settle; read.
    ///
    /// Expected:
    /// - Checked, with Checkable and Checked; no click.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToggleButton_ValueTheAppWrites_RunsNoClick()
    {
        var isChecked = Signal.Create(false);
        int clicks = 0;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            button = ToggleButton(Box().Width(100).Height(30), isChecked, () => clicks++)
        );
        _ = app.PumpAndSettle();

        isChecked.Set(true);
        _ = app.PumpAndSettle();

        Assert.True(Checked(app, button));
        Assert.Equal(SemanticsStates.Checkable | SemanticsStates.Checked, app.AccessibilityOf(button).States);
        Assert.Equal(0, clicks);
    }

    /// <summary>
    /// The toggle button's keys are the button's: Enter turns it on each down, repeats included, and Space on the up; with a modifier
    /// neither is the button's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused toggle button at false.
    ///
    /// Steps:
    /// - Down of Enter; read. Repeated down of Enter; read. Down of Space; read; up of Space; read. Down of Shift+Enter.
    ///
    /// Expected:
    /// - true, false; false after the down of Space, true after its up; Shift+Enter is not handled and leaves true.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToggleButton_EnterAndSpace_TurnTheValue()
    {
        var isChecked = Signal.Create(false);
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => button = ToggleButton(Box().Width(100).Height(30), isChecked));
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));
        var seen = new List<bool>();

        _ = app.Keyboard.Down(Key.Enter);
        seen.Add(isChecked.Get());
        _ = app.Keyboard.Down(Key.Enter, isRepeat: true);
        seen.Add(isChecked.Get());
        _ = app.Keyboard.Down(Key.Space);
        seen.Add(isChecked.Get());
        _ = app.Keyboard.Up(Key.Space);
        seen.Add(isChecked.Get());
        bool shiftEnter = app.Keyboard.Down(Key.Enter, KeyModifiers.Shift);
        _ = app.PumpAndSettle();

        Assert.Equal([true, false, false, true], seen);
        Assert.False(shiftEnter);
        Assert.True(isChecked.Get());
    }

    /// <summary>
    /// A switch is a toggle button whose role is a switch: a click turns it on and runs its click, and assistive technology reads it
    /// checked or not, with no Checkable, which its role does not need.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A switch at false whose click counts.
    ///
    /// Steps:
    /// - Read; click it; read.
    ///
    /// Expected:
    /// - A switch with no state, then a switch with Checked and the checked pseudo-state; one click.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Switch_IsAToggleButtonWithTheRoleOfASwitch()
    {
        var isOn = Signal.Create(false);
        int clicks = 0;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => button = Switch(Box().Width(100).Height(30), isOn, () => clicks++));
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo before = app.AccessibilityOf(button);

        app.Pointer.Click(button);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo after = app.AccessibilityOf(button);

        Assert.Equal((SemanticsRole.Switch, SemanticsStates.None), (before.Role, before.States));
        Assert.Equal((SemanticsRole.Switch, SemanticsStates.Checked), (after.Role, after.States));
        Assert.True(isOn.Get());
        Assert.True(Checked(app, button));
        Assert.Equal(1, clicks);
    }

    /// <summary>
    /// A hyperlink button is a button whose role is a hyperlink: a click, Enter, and Space each run it once (design §13.1, question
    /// 15).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hyperlink button whose click counts, focused.
    ///
    /// Steps:
    /// - Click it; down of Enter; down and up of Space.
    ///
    /// Expected:
    /// - The role is a hyperlink; three clicks.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HyperlinkButton_HasTheRoleOfAHyperlink_AndTakesEnterAndSpace()
    {
        int clicks = 0;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => button = HyperlinkButton(Box().Width(100).Height(30), () => clicks++));
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));

        app.Pointer.Click(button);
        _ = app.Keyboard.Down(Key.Enter);
        _ = app.Keyboard.Press(Key.Space);
        _ = app.PumpAndSettle();

        Assert.Equal(SemanticsRole.Hyperlink, app.AccessibilityOf(button).Role);
        Assert.Equal(3, clicks);
    }

    /// <summary>
    /// The parts refuse null arguments (design §13.1, question 24).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - In an app's root function, make a toggle button, a switch, and a hyperlink button with a null signal, label, action, or URI.
    ///
    /// Expected:
    /// - <see cref="ArgumentNullException"/> each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Parts_NullArguments_Throw()
    {
        var value = Signal.Create(false);
        Func<Element>[] parts =
        [
            () => ToggleButton(Box(), null!),
            () => ToggleButton((string)null!, value),
            () => Switch(Box(), null!),
            () => Switch((string)null!, value),
            () => HyperlinkButton(Box(), (Action)null!),
            () => HyperlinkButton(Box(), (Uri)null!),
            () => HyperlinkButton("Docs", (Uri)null!),
            () => HyperlinkButton((string)null!, () => { }),
            () => HyperlinkButton((string)null!, new Uri("https://example.com")),
        ];
        int thrown = 0;

        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            foreach (Func<Element> part in parts)
            {
                try
                {
                    _ = part();
                }
                catch (ArgumentNullException)
                {
                    thrown++;
                }
            }

            return Box();
        });

        Assert.Equal(parts.Length, thrown);
    }

    private static bool Checked(HeadlessApp app, Element element) => (app.Tree.Nodes.GetRef(element.Node).Pseudo & PseudoState.Checked) != 0;
}
