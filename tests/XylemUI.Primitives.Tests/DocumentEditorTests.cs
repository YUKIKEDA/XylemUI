using XylemUI.Testing.XUnit;

namespace XylemUI.Primitives.Tests;

// The headless editing of a document (row RT1's first part, design §13.1, "書式のある文字を編集する欄"): typing, deletion,
// splitting and joining, marks, the format chosen before typing, undo, the positions of a rule, the changes others make, and the
// text being composed. No view and no text are made, so the tests run on every OS. Inputs a second apart never join a group of
// undo; inputs 100 ms apart do (design §4.9, "元に戻す").
public sealed class DocumentEditorTests
{
    /// <summary>
    /// Enter at the end of a heading starts a paragraph after it, and Ctrl+Z takes it away (design §13.1, "ブロックの分け方とつなぎ
    /// 方": "見出しの終わりで Enter: 次は普通の段落").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a heading of level 2 "Title" and a paragraph "after"; an editor with its caret at the heading's end.
    ///
    /// Steps:
    /// - Split; then undo.
    ///
    /// Expected:
    /// - After the split: the heading, the same object; an empty paragraph with a new identity; "after"; the caret at the new
    ///   paragraph's start.
    /// - After the undo: the heading and "after" again, the same objects, and the caret at the heading's end.
    /// </remarks>
    [UiFact]
    public void Split_AtTheEndOfAHeading_StartsAParagraph()
    {
        var heading = new HeadingBlock(2, new InlineText("Title"));
        Block after = Paragraph("after");
        var document = new Document(heading, after);
        using var editor = new DocumentEditor(document);
        _ = editor.Select(Caret(heading, 5));

        Assert.True(editor.Split(At(1)));

        Assert.Equal("h2:Title | p: | p:after", Describe(document));
        Assert.Same(heading, document.Blocks[0]);
        Assert.NotEqual(heading.Id, document.Blocks[1].Id);
        Assert.Equal(Caret(document.Blocks[1], 0), editor.Selection);

        Assert.True(editor.Undo());

        Assert.Equal("h2:Title | p:after", Describe(document));
        Assert.Same(heading, document.Blocks[0]);
        Assert.Same(after, document.Blocks[1]);
        Assert.Equal(Caret(heading, 5), editor.Selection);
    }

    /// <summary>
    /// Enter in the middle of a heading makes the half after it a heading of the same level; the first half keeps the identity and
    /// the second gets a new one (design §13.1, "見出しの途中で Enter: 後ろの半分も見出し"; "ブロックの Id": "分けた時は、前の半分
    /// が元の Id を持ち、後ろの半分が新しい Id を持つ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a heading of level 3 "Title"; an editor with its caret at offset 2, and at offset 0 for the second case.
    ///
    /// Steps:
    /// - Split at 2; undo; split at 0.
    ///
    /// Expected:
    /// - "Ti" and "tle", both headings of level 3, the first with the heading's identity, the second with a new one; the caret at
    ///   the second's start.
    /// - After the undo, the heading itself; at 0, an empty heading with the identity and "Title" as a new heading.
    /// </remarks>
    [UiFact]
    public void Split_InTheMiddleOfAHeading_MakesTheSecondHalfAHeading()
    {
        var heading = new HeadingBlock(3, new InlineText("Title"));
        var document = new Document(heading);
        using var editor = new DocumentEditor(document);
        _ = editor.Select(Caret(heading, 2));

        Assert.True(editor.Split(At(1)));

        Assert.Equal("h3:Ti | h3:tle", Describe(document));
        Assert.Equal(heading.Id, document.Blocks[0].Id);
        Assert.NotEqual(heading.Id, document.Blocks[1].Id);
        Assert.Equal(Caret(document.Blocks[1], 0), editor.Selection);

        Assert.True(editor.Undo());
        Assert.Same(heading, Assert.Single(document.Blocks));
        _ = editor.Select(Caret(heading, 0));
        Assert.True(editor.Split(At(2)));

        Assert.Equal("h3: | h3:Title", Describe(document));
        Assert.Equal(heading.Id, document.Blocks[0].Id);
    }

    /// <summary>
    /// Enter in the middle of a paragraph splits it in two, the runs going with their text; at the end, the paragraph stays the same
    /// object (design §13.1, "ブロックの Id").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph "abcd" whose "bc" is strong; an editor with its caret at 2.
    ///
    /// Steps:
    /// - Split; then move the caret to the end of the second half and split again.
    ///
    /// Expected:
    /// - "ab" with the paragraph's identity and a strong "b"; "cd" with a new identity and a strong "c"; then the second half the
    ///   same object, and an empty paragraph after it.
    /// </remarks>
    [UiFact]
    public void Split_AParagraph_KeepsTheIdentityAndTheRuns()
    {
        var paragraph = new ParagraphBlock(new InlineText("abcd", new InlineRun(1, 2, InlineMarks.Strong)));
        var document = new Document(paragraph);
        using var editor = new DocumentEditor(document);
        _ = editor.Select(Caret(paragraph, 2));

        Assert.True(editor.Split(At(1)));

        Assert.Equal("p:ab | p:cd", Describe(document));
        Assert.Equal(paragraph.Id, document.Blocks[0].Id);
        Assert.Equal(Runs(new InlineRun(1, 1, InlineMarks.Strong)), TextOf(document.Blocks[0]).Runs);
        Assert.Equal(Runs(new InlineRun(0, 1, InlineMarks.Strong)), TextOf(document.Blocks[1]).Runs);
        Block second = document.Blocks[1];
        _ = editor.Select(Caret(second, 2));
        Assert.True(editor.Split(At(2)));
        Assert.Equal("p:ab | p:cd | p:", Describe(document));
        Assert.Same(second, document.Blocks[1]);
    }

    /// <summary>
    /// Backspace at the start of a heading first makes it a paragraph, and a second Backspace joins it to the paragraph before it,
    /// which keeps its identity; Ctrl+Z undoes each (design §13.1, "見出しや項目の先頭で Backspace: 先に普通の段落に戻す。もう 1
    /// 度押すと、前の段落とつながる"; "つないだ時は、前のブロックの Id が残る").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph "ab" and a heading of level 1 "cd"; an editor with its caret at the heading's start.
    ///
    /// Steps:
    /// - Backspace; Backspace; undo; undo.
    ///
    /// Expected:
    /// - "ab" and the paragraph "cd" with the heading's identity, the caret where it was; then "abcd" with the first paragraph's
    ///   identity and the caret at 2; then the two paragraphs, the second the same object as after the first Backspace; then the
    ///   paragraph and the heading, the same objects.
    /// </remarks>
    [UiFact]
    public void Delete_BackspaceAtTheStartOfAHeading_MakesItAParagraphAndThenJoins()
    {
        Block first = Paragraph("ab");
        var heading = new HeadingBlock(1, new InlineText("cd"));
        var document = new Document(first, heading);
        using var editor = new DocumentEditor(document);
        _ = editor.Select(Caret(heading, 0));

        Assert.True(editor.Delete(forward: false, At(1)));

        Assert.Equal("p:ab | p:cd", Describe(document));
        Assert.Equal(heading.Id, document.Blocks[1].Id);
        Assert.Equal(Caret(heading, 0), editor.Selection);
        Block made = document.Blocks[1];

        Assert.True(editor.Delete(forward: false, At(2)));

        Assert.Equal("p:abcd", Describe(document));
        Assert.Equal(first.Id, document.Blocks[0].Id);
        Assert.Equal(Caret(first, 2), editor.Selection);

        Assert.True(editor.Undo());
        Assert.Same(first, document.Blocks[0]);
        Assert.Same(made, document.Blocks[1]);
        Assert.True(editor.Undo());
        Assert.Same(heading, document.Blocks[1]);
    }

