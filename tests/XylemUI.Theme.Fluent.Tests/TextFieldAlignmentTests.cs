using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Theme.Fluent.Tests;

// A text field aligns its text, its placeholder, and the caret of its empty text as its container says (row T18, design §4.12). It
// shapes text, so it runs here, where HarfBuzz is (testing.mdc).
public sealed class TextFieldAlignmentTests
{
    private const float FieldWidth = 200;

    /// <summary>
    /// One line shorter than the field is aligned in the field's width: the leaf grows to the content's width, and its line starts
    /// at the start, the middle, or the end of the room left by the caret.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A one-line field of "ab", 200 wide, in a column with the alignment.
    ///
    /// Steps:
    /// - Pump; read the leaf's width and content width, and the carets before and after the text.
    ///
    /// Expected:
    /// - The leaf is 200 wide and its content width 200 less the caret's room. Start: the text starts at 0. Center: it is centered
    ///   in the content width. End: it ends at the content width.
    /// </remarks>
    /// <param name="alignment">The column's alignment.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(TextAlignment.Start)]
    [InlineData(TextAlignment.Center)]
    [InlineData(TextAlignment.End)]
    public async Task OneLine_ShortText_IsAlignedInTheFieldsWidth(TextAlignment alignment)
    {
        await using Scene scene = await Scene.StartAsync("ab", alignment, new TextFieldOptions());

        TextLeaf leaf = scene.Leaf;
        float start = TextCaret.CaretGeometry(leaf, 0, Affinity.Downstream).Rect.X;
        float end = TextCaret.CaretGeometry(leaf, 2, Affinity.Upstream).Rect.X;

        Assert.Equal(FieldWidth, scene.App.Tree.GetRect(scene.LeafNode).Width);
        Assert.Equal(FieldWidth - scene.Room, leaf.ContentWidth);
        Assert.True(end - start > 0);
        switch (alignment)
        {
            case TextAlignment.Start:
                Assert.Equal(0, start);
                break;
            case TextAlignment.Center:
                Assert.Equal(leaf.ContentWidth, start + end, 3);
                break;
            default:
                Assert.Equal(leaf.ContentWidth, end, 3);
                break;
        }
    }

    /// <summary>
    /// A field's empty text draws its caret where a line of no width is aligned: at 0, at the middle, or at the end of the content
    /// width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty one-line field, 200 wide, in a column with the alignment, focused.
    ///
    /// Steps:
    /// - Pump; draw the caret's node.
    ///
    /// Expected:
    /// - One rectangle, at 0, at half the content width, or at the content width, each within the half pixel the drawing rounds to.
    /// </remarks>
    /// <param name="alignment">The column's alignment.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(TextAlignment.Start)]
    [InlineData(TextAlignment.Center)]
    [InlineData(TextAlignment.End)]
    public async Task EmptyText_Caret_IsAligned(TextAlignment alignment)
    {
        await using Scene scene = await Scene.StartAsync(string.Empty, alignment, new TextFieldOptions());
        Assert.True(scene.App.Focus(scene.Field));
        _ = scene.App.PumpAndSettle();

        FillRectCommand caret = Assert.Single(scene.DrawCaret());

        float width = scene.Leaf.ContentWidth;
        float expected = alignment switch
        {
            TextAlignment.Start => 0,
            TextAlignment.Center => width / 2,
            _ => width,
        };
        Assert.InRange(caret.X, expected - 0.5f, expected + 0.5f);
    }

    /// <summary>
    /// The placeholder takes the field's alignment, in the same content width as the text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty one-line field with the placeholder "Hint", 200 wide, in a column with the alignment.
    ///
    /// Steps:
    /// - Pump; read the placeholder's alignment, its content width, and the carets before and after its text.
    ///
    /// Expected:
    /// - The column's alignment and the text's content width. Start: the hint starts at 0. Center: it is centered. End: it ends at
    ///   the content width.
    /// </remarks>
    /// <param name="alignment">The column's alignment.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(TextAlignment.Start)]
    [InlineData(TextAlignment.Center)]
    [InlineData(TextAlignment.End)]
    public async Task Placeholder_IsAlignedAsTheText(TextAlignment alignment)
    {
        await using Scene scene = await Scene.StartAsync(string.Empty, alignment, new TextFieldOptions { Placeholder = "Hint" });

        TextLeaf hint = scene.Placeholder;
        float start = TextCaret.CaretGeometry(hint, 0, Affinity.Downstream).Rect.X;
        float end = TextCaret.CaretGeometry(hint, hint.Length, Affinity.Upstream).Rect.X;

        Assert.Equal((alignment, scene.Leaf.ContentWidth), (hint.Alignment, hint.ContentWidth));
        Assert.True(end - start > 0);
        switch (alignment)
        {
            case TextAlignment.Start:
                Assert.Equal(0, start);
                break;
            case TextAlignment.Center:
                Assert.Equal(hint.ContentWidth, start + end, 3);
                break;
            default:
                Assert.Equal(hint.ContentWidth, end, 3);
                break;
        }
    }

