using System.Numerics;
using XylemUI.Text;
using XylemUI.Text.Unicode;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The field that edits a document (design §13.1, "書式のある文字を編集する欄").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a field that edits a document where it shows it (design §13.1, "書式のある文字を編集する欄"): the blocks at the top of the
    /// document's tree in a virtualized list keyed by their <see cref="Block.Id"/>, as the document's view has them, so that only the
    /// blocks that show are made, and the block that holds the caret, which stays made while it is scrolled away. Paragraphs and
    /// headings take what is typed, the input method's text among it, which is not written to the document until it is committed;
    /// Enter splits the block, and calls <see cref="RichTextFieldOptions.OnSubmit"/> in its place when there is one; Shift+Enter breaks
    /// the line in the block. The caret and the selection are drawn over the blocks that are made. The field edits the document itself:
    /// a change the app makes moves the selection to the block of the same identity and forgets the undo. The first time the field
    /// takes the focus, the caret goes to the document's end; after that, it comes back where it was.
    /// </summary>
    /// <remarks>
    /// The field has no background, border, or height of its own. It is as high as its blocks, up to the app's
    /// <see cref="ElementExtensions.MaxHeight(Element, float)"/>, above which the blocks scroll in it.
    /// </remarks>
    /// <param name="document">The document.</param>
    /// <param name="options">What the field does beyond holding the document; <see langword="null"/> for the defaults.</param>
    /// <returns>The field.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element RichTextField(Document document, RichTextFieldOptions? options = null) =>
        RichTextField(document, options ?? new RichTextFieldOptions(), null);

    /// <summary>
    /// Makes a field that edits a document, with the list's state, which the tests read, the look of its blocks, and whether it makes
    /// every block, which the scene that measures the field compares with the virtualized list (design §13.1, "確かめ方").
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="options">What the field does beyond holding the document.</param>
    /// <param name="state">The list's state; <see langword="null"/> for a new one.</param>
    /// <param name="look">The look of the blocks; <see langword="null"/> for <see cref="DocumentLook.Plain"/>.</param>
    /// <param name="everyBlock">Whether every block is made, in a plain list in the place of the virtualized one.</param>
    /// <returns>The field.</returns>
    [UiThreadOnly]
    internal static Element RichTextField(
        Document document,
        RichTextFieldOptions options,
        VirtualListState? state,
        DocumentLook? look = null,
        bool everyBlock = false
    )
    {
        UiThread.VerifyAccess();
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        RequireScope(nameof(RichTextField));
        return new RichTextFieldState(document, options, state ?? new VirtualListState(), look ?? DocumentLook.Plain, everyBlock).Build();
    }

    // One field that edits a document: its editor, the blocks it has made, and what the input method knows of the caret's block.
    // It hears of a change others make before it, to commit the input method's text first (IDocumentEditor).
    private sealed partial class RichTextFieldState : IDocumentEditor, IDisposable
    {
        // The keys of the rows' shapes: a paragraph, and a heading of each level; a block of another kind is its own key, so that
        // each of its changes makes it again.
        private static readonly object ParagraphShape = new();
        private static readonly object[] HeadingShapes = [new(), new(), new(), new(), new(), new()];

        private readonly Document _document;
        private readonly RichTextFieldOptions _options;
        private readonly VirtualListState _list;
        private readonly DocumentEditor _editor;
        private readonly DocumentParts _parts;
        private readonly bool _everyBlock;

        // The made blocks that are rows, by their identity.
        private readonly Dictionary<BlockId, BlockRow> _rows = [];

        // The block that holds the caret, whose row stays made (design §13.1, "書式のある文字を編集する欄", the maker's choice A).
        private readonly Signal<BlockId> _caretBlock = Signal.Create(default(BlockId));

        private UiTree _tree = null!;
        private NodeHandle _field;
        private NodeHandle _scroller;
        private NodeHandle _placeholder;

        // The block the input method is given (design §13.1, "IME", "見せる範囲"): the first block of the selection, where the text
        // a composition replaces it with goes; and the client that gives it, made again when the block changes, so that the input
        // method takes the new block in one attach.
        private BlockId _inputBlock;
        private BlockInput? _input;

        // What the input method knows of its block: its text and its selection, and where its text was on the screen. A change it made
        // itself is not told back.
        private string _known = string.Empty;
        private TextSelection _knownSelection;
        private Vector2 _knownOrigin = new(float.NaN);
        private bool _fromInputMethod;
        private bool _layoutOwed;

        // The caret in the text being composed, from its start, and the clauses of that text with their looks.
        private int _composeCursor;
        private ImeAttributeRun[] _clauses = [];
        private SpanStyle[] _clauseLooks = [];
        private int _clauseCount;

        // Whether the caret is to be brought into view when it is drawn next; the x a move up or down keeps.
        private bool _revealOwed;
        private float? _preferredX;

        private bool _dragging;
        private DocumentPosition _dragAnchor;

        // The rule a drag started on, which the selection keeps whole, from its side away from the pointer.
        private BlockId? _dragRule;
        private Signal<int>? _canEpoch;

        // Whether the field has had the focus, after which the caret comes back where it was (design §13.1, "初めのキャレット").
        private bool _entered;

        // The width of a space at the end of a selected block, from the last block that had a shaped text (design §13.1, "選択の見た目").
        private float _spaceWidth = float.NaN;

        public RichTextFieldState(Document document, RichTextFieldOptions options, VirtualListState list, DocumentLook look, bool everyBlock)
        {
            _document = document;
            _options = options;
            _list = list;
            _everyBlock = everyBlock;

            // Before the editor, so that a change of the app's asks the input method to commit its text before the editor writes it.
            document.AddEditor(this);
            _editor = new DocumentEditor(document);
            _parts = new DocumentParts(look, null);
        }

        private bool Focused => _tree.Nodes.IsAlive(_field) && (_tree.Nodes.GetRef(_field).Pseudo & PseudoState.Focused) != 0;

        private float CaretWidth => Math.Max(1, _tree.TextEditing.CaretWidth);

        public Element Build()
        {
            // The blocks scroll in a box of their own, which takes no other child; the field around it takes the focus and the keys.
            // It grows with its blocks, and shrinks to the field's MaxHeight (design §13.1, "欄の高さ").
            // The plain list of the comparison is a column, which has a gap between its rows as the virtualized list has; it makes its
            // rows as it is built, and a row sets the styles of its layers in the tree, so the tree is known first.
            Element scroller = (_everyBlock ? Column() : Box()).Overflow(XylemUI.Overflow.Visible, XylemUI.Overflow.Scroll);
            _tree = scroller.Tree!;
            scroller = _everyBlock
                ? scroller.For(_document.TopBlocks, MakeRow).ScrollState(_list.Scroll)
                : scroller.VirtualFor(_document.TopBlocks, MakeRow, _list);
            scroller = scroller.Gap(_parts.Look.BlockGap);
            _scroller = scroller.Node;
            _tree.SetStyle(_scroller, _tree.WrittenStyleOf(_scroller) with { FlexGrow = 1, FlexShrink = 1, MinHeight = Length.Px(0) });
            Element field = _options.Placeholder is { } placeholder ? Column(scroller, PlaceholderOf(placeholder)) : Column(scroller);
            _field = field.Node;
            _tree.SetUnselectable(_field);
            _ = field
                .Focusable()
                .Cursor(CursorKind.IBeam)
                .PartKeyContext(
                    PrimitiveKeyBindings.TextFieldContext
                        + " "
                        + PrimitiveKeyBindings.MultilineContext
                        + " "
                        + PrimitiveKeyBindings.RichTextFieldContext
                )
                .On(KeyEventKind.Down, EventPhase.Bubble, KeyDown)
                .OnActionsOf<TextAction>(Act, Can)
                .OnTextInput(EventPhase.Bubble, TextInput)
                .On(PointerEventKind.Down, EventPhase.Bubble, PointerDown)
                .On(PointerEventKind.Move, EventPhase.Bubble, PointerMove)
                .On(PointerEventKind.Up, EventPhase.Bubble, PointerUp)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, PointerCancel)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut);

            // The field is an edit of many lines to assistive technology, with the blocks it made as its children in the roles the
            // document's view gives them. The code field's rule of the text given whole up to 100,000 characters is the seventh part's,
            // after the check with NVDA in CI (design §13.1, "a11y", "読み上げる範囲").
            AccessibilityInfo edit = Roles.MultilineEdit;
            if (_options.ReadOnly)
            {
                edit = edit with { PartStates = edit.PartStates | AccessibilityStates.ReadOnly };
            }

            if (_options.Placeholder is { } hint)
            {
                edit = edit with { Placeholder = hint };
            }

            _tree.SetPartAccessibility(_field, edit);
            _document.Changed += DocumentChanged;
            Scope.OnCleanup(Dispose);
            if (FieldContext.Current.Use() is { CanAttach: true } around)
            {
                around.Attach(field);
            }

            Update(reveal: false);
            return field;
        }

        // The placeholder: over the field's box at half the opacity, while the document is one empty paragraph and nothing is composed
        // (design §13.1, "案内の文字").
        private Element PlaceholderOf(string text)
        {
            Element shown = Elements.Text(text).TextTrimming(TextTrimming.None).Opacity(0.5f).HitTestVisible(false);
            _placeholder = shown.Node;
            _tree.SetStyle(_placeholder, Layer() with { Hidden = !IsEmpty() });
            return shown;
        }

        // An absolute layer over its parent's padding box.
        private static LayoutStyle Layer() =>
            new()
            {
                Position = Position.Absolute,
                Inset = new EdgeInsets<LengthPercentageAuto>(
                    LengthPercentageAuto.Px(0),
                    LengthPercentageAuto.Px(0),
                    LengthPercentageAuto.Px(0),
                    LengthPercentageAuto.Px(0)
                ),
            };

        // Whether the document is one empty paragraph, with nothing composed in it.
        private bool IsEmpty()
        {
            ListSignal<Block, BlockId> blocks = _document.TopBlocks;
            return _editor.Composition is null && blocks.Count == 1 && blocks[0] is ParagraphBlock { Text.Text.Length: 0 };
        }

        // A row of the list: the block, kept while it holds the caret, made again when its kind or its level changes; a paragraph or a
        // heading writes its new text into the same leaf.
        private Element MakeRow(IReadOnlySignal<Block> item)
        {
            BlockId id = item.Get().Id;
            var row = new BlockRow(id);
            _rows[id] = row;
            Scope.OnCleanup(() =>
            {
                row.Blink?.Stop();
                if (_rows.TryGetValue(id, out BlockRow? now) && now == row)
                {
                    _ = _rows.Remove(id);
                }
            });
            Element made = Column()
                .For(Computed.Create<IReadOnlyList<Block>>(() => [item.Get()]), ShapeOf, block => MakeBlock(block, row))
                .Accessible(DocumentBlocks.NoNode);
            if (!_everyBlock)
            {
                made = made.KeepAlive(Computed.Create(() => _caretBlock.Get() == id));
            }

            row.Node = made.Node;
            return made;
        }

        private static object ShapeOf(Block block) =>
            block switch
            {
                ParagraphBlock => ParagraphShape,
                HeadingBlock heading => HeadingShapes[heading.Level - 1],
                _ => block,
            };

        // A block's node: a paragraph or a heading as its text with the caret's layer over it, a rule as the look's with the layer
        // over it, another kind as the document's view makes it, which the field does not edit in this part (design §13.1,
        // "実装の分け方", the third part).
        private Element MakeBlock(IReadOnlySignal<Block> block, BlockRow row)
        {
            Block first = block.Get();
            if (first is RuleBlock)
            {
                Element layer = Box().Draw((context, bounds) => DrawRule(context, bounds, row)).HitTestVisible(false);
                _tree.SetStyle(layer.Node, Layer());
                (row.Leaf, row.Caret, row.Text, row.IsRule) = (default, layer.Node, null, true);
                NodeHandle made = layer.Node;
                Scope.OnCleanup(() =>
                {
                    if (row.Caret == made)
                    {
                        (row.Caret, row.IsRule) = (default, false);
                    }
                });
                return Column(DocumentBlocks.Make(first, _parts), layer).Accessible(DocumentBlocks.NoNode);
            }

            if (first is not (ParagraphBlock or HeadingBlock))
            {
                return DocumentBlocks.Make(first, _parts);
            }

            SpanStyle outer = first is HeadingBlock heading ? _parts.Look.Heading(heading.Level) : default;
            Element text = Elements.Text((ref NodeTextWriter writer) => Write(ref writer, block, row, outer)).TextTrimming(TextTrimming.None);
            Element caret = Box().Draw((context, bounds) => DrawCaret(context, bounds, row)).HitTestVisible(false);
            _tree.SetStyle(caret.Node, Layer());
            (row.Leaf, row.Caret, row.IsRule) = (text.Node, caret.Node, false);
            NodeHandle leaf = text.Node;
            Scope.OnCleanup(() =>
            {
                if (row.Leaf == leaf)
                {
                    (row.Leaf, row.Caret) = (default, default);
                }
            });
            PaintSelection(row);
            AccessibilityInfo info = first is HeadingBlock { Level: var level } ? DocumentBlocks.HeadingInfo(level) : DocumentBlocks.ParagraphInfo;
            return Column(text, caret).Accessible(info);
        }

        // The text of a block, and the text being composed in it at its place, each clause in its look over the format the commit will
        // write it in (design §13.1, "描き直し"); then the leaf's selection, whose positions the write may have moved.
        private void Write(ref NodeTextWriter writer, IReadOnlySignal<Block> block, BlockRow row, SpanStyle outer)
        {
            _ = row.Version.Get();
            if (DocumentEditor.TextOf(block.Get()) is not { } text)
            {
                return;
            }

            row.Text = text;
            DocumentLook look = _parts.Look;
            int length = text.Text.Length;
            using (writer.Style(outer))
            {
                if (ComposingIn(row.Id) is not { } composing)
                {
                    DocumentBlocks.WriteRuns(ref writer, text, look, null, outer, 0, length);
                }
                else
                {
                    int at = Math.Clamp(_editor.CompositionStart.Offset, 0, length);
                    DocumentBlocks.WriteRuns(ref writer, text, look, null, outer, 0, at);
                    InlineFormat format = InlineEdits.Continued(text, at);
                    using (writer.Style(DocumentBlocks.RunStyle(new InlineRun(0, 1, format.Marks, null, null, format.Style), look, outer)))
                    {
                        WriteComposition(ref writer, composing);
                    }

                    DocumentBlocks.WriteRuns(ref writer, text, look, null, outer, at, length);
                }
            }

            if (!row.Leaf.IsNone)
            {
                PaintSelection(row);
            }
        }

        private void WriteComposition(ref NodeTextWriter writer, string composing)
        {
            int at = 0;
            for (int i = 0; i < _clauseCount; i++)
            {
                int start = Math.Clamp(_clauses[i].Start, at, composing.Length);
                int end = Math.Clamp(_clauses[i].End, start, composing.Length);
                writer.Write(composing.AsSpan(at, start - at));
                using (writer.Style(_clauseLooks[i]))
                {
                    writer.Write(composing.AsSpan(start, end - start));
                }

                at = end;
            }

            writer.Write(composing.AsSpan(at));
        }

        // The text being composed in a block; null when none is there.
        private string? ComposingIn(BlockId id) => _editor.Composition is { } composing && _editor.CompositionStart.Block == id ? composing : null;

        // A position of a block's text as one of the text its leaf shows: an image is its alternative text there, and the text being
        // composed comes at its place.
        private int ToShown(BlockRow row, int offset)
        {
            InlineText? text = row.Text;
            if (text is null)
            {
                return 0;
            }

            offset = Math.Clamp(offset, 0, text.Text.Length);
            int shown = offset;
            IReadOnlyList<InlineRun> runs = text.Runs;
            for (int i = 0; i < runs.Count && runs[i].Start < offset; i++)
            {
                if (runs[i].Image is { } image)
                {
                    shown += image.Alternative.Length - 1;
                }
            }

            if (ComposingIn(row.Id) is { } composing && offset > _editor.CompositionStart.Offset)
            {
                shown += composing.Length;
            }

            return shown;
        }

        // A position of a leaf's text as one of the input method's text of the block (the block's text with the text being composed at
        // its place): a position in an image's alternative text is the image's start.
        private int FromShown(BlockRow row, int shown)
        {
            InlineText? text = row.Text;
            if (text is null)
            {
                return 0;
            }

            int composed = ComposingIn(row.Id)?.Length ?? 0;
            int at = composed > 0 ? ToShown(row, _editor.CompositionStart.Offset) : int.MaxValue;
            if (shown > at)
            {
                int inside = shown - at;
                return inside <= composed ? _editor.CompositionStart.Offset + inside : FromImages(text, shown - composed) + composed;
            }

            return FromImages(text, shown);
        }

        private static int FromImages(InlineText text, int shown)
        {
            int moved = 0;
            IReadOnlyList<InlineRun> runs = text.Runs;
            for (int i = 0; i < runs.Count; i++)
            {
                if (runs[i].Image is not { } image)
                {
                    continue;
                }

                int start = runs[i].Start + moved;
                if (shown <= start)
                {
                    break;
                }

                if (shown < start + image.Alternative.Length)
                {
                    return runs[i].Start;
                }

                moved += image.Alternative.Length - 1;
            }

            return Math.Clamp(shown - moved, 0, text.Text.Length);
        }

        // The selection a leaf draws: the part of the field's selection in its block while the field has the focus (design §4.9,
        // "Drawing the selection"). A block inside the selection has all its text selected; the end of a block the selection goes
        // past, an empty one's included, is drawn by the caret's layer (design §13.1, "選択の見た目"), which draws again.
        private void PaintSelection(BlockRow row)
        {
            Invalidate(row.Caret);
            if (row.Leaf.IsNone || !_tree.Nodes.IsAlive(row.Leaf))
            {
                return;
            }

            (int from, int to) = Focused ? RangeIn(row) : (0, 0);
            _tree.SetTextSelection(row.Leaf, ToShown(row, from), ToShown(row, to), null, null);
        }

        private void PaintSelections()
        {
            foreach (BlockRow row in _rows.Values)
            {
                PaintSelection(row);
            }
        }

        // The part of the selection in a block at the top, in its text's positions; none when it holds none.
        private (int From, int To) RangeIn(BlockRow row)
        {
            DocumentSelection selection = _editor.Selection;
            if (selection.Anchor == selection.Focus || row.Text is not { } text)
            {
                return (0, 0);
            }

            (DocumentPosition start, DocumentPosition end) = _editor.Ordered();
            int index = TopIndex(row.Id);
            int first = TopIndex(start.Block);
            int last = TopIndex(end.Block);
            if (index < first || index > last)
            {
                return (0, 0);
            }

            int from = start.Block == row.Id ? start.Offset : 0;
            int to = end.Block == row.Id ? end.Offset : text.Text.Length;
            return to > from ? (from, to) : (0, 0);
        }

        // Whether the selection goes on past the end of a block at the top: the block is in it, and is not its last.
        private bool SelectedPast(BlockId id)
        {
            DocumentSelection selection = _editor.Selection;
            if (selection.Anchor == selection.Focus)
            {
                return false;
            }

            (DocumentPosition start, DocumentPosition end) = _editor.Ordered();
            int index = TopIndex(id);
            int first = TopIndex(start.Block);
            int last = TopIndex(end.Block);
            return index >= first && index < last;
        }

        // The index of the block at the top that holds a block, or is it; -1 for a block the document does not hold.
        private int TopIndex(BlockId id) => _document.TryGetBlock(id, out _) ? _document.TopBlocks.IndexOf(_document.TopOf(id)) : -1;

        // The caret, over its block's text: while the field has the focus, the selection is collapsed, and the blink shows it. It is
        // brought into view here when a key or an edit moved it to a block that was not laid out before.
        private void DrawCaret(DrawingContext context, Rect bounds, BlockRow row)
        {
            if (row.Id == _inputBlock)
            {
                TellLayout(row);
            }

            if (row.Leaf.IsNone || !_tree.Nodes.IsAlive(row.Leaf))
            {
                return;
            }

            // The end of a block the selection goes past: a space's width, as an empty paragraph's too (design §13.1, "選択の見た目").
            DocumentSelection selection = _editor.Selection;
            if (Focused && SelectedPast(row.Id) && EndRect(row, out Rect end))
            {
                Vector2 at = LeafOrigin(row);
                context.FillRect(
                    bounds.X + at.X + end.X,
                    bounds.Y + at.Y + end.Y,
                    SpaceWidth(row, end.Height),
                    end.Height,
                    _tree.TextEditing.SelectionBackground
                );
            }

            // A read-only field shows no caret (design §13.1, "読むだけの欄").
            if (
                _options.ReadOnly
                || !Focused
                || selection.Anchor != selection.Focus
                || selection.Focus.Block != row.Id
                || !CaretRect(row, out Rect caret)
            )
            {
                return;
            }

            Vector2 origin = LeafOrigin(row);
            if (_revealOwed)
            {
                _revealOwed = false;
                RevealBox(WindowOrigin(_tree, row.Caret) + origin + new Vector2(caret.X, caret.Y), caret.Height);
            }

            if (row.Blink?.Shown != false)
            {
                context.FillLine(
                    bounds.X + origin.X + caret.X,
                    bounds.Y + origin.Y + caret.Y,
                    CaretWidth,
                    caret.Height,
                    LineAxis.Width,
                    ForegroundOf(_tree, _field)
                );
            }
        }

        // The caret's box in its leaf's content; an empty text's caret is where the line the measurement gave it starts.
        private bool CaretRect(BlockRow row, out Rect caret)
        {
            TextLeaf leaf = _tree.Nodes.GetRef(row.Leaf).Text!;
            if (leaf.LineBreaks is { Committed: >= 0 })
            {
                caret = TextCaret.CaretGeometry(leaf, Math.Min(CaretShown(row), leaf.Length), Affinity.Downstream).Rect;
                return true;
            }

            if (leaf.Length > 0 || leaf.Shaped is not { Valid: true })
            {
                caret = default;
                return false;
            }

            caret = new Rect(leaf.LineLeft(0), 0, 0, LayoutEngine.EmptyTextLine(leaf).Height);
            return true;
        }

        // The box of the end of a block's text, where its last line ends; an empty text's line.
        private bool EndRect(BlockRow row, out Rect end)
        {
            TextLeaf leaf = _tree.Nodes.GetRef(row.Leaf).Text!;
            if (leaf.LineBreaks is { Committed: >= 0 })
            {
                end = TextCaret.CaretGeometry(leaf, leaf.Length, Affinity.Upstream).Rect;
                return true;
            }

            if (leaf.Length > 0 || leaf.Shaped is not { Valid: true })
            {
                end = default;
                return false;
            }

            end = new Rect(leaf.LineLeft(0), 0, 0, LayoutEngine.EmptyTextLine(leaf).Height);
            return true;
        }

        // The width of a space in the font of the end of a block's text; of the last text measured for an empty one, or a quarter of
        // its line before any.
        private float SpaceWidth(BlockRow row, float line)
        {
            TextLeaf leaf = _tree.Nodes.GetRef(row.Leaf).Text!;
            if (_tree.Text is { } text && leaf.Shaped?.Result is { Runs.Length: > 0 } result)
            {
                _spaceWidth = text.TrimGlyphs.Space(result, result.Runs.Length - 1).Advance;
            }

            return float.IsNaN(_spaceWidth) ? line / 4 : _spaceWidth;
        }

        // A rule's layer: its box in the selection's color at half its strength while the selection holds the rule (decided by the
        // owner, Issue #2026 comment 8300829775; design §13.1, "選んだ区切り線"), and the caret at its left for the position before it and
        // at its right for the one after, as high as its box.
        private void DrawRule(DrawingContext context, Rect bounds, BlockRow row)
        {
            if (!Focused)
            {
                return;
            }

            DocumentSelection selection = _editor.Selection;
            if (selection.Anchor != selection.Focus)
            {
                (DocumentPosition start, DocumentPosition end) = _editor.Ordered();
                int index = TopIndex(row.Id);
                bool from = TopIndex(start.Block) < index || (start.Block == row.Id && start.Offset == 0);
                bool to = TopIndex(end.Block) > index || (end.Block == row.Id && end.Offset == 1);
                if (from && to)
                {
                    Color color = _tree.TextEditing.SelectionBackground;
                    context.FillRect(bounds.X, bounds.Y, bounds.Width, bounds.Height, color with { A = (byte)(color.A / 2) });
                }

                return;
            }

            if (_options.ReadOnly || selection.Focus.Block != row.Id || row.Blink?.Shown == false)
            {
                return;
            }

            if (_revealOwed)
            {
                _revealOwed = false;
                RevealBox(WindowOrigin(_tree, row.Caret), bounds.Height);
            }

            float x = selection.Focus.Offset == 0 ? bounds.X : bounds.X + bounds.Width - CaretWidth;
            context.FillLine(x, bounds.Y, CaretWidth, bounds.Height, LineAxis.Width, ForegroundOf(_tree, _field));
        }

        // Where the caret is in the text a row's leaf shows: in the text being composed, where the input method puts it.
        private int CaretShown(BlockRow row)
        {
            DocumentPosition focus = _editor.Selection.Focus;
            return ComposingIn(row.Id) is not null ? ToShown(row, _editor.CompositionStart.Offset) + _composeCursor : ToShown(row, focus.Offset);
        }

        // The leaf's content box from its caret's layer, which is over the box that holds the leaf.
        private Vector2 LeafOrigin(BlockRow row)
        {
            Rect leaf = _tree.Nodes.GetRef(row.Leaf).Layout.Rect;
            Rect layer = _tree.Nodes.GetRef(row.Caret).Layout.Rect;
            Edges inner = _tree.Nodes.GetRef(row.Leaf).Text!.PaddingBorder;
            return new Vector2(leaf.X - layer.X + inner.Left, leaf.Y - layer.Y + inner.Top);
        }

        // Whether a row of text is laid out: in the list's range, or kept there, and not only kept alive outside it; every row of a
        // field that makes every block.
        private bool LaysOut(BlockRow row) =>
            !row.Leaf.IsNone
            && _tree.Nodes.IsAlive(row.Leaf)
            && (_everyBlock || (_list.Host is { } host && host.LaysOut(row.Node, out _)))
            && _tree.Nodes.GetRef(row.Leaf).Text is { Shaped.Valid: true };

        // Scrolls the blocks by the least that shows a box of the window's height at a point, as a text field shows its caret.
        private void RevealBox(Vector2 point, float height)
        {
            ScrollState scroll = _list.Scroll;
            Rect box = _tree.Nodes.GetRef(_scroller).Layout.Rect;
            float top = WindowOrigin(_tree, _scroller).Y + _tree.Nodes.GetRef(_scroller).Layout.Border.Top;
            float viewport = scroll.ViewportValue.Height > 0 ? scroll.ViewportValue.Height : box.Height;
            float y = point.Y - top;
            Vector2 offset = scroll.OffsetValue;
            float next =
                y < 0 ? offset.Y + y
                : y + height > viewport ? offset.Y + y + height - viewport
                : offset.Y;
            if (next != offset.Y)
            {
                scroll.ScrollTo(new Vector2(offset.X, next));
            }
        }

        // Brings the caret into view after a key or an edit: in a block laid out, by the least scroll; in one that is not, by the list's
        // scroll to the block, and the caret's layer scrolls to the caret when it draws.
        private void Reveal()
        {
            _revealOwed = true;
            BlockId id = _editor.Selection.Focus.Block;
            if (!_document.TryGetBlock(id, out _))
            {
                return;
            }

            LayoutEngine.RunLayoutPass(_tree);
            if (_rows.TryGetValue(id, out BlockRow? row) && LaysOut(row) && CaretRect(row, out Rect caret))
            {
                _revealOwed = false;
                RevealBox(WindowOrigin(_tree, row.Caret) + LeafOrigin(row) + new Vector2(caret.X, caret.Y), caret.Height);
            }
            else if (!_everyBlock && TopIndex(id) is int index and >= 0)
            {
                _list.ScrollToIndex(index);
            }
        }

        // After each change of the document, by the field or another: the rows' selections, the placeholder, and the input method
        // follow it.
        private void DocumentChanged(DocumentChange change) => Update(reveal: false);

        // After an edit or a move: the caret's block is kept, the input method is given the selection's first block and told what
        // changed without it, the selections are painted again, and the caret shows and blinks again.
        private void Update(bool reveal)
        {
            if (_canEpoch is { } epoch)
            {
                epoch.Set(epoch.Peek() + 1);
            }

            DocumentSelection selection = _editor.Selection;
            BlockId caret = selection.Focus.Block;
            BlockId old = _caretBlock.Peek();
            if (old != caret)
            {
                if (_rows.TryGetValue(old, out BlockRow? left))
                {
                    left.Blink?.Stop();
                    Invalidate(left.Caret);
                }

                _caretBlock.Set(caret);
            }

            TellInputMethod(_editor.Ordered().Start.Block);
            PaintSelections();
            if (!_placeholder.IsNone && _tree.Nodes.IsAlive(_placeholder))
            {
                bool hidden = !IsEmpty();
                if (_tree.WrittenStyleOf(_placeholder).Hidden != hidden)
                {
                    _tree.SetStyle(_placeholder, _tree.WrittenStyleOf(_placeholder) with { Hidden = hidden });
                }
            }

            if (_rows.TryGetValue(caret, out BlockRow? row) && !row.Caret.IsNone)
            {
                (row.Blink ??= new CaretTimer(_tree, row.Caret)).Restart(Focused && !_options.ReadOnly);
            }

            if (reveal)
            {
                Reveal();
            }
        }

        private void Invalidate(NodeHandle node)
        {
            if (!node.IsNone && _tree.Nodes.IsAlive(node))
            {
                Invalidation.Invalidate(_tree, node, ChangeKind.Color);
            }
        }

        // Gives the input method the block, in one attach when it is another (design §13.1, "IME", "見せる範囲"), or tells it what
        // changed in it without it (design §4.7, "What the app tells the OS").
        private void TellInputMethod(BlockId block)
        {
            if (block != _inputBlock && !_fromInputMethod)
            {
                _inputBlock = block;
                _input = new BlockInput(this, block);
                _known = InputText();
                _knownSelection = InputSelection();
                _knownOrigin = new Vector2(float.NaN);
                _tree.SetTextInputClient(_field, _input);
                return;
            }

            string now = InputText();
            TextSelection selection = InputSelection();
            if (!_fromInputMethod && Focused && _tree.WindowOfPart(_field).TextInput is { } platform)
            {
                if (!string.Equals(now, _known, StringComparison.Ordinal))
                {
                    EditSpan change = EditSpan.Of(_known, now, int.MaxValue, int.MaxValue);
                    platform.TextChanged(change.Start, change.BeforeEnd, change.AfterEnd);
                }

                if (selection != _knownSelection)
                {
                    platform.SelectionChanged();
                }
            }

            if (!_fromInputMethod)
            {
                _known = now;
                _knownSelection = selection;
            }
        }

        // Tells the input method that its block's text moved on the screen, or that the layout it asked for is there (design §4.7).
        private void TellLayout(BlockRow row)
        {
            if (!Focused || _tree.WindowOfPart(_field).TextInput is not { } platform || row.Leaf.IsNone)
            {
                _knownOrigin = new Vector2(float.NaN);
                return;
            }

            Vector2 origin = WindowOrigin(_tree, row.Leaf);
            if (origin != _knownOrigin || _layoutOwed)
            {
                bool told = !float.IsNaN(_knownOrigin.X) || _layoutOwed;
                _knownOrigin = origin;
                _layoutOwed = false;
                if (told)
                {
                    platform.LayoutChanged();
                }
            }
        }

        private void FocusIn(in FocusEvent e)
        {
            if (e.TargetNode != _field)
            {
                return;
            }

            // The first focus puts the caret at the document's end; after it, the caret stays where it was (design §13.1,
            // "初めのキャレット"). A press that gave the focus has put the caret where it pressed. The window becoming active again is
            // no entry: the field stays where the user left it.
            if (!_entered)
            {
                _entered = true;
                if (_document.TopBlocks.Count > 0)
                {
                    _ = _editor.Select(new DocumentSelection(_editor.End, _editor.End));
                }
            }

            Update(reveal: !e.IsWindowReturn && _tree.WindowOfPart(_field).Focus.LastInputWasKeyboard);
        }

        private void FocusOut(in FocusEvent e)
        {
            if (e.TargetNode != _field)
            {
                return;
            }

            // A composition the input method left when the focus moved away is committed (design §4.7); a window that stops being
            // active keeps it. The selection stays, not drawn.
            if (_editor.Composition is not null && _tree.WindowOfPart(_field).Focus.Focused != _field)
            {
                EndComposition();
            }

            _dragging = false;
            if (_rows.TryGetValue(_caretBlock.Peek(), out BlockRow? row))
            {
                row.Blink?.Stop();
                Invalidate(row.Caret);
            }

            PaintSelections();
        }

        private void TextInput(in TextInputEvent e)
        {
            if (e.TargetNode != _field || _options.ReadOnly)
            {
                return;
            }

            e.StopPropagation();
            if (_editor.Composition is null)
            {
                _ = Edit(_editor.Insert(e.Text, e.Timestamp));
            }
        }

        private void KeyDown(in KeyEvent e)
        {
            if (e.TargetNode == _field && !e.PrefersCharacter && _editor.Composition is not null)
            {
                // The keys while composing are the input method's, not the field's commands (design §4.7): the Enter that commits
                // its text does not send (design §13.1, "チャットの送信").
                e.StopPropagation();
            }
        }

        private void Act(in ActionEvent<TextAction> e)
        {
            if (e.TargetNode != _field || _editor.Composition is not null || !Run(e.Action, Now()))
            {
                e.Propagate();
            }
        }

        // Whether the field can take an action now, for a menu item to show itself enabled with. Copying and pasting are the fifth
        // part's (design §13.1, "実装の分け方"), and moving by a page is not done yet.
        private bool Can(TextAction action)
        {
            _ = (_canEpoch ??= Signal.Create(0)).Get();
            bool writable = !_options.ReadOnly;
            return action.Command switch
            {
                TextCommand.Cut or TextCommand.Copy or TextCommand.Paste or TextCommand.Page => false,
                TextCommand.Undo => writable && _editor.CanUndo,
                TextCommand.Redo => writable && _editor.CanRedo,
                TextCommand.Delete or TextCommand.DeleteWord or TextCommand.Newline or TextCommand.SplitBlock => writable,
                TextCommand.Submit => writable && Sends(action),
                _ => true,
            };
        }

        // The commands of design §4.9's table that the field takes. Returns whether the field did the action, which handles it.
        private bool Run(TextAction action, TimeSpan now)
        {
            bool forward = action.Forward;
            bool select = action.Select;
            DocumentSelection selection = _editor.Selection;
            bool writable = !_options.ReadOnly;
            switch (action.Command)
            {
                case TextCommand.Character:
                    if (!select && selection.Anchor != selection.Focus)
                    {
                        (DocumentPosition start, DocumentPosition end) = _editor.Ordered();
                        return Move(forward ? end : start, extend: false);
                    }

                    return Move(Character(selection.Focus, forward), select);
                case TextCommand.Word:
                    return Move(Word(selection.Focus, forward), select);
                case TextCommand.Line:
                    return Move(LineEdge(selection.Focus, forward), select);
                case TextCommand.Document:
                    return Move(forward ? _editor.End : _editor.Start, select);
                case TextCommand.Vertical:
                    return Move(Vertical(selection.Focus, forward), select, keepX: true);
                case TextCommand.Paragraph:
                    return Move(Paragraph(selection.Focus, forward), select);
                case TextCommand.Delete:
                    return writable && Edit(_editor.Delete(forward, now));
                case TextCommand.DeleteWord:
                    return writable && Edit(DeleteWord(forward, now));
                case TextCommand.SelectAll:
                    if (_document.TopBlocks.Count > 0)
                    {
                        _ = _editor.Select(new DocumentSelection(_editor.Start, _editor.End));
                    }

                    _preferredX = null;
                    Update(reveal: false);
                    return true;
                case TextCommand.Undo:
                    return writable && Edit(_editor.Undo());
                case TextCommand.Redo:
                    return writable && Edit(_editor.Redo());
                case TextCommand.Newline:
                    return writable && Edit(_editor.InsertLineBreak(now));
                case TextCommand.Submit:
                    if (!writable || !Sends(action))
                    {
                        return false;
                    }

                    _options.OnSubmit!();
                    return true;
                case TextCommand.SplitBlock:
                    return writable && Edit(_editor.Split(now));
                default:
                    return false;
            }
        }

        // Whether a Submit sends (design §13.1, "チャットの送信"): with an OnSubmit, from Control+Enter, and from Enter where the field
        // does not split with it. A Submit the field does not take goes on to the split of the row before it.
        private bool Sends(TextAction action) =>
            _options.OnSubmit is not null && (!_options.SubmitWithModifier || action is TextActions.Submit { WithModifier: true });

        private bool Edit(bool changed)
        {
            if (changed)
            {
                _preferredX = null;
            }

            Update(reveal: true);
            return true;
        }

        private bool Move(DocumentPosition to, bool extend, bool keepX = false)
        {
            if (!keepX)
            {
                _preferredX = null;
            }

            // A document of no blocks has no position to go to.
            if (_document.TopBlocks.Count > 0)
            {
                DocumentPosition anchor = extend ? _editor.Selection.Anchor : to;
                _ = _editor.Select(new DocumentSelection(anchor, to));
            }

            Update(reveal: true);
            return true;
        }

        // The position one character before or after another: in its block, by cluster; past its ends, the nearest end of the block
        // before or after it, a rule's two positions one at a time (design §13.1, "区切りの線を越える矢印"). Lists, quotes, code, and
        // tables are passed over until the third part edits them.
        private DocumentPosition Character(DocumentPosition at, bool forward)
        {
            if (InRule(at, forward) is { } inRule)
            {
                return inRule;
            }

            if (TextAt(at.Block) is { } text)
            {
                string chars = text.Text;
                if (forward && at.Offset < chars.Length)
                {
                    return at with { Offset = Graphemes.NextBoundary(chars, at.Offset) };
                }

                if (!forward && at.Offset > 0)
                {
                    return at with { Offset = Graphemes.PreviousBoundary(chars, at.Offset) };
                }
            }

            return Beside(at, forward);
        }

        private DocumentPosition Word(DocumentPosition at, bool forward)
        {
            if (InRule(at, forward) is { } inRule)
            {
                return inRule;
            }

            if (TextAt(at.Block) is { } text)
            {
                string chars = text.Text;
                if (forward && at.Offset < chars.Length)
                {
                    return at with { Offset = TextUnits.NextWord(chars, at.Offset) };
                }

                if (!forward && at.Offset > 0)
                {
                    return at with { Offset = TextUnits.PreviousWord(chars, at.Offset) };
                }
            }

            return Beside(at, forward);
        }

        // The position after a rule's first, or before its second; null for a position that is not in a rule or would leave it.
        private DocumentPosition? InRule(DocumentPosition at, bool forward) =>
            _document.TryGetBlock(at.Block, out Block? block) && block is RuleBlock && at.Offset == (forward ? 0 : 1)
                ? at with
                {
                    Offset = forward ? 1 : 0,
                }
                : null;

        // The end of the block at the top before a position's block, or the start of the one after it, of text or a rule; the
        // position itself when there is none.
        private DocumentPosition Beside(DocumentPosition at, bool forward) => Beside(at, forward, rules: true);

        // The same, over the rules where they are not stops.
        private DocumentPosition Beside(DocumentPosition at, bool forward, bool rules)
        {
            ListSignal<Block, BlockId> blocks = _document.TopBlocks;
            int index = TopIndex(at.Block);
            if (index < 0)
            {
                return at;
            }

            for (int i = forward ? index + 1 : index - 1; i >= 0 && i < blocks.Count; i += forward ? 1 : -1)
            {
                if (blocks[i] is ParagraphBlock or HeadingBlock && DocumentEditor.TextOf(blocks[i]) is { } text)
                {
                    return new DocumentPosition(blocks[i].Id, forward ? 0 : text.Text.Length);
                }

                if (rules && blocks[i] is RuleBlock)
                {
                    return new DocumentPosition(blocks[i].Id, forward ? 0 : 1);
                }
            }

            return at;
        }

        // The start of the paragraph that holds a position, or of the one before when the position is at its start; the start of the
        // paragraph after, or the document's end after the last, the builder's choice (design §13.1, "段落の移動"). Headings are
        // paragraphs here; rules are passed over.
        private DocumentPosition Paragraph(DocumentPosition at, bool forward)
        {
            if (!forward && TextAt(at.Block) is not null && at.Offset > 0)
            {
                return at with { Offset = 0 };
            }

            DocumentPosition next = Beside(at, forward, rules: false);
            if (next == at || TextAt(next.Block) is null)
            {
                return forward ? _editor.End : at;
            }

            return next with
            {
                Offset = 0,
            };
        }

        private InlineText? TextAt(BlockId id) => _document.TryGetBlock(id, out Block? block) ? DocumentEditor.TextOf(block) : null;

        // The start or the end of the line on the screen that holds a position; of its block when the block is not laid out.
        private DocumentPosition LineEdge(DocumentPosition at, bool end)
        {
            if (TextAt(at.Block) is not { } text)
            {
                return at;
            }

            if (!_rows.TryGetValue(at.Block, out BlockRow? row) || !LaysOut(row) || !LaidOut(row, out TextLeaf leaf))
            {
                return at with { Offset = end ? text.Text.Length : 0 };
            }

            CaretPosition caret = TextCaret.CaretGeometry(leaf, Math.Min(ToShown(row, at.Offset), leaf.Length), Affinity.Downstream);
            int line = TextCaret.LineAt(leaf, caret.Rect.Y + (caret.Rect.Height / 2), out _, out _);
            int shown = TextCaret.HitTestText(leaf, line, end ? float.MaxValue : float.MinValue).TextOffset;
            return at with { Offset = FromShown(row, shown) };
        }

        // The position a line up or down at the x of the first such move, in the window: in the block's lines, and past its first or
        // last line in the last or the first line of the block of text before or after it at that x (design §13.1, "上下の矢印"), over
        // the rules; at the nearest end of that block when it is not laid out.
        private DocumentPosition Vertical(DocumentPosition at, bool forward)
        {
            if (!_rows.TryGetValue(at.Block, out BlockRow? row) || !LaysOut(row) || !LaidOut(row, out TextLeaf leaf))
            {
                return Beside(at, forward, rules: false);
            }

            CaretPosition caret = TextCaret.CaretGeometry(leaf, Math.Min(ToShown(row, at.Offset), leaf.Length), Affinity.Downstream);
            Vector2 origin = ContentOrigin(row);
            float x = _preferredX ??= origin.X + caret.Rect.X;
            int line = TextCaret.LineAt(leaf, caret.Rect.Y + (caret.Rect.Height / 2), out _, out _);
            int next = forward ? line + 1 : line - 1;
            if (next >= 0 && next < TextCaret.CommittedLayout(leaf)!.Lines.Length)
            {
                return at with { Offset = FromShown(row, TextCaret.HitTestText(leaf, next, x - origin.X).TextOffset) };
            }

            DocumentPosition beside = Beside(at, forward, rules: false);
            if (beside.Block == at.Block || !_rows.TryGetValue(beside.Block, out BlockRow? other) || !LaysOut(other))
            {
                return beside;
            }

            if (!LaidOut(other, out TextLeaf otherLeaf))
            {
                return beside with { Offset = 0 };
            }

            int edge = forward ? 0 : TextCaret.CommittedLayout(otherLeaf)!.Lines.Length - 1;
            int shown = TextCaret.HitTestText(otherLeaf, edge, x - ContentOrigin(other).X).TextOffset;
            return beside with { Offset = FromShown(other, shown) };
        }

        // Where a row's text starts in the window.
        private Vector2 ContentOrigin(BlockRow row)
        {
            Edges inner = _tree.Nodes.GetRef(row.Leaf).Text!.PaddingBorder;
            return WindowOrigin(_tree, row.Leaf) + new Vector2(inner.Left, inner.Top);
        }

        // Whether a row's leaf has its lines, and the leaf.
        private bool LaidOut(BlockRow row, out TextLeaf leaf)
        {
            leaf = _tree.Nodes.GetRef(row.Leaf).Text!;
            return TextCaret.HasLines(leaf);
        }

        // Deletes to the word's start before the caret or its end after it, in the caret's block; at the block's end, as Backspace or
        // Delete does. With a selection, the selection.
        private bool DeleteWord(bool forward, TimeSpan now)
        {
            DocumentSelection selection = _editor.Selection;
            if (selection.Anchor == selection.Focus && TextAt(selection.Focus.Block) is { } text)
            {
                DocumentPosition caret = selection.Focus;
                int to =
                    forward && caret.Offset < text.Text.Length ? TextUnits.NextWord(text.Text, caret.Offset)
                    : !forward && caret.Offset > 0 ? TextUnits.PreviousWord(text.Text, caret.Offset)
                    : caret.Offset;
                if (to != caret.Offset)
                {
                    _ = _editor.Select(new DocumentSelection(caret, caret with { Offset = to }));
                }
            }

            return _editor.Delete(forward, now);
        }

        // The rule whose box holds a point of the window up or down; null for none. A press on it selects it whole (decided by the
        // owner, Issue #2026 comment 8301344776; design §13.1, "区切り線を押した時").
        private BlockId? RuleAt(Vector2 point)
        {
            foreach (BlockRow row in _rows.Values)
            {
                if (
                    !row.IsRule
                    || row.Caret.IsNone
                    || !_tree.Nodes.IsAlive(row.Caret)
                    || !(_everyBlock || (_list.Host is { } host && host.LaysOut(row.Node, out _)))
                )
                {
                    continue;
                }

                float top = WindowOrigin(_tree, row.Caret).Y;
                if (point.Y >= top && point.Y < top + _tree.Nodes.GetRef(row.Caret).Layout.Rect.Height)
                {
                    return row.Id;
                }
            }

            return null;
        }

        // The side of a rule away from another position, which a selection from that position to it takes so that it holds the rule
        // whole (導いた: a selection that ends on a rule holds all of it, as the press on one selects it whole).
        private DocumentPosition FarSide(BlockId rule, DocumentPosition from)
        {
            int index = TopIndex(rule);
            int at = TopIndex(from.Block);
            bool before = at < index || (from.Block == rule && from.Offset == 0);
            return new DocumentPosition(rule, before ? 1 : 0);
        }

        // The position under a point of the window off the rules: in the laid out block of text nearest it up or down, at the nearest
        // character.
        private DocumentPosition? PositionAt(Vector2 point)
        {
            BlockRow? nearest = null;
            float distance = float.PositiveInfinity;
            foreach (BlockRow row in _rows.Values)
            {
                if (!LaysOut(row))
                {
                    continue;
                }

                float top = WindowOrigin(_tree, row.Leaf).Y;
                float bottom = top + _tree.Nodes.GetRef(row.Leaf).Layout.Rect.Height;
                float away =
                    point.Y < top ? top - point.Y
                    : point.Y > bottom ? point.Y - bottom
                    : 0;
                if (away < distance)
                {
                    (nearest, distance) = (row, away);
                }
            }

            if (nearest is null)
            {
                return null;
            }

            if (!LaidOut(nearest, out TextLeaf leaf))
            {
                return new DocumentPosition(nearest.Id, 0);
            }

            Edges inner = leaf.PaddingBorder;
            Vector2 local = point - WindowOrigin(_tree, nearest.Leaf) - new Vector2(inner.Left, inner.Top);
            int line = TextCaret.LineAt(leaf, local.Y, out _, out _);
            int shown = TextCaret.HitTestText(leaf, Math.Max(line, 0), local.X).TextOffset;
            return new DocumentPosition(nearest.Id, FromShown(nearest, shown));
        }

        private void PointerDown(in PointerEvent e)
        {
            if (e.Button != PointerButton.Left)
            {
                return;
            }

            // A press is an entry of its own: the caret goes where it pressed, not to the document's end.
            _entered = true;

            // The press is the field's own: a drag source around it does not start a drag from it (design §4.9, "The pointer").
            e.StopPropagation();
            CommitComposition();
            LayoutEngine.RunLayoutPass(_tree);
            Vector2 point = WindowOrigin(_tree, _field) + e.LocalPosition;
            bool extend = (e.Modifiers & KeyModifiers.Shift) != 0;
            DocumentSelection selection;
            _dragRule = null;
            if (RuleAt(point) is { } rule)
            {
                // A press selects the rule whole; with Shift, the selection goes from its anchor over the rule.
                if (extend)
                {
                    _dragAnchor = _editor.Selection.Anchor;
                    selection = new DocumentSelection(_dragAnchor, FarSide(rule, _dragAnchor));
                }
                else
                {
                    _dragRule = rule;
                    _dragAnchor = new DocumentPosition(rule, 0);
                    selection = new DocumentSelection(_dragAnchor, new DocumentPosition(rule, 1));
                }
            }
            else if (PositionAt(point) is { } position)
            {
                _dragAnchor = extend ? _editor.Selection.Anchor : position;
                selection = new DocumentSelection(_dragAnchor, position);
            }
            else
            {
                return;
            }

            _dragging = true;
            _preferredX = null;
            _ = _editor.Select(selection);
            Update(reveal: true);
        }

        private void PointerMove(in PointerEvent e)
        {
            if (!_dragging || (e.Buttons & PointerButtons.Left) == 0)
            {
                return;
            }

            Vector2 point = WindowOrigin(_tree, _field) + e.LocalPosition;
            BlockId? rule = RuleAt(point);
            DocumentPosition focus;
            if (rule is { } over)
            {
                focus =
                    _dragRule == over
                        ? new DocumentPosition(over, 1)
                        : FarSide(over, _dragRule is { } start ? new DocumentPosition(start, 0) : _dragAnchor);
            }
            else if (PositionAt(point) is { } position)
            {
                focus = position;
            }
            else
            {
                return;
            }

            // A drag from a rule holds the rule whole: from its side away from the pointer (導いた).
            DocumentPosition anchor = _dragRule is { } from
                ? new DocumentPosition(from, _dragRule == rule || TopIndex(focus.Block) > TopIndex(from) ? 0 : 1)
                : _dragAnchor;
            var selection = new DocumentSelection(anchor, focus);
            if (selection != _editor.Selection)
            {
                _ = _editor.Select(selection);
                Update(reveal: true);
            }
        }

        private void PointerUp(in PointerEvent e) => _dragging &= e.Button != PointerButton.Left;

        private void PointerCancel(in PointerEvent e) => _dragging = false;

        // Asks the input method to commit what it composes before the user or the app changes the text or the selection (design
        // §4.7).
        private void CommitComposition()
        {
            if (_editor.Composition is null)
            {
                return;
            }

            _tree.WindowOfPart(_field).TextInput?.CommitComposition();
            if (_editor.Composition is not null)
            {
                EndComposition();
            }
        }

        // Before another changes the document, the input method commits its text, which the editor writes as one edit before the
        // change (design §13.1, "変換中にアプリが文書を変えた時").
        void IDocumentEditor.BeforeChange() => CommitComposition();

        void IDocumentEditor.AfterChange(DocumentChange change) { }

        // Lets the document go when the field goes.
        public void Dispose()
        {
            _document.Changed -= DocumentChanged;
            _document.RemoveEditor(this);
            _editor.Dispose();
        }

        private TimeSpan Now() => _tree.WindowOfPart(_field).Time.GetElapsedTime(0);

        // A block the field made as a row: its nodes, its text as the leaf wrote it last, and the caret's blink.
        private sealed class BlockRow(BlockId id)
        {
            public BlockId Id { get; } = id;

            public NodeHandle Node { get; set; }

            public NodeHandle Leaf { get; set; }

            public NodeHandle Caret { get; set; }

            // Whether the block is a rule, whose layer draws its caret and its selection.
            public bool IsRule { get; set; }

            public InlineText? Text { get; set; }

            public CaretTimer? Blink { get; set; }

            // Counts the changes of the text being composed in the block, which the leaf writes.
            public Signal<int> Version { get; } = Signal.Create(0);
        }
    }
}
