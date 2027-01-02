using XylemUI.Testing.XUnit;

namespace XylemUI.Primitives.Tests;

// The rows of a document (row DV6, design §13.1, "文書の表示", "行" and "行の並び"): the tree of blocks walked depth first, with a row
// of length 0 for each list, item, and quote, kept in one list signal that a change replaces only in part. No view and no text are
// made, so the tests run on every OS.
public sealed class DocumentRowsTests
{
    /// <summary>
    /// The rows walk the tree depth first: a list, an item, and a quote each have a row of length 0 before their children's rows, and
    /// each row knows the blocks around it and the depth of the lists and quotes around it, and its place is counted when asked
    /// (design §13.1, "行" and "後ろの番号").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph "a"; a list from 3 of an item with "b" and a quote of "c", and a checked item with "d"; and a rule.
    ///
    /// Steps:
    /// - Make the rows of the document's blocks.
    ///
    /// Expected:
    /// - The kinds Content, List, Item, Content, Quote, Content, Item, Content, Content in this order; "c" at place 0 in the quote at
    ///   place 1 of the first item, with one list and one quote around it; the second item at place 1, checked, in the list from 3;
    ///   the top rows at place -1 with no parent, the places asked for in any order; the list's count of rows 7, the first item's 4, and the rule's 1.
    /// </remarks>
    [UiFact]
    public void Rows_WalkTheTreeDepthFirst_WithARowOfLengthZeroForEachContainer()
    {
        ListItemBlock first = new(null, Paragraph("b"), new QuoteBlock(Paragraph("c")));
        ListBlock list = new(3, first, new ListItemBlock(true, Paragraph("d")));
        Block rule = new RuleBlock();
        var document = new Document(Paragraph("a"), list, rule);

        var rows = new DocumentRows(document.Blocks);

        DocumentRow[] all = [.. rows.Rows.Get()];
        Assert.Equal(
            [
                DocumentRowKind.Content,
                DocumentRowKind.List,
                DocumentRowKind.Item,
                DocumentRowKind.Content,
                DocumentRowKind.Quote,
                DocumentRowKind.Content,
                DocumentRowKind.Item,
                DocumentRowKind.Content,
                DocumentRowKind.Content,
            ],
            all.Select(row => row.Kind)
        );
        DocumentRow c = all[5];
        Assert.Equal("c", Text(c.Content!));
        var places = new DocumentRowPlaces(document);
        Assert.Equal(0, places.PlaceOf(c));
        Assert.Equal(DocumentRowKind.Quote, c.Parent!.Kind);
        Assert.Equal(1, places.PlaceOf(all[4]));
        Assert.Equal(1, c.Parent.ListDepth);
        Assert.Equal(1, c.Parent.QuoteDepth);
        DocumentRowParent second = all[6].Self!;
        Assert.Equal((1, 0, 1), (places.PlaceOf(all[6]), places.PlaceOf(all[2]), places.PlaceOf(all[6])));
        Assert.True(second.Checked);
        Assert.Equal(3, second.Parent!.Start);
        Assert.Equal(2, places.CountOf(all[6]));
        Assert.All([all[0], all[1], all[8]], row => Assert.Equal((-1, null), (places.PlaceOf(row), row.Parent)));
        Assert.Equal(7, rows.CountOf(list.Id));
        Assert.Equal(4, rows.CountOf(first.Id));
        Assert.Equal(1, rows.CountOf(rule.Id));
    }

