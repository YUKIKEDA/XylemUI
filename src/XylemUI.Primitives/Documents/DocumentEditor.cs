using System.Diagnostics;
using System.Runtime.InteropServices;
using XylemUI.Text.Unicode;

namespace XylemUI.Primitives;

/// <summary>
/// Edits a <see cref="Document"/> with no view (design §13.1, "書式のある文字を編集する欄", the first part of "実装の分け方"): text
/// typed at the selection, deletion by character across blocks, the splitting and joining of paragraphs and headings, marks on a
/// range, the format chosen before typing, the text being composed, and undo and redo. Each edit is one change of the document, of
/// the blocks at the top that it touches (design §13.1, "変更の単位"); the blocks it does not touch stay the same objects.
/// </summary>
/// <remarks>
/// The editor writes to the document itself, and the document tells it of the changes others make (<see cref="IDocumentEditor"/>):
/// before each, it writes the text being composed; after each, it drops its history and places the selection again (design §13.1,
/// "文書を渡す形"). Lists, quotes, code, and tables are edited only inside one block of text; splitting, joining, and deleting
/// across blocks inside them are the third part's (design §13.1, "実装の分け方"), and those edits do nothing here.
/// </remarks>
internal sealed class DocumentEditor : IDocumentEditor, IDisposable
{
    private static readonly InlineText Empty = new(string.Empty);

    private readonly Document _document;
    private readonly UndoHistory<Edit> _history = new();

    // The runs of the text an edit makes, written before the text copies them; kept, so that an edit allocates no list.
    private readonly List<InlineRun> _runs = [];

    // The format chosen with a caret, for the text typed next (design §13.1, "選ばずに書式を変えた時"); null while none is.
    private InlineFormat? _pending;

    // The time of the last input, for the edit that writes the text being composed before another's change.
    private TimeSpan _now;

    // The text being composed, which is not in the document (design §13.1, "変換中の文字"), and where it is; the edit that started
    // it, which its commit joins in one step of undo.
    private string? _composing;
    private DocumentPosition _composingAt;
    private Edit? _composingStart;

    // The format the commit writes the composed text in, taken when the composition starts by the rules of typed text: over a
    // selection, that of its first character; at a caret, the format pressed before it, or else the one continued there.
    private InlineFormat? _composingFormat;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentEditor"/> class, an editor of a document with its caret at the
    /// document's first position.
    /// </summary>
    /// <param name="document">The document.</param>
    [UiThreadOnly]
    public DocumentEditor(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        Selection = Caret(Near(-1, 0));
        document.AddEditor(this);
    }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Document Document => _document;

    /// <summary>
    /// Gets the selection; the default in a document of no blocks.
    /// </summary>
    public DocumentSelection Selection { get; private set; }

    /// <summary>
    /// Gets a value indicating whether there is an edit to undo.
    /// </summary>
    public bool CanUndo => _history.CanUndo;

    /// <summary>
    /// Gets a value indicating whether there is an edit to redo.
    /// </summary>
    public bool CanRedo => _history.CanRedo;

    /// <summary>
    /// Gets the marks chosen with the caret for the text typed next; <see langword="null"/> while none are.
    /// </summary>
    public InlineMarks? PendingMarks => _pending?.Marks;

    /// <summary>
    /// Gets the text being composed; <see langword="null"/> while none is.
    /// </summary>
    public string? Composition => _composing;

    /// <summary>
    /// Gets where the text being composed goes, while there is some.
    /// </summary>
    public DocumentPosition CompositionStart => _composingAt;

    /// <summary>
    /// Gets the first position of the document; the default in a document of no blocks.
    /// </summary>
    public DocumentPosition Start => Near(-1, 0);

    /// <summary>
    /// Gets the last position of the document; the default in a document of no blocks.
    /// </summary>
    public DocumentPosition End => Near(_document.TopBlocks.Count - 1, _document.TopBlocks.Count);

    /// <summary>
    /// Stops hearing of the changes others make to the document.
    /// </summary>
    public void Dispose() => _document.RemoveEditor(this);

    /// <summary>
    /// Sets the selection, each end's offset kept in its block; a move ends the group of undo and drops the format chosen with the
    /// caret.
    /// </summary>
    /// <param name="selection">The selection.</param>
    /// <returns>Whether the selection changed.</returns>
    /// <exception cref="ArgumentException">An end names no block of the document, or a block with no position in it.</exception>
    public bool Select(DocumentSelection selection)
    {
        Commit();
        return Move(new DocumentSelection(Valid(selection.Anchor), Valid(selection.Focus)));
    }

    /// <summary>
    /// Types text at the caret, or in the place of the selection (design §13.1, "打った文字の書式"); typing less than 300 ms after
    /// the last edit joins its group of undo (design §4.9, "元に戻す").
    /// </summary>
    /// <param name="text">The text, whose line breaks stay in the block.</param>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the document changed.</returns>
    public bool Insert(string text, TimeSpan now)
    {
        ArgumentNullException.ThrowIfNull(text);
        _now = now;
        Commit();
        if (text.Length == 0)
        {
            return false;
        }

        if (Selection.Anchor == Selection.Focus)
        {
            return InsertAt(Selection.Focus, text, _pending, joins: true, now, null);
        }

        (DocumentPosition start, DocumentPosition end) = Ordered();
        InlineFormat format = FormatOver(start, end);
        if (!PlanDelete(start, end, out Plan plan))
        {
            return false;
        }

        PlanInsert(ref plan, text, format);
        Apply(in plan, joins: true, now, null);
        return true;
    }