    /// <summary>
    /// A field of many lines aligns each of its wrapped lines in its width less the caret's room.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiline field 200 wide, in a column with the alignment, of two words of 15 "n" with a space between, wider than the
    ///   field together.
    ///
    /// Steps:
    /// - Pump; read the leaf's content width and the carets at the ends of both lines.
    ///
    /// Expected:
    /// - 200 less the caret's room; two lines. Center: each line centered in the content width. End: each line ends at it.
    /// </remarks>
    /// <param name="alignment">The column's alignment.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(TextAlignment.Center)]
    [InlineData(TextAlignment.End)]
    public async Task Multiline_WrappedLines_AreEachAligned(TextAlignment alignment)
    {
        string word = new('n', 15);
        await using Scene scene = await Scene.StartAsync(word + " " + word, alignment, new TextFieldOptions { Multiline = true });

        TextLeaf leaf = scene.Leaf;
        float width = leaf.ContentWidth;
        Rect firstStart = TextCaret.CaretGeometry(leaf, 0, Affinity.Downstream).Rect;
        Rect firstEnd = TextCaret.CaretGeometry(leaf, 15, Affinity.Downstream).Rect;
        Rect secondStart = TextCaret.CaretGeometry(leaf, 16, Affinity.Downstream).Rect;
        Rect secondEnd = TextCaret.CaretGeometry(leaf, 31, Affinity.Upstream).Rect;

        Assert.Equal(FieldWidth - scene.Room, width);
        Assert.True(secondStart.Y > firstStart.Y);
        Assert.Equal(firstStart.Y, firstEnd.Y);
        if (alignment == TextAlignment.Center)
        {
            Assert.Equal(width, firstStart.X + firstEnd.X, 3);
            Assert.Equal(width, secondStart.X + secondEnd.X, 3);
        }
        else
        {
            Assert.Equal(width, firstEnd.X, 3);
            Assert.Equal(width, secondEnd.X, 3);
        }
    }

    /// <summary>
    /// Justified, a wrapped line of a field of many lines fills its width, the line at the text's end stays at the start, and typing
    /// there leaves both where they are; a one-line field keeps its text at the start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In a justified column: a multiline field 200 wide of the words "nnnnn", "nnnnn", and 15 "n", the third on a line of its own;
    ///   a one-line field of "n n".
    ///
    /// Steps:
    /// - Pump; read the carets at the first line's end and the second word's and the last line's starts; type "n" at the text's end
    ///   and read them again. Read the caret of the one-line field's end.
    ///
    /// Expected:
    /// - The first line ends at the content width, its second word past where Start puts it, the last line starts at 0, before and
    ///   after the typing. The one-line field's text ends left of its width.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Justify_FillsTheWrappedLines_AndNotTheLineTypedOn()
    {
        string text = "nnnnn nnnnn " + new string('n', 15);
        await using (Scene start = await Scene.StartAsync(text, TextAlignment.Start, new TextFieldOptions { Multiline = true }))
        await using (Scene scene = await Scene.StartAsync(text, TextAlignment.Justify, new TextFieldOptions { Multiline = true }))
        {
            TextLeaf leaf = scene.Leaf;
            (float End, float Second, float Last) Read() =>
                (
                    MathF.Round(TextCaret.CaretGeometry(leaf, 11, Affinity.Downstream).Rect.X, 3),
                    MathF.Round(TextCaret.CaretGeometry(leaf, 6, Affinity.Downstream).Rect.X, 3),
                    TextCaret.CaretGeometry(leaf, 12, Affinity.Downstream).Rect.X
                );

            (float End, float Second, float Last) before = Read();
            Assert.Equal((MathF.Round(leaf.ContentWidth, 3), 0f), (before.End, before.Last));
            Assert.True(before.Second > TextCaret.CaretGeometry(start.Leaf, 6, Affinity.Downstream).Rect.X + 1);

            Assert.True(scene.App.Focus(scene.Field));
            Assert.True(scene.App.Keyboard.Press(Key.End, KeyModifiers.Control));
            scene.App.Keyboard.Type("n");
            _ = scene.App.PumpAndSettle();
            Assert.Equal((text.Length + 1, before), (leaf.Length, Read()));
        }

        await using Scene one = await Scene.StartAsync("n n", TextAlignment.Justify, new TextFieldOptions());
        Assert.True(TextCaret.CaretGeometry(one.Leaf, 3, Affinity.Upstream).Rect.X < one.Leaf.ContentWidth / 2);
    }

