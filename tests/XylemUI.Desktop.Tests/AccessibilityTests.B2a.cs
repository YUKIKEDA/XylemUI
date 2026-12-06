using System.Numerics;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// What row B2a's Core changes give the accessibility tree (design §13.1, "The selection group", "What Core adds"), read in a headless
// app: the boxes of nodes that a transform moves, as a slider's thumb is moved, and the text of what kind of part a node is, as a
// rating's.
public sealed partial class AccessibilityTests
{
    private static readonly string[] SwatchNames = ["a", "b", "c"];

    /// <summary>
    /// A node a transform moves has its box where it is drawn, and a new transform moves the box at the next frame with no layout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a 20 × 20 box with the role Slider, the accessibility tree made.
    ///
    /// Steps:
    /// - Move the box 30 right by a transform, settle, read its box; move it 70 right and 5 down, settle, read it again.
    ///
    /// Expected:
    /// - (30, 0, 20, 20); then (70, 5, 20, 20), as the frames place it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transform_MovesTheBox()
    {
        Element thumb = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(thumb = Box().Width(20).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Slider, Name = "t" }))
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();

        app.Tree.SetTransform(thumb.Node, Matrix3x2.CreateTranslation(30, 0));
        _ = app.PumpAndSettle();
        Rect first = app.AccessibilityOf(thumb).Bounds;
        app.Tree.SetTransform(thumb.Node, Matrix3x2.CreateTranslation(70, 5));
        _ = app.PumpAndSettle();

        Assert.Equal(new Rect(30, 0, 20, 20), first);
        Assert.Equal(new Rect(70, 5, 20, 20), app.AccessibilityOf(thumb).Bounds);
        Assert.Equal(app.Frames.WindowBox(thumb.Node), app.AccessibilityOf(thumb).Bounds);
    }

    /// <summary>
    /// A transform of a node with no role, between a node and the node above it in the tree, moves the node's box as it is drawn: a
    /// scale about the center of the transformed node's box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a 100 × 100 box with no role, holding a 20 × 20 box with the role Button at its top left.
    ///
    /// Steps:
    /// - Scale the outer box by 2 about its center; settle; read the button's box and the box the frames draw.
    ///
    /// Expected:
    /// - (-50, -50, 40, 40), the box the frames draw.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transform_OfANodeWithNoRole_MovesTheBoxesBelow()
    {
        Element outer = default;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                outer = Box(button = Box().Width(20).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "b" }))
                    .Width(100)
                    .Height(100)
            )
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();

        app.Tree.SetTransform(outer.Node, Matrix3x2.CreateScale(2));
        _ = app.PumpAndSettle();

        Assert.Equal(new Rect(-50, -50, 40, 40), app.AccessibilityOf(button).Bounds);
        Assert.Equal(app.Frames.WindowBox(button.Node), app.AccessibilityOf(button).Bounds);
    }

    /// <summary>
    /// A transform that turns a node takes its box around the four turned corners, as the frames draw it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a 40 × 20 box with the role Slider, the accessibility tree made.
    ///
    /// Steps:
    /// - Turn the box a quarter turn about its center; settle; read its box and the box the frames draw.
    ///
    /// Expected:
    /// - The two boxes equal, 20 wide and 40 tall about the same center (10, -10, 20, 40).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transform_ThatTurns_TakesTheCorners()
    {
        Element thumb = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(thumb = Box().Width(40).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Slider, Name = "t" }))
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();

        app.Tree.SetTransform(thumb.Node, Matrix3x2.CreateRotation(MathF.PI / 2));
        _ = app.PumpAndSettle();
        Rect bounds = app.AccessibilityOf(thumb).Bounds;

        Assert.Equal(app.Frames.WindowBox(thumb.Node), bounds);
        Assert.Equal(
            (10f, -10f, 20f, 40f),
            (MathF.Round(bounds.X, 3), MathF.Round(bounds.Y, 3), MathF.Round(bounds.Width, 3), MathF.Round(bounds.Height, 3))
        );
    }

    /// <summary>
    /// The transforms of a node and of a node with no role above it add up, the node's first, as the frames draw them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a 100 × 100 box with no role, holding a 20 × 20 box with the role Button at its top left.
    ///
    /// Steps:
    /// - Move the outer box 10 right; scale the button by 2 about its center; settle; read the button's box.
    ///
    /// Expected:
    /// - (0, -10, 40, 40), the box the frames draw.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transforms_OfTheNodeAndAnAncestor_AddUp()
    {
        Element outer = default;
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                outer = Box(button = Box().Width(20).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "b" }))
                    .Width(100)
                    .Height(100)
            )
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();

        app.Tree.SetTransform(outer.Node, Matrix3x2.CreateTranslation(10, 0));
        app.Tree.SetTransform(button.Node, Matrix3x2.CreateScale(2));
        _ = app.PumpAndSettle();

        Assert.Equal(new Rect(0, -10, 40, 40), app.AccessibilityOf(button).Bounds);
        Assert.Equal(app.Frames.WindowBox(button.Node), app.AccessibilityOf(button).Bounds);
    }

    /// <summary>
    /// The text of what kind of part a node is goes to its node of the accessibility tree, a change of it reaches the node at the
    /// next frame, and freeing the node takes it away; a node with none makes no side object for it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of two 20 × 20 boxes with the role Slider, the accessibility tree made.
    ///
    /// Steps:
    /// - Give the first the text "Rating Slider", settle, read both nodes; give it "評価スライダー", settle, read it; remove the
    ///   first box from the tree, read the text the tree keeps for it.
    ///
    /// Expected:
    /// - "Rating Slider", and none with no side object for the second; "評価スライダー"; none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RoleDescription_GoesToTheNode_AndGoesWithIt()
    {
        Element first = default;
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                first = Box().Width(20).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Slider, Name = "a" }),
                second = Box().Width(20).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Slider, Name = "b" })
            )
        );
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        app.Tree.SetAccessibilityRoleDescription(first.Node, "Rating Slider");
        _ = app.PumpAndSettle();
        string? written = tree.Find(first.Node)!.RoleDescription;
        AccessibilityNode other = tree.Find(second.Node)!;
        app.Tree.SetAccessibilityRoleDescription(first.Node, "評価スライダー");
        _ = app.PumpAndSettle();
        string? changed = tree.Find(first.Node)!.RoleDescription;
        Handle<UiNode> gone = first.Node;
        app.Tree.Remove(gone);
        _ = app.PumpAndSettle();

        Assert.Equal(("Rating Slider", "評価スライダー"), (written, changed));
        Assert.Equal((null, null), (other.RoleDescription, other.More));
        Assert.Null(app.Tree.AccessibilityRoleDescriptionOf(gone));
    }

    /// <summary>
    /// A swatch with no NameOf takes its name from the text of its element (design §13.1, "Swatch picker"), as a radio button does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A swatch picker of "a", "b", "c", each swatch a box holding the value's text, with no NameOf.
    ///
    /// Steps:
    /// - Read the name of the second swatch.
    ///
    /// Expected:
    /// - "b".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Swatch_WithNoNameOf_IsNamedByItsText()
    {
        Element picker = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            picker = XylemUI.Primitives.Primitive.SwatchPicker(Signal.Create<string?>(null), SwatchNames, n => Box(Elements.Text(n)))
        );
        _ = app.PumpAndSettle();

        Handle<UiNode> second = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(picker.Node).FirstChild).NextSibling;

        Assert.Equal("b", app.AccessibilityOf(new Element(app.Tree, second)).Name);
    }
}
