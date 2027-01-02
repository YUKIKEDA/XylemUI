using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The window of samples/Columns, run headless with the sample's root function: the Tab stops that the NVDA test
// SampleSpeechTests.Cascader_OpenedWithTheKeys_ReadsTheBoxAndTheItems presses to reach the cascader (PR #1680).
public sealed class ColumnsSampleTests
{
    /// <summary>
    /// From the window's start, Tab reaches the column view's row and then the cascader's box, and Down opens the columns on the chosen
    /// item, which is selected: the stops and the state that the NVDA test reads.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app, light, of samples/Columns' root at the sample's size of 640 x 420, settled.
    ///
    /// Steps:
    /// - Press Tab twice, reading the role and the name of the focused node after each; press Down and read the focused node.
    ///
    /// Expected:
    /// - A tree item, the column view's row of the path, after the first; the combo box "Music / Albums" after the second.
    /// - After Down: the tree item Albums, level 2, focused, selectable and selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sample_Tab_ReachesTheColumnViewThenTheCascader()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            global::Columns.ColumnsApp.Root,
            Options(Light) with
            {
                Width = 640,
                Height = 420,
            }
        );
        _ = app.PumpAndSettle();
        var stops = new List<(SemanticsRole Role, string? Name)>();
        for (int i = 0; i < 2; i++)
        {
            _ = app.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
            AccessibilityNodeInfo focused = app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused));
            stops.Add((focused.Role, focused.Name));
        }

        _ = app.Keyboard.Press(Key.Down);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo opened = app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused));

        string seen = string.Join(", ", stops);
        Assert.True(stops[0].Role == SemanticsRole.TreeItem, seen);
        Assert.True(stops[1] == (SemanticsRole.ComboBox, "Music / Albums"), seen);
        Assert.Equal((SemanticsRole.TreeItem, "Albums", 2), (opened.Role, opened.Name, opened.Level));
        Assert.Equal(SemanticsStates.Selectable | SemanticsStates.Selected, opened.States & (SemanticsStates.Selectable | SemanticsStates.Selected));
    }
}
