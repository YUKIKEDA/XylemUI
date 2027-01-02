using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The values that the developer tools try in place of the app's (design §12.6, "動いているアプリの値を変えて試す"): the tree shows the tried
// value whatever the app writes, and keeps what the app writes apart, so that taking the tried value away shows the app's last.
[Collection(UiThreadGroup.Name)]
public sealed class TriedStylesTests : IDisposable
{
    private static readonly Color Red = Color.FromRgb(0xFF0000);
    private static readonly Color Green = Color.FromRgb(0x00FF00);
    private static readonly Color Blue = Color.FromRgb(0x0000FF);

    private readonly UiThreadFixture _ui;

    public TriedStylesTests(UiThreadFixture ui)
    {
        _ui = ui;
        TriedStyles.SetActive(true);
    }

    public void Dispose() => TriedStyles.SetActive(false);

    /// <summary>
    /// A tried padding stays while the app writes its own, and the app's last padding comes back once the tried one is taken away: also
    /// when the app wrote the very value that was tried.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with the padding 8.
    ///
    /// Steps:
    /// - Try the padding 12; write the padding 4, or 12, as the app; take the tried one away.
    ///
    /// Expected:
    /// - The node has 12 until it is taken away, then what the app wrote. The app's code reads what it wrote at each step.
    /// </remarks>
    /// <param name="written">The padding the app writes meanwhile.</param>
    [Theory]
    [InlineData(4)]
    [InlineData(12)]
    public void Padding_StaysAsTried_AndGivesTheAppsLastBack(float written) =>
        _ui.Invoke(() =>
        {
            (UiTree tree, Element box) = NewBox();
            _ = box.Padding(8);

            TryPadding(tree, box.Node, 12);
            Assert.Equal(EdgeInsets.Px(12, 12, 12, 12), Shown(tree, box.Node).Padding);
            Assert.Equal(EdgeInsets.Px(8, 8, 8, 8), tree.WrittenStyleOf(box.Node).Padding);

            _ = box.Padding(written);
            Assert.Equal(EdgeInsets.Px(12, 12, 12, 12), Shown(tree, box.Node).Padding);
            Assert.Equal(EdgeInsets.Px(written, written, written, written), tree.WrittenStyleOf(box.Node).Padding);

            UndoPadding(tree, box.Node);
            Assert.Equal(EdgeInsets.Px(written, written, written, written), Shown(tree, box.Node).Padding);
            Assert.Equal(0, tree.Tried.Count);
        });

    /// <summary>
    /// A write of another value of the layout does not make the tried one the app's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with the padding 8.
    ///
    /// Steps:
    /// - Try the padding 12, write the margin 3 as the app, and take the tried padding away.
    ///
    /// Expected:
    /// - The box has the margin 3 with the padding 12, then with 8.
    /// </remarks>
    [Fact]
    public void Margin_WrittenOverATriedPadding_LeavesTheAppsPadding() =>
        _ui.Invoke(() =>
        {
            (UiTree tree, Element box) = NewBox();
            _ = box.Padding(8);
            TryPadding(tree, box.Node, 12);

            _ = box.Margin(3);

            Assert.Equal(3, Shown(tree, box.Node).Margin.Left.Value);
            Assert.Equal(EdgeInsets.Px(12, 12, 12, 12), Shown(tree, box.Node).Padding);
            UndoPadding(tree, box.Node);
            Assert.Equal(3, Shown(tree, box.Node).Margin.Left.Value);
            Assert.Equal(EdgeInsets.Px(8, 8, 8, 8), Shown(tree, box.Node).Padding);
        });

    /// <summary>
    /// A tried background stays while a signal writes the app's, and the look of the hovered state is tried apart from it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A red box, green while the pointer is over it.
    ///
    /// Steps:
    /// - Try blue as its background, and blue as its hovered background; write green and red as the app; take both away.
    ///
    /// Expected:
    /// - Both are blue until they are taken away; then the background is green and the hovered one red.
    /// </remarks>
    [Fact]
    public void Look_StaysAsTried_InEachState() =>
        _ui.Invoke(() =>
        {
            (UiTree tree, Element box) = NewBox();
            _ = box.Background(Red).Hovered(new PaintStyle { Background = Green });
            NodeVisual visual = tree.Nodes.GetRef(box.Node).Visual!;

            tree.Tried.Set<Paint?>(box.Node, StyleSlot.Background, "Background", _ => Blue, visual.Background);
            tree.SetBackground(box.Node, visual.Background);
            PaintStyle? hovered = visual.States!.Hovered;
            tree.Tried.Set<PaintStyle?>(box.Node, StyleSlot.Hovered, "Background", style => (style ?? default) with { Background = Blue }, hovered);
            tree.SetHoveredStyle(box.Node, hovered);
            Assert.Equal(2, tree.Tried.Count);

            _ = box.Background(Green).Hovered(new PaintStyle { Background = Red });
            Assert.Equal((Paint)Blue, visual.Background);
            Assert.Equal((Paint)Blue, visual.States.Hovered?.Background);

            Paint? written = tree.Tried.Find<Paint?>(box.Node, StyleSlot.Background)!.App;
            PaintStyle? over = tree.Tried.Find<PaintStyle?>(box.Node, StyleSlot.Hovered)!.App;
            Assert.True(tree.Tried.Unset(box.Node, StyleSlot.Background, "Background"));
            tree.SetBackground(box.Node, written);
            Assert.True(tree.Tried.Unset(box.Node, StyleSlot.Hovered, "Background"));
            tree.SetHoveredStyle(box.Node, over);
            Assert.Equal((Paint)Green, visual.Background);
            Assert.Equal((Paint)Red, visual.States.Hovered?.Background);
        });