    /// <summary>
    /// Inserts a line break that does not split the block (Shift+Enter, design §13.1, "Shift+Enter"), as typing.
    /// </summary>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the document changed.</returns>
    public bool InsertLineBreak(TimeSpan now) => Insert("\n", now);

    /// <summary>
    /// Deletes the selection, or with none the character before the caret (Backspace) or after it (Delete), joining two blocks at
    /// their border by the table of design §13.1, "ブロックの分け方とつなぎ方"; a rule counts as one character. Backspace at a rule's
    /// offset 0 or Delete at its offset 1, with a block of text beside it on that side, moves the caret to that block's end or start
    /// and deletes nothing (decided by the owner, Issue #2026).
    /// </summary>
    /// <param name="forward">Whether to delete after the caret rather than before it.</param>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the document changed; false when only the caret moved.</returns>
    public bool Delete(bool forward, TimeSpan now)
    {
        _now = now;
        Commit();
        if (Selection.Anchor != Selection.Focus)
        {
            (DocumentPosition start, DocumentPosition end) = Ordered();
            if (!PlanDelete(start, end, out Plan plan))
            {
                return false;
            }

            Apply(in plan, joins: true, now, null);
            return true;
        }

        if (_document.TopBlocks.Count == 0)
        {
            return false;
        }

        DocumentPosition caret = Selection.Focus;
        Block block = Get(caret.Block);
        if (TextOf(block) is { } inline)
        {
            string text = inline.Text;
            if (!forward && caret.Offset > 0)
            {
                int from = Graphemes.PreviousBoundary(text, caret.Offset);
                return Cut(block, inline, from, caret.Offset, from, now);
            }

            if (forward && caret.Offset < text.Length)
            {
                return Cut(block, inline, caret.Offset, Graphemes.NextBoundary(text, caret.Offset), caret.Offset, now);
            }

            return forward ? DeleteAtEnd(block, inline, now) : DeleteAtStart(block, inline, now);
        }

        if (block is not RuleBlock || !IsTop(block.Id))
        {
            return false;
        }

        // The rule is the character after its offset 0 and before its offset 1. At its other side, a block of text beside it takes the
        // caret, at its end before the rule or its start after it, and nothing is deleted (decided by the owner, Issue #2026); a rule
        // beside it is deleted (decided by the owner, Issue #2026 comment 8302058239).
        int index = TopIndex(block.Id);
        if (forward == (caret.Offset == 0))
        {
            return Remove(index, Caret(Near(index - 1, index + 1)), now);
        }

        int other = forward ? index + 1 : index - 1;
        if (other < 0 || other >= _document.TopBlocks.Count)
        {
            return false;
        }

        Block beside = _document.TopBlocks[other];
        if (beside is RuleBlock)
        {
            return Remove(other, Selection, now);
        }

        if ((forward ? StartOf(beside) : EndOf(beside)) is { } moved)
        {
            _ = Move(Caret(moved));
        }

        return false;
    }

    /// <summary>
    /// Splits the block at the caret, after deleting the selection (Enter, design §13.1, "ブロックの分け方とつなぎ方"): after a
    /// heading's end comes a paragraph, and the half after a heading's middle is a heading; the first half keeps the block's identity.
    /// In a cell of a table, it inserts a line break. It is typing for the groups of undo.
    /// </summary>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the document changed.</returns>
    public bool Split(TimeSpan now)
    {
        _now = now;
        Commit();
        Plan plan;
        if (Selection.Anchor != Selection.Focus)
        {
            (DocumentPosition start, DocumentPosition end) = Ordered();
            if (!PlanDelete(start, end, out plan))
            {
                return false;
            }
        }
        else if (!PlanAt(Selection.Focus, out plan))
        {
            return false;
        }

        if (plan.Old is not null)
        {
            if (plan.Made is not TableCellBlock)
            {
                return false;
            }

            PlanInsert(ref plan, "\n", InlineEdits.Continued(TextOf(plan.Made)!, plan.Caret.Offset));
            Apply(in plan, joins: true, now, null);
            return true;
        }

        List<Block> blocks = plan.Blocks!;
        int at = IndexIn(blocks, plan.Caret.Block);
        if (at < 0)
        {
            var paragraph = new ParagraphBlock(Empty);
            blocks.Add(paragraph);
            plan.Caret = new DocumentPosition(paragraph.Id, 0);
        }
        else if (TextOf(blocks[at]) is { } inline)
        {
            Block block = blocks[at];
            int offset = plan.Caret.Offset;
            int length = inline.Text.Length;
            InlineText rest = offset == length ? Empty : InlineEdits.Slice(inline, offset, length, _runs);
            Block second = block is HeadingBlock heading && offset < length ? new HeadingBlock(heading.Level, rest) : new ParagraphBlock(rest);
            if (offset < length)
            {
                blocks[at] = With(block, InlineEdits.Slice(inline, 0, offset, _runs));
            }

            blocks.Insert(at + 1, second);
            plan.Caret = new DocumentPosition(second.Id, 0);
        }
        else
        {
            // A rule: the paragraph goes before it from its offset 0, where the caret stays, or after it from its offset 1.
            var paragraph = new ParagraphBlock(Empty);
            blocks.Insert(at + plan.Caret.Offset, paragraph);
            if (plan.Caret.Offset == 1)
            {
                plan.Caret = new DocumentPosition(paragraph.Id, 0);
            }
        }

        Apply(in plan, joins: true, now, null);
        return true;
    }

