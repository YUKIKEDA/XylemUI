using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The document and its view (row DV4's first PR, design §13.1, "文書の形" and "文書の表示"), over a headless window of 800 × 600.
// Their texts need HarfBuzz (Windows only until rows P04 and P06), so these tests are here, not in XylemUI.Primitives.Tests.
public sealed class DocumentViewTests
{
    // The positions of Marks_Images_Alignments_AndNumbers_AreShown whose ranges are read for the mark of code.
    private static readonly int[] CodeAtPositions = [6, 8, 17, 19];

    /// <summary>
    /// The view makes only the blocks that show and those within the cache extent, at the top and after a scroll into the middle of
    /// a long document (design §13.1, "文書の表示": "長い文書でも、見える分だけを作る").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of 10,000 paragraphs "p0" to "p9999"; its view 400 × 300, with the list's state.
    ///
    /// Steps:
    /// - Settle; read the paragraphs of the accessibility tree and their boxes. Scroll to 100,000; settle; read them again.
    ///
    /// Expected:
    /// - Both times: from 1 to 60 paragraphs, each within the view and the cache extent (250 before and after); the first time
    ///   "p0" among them, the second time not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LongDocument_MakesOnlyTheBlocksThatShow()
    {
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            DocumentView(new Document([.. Enumerable.Range(0, 10_000).Select(i => Paragraph($"p{i}"))]), DocumentLook.Plain, null, state)
                .Width(400)
                .Height(300)
        );
        _ = app.PumpAndSettle();
        string[] first = Made(app);
        state.Scroll.ScrollTo(new Vector2(0, 100_000));
        _ = app.PumpAndSettle();
        string[] middle = Made(app);

        Assert.InRange(first.Length, 1, 60);
        Assert.Contains("p0", first);
        Assert.InRange(middle.Length, 1, 60);
        Assert.DoesNotContain("p0", middle);
    }

    /// <summary>
    /// Each kind of block shows with its role in the accessibility tree (design §13.1, "文書の表示", a11y): the view is a document, a
    /// heading has its level, a list and its items have their places and count, an item's box is a check box that cannot change,
    /// the marks of a list's items are left out, a quote is a blockquote over its blocks, code is code, a table is a table of rows,
    /// header cells, and cells with their places and counts, and a rule is a separator.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a heading of level 2 "Title", a paragraph "Plain bold", a list numbered from 3 of "three" and "four", a list of
    ///   a checked item "done" and an unchecked one "todo", a quote of a paragraph "quoted", a block of code "int x;", a table of 2
    ///   columns with a header row "A", "B" and a row "1", "2", and a rule; its view 600 × 500.
    ///
    /// Steps:
    /// - Settle; read the accessibility tree.
    ///
    /// Expected:
    /// - One Document; a Heading "Title" of level 2; Paragraphs, each a node over its own Text, "Plain bold", "three", "four",
    ///   "done", "todo", and "quoted", the Texts "Plain bold" and "quoted" among them; two Lists, whose ListItems, the only ones of
    ///   the tree (the view's rows are none), are at 1 and 2 of 2; no Text "3." or "4."; a CheckBox checked and one unchecked, both
    ///   read-only; one Blockquote, over the Paragraph "quoted"; a Code; a Table of 2 rows and 2 columns, its Rows at 1 and 2, ColumnHeaders "A" and "B" at columns 1 and 2,
    ///   Cells "1" and "2"; a Separator.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EachKindOfBlock_HasItsRole()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            DocumentView(
                    new Document(
                        new HeadingBlock(2, new InlineText("Title")),
                        new ParagraphBlock(new InlineText("Plain bold", new InlineRun(6, 4, InlineMarks.Strong))),
                        new ListBlock(3, Item(null, "three"), Item(null, "four")),
                        new ListBlock(null, Item(true, "done"), Item(false, "todo")),
                        new QuoteBlock(Paragraph("quoted")),
                        new CodeBlock("cs", "int x;"),
                        new TableBlock(
                            [TextAlignment.Start, TextAlignment.End],
                            new TableBlockRow(Cell("A"), Cell("B")),
                            new TableBlockRow(Cell("1"), Cell("2"))
                        ),
                        new RuleBlock()
                    )
                )
                .Width(600)
                .Height(500)
        );
        _ = app.PumpAndSettle();

        _ = Assert.Single(app.FindByRole(SemanticsRole.Document));
        Assert.Equal(2, app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Heading, "Title"))).Level);
        Assert.Equal(
            ["Plain bold", "three", "four", "done", "todo", "quoted"],
            app.FindByRole(SemanticsRole.Paragraph).Select(p => TextUnder(app, p))
        );
        _ = Assert.Single(app.FindByRole(SemanticsRole.Text, "Plain bold"));
        _ = Assert.Single(app.FindByRole(SemanticsRole.Text, "quoted"));
        Assert.Equal(2, app.FindByRole(SemanticsRole.List).Count);
        (int, int)[] items = [.. app.FindByRole(SemanticsRole.ListItem).Select(e => Place(app.AccessibilityOf(e)))];
        Assert.Equal([(1, 2), (2, 2), (1, 2), (2, 2)], items);
        Assert.Empty(app.FindByRole(SemanticsRole.Text, "3."));
        Assert.Empty(app.FindByRole(SemanticsRole.Text, "4."));
        SemanticsStates[] boxes = [.. app.FindByRole(SemanticsRole.CheckBox).Select(e => app.AccessibilityOf(e).States)];
        Assert.Equal(
            [SemanticsStates.Checkable | SemanticsStates.Checked | SemanticsStates.ReadOnly, SemanticsStates.Checkable | SemanticsStates.ReadOnly],
            boxes
        );
        Element quote = Assert.Single(app.FindByRole(SemanticsRole.Blockquote));
        Assert.Equal("quoted", TextUnder(app, Assert.Single(app.FindByRole(SemanticsRole.Paragraph), p => Holds(app, quote.Node, p.Node))));
        _ = Assert.Single(app.FindByRole(SemanticsRole.Code));
        AccessibilityNodeInfo table = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Table)));
        Assert.Equal((2, 2), (table.RowCount, table.ColumnCount));
        Assert.Equal([1, 2], app.FindByRole(SemanticsRole.Row).Select(e => app.AccessibilityOf(e).RowIndex));
        Assert.Equal([1, 2], app.FindByRole(SemanticsRole.ColumnHeader).Select(e => app.AccessibilityOf(e).ColumnIndex));
        Assert.Equal(["A", "B"], app.FindByRole(SemanticsRole.ColumnHeader).Select(e => app.AccessibilityOf(e).Name));
        Assert.Equal(["1", "2"], app.FindByRole(SemanticsRole.Cell).Select(e => app.AccessibilityOf(e).Name));
        _ = Assert.Single(app.FindByRole(SemanticsRole.Separator));
    }

    /// <summary>
    /// A quote is named in the window's language, so that a screen reader reads where it starts (the owner's decision on Issue
    /// #1999), and the name follows a change of the language.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a quote of a paragraph "quoted"; its view 400 × 200; the app's locales Japanese and English, the system's
    ///   Japanese.
    ///
    /// Steps:
    /// - Settle; read the Blockquote's name. Set the system's locales to English; settle; read it again.
    ///
    /// Expected:
    /// - "引用", then "Quote".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Quote_IsNamedInTheWindowsLanguage()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => DocumentView(new Document(new QuoteBlock(Paragraph("quoted")))).Width(400).Height(200),
            new HeadlessOptions { SupportedLocales = [CldrLocales.Ja, CldrLocales.En], SystemLocales = ["ja"] }
        );
        _ = app.PumpAndSettle();
        string? japanese = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Blockquote))).Name;

        app.SetSystemLocales(["en"]);
        _ = app.PumpAndSettle();

        Assert.Equal(("引用", "Quote"), (japanese, app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Blockquote))).Name));
    }

    /// <summary>
    /// The view shows each mark of a run in its style, an image as its alternative text, a table's cells in their column's
    /// alignment, and a list's items after their numbers from the list's start or after bullets (design §13.1, "文書の形": "範囲ごと
    /// の印", "文書の表示", and "画像": "null か、返らない時は、代わりの文字を出す").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A look whose code is in the family "Consolas". A document of a paragraph "B I S U C ￼." with a strong run at 0, an
    ///   emphasized run at 2, a struck run at 4, an underlined run at 6, a strong run of code at 8, and an image "cat.png" with the
    ///   alternative "a cat" at 10, then " O K" with a strong run at 13 whose own style is red on yellow, 20 in size, in "Arial",
    ///   and a code run at 15 whose own family is "Georgia"; given through the options. A table of three columns aligned to the start, the end, and the center, with a header row and a
    ///   row; a list from 3 of two items; a list of bullets of two items. Its view 600 × 500.
    ///
    /// Steps:
    /// - Settle; read the paragraph's text leaf, the alignments of the cells' leaves, and the first text under each list item.
    ///
    /// Expected:
    /// - The paragraph reads "B I S U C a cat. O K". At 0 the font is bold; at 1 no run sets a font; at 2 it is italic; at 4 the
    ///   line goes through; at 6 it goes under; at 8 the family is "Consolas" and the weight bold; at 17 the family is "Arial", the
    ///   weight bold, the size 20, the color red, and the background yellow; at 19 the family is "Georgia"; the ranges at 8 and 19
    ///   are code, which takes no space between Japanese and Latin text inside it (design §4.14, "コード"), and those at 6 and 17 are
    ///   not; the leaf's accessible text is the same. The cells of both rows are aligned to the start, the end, and the center. The items read "3.", "4.", "•", "•".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Marks_Images_Alignments_AndNumbers_AreShown()
    {
        var code = new FontRequest("Consolas", FontWeight.Normal, FontSlant.Normal, FontStretch.Normal);
        DocumentLook look = DocumentLook.Plain with { Code = new SpanStyle(Font: code) };
        var text = new InlineText(
            "B I S U C \uFFFC. O K",
            new InlineRun(0, 1, InlineMarks.Strong),
            new InlineRun(2, 1, InlineMarks.Emphasis),
            new InlineRun(4, 1, InlineMarks.Strikethrough),
            new InlineRun(6, 1, InlineMarks.Underline),
            new InlineRun(8, 1, InlineMarks.Code | InlineMarks.Strong),
            new InlineRun(10, 1, InlineMarks.None, Image: new InlineImage("cat.png", "a cat")),
            new InlineRun(13, 1, InlineMarks.Strong, Style: new InlineStyle(Red, Yellow, 20, "Arial")),
            new InlineRun(15, 1, InlineMarks.Code, Style: new InlineStyle(FontFamily: "Georgia"))
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            DocumentView(
                    new Document(
                        new ParagraphBlock(text),
                        new TableBlock(
                            [TextAlignment.Start, TextAlignment.End, TextAlignment.Center],
                            new TableBlockRow(Cell("A"), Cell("B"), Cell("C")),
                            new TableBlockRow(Cell("1"), Cell("2"), Cell("3"))
                        ),
                        new ListBlock(3, Item(null, "three"), Item(null, "four")),
                        new ListBlock(null, Item(null, "one"), Item(null, "two"))
                    ),
                    new DocumentViewOptions { Look = look }
                )
                .Width(600)
                .Height(500)
        );
        _ = app.PumpAndSettle();

        TextLeaf leaf = FirstLeaf(app, app.FindByRole(SemanticsRole.Paragraph)[0].Node)!;
        Assert.Equal("B I S U C a cat. O K", leaf.Text.ToString());
        Assert.Equal(FontWeight.Bold, FontAt(leaf, 0)?.Weight);
        Assert.Null(FontAt(leaf, 1));
        Assert.Equal(FontSlant.Italic, FontAt(leaf, 2)?.Slant);
        Assert.Equal(DecorationLines.LineThrough, LinesAt(leaf, 4));
        Assert.Equal(DecorationLines.Underline, LinesAt(leaf, 6));
        Assert.Equal(("Consolas", FontWeight.Bold), (FontAt(leaf, 8)?.Family, FontAt(leaf, 8)?.Weight));
        Assert.Equal(("Arial", FontWeight.Bold, 20f), (FontAt(leaf, 17)?.Family, FontAt(leaf, 17)?.Weight, SizeAt(leaf, 17)));
        Assert.Equal((Red, Yellow), PaintAt(leaf, 17));
        Assert.Equal("Georgia", FontAt(leaf, 19)?.Family);
        Assert.Equal([false, true, false, true], CodeAtPositions.Select(at => CodeAt(leaf, at)));
        _ = Assert.Single(app.FindByRole(SemanticsRole.Text, "B I S U C a cat. O K"));
        TextAlignment[] columns = [TextAlignment.Start, TextAlignment.End, TextAlignment.Center];
        Assert.Equal(columns, app.FindByRole(SemanticsRole.ColumnHeader).Select(e => app.Tree.Nodes.GetRef(e.Node).Text!.Alignment));
        Assert.Equal(columns, app.FindByRole(SemanticsRole.Cell).Select(e => app.Tree.Nodes.GetRef(e.Node).Text!.Alignment));
        Assert.Equal(["3.", "4.", "•", "•"], app.FindByRole(SemanticsRole.ListItem).Select(e => TextUnder(app, e)));
    }

    /// <summary>
    /// The look given through the options draws the headings, the quotes, and the rules; without one, a rule is an empty box and a
    /// heading has no size of its own (design §13.1, "見た目の口" and "既定の形（DocumentLook.Plain）が見せるもの").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a heading "Title" of level 2, a quote of a paragraph "quoted", and a rule. A look whose headings are 40 less 4
    ///   per level in size, whose quotes are boxes with a padding of 10 around their blocks, and whose rules are boxes 3 high.
    ///
    /// Steps:
    /// - Show the document's view, 600 × 400, with the look through the options; settle; read the heading's size, the quoted text's
    ///   left edge, and the rule's height. Do the same with no options.
    ///
    /// Expected:
    /// - With the look: the size 32, the left edge 10, the height 3. With no options: no size, the left edge 0, the height 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LookFromTheOptions_DrawsHeadingsQuotesAndRules_AndThePlainOneDrawsNone()
    {
        var look = new DocumentLook
        {
            Heading = static level => new SpanStyle(Size: 40 - (4 * level)),
            Quote = static blocks => Elements.Box(blocks).Padding(10),
            Rule = static () => Elements.Box().Height(3),
        };

        Assert.Equal((32f, 10f, 3f), await Drawn(new DocumentViewOptions { Look = look }));
        Assert.Equal(((float?)null, 0f, 0f), await Drawn(null));

        static async Task<(float? Size, float Left, float Rule)> Drawn(DocumentViewOptions? options)
        {
            await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
                DocumentView(
                        new Document(new HeadingBlock(2, new InlineText("Title")), new QuoteBlock(Paragraph("quoted")), new RuleBlock()),
                        options
                    )
                    .Width(600)
                    .Height(400)
            );
            _ = app.PumpAndSettle();
            TextLeaf heading = app.Tree.Nodes.GetRef(Assert.Single(app.FindByRole(SemanticsRole.Heading)).Node).Text!;
            float left = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Text, "quoted"))).Bounds.X;
            float rule = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Separator))).Bounds.Height;
            return (SizeAt(heading, 0), left, rule);
        }
    }

    /// <summary>
    /// A block put in the place of another keeps that one's identity, and the view makes again only its row; a block put in before
    /// the others leaves their identities and their nodes as they were; each change moves the version (design §13.1, "文書の形":
    /// "中身の変わらないブロックは同じ Id を保つ", and "文書の表示": "変わったブロックだけを作り直す").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of paragraphs "a", "b", "c"; its view 400 × 300.
    ///
    /// Steps:
    /// - Settle; read the nodes of "a" and "c", the identities, and the version. Replace "b" with a paragraph "B"; settle. Put a
    ///   paragraph "z" before them; settle.
    ///
    /// Expected:
    /// - After the replacement: the second block is "B" with the identity of "b", "a" and "c" have the same nodes, and no node
    ///   reads "b"; the version is one more. After the insertion: the blocks are "z", "a", "B", "c", the three after "z" with the
    ///   identities they had, "a" and "c" with the same nodes; the version is two more.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ReplaceAndInsert_KeepTheIdentities_AndMakeOnlyTheBlocksThatChanged()
    {
        Document? document = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            document = new Document(Paragraph("a"), Paragraph("b"), Paragraph("c"));
            return DocumentView(document).Width(400).Height(300);
        });
        _ = app.PumpAndSettle();
        Element a = app.Find("a");
        Element c = app.Find("c");
        BlockId[] ids = [.. document!.Blocks.Select(b => b.Id)];
        int version = document.Version.Get();

        document.Replace(1, Paragraph("B"));
        _ = app.PumpAndSettle();
        BlockId replaced = document.Blocks[1].Id;
        bool sameAfterReplace = app.Find("a") == a && app.Find("c") == c;
        int noB = app.FindAll("b").Count;
        int versionAfterReplace = document.Version.Get();
        document.Insert(0, [Paragraph("z")]);
        _ = app.PumpAndSettle();

        Assert.Equal(ids[1], replaced);
        Assert.True(sameAfterReplace);
        Assert.Equal(0, noB);
        Assert.Equal(version + 1, versionAfterReplace);
        Assert.Equal(["z", "a", "B", "c"], document.Blocks.Select(b => ((ParagraphBlock)b).Text.Text));
        Assert.Equal(ids, document.Blocks.Skip(1).Select(b => b.Id));
        Assert.Equal(a, app.Find("a"));
        Assert.Equal(c, app.Find("c"));
        Assert.Equal(version + 2, document.Version.Get());
    }

    /// <summary>
    /// A table wider than the view scrolls across by itself: the table's box is as wide as the view, its last cell is past the
    /// view's right edge, and the paragraph after it is no wider than the view (design §13.1, "文書の表示").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a table of 4 columns whose header cells are 60 characters each, and a paragraph "after"; its view 300 ×
    ///   400 at the window's top left.
    ///
    /// Steps:
    /// - Settle; read the boxes of the table, its last header cell, and the paragraph.
    ///
    /// Expected:
    /// - The table's box from 0 to 300 across; the last header cell's right edge past 300; the paragraph's right edge at most 300;
    ///   the table offers to scroll right.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WideTable_ScrollsAcrossByItself()
    {
        string wide = new('w', 60);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            DocumentView(
                    new Document(
                        new TableBlock(
                            [TextAlignment.Start, TextAlignment.Start, TextAlignment.Start, TextAlignment.Start],
                            new TableBlockRow(Cell(wide), Cell(wide), Cell(wide), Cell("last"))
                        ),
                        Paragraph("after")
                    )
                )
                .Width(300)
                .Height(400)
        );
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo table = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Table)));
        Rect last = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.ColumnHeader, "last"))).Bounds;
        Rect after = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Text, "after"))).Bounds;

        Assert.Equal((0f, 300f), (table.Bounds.X, table.Bounds.X + table.Bounds.Width));
        Assert.True(last.X + last.Width > 300, $"The last cell ends at {last.X + last.Width}.");
        Assert.True(after.X + after.Width <= 300, $"The paragraph ends at {after.X + after.Width}.");
        Assert.True((table.ScrollActions & AccessibilityScrollActions.Right) != 0, $"The table offers {table.ScrollActions}.");
    }

    /// <summary>
    /// The runs of a block's text must be non-empty, inside the text, in its order, and apart, and an image's run must be one
    /// U+FFFC whose image's width and height, when given, are finite and above 0 (design §13.1, "文書の形": "平らで重ならない印の並び",
    /// "画像は 1 文字の空き（U+FFFC）"; the owner's decision on Issue #2076, comment 8092631445); a heading's level is from 1 to
    /// 6; a table's row has at most as many cells as the table has columns.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make text "abcd" with runs that overlap, an empty run, a run past the end, runs out of order, an image's run over "a", and
    ///   runs whose own style has a size of 0, a size that is not a number, and an empty font family; image runs over "￼" whose
    ///   image has a width of 0 and a height that is not a number;
    ///   make headings of level 0 and 7; make a table of 1 column with a row of 2 cells. Make text "a￼b" with an image's run at 1 and
    ///   a strong run at 2.
    ///
    /// Expected:
    /// - Each of the first throws; the last holds its two runs, its image 200 × 100.
    /// </remarks>
    [Fact]
    public void Runs_AreFlatAndApart_AndAnImageIsOneObjectCharacter()
    {
        var image = new InlineImage("cat.png", "a cat");

        _ = Assert.Throws<ArgumentException>(() =>
            new InlineText("abcd", new InlineRun(0, 2, InlineMarks.Strong), new InlineRun(1, 2, InlineMarks.Code))
        );
        _ = Assert.Throws<ArgumentException>(() => new InlineText("abcd", new InlineRun(1, 0, InlineMarks.Strong)));
        _ = Assert.Throws<ArgumentException>(() => new InlineText("abcd", new InlineRun(3, 2, InlineMarks.Strong)));
        _ = Assert.Throws<ArgumentException>(() =>
            new InlineText("abcd", new InlineRun(2, 1, InlineMarks.Strong), new InlineRun(0, 1, InlineMarks.Code))
        );
        _ = Assert.Throws<ArgumentException>(() => new InlineText("abcd", new InlineRun(0, 1, InlineMarks.None, Image: image)));
        _ = Assert.Throws<ArgumentException>(() => new InlineText("abcd", new InlineRun(0, 1, InlineMarks.None, Style: new InlineStyle(Size: 0))));
        _ = Assert.Throws<ArgumentException>(() =>
            new InlineText("abcd", new InlineRun(0, 1, InlineMarks.None, Style: new InlineStyle(Size: float.NaN)))
        );
        _ = Assert.Throws<ArgumentException>(() =>
            new InlineText("abcd", new InlineRun(0, 1, InlineMarks.None, Style: new InlineStyle(FontFamily: string.Empty)))
        );
        _ = Assert.Throws<ArgumentException>(() =>
            new InlineText("\uFFFC", new InlineRun(0, 1, InlineMarks.None, Image: new InlineImage("cat.png", "a cat", Width: 0)))
        );
        _ = Assert.Throws<ArgumentException>(() =>
            new InlineText("\uFFFC", new InlineRun(0, 1, InlineMarks.None, Image: new InlineImage("cat.png", "a cat", Height: float.NaN)))
        );
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new HeadingBlock(0, new InlineText("h")));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new HeadingBlock(7, new InlineText("h")));
        _ = Assert.Throws<ArgumentException>(() => new TableBlock([TextAlignment.Start], new TableBlockRow(Cell("1"), Cell("2"))));
        var sized = new InlineImage("cat.png", "a cat", 200, 100);
        var text = new InlineText("a\uFFFCb", new InlineRun(1, 1, InlineMarks.None, Image: sized), new InlineRun(2, 1, InlineMarks.Strong));
        Assert.Equal(2, text.Runs.Count);
        Assert.Equal((200f, 100f), (text.Runs[0].Image!.Width, text.Runs[0].Image!.Height));
    }

    /// <summary>
    /// A scroll of a long document that keeps its rows, with the accessibility tree made, allocates nothing (design §13.1, "測ること":
    /// "描くだけのフレームの割り当て 0").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of 10,000 paragraphs, each with a strong run; its view 400 × 300, with the list's state, scrolled to 100,000; the
    ///   tree made; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: scroll to 100,004 or 100,000 by the iteration's
    ///   number, which keeps the rows, and settle.
    ///
    /// Expected:
    /// - 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ScrollKeepingTheBlocks_AllocatesNothing()
    {
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            DocumentView(
                    new Document([
                        .. Enumerable
                            .Range(0, 10_000)
                            .Select(i => new ParagraphBlock(new InlineText($"paragraph {i} bold", new InlineRun(0, 9, InlineMarks.Strong)))),
                    ]),
                    DocumentLook.Plain,
                    null,
                    state
                )
                .Width(400)
                .Height(300)
        );
        _ = app.PumpAndSettle();
        state.Scroll.ScrollTo(new Vector2(0, 100_000));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        void Step(int index)
        {
            state.Scroll.ScrollTo(new Vector2(0, (index & 1) == 0 ? 100_004 : 100_000));
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 40; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    // The names of the paragraphs the view made, after checking that each is within the view of 300 and the cache extent of 250.
    private static string[] Made(HeadlessApp app)
    {
        IReadOnlyList<Element> made = app.FindByRole(SemanticsRole.Paragraph);
        foreach (Element paragraph in made)
        {
            Rect bounds = app.AccessibilityOf(paragraph).Bounds;
            Assert.True(bounds.Y + bounds.Height >= -250 && bounds.Y <= 300 + 250, $"A paragraph is at {bounds}.");
        }

        return [.. made.Select(p => TextUnder(app, p))];
    }

    private static (int Position, int Size) Place(AccessibilityNodeInfo info) => (info.PositionInSet, info.SizeOfSet);

    // The text of the first text leaf under a node, the node itself included, in the tree's order.
    private static string TextUnder(HeadlessApp app, Element element) => FirstLeaf(app, element.Node)?.Text.ToString() ?? string.Empty;

    private static bool Holds(HeadlessApp app, NodeHandle node, NodeHandle inner)
    {
        for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            if (child == inner || Holds(app, child, inner))
            {
                return true;
            }
        }

        return false;
    }

    // The first node under a node, or the node, that holds a text leaf; none when there is no leaf.
    private static NodeHandle FirstLeafNode(HeadlessApp app, NodeHandle node)
    {
        if (app.Tree.Nodes.GetRef(node).Text is not null)
        {
            return node;
        }

        for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            if (FirstLeafNode(app, child) is { IsNone: false } found)
            {
                return found;
            }
        }

        return default;
    }

    private static TextLeaf? FirstLeaf(HeadlessApp app, NodeHandle node)
    {
        ref UiNode n = ref app.Tree.Nodes.GetRef(node);
        if (n.Text is { } leaf)
        {
            return leaf;
        }

        for (NodeHandle child = n.FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            if (FirstLeaf(app, child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// Without <see cref="DocumentViewOptions.LinkClicked"/>, a click on a link opens its address with the window's launcher when it
    /// is http, https, or mailto, and opens nothing of another kind (design §13.1, "リンク"); the plain look underlines a link, and
    /// a struck link keeps both lines (the owner's decision on PR #2016, comment 8111025659).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A paragraph "aaaa bbbb cccc dddd eeee", whose runs "aaaa", "bbbb", "cccc", "dddd", and "eeee" link to
    ///   "https://example.com/a", "mailto:a@example.com", "file:///c:/a.txt", "#use", and "http://example.com/e", the last struck;
    ///   its view 400 × 200 at the window's top left.
    ///
    /// Steps:
    /// - Click the middle of each link's Hyperlink box in turn; settle; read the launched addresses and the lines over each word.
    ///
    /// Expected:
    /// - "https://example.com/a", "mailto:a@example.com", and "http://example.com/e" are launched, in that order; each word is
    ///   underlined, and "eeee" also struck through; the paragraph's text has 5 Hyperlink nodes, named by the words.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Link_OpensHttpHttpsAndMailtoAlone_AndIsUnderlined()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            DocumentView(new Document(new ParagraphBlock(LinkedWords(InlineMarks.Strikethrough)))).Width(400).Height(200)
        );
        _ = app.PumpAndSettle();

        ClickWords(app);

        Assert.Equal(
            ["https://example.com/a", "mailto:a@example.com", "http://example.com/e"],
            app.Launcher.Launched.Select(uri => uri.OriginalString)
        );
        Element paragraph = Assert.Single(app.FindByRole(SemanticsRole.Paragraph));
        TextLeaf leaf = FirstLeaf(app, paragraph.Node)!;
        Assert.Equal(
            [.. Enumerable.Repeat(DecorationLines.Underline, 4), DecorationLines.Underline | DecorationLines.LineThrough],
            Enumerable.Range(0, 5).Select(word => LinesAt(leaf, (word * 5) + 1))
        );
        _ = app.AccessibilityTree();
        AccessibilityNode text = app.Tree.MainWindow.Accessibility.Find(FirstLeafNode(app, paragraph.Node))!;
        Assert.Equal(["aaaa", "bbbb", "cccc", "dddd", "eeee"], text.Links.Select(link => link.Name));
    }

    /// <summary>
    /// With <see cref="DocumentViewOptions.LinkClicked"/>, a click on a link calls it with the address as the document has it, of
    /// any kind, and the window's launcher opens nothing (design §13.1, "リンク").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The paragraph of the test above, none struck; its view 400 × 200 with a LinkClicked that keeps the addresses.
    ///
    /// Steps:
    /// - Click the middle of each link's Hyperlink box in turn; settle; read the kept addresses and the launched ones.
    ///
    /// Expected:
    /// - The 5 addresses in order; nothing launched.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LinkClicked_GetsEachAddress_AndNothingOpens()
    {
        var clicked = new List<string>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            DocumentView(new Document(new ParagraphBlock(LinkedWords(InlineMarks.None))), new DocumentViewOptions { LinkClicked = clicked.Add })
                .Width(400)
                .Height(200)
        );
        _ = app.PumpAndSettle();

        ClickWords(app);

        Assert.Equal(["https://example.com/a", "mailto:a@example.com", "file:///c:/a.txt", "#use", "http://example.com/e"], clicked);
        Assert.Empty(app.Launcher.Launched);
    }

    // "aaaa bbbb cccc dddd eeee", each word a link, the last with the given marks.
    private static InlineText LinkedWords(InlineMarks last) =>
        new(
            "aaaa bbbb cccc dddd eeee",
            new InlineRun(0, 4, InlineMarks.None, "https://example.com/a"),
            new InlineRun(5, 4, InlineMarks.None, "mailto:a@example.com"),
            new InlineRun(10, 4, InlineMarks.None, "file:///c:/a.txt"),
            new InlineRun(15, 4, InlineMarks.None, "#use"),
            new InlineRun(20, 4, last, "http://example.com/e")
        );

    // Clicks the middle of each link of the first paragraph's text, in order, at the middle of its Hyperlink node's box.
    private static void ClickWords(HeadlessApp app)
    {
        NodeHandle leaf = FirstLeafNode(app, Assert.Single(app.FindByRole(SemanticsRole.Paragraph)).Node);
        _ = app.AccessibilityTree();
        Rect text = app.Tree.WindowBoxOf(leaf);
        Rect[] links = [.. app.Tree.MainWindow.Accessibility.Find(leaf)!.Links.Select(link => link.Bounds)];
        Assert.Equal(5, links.Length);
        foreach (Rect link in links)
        {
            app.Pointer.Move((int)MathF.Round(text.X + link.X + (link.Width / 2)), (int)MathF.Round(text.Y + link.Y + (link.Height / 2)));
            app.Pointer.Down();
            app.Pointer.Up();
            _ = app.PumpAndSettle();
        }
    }

    // The font of the layout run over a position of a text leaf, or null when no run sets one.
    private static bool CodeAt(TextLeaf leaf, int position)
    {
        foreach (LayoutRun run in leaf.Ranges!.Layout)
        {
            if (run.Start <= position && position < run.Start + run.Length)
            {
                return run.Code;
            }
        }

        return false;
    }

    private static FontRequest? FontAt(TextLeaf leaf, int position)
    {
        foreach (LayoutRun run in leaf.Ranges!.Layout)
        {
            if (run.Start <= position && position < run.Start + run.Length)
            {
                return run.Font;
            }
        }

        return null;
    }

    // The size of the layout run over a position of a text leaf, or null when no run sets one.
    private static float? SizeAt(TextLeaf leaf, int position)
    {
        foreach (LayoutRun run in leaf.Ranges!.Layout)
        {
            if (run.Start <= position && position < run.Start + run.Length)
            {
                return run.Size;
            }
        }

        return null;
    }

    // The color and the background of the paint run over a position of a text leaf.
    private static (Color? Color, Color? Background) PaintAt(TextLeaf leaf, int position)
    {
        foreach (PaintRun run in leaf.Ranges!.Paint)
        {
            if (run.Start <= position && position < run.Start + run.Length)
            {
                return (run.Color, run.Background);
            }
        }

        return (null, null);
    }

    // The lines of the paint run over a position of a text leaf.
    private static DecorationLines LinesAt(TextLeaf leaf, int position)
    {
        foreach (PaintRun run in leaf.Ranges!.Paint)
        {
            if (run.Start <= position && position < run.Start + run.Length)
            {
                return run.Decoration?.Lines ?? DecorationLines.None;
            }
        }

        return DecorationLines.None;
    }

    private static readonly Color Red = new(255, 0, 0);

    private static readonly Color Yellow = new(255, 255, 0);

    private static ParagraphBlock Paragraph(string text) => new(new InlineText(text));

    private static ListItemBlock Item(bool? @checked, string text) => new(@checked, Paragraph(text));

    private static TableCellBlock Cell(string text) => new(new InlineText(text));
}