    /// <summary>
    /// Backspace at the start of a paragraph joins it to the heading before it, which keeps its kind and identity; Delete at the end
    /// of a paragraph joins the block after it (design §13.1, "ブロックの Id": "つないだ時は、前のブロックの Id が残る").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a heading of level 2 "ab", a paragraph "cd" whose "d" is emphasis, and a heading of level 1 "ef".
    ///
    /// Steps:
    /// - Backspace at the paragraph's start; then Delete at the end of the joined heading.
    ///
    /// Expected:
    /// - A heading of level 2 "abcd" with the first heading's identity, its "d" emphasis, the caret at 2; then "abcdef", still a
    ///   heading of level 2 with that identity, the caret at 2.
    /// </remarks>
    [UiFact]
    public void Delete_AtTheBorderOfTwoBlocks_JoinsThemIntoTheEarlier()
    {
        var heading = new HeadingBlock(2, new InlineText("ab"));
        var paragraph = new ParagraphBlock(new InlineText("cd", new InlineRun(1, 1, InlineMarks.Emphasis)));
        var document = new Document(heading, paragraph, new HeadingBlock(1, new InlineText("ef")));
        using var editor = new DocumentEditor(document);
        _ = editor.Select(Caret(paragraph, 0));

        Assert.True(editor.Delete(forward: false, At(1)));

        Assert.Equal("h2:abcd | h1:ef", Describe(document));
        Assert.Equal(heading.Id, document.Blocks[0].Id);
        Assert.Equal(Runs(new InlineRun(3, 1, InlineMarks.Emphasis)), TextOf(document.Blocks[0]).Runs);
        Assert.Equal(Caret(heading, 2), editor.Selection);

        _ = editor.Select(Caret(heading, 4));
        Assert.True(editor.Delete(forward: true, At(2)));

        Assert.Equal("h2:abcdef", Describe(document));
        Assert.Equal(heading.Id, document.Blocks[0].Id);
        Assert.Equal(Caret(heading, 4), editor.Selection);
    }

    /// <summary>
    /// Enter in a cell of a table puts a line break in the cell, whose table keeps its identity and its other cells (design §13.1,
    /// "表のセルで Enter: セルの中の改行"; "中のブロックを直した時は、外側のブロックも作り直すが、Id はそのまま写す").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a table of one row of cells "ab" and "c"; an editor with its caret at 1 in "ab".
    ///
    /// Steps:
    /// - Split; then undo.
    ///
    /// Expected:
    /// - The cell "a\nb" with its identity, the caret at 2 in it; the table with its identity, another object; the cell "c" the same
    ///   object; one change of the block at 0. After the undo, the table itself.
    /// </remarks>
    [UiFact]
    public void Split_InACell_InsertsALineBreak()
    {
        TableCellBlock cell = Cell("ab");
        TableCellBlock other = Cell("c");
        var table = new TableBlock([TextAlignment.Start, TextAlignment.Start], new TableBlockRow(cell, other));
        var document = new Document(table);
        using var editor = new DocumentEditor(document);
        var changes = Changes(document);
        _ = editor.Select(Caret(cell, 1));

        Assert.True(editor.Split(At(1)));

        var made = (TableBlock)document.Blocks[0];
        Assert.Equal("table[cell:a\nb, cell:c]", Describe(document));
        Assert.NotSame(table, made);
        Assert.Equal(table.Id, made.Id);
        Assert.Equal(cell.Id, made.Rows[0].Cells[0].Id);
        Assert.Same(other, made.Rows[0].Cells[1]);
        Assert.Equal(Caret(cell, 2), editor.Selection);
        Assert.Equal(Told(new DocumentChange(0, 1, 1)), changes);

        Assert.True(editor.Undo());
        Assert.Same(table, document.Blocks[0]);
    }

    /// <summary>
    /// Shift+Enter puts a line break in the block without splitting it, in a paragraph and in a heading (design §13.1, "Shift+Enter:
    /// ブロックを分けずに改行を入れる").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph "ab" and a heading of level 1 "cd".
    ///
    /// Steps:
    /// - Insert a line break at 1 in each.
    ///
    /// Expected:
    /// - "a\nb" and the heading "c\nd", still two blocks with their identities.
    /// </remarks>
    [UiFact]
    public void InsertLineBreak_PutsALineBreakInTheBlock()
    {
        Block paragraph = Paragraph("ab");
        var heading = new HeadingBlock(1, new InlineText("cd"));
        var document = new Document(paragraph, heading);
        using var editor = new DocumentEditor(document);

        _ = editor.Select(Caret(paragraph, 1));
        Assert.True(editor.InsertLineBreak(At(1)));
        _ = editor.Select(Caret(heading, 1));
        Assert.True(editor.InsertLineBreak(At(2)));

        Assert.Equal("p:a\nb | h1:c\nd", Describe(document));
        Assert.Equal(paragraph.Id, document.Blocks[0].Id);
        Assert.Equal(heading.Id, document.Blocks[1].Id);
    }

    /// <summary>
    /// Text typed at the caret goes into the block, which keeps its identity; each edit moves Version once and raises Changed once,
    /// for the one block at the top it touches (design §13.1, "欄の編集も同じ道を通る").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of paragraphs "a", "ac", "z"; an editor with its caret at 1 in "ac"; a handler of Changed that records the
    ///   change and Version.
    ///
    /// Steps:
    /// - Insert "b".
    ///
    /// Expected:
    /// - "abc" with the identity, the caret at 2; "a" and "z" the same objects; one change (1, 1, 1) with Version one more than
    ///   before.
    /// </remarks>
    [UiFact]
    public void Insert_AtTheCaret_ChangesTheBlockOnce()
    {
        Block a = Paragraph("a");
        Block paragraph = Paragraph("ac");
        Block z = Paragraph("z");
        var document = new Document(a, paragraph, z);
        using var editor = new DocumentEditor(document);
        _ = editor.Select(Caret(paragraph, 1));
        int version = document.Version.Get();
        var seen = new List<(DocumentChange Change, int Version)>();
        document.Changed += change => seen.Add((change, document.Version.Get()));

        Assert.True(editor.Insert("b", At(1)));

        Assert.Equal("p:a | p:abc | p:z", Describe(document));
        Assert.Equal(paragraph.Id, document.Blocks[1].Id);
        Assert.Same(a, document.Blocks[0]);
        Assert.Same(z, document.Blocks[2]);
        Assert.Equal(Caret(paragraph, 2), editor.Selection);
        Assert.Equal((new DocumentChange(1, 1, 1), version + 1), Assert.Single(seen));
    }