    /// <summary>
    /// A one-line text wider than the field starts at the leaf's left edge whatever the alignment, and the field scrolls to keep its
    /// caret in view.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A one-line field of 80 "n", 200 wide, in a column at Center or End, or at Start under the locale "ar"; focused.
    ///
    /// Steps:
    /// - Pump; read the leaf's content width and its line's left edge; press Home and ask the input method for the end's box; press
    ///   End and ask again.
    ///
    /// Expected:
    /// - The content width past the field's, and the line at 0. The end's box past the field's right edge after Home, and in the
    ///   field after End.
    /// </remarks>
    /// <param name="alignment">The column's alignment.</param>
    /// <param name="locale">The locale the field is made under.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(TextAlignment.Center, "en-US")]
    [InlineData(TextAlignment.End, "en-US")]
    [InlineData(TextAlignment.Start, "ar")]
    public async Task OneLine_WideText_StartsAtZero_AndKeepsTheCaretInView(TextAlignment alignment, string locale)
    {
        string text = new('n', 80);
        await using Scene scene = await Scene.StartAsync(text, alignment, new TextFieldOptions(), locale);
        Assert.True(scene.App.Focus(scene.Field));
        _ = scene.App.PumpAndSettle();

        TextLeaf leaf = scene.Leaf;
        float start = TextCaret.CaretGeometry(leaf, 0, Affinity.Downstream).Rect.X;
        float end = TextCaret.CaretGeometry(leaf, text.Length, Affinity.Upstream).Rect.X;
        Assert.True(scene.App.Keyboard.Press(Key.Home));
        _ = scene.App.PumpAndSettle();
        Rect before = scene.App.Ime.BoundsOf(text.Length, text.Length)!.Value;
        Assert.True(scene.App.Keyboard.Press(Key.End));
        _ = scene.App.PumpAndSettle();
        Rect after = scene.App.Ime.BoundsOf(text.Length, text.Length)!.Value;

        Assert.True(leaf.ContentWidth > FieldWidth);
        Assert.Equal(0, Math.Min(start, end));
        Assert.True(before.X > FieldWidth);
        Assert.InRange(after.X, 0, FieldWidth);
    }

    /// <summary>
    /// Under a locale written right to left, Start puts a field's line at the right and End at the left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A one-line field of "ab", 200 wide, under the locale "ar", in a column with the alignment.
    ///
    /// Steps:
    /// - Pump; read the leaf's direction and the carets before and after the text.
    ///
    /// Expected:
    /// - Right to left. Start: the text's right edge at the content width. End: its left edge at 0.
    /// </remarks>
    /// <param name="alignment">The column's alignment.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(TextAlignment.Start)]
    [InlineData(TextAlignment.End)]
    public async Task RightToLeft_SwapsStartAndEnd(TextAlignment alignment)
    {
        await using Scene scene = await Scene.StartAsync("ab", alignment, new TextFieldOptions(), "ar");

        TextLeaf leaf = scene.Leaf;
        float start = TextCaret.CaretGeometry(leaf, 0, Affinity.Downstream).Rect.X;
        float end = TextCaret.CaretGeometry(leaf, 2, Affinity.Upstream).Rect.X;

        Assert.True(leaf.RightToLeft);
        if (alignment == TextAlignment.Start)
        {
            Assert.Equal(leaf.ContentWidth, Math.Max(start, end), 3);
        }
        else
        {
            Assert.Equal(0, Math.Min(start, end), 3);
        }
    }

    /// <summary>
    /// A click and the input method's box follow the line where the alignment put it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A one-line field of "nn", 200 wide, in a column with the alignment, with a selection signal; focused.
    ///
    /// Steps:
    /// - Pump; ask the input method for the text's box; click just inside the text's left edge and read the selection; click just
    ///   inside its right edge and read it again.
    ///
    /// Expected:
    /// - The box starts where the leaf is in the window plus the line's left edge, within half a pixel. The first click puts the caret
    ///   at 0 and the second at 2.
    /// </remarks>
    /// <param name="alignment">The column's alignment.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(TextAlignment.Start)]
    [InlineData(TextAlignment.Center)]
    [InlineData(TextAlignment.End)]
    public async Task ClickAndBoundsOf_FollowTheAlignedLine(TextAlignment alignment)
    {
        Signal<TextSelection> selection = Signal.Create(new TextSelection(0, 0));
        await using Scene scene = await Scene.StartAsync("nn", alignment, new TextFieldOptions { Selection = selection });
        Assert.True(scene.App.Focus(scene.Field));
        _ = scene.App.PumpAndSettle();

        TextLeaf leaf = scene.Leaf;
        float left = TextCaret.CaretGeometry(leaf, 0, Affinity.Downstream).Rect.X;
        float right = TextCaret.CaretGeometry(leaf, 2, Affinity.Upstream).Rect.X;
        Rect box = scene.App.Ime.BoundsOf(0, 2)!.Value;
        float origin = scene.WindowX(scene.LeafNode);
        int y = (int)MathF.Round(box.Y + (box.Height / 2));

        Assert.InRange(box.X, origin + left - 0.5f, origin + left + 0.5f);
        scene.App.Pointer.Click((int)MathF.Round(origin + left + 1), y);
        _ = scene.App.PumpAndSettle();
        Assert.Equal(new TextSelection(0, 0), selection.Peek());
        scene.App.Pointer.Click((int)MathF.Round(origin + right - 1), y);
        _ = scene.App.PumpAndSettle();
        Assert.Equal(new TextSelection(2, 2), selection.Peek());
    }

