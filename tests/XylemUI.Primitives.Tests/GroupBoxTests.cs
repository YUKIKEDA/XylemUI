using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The group box (row B3, design §13.1, "The container group", "GroupBox") in a headless window: its role and name, and the access
// key of its header.
public sealed class GroupBoxTests
{
    /// <summary>
    /// The group box is a group named by its header, which takes no focus (design §13.1, "a11y").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group box of the header "_Options" and a content of a focusable box.
    ///
    /// Steps:
    /// - Read the group box's role, name, the nodes that name it, and whether it can take the focus.
    ///
    /// Expected:
    /// - Group, named "Options" by the header; no focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GroupBox_IsAGroup_NamedByItsHeader()
    {
        Element header = default;
        Element group = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            group = GroupBox(header = AccessText("_Options"), Box().Width(50).Height(20).Focusable())
        );
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo info = app.AccessibilityOf(group);

        Assert.Equal((SemanticsRole.Group, "Options", false), (info.Role, info.Name, info.IsFocusable));
        Assert.Equal([header], info.LabelledBy);
    }

    /// <summary>
    /// The access key of the header gives the focus to the first node of the content in the order of Tab, skipping a disabled one;
    /// with no such node, or with the group box hidden, the key does nothing (design §13.1, "Keys").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column: a focusable box, focused; a group box "_Options" whose content is a disabled focusable box and two focusable
    ///   boxes; a group box "_Empty" whose content takes no focus; a group box "_Gone" with a focusable box, hidden.
    ///
    /// Steps:
    /// - Alt+O; read the focus. Focus the first box; Alt+E; Alt+G; read the focus and what each press returned.
    ///
    /// Expected:
    /// - The second box of "Options" focused; the first box still focused, Alt+E and Alt+G not taken.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessKey_FocusesTheFirstNodeOfTheContent()
    {
        Element start = default;
        Element second = default;
        Element hidden = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                start = Box().Width(50).Height(20).Focusable(),
                GroupBox(
                    AccessText("_Options"),
                    Column(
                        Box().Width(50).Height(20).Focusable().Disabled(),
                        second = Box().Width(50).Height(20).Focusable(),
                        Box().Width(50).Height(20).Focusable()
                    )
                ),
                GroupBox(AccessText("_Empty"), Box().Width(50).Height(20)),
                hidden = GroupBox(AccessText("_Gone"), Box().Width(50).Height(20).Focusable())
            )
        );
        app.Tree.SetStyle(hidden.Node, app.Tree.Nodes.GetRef(hidden.Node).Layout.Style with { Hidden = true });
        _ = app.PumpAndSettle();
        _ = app.Focus(start);

        _ = app.Keyboard.Press(Key.O, KeyModifiers.Alt);
        bool moved = app.Tree.Focus.Focused == second.Node;
        _ = app.Focus(start);
        bool empty = app.Keyboard.Press(Key.E, KeyModifiers.Alt);
        bool gone = app.Keyboard.Press(Key.G, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        Assert.True(moved);
        Assert.Equal((false, false, true), (empty, gone, app.Tree.Focus.Focused == start.Node));
    }
}