    /// <summary>
    /// Text typed over a selection across blocks takes its place in one change: the blocks between go, and the ends join into the
    /// first, which keeps its kind and identity; undo puts back the same blocks (design §13.1, "変更の単位").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of paragraphs "abc" and "mid", a heading of level 1 "xyz", and a paragraph "end"; an editor whose selection runs
    ///   from 2 in "xyz" back to 1 in "abc".
    ///
    /// Steps:
    /// - Insert "Q"; then undo.
    ///
    /// Expected:
    /// - "aQz" with the first paragraph's identity, then "end", the same object; the caret at 2; one change (0, 3, 1).
    /// - After the undo, the four blocks, the same objects, and the selection as before.
    /// </remarks>
    [UiFact]
    public void Insert_OverASelectionAcrossBlocks_JoinsTheEndsInOneChange()
    {
        Block first = Paragraph("abc");
        Block middle = Paragraph("mid");
        var heading = new HeadingBlock(1, new InlineText("xyz"));
        Block end = Paragraph("end");
        var document = new Document(first, middle, heading, end);
        using var editor = new DocumentEditor(document);
        var selection = new DocumentSelection(new DocumentPosition(heading.Id, 2), new DocumentPosition(first.Id, 1));
        _ = editor.Select(selection);
        var changes = Changes(document);

        Assert.True(editor.Insert("Q", At(1)));

        Assert.Equal("p:aQz | p:end", Describe(document));
        Assert.Equal(first.Id, document.Blocks[0].Id);
        Assert.Same(end, document.Blocks[1]);
        Assert.Equal(Caret(first, 2), editor.Selection);
        Assert.Equal(Told(new DocumentChange(0, 3, 1)), changes);

        Assert.True(editor.Undo());

        Assert.Equal(Blocks(first, middle, heading, end), document.Blocks);
        Assert.Equal(selection, editor.Selection);
    }

    /// <summary>
    /// Deleting a selection across blocks joins its ends into the first block; deletion by character takes a whole cluster (design
    /// §13.1, "ブロックをまたぐ削除"; §4.9, "クラスタ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of paragraphs "ae\u0301b" and "c😀d".
    ///
    /// Steps:
    /// - Backspace at 3 in the first; Delete at 1 in the second; then select from 1 in the first to 1 in the second, and Delete.
    ///
    /// Expected:
    /// - "ab"; "cd"; then "ad" with the first paragraph's identity, the caret at 1.
    /// </remarks>
    [UiFact]
    public void Delete_ByCharacterAndAcrossBlocks_TakesClustersAndJoinsTheEnds()
    {
        Block first = Paragraph("ae\u0301b");
        Block second = Paragraph("c😀d");
        var document = new Document(first, second);
        using var editor = new DocumentEditor(document);

        _ = editor.Select(Caret(first, 3));
        Assert.True(editor.Delete(forward: false, At(1)));
        _ = editor.Select(Caret(second, 1));
        Assert.True(editor.Delete(forward: true, At(2)));
        Assert.Equal("p:ab | p:cd", Describe(document));

        _ = editor.Select(new DocumentSelection(new DocumentPosition(first.Id, 1), new DocumentPosition(second.Id, 1)));
        Assert.True(editor.Delete(forward: false, At(3)));

        Assert.Equal("p:ad", Describe(document));
        Assert.Equal(first.Id, document.Blocks[0].Id);
        Assert.Equal(Caret(first, 1), editor.Selection);
    }

    /// <summary>
    /// Text typed in a paragraph in an item of a list makes again only the path to it, with the identities, and leaves the other items
    /// the same objects; undo puts back the list itself (design §13.1, "ブロックの Id": "中のブロックを直した時は、外側のブロックも作り
    /// 直すが、Id はそのまま写す"; "変更の単位").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a list of items "one", "two", "three"; an editor with its caret at the end of "two".
    ///
    /// Steps:
    /// - Insert "!"; then undo.
    ///
    /// Expected:
    /// - "two!" with the paragraph's identity, in an item and a list with theirs; the first and third items the same objects; one
    ///   change (0, 1, 1). After the undo, the list itself, and its items.
    /// </remarks>
    [UiFact]
    public void Insert_InAnItemOfAList_MakesThePathAgainWithTheIdentities()
    {
        ListItemBlock one = Item("one");
        ListItemBlock two = Item("two");
        ListItemBlock three = Item("three");
        var list = new ListBlock(null, one, two, three);
        var document = new Document(list);
        using var editor = new DocumentEditor(document);
        Block paragraph = two.Blocks[0];
        _ = editor.Select(Caret(paragraph, 3));
        var changes = Changes(document);

        Assert.True(editor.Insert("!", At(1)));

        var made = (ListBlock)document.Blocks[0];
        Assert.Equal("list[item[p:one], item[p:two!], item[p:three]]", Describe(document));
        Assert.Equal(list.Id, made.Id);
        Assert.Equal(two.Id, made.Items[1].Id);
        Assert.Equal(paragraph.Id, made.Items[1].Blocks[0].Id);
        Assert.Same(one, made.Items[0]);
        Assert.Same(three, made.Items[2]);
        Assert.Equal(Told(new DocumentChange(0, 1, 1)), changes);

        Assert.True(editor.Undo());

        Assert.Same(list, document.Blocks[0]);
        Assert.Same(two, list.Items[1]);
    }

    /// <summary>
    /// Marks on a range are put on when some of its text lacks them and taken off when all of it has them, in one block and across
    /// blocks, each as one change (design §13.1, "範囲への印の付け外し").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of paragraphs "abcd", whose "a" is strong, and "ef".
    ///
    /// Steps:
    /// - Select 0 to 2 in "abcd" and toggle strong; toggle it again; select from 3 in "abcd" to 1 in "ef" and toggle emphasis.
    ///
    /// Expected:
    /// - "ab" strong; then no run; then "d" and "e" emphasis; three changes: (0, 1, 1) twice and (0, 2, 2); the selection as it was
    ///   after each.
    /// </remarks>
    [UiFact]
    public void Toggle_OverARange_PutsTheMarksOnAndThenTakesThemOff()
    {
        var first = new ParagraphBlock(new InlineText("abcd", new InlineRun(0, 1, InlineMarks.Strong)));
        Block second = Paragraph("ef");
        var document = new Document(first, second);
        using var editor = new DocumentEditor(document);
        var changes = Changes(document);
        var selection = new DocumentSelection(new DocumentPosition(first.Id, 0), new DocumentPosition(first.Id, 2));
        _ = editor.Select(selection);

        Assert.True(editor.Toggle(InlineMarks.Strong, At(1)));
        Assert.Equal(Runs(new InlineRun(0, 2, InlineMarks.Strong)), TextOf(document.Blocks[0]).Runs);
        Assert.Equal(selection, editor.Selection);

        Assert.True(editor.Toggle(InlineMarks.Strong, At(2)));
        Assert.Empty(TextOf(document.Blocks[0]).Runs);

        var across = new DocumentSelection(new DocumentPosition(first.Id, 3), new DocumentPosition(second.Id, 1));
        _ = editor.Select(across);
        Assert.True(editor.Toggle(InlineMarks.Emphasis, At(3)));

        Assert.Equal(Runs(new InlineRun(3, 1, InlineMarks.Emphasis)), TextOf(document.Blocks[0]).Runs);
        Assert.Equal(Runs(new InlineRun(0, 1, InlineMarks.Emphasis)), TextOf(document.Blocks[1]).Runs);
        Assert.Equal(Told(new DocumentChange(0, 1, 1), new DocumentChange(0, 1, 1), new DocumentChange(0, 2, 2)), changes);
        Assert.Equal(across, editor.Selection);
    }

