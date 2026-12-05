using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// What row B1's Core changes give the accessibility tree (design §13.1, "The button group"), read in a headless app: the state that
// can be checked, and a node that has the focus while disabled.
public sealed partial class AccessibilityTests
{
    /// <summary>
    /// The app's Checkable reaches the node's states beside Checked, and leaves the other states as they are (design §13.1, "The
    /// state that can be checked").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three buttons: "Bold" Checkable, "Italic" Checkable and Checked, "Plain" with no state.
    ///
    /// Steps:
    /// - Read each one's states.
    ///
    /// Expected:
    /// - Checkable; Checkable and Checked; none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Checkable_ReachesTheStates_BesideChecked()
    {
        Element bold = default;
        Element italic = default;
        Element plain = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            bold = Button("Bold", SemanticsStates.Checkable);
            italic = Button("Italic", SemanticsStates.Checkable | SemanticsStates.Checked);
            plain = Button("Plain", SemanticsStates.None);
            return Column(bold, italic, plain);
        });
        _ = app.PumpAndSettle();

        Assert.Equal(
            [SemanticsStates.Checkable, SemanticsStates.Checkable | SemanticsStates.Checked, SemanticsStates.None],
            new[] { bold, italic, plain }.Select(e => app.AccessibilityOf(e).States)
        );

        static Element Button(string name, SemanticsStates states) =>
            Box()
                .Height(10)
                .Accessible(
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.Button,
                        Name = name,
                        States = states,
                    }
                );
    }

    /// <summary>
    /// A node that has the focus while disabled is both disabled and focused in the accessibility tree (design §13.1, "Focusable
    /// while disabled"): a day of a calendar that cannot be chosen is read as unavailable where the focus is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable button "Day" disabled by its own mark, with <c>FocusableWhenDisabled</c>.
    ///
    /// Steps:
    /// - Focus it, settle, and read its node.
    ///
    /// Expected:
    /// - Focus is taken; the node is disabled, focused, and focusable.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusableWhenDisabled_IsDisabledAndFocused()
    {
        Element day = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            day = Box()
                .Height(10)
                .Focusable()
                .Disabled()
                .FocusableWhenDisabled()
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "Day" });
            return Column(day);
        });
        _ = app.PumpAndSettle();

        bool focused = day.Focus();
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo node = app.AccessibilityOf(day);

        Assert.True(focused);
        Assert.Equal((true, true, true), (node.IsDisabled, node.IsFocused, node.IsFocusable));
    }
}
