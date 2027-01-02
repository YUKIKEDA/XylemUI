using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Rendering;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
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
    // The high contrast colors of the pictures, those of the developer tools' pictures.
    private static readonly HighContrastColors Contrast = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0x75E9FC),
        GrayText: Color.FromRgb(0xA6A6A6),
        Highlight: Color.FromRgb(0x8EE3F0),
        HighlightText: Color.FromRgb(0x263B50),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    private static readonly Color Red = Color.FromRgb(0xFF0000);

    /// <summary>
    /// The field makes only the blocks that show and those within the cache extent, and the block that holds the caret, which stays
    /// made when it is scrolled away and goes when the caret leaves it (design §13.1, "書式のある文字を編集する欄"; the 10,000 blocks of
    /// "確かめ方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of 10,000 paragraphs "p0" to "p9999"; its field 400 × 300, with the list's state, with the focus and the caret
    ///   moved to the start of "p0" with Control+Home.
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
    /// - A document of a paragraph "nn" and a heading of level 1 "nnn"; its field with the focus and the caret moved to the start with Control+Home.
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
    /// - A document of three paragraphs "nn"; its field in red, so that the caret is red, with the focus and the caret moved to the start with Control+Home.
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
    /// A selection across two blocks is drawn in both: the first from the anchor to its end, with a space's width in the
    /// selection's color after its end, which the selection goes past (design §13.1, "選択の見た目"), the second from its start to
    /// the caret, with none after it; a block outside the selection draws none, and none is drawn when the field loses the focus
    /// (design §4.9, "Drawing the selection").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of three paragraphs "nnnn"; its field with the focus and the caret moved to the start with Control+Home,
    ///   and a focusable box after it.
    ///
    /// Steps:
    /// - Right twice; Shift+Down, which keeps the column; Shift+Right twice; settle; read each paragraph's selection and the
    ///   rectangles in the selection's color at the end of each paragraph. Tab to the box; settle; read them again.
    ///
    /// Expected:
    /// - The first paragraph from 2 to 4, the second from 0 to 4, the third none; one rectangle at the end of the first, from 2 to
    ///   6 wide (a space of 14 px), as high as its line, and none at the end of the others. Then no selection and no such rectangle.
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
        List<FillRectCommand>[] ends = [field.EndFills(0), field.EndFills(1), field.EndFills(2)];
        Rect first = field.App.Tree.WindowBoxOf(field.LeafOf(0));
        _ = keys.Press(Key.Tab);
        _ = field.App.PumpAndSettle();
        (int, int)?[] left = [field.SelectionOf(0), field.SelectionOf(1), field.SelectionOf(2)];
        int after = field.EndFills(0).Count + field.EndFills(1).Count + field.EndFills(2).Count;

        Assert.Equal([(2, 4), (0, 4), null], selected);
        FillRectCommand space = Assert.Single(ends[0]);
        Assert.InRange(space.Width, 2f, 6f);
        Assert.Equal(first.Height, space.Height, 1f);
        Assert.Empty(ends[1]);
        Assert.Empty(ends[2]);
        Assert.Equal([null, null, null], left);
        Assert.Equal(0, after);
    }

    /// <summary>
    /// The input method composes in the caret's block without writing to the document, and its commit is one change; Enter sends
    /// with OnSubmit, and not while the input method composes (design §13.1, "チャットの送信", "変換中の文字", "確かめ方" on the IME).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of two paragraphs "nn"; its field with an OnSubmit that counts, with the focus and the caret moved to the start with
    ///   Control+Home; a handler of Changed that counts.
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
    /// - A document of the paragraphs "ab" and "cde"; its field with the focus and the caret moved to the start with Control+Home.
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

    /// <summary>
    /// The field is as high as its blocks, and no higher than the app's MaxHeight, above which the blocks scroll in it (design §13.1,
    /// "欄の高さ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of no height over three paragraphs "nn"; a field of MaxHeight 100 over 40 paragraphs "nn", with the list's state,
    ///   the focus, and the caret at the end.
    ///
    /// Steps:
    /// - Settle; read the heights of the two fields and the scroll's greatest offset of the second.
    ///
    /// Expected:
    /// - The first is as high as its three paragraphs and the two gaps between them, the last paragraph's bottom less the first's
    ///   top; the second is 100 high, and its blocks scroll by more than 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Field_GrowsWithItsBlocks_UpToItsMaxHeight()
    {
        var state = new VirtualListState();
        var small = new Document(Paragraph("nn"), Paragraph("nn"), Paragraph("nn"));
        var large = new Document([.. Enumerable.Range(0, 40).Select(_ => Paragraph("nn"))]);
        Element grown = default;
        Element capped = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Elements.Column(
                grown = RichTextField(small, new RichTextFieldOptions(), null).Width(300),
                capped = RichTextField(large, new RichTextFieldOptions(), state).Width(300).MaxHeight(100)
            )
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(capped));
        _ = app.PumpAndSettle();
        Rect grownBox = app.Tree.WindowBoxOf(grown.Node);
        Rect firstLeaf = app.Tree.WindowBoxOf(FirstLeafUnder(app, grown.Node, 0));
        Rect lastLeaf = app.Tree.WindowBoxOf(FirstLeafUnder(app, grown.Node, 2));

        Assert.Equal(lastLeaf.Y + lastLeaf.Height - firstLeaf.Y, grownBox.Height, 1f);
        Assert.Equal(100f, app.Tree.WindowBoxOf(capped.Node).Height, 1f);
        Assert.True(state.Scroll.MaxOffset.Get().Y > 0);
    }

    /// <summary>
    /// A read-only field shows no caret, and takes no typing and no Enter (design §13.1, "読むだけの欄").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A read-only field in red over the paragraphs "nn" and "nn", with the focus and the caret moved to the start with
    ///   Control+Home.
    ///
    /// Steps:
    /// - Settle; read the red rectangles. Type "a"; Enter; settle.
    ///
    /// Expected:
    /// - No red rectangle; the document's blocks "nn" and "nn".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ReadOnlyField_ShowsNoCaret()
    {
        var document = new Document(Paragraph("nn"), Paragraph("nn"));
        await using Field field = await Field.StartAsync(document, new RichTextFieldOptions { ReadOnly = true }, red: true);

        _ = field.App.PumpAndSettle();
        int carets = field.Fills().Count(static fill => fill.Color == Red);
        _ = field.App.Keyboard.Type("a");
        _ = field.App.Keyboard.Press(Key.Enter);
        _ = field.App.PumpAndSettle();

        Assert.Equal(0, carets);
        Assert.Equal(["nn", "nn"], Texts(document));
    }

    /// <summary>
    /// Up and Down keep the caret's column across blocks, as within one, at the x of the first of them (design §13.1, "上下の矢印").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of the paragraphs "nnnnnn", "nn", and "nnnnnn"; its field with the focus and the caret moved to the start with
    ///   Control+Home.
    ///
    /// Steps:
    /// - Right four times; Down twice; type "a". Settle, as frames come between typing and the next key; Up twice; type "b".
    ///
    /// Expected:
    /// - The blocks "nnnnnn", "nn", "nnnnann" after the first typing, past the short paragraph's end back at the fourth column; then
    ///   "nnnnnbn", "nn", "nnnnann": Up goes back to the fifth column of the first, where "a" moved the column to.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task UpAndDown_KeepTheColumnAcrossBlocks()
    {
        var document = new Document(Paragraph("nnnnnn"), Paragraph("nn"), Paragraph("nnnnnn"));
        await using Field field = await Field.StartAsync(document, new RichTextFieldOptions());
        HeadlessKeyboard keys = field.App.Keyboard;

        for (int i = 0; i < 4; i++)
        {
            _ = keys.Press(Key.Right);
        }

        _ = keys.Press(Key.Down);
        _ = keys.Press(Key.Down);
        _ = keys.Type("a");
        string[] down = Texts(document);
        _ = field.App.PumpAndSettle();
        _ = keys.Press(Key.Up);
        _ = keys.Press(Key.Up);
        _ = keys.Type("b");

        Assert.Equal(["nnnnnn", "nn", "nnnnann"], down);
        Assert.Equal(["nnnnnbn", "nn", "nnnnann"], Texts(document));
    }

    /// <summary>
    /// Right at a paragraph's end before a rule stops before the rule, after it, and at the start of the paragraph after; Left goes
    /// back the same way (design §13.1, "区切りの線を越える矢印"). The caret shows at the rule's left for the position before it and at
    /// its right for the one after.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of the paragraph "ab", a rule 10 high, and the paragraph "cd"; its field in red, with the focus and the caret
    ///   moved to the start with Control+Home.
    ///
    /// Steps:
    /// - End; Right; settle; read the red rectangle and the rule's box. Right; settle; read them. Right; type "x". Left three times;
    ///   settle; read the red rectangle. Left; type "y".
    ///
    /// Expected:
    /// - The red rectangle at the rule's left, then at its right, both as high as the rule, within the pixel its line is set on; "x"
    ///   at the start of "cd"; after the three Lefts, the rectangle at the rule's left again; "y" at the end of "ab".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_StopBeforeAndAfterARule()
    {
        var document = new Document(Paragraph("ab"), new RuleBlock(), Paragraph("cd"));
        DocumentLook look = DocumentLook.Plain with { Rule = static () => Elements.Box().Height(10) };
        await using Field field = await Field.StartAsync(document, new RichTextFieldOptions(), red: true, look: look);
        HeadlessKeyboard keys = field.App.Keyboard;

        _ = keys.Press(Key.End);
        _ = keys.Press(Key.Right);
        _ = field.App.PumpAndSettle();
        FillRectCommand before = Assert.Single(field.Fills().FindAll(static fill => fill.Color == Red));
        Rect rule = field.App.Tree.WindowBoxOf(field.RowOf(1));
        _ = keys.Press(Key.Right);
        _ = field.App.PumpAndSettle();
        FillRectCommand after = Assert.Single(field.Fills().FindAll(static fill => fill.Color == Red));
        _ = keys.Press(Key.Right);
        _ = keys.Type("x");
        for (int i = 0; i < 3; i++)
        {
            _ = keys.Press(Key.Left);
        }

        _ = field.App.PumpAndSettle();
        FillRectCommand back = Assert.Single(field.Fills().FindAll(static fill => fill.Color == Red));
        _ = keys.Press(Key.Left);
        _ = keys.Type("y");

        // The caret's line is set on whole pixels.
        Assert.Equal(rule.X, before.X, 0.5f);
        Assert.Equal(rule.Y, before.Y, 0.5f);
        Assert.Equal(10f, before.Height, 1f);
        Assert.Equal(rule.X + rule.Width - 1, after.X, 0.5f);
        Assert.Equal(rule.Y, after.Y, 0.5f);
        Assert.Equal((before.X, before.Y), (back.X, back.Y));
        Assert.Equal(["aby", string.Empty, "xcd"], Texts(document));
    }

    /// <summary>
    /// Control+Up goes to the start of the caret's paragraph, and from there to the start of the one before; Control+Down goes to the
    /// start of the next paragraph, and to the document's end from the last; Shift extends the selection (design §13.1, "段落の移動").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of the paragraphs "aa", "bb", and "cc"; its field with the focus and the caret moved to the start with
    ///   Control+Home.
    ///
    /// Steps:
    /// - Control+Down; type "1". Control+Up; type "2". Control+Up twice; type "3". Control+Down three times; type "4". Control+Home;
    ///   Control+Shift+Down; settle; read the selections of the first two paragraphs.
    ///
    /// Expected:
    /// - "1" at the start of "bb"; "2" at the start of that paragraph, before "1"; "3" at the start of "aa"; "4" at the end of "cc".
    ///   The first paragraph's text selected whole, the second's none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ControlUpAndDown_MoveByParagraphs()
    {
        var document = new Document(Paragraph("aa"), Paragraph("bb"), Paragraph("cc"));
        await using Field field = await Field.StartAsync(document, new RichTextFieldOptions());
        HeadlessKeyboard keys = field.App.Keyboard;

        _ = keys.Press(Key.Down, KeyModifiers.Control);
        _ = keys.Type("1");
        _ = keys.Press(Key.Up, KeyModifiers.Control);
        _ = keys.Type("2");
        _ = keys.Press(Key.Up, KeyModifiers.Control);
        _ = keys.Press(Key.Up, KeyModifiers.Control);
        _ = keys.Type("3");
        for (int i = 0; i < 3; i++)
        {
            _ = keys.Press(Key.Down, KeyModifiers.Control);
        }

        _ = keys.Type("4");
        _ = keys.Press(Key.Home, KeyModifiers.Control);
        _ = keys.Press(Key.Down, KeyModifiers.Control | KeyModifiers.Shift);
        _ = field.App.PumpAndSettle();

        Assert.Equal(["3aa", "21bb", "cc4"], Texts(document));
        Assert.Equal((0, 3), field.SelectionOf(0));
        Assert.Null(field.SelectionOf(1));
    }

    /// <summary>
    /// An empty paragraph in a selection shows a space's width in the selection's color, and so does the end of each paragraph the
    /// selection goes past; the last paragraph's end shows none (design §13.1, "選択の見た目").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of the paragraphs "nn", "", and "nn"; its field with the focus.
    ///
    /// Steps:
    /// - Control+A; settle; read the rectangles in the selection's color at the end of each paragraph.
    ///
    /// Expected:
    /// - One at the end of the first, one at the start of the empty one, as high as its line, within the pixel its line is set on,
    ///   each from 2 to 6 wide, and none at the end of the last.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EmptyParagraphInTheSelection_ShowsASpacesWidth()
    {
        var document = new Document(Paragraph("nn"), Paragraph(string.Empty), Paragraph("nn"));
        await using Field field = await Field.StartAsync(document, new RichTextFieldOptions());

        _ = field.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = field.App.PumpAndSettle();
        FillRectCommand first = Assert.Single(field.EndFills(0));
        FillRectCommand empty = Assert.Single(field.EndFills(1));
        Rect emptyLeaf = field.App.Tree.WindowBoxOf(field.LeafOf(1));

        Assert.InRange(first.Width, 2f, 6f);
        Assert.InRange(empty.Width, 2f, 6f);
        Assert.Equal(emptyLeaf.X, empty.X, 0.5f);
        Assert.Equal(emptyLeaf.Y, empty.Y, 0.5f);
        Assert.Equal(emptyLeaf.Height, empty.Height, 1f);
        Assert.Empty(field.EndFills(2));
    }

    /// <summary>
    /// The first focus puts the caret at the document's end; the focus that comes back finds it where it was (design §13.1,
    /// "初めのキャレット").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of the paragraphs "ab" and "cd"; its field with the focus, the caret left where the focus put it, and a focusable
    ///   box after it.
    ///
    /// Steps:
    /// - Type "x". Control+Home; Tab to the box; Shift+Tab back to the field; type "y".
    ///
    /// Expected:
    /// - "x" at the end of "cd"; "y" at the start of "ab".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FirstFocus_PutsTheCaretAtTheEnd_AndLaterOnesKeepIt()
    {
        var document = new Document(Paragraph("ab"), Paragraph("cd"));
        await using Field field = await Field.StartAsync(document, new RichTextFieldOptions(), other: true, home: false);
        HeadlessKeyboard keys = field.App.Keyboard;

        _ = keys.Type("x");
        string[] first = Texts(document);
        _ = keys.Press(Key.Home, KeyModifiers.Control);
        _ = keys.Press(Key.Tab);
        _ = keys.Press(Key.Tab, KeyModifiers.Shift);
        _ = keys.Type("y");

        Assert.Equal(["ab", "cdx"], first);
        Assert.Equal(["yab", "cdx"], Texts(document));
    }

    /// <summary>
    /// In a field that sends with Enter, Enter and Control+Enter call OnSubmit and split nothing; with SubmitWithModifier, Enter splits
    /// the block and only Control+Enter sends; with no OnSubmit, Enter splits and Control+Enter does nothing (design §13.1,
    /// "チャットの送信").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three fields, each over the paragraph "ab" with the focus and the caret moved to the start with Control+Home and then one
    ///   character right: with an OnSubmit that counts; with it and SubmitWithModifier; with no OnSubmit.
    ///
    /// Steps:
    /// - In each, Enter, then Control+Enter; settle; read the count and the blocks.
    ///
    /// Expected:
    /// - The first: 2 sent, the block "ab". The second: 1 sent, the blocks "a" and "b". The third: the blocks "a" and "b".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Enter_SendsOrSplits_AsTheFieldSends()
    {
        int sent = 0;
        var sends = new Document(Paragraph("ab"));
        (int Sent, string[] Blocks) withEnter = await PressEnters(sends, new RichTextFieldOptions { OnSubmit = () => sent++ }, () => sent);
        sent = 0;
        var splits = new Document(Paragraph("ab"));
        (int Sent, string[] Blocks) withModifier = await PressEnters(
            splits,
            new RichTextFieldOptions { OnSubmit = () => sent++, SubmitWithModifier = true },
            () => sent
        );
        var plain = new Document(Paragraph("ab"));
        (int Sent, string[] Blocks) none = await PressEnters(plain, new RichTextFieldOptions(), () => 0);

        Assert.Equal(2, withEnter.Sent);
        Assert.Equal(["ab"], withEnter.Blocks);
        Assert.Equal(1, withModifier.Sent);
        Assert.Equal(["a", "b"], withModifier.Blocks);
        Assert.Equal(["a", "b"], none.Blocks);

        static async Task<(int, string[])> PressEnters(Document document, RichTextFieldOptions options, Func<int> count)
        {
            await using Field field = await Field.StartAsync(document, options);
            _ = field.App.Keyboard.Press(Key.Right);
            _ = field.App.Keyboard.Press(Key.Enter);
            _ = field.App.Keyboard.Press(Key.Enter, KeyModifiers.Control);
            _ = field.App.PumpAndSettle();
            return (count(), Texts(document));
        }
    }

    /// <summary>
    /// The input method's commit sends nothing, nor a line break it commits alone (design §13.1, "チャットの送信").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with an OnSubmit that counts over the paragraph "ab", with the focus and the caret at the end.
    ///
    /// Steps:
    /// - Compose "か"; commit "課". Commit a line break alone; settle.
    ///
    /// Expected:
    /// - Nothing sent; one block, "ab課\n".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InputMethodsCommit_SendsNothing()
    {
        int sent = 0;
        var document = new Document(Paragraph("ab"));
        await using Field field = await Field.StartAsync(document, new RichTextFieldOptions { OnSubmit = () => sent++ }, home: false);

        _ = field.App.Ime.Compose("か", 1);
        _ = field.App.Ime.Commit("課");
        _ = field.App.Ime.Commit("\n");
        _ = field.App.PumpAndSettle();

        Assert.Equal(0, sent);
        Assert.Equal(["ab課\n"], Texts(document));
    }

    /// <summary>
    /// The placeholder shows while the document is one empty paragraph, and not while text is composed in it, nor over two empty
    /// paragraphs or one with text (design §13.1, "案内の文字").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with the placeholder "Hint" over one empty paragraph, with the focus; a second one over two empty paragraphs.
    ///
    /// Steps:
    /// - Read whether the first's placeholder is hidden. Compose "か"; read it. Cancel; read it. Type "a"; read it. Read the
    ///   second's.
    ///
    /// Expected:
    /// - Shown, hidden, shown, hidden; the second's hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Placeholder_ShowsOverOneEmptyParagraph()
    {
        var options = new RichTextFieldOptions { Placeholder = "Hint" };
        bool[] hidden = new bool[4];
        await using (Field field = await Field.StartAsync(new Document(Paragraph(string.Empty)), options))
        {
            hidden[0] = field.PlaceholderHidden();
            _ = field.App.Ime.Compose("か", 1);
            _ = field.App.PumpAndSettle();
            hidden[1] = field.PlaceholderHidden();
            _ = field.App.Ime.Cancel();
            _ = field.App.PumpAndSettle();
            hidden[2] = field.PlaceholderHidden();
            _ = field.App.Keyboard.Type("a");
            _ = field.App.PumpAndSettle();
            hidden[3] = field.PlaceholderHidden();
        }

        await using Field two = await Field.StartAsync(new Document(Paragraph(string.Empty), Paragraph(string.Empty)), options);

        Assert.Equal([false, true, false, true], hidden);
        Assert.True(two.PlaceholderHidden());
    }

    /// <summary>
    /// A selected rule beside selected text, in light, in dark, and in high contrast: the rule's box in the selection's color at half
    /// its strength, over the line (design §13.1, "選んだ区切り線"). In high contrast the selection's colors are the system's
    /// Highlight and HighlightText, as the Windows host reads them, and the line is in WindowText.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field 300 wide over the paragraph "Selected text", a rule of a 1 px line in 8 px above and below, and the paragraph
    ///   "More text", with the focus; a gray line in black on white, a gray line in white on #202020, and, in high contrast, a
    ///   white line in white on black with the selection in #8EE3F0 under #263B50.
    ///
    /// Steps:
    /// - Control+A; settle.
    ///
    /// Expected:
    /// - The pictures rich-text-field-rule-light.png, rich-text-field-rule-dark.png, and rich-text-field-rule-high-contrast.png.
    /// </remarks>
    /// <param name="theme">The picture's theme: light, dark, or high-contrast.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("light")]
    [InlineData("dark")]
    [InlineData("high-contrast")]
    public async Task Pixels_SelectedRuleBesideSelectedText(string theme)
    {
        bool contrast = theme == "high-contrast";
        (Color background, Color foreground, Color line) = theme switch
        {
            "light" => (Color.FromRgb(0xFFFFFF), Color.FromRgb(0x000000), Color.FromRgb(0x8A8A8A)),
            "dark" => (Color.FromRgb(0x202020), Color.FromRgb(0xFFFFFF), Color.FromRgb(0x8A8A8A)),
            _ => (Contrast.Window, Contrast.WindowText, Contrast.WindowText),
        };
        var document = new Document(Paragraph("Selected text"), new RuleBlock(), Paragraph("More text"));
        DocumentLook look = DocumentLook.Plain with { Rule = () => Elements.Box(Elements.Box().Height(1).Background(line)).Padding(0, 8) };
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Elements
                    .Column(field = RichTextField(document, new RichTextFieldOptions(), null, look).Width(300))
                    .Padding(10)
                    .Background(background)
                    .Foreground(foreground)
                    .FontSize(14)
                    .Width(320)
                    .Height(120),
            new HeadlessOptions
            {
                Width = 320,
                Height = 120,
                Renderer = static () => new WarpRenderer(),
                SystemAppearance = contrast ? new SystemAppearance(ColorScheme.Dark, true, null, Contrast) : default,
            }
        );
        if (contrast)
        {
            app.Tree.SetTextEditing(
                app.Tree.TextEditing with
                {
                    SelectionBackground = Contrast.Highlight,
                    SelectionForeground = Contrast.HighlightText,
                }
            );
        }

        _ = app.PumpAndSettle();
        Assert.True(app.Focus(field));
        _ = app.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync($"rich-text-field-rule-{theme}.png");
    }

    /// <summary>
    /// A press on a rule selects the rule whole, from its offset 0 to its offset 1, and the rule's box shows in the selection's color
    /// at half its strength (design §13.1, "区切り線を押した時" and "選んだ区切り線").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of the paragraph "ab", a rule 10 high, and the paragraph "cd"; its field in red, with the focus and the caret moved
    ///   to the start with Control+Home.
    ///
    /// Steps:
    /// - Press the rule's middle; settle; read the rectangles at half the selection's color, the red ones, and the paragraphs'
    ///   selections. Shift+Left; settle; read the red rectangle.
    ///
    /// Expected:
    /// - One rectangle at half the selection's color, the rule's box within the pixel it is set on; no red one; no selection in either paragraph. After Shift+Left,
    ///   which moves the selection's moving end back from offset 1 to its anchor at offset 0, the red caret at the rule's left.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressOnARule_SelectsItWhole()
    {
        await using Field field = await Field.StartAsync(RuleDocument(), new RichTextFieldOptions(), red: true, look: TenHighRule);
        Rect rule = field.App.Tree.WindowBoxOf(field.RowOf(1));

        field.Click(rule.X + (rule.Width / 2), rule.Y + (rule.Height / 2));
        _ = field.App.PumpAndSettle();
        List<FillRectCommand> selected = field.RuleFills();
        int reds = field.Fills().FindAll(static fill => fill.Color == Red).Count;
        (int, int)?[] texts = [field.SelectionOf(0), field.SelectionOf(2)];
        _ = field.App.Keyboard.Press(Key.Left, KeyModifiers.Shift);
        _ = field.App.PumpAndSettle();
        FillRectCommand caret = Assert.Single(field.Fills().FindAll(static fill => fill.Color == Red));

        FillRectCommand box = Assert.Single(selected);

        // The layer's box is set on whole pixels.
        Assert.Equal((rule.X, rule.Width, rule.Height), (box.X, box.Width, box.Height));
        Assert.Equal(rule.Y, box.Y, 0.5f);
        Assert.Equal(0, reds);
        Assert.Equal([null, null], texts);
        Assert.Equal(rule.X, caret.X, 0.5f);
    }

    /// <summary>
    /// A selected rule goes with Delete, and with Backspace, and the paragraphs around it stay (design §13.1, "区切り線を押した時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of the paragraph "ab", a rule 10 high, and the paragraph "cd"; its field with the focus.
    ///
    /// Steps:
    /// - Press the rule's middle; press Delete, or Backspace.
    ///
    /// Expected:
    /// - The blocks "ab" and "cd", with no rule.
    /// </remarks>
    /// <param name="backspace">Whether the key is Backspace rather than Delete.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectedRule_GoesWithDeleteAndBackspace(bool backspace)
    {
        Document document = RuleDocument();
        await using Field field = await Field.StartAsync(document, new RichTextFieldOptions(), look: TenHighRule);
        Rect rule = field.App.Tree.WindowBoxOf(field.RowOf(1));

        field.Click(rule.X + (rule.Width / 2), rule.Y + (rule.Height / 2));
        _ = field.App.Keyboard.Press(backspace ? Key.Back : Key.Delete);

        Assert.Equal(["ab", "cd"], Texts(document));
        Assert.DoesNotContain(document.Blocks, static block => block is RuleBlock);
    }

    /// <summary>
    /// Typing over a selected rule puts the text in its place, as typing over any selection does (design §13.1, "区切り線を押した時",
    /// and the editor's "打った文字の書式").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of the paragraph "ab", a rule 10 high, and the paragraph "cd"; its field with the focus.
    ///
    /// Steps:
    /// - Press the rule's middle; type "x".
    ///
    /// Expected:
    /// - The blocks "ab", "x", and "cd": "x" in a paragraph of its own in the rule's place.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TypingOverASelectedRule_ReplacesIt()
    {
        Document document = RuleDocument();
        await using Field field = await Field.StartAsync(document, new RichTextFieldOptions(), look: TenHighRule);
        Rect rule = field.App.Tree.WindowBoxOf(field.RowOf(1));

        field.Click(rule.X + (rule.Width / 2), rule.Y + (rule.Height / 2));
        _ = field.App.Keyboard.Type("x");

        Assert.Equal(["ab", "x", "cd"], Texts(document));
        Assert.DoesNotContain(document.Blocks, static block => block is RuleBlock);
    }

    /// <summary>
    /// Shift and a press on a rule take the selection from its anchor over the whole rule, from above and from below (design §13.1,
    /// "区切り線を押した時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of the paragraph "ab", a rule 10 high, and the paragraph "cd"; its field with the focus and the caret moved to
    ///   the start with Control+Home.
    ///
    /// Steps:
    /// - Right; Shift and a press on the rule's middle; settle; read the paragraphs' selections and the rectangles at half the
    ///   selection's color. Control+End; Left; Shift and a press on the rule's middle; settle; read them again.
    ///
    /// Expected:
    /// - From above: "ab" selected from 1 to 2, "cd" not, the rule's box filled. From below: "ab" not, "cd" from 0 to 1, the rule's box
    ///   filled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ShiftPressOnARule_ExtendsTheSelectionOverIt()
    {
        await using Field field = await Field.StartAsync(RuleDocument(), new RichTextFieldOptions(), look: TenHighRule);
        HeadlessKeyboard keys = field.App.Keyboard;
        Rect rule = field.App.Tree.WindowBoxOf(field.RowOf(1));
        var middle = new Vector2(rule.X + (rule.Width / 2), rule.Y + (rule.Height / 2));

        _ = keys.Press(Key.Right);
        field.Press(middle, KeyModifiers.Shift);
        _ = field.App.PumpAndSettle();
        (int, int)?[] above = [field.SelectionOf(0), field.SelectionOf(2)];
        int aboveFills = field.RuleFills().Count;
        _ = keys.Press(Key.End, KeyModifiers.Control);
        _ = keys.Press(Key.Left);
        field.Press(middle, KeyModifiers.Shift);
        _ = field.App.PumpAndSettle();
        (int, int)?[] below = [field.SelectionOf(0), field.SelectionOf(2)];
        int belowFills = field.RuleFills().Count;

        Assert.Equal([(1, 2), null], above);
        Assert.Equal(1, aboveFills);
        Assert.Equal([null, (0, 1)], below);
        Assert.Equal(1, belowFills);
    }

    /// <summary>
    /// A drag from a rule selects the rule whole and the text to where the pointer is, down and up (design §13.1, "区切り線を押した時");
    /// back over the rule, the rule alone stays selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of the paragraph "ab", a rule 10 high, and the paragraph "cd"; its field with the focus.
    ///
    /// Steps:
    /// - Press the rule's middle; move to between "c" and "d"; settle; read the paragraphs' selections and the rectangles at half the
    ///   selection's color. Move back to the rule's middle; settle; read them. Move to between "a" and "b"; release; settle; read them.
    ///
    /// Expected:
    /// - Down: "ab" not selected, "cd" from 0 to 1, the rule's box filled. Back on the rule: neither paragraph, the rule's box filled.
    ///   Up: "ab" from 1 to 2, "cd" not, the rule's box filled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DragFromARule_SelectsItAndTheTextToThePointer()
    {
        await using Field field = await Field.StartAsync(RuleDocument(), new RichTextFieldOptions(), look: TenHighRule);
        HeadlessPointer pointer = field.App.Pointer;
        Rect rule = field.App.Tree.WindowBoxOf(field.RowOf(1));
        Vector2 middle = new(rule.X + (rule.Width / 2), rule.Y + (rule.Height / 2));

        Move(pointer, middle);
        pointer.Down();
        Move(pointer, field.PointAt(2, 1));
        _ = field.App.PumpAndSettle();
        ((int, int)?[], int) down = ([field.SelectionOf(0), field.SelectionOf(2)], field.RuleFills().Count);
        Move(pointer, middle);
        _ = field.App.PumpAndSettle();
        ((int, int)?[], int) back = ([field.SelectionOf(0), field.SelectionOf(2)], field.RuleFills().Count);
        Move(pointer, field.PointAt(0, 1));
        pointer.Up();
        _ = field.App.PumpAndSettle();
        ((int, int)?[], int) up = ([field.SelectionOf(0), field.SelectionOf(2)], field.RuleFills().Count);

        Assert.Equal([null, (0, 1)], down.Item1);
        Assert.Equal(1, down.Item2);
        Assert.Equal([null, null], back.Item1);
        Assert.Equal(1, back.Item2);
        Assert.Equal([(1, 2), null], up.Item1);
        Assert.Equal(1, up.Item2);
    }

    // The paragraph "ab", a rule, and the paragraph "cd".
    private static Document RuleDocument() => new(Paragraph("ab"), new RuleBlock(), Paragraph("cd"));

    // A look whose rule is an empty box 10 high.
    private static readonly DocumentLook TenHighRule = DocumentLook.Plain with { Rule = static () => Elements.Box().Height(10) };

    private static void Move(HeadlessPointer pointer, Vector2 point) => pointer.Move((int)MathF.Round(point.X), (int)MathF.Round(point.Y));

    private static ParagraphBlock Paragraph(string text) => new(new InlineText(text));

    private static string[] Texts(Document document) =>
        [.. document.Blocks.Select(static block => DocumentEditor.TextOf(block)?.Text ?? string.Empty)];

    // The first text leaf of the row at an index of a field's list.
    private static NodeHandle FirstLeafUnder(HeadlessApp app, NodeHandle field, int index)
    {
        UiTree tree = app.Tree;
        NodeHandle row = tree.Nodes.GetRef(tree.Nodes.GetRef(field).FirstChild).FirstChild;
        for (int i = 0; i < index; i++)
        {
            row = tree.Nodes.GetRef(row).NextSibling;
        }

        return LeafUnder(tree, row);
    }

    private static NodeHandle LeafUnder(UiTree tree, NodeHandle node)
    {
        if (tree.Nodes.GetRef(node).Text is not null)
        {
            return node;
        }

        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            if (LeafUnder(tree, child) is { IsNone: false } found)
            {
                return found;
            }
        }

        return default;
    }

    // A field in a headless app, with the focus.
    private sealed class Field(HeadlessApp app, Element element) : IAsyncDisposable
    {
        public HeadlessApp App { get; } = app;

        public Element Element { get; } = element;

        // Starts the field with the focus, and moves the caret to the document's start with Control+Home unless told not to: the
        // first focus puts it at the end.
        public static async Task<Field> StartAsync(
            Document document,
            RichTextFieldOptions options,
            VirtualListState? state = null,
            bool red = false,
            bool other = false,
            DocumentLook? look = null,
            bool home = true
        )
        {
            Element field = default;
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                field = RichTextField(document, options, state, look).Width(400).Height(300);
                if (red)
                {
                    field = field.Foreground(Red);
                }

                return other ? Elements.Column(field, Elements.Box().Width(20).Height(20).Focusable()) : field;
            });
            _ = app.PumpAndSettle();
            Assert.True(app.Focus(field));
            if (home)
            {
                _ = app.Keyboard.Press(Key.Home, KeyModifiers.Control);
            }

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
                if (LeafUnder(tree, row) is { IsNone: false } leaf)
                {
                    made.Add(tree.Nodes.GetRef(leaf).Text!.Text.ToString());
                }
            }

            return [.. made];
        }

        // The row at an index of the list's rows.
        public NodeHandle RowOf(int index)
        {
            UiTree tree = App.Tree;
            NodeHandle row = tree.Nodes.GetRef(Scroller).FirstChild;
            for (int i = 0; i < index; i++)
            {
                row = tree.Nodes.GetRef(row).NextSibling;
            }

            return row;
        }

        // The text leaf of the block made at an index of the list's rows.
        public NodeHandle LeafOf(int index) => LeafUnder(App.Tree, RowOf(index));

        // The selection a block's leaf draws; null for none.
        public (int Start, int End)? SelectionOf(int index) =>
            App.Tree.Nodes.GetRef(LeafOf(index)).Text!.Selection is { IsEmpty: false } selection ? (selection.Start, selection.End) : null;

        // The rectangles in the selection's color that start where a block's text ends, on its last line.
        public List<FillRectCommand> EndFills(int index)
        {
            UiTree tree = App.Tree;
            NodeHandle leaf = LeafOf(index);
            Rect box = tree.WindowBoxOf(leaf);
            TextLeaf text = tree.Nodes.GetRef(leaf).Text!;
            float end = box.X + (text.Length > 0 ? TextCaret.CaretGeometry(text, text.Length, Affinity.Upstream).Rect.X : 0);
            Color color = tree.TextEditing.SelectionBackground;
            return Fills()
                .FindAll(fill => fill.Color == color && Math.Abs(fill.X - end) < 0.5f && fill.Y >= box.Y - 0.5f && fill.Y < box.Y + box.Height);
        }

        // Whether the placeholder is hidden.
        public bool PlaceholderHidden() => App.Tree.WrittenStyleOf(App.Find("Hint").Node).Hidden;

        // The rectangles the last frame filled in the selection's color at half its strength, a selected rule's.
        public List<FillRectCommand> RuleFills()
        {
            Color color = App.Tree.TextEditing.SelectionBackground;
            Color half = color with { A = (byte)(color.A / 2) };
            return Fills().FindAll(fill => fill.Color == half);
        }

        // The point in the middle of the line at an offset of the text of the block at an index.
        public Vector2 PointAt(int index, int offset)
        {
            NodeHandle leaf = LeafOf(index);
            Rect box = App.Tree.WindowBoxOf(leaf);
            Rect caret = TextCaret.CaretGeometry(App.Tree.Nodes.GetRef(leaf).Text!, offset, Affinity.Downstream).Rect;
            return new Vector2(box.X + caret.X, box.Y + caret.Y + (caret.Height / 2));
        }

        // Presses and releases the left button at a point of the window with modifiers.
        public void Press(Vector2 point, KeyModifiers modifiers)
        {
            App.Pointer.Move((int)MathF.Round(point.X), (int)MathF.Round(point.Y), modifiers);
            App.Pointer.Down(modifiers: modifiers);
            App.Pointer.Up(modifiers: modifiers);
        }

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
            App.Tree.MainWindow.Focus.Lose(Element.Node);
            _ = App.PumpAndSettle();
            await App.DisposeAsync();
        }

        // The box the blocks scroll in, the field's first child.
        private NodeHandle Scroller => App.Tree.Nodes.GetRef(Element.Node).FirstChild;
    }
}
