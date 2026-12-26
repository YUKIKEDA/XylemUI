using static XylemUI.Elements;

namespace XylemUI.Text.Tests;

// The spacing of punctuation of a text node (row T22, design §4.14, "公開の口"): the inheritance, the mark a change makes, and the
// argument check. The text is "」「" at 14 px of the punctuation test font (Fonts/README.md): two full-width marks, 28 px wide, or
// 21 px with 「 trimmed after 」.
[Collection(UiThreadGroup.Name)]
public sealed class TextSpacingTests(UiThreadFixture ui) : IDisposable
{
    private const string Pair = "」「";
    private const float Full = 2 * 14f;
    private const float Trimmed = 1.5f * 14;

    private readonly Font _font = new(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestPunct.ttf")));

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// A leaf takes its own spacing, else the nearest container's, else a farther one's, else Default (the trimming on); the value
    /// is one whole, so a nearer None turns off a farther TrimPunctuation.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column (far) of None around a row (near) of TrimPunctuation around a text with none of its own (a) and a text of its own
    ///   None (b), and around a text (d); beside the column, a text outside both (c). Every text is "」「".
    ///
    /// Steps:
    /// - Mount and draw; read the four spacings and the widths of the four lines. Set near to None; draw; read a's.
    ///
    /// Expected:
    /// - a TrimPunctuation 21 px, b None 28, c Default 21, d None 28; after near's None, a None 28.
    /// </remarks>
    [Fact]
    public void Leaf_TakesItsOwn_ThenTheNearest_ThenAFarther_ThenDefault() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            var leaves = new Element[4];
            Element near = default;
            scene.Mount(() =>
            {
                leaves[0] = Elements.Text(Pair);
                leaves[1] = Elements.Text(Pair).TextSpacing(TextSpacing.None);
                leaves[3] = Elements.Text(Pair);
                near = Row(leaves[0], leaves[1]).TextSpacing(TextSpacing.TrimPunctuation);
                Element far = Column(near, leaves[3]).TextSpacing(TextSpacing.None);
                leaves[2] = Elements.Text(Pair);
                return Column(far, leaves[2]);
            });
            scene.Draw();
            TextSpacing[] spacings = Array.ConvertAll(leaves, leaf => scene.Leaf(leaf).Spacing);
            float[] widths = Array.ConvertAll(leaves, leaf => Width(scene, leaf));

            _ = near.TextSpacing(TextSpacing.None);
            scene.Draw();

            Assert.Equal([TextSpacing.TrimPunctuation, TextSpacing.None, TextSpacing.Default, TextSpacing.None], spacings);
            Assert.Equal([Trimmed, Full, Trimmed, Full], widths);
            Assert.Equal((TextSpacing.None, Full), (scene.Leaf(leaves[0]).Spacing, Width(scene, leaves[0])));
        });

    /// <summary>
    /// A change of spacing marks only the leaves whose spacing changed, as a change of their text's shaping (design §4.14): the text
    /// shaped once is dropped. The same value marks none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column around a text with none of its own (taken) and a text of its own None (own); mounted and drawn.
    ///
    /// Steps:
    /// - Set the column's spacing to Default; read the marks. Set it to None; read the marks of both texts.
    ///
    /// Expected:
    /// - Default: none marked. None: taken marked for its text, own not marked.
    /// </remarks>
    [Fact]
    public void Change_MarksOnlyTheLeavesWhoseSpacingChanged() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element column = default;
            Element taken = default;
            Element own = default;
            scene.Mount(() =>
            {
                taken = Elements.Text(Pair);
                own = Elements.Text(Pair).TextSpacing(TextSpacing.None);
                return column = Column(taken, own);
            });
            scene.Draw();

            _ = column.TextSpacing(TextSpacing.Default);
            (bool, bool) same = (Shaped(scene, taken), Shaped(scene, own));
            _ = column.TextSpacing(TextSpacing.None);

            Assert.Equal((false, false), same);
            Assert.Equal((true, false), (Shaped(scene, taken), Shaped(scene, own)));
        });

    /// <summary>
    /// A value with a bit that is not one of TextSpacing's throws and changes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text, mounted.
    ///
    /// Steps:
    /// - Set the spacing 4; read the leaf's spacing.
    ///
    /// Expected:
    /// - <see cref="ArgumentOutOfRangeException"/>; the spacing is still Default.
    /// </remarks>
    [Fact]
    public void Setter_UnknownBit_Throws() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => text = Elements.Text(Pair));

            Assert.Throws<ArgumentOutOfRangeException>(() => text.TextSpacing((TextSpacing)4));
            Assert.Equal(TextSpacing.Default, scene.Leaf(text).Spacing);
        });

    private static float Width(TextScene scene, Element text)
    {
        TextLeaf leaf = scene.Leaf(text);
        return MathF.Round(leaf.LineBreaks![leaf.LineBreaks.Committed].Layout.Lines[0].Width, 3);
    }

    // Whether a text is marked for a change of its text or style, which drops its caches: ChangeKind.Font sets DirtyFlags.Text.
    private static bool Shaped(TextScene scene, Element node) => (scene.Tree.Nodes.GetRef(node.Node).Dirty.SelfDirty & DirtyFlags.Text) != 0;
}
