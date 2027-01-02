using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Rendering;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The field that edits a document (row RT1's second part, design §13.1, "書式のある文字を編集する欄"), over a headless window of
// 800 × 600: the blocks it makes, typing into the caret's block, the caret and the selection drawn over the blocks, the input
// method, and Enter. Its texts need HarfBuzz (Windows only until rows P04 and P06), as the document's view's do. What its editor
// does by itself is in DocumentEditorTests of XylemUI.Primitives.Tests.
public sealed class RichTextFieldTests
{
    private static readonly Color Red = Color.FromRgb(0xFF0000);

    /// <summary>
    /// The field makes only the blocks that show and those within the cache extent, and the block that holds the caret, which stays
    /// made when it is scrolled away and goes when the caret leaves it (design §13.1, "書式のある文字を編集する欄"; the 10,000 blocks of
    /// "確かめ方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of 10,000 paragraphs "p0" to "p9999"; its field 400 × 300, with the list's state, with the focus and the caret at
    ///   the start of "p0".
    ///
    /// Steps:
    /// - Settle; read the blocks made. Scroll to 100,000; settle; read them again. Control+End; settle; read them again.
    ///
    /// Expected:
    /// - From 1 to 60 blocks with "p0" among them; then from 2 to 61, "p0" among them and "p1" not; then from 1 to 60 with "p9999"
    ///   among them and "p0" not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LongDocument_MakesTheBlocksThatShow_AndTheCaretsBlock()
    {
        var state = new VirtualListState();
        var document = new Document([.. Enumerable.Range(0, 10_000).Select(i => Paragraph($"p{i}"))]);
        await using Field field = await Field.StartAsync(document, new RichTextFieldOptions(), state);
        string[] top = field.Made();
        state.Scroll.ScrollTo(new Vector2(0, 100_000));
        _ = field.App.PumpAndSettle();
        string[] middle = field.Made();
        _ = field.App.Keyboard.Press(Key.End, KeyModifiers.Control);
        _ = field.App.PumpAndSettle();
        string[] end = field.Made();

        Assert.InRange(top.Length, 1, 60);
        Assert.Contains("p0", top);
        Assert.InRange(middle.Length, 2, 61);
        Assert.Contains("p0", middle);
        Assert.DoesNotContain("p1", middle);
        Assert.InRange(end.Length, 1, 60);
        Assert.Contains("p9999", end);
        Assert.DoesNotContain("p0", end);
    }

    /// <summary>
    /// What is typed goes into the caret's block, the arrows move the caret from one block to the next, Enter splits a block by the
    /// table of design §13.1 ("ブロックの分け方とつなぎ方": a paragraph after a heading's end), and Shift+Enter breaks the line in the
    /// block.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph "nn" and a heading of level 1 "nnn"; its field with the focus and the caret at the start.
    ///
    /// Steps:
    /// - End, type "a"; Right, type "b"; Control+End, Enter, type "c"; a second later, Shift+Enter, type "d"; Control+Z.
    ///
    /// Expected:
    /// - Before the undo: the paragraph "nna", the heading of level 1 "bnnn", and a paragraph "c\nd", the first two with their
    ///   identities. After it, which takes back the typing of the last second: the paragraph "c" in place of "c\nd".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Typing_GoesIntoTheCaretsBlock_AndEnterSplitsIt()
    {
        var document = new Document(Paragraph("nn"), new HeadingBlock(1, new InlineText("nnn")));
        BlockId first = document.Blocks[0].Id;
        BlockId heading = document.Blocks[1].Id;
        await using Field field = await Field.StartAsync(document, new RichTextFieldOptions());
        HeadlessKeyboard keys = field.App.Keyboard;

        _ = keys.Press(Key.End);
        _ = keys.Type("a");
        _ = keys.Press(Key.Right);
        _ = keys.Type("b");
        _ = keys.Press(Key.End, KeyModifiers.Control);
        _ = keys.Press(Key.Enter);
        _ = keys.Type("c");
        field.App.Pump(TimeSpan.FromSeconds(1));
        _ = keys.Press(Key.Enter, KeyModifiers.Shift);
        _ = keys.Type("d");
        _ = field.App.PumpAndSettle();
        string[] typed = Texts(document);
        (BlockId, BlockId, int) kept = (document.Blocks[0].Id, document.Blocks[1].Id, Assert.IsType<HeadingBlock>(document.Blocks[1]).Level);
        _ = keys.Press(Key.Z, KeyModifiers.Control);
        _ = field.App.PumpAndSettle();

        Assert.Equal(["nna", "bnnn", "c\nd"], typed);
        Assert.Equal((first, heading, 1), kept);
        _ = Assert.IsType<ParagraphBlock>(document.Blocks[2]);
        Assert.Equal(["nna", "bnnn", "c"], Texts(document));
    }

    /// <summary>
    /// The caret is drawn in the block that holds it, at its place in the block's text, and moves to the next block with Down.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of three paragraphs "nn"; its field in red, so that the caret is red, with the focus and the caret at the start.
    ///
    /// Steps:
    /// - Down, settle, read the red rectangles the frame filled and the second paragraph's box. Right, settle, read them again.
    ///
    /// Expected:
    /// - One red rectangle each time, 1 wide, at the second paragraph's top left, as high as its line, within the pixel its line is
    ///   set on; after Right, one "n" (8.54) further right.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Caret_IsDrawnInTheCaretsBlock()
    {
        const float N = 0.61f * 14;
        var document = new Document(Paragraph("nn"), Paragraph("nn"), Paragraph("nn"));
        await using Field field = await Field.StartAsync(document, new RichTextFieldOptions(), red: true);

        _ = field.App.Keyboard.Press(Key.Down);
        _ = field.App.PumpAndSettle();
        FillRectCommand below = Assert.Single(field.Fills().FindAll(static fill => fill.Color == Red));
        Rect second = field.App.Tree.WindowBoxOf(field.LeafOf(1));
        _ = field.App.Keyboard.Press(Key.Right);
        _ = field.App.PumpAndSettle();
        FillRectCommand moved = Assert.Single(field.Fills().FindAll(static fill => fill.Color == Red));

        // The caret's line is set on whole pixels.
        Assert.Equal((second.X, 1f), (below.X, below.Width));
        Assert.Equal(second.Y, below.Y, 0.5f);
        Assert.Equal(second.Height, below.Height, 1f);
        Assert.Equal(second.X + N, moved.X, 1f);
        Assert.Equal(below.Y, moved.Y);
    }

    /// <summary>
    /// A selection across two blocks is drawn in both: the first from the anchor to its end, the second from its start to the
    /// caret; a block outside the selection draws none, and none is drawn when the field loses the focus (design §4.9, "Drawing the
    /// selection").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of three paragraphs "nnnn"; its field with the focus and the caret at the start, and a focusable box after it.
    ///
    /// Steps:
    /// - Right twice; Shift+Down; Shift+Right twice; settle; read each paragraph's selection. Tab to the box; settle; read them again.
    ///
    /// Expected:
    /// - The first paragraph from 2 to 4, the second from 0 to 2, the third none; then none in any.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SelectionAcrossTwoBlocks_IsDrawnInBoth()
    {
        var document = new Document(Paragraph("nnnn"), Paragraph("nnnn"), Paragraph("nnnn"));
        await using Field field = await Field.StartAsync(document, new RichTextFieldOptions(), other: true);
        HeadlessKeyboard keys = field.App.Keyboard;

        _ = keys.Press(Key.Right);
        _ = keys.Press(Key.Right);
        _ = keys.Press(Key.Down, KeyModifiers.Shift);
        _ = keys.Press(Key.Right, KeyModifiers.Shift);
        _ = keys.Press(Key.Right, KeyModifiers.Shift);
        _ = field.App.PumpAndSettle();
        (int, int)?[] selected = [field.SelectionOf(0), field.SelectionOf(1), field.SelectionOf(2)];
        _ = keys.Press(Key.Tab);
        _ = field.App.PumpAndSettle();
        (int, int)?[] left = [field.SelectionOf(0), field.SelectionOf(1), field.SelectionOf(2)];

        Assert.Equal([(2, 4), (0, 2), null], selected);
        Assert.Equal([null, null, null], left);
    }

    /// <summary>
    /// The input method composes in the caret's block without writing to the document, and its commit is one change; Enter sends
    /// with OnSubmit, and not while the input method composes (design §13.1, "チャットの送信", "変換中の文字", "確かめ方" on the IME).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of two paragraphs "nn"; its field with an OnSubmit that counts, with the focus and the caret at the start; a
    ///   handler of Changed that counts.
    ///
    /// Steps:
    /// - End; compose "か" with the caret after it; settle; read the document, the count of changes, and the first block's leaf.
    ///   Enter. Commit "課"; settle. Enter.
    ///
    /// Expected:
    /// - While composing: the document's blocks "nn" and "nn", no change, and the leaf shows "nnか"; the Enter sends nothing. After the
    ///   commit: "nn課" and "nn", one change; the last Enter sends once and changes nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Composition_IsNotWritten_AndItsEnterDoesNotSend()
    {
        var document = new Document(Paragraph("nn"), Paragraph("nn"));
        int changes = 0;
        int sent = 0;
        document.Changed += _ => changes++;
        await using Field field = await Field.StartAsync(document, new RichTextFieldOptions { OnSubmit = () => sent++ });

        _ = field.App.Keyboard.Press(Key.End);
        _ = field.App.Ime.Compose("か", 1);
        _ = field.App.PumpAndSettle();
        (string[], int, string) composing = (Texts(document), changes, field.App.Tree.Nodes.GetRef(field.LeafOf(0)).Text!.Text.ToString());
        _ = field.App.Keyboard.Press(Key.Enter);
        int whileComposing = sent;
        _ = field.App.Ime.Commit("課");
        _ = field.App.PumpAndSettle();
        (string[], int) committed = (Texts(document), changes);
        _ = field.App.Keyboard.Press(Key.Enter);
        _ = field.App.PumpAndSettle();

        Assert.Equal(["nn", "nn"], composing.Item1);
        Assert.Equal((0, "nnか"), (composing.Item2, composing.Item3));
        Assert.Equal(0, whileComposing);
        Assert.Equal(["nn課", "nn"], committed.Item1);
        Assert.Equal(1, committed.Item2);
        Assert.Equal(1, sent);
        Assert.Equal(["nn課", "nn"], Texts(document));
    }

    /// <summary>
    /// The input method is given the caret's block alone, and another block in another client (design §13.1, "IME", "見せる範囲"); a
    /// press in another block while composing commits the text first, into the block it was composed in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of the paragraphs "ab" and "cde"; its field with the focus and the caret at the start.
    ///
    /// Steps:
    /// - Read the client's length. Down; read the client and its length. Compose "x"; press the middle of the first paragraph; settle.
    ///
    /// Expected:
    /// - The lengths 2 and 3, of two clients. After the press: the blocks "ab" and "xcde", nothing composed, and the client the
    ///   first block's again, of length 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InputMethod_HasTheCaretsBlock_AndCommitsWhenThePressMovesTheCaret()
    {
        var document = new Document(Paragraph("ab"), Paragraph("cde"));
        await using Field field = await Field.StartAsync(document, new RichTextFieldOptions());
        UiTree tree = field.App.Tree;

        object first = tree.TextInputClientOf(field.Element.Node)!;
        int firstLength = tree.TextInputClientOf(field.Element.Node)!.Length;
        _ = field.App.Keyboard.Press(Key.Down);
        object second = tree.TextInputClientOf(field.Element.Node)!;
        int secondLength = tree.TextInputClientOf(field.Element.Node)!.Length;
        _ = field.App.Ime.Compose("x", 1);
        Rect box = tree.WindowBoxOf(field.LeafOf(0));
        field.Click(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        _ = field.App.PumpAndSettle();

        Assert.Equal((2, 3), (firstLength, secondLength));
        Assert.NotSame(first, second);
        Assert.Equal(["ab", "xcde"], Texts(document));
        Assert.False(field.App.Ime.IsComposing);
        Assert.Equal(2, tree.TextInputClientOf(field.Element.Node)!.Length);
    }

    private static ParagraphBlock Paragraph(string text) => new(new InlineText(text));

    private static string[] Texts(Document document) => [.. document.Blocks.Select(static block => DocumentEditor.TextOf(block)!.Text)];

    // A field in a headless app, with the focus.
    private sealed class Field(HeadlessApp app, Element element) : IAsyncDisposable
    {
        public HeadlessApp App { get; } = app;

        public Element Element { get; } = element;

        public static async Task<Field> StartAsync(
            Document document,
            RichTextFieldOptions options,
            VirtualListState? state = null,
            bool red = false,
            bool other = false
        )
        {
            Element field = default;
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                field = RichTextField(document, options, state).Width(400).Height(300);
                if (red)
                {
                    field = field.Foreground(Red);
                }

                return other ? Elements.Column(field, Elements.Box().Width(20).Height(20).Focusable()) : field;
            });
            _ = app.PumpAndSettle();
            Assert.True(app.Focus(field));
            _ = app.PumpAndSettle();
            return new Field(app, field);
        }

        // The texts of the blocks made, in the list's order.
        public string[] Made()
        {
            UiTree tree = App.Tree;
            var made = new List<string>();
            for (NodeHandle row = tree.Nodes.GetRef(Scroller).FirstChild; !row.IsNone; row = tree.Nodes.GetRef(row).NextSibling)
            {
                if (LeafUnder(row) is { IsNone: false } leaf)
                {
                    made.Add(tree.Nodes.GetRef(leaf).Text!.Text.ToString());
                }
            }

            return [.. made];
        }

        // The text leaf of the block made at an index of the list's rows.
        public NodeHandle LeafOf(int index)
        {
            UiTree tree = App.Tree;
            NodeHandle row = tree.Nodes.GetRef(Scroller).FirstChild;
            for (int i = 0; i < index; i++)
            {
                row = tree.Nodes.GetRef(row).NextSibling;
            }

            return LeafUnder(row);
        }

        // The selection a block's leaf draws; null for none.
        public (int Start, int End)? SelectionOf(int index) =>
            App.Tree.Nodes.GetRef(LeafOf(index)).Text!.Selection is { IsEmpty: false } selection ? (selection.Start, selection.End) : null;

        // Presses and releases the left button at a point of the window.
        public void Click(float x, float y)
        {
            App.Pointer.Move((int)MathF.Round(x), (int)MathF.Round(y));
            App.Pointer.Down();
            App.Pointer.Up();
        }

        // The rectangles the last frame filled.
        public List<FillRectCommand> Fills()
        {
            var fills = new List<FillRectCommand>();
            DisplayListReader reader = App.Frames.List.GetReader();
            while (reader.TryNext(out CommandTag tag))
            {
                switch (tag)
                {
                    case CommandTag.FillRect:
                        fills.Add(reader.ReadFillRect());
                        break;
                    case CommandTag.GlyphRun:
                        _ = reader.ReadGlyphRun();
                        break;
                    case CommandTag.Shape:
                        _ = reader.ReadShape();
                        break;
                    case CommandTag.Pop:
                        reader.ReadPop();
                        break;
                    case CommandTag.Shadow:
                        _ = reader.ReadShadow();
                        break;
                    case CommandTag.PushOpacity:
                        _ = reader.ReadGroup();
                        break;
                    case CommandTag.PushState:
                        _ = reader.ReadState(out _);
                        break;
                    default:
                        _ = reader.ReadCurve();
                        break;
                }
            }

            return fills;
        }

        public async ValueTask DisposeAsync()
        {
            App.Tree.Focus.Lose(Element.Node);
            _ = App.PumpAndSettle();
            await App.DisposeAsync();
        }

        // The box the blocks scroll in, the field's first child.
        private NodeHandle Scroller => App.Tree.Nodes.GetRef(Element.Node).FirstChild;

        private NodeHandle LeafUnder(NodeHandle node)
        {
            UiTree tree = App.Tree;
            if (tree.Nodes.GetRef(node).Text is not null)
            {
                return node;
            }

            for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
            {
                if (LeafUnder(child) is { IsNone: false } found)
                {
                    return found;
                }
            }

            return default;
        }
    }
}