    /// <summary>
    /// A block put in the place of the block of its identity in an item of a long list replaces its one row alone: the rows around it
    /// stay the same objects, and the list signal tells one splice of one row (design §13.1, "行の並び": "項目の中で 1 字打っても、
    /// 差し替えるのは 1 行である").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a list of 1,000 items, each with a paragraph; its rows; a listener of the list signal's splices.
    ///
    /// Steps:
    /// - Replace the paragraph of item 500 in the document with "x", and then in the rows.
    ///
    /// Expected:
    /// - One splice at the paragraph's row, of 1 row out and 1 row in; the row holds "x"; the item's row before it is the same as
    ///   before; the list's count of rows stays 2,001.
    /// </remarks>
    [UiFact]
    public void Replace_InAnItemOfALongList_SplicesOneRow()
    {
        var items = new ListItemBlock[1000];
        for (int i = 0; i < items.Length; i++)
        {
            items[i] = new ListItemBlock(null, Paragraph($"p{i}"));
        }

        var list = new ListBlock(null, items);
        var document = new Document(list);
        var rows = new DocumentRows(document.Blocks);
        var splices = new Splices();
        rows.Rows.AddListener(splices);
        BlockId id = items[500].Blocks[0].Id;
        int at = rows.Rows.IndexOf(id);
        DocumentRow item = rows.Rows[at - 1];
        Block x = Paragraph("x");

        document.Replace(id, x);
        rows.Replace(x);

        Assert.Equal((at, 1, 1), Assert.Single(splices.Seen));
        Assert.Equal("x", Text(rows.Rows[at].Content!));
        Assert.Same(item.Self, rows.Rows[at - 1].Self);
        Assert.Equal(2001, rows.CountOf(list.Id));
    }

    /// <summary>
    /// A splice of a list's children, as the document's splice of children will make it (design §13.1, "子の差し替え"; row RT1a), adds
    /// the rows of the item put in alone: one splice of its rows before the first item's, the other rows the same, and the counts of the
    /// list's rows grown. A splice of blocks at the top keeps the rows of the blocks around it too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph, a list of 10,000 items of a paragraph each, and a paragraph; its rows, with a listener.
    ///
    /// Steps:
    /// - Splice a new item of a paragraph before the list's first item, in the rows. Splice a new paragraph at the top before the list,
    ///   in the document and in the rows.
    ///
    /// Expected:
    /// - The splices (2, 0, 2) and then (1, 0, 1); the list's rows are 20,003, and each old item keeps its row of length 0 (the same
    ///   record); the new item's rows come after the list's own row.
    /// </remarks>
    [UiFact]
    public void ReplaceChildren_AddsTheRowsOfTheNewItemAlone()
    {
        var items = new ListItemBlock[10_000];
        for (int i = 0; i < items.Length; i++)
        {
            items[i] = new ListItemBlock(null, Paragraph($"p{i}"));
        }

        var list = new ListBlock(null, items);
        var document = new Document(Paragraph("top"), list, Paragraph("end"));
        var rows = new DocumentRows(document.Blocks);
        var splices = new Splices();
        rows.Rows.AddListener(splices);
        DocumentRowParent? firstItem = rows.Rows[rows.Rows.IndexOf(items[0].Id)].Self;
        DocumentRowParent? lastItem = rows.Rows[rows.Rows.IndexOf(items[^1].Id)].Self;
        var added = new ListItemBlock(null, Paragraph("new"));

        rows.ReplaceChildren(list.Id, 0, [], [added]);
        Block before = Paragraph("before");
        document.Replace(1, 0, [before]);
        rows.ReplaceTop(list.Id, [], [before]);

        Assert.Equal([(2, 0, 2), (1, 0, 1)], splices.Seen);
        Assert.Equal(20_003, rows.CountOf(list.Id));
        Assert.Same(firstItem, rows.Rows[rows.Rows.IndexOf(items[0].Id)].Self);
        Assert.Same(lastItem, rows.Rows[rows.Rows.IndexOf(items[^1].Id)].Self);
        Assert.Equal(rows.Rows.IndexOf(list.Id) + 1, rows.Rows.IndexOf(added.Id));
        Assert.Equal("new", Text(rows.Rows[rows.Rows.IndexOf(added.Id) + 1].Content!));
    }

