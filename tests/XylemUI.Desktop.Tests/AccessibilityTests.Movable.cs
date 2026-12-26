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

    /// <summary>
    /// A content keeps the ids of its nodes when what held its old place goes away in the same frame, and when its new place is under a
    /// node made in that frame; its disabled state is that of the new place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Show whose parts are the groups "first" and "second", each with a place of one content; the second is disabled. The content is
    ///   a group "panel" with a button "run" in it. The tree made.
    ///
    /// Steps:
    /// - Switch the Show, and back. After each, settle, and compare the tree with one made from scratch.
    ///
    /// Expected:
    /// - The panel is under the part's group, and the panel and the button have the ids they had at first. The trees are the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MovableContent_OutOfAGroupThatGoesAway_KeepsItsIds()
    {
        var first = Signal.Create(true);
        Element panel = default;
        Element run = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var content = MovableContent.Create(() =>
                panel = Column(run = Box().Width(20).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "run" }))
                    .Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "panel" })
            );
            Element Part(string name) => Column(content.Place()).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = name });
            return Column(Show(first, () => Part("first"), () => Part("second").Disabled(true)));
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        (AccessibilityNodeId, AccessibilityNodeId) ids = (tree.Find(panel.Node)!.Id, tree.Find(run.Node)!.Id);

        first.Set(false);
        Check("second");
        first.Set(true);
        Check("first");

        void Check(string parent)
        {
            _ = app.PumpAndSettle();
            AssertEachNodeOnce(tree);
            AssertSameAsATreeMadeFromScratch(app);
            Assert.Equal(parent, tree.Find(panel.Node)!.Parent!.Name);
            Assert.Equal(ids, (tree.Find(panel.Node)!.Id, tree.Find(run.Node)!.Id));
        }
    }

    /// <summary>
    /// A node in a content that another node owns follows what happens around the content's new place, and a move keeps its id.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group "owner", and two groups "left" and "right" with a Show in each. The content is a button "run" that the owner owns, in a
    ///   column, placed in the left group; the tree made.
    ///
    /// Steps:
    /// - Move it to the right group. Hide the right group, and show it again. After each, settle, and compare the tree with one
    ///   made from scratch.
    ///
    /// Expected:
    /// - The button is under the owner with the id it had after the move, in no place while the group is hidden, then under the
    ///   owner. The trees are the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MovableContent_WithANodeOwned_FollowsItsNewPlace()
    {
        var left = Signal.Create(true);
        var right = Signal.Create(false);
        var visible = Signal.Create(Visibility.Visible);
        Element run = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element owner = Named("owner", SemanticsRole.Group);
            var content = MovableContent.Create(() => Column(run = Named("run", SemanticsRole.Button).AccessibleOwner(Signal.Create(owner))));
            Element Group(string name, Signal<bool> shown) =>
                Column(Show(shown, () => Column(content.Place()))).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = name });
            return Column(owner, Group("left", left), Group("right", right).Visibility(visible));
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityNodeId id = tree.Find(run.Node)!.Id;
        Assert.Equal("owner", tree.Find(run.Node)!.Parent!.Name);

        right.Set(true);
        left.Set(false);
        Check("owner");
        Assert.Equal(id, tree.Find(run.Node)!.Id);
        visible.Set(Visibility.Hidden);
        Check(null);
        visible.Set(Visibility.Visible);
        Check("owner");

        void Check(string? parent)
        {
            _ = app.PumpAndSettle();
            AssertEachNodeOnce(tree);
            AssertSameAsATreeMadeFromScratch(app);
            Assert.Equal(parent, tree.Find(run.Node)?.Parent?.Name);
        }
    }
}
