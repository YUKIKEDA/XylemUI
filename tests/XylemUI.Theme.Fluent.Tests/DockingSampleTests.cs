using Docking;
using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// samples/Docking, walked with the keys the NVDA test of row DK3 uses (SampleSpeechTests.Docking_*), so that a change to the order of
// the focus fails here and not only on CI's runner.
public sealed class DockingSampleTests
{
    /// <summary>
    /// F6 goes through the groups of the sample, the folded tool slides out with the focus in its field, and its row's buttons come
    /// before the field; Auto Hide puts it back at its edge.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - samples/Docking's root in a wrapped app of 900 by 560 in English, with no focus.
    ///
    /// Steps:
    /// - Press Tab and F6 five times; Shift+Tab to the folded name, Enter, Shift+Tab three times, and Space, and read the role and
    ///   the name of the focus after each.
    ///
    /// Expected:
    /// - The parts named in the test, in its order.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task KeysOfTheSpeechTest_GoWhereItExpects()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            DockingApp.Root,
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
                Width = 900,
                Height = 560,
            }
        );
        _ = app.PumpAndSettle();
        (Key Key, KeyModifiers Modifiers)[] keys =
        [
            (Key.Tab, default),
            .. Enumerable.Repeat((Key.F6, default(KeyModifiers)), 5),
            .. Enumerable.Repeat((Key.Tab, default(KeyModifiers)), 9),
        ];

        var seen = new List<string>();
        foreach ((Key key, KeyModifiers modifiers) in keys)
        {
            _ = app.Keyboard.Press(key, modifiers);
            _ = app.PumpAndSettle();
            AccessibilityNodeInfo focus = app.AccessibilityOf(new Element(app.Tree, app.Tree.Focus.Focused));
            seen.Add($"{key}: {focus.Role} {focus.Name}");
        }

        Assert.Fail(string.Join("\n", seen));
    }
}
