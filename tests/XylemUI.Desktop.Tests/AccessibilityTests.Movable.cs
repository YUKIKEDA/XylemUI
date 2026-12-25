using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// A movable content in the accessibility tree (row RP1, design §2.7, "移せる中身").
public sealed partial class AccessibilityTests
{
    /// <summary>
    /// A move keeps the ids of the content's nodes, and puts them under the new place's parent; shown nowhere they are not in the tree,
    /// and come back as a hidden page's do.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two groups, "left" and "right", with a Show in each. The content is a button "run" in a column, placed in the left group; the
    ///   tree made.
    ///
    /// Steps:
    /// - Move it to the right group; take it away; put it in the left one. After each, settle, and compare the tree with one made from
    ///   scratch.
    ///
    /// Expected:
    /// - The button is under "right" with the id it had, then in no place, then under "left". The trees are the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MovableContent_KeepsItsIds_UnderTheNewParent()
    {
        var left = Signal.Create(true);
        var right = Signal.Create(false);
        Element run = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var content = MovableContent.Create(() =>
                Column(run = Box().Width(20).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "run" }))
            );
            Element Group(string name, Signal<bool> shown) =>
                Column(Show(shown, () => Column(content.Place()))).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = name });
            return Column(Group("left", left), Group("right", right));
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityNodeId id = tree.Find(run.Node)!.Id;
        Assert.Equal("left", tree.Find(run.Node)!.Parent!.Name);

        right.Set(true);
        left.Set(false);
        Check("right");
        Assert.Equal(id, tree.Find(run.Node)!.Id);
        right.Set(false);
        Check(null);
        left.Set(true);
        Check("left");

        void Check(string? parent)
        {
            _ = app.PumpAndSettle();
            AssertEachNodeOnce(tree);
            AssertSameAsATreeMadeFromScratch(app);
            Assert.Equal(parent, tree.Find(run.Node)?.Parent?.Name);
        }
    }
}
