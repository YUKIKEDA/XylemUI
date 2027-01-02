using XylemUI.Testing.XUnit;

namespace XylemUI.Primitives.Tests;

// The ways an app changes a document (row RT1, design §13.1, "文書を変える口"): Replace of blocks at the top, Replace of a block of an
// identity at any depth, the Changed event, and the editors that are told before and after the changes others make. No view and no
// text are made, so the tests run on every OS.
public sealed class DocumentReplaceTests
{
    /// <summary>
    /// One Replace of blocks at the top moves Version once and then raises Changed once, with the index and the counts, when Blocks
    /// is already new; a block passed again keeps its identity, a new one keeps its own (design §13.1, "知らせ" and "Id").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of paragraphs "a", "b", "c"; a handler of Changed that records the change, Version, and the blocks' texts.
    ///
    /// Steps:
    /// - Replace 1 block from 1 with "b" again and a new "x".
    ///
    /// Expected:
    /// - One change (1, 1, 2), with OldEnd 2 and NewEnd 3; Version one more than before; the texts "a", "b", "x", "c"; the "b" at 1
    ///   the same object with the same identity, and "x" with the identity it was made with.
    /// </remarks>
    [UiFact]
    public void Replace_TellsOnce_AfterTheBlocksAndTheVersionAreNew()
    {
        Block a = Paragraph("a");
        Block b = Paragraph("b");
        var document = new Document(a, b, Paragraph("c"));
        int version = document.Version.Get();
        var seen = new List<(DocumentChange Change, int Version, string Texts)>();
        document.Changed += change => seen.Add((change, document.Version.Get(), Texts(document)));
        Block x = Paragraph("x");
        BlockId xId = x.Id;

        document.Replace(1, 1, [b, x]);

        (DocumentChange change, int after, string texts) = Assert.Single(seen);
        Assert.Equal(new DocumentChange(1, 1, 2), change);
        Assert.Equal(2, change.OldEnd);
        Assert.Equal(3, change.NewEnd);
        Assert.Equal(version + 1, after);
        Assert.Equal("a b x c", texts);
        Assert.Same(b, document.Blocks[1]);
        Assert.Equal(xId, document.Blocks[2].Id);
    }

    /// <summary>
    /// A handler of Changed cannot change the document, by either Replace (design §13.1, "知らせ": "受け手の中で Replace を呼ぶと、
    /// InvalidOperationException を投げる").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of paragraphs "a" and "b"; a handler of Changed that calls one Replace and then the other, and records each
    ///   exception.
    ///
    /// Steps:
    /// - Replace the block at 0 with "c".
    ///
    /// Expected:
    /// - Two InvalidOperationExceptions; the document's texts "c", "b".
    /// </remarks>
    [UiFact]
    public void Replace_InAHandlerOfChanged_Throws()
    {
        var document = new Document(Paragraph("a"), Paragraph("b"));
        var thrown = new List<Exception>();
        document.Changed += _ =>
        {
            thrown.Add(Assert.Throws<InvalidOperationException>(() => document.Replace(0, 0, [Paragraph("x")])));
            thrown.Add(Assert.Throws<InvalidOperationException>(() => document.Replace(document.Blocks[1].Id, Paragraph("y"))));
        };

        document.Replace(0, 1, [Paragraph("c")]);

        Assert.Equal(2, thrown.Count);
        Assert.Equal("c b", Texts(document));
    }