    /// <summary>
    /// Puts marks on the text of the selection, or takes them off when all of it has them (design §13.1, "範囲への印の付け外し"),
    /// as one step of undo; with a caret, it chooses the marks of the text typed next, until the caret moves (design §13.1, "選ば
    /// ずに書式を変えた時").
    /// </summary>
    /// <param name="marks">The marks.</param>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the document or the format chosen with the caret changed.</returns>
    public bool Toggle(InlineMarks marks, TimeSpan now)
    {
        _now = now;
        Commit();
        if (Selection.Anchor == Selection.Focus)
        {
            InlineFormat current = _pending ?? ContinuedAt(Selection.Focus);
            bool add = (current.Marks & marks) != marks;
            _pending = current with { Marks = add ? current.Marks | marks : current.Marks & ~marks };
            return true;
        }

        (DocumentPosition start, DocumentPosition end) = Ordered();
        int first = TopIndex(start.Block);
        int last = TopIndex(end.Block);
        var walk = new Walk(start, end);
        bool has = true;
        for (int i = first; i <= last && has; i++)
        {
            has = Has(_document.TopBlocks[i], ref walk, marks);
        }

        walk = new Walk(start, end);
        if (start.Block == end.Block && !IsTop(start.Block))
        {
            Block block = Get(start.Block);
            Block marked = Mark(block, ref walk, marks, !has, _runs);
            if (ReferenceEquals(marked, block))
            {
                return false;
            }

            Apply(new Plan { Old = block, Made = marked }, Selection, joins: false, now);
        }
        else
        {
            var blocks = new List<Block>(last - first + 1);
            bool changed = false;
            for (int i = first; i <= last; i++)
            {
                Block block = _document.TopBlocks[i];
                Block marked = Mark(block, ref walk, marks, !has, _runs);
                changed |= !ReferenceEquals(marked, block);
                blocks.Add(marked);
            }

            if (!changed)
            {
                return false;
            }

            Apply(
                new Plan
                {
                    Index = first,
                    Count = blocks.Count,
                    Blocks = blocks,
                },
                Selection,
                joins: false,
                now
            );
        }

        return true;
    }

    /// <summary>
    /// Undoes the last group of edits: the blocks it replaced are put back, the same objects, and the selection before it.
    /// </summary>
    /// <returns>Whether there was a group to undo.</returns>
    public bool Undo() => Step(back: true);

    /// <summary>
    /// Redoes the last group of edits undone.
    /// </summary>
    /// <returns>Whether there was a group to redo.</returns>
    public bool Redo() => Step(back: false);

    /// <summary>
    /// Starts or changes the text being composed, which is not written to the document (design §13.1, "変換中の文字"). A start over
    /// a selection deletes it first, and a start where there is no text (on a rule, or in a document of no blocks) puts an empty
    /// paragraph there; that edit is written at once, and the commit joins it in one step of undo (design §13.1, "またぐ選択の
    /// 上での変換"). The commit writes the text in the format that typing it would take (design §13.1, "打った文字の書式"): over a
    /// selection, that of its first character; at a caret, the format pressed before the start, such as by Ctrl+B in an empty
    /// document.
    /// </summary>
    /// <param name="text">The text being composed.</param>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether text is being composed: <see langword="false"/> where the editor cannot write it.</returns>
    public bool Compose(string text, TimeSpan now)
    {
        ArgumentNullException.ThrowIfNull(text);
        _now = now;
        if (_composing is not null)
        {
            _composing = text;
            return true;
        }

        Plan plan;
        InlineFormat? format = _pending;
        if (Selection.Anchor != Selection.Focus)
        {
            (DocumentPosition start, DocumentPosition end) = Ordered();
            format = FormatOver(start, end);
            if (!PlanDelete(start, end, out plan))
            {
                return false;
            }

            PlanInsert(ref plan, string.Empty, default);
        }
        else if (_document.TopBlocks.Count > 0 && TextOf(Get(Selection.Focus.Block)) is not null)
        {
            plan = default;
        }
        else if (PlanAt(Selection.Focus, out plan))
        {
            PlanInsert(ref plan, string.Empty, default);
        }
        else
        {
            return false;
        }

        _history.EndGroup();
        if (plan.Old is not null || plan.Blocks is not null)
        {
            Apply(in plan, joins: false, now, null);
            _composingStart = _history.Last;
        }

        _composing = text;
        _composingAt = Selection.Focus;
        _composingFormat = format;
        return true;
    }

    /// <summary>
    /// Writes the text being composed to the document, as one edit and one step of undo with the edit that started it; a line break
    /// in it stays in the block.
    /// </summary>
    /// <param name="now">The time of the input.</param>
    /// <returns>Whether the document changed.</returns>
    public bool CommitComposition(TimeSpan now)
    {
        _now = now;
        return Commit();
    }

    /// <summary>
    /// Drops the text being composed, which never reached the document.
    /// </summary>
    public void CancelComposition()
    {
        _composing = null;
        _composingStart = null;
        _composingFormat = null;
    }

    /// <inheritdoc/>
    void IDocumentEditor.BeforeChange() => Commit();

    /// <inheritdoc/>
    void IDocumentEditor.AfterChange(DocumentChange change)
    {
        _history.Clear();
        var next = new DocumentSelection(Settle(Selection.Anchor, change), Settle(Selection.Focus, change));
        if (next != Selection)
        {
            Selection = next;
            _pending = null;
        }
    }

    private static DocumentSelection Caret(DocumentPosition position) => new(position, position);

