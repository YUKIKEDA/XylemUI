using XylemUI.Text;
using XylemUI.Text.LineBreak;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Platform.Windows.Tests;

// The tab stops of a text drawn with the fonts of Windows (Issue #2097, design §4.12, "Tab stops"): every four times the leaf's
// font size from the line's start, as WinUI's TextBlock.
[Collection(UiThreadGroup.Name)]
public sealed class TabStopFontTests(UiThreadFixture ui)
{
    private static readonly TextLanguage English = TextLanguage.FromTag("en");

    /// <summary>
    /// The columns after the tabs of a proportional font start at the stops, four times the leaf's size apart, whatever the width
    /// of the text before them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with the system's fonts: a column 2000 wide and a text leaf in Segoe UI at 14 px, in English; the stops are 56 apart.
    ///
    /// Steps:
    /// - Set "Name\tValue\nWidth\tHeight" and lay out.
    ///
    /// Expected:
    /// - Each line's glyph after its tab starts 56 from the line's start: "Name" and "Width" are narrower than 56 less half a space.
    /// </remarks>
    [Fact]
    public void Tabs_InSegoeUI_LineUpAtTheStops() =>
        ui.Invoke(() =>
        {
            using var fonts = new DirectWriteFontProvider();
            using var context = new TextContext(fonts);
            var tree = new UiTree(context);
            NodeHandle root = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Column });
            var request = new FontRequest("Segoe UI", FontWeight.Normal, FontSlant.Normal, FontStretch.Normal);
            NodeHandle leaf = tree.CreateTextNode(new LayoutStyle(), new TextStyle(request, 14, English, float.NaN), TextStyleFields.None);
            tree.AppendChild(root, leaf);

            tree.SetText(leaf, "Name\tValue\nWidth\tHeight");
            LineLayoutResult layout = Layout(tree, root, leaf, out string text);
            Assert.Equal(2, layout.Lines.Length);
            foreach (LaidLine line in layout.Lines)
            {
                Assert.Equal(56, StartAfterTab(layout, line, text), 3);
            }
        });

    private static LineLayoutResult Layout(UiTree tree, NodeHandle root, NodeHandle leaf, out string text)
    {
        Invalidation.NotifyWindowResized(tree, root, new Size(2000, 1000));
        LayoutEngine.RunLayoutPass(tree);
        TextLeaf node = tree.Nodes.GetRef(leaf).Text!;
        text = node.Shaped!.Result!.Text.ToString();
        LineBreakCache cache = node.LineBreaks!;
        return cache[cache.Committed].Layout;
    }

    // Where the glyph after a line's tab starts, from the line's start.
    private static float StartAfterTab(LineLayoutResult layout, in LaidLine line, string text)
    {
        float x = 0;
        bool tab = false;
        for (int g = line.GlyphStart; g < line.GlyphStart + line.GlyphCount; g++)
        {
            if (tab)
            {
                return x;
            }

            tab = text[layout.Glyphs[g].Cluster] == '\t';
            x += layout.Glyphs[g].Advance;
        }

        throw new InvalidOperationException("No glyph after a tab.");
    }
}
