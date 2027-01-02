using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The access keys of the check box and the radio (row B2a, design §13.1, "The selection group", "Access keys") in a headless app.
public sealed class SelectionAccessKeyTests
{
    /// <summary>
    /// The access text in a check box turns its value, as a press does; the one in a radio chooses the radio and focuses it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column: a focusable box, focused; a check box of "_Agree" at false; a radio group, none chosen, of "apple" with "A_pple"
    ///   and "banana" with "_Banana".
    ///
    /// Steps:
    /// - Alt+A; read the check box's value. Alt+A again; read it. Alt+B; read the group's value and the focus. Alt+P; read them.
    ///
    /// Expected:
    /// - true, false; "banana" with its radio focused; "apple" with its radio focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessKey_TurnsTheCheckbox_AndChoosesAndFocusesTheRadio()
    {
        var agree = Signal.Create(false);
        var fruit = Signal.Create<string?>(null);
        Element start = default;
        Element apple = default;
        Element banana = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                start = Box().Width(50).Height(20).Focusable(),
                Checkbox(AccessText("_Agree"), agree),
                RadioGroup(fruit, () => Row(apple = Radio("apple", AccessText("A_pple")), banana = Radio("banana", AccessText("_Banana"))))
            )
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(start);

        _ = app.Keyboard.Press(Key.A, KeyModifiers.Alt);
        bool first = agree.Get();
        _ = app.Keyboard.Press(Key.A, KeyModifiers.Alt);
        bool second = agree.Get();
        _ = app.Keyboard.Press(Key.B, KeyModifiers.Alt);
        (string?, NodeHandle) afterB = (fruit.Get(), app.Tree.MainWindow.Focus.Focused);
        _ = app.Keyboard.Press(Key.P, KeyModifiers.Alt);
        (string?, NodeHandle) afterP = (fruit.Get(), app.Tree.MainWindow.Focus.Focused);
        _ = app.PumpAndSettle();

        Assert.Equal((true, false), (first, second));
        Assert.Equal(("banana", banana.Node), afterB);
        Assert.Equal(("apple", apple.Node), afterP);
    }
}