    /// <summary>
    /// Returns the text of a block that has some of its own: a paragraph, a heading, or a cell.
    /// </summary>
    /// <param name="block">The block.</param>
    /// <returns>The text; <see langword="null"/> for a block of another kind.</returns>
    public static InlineText? TextOf(Block block) =>
        block switch
        {
            ParagraphBlock paragraph => paragraph.Text,
            HeadingBlock heading => heading.Text,
            TableCellBlock cell => cell.Text,
            _ => null,
        };

    // A block of the kind and identity of one, with other text.
    private static Block With(Block block, InlineText text)
    {
        Block made = block switch
        {
            ParagraphBlock => new ParagraphBlock(text),
            HeadingBlock heading => new HeadingBlock(heading.Level, text),
            TableCellBlock => new TableCellBlock(text),
            _ => throw new UnreachableException("Only a paragraph, a heading, and a cell have text."),
        };
        return Keep(block, made);
    }

    // A block made in the place of another, with its identity.
    private static Block Keep(Block block, Block made)
    {
        made.Id = block.Id;
        return made;
    }

    // Whether a block at the top has positions of its own and can end a deletion across blocks: a paragraph, a heading, or a rule.
    private static bool HasPositions(Block block) => TextOf(block) is not null || block is RuleBlock;

    // The last offset in a block that has positions (a rule has 0 and 1, design §13.1, "区切りの線の位置"); -1 for one that holds
    // blocks.
    private static int LengthOf(Block block) =>
        block switch
        {
            RuleBlock => 1,
            CodeBlock code => code.Text.Length,
            _ => TextOf(block)?.Text.Length ?? -1,
        };

    // The position kept in a block, its offset clamped; in a block that holds others, the first position in them.
    private static DocumentPosition? Clamp(Block block, int offset)
    {
        int length = LengthOf(block);
        return length >= 0 ? new DocumentPosition(block.Id, Math.Clamp(offset, 0, length)) : StartOf(block);
    }

    private static DocumentPosition? StartOf(Block block)
    {
        if (LengthOf(block) >= 0)
        {
            return new DocumentPosition(block.Id, 0);
        }

        for (int i = 0, count = ChildCount(block); i < count; i++)
        {
            if (StartOf(ChildAt(block, i)) is { } position)
            {
                return position;
            }
        }

        return null;
    }

    private static DocumentPosition? EndOf(Block block)
    {
        int length = LengthOf(block);
        if (length >= 0)
        {
            return new DocumentPosition(block.Id, length);
        }

        for (int i = ChildCount(block) - 1; i >= 0; i--)
        {
            if (EndOf(ChildAt(block, i)) is { } position)
            {
                return position;
            }
        }

        return null;
    }

    private static int ChildCount(Block block)
    {
        switch (block)
        {
            case ListBlock list:
                return list.Items.Count;
            case ListItemBlock item:
                return item.Blocks.Count;
            case QuoteBlock quote:
                return quote.Blocks.Count;
            case TableBlock table:
                int count = 0;
                for (int i = 0; i < table.Rows.Count; i++)
                {
                    count += table.Rows[i].Cells.Count;
                }

                return count;
            default:
                return 0;
        }
    }

    // A block's child, in the order of the document: a table's cells row by row.
    private static Block ChildAt(Block block, int index)
    {
        switch (block)
        {
            case ListBlock list:
                return list.Items[index];
            case ListItemBlock item:
                return item.Blocks[index];
            case QuoteBlock quote:
                return quote.Blocks[index];
            case TableBlock table:
                for (int i = 0; i < table.Rows.Count; i++)
                {
                    IReadOnlyList<TableCellBlock> cells = table.Rows[i].Cells;
                    if (index < cells.Count)
                    {
                        return cells[index];
                    }

                    index -= cells.Count;
                }

                break;
        }

        throw new UnreachableException("The block holds no child at the index.");
    }

    // A block that holds others, with its identity, holding other children in the order of ChildAt.
    private static Block WithChildren(Block block, Block[] children)
    {
        Block made;
        switch (block)
        {
            case ListBlock list:
                var items = new ListItemBlock[children.Length];
                for (int i = 0; i < items.Length; i++)
                {
                    items[i] = (ListItemBlock)children[i];
                }

                made = new ListBlock(list.Start, items);
                break;
            case ListItemBlock item:
                made = new ListItemBlock(item.Checked, children);
                break;
            case QuoteBlock:
                made = new QuoteBlock(children);
                break;
            case TableBlock table:
                var rows = new TableBlockRow[table.Rows.Count];
                int at = 0;
                for (int r = 0; r < rows.Length; r++)
                {
                    var cells = new TableCellBlock[table.Rows[r].Cells.Count];
                    for (int c = 0; c < cells.Length; c++)
                    {
                        cells[c] = (TableCellBlock)children[at++];
                    }

                    rows[r] = new TableBlockRow(cells);
                }

                var columns = new TextAlignment[table.Columns.Count];
                for (int i = 0; i < columns.Length; i++)
                {
                    columns[i] = table.Columns[i];
                }

                made = new TableBlock(columns, rows);
                break;
            default:
                throw new UnreachableException("Only a list, an item, a quote, and a table hold blocks.");
        }

        return Keep(block, made);
    }

    // Which of two blocks a block meets first, depth first: 0 for the first, 1 for the second, -1 for neither.
    private static int First(Block block, BlockId a, BlockId b)
    {
        if (block.Id == a)
        {
            return 0;
        }

        if (block.Id == b)
        {
            return 1;
        }

        for (int i = 0, count = ChildCount(block); i < count; i++)
        {
            int found = First(ChildAt(block, i), a, b);
            if (found >= 0)
            {
                return found;
            }
        }

        return -1;
    }