    /// <summary>
    /// A node that is freed takes its tried values with it: the node that gets its slot has none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a tried padding and a tried background.
    ///
    /// Steps:
    /// - Remove the box, and make another node.
    ///
    /// Expected:
    /// - No value is tried, and the new node, in the same slot, has the padding it is given.
    /// </remarks>
    [Fact]
    public void FreedNode_TakesItsTriedValues() =>
        _ui.Invoke(() =>
        {
            (UiTree tree, Element box) = NewBox();
            TryPadding(tree, box.Node, 12);
            tree.Tried.Set<Paint?>(box.Node, StyleSlot.Background, "Background", _ => Blue, null);

            tree.Remove(box.Node);
            var next = new Element(tree, tree.CreateNode(new LayoutStyle()));
            _ = next.Padding(5);

            Assert.Equal(box.Node.Index, next.Node.Index);
            Assert.Equal(0, tree.Tried.Count);
            Assert.Equal(EdgeInsets.Px(5, 5, 5, 5), Shown(tree, next.Node).Padding);
        });

    /// <summary>
    /// Another scale of the window, which lays the boxes with a border out again, leaves the app's values the app's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window at 100 %, and a box with the padding 8 and a border of 1.
    ///
    /// Steps:
    /// - Try the padding 12, set the scale to 150 %, and take the tried padding away.
    ///
    /// Expected:
    /// - The box has the padding 12, and the app's code still reads 8; then it has 8.
    /// </remarks>
    [Fact]
    public void Scale_ChangedOverATriedPadding_LeavesTheAppsPadding() =>
        _ui.Invoke(() =>
        {
            (UiTree tree, Element box) = NewBox();
            _ = box.Padding(8).Border(new BorderWidths(1), new Paint(Blue));
            TryPadding(tree, box.Node, 12);

            tree.MainWindow.Scale = 1.5f;

            Assert.Equal(EdgeInsets.Px(12, 12, 12, 12), Shown(tree, box.Node).Padding);
            Assert.Equal(EdgeInsets.Px(8, 8, 8, 8), tree.WrittenStyleOf(box.Node).Padding);
            UndoPadding(tree, box.Node);
            Assert.Equal(EdgeInsets.Px(8, 8, 8, 8), Shown(tree, box.Node).Padding);
        });

    /// <summary>
    /// A direction written above a box with a tried padding leaves the app's padding the app's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with the padding 8.
    ///
    /// Steps:
    /// - Try the padding 12, make the box's parent right to left, and take the tried padding away.
    ///
    /// Expected:
    /// - The box is right to left with the padding 12, and the app's code still reads 8; then it has 8, and is still right to left.
    /// </remarks>
    [Fact]
    public void Direction_ChangedOverATriedPadding_LeavesTheAppsPadding() =>
        _ui.Invoke(() =>
        {
            (UiTree tree, Element box) = NewBox();
            _ = box.Padding(8);
            TryPadding(tree, box.Node, 12);

            tree.SetDirection(tree.Nodes.GetRef(box.Node).Parent, Direction.Rtl);

            Assert.Equal((EdgeInsets.Px(12, 12, 12, 12), true), (Shown(tree, box.Node).Padding, Shown(tree, box.Node).RightToLeft));
            Assert.Equal(EdgeInsets.Px(8, 8, 8, 8), tree.WrittenStyleOf(box.Node).Padding);
            UndoPadding(tree, box.Node);
            Assert.Equal((EdgeInsets.Px(8, 8, 8, 8), true), (Shown(tree, box.Node).Padding, Shown(tree, box.Node).RightToLeft));
        });

    private static (UiTree Tree, Element Box) NewBox()
    {
        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(new LayoutStyle());
        return (tree, new Element(tree, Box(tree, root, new LayoutStyle())));
    }

    private static ref readonly LayoutStyle Shown(UiTree tree, NodeHandle node) => ref tree.Nodes.GetRef(node).Layout.Style;

    private static void TryPadding(UiTree tree, NodeHandle node, float padding)
    {
        LayoutStyle app = tree.WrittenStyleOf(node);
        tree.Tried.Set(node, StyleSlot.Layout, "Padding", style => style with { Padding = EdgeInsets.Px(padding, padding, padding, padding) }, app);
        tree.SetStyle(node, app);
    }

    private static void UndoPadding(UiTree tree, NodeHandle node)
    {
        LayoutStyle app = tree.WrittenStyleOf(node);
        Assert.True(tree.Tried.Unset(node, StyleSlot.Layout, "Padding"));
        tree.SetStyle(node, app);
    }
}
