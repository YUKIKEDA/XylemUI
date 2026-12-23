using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Platform.Windows.Tests;

// The width of a text that is no node (UiTree.TextWidth; design §13.1, "多段の Select（Cascader）"), with the system's fonts and their
// fallback: the cascader's columns fit their texts by it, so it is the width a text leaf takes.
[Collection(UiThreadGroup.Name)]
public sealed class TextWidthTests(UiThreadFixture ui)
{
    private static readonly TextLanguage Japanese = TextLanguage.FromTag("ja");

    private static readonly string[] Texts = ["Tokyo Metropolis", "東京都千代田区", "Shibuya 渋谷区 2-24", "Flags 🇯🇵 and a family 👨‍👩‍👧"];

    /// <summary>
    /// A text measured under a node is as wide as a text leaf of the same text under it, at the node's two sizes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with the system's fonts: a column 2000 wide, a row in it that gives its leaves 14 px, or 21 px (1.5 times), in Segoe UI
    ///   Variable at 400, and a text leaf in the row that takes the row's style, in Japanese.
    ///
    /// Steps:
    /// - For a Latin text, a Japanese one, a mixed one, and one of emoji, set the leaf's text, lay out, and measure the text under
    ///   the row.
    ///
    /// Expected:
    /// - The width measured equals the leaf's width, for each text at each size.
    /// </remarks>
    /// <param name="size">The row's font size.</param>
    [Theory]
    [InlineData(14f)]
    [InlineData(21f)]
    public void Width_EqualsALeafsWidth(float size) =>
        ui.Invoke(() =>
        {
            using var fonts = new DirectWriteFontProvider();
            using var context = new TextContext(fonts);
            (UiTree tree, NodeHandle root, NodeHandle row, NodeHandle leaf) = Build(context, size);
            foreach (string text in Texts)
            {
                tree.SetText(leaf, text);
                LayOut(tree, root);

                Assert.Equal(tree.GetRect(leaf).Width, tree.TextWidth(row, text, Japanese));
            }
        });

    /// <summary>
    /// Measuring keeps nothing of the texts and, warm, allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As above at 14 px; 10,000 texts made before, the longest first, and measured once to warm the arrays.
    ///
    /// Steps:
    /// - Measure the 10,000 texts again, counting the bytes allocated on the thread.
    ///
    /// Expected:
    /// - 0 bytes; the measuring leaf's caches hold no result after.
    /// </remarks>
    [Fact]
    public void Measuring_KeepsNothing_AndAllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var fonts = new DirectWriteFontProvider();
            using var context = new TextContext(fonts);
            (UiTree tree, NodeHandle root, NodeHandle row, NodeHandle leaf) = Build(context, 14);
            tree.SetText(leaf, "a");
            LayOut(tree, root);
            string[] texts = new string[10_000];
            for (int i = 0; i < texts.Length; i++)
            {
                texts[i] = $"区 {texts.Length - i} 市町村 Item";
            }

            foreach (string text in texts)
            {
                _ = tree.TextWidth(row, text, Japanese);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            foreach (string text in texts)
            {
                _ = tree.TextWidth(row, text, Japanese);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(0, allocated);
            Assert.False(tree.MeasuringLeafHoldsAResult);
        });

    private static (UiTree Tree, NodeHandle Root, NodeHandle Row, NodeHandle Leaf) Build(TextContext context, float size)
    {
        var tree = new UiTree(context);
        NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
        NodeHandle row = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Row });
        tree.AppendChild(root, row);
        tree.SetTextStyleField(
            row,
            new InheritedTextStyle
            {
                Fields = TextStyleFields.Family | TextStyleFields.Size | TextStyleFields.Weight,
                Family = "Segoe UI Variable",
                Size = size,
                Weight = FontWeight.Normal,
            }
        );
        NodeHandle leaf = tree.CreateTextNode(new LayoutStyle(), new TextStyle(FontRequest.Default, 14, Japanese, float.NaN), TextStyleFields.None);
        tree.AppendChild(row, leaf);
        return (tree, root, row, leaf);
    }

    private static void LayOut(UiTree tree, NodeHandle root)
    {
        Invalidation.NotifyWindowResized(tree, root, new Size(2000, 1000));
        LayoutEngine.RunLayoutPass(tree);
    }
}