    // Whether all the text of the range in a block has the marks.
    private static bool Has(Block block, ref Walk walk, InlineMarks marks)
    {
        if (TextOf(block) is { } text)
        {
            return !walk.Enter(block.Id, text.Text.Length, out int from, out int to) || InlineEdits.Has(text, from, to, marks);
        }

        if (LengthOf(block) >= 0)
        {
            _ = walk.Enter(block.Id, 0, out _, out _);
            return true;
        }

        for (int i = 0, count = ChildCount(block); i < count; i++)
        {
            if (!Has(ChildAt(block, i), ref walk, marks))
            {
                return false;
            }
        }

        return true;
    }

    // The block with the marks put on, or taken off, the text of the range in it; the block itself when that changes nothing.
    private static Block Mark(Block block, ref Walk walk, InlineMarks marks, bool add, List<InlineRun> runs)
    {
        if (TextOf(block) is { } text)
        {
            if (!walk.Enter(block.Id, text.Text.Length, out int from, out int to))
            {
                return block;
            }

            bool done = add ? InlineEdits.Has(text, from, to, marks) : InlineEdits.Lacks(text, from, to, marks);
            return done ? block : With(block, InlineEdits.Mark(text, from, to, marks, add, runs));
        }

        if (LengthOf(block) >= 0)
        {
            _ = walk.Enter(block.Id, 0, out _, out _);
            return block;
        }

        Block[]? children = null;
        for (int i = 0, count = ChildCount(block); i < count; i++)
        {
            Block child = ChildAt(block, i);
            Block marked = Mark(child, ref walk, marks, add, runs);
            if (!ReferenceEquals(marked, child))
            {
                if (children is null)
                {
                    children = new Block[count];
                    for (int j = 0; j < i; j++)
                    {
                        children[j] = ChildAt(block, j);
                    }
                }

                children[i] = marked;
            }
            else if (children is not null)
            {
                children[i] = child;
            }
        }

        return children is null ? block : WithChildren(block, children);
    }

