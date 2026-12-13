using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The group box (row B3, design §13.1, "The container group", "GroupBox") in a headless window: its role and the node that names it.
// Its header's access key needs laid-out text, in XylemUI.Desktop.Tests (ContainerAccessKeyTests).
public sealed class GroupBoxTests
{
    /// <summary>
    /// The group box is a group labelled by its header, which takes no focus (design §13.1, "a11y").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group box of a header box that assistive technology reads as the text "Options", and a content of a focusable box.
    ///
    /// Steps:
    /// - Read the group box's role, its name, the nodes that name it, and whether it can take the focus.
    ///
    /// Expected:
    /// - Group, named "Options" by the header, which labels it; no focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GroupBox_IsAGroup_NamedByItsHeader()
    {
        Element header = default;
        Element group = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            group = GroupBox(
                header = Box().Width(50).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Text, Name = "Options" }),
                Box().Width(50).Height(20).Focusable()
            )
        );
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo info = app.AccessibilityOf(group);

        Assert.Equal((SemanticsRole.Group, "Options", false), (info.Role, info.Name, info.IsFocusable));
        Assert.Equal([header], info.LabelledBy);
    }
}
