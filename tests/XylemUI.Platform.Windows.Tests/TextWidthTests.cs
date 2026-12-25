using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Platform.Windows.Tests;

// The width of a text that is no node (UiTree.TextWidth; design §13.1, "多段の Select（Cascader）"), with the system's fonts and their
// fallback: the cascader's columns fit their texts by it, so it is the width a text leaf takes.
[Collection(UiThreadGroup.Name)]
public sealed class TextWidthTests(UiThreadFixture ui)
{
    private static readonly TextLanguage Japanese = TextLanguage.FromTag("ja");

    // A text of a list of texts, one delegate for every call, so that a call allocates none.
    private static readonly Func<string[], int, string> TextAt = static (list, i) => list[i];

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

            PerformanceAssert.EndBackgroundGc();
            long before = GC.GetAllocatedBytesForCurrentThread();
            foreach (string text in texts)
            {
                _ = tree.TextWidth(row, text, Japanese);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(0, allocated);
            Assert.False(tree.MeasuringLeafHoldsAResult);
        });

    /// <summary>
    /// Of more texts than are measured whole, the widest is found by the estimate: a widest text far down the list, which the
    /// estimate puts among the 64 it finds widest, gives its measured width; the estimate is near each text's width; and, warm, the
    /// estimating and measuring allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As above at 14 px; 1,000 texts "区 N 市町村 Item", whose 900th is "東京都千代田区丸の内一丁目 Marunouchi".
    ///
    /// Steps:
    /// - Find the widest of the texts twice, counting the bytes of the second; measure the 900th; estimate each text of the first
    ///   test.
    ///
    /// Expected:
    /// - The widest is the 900th's width; 64 texts are measured; 0 bytes; each estimate is within 10 % of the width.
    /// </remarks>
    [Fact]
    public void WidestText_OfALongList_FindsTheWidestByTheEstimate() =>
        ui.Invoke(() =>
        {
            using var fonts = new DirectWriteFontProvider();
            using var context = new TextContext(fonts);
            (UiTree tree, NodeHandle root, NodeHandle row, NodeHandle leaf) = Build(context, 14);
            tree.SetText(leaf, "a");
            LayOut(tree, root);
            string[] texts = new string[1_000];
            for (int i = 0; i < texts.Length; i++)
            {
                texts[i] = $"区 {i} 市町村 Item";
            }

            texts[899] = "東京都千代田区丸の内一丁目 Marunouchi";
            _ = tree.WidestText(row, texts, texts.Length, TextAt, Japanese, float.PositiveInfinity);
            int measured = tree.TextsMeasured;
            PerformanceAssert.EndBackgroundGc();
            long before = GC.GetAllocatedBytesForCurrentThread();
            float widest = tree.WidestText(row, texts, texts.Length, TextAt, Japanese, float.PositiveInfinity);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(UiTree.MeasuredOfEstimated, tree.TextsMeasured - measured);
            Assert.Equal(0, allocated);
            Assert.Equal(tree.TextWidth(row, texts[899], Japanese), widest);
            foreach (string text in Texts[..3])
            {
                float width = tree.TextWidth(row, text, Japanese);
                Assert.InRange(tree.TextEstimate(row, text, Japanese), width * 0.9f, width * 1.1f);
            }
        });

    /// <summary>
    /// The texts are measured whole up to the limit and by the estimate above it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As above at 14 px; lists of 500 and 501 texts "Item N".
    ///
    /// Steps:
    /// - Find the widest of each, counting the texts measured.
    ///
    /// Expected:
    /// - 500 measured of 500; 64 of 501.
    /// </remarks>
    [Fact]
    public void WidestText_AtTheLimit_MeasuresAllThenTheEstimatesWidest() =>
        ui.Invoke(() =>
        {
            using var fonts = new DirectWriteFontProvider();
            using var context = new TextContext(fonts);
            (UiTree tree, _, NodeHandle row, _) = Build(context, 14);
            (int Count, int Expected)[] cases =
            [
                (UiTree.MeasuredWhole, UiTree.MeasuredWhole),
                (UiTree.MeasuredWhole + 1, UiTree.MeasuredOfEstimated),
            ];
            foreach ((int count, int expected) in cases)
            {
                string[] texts = new string[count];
                for (int i = 0; i < count; i++)
                {
                    texts[i] = $"Item {i}";
                }

                int before = tree.TextsMeasured;
                _ = tree.WidestText(row, texts, count, TextAt, Japanese, float.PositiveInfinity);

                Assert.Equal(expected, tree.TextsMeasured - before);
            }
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
