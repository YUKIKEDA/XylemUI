using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The window of samples/Selection, run headless with the sample's root function: its tree select, which the NVDA test
// SampleSpeechTests.Selection_TreeSelect_ReadsTheTreeAndItsChecks walks with the same keys (PR #1643).
public sealed class SelectionSampleTests
{
    /// <summary>
    /// The sample's tree select gives a screen reader what the NVDA test reads: a combo box named Folders that opens a tree, the
    /// focus on the first row at level 1, the rows' check boxes with their states, the folder that cannot be chosen disabled, and the
    /// tags that leave the box when Space clears their folder.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root function under the Fluent theme, in a window of 560 by 640.
    ///
    /// Steps:
    /// - Read the last combo box; focus it and press Alt+Down; read the focused row and the check boxes; Space, read Documents' check
    ///   box and the tags; Space, read them again; Escape.
    ///
    /// Expected:
    /// - A combo box "Folders" that opens a tree, collapsed, with the tag 2026; expanded after Alt+Down, and the focus on Documents at
    ///   level 1, place 1.
    /// - The check boxes Documents (mixed), Archive (disabled), and Pictures; after Space, Documents checked and the tags 2026 and
    ///   Letters; after the second Space, not checked and no tag.
    /// - After Escape, the focus on the combo box, collapsed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sample_TreeSelect_GivesTheTreeAndItsChecks()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            global::Selection.SelectionApp.Root,
            Options(Light) with
            {
                Width = 560,
                Height = 640,
            }
        );
        _ = app.PumpAndSettle();
        Element box = app.FindByRole(SemanticsRole.ComboBox)[^1];
        AccessibilityNodeInfo closed = app.AccessibilityOf(box);
        int tags = app.FindAll("2026").Count;

        _ = app.Focus(box);
        _ = app.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo row = app.FindByRole(SemanticsRole.TreeItem).Select(app.AccessibilityOf).Single(i => i.IsFocused);
        string checks = Checks(app);
        bool open = app.AccessibilityOf(box).IsExpanded == true;
        _ = app.Keyboard.Press(Key.Space);
        _ = app.PumpAndSettle();
        (string, int, int) on = (Checks(app), app.FindAll("2026").Count, app.FindAll("Letters").Count);
        _ = app.Keyboard.Press(Key.Space);
        _ = app.PumpAndSettle();
        (string, int, int) off = (Checks(app), app.FindAll("2026").Count, app.FindAll("Letters").Count);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal(("Folders", SemanticsPopup.Tree, false, 1), (closed.Name, closed.Popup, closed.IsExpanded, tags));
        Assert.True(open);
        Assert.Equal(("Documents", 1, 1), (row.Name, row.Level, row.PositionInSet));
        Assert.Equal("Documents Mixed, Archive None disabled, Pictures None", checks);
        Assert.Equal(("Documents Checked, Archive None disabled, Pictures None", 1, 1), on);
        Assert.Equal(("Documents None, Archive None disabled, Pictures None", 0, 0), off);
        Assert.Equal((true, false), (app.AccessibilityOf(box).IsFocused, app.AccessibilityOf(box).IsExpanded));
    }

    // The tree's check boxes, each its name, its states, and whether it is disabled.
    private static string Checks(HeadlessApp app) =>
        string.Join(
            ", ",
            app.FindByRole(SemanticsRole.CheckBox)
                .Select(app.AccessibilityOf)
                .Where(i => i.Name is "Documents" or "Archive" or "Pictures")
                .Select(i => $"{i.Name} {i.States}{(i.IsDisabled ? " disabled" : string.Empty)}")
        );
}
