using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Text.Tests;

// A layout of a text leaf whose text changed allocates nothing (design §11.3, Issue #2489), also in code the JIT has not optimized:
// the test projects run with tiered compilation off, so ChangedTextBeforeTheJitOptimizesTests runs this class again in a child
// process with it on and kept at its first tier.
[Collection(UiThreadGroup.Name)]
public sealed class ChangedTextAllocationTests(UiThreadFixture ui) : IDisposable
{
    private readonly Font _font = TestFont.Open();

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// Laying out a text leaf whose text changed allocates nothing once its arrays have grown, for a text of one digit, as a field
    /// of a date shows, and for a Japanese one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column with a leaf of the test font, laid out once with each of the two texts.
    ///
    /// Steps:
    /// - 100 times, in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: give the leaf the other text and lay out.
    ///
    /// Expected:
    /// - 0 bytes on this thread in every window, for "6" and "7" and for "日本語のテキスト" and "テキストの日本語".
    /// </remarks>
    /// <param name="one">The first text.</param>
    /// <param name="other">The text it changes to.</param>
    [Theory]
    [InlineData("6", "7")]
    [InlineData("日本語のテキスト", "テキストの日本語")]
    public void SteadyState_LayoutOfChangedText_AllocatesNothing(string one, string other) =>
        ui.Invoke(() =>
        {
            using var context = new TextContext(new TestFontProvider(_font));
            var tree = new UiTree(context);
            NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
            NodeHandle leaf = tree.CreateTextNode(new LayoutStyle(), new TextStyle(FontRequest.Default, 20, TestFont.Japanese, float.NaN));
            tree.SetText(leaf, one);
            tree.AppendChild(root, leaf);
            Invalidation.NotifyWindowResized(tree, root, new Size(400, 1000));
            int turn = 0;

            // The turn counts the calls, not the index: a window that a background GC makes run again repeats its indices, and a
            // layout that wrote the text its index wrote before would change nothing (Issue #528).
            void Change()
            {
                tree.SetText(leaf, turn++ % 2 == 0 ? other : one);
                LayoutEngine.RunLayoutPass(tree);
            }

            Change();
            Change();
            _ = PerformanceAssert.DoesNotAllocate(100, _ => Change());
        });
}