    /// <summary>
    /// After any sequence of changes, at the top and at any depth, the rows kept are those made again from the document's blocks:
    /// the same keys, kinds, places, blocks around them, and counts of rows, and the same block objects (design §13.1, "行の並び").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each of 40 seeds, a document of 1 to 6 random blocks: paragraphs, rules, lists of 1 to 3 items, and quotes, nested to a
    ///   depth of 3; its rows.
    ///
    /// Steps:
    /// - 60 times, pick at random a Replace of 0 to 2 blocks at the top with 0 to 3 blocks, new or passed again, or a Replace of a
    ///   random block at any depth with a new block of a kind that may stand there; apply it to the document and then to the rows.
    ///
    /// Expected:
    /// - After each change, the rows equal those of a new <see cref="DocumentRows"/> of the document's blocks, row by row, with the
    ///   same content objects; every row's count of rows is the same; the list signal's tree holds its rules.
    /// </remarks>
    [UiFact]
    public void Changes_InAnyOrder_KeepTheRowsOfTheBlocks()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            var random = new Random(seed);
            var document = new Document(Blocks(random, random.Next(1, 7), 0));
            var rows = new DocumentRows(document.Blocks);
            for (int step = 0; step < 60; step++)
            {
                if (random.Next(2) == 0 || document.Blocks.Count == 0)
                {
                    ReplaceTop(random, document, rows);
                }
                else
                {
                    ReplaceInside(random, document, rows);
                }

                AssertSame(rows, new DocumentRows(document.Blocks), $"seed {seed}, step {step}");
            }
        }
    }

    private static void ReplaceTop(Random random, Document document, DocumentRows rows)
    {
        int count = document.Blocks.Count;
        int index = random.Next(count + 1);
        int removed = Math.Min(random.Next(3), count - index);
        Block[] old = [.. document.Blocks.Skip(index).Take(removed)];
        var blocks = new List<Block>();
        int added = random.Next(4);
        for (int i = 0; i < added; i++)
        {
            blocks.Add(old.Length > i && random.Next(2) == 0 ? old[i] : Blocks(random, 1, 0)[0]);
        }

        BlockId? at = index < count ? document.Blocks[index].Id : null;
        document.Replace(index, removed, [.. blocks]);
        rows.ReplaceTop(at, old, [.. blocks]);
    }

    private static void ReplaceInside(Random random, Document document, DocumentRows rows)
    {
        var all = new List<Block>();
        foreach (Block block in document.Blocks)
        {
            Collect(block, all);
        }

        Block target = all[random.Next(all.Count)];
        Block block2 =
            target is ListItemBlock
                ? new ListItemBlock(random.Next(2) == 0 ? null : true, Blocks(random, random.Next(1, 3), 2))
                : Blocks(random, 1, 1)[0];
        document.Replace(target.Id, block2);
        rows.Replace(block2);
    }

    private static void Collect(Block block, List<Block> all)
    {
        all.Add(block);
        IReadOnlyList<Block> children = block switch
        {
            ListBlock list => list.Items,
            ListItemBlock item => item.Blocks,
            QuoteBlock quote => quote.Blocks,
            _ => [],
        };
        foreach (Block child in children)
        {
            Collect(child, all);
        }
    }

    private static Block[] Blocks(Random random, int count, int depth)
    {
        var blocks = new Block[count];
        for (int i = 0; i < count; i++)
        {
            int kind = depth >= 3 ? random.Next(2) : random.Next(4);
            blocks[i] = kind switch
            {
                0 => Paragraph($"t{random.Next(1000)}"),
                1 => new RuleBlock(),
                2 => new ListBlock(
                    random.Next(2) == 0 ? null : random.Next(1, 9),
                    [.. Enumerable.Range(0, random.Next(1, 4)).Select(_ => new ListItemBlock(null, Blocks(random, random.Next(1, 3), depth + 1)))]
                ),
                _ => new QuoteBlock(Blocks(random, random.Next(1, 3), depth + 1)),
            };
        }

        return blocks;
    }

    /// <summary>
    /// The place of a row is counted from its parent's children when asked, and is right whatever order the rows are asked in: down and
    /// up a long list, as a scroll asks, alternating between the items and the blocks in them, at random, and after an item is put before
    /// the others, which gives every item the next place (design §13.1, "後ろの番号").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a list of 1,000 items, each with a paragraph.
    ///
    /// Steps:
    /// - Ask the place of every row down the rows, then up them; then 2,000 rows at random.
    /// - Put in the list's place one with an item before 1,000 new ones like the others, and ask again down the rows.
    ///
    /// Expected:
    /// - Each place is the block's index among its parent's children; after the change, the first item is at 0 and the next at 1.
    /// </remarks>
    [UiFact]
    public void Places_AreCountedWhenAsked_InAnyOrder()
    {
        var items = new ListItemBlock[1_000];
        for (int i = 0; i < items.Length; i++)
        {
            items[i] = new ListItemBlock(null, Paragraph($"p{i}"));
        }

        var document = new Document(new ListBlock(null, items));
        var rows = new DocumentRows(document.Blocks);
        var places = new DocumentRowPlaces(document);
        var random = new Random(2344);
        int count = rows.Rows.Count;
        IEnumerable<int> asked = Enumerable
            .Range(0, count)
            .Concat(Enumerable.Range(0, count).Reverse())
            .Concat(Enumerable.Range(0, 2_000).Select(_ => random.Next(count)));
        foreach (int i in asked)
        {
            Assert.Equal(Expected(document, rows.Rows[i]), places.PlaceOf(rows.Rows[i]));
        }

        var list = (ListBlock)document.Blocks[0];
        var longer = new ListBlock(
            null,
            [new ListItemBlock(null, Paragraph("new")), .. Enumerable.Range(0, items.Length).Select(i => new ListItemBlock(null, Paragraph($"p{i}")))]
        );
        document.Replace(list.Id, longer);
        rows.Replace(longer);
        for (int i = 0; i < rows.Rows.Count; i++)
        {
            Assert.Equal(Expected(document, rows.Rows[i]), places.PlaceOf(rows.Rows[i]));
        }

        Assert.Equal((0, 1), (places.PlaceOf(rows.Rows[1]), places.PlaceOf(rows.Rows[3])));
    }

    // The place of a row's block as a walk over its parent's children from the start finds it.
    private static int Expected(Document document, DocumentRow row)
    {
        if (row.Parent is not { } parent)
        {
            return -1;
        }

        _ = document.TryGetBlock(parent.Id, out Block? block);
        IReadOnlyList<Block> children = block switch
        {
            ListBlock list => list.Items,
            ListItemBlock item => item.Blocks,
            _ => ((QuoteBlock)block!).Blocks,
        };
        return children.Select(child => child.Id).ToList().IndexOf(row.Key);
    }

    private static void AssertSame(DocumentRows kept, DocumentRows made, string where)
    {
        Assert.True(kept.Rows.Violation() is null, $"{where}: {kept.Rows.Violation()}");
        Assert.True(kept.Rows.Count == made.Rows.Count, $"{where}: {kept.Rows.Count} rows, not {made.Rows.Count}");
        for (int i = 0; i < made.Rows.Count; i++)
        {
            DocumentRow a = kept.Rows[i];
            DocumentRow b = made.Rows[i];
            Assert.True(a.Key == b.Key && Equals(a.Parent, b.Parent) && Equals(a.Self, b.Self), $"{where}: row {i} is {a}, not {b}");
            Assert.True(ReferenceEquals(a.Content, b.Content), $"{where}: row {i} holds another block");
            Assert.True(kept.CountOf(a.Key) == made.CountOf(b.Key), $"{where}: row {i} counts {kept.CountOf(a.Key)} rows");
        }
    }

    private static ParagraphBlock Paragraph(string text) => new(new InlineText(text));

    private static string Text(Block block) => ((ParagraphBlock)block).Text.Text;

    private sealed class Splices : IListSpliceListener
    {
        public List<(int Start, int Removed, int Inserted)> Seen { get; } = [];

        public void Removing(int start, int count) { }

        public void Inserted(int start, int count) { }

        public void Spliced(int start, int removed, int inserted) => Seen.Add((start, removed, inserted));
    }
}