    private static int IndexIn(List<Block> blocks, BlockId id)
    {
        for (int i = 0; i < blocks.Count; i++)
        {
            if (blocks[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    private bool Move(DocumentSelection next)
    {
        if (next == Selection)
        {
            return false;
        }

        Selection = next;
        _pending = null;
        _history.EndGroup();
        return true;
    }

    private DocumentPosition Valid(DocumentPosition position)
    {
        if (!_document.TryGetBlock(position.Block, out Block? block))
        {
            throw new ArgumentException("An end of the selection names no block of the document.", nameof(position));
        }

        return Clamp(block, position.Offset)
            ?? throw new ArgumentException("An end of the selection names a block with no position.", nameof(position));
    }

    private Block Get(BlockId id)
    {
        if (!_document.TryGetBlock(id, out Block? block))
        {
            Invariant.Fail("The selection names a block the document does not hold.");
        }

        return block!;
    }

    private bool IsTop(BlockId id) => _document.TopOf(id) == id;

    private int TopIndex(BlockId id) => _document.TopBlocks.IndexOf(_document.TopOf(id));

    /// <summary>
    /// Returns the selection's ends in the order of the document.
    /// </summary>
    /// <returns>The end first in the document, and the other.</returns>
    public (DocumentPosition Start, DocumentPosition End) Ordered()
    {
        DocumentPosition anchor = Selection.Anchor;
        DocumentPosition focus = Selection.Focus;
        return Compare(anchor, focus) <= 0 ? (anchor, focus) : (focus, anchor);
    }

    /// <summary>
    /// Compares two positions of the document in its order.
    /// </summary>
    /// <param name="a">A position.</param>
    /// <param name="b">Another position.</param>
    /// <returns>Less than 0 when <paramref name="a"/> comes first, 0 when the two are the same, more than 0 otherwise.</returns>
    public int Compare(DocumentPosition a, DocumentPosition b)
    {
        if (a.Block == b.Block)
        {
            return a.Offset.CompareTo(b.Offset);
        }

        int first = TopIndex(a.Block);
        int second = TopIndex(b.Block);
        if (first != second)
        {
            return first.CompareTo(second);
        }

        return First(_document.TopBlocks[first], a.Block, b.Block) == 0 ? -1 : 1;
    }

    // The position nearest to blocks at the top that are gone or replaced: the end of the last block before them that has one, or
    // else the start of the first after them; the default when there is none.
    private DocumentPosition Near(int before, int after)
    {
        ListSignal<Block, BlockId> blocks = _document.TopBlocks;
        for (int i = before; i >= 0; i--)
        {
            if (EndOf(blocks[i]) is { } end)
            {
                return end;
            }
        }

        for (int i = after; i < blocks.Count; i++)
        {
            if (StartOf(blocks[i]) is { } start)
            {
                return start;
            }
        }

        return default;
    }

    // Where an end of the selection goes after another's change (design §13.1, "文書を渡す形"): in the block of the same identity,
    // at an offset its length allows; with that block gone, at the end of the block just before the change.
    private DocumentPosition Settle(DocumentPosition position, DocumentChange change)
    {
        if (_document.TryGetBlock(position.Block, out Block? block) && Clamp(block, position.Offset) is { } kept)
        {
            return kept;
        }

        return Near(change.Index - 1, change.Index);
    }

    // The format at a caret for text typed there (design §13.1, "境で続く物"); plain where there is no text.
    private InlineFormat ContinuedAt(DocumentPosition caret) =>
        _document.TopBlocks.Count > 0 && TextOf(Get(caret.Block)) is { } text ? InlineEdits.Continued(text, caret.Offset) : default;

    // The format of text typed in the place of a selection: that of its first character, with that character's link only when the
    // text is inside the link; at the end of a block, the format at a caret there.
    private InlineFormat FormatOver(DocumentPosition start, DocumentPosition end)
    {
        if (TextOf(Get(start.Block)) is not { } text)
        {
            return default;
        }

        if (start.Offset >= text.Text.Length)
        {
            return InlineEdits.Continued(text, start.Offset);
        }

        InlineFormat first = InlineEdits.FormatAt(text, start.Offset);
        if (first.Link is { } link && start.Offset > 0 && start.Block == end.Block && end.Offset < text.Text.Length)
        {
            bool inside =
                string.Equals(InlineEdits.FormatAt(text, start.Offset - 1).Link, link, StringComparison.Ordinal)
                && string.Equals(InlineEdits.FormatAt(text, end.Offset).Link, link, StringComparison.Ordinal);
            if (inside)
            {
                return first;
            }
        }

        return first with
        {
            Link = null,
        };
    }

    // Types at a caret: in its block's text, or in a new paragraph on a rule's side or in a document of no blocks.
    private bool InsertAt(DocumentPosition caret, string text, InlineFormat? pending, bool joins, TimeSpan now, Edit? onto)
    {
        if (_document.TopBlocks.Count == 0)
        {
            var paragraph = new ParagraphBlock(InlineEdits.Replace(Empty, 0, 0, text, pending ?? default, _runs));
            Splice(0, 0, [paragraph], Caret(new DocumentPosition(paragraph.Id, text.Length)), joins, now, onto);
            return true;
        }

        Block block = Get(caret.Block);
        if (TextOf(block) is { } inline)
        {
            InlineFormat format = pending ?? InlineEdits.Continued(inline, caret.Offset);
            Block made = With(block, InlineEdits.Replace(inline, caret.Offset, caret.Offset, text, format, _runs));
            Put(block, made, Caret(caret with { Offset = caret.Offset + text.Length }), joins, now, onto);
            return true;
        }

        if (block is not RuleBlock || !IsTop(block.Id))
        {
            return false;
        }

        var after = new ParagraphBlock(InlineEdits.Replace(Empty, 0, 0, text, pending ?? default, _runs));
        Splice(TopIndex(block.Id) + caret.Offset, 0, [after], Caret(new DocumentPosition(after.Id, text.Length)), joins, now, onto);
        return true;
    }

    // Deletes a part of one block's text.
    private bool Cut(Block block, InlineText text, int from, int to, int caret, TimeSpan now)
    {
        Block made = With(block, InlineEdits.Replace(text, from, to, string.Empty, default, _runs));
        Put(block, made, Caret(new DocumentPosition(block.Id, caret)), joins: true, now, null);
        return true;
    }

    // Backspace at the start of a block's text: a heading becomes a paragraph; a paragraph at the top joins the block of text before
    // it, which keeps its identity and kind, or deletes a rule before it.
    private bool DeleteAtStart(Block block, InlineText text, TimeSpan now)
    {
        if (block is HeadingBlock)
        {
            Put(block, Keep(block, new ParagraphBlock(text)), Selection, joins: true, now, null);
            return true;
        }

        if (!IsTop(block.Id))
        {
            return false;
        }

        int index = TopIndex(block.Id);
        if (index == 0)
        {
            return false;
        }

        Block previous = _document.TopBlocks[index - 1];
        if (TextOf(previous) is { } before)
        {
            Block joined = With(previous, InlineEdits.Join(before, before.Text.Length, text, 0, _runs));
            Splice(index - 1, 2, [joined], Caret(new DocumentPosition(previous.Id, before.Text.Length)), joins: true, now, null);
            return true;
        }

        return previous is RuleBlock && Remove(index - 1, Selection, now);
    }

    // Delete at the end of a block's text: the block of text after it at the top joins it, which keeps its identity and kind, or a
    // rule after it is deleted.
    private bool DeleteAtEnd(Block block, InlineText text, TimeSpan now)
    {
        if (!IsTop(block.Id))
        {
            return false;
        }

        int index = TopIndex(block.Id);
        if (index + 1 >= _document.TopBlocks.Count)
        {
            return false;
        }

        Block next = _document.TopBlocks[index + 1];
        if (TextOf(next) is { } after)
        {
            Block joined = With(block, InlineEdits.Join(text, text.Text.Length, after, 0, _runs));
            Splice(index, 2, [joined], Selection, joins: true, now, null);
            return true;
        }

        return next is RuleBlock && Remove(index + 1, Selection, now);
    }

    private bool Remove(int index, DocumentSelection after, TimeSpan now)
    {
        Splice(index, 1, [], after, joins: true, now, null);
        return true;
    }

    // The plan of no deletion at a caret: its block of text or rule at the top as it is, or nothing in a document of no blocks.
    private bool PlanAt(DocumentPosition caret, out Plan plan)
    {
        plan = default;
        if (_document.TopBlocks.Count == 0)
        {
            plan = new Plan { Blocks = [], Caret = caret };
            return true;
        }

        Block block = Get(caret.Block);
        if (TextOf(block) is null && block is not RuleBlock)
        {
            return false;
        }

        if (!IsTop(block.Id))
        {
            if (block is not TableCellBlock)
            {
                return false;
            }

            plan = new Plan
            {
                Old = block,
                Made = block,
                Caret = caret,
            };
            return true;
        }

        plan = new Plan
        {
            Index = TopIndex(block.Id),
            Count = 1,
            Blocks = [block],
            Caret = caret,
        };
        return true;
    }

    // The plan of deleting from one position to a later one: in one block, its part; across blocks at the top, the blocks between
    // them, the end of the first's text, and the start of the last's, joined into the first, which keeps its identity and kind. A
    // rule is in the range from its offset 0 to 1. Across blocks inside lists, quotes, and tables, there is no plan.
    private bool PlanDelete(DocumentPosition start, DocumentPosition end, out Plan plan)
    {
        plan = default;
        Block first = Get(start.Block);
        if (start.Block == end.Block)
        {
            if (TextOf(first) is { } text)
            {
                Block made = With(first, InlineEdits.Replace(text, start.Offset, end.Offset, string.Empty, default, _runs));
                plan = IsTop(first.Id)
                    ? new Plan
                    {
                        Index = TopIndex(first.Id),
                        Count = 1,
                        Blocks = [made],
                        Caret = start,
                    }
                    : new Plan
                    {
                        Old = first,
                        Made = made,
                        Caret = start,
                    };
                return true;
            }

            if (first is not RuleBlock || !IsTop(first.Id))
            {
                return false;
            }

            int at = TopIndex(first.Id);
            plan = new Plan
            {
                Index = at,
                Count = 1,
                Blocks = [],
                Caret = Near(at - 1, at + 1),
            };
            return true;
        }

        Block last = Get(end.Block);
        if (!IsTop(first.Id) || !IsTop(last.Id) || !HasPositions(first) || !HasPositions(last))
        {
            return false;
        }

        int index = TopIndex(first.Id);
        int count = TopIndex(last.Id) - index + 1;
        var blocks = new List<Block>(2);
        DocumentPosition caret;
        if (TextOf(first) is { } head && TextOf(last) is { } tail)
        {
            blocks.Add(With(first, InlineEdits.Join(head, start.Offset, tail, end.Offset, _runs)));
            caret = start;
        }
        else
        {
            if (TextOf(first) is { } kept)
            {
                blocks.Add(start.Offset == kept.Text.Length ? first : With(first, InlineEdits.Slice(kept, 0, start.Offset, _runs)));
            }
            else if (start.Offset == 1)
            {
                blocks.Add(first);
            }

            if (TextOf(last) is { } rest)
            {
                blocks.Add(end.Offset == 0 ? last : With(last, InlineEdits.Slice(rest, end.Offset, rest.Text.Length, _runs)));
            }
            else if (end.Offset == 0)
            {
                blocks.Add(last);
            }

            caret =
                TextOf(first) is not null || start.Offset == 1 ? start
                : blocks.Count > 0 ? new DocumentPosition(blocks[0].Id, 0)
                : Near(index - 1, index + count);
        }

        plan = new Plan
        {
            Index = index,
            Count = count,
            Blocks = blocks,
            Caret = caret,
        };
        return true;
    }

    // Puts text at the plan's caret: in its block of text, or in a new paragraph on a rule's side or in the place of what the plan
    // deletes.
    private void PlanInsert(ref Plan plan, string text, InlineFormat format)
    {
        DocumentPosition caret = plan.Caret;
        if (plan.Old is not null)
        {
            InlineText inline = TextOf(plan.Made!)!;
            plan.Made = With(plan.Made!, InlineEdits.Replace(inline, caret.Offset, caret.Offset, text, format, _runs));
            plan.Caret = caret with { Offset = caret.Offset + text.Length };
            return;
        }

        List<Block> blocks = plan.Blocks!;
        int at = IndexIn(blocks, caret.Block);
        if (at >= 0 && TextOf(blocks[at]) is { } kept)
        {
            blocks[at] = With(blocks[at], InlineEdits.Replace(kept, caret.Offset, caret.Offset, text, format, _runs));
            plan.Caret = caret with { Offset = caret.Offset + text.Length };
            return;
        }

        var paragraph = new ParagraphBlock(InlineEdits.Replace(Empty, 0, 0, text, format, _runs));
        blocks.Insert(at >= 0 ? at + caret.Offset : blocks.Count, paragraph);
        plan.Caret = new DocumentPosition(paragraph.Id, text.Length);
    }

    private void Apply(in Plan plan, bool joins, TimeSpan now, Edit? onto) => Apply(in plan, Caret(plan.Caret), joins, now, onto);

    private void Apply(in Plan plan, DocumentSelection after, bool joins, TimeSpan now, Edit? onto = null)
    {
        if (plan.Old is not null)
        {
            Put(plan.Old, plan.Made!, after, joins, now, onto);
        }
        else
        {
            Splice(plan.Index, plan.Count, CollectionsMarshal.AsSpan(plan.Blocks), after, joins, now, onto);
        }
    }

    // Puts a block in the place of one of its identity: at the top by a splice, deeper by the document's replace, which makes the
    // blocks around it again (design §13.1, "ブロックの Id").
    private void Put(Block old, Block made, DocumentSelection after, bool joins, TimeSpan now, Edit? onto)
    {
        if (IsTop(old.Id))
        {
            Splice(TopIndex(old.Id), 1, [made], after, joins, now, onto);
            return;
        }

        int index = TopIndex(old.Id);
        Block before = _document.TopBlocks[index];
        DocumentSelection selection = Selection;
        _document.Replace(old.Id, made, this);
        Record(new Edit(index, [before], [_document.TopBlocks[index]], selection, after), joins, now, onto);
        Selection = after;
    }

    private void Splice(int index, int count, ReadOnlySpan<Block> blocks, DocumentSelection after, bool joins, TimeSpan now, Edit? onto)
    {
        var old = new Block[count];
        for (int i = 0; i < count; i++)
        {
            old[i] = _document.TopBlocks[index + i];
        }

        DocumentSelection selection = Selection;
        _document.Splice(index, count, blocks, this);
        Record(new Edit(index, old, blocks.ToArray(), selection, after), joins, now, onto);
        Selection = after;
    }

    // Records an edit: in the place of the last one, when it joins that one's group or the commit of a composition joins the edit
    // that started it, so that each group is one edit that undo puts back by one change.
    private void Record(Edit edit, bool joins, TimeSpan now, Edit? onto)
    {
        _pending = null;
        bool joined = onto is not null ? _history.CanUndo && ReferenceEquals(_history.Last, onto) : _history.Joins(joins, now);
        if (joined && Edit.Merge(_history.Last, edit) is { } merged)
        {
            _history.ReplaceLast(merged, joins, now);
            return;
        }

        _history.EndGroup();
        _history.Record(edit, joins, now);
    }

    // Writes the text being composed, as one edit with the one that started it (design §13.1, "変換中にアプリが文書を変えた時"):
    // its block keeps the number of blocks, and a line break in it stays in the block.
    private bool Commit()
    {
        if (_composing is not { } text)
        {
            return false;
        }

        Edit? start = _composingStart;
        InlineFormat? format = _composingFormat;
        _composing = null;
        _composingStart = null;
        _composingFormat = null;
        if (text.Length == 0)
        {
            return false;
        }

        _history.EndGroup();
        _ = InsertAt(_composingAt, text, format, joins: false, _now, start ?? Edit.None);
        _history.EndGroup();
        return true;
    }

    private bool Step(bool back)
    {
        Commit();
        List<Edit>? group = _history.Step(back);
        if (group is null)
        {
            return false;
        }

        _pending = null;
        if (back)
        {
            for (int i = group.Count - 1; i >= 0; i--)
            {
                Edit edit = group[i];
                _document.Splice(edit.Index, edit.New.Length, edit.Old, this);
                Selection = edit.Before;
            }
        }
        else
        {
            for (int i = 0; i < group.Count; i++)
            {
                Edit edit = group[i];
                _document.Splice(edit.Index, edit.Old.Length, edit.New, this);
                Selection = edit.After;
            }
        }

        return true;
    }

    // The range of a selection walked in the order of the document, block by block.
    private struct Walk(DocumentPosition start, DocumentPosition end)
    {
        private bool _inside;
        private bool _done;

        // Moves into a block, and gives the part of its text in the range: false when none is.
        public bool Enter(BlockId block, int length, out int from, out int to)
        {
            from = 0;
            to = length;
            if (_done)
            {
                return false;
            }

            if (!_inside)
            {
                if (block != start.Block)
                {
                    return false;
                }

                _inside = true;
                from = start.Offset;
            }

            if (block == end.Block)
            {
                to = end.Offset;
                _done = true;
            }

            return true;
        }
    }

    // An edit before it is applied: a block replaced at its depth (Old and Made), or blocks at the top from Index replaced by
    // Blocks; and the caret after it.
    private struct Plan
    {
        public Block? Old;
        public Block? Made;
        public int Index;
        public int Count;
        public List<Block>? Blocks;
        public DocumentPosition Caret;
    }

    // One step of undo (design §13.1, "変更の単位"): the blocks at the top from Index that were Old and are New, and the selection
    // before and after it.
    private sealed class Edit(int index, Block[] old, Block[] made, DocumentSelection before, DocumentSelection after)
    {
        // The edit a commit joins when no edit started the composition: none is in the history, so the commit records its own.
        public static readonly Edit None = new(0, [], [], default, default);

        public int Index { get; } = index;

        public Block[] Old { get; } = old;

        public Block[] New { get; } = made;

        public DocumentSelection Before { get; } = before;

        public DocumentSelection After { get; } = after;

        // The edit that does what one and then the next do, when the next touches the blocks the first put in or the ones beside
        // them; null when it does not.
        public static Edit? Merge(Edit first, Edit next)
        {
            int end = first.Index + first.New.Length;
            int nextEnd = next.Index + next.Old.Length;
            if (next.Index > end || nextEnd < first.Index)
            {
                return null;
            }

            if (next.Index == first.Index && next.Old.Length == first.New.Length)
            {
                return new Edit(first.Index, first.Old, next.New, first.Before, next.After);
            }

            // The blocks from low to high between the two edits, and the same range before the first and after the next.
            int low = Math.Min(first.Index, next.Index);
            int high = Math.Max(end, nextEnd);
            var between = new Block[high - low];
            for (int i = low; i < high; i++)
            {
                between[i - low] = i >= next.Index && i < nextEnd ? next.Old[i - next.Index] : first.New[i - first.Index];
            }

            var old = new List<Block>(between.Length);
            old.AddRange(between.AsSpan(0, first.Index - low));
            old.AddRange(first.Old);
            old.AddRange(between.AsSpan(end - low));
            var made = new List<Block>(between.Length);
            made.AddRange(between.AsSpan(0, next.Index - low));
            made.AddRange(next.New);
            made.AddRange(between.AsSpan(nextEnd - low));
            return new Edit(low, [.. old], [.. made], first.Before, next.After);
        }
    }
}
