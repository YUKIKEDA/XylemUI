using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The live setting of a text (design §4.4.1, "Live regions"; Issue #1740): a text is a node of its own, or the name of the node it is
// in, so a setting on it is no error of a node with no role (AccessibilityLiveTests of XylemUI.Core.Tests).
public sealed partial class AccessibilityTests
{
    /// <summary>
    /// A live setting on a text is no error, neither on a text of its own nor on one inside a node that takes its name from its
    /// content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a text "alone" with the setting Polite, and a box with the role Button that holds a box with no role, which
    ///   holds a text "name" with the setting Polite; the tree made.
    ///
    /// Steps:
    /// - Read the nodes.
    ///
    /// Expected:
    /// - The first text's node is Polite; the button's name is "name", and the text in it has no node.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LiveOnAText_IsNoError()
    {
        var polite = new AccessibilityInfo { Live = SemanticsLive.Polite };
        Element alone = default;
        Element button = default;
        Element name = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            alone = Elements.Text("alone").Accessible(polite);
            name = Elements.Text("name").Accessible(polite);
            button = Box(Box(name)).Accessible(new AccessibilityInfo { Role = SemanticsRole.Button });
            return Column(alone, button);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        Assert.Equal(SemanticsLive.Polite, tree.Find(alone.Node)!.Live);
        Assert.Equal("name", tree.Find(button.Node)!.Name);
        Assert.Null(tree.Find(name.Node));
    }
}