    /// <summary>
    /// Marks toggled across blocks reach the text inside a list between them, and leave the blocks with no text in the range the
    /// same objects (design §13.1, "範囲への印の付け外し"; "ブロックの Id").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph "ab", a list of items "c" and "d", a rule, and paragraphs "e" and "f".
    ///
    /// Steps:
    /// - Select from 1 in "ab" to 1 in "e", and toggle strong.
    ///
    /// Expected:
    /// - "b", "c", "d", and "e" strong; the list with its identity, the rule and "f" the same objects; one change (0, 4, 4).
    /// </remarks>
    [UiFact]
    public void Toggle_AcrossAList_MarksTheTextInIt()
    {
        Block first = Paragraph("ab");
        var list = new ListBlock(null, Item("c"), Item("d"));
        var rule = new RuleBlock();
        Block e = Paragraph("e");
        Block f = Paragraph("f");
        var document = new Document(first, list, rule, e, f);
        using var editor = new DocumentEditor(document);
        var changes = Changes(document);
        _ = editor.Select(new DocumentSelection(new DocumentPosition(first.Id, 1), new DocumentPosition(e.Id, 1)));

        Assert.True(editor.Toggle(InlineMarks.Strong, At(1)));

        var made = (ListBlock)document.Blocks[1];
        Assert.Equal(Runs(new InlineRun(1, 1, InlineMarks.Strong)), TextOf(document.Blocks[0]).Runs);
        Assert.Equal(Runs(new InlineRun(0, 1, InlineMarks.Strong)), TextOf(made.Items[0].Blocks[0]).Runs);
        Assert.Equal(Runs(new InlineRun(0, 1, InlineMarks.Strong)), TextOf(made.Items[1].Blocks[0]).Runs);
        Assert.Equal(Runs(new InlineRun(0, 1, InlineMarks.Strong)), TextOf(document.Blocks[3]).Runs);
        Assert.Equal(list.Id, made.Id);
        Assert.Same(rule, document.Blocks[2]);
        Assert.Same(f, document.Blocks[4]);
        Assert.Equal(Told(new DocumentChange(0, 4, 4)), changes);
    }

    /// <summary>
    /// A mark toggled with a caret marks the text typed next, with no change of the document; moving the caret before typing drops
    /// it (design §13.1, "選ばずに書式を変えた時": "次に打つ文字からその書式になる。打つ前にキャレットを動かしたら、取りやめる").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph "ab"; an editor with its caret at 2.
    ///
    /// Steps:
    /// - Toggle strong and insert "c"; toggle emphasis, move the caret to 0, and insert "x".
    ///
    /// Expected:
    /// - Strong chosen and no change before the typing; "c" strong, and nothing chosen after it; emphasis chosen, then nothing after
    ///   the move; "x" plain.
    /// </remarks>
    [UiFact]
    public void Toggle_WithACaret_MarksTheTextTypedNextUntilTheCaretMoves()
    {
        Block paragraph = Paragraph("ab");
        var document = new Document(paragraph);
        using var editor = new DocumentEditor(document);
        _ = editor.Select(Caret(paragraph, 2));
        var changes = Changes(document);

        Assert.True(editor.Toggle(InlineMarks.Strong, At(1)));
        Assert.Equal(InlineMarks.Strong, editor.PendingMarks);
        Assert.Empty(changes);
        Assert.True(editor.Insert("c", At(2)));
        Assert.Equal(Runs(new InlineRun(2, 1, InlineMarks.Strong)), TextOf(document.Blocks[0]).Runs);
        Assert.Null(editor.PendingMarks);

        Assert.True(editor.Toggle(InlineMarks.Emphasis, At(3)));
        Assert.Equal(InlineMarks.Strong | InlineMarks.Emphasis, editor.PendingMarks);
        _ = editor.Select(Caret(paragraph, 0));
        Assert.Null(editor.PendingMarks);
        Assert.True(editor.Insert("x", At(4)));

        Assert.Equal("p:xabc", Describe(document));
        Assert.Equal(Runs(new InlineRun(3, 1, InlineMarks.Strong)), TextOf(document.Blocks[0]).Runs);
    }

    /// <summary>
    /// Text typed just after strong or colored text takes its format; after a link it does not, and inside a link it joins it
    /// (design §13.1, "境で続く物": "太字や色のすぐ後ろに打った文字には、同じ書式が続く。リンクは続かない。リンクの途中に打った文字
    /// は、リンクに入る").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Paragraphs "ab" with "ab" strong and red, "go" linked to "u", and "hi" linked to "u".
    ///
    /// Steps:
    /// - Insert "c" at 2 in the first, "!" at 2 in the second, and "y" at 1 in the third.
    ///
    /// Expected:
    /// - "abc" strong and red in one run; "go" linked and "!" plain; "hyi" linked in one run.
    /// </remarks>
    [UiFact]
    public void Insert_AtABoundary_ContinuesTheFormatButNotALink()
    {
        var red = new InlineStyle(Color.FromRgb(0xFF0000));
        var strong = new ParagraphBlock(new InlineText("ab", new InlineRun(0, 2, InlineMarks.Strong, Style: red)));
        var after = new ParagraphBlock(new InlineText("go", new InlineRun(0, 2, InlineMarks.None, Link: "u")));
        var inside = new ParagraphBlock(new InlineText("hi", new InlineRun(0, 2, InlineMarks.None, Link: "u")));
        var document = new Document(strong, after, inside);
        using var editor = new DocumentEditor(document);

        _ = editor.Select(Caret(strong, 2));
        Assert.True(editor.Insert("c", At(1)));
        _ = editor.Select(Caret(after, 2));
        Assert.True(editor.Insert("!", At(2)));
        _ = editor.Select(Caret(inside, 1));
        Assert.True(editor.Insert("y", At(3)));

        Assert.Equal(Runs(new InlineRun(0, 3, InlineMarks.Strong, Style: red)), TextOf(document.Blocks[0]).Runs);
        Assert.Equal(Runs(new InlineRun(0, 2, InlineMarks.None, Link: "u")), TextOf(document.Blocks[1]).Runs);
        Assert.Equal(Runs(new InlineRun(0, 3, InlineMarks.None, Link: "u")), TextOf(document.Blocks[2]).Runs);
    }

    /// <summary>
    /// Typing less than 300 ms after the last edit joins its group, which one undo takes back in one change; a move, or a longer
    /// pause, starts a new group (design §13.1, "元に戻す": "打った文字のまとめ方は §4.9 と同じ"; §4.9, "元に戻す").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph "" and an editor.
    ///
    /// Steps:
    /// - Insert "a", "b", "c" 100 ms apart; insert "d" 1 s later; move the caret to 0 and back to the end, and insert "e" 100 ms
    ///   later; then undo three times, and redo three times.
    ///
    /// Expected:
    /// - "abcde"; the undos give "abcd", "abc", and "", each with one change; the redos give "abc", "abcd", "abcde"; no more to
    ///   undo after the third undo, and no more to redo after the third redo.
    /// </remarks>
    [UiFact]
    public void Undo_TypingWithin300Ms_UndoesItAsOneGroup()
    {
        Block paragraph = Paragraph(string.Empty);
        var document = new Document(paragraph);
        using var editor = new DocumentEditor(document);
        TimeSpan now = At(1);
        foreach (string text in (string[])["a", "b", "c"])
        {
            Assert.True(editor.Insert(text, now));
            now += TimeSpan.FromMilliseconds(100);
        }

        now += TimeSpan.FromSeconds(1);
        Assert.True(editor.Insert("d", now));
        _ = editor.Select(Caret(paragraph, 0));
        _ = editor.Select(Caret(paragraph, 4));
        Assert.True(editor.Insert("e", now + TimeSpan.FromMilliseconds(100)));
        Assert.Equal("p:abcde", Describe(document));
        var changes = Changes(document);

        var texts = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            Assert.True(editor.Undo());
            texts.Add(Describe(document));
        }