    /// <summary>
    /// The caret after a space at the end of the line is kept in the content box on a line placed off the left edge, so it stays
    /// where it was before the space; on a line at the left edge it moves past the space (design §4.12, "Trailing spaces").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A one-line field of "ab " (a space after), 200 wide: at End, at Start under the locale "ar", and at Start.
    ///
    /// Steps:
    /// - Pump; read the carets before and after the space.
    ///
    /// Expected:
    /// - End and right-to-left Start: both at the content width. Start: the one after the space right of the one before it.
    /// </remarks>
    /// <param name="alignment">The column's alignment.</param>
    /// <param name="locale">The locale the field is made under.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(TextAlignment.End, "en-US")]
    [InlineData(TextAlignment.Start, "ar")]
    [InlineData(TextAlignment.Start, "en-US")]
    public async Task TrailingSpace_Caret_IsKeptInsideOffTheLeftEdge(TextAlignment alignment, string locale)
    {
        await using Scene scene = await Scene.StartAsync("ab ", alignment, new TextFieldOptions(), locale);

        TextLeaf leaf = scene.Leaf;
        float before = TextCaret.CaretGeometry(leaf, 2, Affinity.Upstream).Rect.X;
        float after = TextCaret.CaretGeometry(leaf, 3, Affinity.Upstream).Rect.X;

        if (alignment == TextAlignment.Start && locale == "en-US")
        {
            Assert.True(after > before);
        }
        else
        {
            Assert.Equal((leaf.ContentWidth, leaf.ContentWidth), (MathF.Round(before, 3), after));
        }
    }

    // A text field 200 wide in a column with an alignment, pumped. The field's nodes: its box holds the content and the caret's
    // layer, and the content holds the leaf and the placeholder.
    private sealed class Scene : IAsyncDisposable
    {
        private Scene() { }

        public HeadlessApp App { get; private set; } = null!;

        public Element Field { get; private set; }

        public Handle<UiNode> LeafNode => App.Tree.Nodes.GetRef(Content).FirstChild;

        public TextLeaf Leaf => App.Tree.Nodes.GetRef(LeafNode).Text!;

        public TextLeaf Placeholder => App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(LeafNode).NextSibling).Text!;

        // The room the field keeps after the text for the caret.
        public float Room => Math.Max(1, App.Tree.TextEditing.CaretWidth);

        private Handle<UiNode> Content => App.Tree.Nodes.GetRef(Field.Node).FirstChild;

        public static async Task<Scene> StartAsync(string text, TextAlignment alignment, TextFieldOptions options, string locale = "en-US")
        {
            var scene = new Scene();
            scene.App = await HeadlessApp.StartAsync(() =>
                Localization.Locale.Provide(Signal.Create(Locale.Parse(locale)), () =>
                    Column(scene.Field = TextField(Signal.Create(text), options)).Width(FieldWidth).TextAlignment(alignment)
                )
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        // Where a node's box starts in the window: the x of its box and of each of its parents' boxes (nothing between scrolls).
        public float WindowX(Handle<UiNode> node)
        {
            float x = 0;
            for (Handle<UiNode> at = node; !at.IsNone; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                x += App.Tree.Nodes.GetRef(at).Layout.Rect.X;
            }

            return x;
        }

        // The rectangles the caret's layer draws over its box.
        public List<FillRectCommand> DrawCaret()
        {
            Handle<UiNode> caret = App.Tree.Nodes.GetRef(Content).NextSibling;
            ref UiNode node = ref App.Tree.Nodes.GetRef(caret);
            var list = new DisplayList();
            node.Visual!.Draw!(new DrawingContext(list, caret), new Rect(0, 0, node.Layout.Rect.Width, node.Layout.Rect.Height));
            var rects = new List<FillRectCommand>();
            DisplayListReader reader = list.GetReader();
            while (reader.TryNext(out CommandTag tag))
            {
                if (tag == CommandTag.FillRect)
                {
                    rects.Add(reader.ReadFillRect());
                }
            }

            return rects;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