    /// <summary>
    /// The blocks taken out must be at the top of the document (design §13.1, "引数の誤り": "index と count が並びの外を指す時は
    /// ArgumentOutOfRangeException").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of paragraphs "a" and "b".
    ///
    /// Steps:
    /// - Replace with an index of -1, a count of -1, 2 blocks from 1, and 0 blocks from 3.
    ///
    /// Expected:
    /// - Four ArgumentOutOfRangeExceptions; no change told; the texts "a", "b".
    /// </remarks>
    [UiFact]
    public void Replace_OutsideTheBlocks_Throws()
    {
        var document = new Document(Paragraph("a"), Paragraph("b"));
        int told = 0;
        document.Changed += _ => told++;

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => document.Replace(-1, 0, []));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => document.Replace(0, -1, []));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => document.Replace(1, 2, []));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => document.Replace(3, 0, []));

        Assert.Equal(0, told);
        Assert.Equal("a b", Texts(document));
    }

    /// <summary>
    /// The document never holds two blocks of one identity, and a block is in one document at most (design §13.1, "引数の誤り":
    /// "置き換えた後の文書の中で同じ Id のブロックが 2 つになる時は ArgumentException"; "Id を保って中身を替える口": "渡せるのは、
    /// どの文書にも入っていないブロックだけ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of paragraphs "a" and "b", and a list whose item holds a paragraph "i"; another document of a paragraph "o".
    ///
    /// Steps:
    /// - Replace 0 blocks at 0 with "b" (which stays at 1); with a new "x" twice; with "o" of the other document; with the item's
    ///   paragraph "i" (which stays in the list); and 1 block at 1 with "b" again.
    ///
    /// Expected:
    /// - Four ArgumentExceptions, the last call none; the texts "a", "b", and the list.
    /// </remarks>
    [UiFact]
    public void Replace_ThatWouldHoldABlockTwice_Throws()
    {
        Block b = Paragraph("b");
        Block i = Paragraph("i");
        var document = new Document(Paragraph("a"), b, new ListBlock(null, new ListItemBlock(null, i)));
        Block other = Paragraph("o");
        _ = new Document(other);
        Block x = Paragraph("x");

        _ = Assert.Throws<ArgumentException>(() => document.Replace(0, 0, [b]));
        _ = Assert.Throws<ArgumentException>(() => document.Replace(0, 0, [x, x]));
        _ = Assert.Throws<ArgumentException>(() => document.Replace(0, 0, [other]));
        _ = Assert.Throws<ArgumentException>(() => document.Replace(0, 0, [i]));
        document.Replace(1, 1, [b]);

        Assert.Equal("a b list", Texts(document));
    }

    /// <summary>
    /// Replace of a block of an identity puts the block at any depth in its place with that identity, makes the blocks around it
    /// again with theirs, keeps the other blocks as they were, and tells one change of the block at the top that holds it (design
    /// §13.1, "Id を保って中身を替える口").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph "a", and a list of three items, each holding a paragraph, "1", "2", "3"; a handler of Changed that
    ///   records the change.
    ///
    /// Steps:
    /// - Replace the paragraph of the second item with a new paragraph "two".
    ///
    /// Expected:
    /// - One change (1, 1, 1); Version one more; the new paragraph at the second item, with the old paragraph's identity; the list
    ///   and the item new objects with their old identities; the first and third items, and "a", the same objects.
    /// </remarks>
    [UiFact]
    public void ReplaceById_InAList_KeepsTheIdentities_AndTheOtherBlocks()
    {
        Block a = Paragraph("a");
        var items = new[] { Item("1"), Item("2"), Item("3") };
        var list = new ListBlock(null, items);
        var document = new Document(a, list);
        BlockId id = items[1].Blocks[0].Id;
        int version = document.Version.Get();
        var seen = new List<DocumentChange>();
        document.Changed += seen.Add;
        Block two = Paragraph("two");

        document.Replace(id, two);

        Assert.Equal(new DocumentChange(1, 1, 1), Assert.Single(seen));
        Assert.Equal(version + 1, document.Version.Get());
        var newList = Assert.IsType<ListBlock>(document.Blocks[1]);
        Assert.NotSame(list, newList);
        Assert.Equal(list.Id, newList.Id);
        Assert.NotSame(items[1], newList.Items[1]);
        Assert.Equal(items[1].Id, newList.Items[1].Id);
        Assert.Same(two, newList.Items[1].Blocks[0]);
        Assert.Equal(id, two.Id);
        Assert.Same(items[0], newList.Items[0]);
        Assert.Same(items[2], newList.Items[2]);
        Assert.Same(a, document.Blocks[0]);
    }

    /// <summary>
    /// After a Replace of a block of an identity, the block can be replaced again by the same identity, in a cell of a table and in
    /// a quote; the blocks made again keep the places of their children (design §13.1, "Id を保って中身を替える口").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a table of 2 columns, with rows "A", "B" and "1", "2", and a quote of paragraphs "q" and "r".
    ///
    /// Steps:
    /// - Replace the cell "2" with a cell "two", then the same identity with "zwei"; replace the paragraph "r" with a heading "R",
    ///   then the same identity with a paragraph "rr".
    ///
    /// Expected:
    /// - The table's rows "A", "B" and "1", "zwei", the cell with the old cell's identity; the quote's "q" and "rr", with the old
    ///   paragraph's identity.
    /// </remarks>
    [UiFact]
    public void ReplaceById_Twice_InATableAndAQuote()
    {
        var cell = new TableCellBlock(new InlineText("2"));
        var table = new TableBlock(
            [TextAlignment.Start, TextAlignment.Start],
            new TableBlockRow(Cell("A"), Cell("B")),
            new TableBlockRow(Cell("1"), cell)
        );
        Block r = Paragraph("r");
        var document = new Document(table, new QuoteBlock(Paragraph("q"), r));

        document.Replace(cell.Id, Cell("two"));
        document.Replace(cell.Id, Cell("zwei"));
        document.Replace(r.Id, new HeadingBlock(1, new InlineText("R")));
        document.Replace(r.Id, Paragraph("rr"));

        var newTable = Assert.IsType<TableBlock>(document.Blocks[0]);
        Assert.Equal("A B 1 zwei", string.Join(' ', newTable.Rows.SelectMany(row => row.Cells).Select(c => c.Text.Text)));
        Assert.Equal(cell.Id, newTable.Rows[1].Cells[1].Id);
        var quote = Assert.IsType<QuoteBlock>(document.Blocks[1]);
        Assert.Equal("q rr", string.Join(' ', quote.Blocks.Select(Text)));
        Assert.Equal(r.Id, quote.Blocks[1].Id);
    }

    /// <summary>
    /// Replace of a block of an identity refuses an identity the document does not hold, a block in a document, and a block that
    /// cannot stand where the other was (design §13.1, "Id を保って中身を替える口").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph "p", a list of an item holding "i", and a table of one cell "c".
    ///
    /// Steps:
    /// - Replace an identity of a block made apart; replace "p" with the block of the document "p" itself, and with a quote that
    ///   holds the item's paragraph; replace the cell with a paragraph, the item with a paragraph, and "p" with an item and with a
    ///   cell; replace "p" with a heading.
    ///
    /// Expected:
    /// - Seven ArgumentExceptions and no change told before the last; the last call replaces "p" with the heading.
    /// </remarks>
    [UiFact]
    public void ReplaceById_RefusesWhatCannotBePut()
    {
        Block p = Paragraph("p");
        Block i = Paragraph("i");
        ListItemBlock item = new(null, i);
        TableCellBlock cell = Cell("c");
        var document = new Document(p, new ListBlock(null, item), new TableBlock([TextAlignment.Start], new TableBlockRow(cell)));
        int told = 0;
        document.Changed += _ => told++;

        _ = Assert.Throws<ArgumentException>(() => document.Replace(Paragraph("apart").Id, Paragraph("x")));
        _ = Assert.Throws<ArgumentException>(() => document.Replace(p.Id, p));
        _ = Assert.Throws<ArgumentException>(() => document.Replace(p.Id, new QuoteBlock(i)));
        _ = Assert.Throws<ArgumentException>(() => document.Replace(cell.Id, Paragraph("x")));
        _ = Assert.Throws<ArgumentException>(() => document.Replace(item.Id, Paragraph("x")));
        _ = Assert.Throws<ArgumentException>(() => document.Replace(p.Id, Item("x")));
        _ = Assert.Throws<ArgumentException>(() => document.Replace(p.Id, Cell("x")));
        Assert.Equal(0, told);
        document.Replace(p.Id, new HeadingBlock(2, new InlineText("H")));

        Assert.Equal(1, told);
        Assert.Equal(p.Id, Assert.IsType<HeadingBlock>(document.Blocks[0]).Id);
    }

    /// <summary>
    /// A block taken out of a document can go into another; a block of a document cannot go into a new one, nor into another by
    /// either Replace (design §13.1, "Id を保って中身を替える口": a block is in one document at most).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of paragraphs "a" and "b".
    ///
    /// Steps:
    /// - Make a document of "a"; take "a" out of the first; make a document of "a"; replace "b" by its identity with a new paragraph
    ///   and make a document of the old "b"; then put "a", of the second document, into the first by each Replace.
    ///
    /// Expected:
    /// - An ArgumentException for the first and for the two Replaces; the other two documents hold their paragraph.
    /// </remarks>
    [UiFact]
    public void ABlockTakenOut_GoesIntoAnotherDocument()
    {
        Block a = Paragraph("a");
        Block b = Paragraph("b");
        var document = new Document(a, b);

        _ = Assert.Throws<ArgumentException>(() => new Document(a));
        document.Replace(0, 1, []);
        var second = new Document(a);
        document.Replace(b.Id, Paragraph("bb"));
        var third = new Document(b);
        _ = Assert.Throws<ArgumentException>(() => document.Replace(0, 0, [a]));
        _ = Assert.Throws<ArgumentException>(() => document.Replace(document.Blocks[0].Id, a));

        Assert.Same(a, second.Blocks[0]);
        Assert.Same(b, third.Blocks[0]);
        Assert.Equal("bb", Texts(document));
    }

    /// <summary>
    /// An editor of the document is told before and after each change another makes, and not of its own; Changed comes after the
    /// editors (design §13.1, "変換中にアプリが文書を変えた時": "Document は、2 つの Replace のどちらでも、変える前に、つながっている
    /// 欄を internal の口で呼ぶ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of paragraphs "a" and "b"; an editor that records the calls, and the document's texts at each; a handler of
    ///   Changed that records its call.
    ///
    /// Steps:
    /// - Replace the block at 0 with "x"; replace "b" by its identity with "y"; make a change as the editor.
    ///
    /// Expected:
    /// - "before a b", "after x b", "changed"; "before x b", "after x y", "changed"; then "changed" alone.
    /// </remarks>
    [UiFact]
    public void Editors_AreToldOfTheChangesOthersMake()
    {
        Block b = Paragraph("b");
        var document = new Document(Paragraph("a"), b);
        var calls = new List<string>();
        var editor = new RecordingEditor(document, calls);
        document.AddEditor(editor);
        document.Changed += _ => calls.Add("changed");

        document.Replace(0, 1, [Paragraph("x")]);
        document.Replace(b.Id, Paragraph("y"));
        document.Splice(0, 1, [Paragraph("z")], editor);

        string[] expected = ["before a b", "after x b", "changed", "before x b", "after x y", "changed", "changed"];
        Assert.Equal(expected, calls);
    }

    private static ParagraphBlock Paragraph(string text) => new(new InlineText(text));

    private static ListItemBlock Item(string text) => new(null, Paragraph(text));

    private static TableCellBlock Cell(string text) => new(new InlineText(text));

    private static string Text(Block block) =>
        block switch
        {
            ParagraphBlock paragraph => paragraph.Text.Text,
            HeadingBlock heading => heading.Text.Text,
            _ => "list",
        };

    private static string Texts(Document document) => string.Join(' ', document.Blocks.Select(Text));

    private sealed class RecordingEditor(Document document, List<string> calls) : IDocumentEditor
    {
        public void BeforeChange() => calls.Add("before " + Texts(document));

        public void AfterChange(DocumentChange change) => calls.Add("after " + Texts(document));
    }
}
