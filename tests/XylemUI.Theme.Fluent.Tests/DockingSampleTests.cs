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
    /// - Press Tab once, F6 five times, Tab three times, Enter on the folded name, Shift+Tab three times, and Space on Auto Hide; read
    ///   the role and the name of the focus after each.
    ///
    /// Expected:
    /// - Tab: the tab "Explorer". F6: the fields of Output, README.md, and Theme.cs, the tab "Explorer" again, and the field of Output.
    /// - Tab: the two splitters, and the folded name "Properties". Enter: the field of Properties. Shift+Tab: Close, More, and Auto Hide
    ///   of its title row. Space: the field of Properties, in the group at the edge.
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
            .. Enumerable.Repeat((Key.Tab, default(KeyModifiers)), 3),
            (Key.Enter, default),
            .. Enumerable.Repeat((Key.Tab, KeyModifiers.Shift), 3),
            (Key.Space, default),
        ];

        var seen = new List<string>();
        foreach ((Key key, KeyModifiers modifiers) in keys)
        {
            _ = app.Keyboard.Press(key, modifiers);
            _ = app.PumpAndSettle();
            AccessibilityNodeInfo focus = app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused));
            seen.Add($"{key}: {focus.Role} {focus.Name}");
        }

        Assert.Equal(
            [
                "Tab: TabItem Explorer",
                "F6: Edit Note of Output",
                "F6: Edit Note of README.md",
                "F6: Edit Note of Theme.cs",
                "F6: TabItem Explorer",
                "F6: Edit Note of Output",
                "Tab: Separator Bottom",
                "Tab: Separator Documents",
                "Tab: Button Properties",
                "Enter: Edit Note of Properties",
                "Tab: Button Close",
                "Tab: Button More",
                "Tab: Button Auto Hide",
                "Space: Edit Note of Properties",
            ],
            seen
        );
    }
}