        Assert.False(editor.CanUndo);
        for (int i = 0; i < 3; i++)
        {
            Assert.True(editor.Redo());
            texts.Add(Describe(document));
        }

        Assert.False(editor.CanRedo);
        string[] expected = ["p:abcd", "p:abc", "p:", "p:abc", "p:abcd", "p:abcde"];
        Assert.Equal(expected, texts);
        Assert.Equal(6, changes.Count);
    }

    /// <summary>
    /// Marking a range is a step of undo of its own: typing that comes 100 ms after it starts a new group (design §13.1, "元に戻す":
    /// "書式を付けた操作…は、それぞれ 1 回分にする").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph "ab", with "ab" selected.
    ///
    /// Steps:
    /// - Toggle strong; 100 ms later, insert "x" over the selection; undo; undo.
    ///
    /// Expected:
    /// - "x" strong; the first undo gives "ab" strong, the second "ab" plain.
    /// </remarks>
    [UiFact]
    public void Undo_OfMarks_IsAStepOfItsOwn()
    {
        Block paragraph = Paragraph("ab");
        var document = new Document(paragraph);
        using var editor = new DocumentEditor(document);
        _ = editor.Select(new DocumentSelection(new DocumentPosition(paragraph.Id, 0), new DocumentPosition(paragraph.Id, 2)));

        Assert.True(editor.Toggle(InlineMarks.Strong, At(1)));
        Assert.True(editor.Insert("x", At(1) + TimeSpan.FromMilliseconds(100)));
        Assert.Equal(Runs(new InlineRun(0, 1, InlineMarks.Strong)), TextOf(document.Blocks[0]).Runs);

        Assert.True(editor.Undo());
        Assert.Equal("p:ab", Describe(document));
        Assert.Equal(Runs(new InlineRun(0, 2, InlineMarks.Strong)), TextOf(document.Blocks[0]).Runs);
        Assert.True(editor.Undo());
        Assert.Same(paragraph, document.Blocks[0]);
    }

    /// <summary>
    /// A rule has the positions 0 and 1; a selection from 0 to 1 selects all of it, and deleting it takes the rule out, with the
    /// caret at the end of the block before (design §13.1, "区切りの線の位置").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph "ab", a rule, and a paragraph "cd".
    ///
    /// Steps:
    /// - Select from 0 to 5 in the rule; Delete; undo; select from 0 to 1 in the rule and insert "x".
    ///
    /// Expected:
    /// - The selection from 0 to 1; "ab" and "cd" the same objects, the caret at 2 in "ab", one change (1, 1, 0); after the undo the
    ///   rule itself; then "ab", a new paragraph "x" with the caret at its end, and "cd".
    /// </remarks>
    [UiFact]
    public void Delete_ASelectionFrom0To1OfARule_DeletesTheRule()
    {
        Block first = Paragraph("ab");
        var rule = new RuleBlock();
        Block last = Paragraph("cd");
        var document = new Document(first, rule, last);
        using var editor = new DocumentEditor(document);
        var whole = new DocumentSelection(new DocumentPosition(rule.Id, 0), new DocumentPosition(rule.Id, 1));

        _ = editor.Select(new DocumentSelection(new DocumentPosition(rule.Id, 0), new DocumentPosition(rule.Id, 5)));
        Assert.Equal(whole, editor.Selection);
        var changes = Changes(document);
        Assert.True(editor.Delete(forward: false, At(1)));

        Assert.Equal(Blocks(first, last), document.Blocks);
        Assert.Equal(Caret(first, 2), editor.Selection);
        Assert.Equal(Told(new DocumentChange(1, 1, 0)), changes);

        Assert.True(editor.Undo());
        Assert.Same(rule, document.Blocks[1]);
        _ = editor.Select(whole);
        Assert.True(editor.Insert("x", At(2)));

        Assert.Equal("p:ab | p:x | p:cd", Describe(document));
        Assert.Equal(Caret(document.Blocks[1], 1), editor.Selection);
    }

    /// <summary>
    /// A rule counts as one character: Backspace after it and Delete before it delete it, from its own positions and from the
    /// blocks of text beside it; Enter and typing on its sides put a paragraph there (design §13.1, "区切りの線の位置"; 導いた);
    /// Backspace before it and Delete after it move the caret into the block of text beside it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each case, a document of a paragraph "ab", a rule, and a paragraph "cd".
    ///
    /// Steps:
    /// - Backspace at the rule's 1; Delete at its 0; Backspace at the start of "cd"; Delete at the end of "ab"; Enter at the rule's
    ///   0 and at its 1; insert "x" at its 1; Backspace at its 0; Delete at its 1.
    ///
    /// Expected:
    /// - The rule deleted in the first four cases; an empty paragraph before it with the caret staying at the rule's 0; an empty
    ///   paragraph after it with the caret in it; a paragraph "x" after it; with Backspace at the rule's 0, the caret at the end of
    ///   "ab", and with Delete at its 1, at the start of "cd", the document unchanged and Delete false in both (decided by the
    ///   owner, Issue #2026).
    /// </remarks>
    [UiFact]
    public void Edits_BesideARule_TreatItAsOneCharacter()
    {
        Assert.Equal("p:ab | p:cd", Run(1, 1, static editor => editor.Delete(forward: false, At(1))).Text);
        Assert.Equal("p:ab | p:cd", Run(1, 0, static editor => editor.Delete(forward: true, At(1))).Text);
        Assert.Equal("p:ab | p:cd", Run(2, 0, static editor => editor.Delete(forward: false, At(1))).Text);
        Assert.Equal("p:ab | p:cd", Run(0, 2, static editor => editor.Delete(forward: true, At(1))).Text);

        (string text, DocumentPosition caret, Document document) = Run(1, 0, static editor => editor.Split(At(1)));
        Assert.Equal("p:ab | p: | rule | p:cd", text);
        Assert.Equal(new DocumentPosition(document.Blocks[2].Id, 0), caret);
        (text, caret, document) = Run(1, 1, static editor => editor.Split(At(1)));
        Assert.Equal("p:ab | rule | p: | p:cd", text);
        Assert.Equal(new DocumentPosition(document.Blocks[2].Id, 0), caret);
        (text, caret, document) = Run(1, 1, static editor => editor.Insert("x", At(1)));
        Assert.Equal("p:ab | rule | p:x | p:cd", text);
        Assert.Equal(new DocumentPosition(document.Blocks[2].Id, 1), caret);

        var beside = new Document(Paragraph("ab"), new RuleBlock(), Paragraph("cd"));
        using var editor = new DocumentEditor(beside);
        _ = editor.Select(Caret(beside.Blocks[1], 0));
        Assert.False(editor.Delete(forward: false, At(1)));
        Assert.Equal(Caret(beside.Blocks[0], 2), editor.Selection);
        _ = editor.Select(Caret(beside.Blocks[1], 1));
        Assert.False(editor.Delete(forward: true, At(2)));
        Assert.Equal(Caret(beside.Blocks[2], 0), editor.Selection);
        Assert.Equal("p:ab | rule | p:cd", Describe(beside));

        // The caret goes to the block at an index of "ab", the rule, "cd", at an offset.
        static (string Text, DocumentPosition Caret, Document Document) Run(int index, int offset, Func<DocumentEditor, bool> edit)
        {
            var document = new Document(Paragraph("ab"), new RuleBlock(), Paragraph("cd"));
            using var editor = new DocumentEditor(document);
            _ = editor.Select(Caret(document.Blocks[index], offset));
            Assert.True(edit(editor));
            return (Describe(document), editor.Selection.Focus, document);
        }
    }

    /// <summary>
    /// When the app replaces blocks, the selection stays in the block of the same identity, at an offset its length allows, or goes
    /// to the end of the block just before when its block is gone (design §13.1, "文書を渡す形").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of paragraphs "ab", "cdef", and "gh"; an editor whose selection runs from 1 to 4 in "cdef".
    ///
    /// Steps:
    /// - Replace the block at 0 with "xy"; replace "cdef" by its identity with "c"; replace the block at 1 with "new".
    ///
    /// Expected:
    /// - The selection from 1 to 4 in "cdef"; then from 1 to 1 in its block; then a caret at the end of "xy".
    /// </remarks>
    [UiFact]
    public void AppReplace_PlacesTheSelectionAgain()
    {
        Block middle = Paragraph("cdef");
        var document = new Document(Paragraph("ab"), middle, Paragraph("gh"));
        using var editor = new DocumentEditor(document);
        var selection = new DocumentSelection(new DocumentPosition(middle.Id, 1), new DocumentPosition(middle.Id, 4));
        _ = editor.Select(selection);

        document.Replace(0, 1, [Paragraph("xy")]);
        Assert.Equal(selection, editor.Selection);

        document.Replace(middle.Id, Paragraph("c"));
        Assert.Equal(Caret(middle, 1), editor.Selection);

        document.Replace(1, 1, [Paragraph("new")]);
        Assert.Equal(Caret(document.Blocks[0], 2), editor.Selection);
    }

    /// <summary>
    /// When the app replaces blocks by either Replace, the editor drops its history: CanUndo and CanRedo are false (design §13.1,
    /// "元に戻す履歴": "アプリや作り手が替えたら、欄の元に戻すとやり直すの記録を捨てる"; "確かめ方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of paragraphs "a" and "b"; an editor with its caret at the end of "a".
    ///
    /// Steps:
    /// - Insert "x" and "y" a second apart, and undo once; replace the block at 1 with "c"; insert "z" and "w", and undo once;
    ///   replace "c" by its identity with "d".
    ///
    /// Expected:
    /// - Before each Replace, CanUndo and CanRedo are true; after each, both are false.
    /// </remarks>
    [UiFact]
    public void AppReplace_ByEitherReplace_DropsTheHistory()
    {
        Block a = Paragraph("a");
        var document = new Document(a, Paragraph("b"));
        using var editor = new DocumentEditor(document);
        _ = editor.Select(Caret(a, 1));
        _ = editor.Insert("x", At(1));
        _ = editor.Insert("y", At(2));
        _ = editor.Undo();
        Assert.True(editor.CanUndo && editor.CanRedo);

        document.Replace(1, 1, [Paragraph("c")]);
        Assert.False(editor.CanUndo);
        Assert.False(editor.CanRedo);

        _ = editor.Insert("z", At(3));
        _ = editor.Insert("w", At(4));
        _ = editor.Undo();
        Assert.True(editor.CanUndo && editor.CanRedo);

        document.Replace(document.Blocks[1].Id, Paragraph("d"));
        Assert.False(editor.CanUndo);
        Assert.False(editor.CanRedo);
    }

    /// <summary>
    /// After the app's Replace of the block of an identity, the caret stays in the block of that identity, also when the block is in
    /// a list (design §13.1, "確かめ方": "Replace(BlockId, Block) の後も、キャレットが同じ Id のブロックに残る").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a list of items "one" and "two"; an editor with its caret at 2 in "two".
    ///
    /// Steps:
    /// - Replace the paragraph "two" by its identity with "TWO!".
    ///
    /// Expected:
    /// - The caret at 2 in the block of that identity, whose text is "TWO!".
    /// </remarks>
    [UiFact]
    public void AppReplaceById_KeepsTheCaretInTheBlock()
    {
        ListItemBlock two = Item("two");
        var document = new Document(new ListBlock(null, Item("one"), two));
        using var editor = new DocumentEditor(document);
        Block paragraph = two.Blocks[0];
        _ = editor.Select(Caret(paragraph, 2));

        document.Replace(paragraph.Id, Paragraph("TWO!"));

        Assert.Equal(Caret(paragraph, 2), editor.Selection);
        Assert.Equal("list[item[p:one], item[p:TWO!]]", Describe(document));
    }

    /// <summary>
    /// While text is composed, the document does not change: no Changed and no Version step; the commit writes it as one edit and
    /// one step of undo, with a line break as a character (design §13.1, "変換中の文字": "変換の間は Blocks も Version も変わらず、
    /// Changed も呼ばない").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph "ab"; an editor with its caret at 1.
    ///
    /// Steps:
    /// - Compose "か", then "かな\nに"; commit; undo.
    ///
    /// Expected:
    /// - During the composition no change, the same Version, and the paragraph the same object; after the commit "aかな\nにb", one
    ///   block, one change, the caret at 5; after the undo the paragraph itself.
    /// </remarks>
    [UiFact]
    public void Compose_WritesNothingUntilTheCommit()
    {
        Block paragraph = Paragraph("ab");
        var document = new Document(paragraph);
        using var editor = new DocumentEditor(document);
        _ = editor.Select(Caret(paragraph, 1));
        var changes = Changes(document);
        int version = document.Version.Get();

        Assert.True(editor.Compose("か", At(1)));
        Assert.True(editor.Compose("かな\nに", At(2)));
        Assert.Equal("かな\nに", editor.Composition);
        Assert.Empty(changes);
        Assert.Equal(version, document.Version.Get());
        Assert.Same(paragraph, document.Blocks[0]);

        Assert.True(editor.CommitComposition(At(3)));

        Assert.Equal("p:aかな\nにb", Describe(document));
        Assert.Single(changes);
        Assert.Null(editor.Composition);
        Assert.Equal(Caret(paragraph, 5), editor.Selection);
        Assert.True(editor.Undo());
        Assert.Same(paragraph, document.Blocks[0]);
    }

    /// <summary>
    /// When the app replaces blocks while text is composed, the composed text enters the document first: Changed is raised for the
    /// commit and then for the app, the commit keeps the number of blocks and a line break stays a character, and the history is
    /// dropped (design §13.1, "変換中にアプリが文書を変えた時"; "確かめ方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of paragraphs "ab" and "cd"; an editor composing "x\ny" at 1 in "ab"; a handler of Changed that records the
    ///   change, the number of blocks, and the first block's text.
    ///
    /// Steps:
    /// - Replace the block at 1 with "new" by index; then compose "z" at 0 in "ax\nyb" and replace "new" by its identity with "n".
    ///
    /// Expected:
    /// - Changed for (0, 1, 1) with 2 blocks and "ax\nyb", then for (1, 1, 1); no composition, and no undo; then the commit of "z"
    ///   before the app's change again.
    /// </remarks>
    [UiFact]
    public void Compose_WhenTheAppReplaces_CommitsFirst()
    {
        Block paragraph = Paragraph("ab");
        var document = new Document(paragraph, Paragraph("cd"));
        using var editor = new DocumentEditor(document);
        _ = editor.Select(Caret(paragraph, 1));
        _ = editor.Compose("x\ny", At(1));
        var seen = new List<string>();
        document.Changed += change =>
            seen.Add($"{change.Index} {change.OldCount} {change.NewCount} {document.Blocks.Count} {Describe(document.Blocks[0])}");

        document.Replace(1, 1, [Paragraph("new")]);

        string[] expected = ["0 1 1 2 p:ax\nyb", "1 1 1 2 p:ax\nyb"];
        Assert.Equal(expected, seen);
        Assert.Null(editor.Composition);
        Assert.False(editor.CanUndo);

        _ = editor.Select(Caret(paragraph, 0));
        _ = editor.Compose("z", At(2));
        document.Replace(document.Blocks[1].Id, Paragraph("n"));

        Assert.Equal("0 1 1 2 p:zax\nyb", seen[2]);
        Assert.Equal("p:zax\nyb | p:n", Describe(document));
    }

    /// <summary>
    /// When the app's replace hits the block being composed in, the app's change wins: the committed text is replaced with the rest
    /// (design §13.1, "アプリの置き換えが変換中のブロック（かその外側）に当たる時は、アプリの変更が勝つ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each Replace, a document of a list of one item "ab"; an editor composing "x" at 1 in "ab".
    ///
    /// Steps:
    /// - Replace the list by index with a paragraph "app"; replace the paragraph "ab" by its identity with "app".
    ///
    /// Expected:
    /// - "app" in the document in both cases, with no "x"; Changed twice in each.
    /// </remarks>
    [UiFact]
    public void Compose_WhenTheAppReplacesItsBlock_TheAppWins()
    {
        Assert.Equal("p:app", Run(static (document, paragraph) => document.Replace(0, 1, [Paragraph("app")])));
        Assert.Equal("list[item[p:app]]", Run(static (document, paragraph) => document.Replace(paragraph.Id, Paragraph("app"))));

        static string Run(Action<Document, Block> replace)
        {
            ListItemBlock item = Item("ab");
            var document = new Document(new ListBlock(null, item));
            using var editor = new DocumentEditor(document);
            Block paragraph = item.Blocks[0];
            _ = editor.Select(Caret(paragraph, 1));
            _ = editor.Compose("x", At(1));
            var changes = Changes(document);
            replace(document, paragraph);
            Assert.Equal(2, changes.Count);
            return Describe(document);
        }
    }

    /// <summary>
    /// A composition over a selection across blocks deletes the selection when it starts, and its commit and that deletion are one
    /// step of undo (design §13.1, "またぐ選択の上での変換": "元に戻す時は、消した分と変換が 1 回分になる").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of paragraphs "ab" and "cd"; an editor whose selection runs from 1 in "ab" to 1 in "cd".
    ///
    /// Steps:
    /// - Compose "x"; commit it; undo.
    ///
    /// Expected:
    /// - "ad" at the start, one change (0, 2, 1); "axd" after the commit, a second change; after the one undo, the two paragraphs,
    ///   the same objects, and nothing more to undo.
    /// </remarks>
    [UiFact]
    public void Compose_OverASelectionAcrossBlocks_IsOneStepWithTheDeletion()
    {
        Block first = Paragraph("ab");
        Block second = Paragraph("cd");
        var document = new Document(first, second);
        using var editor = new DocumentEditor(document);
        _ = editor.Select(new DocumentSelection(new DocumentPosition(first.Id, 1), new DocumentPosition(second.Id, 1)));
        var changes = Changes(document);

        Assert.True(editor.Compose("x", At(1)));
        Assert.Equal("p:ad", Describe(document));
        Assert.Equal(Told(new DocumentChange(0, 2, 1)), changes);
        Assert.True(editor.CommitComposition(At(2)));
        Assert.Equal("p:axd", Describe(document));
        Assert.Equal(2, changes.Count);

        Assert.True(editor.Undo());
        Assert.Equal(Blocks(first, second), document.Blocks);
        Assert.False(editor.CanUndo);
    }

    /// <summary>
    /// Text composed over a selection is written in the format typed text takes there: that of the selection's first character, not
    /// of the character before it (design §13.1, "打った文字の書式").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each input, a document of a paragraph "abcd" whose "bc" is strong; an editor whose selection runs from 1 to 3.
    ///
    /// Steps:
    /// - Compose "x" and commit it; in the other document, insert "x".
    ///
    /// Expected:
    /// - Both paragraphs "axd" with "x" strong.
    /// </remarks>
    [UiFact]
    public void Compose_OverASelection_TakesTheFormatOfTypedText()
    {
        Assert.Equal(
            Runs(new InlineRun(1, 1, InlineMarks.Strong)),
            Run(static editor => editor.Compose("x", At(1)) && editor.CommitComposition(At(2)))
        );
        Assert.Equal(Runs(new InlineRun(1, 1, InlineMarks.Strong)), Run(static editor => editor.Insert("x", At(1))));

        static InlineRun[] Run(Func<DocumentEditor, bool> input)
        {
            var paragraph = new ParagraphBlock(new InlineText("abcd", new InlineRun(1, 2, InlineMarks.Strong)));
            var document = new Document(paragraph);
            using var editor = new DocumentEditor(document);
            _ = editor.Select(new DocumentSelection(new DocumentPosition(paragraph.Id, 1), new DocumentPosition(paragraph.Id, 3)));
            Assert.True(input(editor));
            Assert.Equal("p:axd", Describe(document));
            return [.. TextOf(document.Blocks[0]).Runs];
        }
    }

    /// <summary>
    /// In a document of no blocks, the format pressed before a composition starts stays for the text it commits, as it does for
    /// typed text, although the start puts an empty paragraph there (design §13.1, "打った文字の書式").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each input, a document of no blocks and an editor.
    ///
    /// Steps:
    /// - Toggle strong; compose "x" and commit it; in the other document, insert "x".
    ///
    /// Expected:
    /// - Both documents a paragraph "x" that is strong.
    /// </remarks>
    [UiFact]
    public void Compose_InAnEmptyDocument_KeepsThePressedFormat()
    {
        Assert.Equal(
            Runs(new InlineRun(0, 1, InlineMarks.Strong)),
            Run(static editor => editor.Compose("x", At(1)) && editor.CommitComposition(At(2)))
        );
        Assert.Equal(Runs(new InlineRun(0, 1, InlineMarks.Strong)), Run(static editor => editor.Insert("x", At(1))));

        static InlineRun[] Run(Func<DocumentEditor, bool> input)
        {
            var document = new Document();
            using var editor = new DocumentEditor(document);
            _ = editor.Toggle(InlineMarks.Strong, At(0));
            Assert.True(input(editor));
            Assert.Equal("p:x", Describe(document));
            return [.. TextOf(document.Blocks[0]).Runs];
        }
    }

    /// <summary>
    /// A random sequence of edits keeps the document's promises: each edit raises Changed once and moves Version once, the blocks at
    /// the top outside the change stay the same objects with their identities, undoing all gives the first blocks, and redoing all
    /// gives the last (design §13.1, "確かめ方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph, a heading, a rule, a paragraph with strong and linked text, a list of two items, a table of two
    ///   cells, and a paragraph; a random source of the seed 2026.
    ///
    /// Steps:
    /// - 3,000 times, at a time 0 to 400 ms after the last: select a random range or caret, or insert a random text, delete back or
    ///   forward, split, insert a line break, or toggle a random mark. Then undo until there is nothing to undo, and redo until there
    ///   is nothing to redo.
    ///
    /// Expected:
    /// - After each input, no change or one change with one Version step, one for each edit that reports a change; the blocks
    ///   before the change's index and after its end the same objects as before with the same identities.
    /// - Each undo and redo one change; after the undos the first blocks, the same objects; after the redos the last blocks.
    /// </remarks>
    [UiFact]
    public void RandomEdits_UndoAndRedoAll_GiveTheFirstAndTheLastBlocks()
    {
        var document = new Document(
            Paragraph("Hello world"),
            new HeadingBlock(2, new InlineText("Head")),
            new RuleBlock(),
            new ParagraphBlock(
                new InlineText("bold and link", new InlineRun(0, 4, InlineMarks.Strong), new InlineRun(9, 4, InlineMarks.None, Link: "u"))
            ),
            new ListBlock(null, Item("one"), Item("two")),
            new TableBlock([TextAlignment.Start, TextAlignment.Start], new TableBlockRow(Cell("a"), Cell("b"))),
            Paragraph("Tail")
        );
        using var editor = new DocumentEditor(document);
        var changes = Changes(document);
        Block[] first = [.. document.Blocks];
        var random = new Random(2026);
        string[] texts = ["x", "yz", " ", "é", "\n", "😀"];
        InlineMarks[] marks = [InlineMarks.Strong, InlineMarks.Emphasis, InlineMarks.Underline];
        TimeSpan now = TimeSpan.FromSeconds(1);
        for (int step = 0; step < 3000; step++)
        {
            now += TimeSpan.FromMilliseconds(random.Next(400));
            Block[] before = [.. document.Blocks];
            int version = document.Version.Get();
            int told = changes.Count;
            int kind = random.Next(8);
            bool changed = kind switch
            {
                0 or 1 => editor.Select(new DocumentSelection(RandomPosition(document, random), RandomPosition(document, random))) && false,
                2 => editor.Insert(texts[random.Next(texts.Length)], now),
                3 => editor.Delete(forward: false, now),
                4 => editor.Delete(forward: true, now),
                5 => editor.Split(now),
                6 => editor.InsertLineBreak(now),
                _ => editor.Toggle(marks[random.Next(marks.Length)], now) && editor.Selection.Anchor != editor.Selection.Focus,
            };

            Assert.Equal(changed ? told + 1 : told, changes.Count);
            Assert.Equal(changed ? version + 1 : version, document.Version.Get());
            if (changed)
            {
                AssertKept(before, document, changes[^1]);
            }
        }

        Block[] last = [.. document.Blocks];
        while (editor.CanUndo)
        {
            int told = changes.Count;
            Assert.True(editor.Undo());
            Assert.Equal(told + 1, changes.Count);
        }

        Assert.Equal(first, document.Blocks);
        while (editor.CanRedo)
        {
            int told = changes.Count;
            Assert.True(editor.Redo());
            Assert.Equal(told + 1, changes.Count);
        }

        Assert.Equal(last, document.Blocks);
    }

    private static void AssertKept(Block[] before, Document document, DocumentChange change)
    {
        IReadOnlyList<Block> after = document.Blocks;
        Assert.Equal(before.Length - change.OldCount + change.NewCount, after.Count);
        for (int i = 0; i < change.Index; i++)
        {
            Assert.Same(before[i], after[i]);
        }

        for (int i = change.OldEnd; i < before.Length; i++)
        {
            Assert.Same(before[i], after[i - change.OldEnd + change.NewEnd]);
            Assert.Equal(before[i].Id, after[i - change.OldEnd + change.NewEnd].Id);
        }
    }

    // A random position of a block of the document that has positions: a block of text or a rule, at any depth.
    private static DocumentPosition RandomPosition(Document document, Random random)
    {
        var positions = new List<(BlockId Id, int Length)>();
        foreach (Block block in document.Blocks)
        {
            Collect(block, positions);
        }

        (BlockId id, int length) = positions[random.Next(positions.Count)];
        return new DocumentPosition(id, random.Next(length + 1));
    }

    private static void Collect(Block block, List<(BlockId Id, int Length)> positions)
    {
        switch (block)
        {
            case RuleBlock:
                positions.Add((block.Id, 1));
                break;
            case ListBlock list:
                foreach (ListItemBlock item in list.Items)
                {
                    Collect(item, positions);
                }

                break;
            case ListItemBlock item:
                foreach (Block child in item.Blocks)
                {
                    Collect(child, positions);
                }

                break;
            case TableBlock table:
                foreach (TableBlockRow row in table.Rows)
                {
                    foreach (TableCellBlock cell in row.Cells)
                    {
                        Collect(cell, positions);
                    }
                }

                break;
            default:
                // An offset may fall between the two halves of a surrogate pair; the edits take it as it is.
                positions.Add((block.Id, TextOf(block).Text.Length));
                break;
        }
    }

    private static InlineRun[] Runs(params InlineRun[] runs) => runs;

    private static DocumentChange[] Told(params DocumentChange[] changes) => changes;

    private static Block[] Blocks(params Block[] blocks) => blocks;

    private static List<DocumentChange> Changes(Document document)
    {
        var changes = new List<DocumentChange>();
        document.Changed += changes.Add;
        return changes;
    }

    private static TimeSpan At(int seconds) => TimeSpan.FromSeconds(seconds);

    private static DocumentSelection Caret(Block block, int offset) =>
        new(new DocumentPosition(block.Id, offset), new DocumentPosition(block.Id, offset));

    private static ParagraphBlock Paragraph(string text) => new(new InlineText(text));

    private static ListItemBlock Item(string text) => new(null, Paragraph(text));

    private static TableCellBlock Cell(string text) => new(new InlineText(text));

    private static InlineText TextOf(Block block) =>
        block switch
        {
            ParagraphBlock paragraph => paragraph.Text,
            HeadingBlock heading => heading.Text,
            TableCellBlock cell => cell.Text,
            _ => throw new ArgumentException("The block has no text.", nameof(block)),
        };

    private static string Describe(Document document) => string.Join(" | ", document.Blocks.Select(Describe));

    private static string Describe(Block block) =>
        block switch
        {
            ParagraphBlock paragraph => "p:" + paragraph.Text.Text,
            HeadingBlock heading => $"h{heading.Level}:{heading.Text.Text}",
            RuleBlock => "rule",
            ListBlock list => "list[" + string.Join(", ", list.Items.Select(Describe)) + "]",
            ListItemBlock item => "item[" + string.Join(", ", item.Blocks.Select(Describe)) + "]",
            TableBlock table => "table[" + string.Join("; ", table.Rows.Select(row => string.Join(", ", row.Cells.Select(Describe)))) + "]",
            TableCellBlock cell => "cell:" + cell.Text.Text,
            _ => block.GetType().Name,
        };
}
