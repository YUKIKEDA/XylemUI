namespace XylemUI.Core.Tests;

// The bits a text leaf packs into the byte of its spacing (design §3.2, "Memory"): one does not change another.
public sealed class TextLeafTests
{
    /// <summary>
    /// The mark that a leaf is drawn mirrored where the layout runs right to left is kept over a change of its spacing, of its reading
    /// order, and of what it set itself, and does not show in them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A leaf of the default style, whose spacing is TextSpacing.Default.
    ///
    /// Steps:
    /// - Mark it; set the spacing None and then Default as its own, and the reading order Layout as its own; take the mark away.
    ///
    /// Expected:
    /// - The spacing and the reading order read as written at each step, with the mark there until it is taken away.
    /// </remarks>
    [Fact]
    public void MirrorsRightToLeft_AndTheSpacing_AreKeptApart()
    {
        TextStyle style = Elements.DefaultTextStyle(default);
        var leaf = new TextLeaf(in style) { MirrorsRightToLeft = true };
        Assert.Equal(TextSpacing.Default, leaf.Spacing);

        Assert.True(leaf.SetSpacing(TextSpacing.None));
        leaf.OwnSpacing = true;
        Assert.Equal((TextSpacing.None, true, true), (leaf.Spacing, leaf.OwnSpacing, leaf.MirrorsRightToLeft));

        Assert.True(leaf.SetSpacing(TextSpacing.Default));
        Assert.True(leaf.SetReadingOrder(TextReadingOrder.Layout));
        leaf.OwnReadingOrder = true;
        Assert.Equal((TextSpacing.Default, TextReadingOrder.Layout, true), (leaf.Spacing, leaf.ReadingOrder, leaf.MirrorsRightToLeft));

        leaf.MirrorsRightToLeft = false;
        Assert.Equal((TextSpacing.Default, TextReadingOrder.Layout, false), (leaf.Spacing, leaf.ReadingOrder, leaf.MirrorsRightToLeft));
    }
}
