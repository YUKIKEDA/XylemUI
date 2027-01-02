using System.Numerics;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// What the input method reads of a field that edits a document (design §13.1, "書式のある文字を編集する欄", "IME").
/// </content>
public static partial class Primitive
{
    private sealed partial class RichTextFieldState
    {
        // The block whose text is being composed, whose leaf writes it; the default while none is.
        private BlockId _composingBlock;

        // The input method's text of its block: the block's text, with the text being composed at its place.
        private string InputText()
        {
            if (TextAt(_inputBlock) is not { } text)
            {
                return string.Empty;
            }

            if (ComposingIn(_inputBlock) is not { } composing)
            {
                return text.Text;
            }

            int at = Math.Clamp(_editor.CompositionStart.Offset, 0, text.Text.Length);
            return string.Concat(text.Text.AsSpan(0, at), composing, text.Text.AsSpan(at));
        }

        // The input method's selection in its block: in the text being composed, where it put the caret; an end of the selection
        // outside the block is at the block's start or its end, the side it is on.
        private TextSelection InputSelection()
        {
            if (TextAt(_inputBlock) is not { } text)
            {
                return default;
            }

            if (ComposingIn(_inputBlock) is { } composing)
            {
                return TextSelection.Collapsed(
                    Math.Clamp(_editor.CompositionStart.Offset, 0, text.Text.Length) + Math.Clamp(_composeCursor, 0, composing.Length)
                );
            }

            DocumentSelection selection = _editor.Selection;
            return new TextSelection(InBlock(selection.Anchor, text.Text.Length), InBlock(selection.Focus, text.Text.Length));
        }

        private int InBlock(DocumentPosition position, int length)
        {
            if (position.Block == _inputBlock)
            {
                return Math.Clamp(position.Offset, 0, length);
            }

            return _editor.Compare(position, new DocumentPosition(_inputBlock, 0)) < 0 ? 0 : length;
        }

        // A position of the input method's text of a row's block as one of the text its leaf shows.
        private int InputToShown(BlockRow row, int offset)
        {
            if (ComposingIn(row.Id) is not { } composing)
            {
                return ToShown(row, offset);
            }

            int at = _editor.CompositionStart.Offset;
            return offset <= at ? ToShown(row, offset)
                : offset <= at + composing.Length ? ToShown(row, at) + (offset - at)
                : ToShown(row, offset - composing.Length);
        }

        // The range of the block's text, from the input method's positions; it gives none in the text being composed.
        private DocumentSelection RangeOf(int start, int end)
        {
            int length = TextAt(_inputBlock)?.Text.Length ?? 0;
            return new DocumentSelection(
                new DocumentPosition(_inputBlock, Math.Clamp(start, 0, length)),
                new DocumentPosition(_inputBlock, Math.Clamp(end, 0, length))
            );
        }

        // Whether the selection is inside the input method's block, and from one of its positions to another.
        private bool SelectionIs(int start, int end)
        {
            DocumentSelection selection = _editor.Selection;
            if (selection.Anchor.Block != _inputBlock || selection.Focus.Block != _inputBlock)
            {
                return false;
            }

            (DocumentPosition first, DocumentPosition last) = _editor.Ordered();
            return first.Offset == start && last.Offset == end;
        }

        // A change the input method asked for, from one of its positions to another of the text it knows, with the text given: it is
        // not told back, unless the field's text differs from what the input method takes it to be, as when a composition over a
        // selection across blocks joins them (design §13.1, "またぐ選択の上での変換"). The looks of the text being composed follow.
        private void FromInputMethod(int start, int end, string inserted, Action change)
        {
            string known = _known;
            start = Math.Clamp(start, 0, known.Length);
            end = Math.Clamp(end, start, known.Length);
            string expected = string.Concat(known.AsSpan(0, start), inserted, known.AsSpan(end));
            _fromInputMethod = true;
            try
            {
                change();
                _preferredX = null;
                ShowComposition();
                Update(reveal: true);
            }
            finally
            {
                _fromInputMethod = false;
            }

            string now = InputText();
            if (!string.Equals(now, expected, StringComparison.Ordinal) && Focused && _tree.WindowOfPart(_field).TextInput is { } platform)
            {
                EditSpan span = EditSpan.Of(expected, now, int.MaxValue, int.MaxValue);
                platform.TextChanged(span.Start, span.BeforeEnd, span.AfterEnd);
                platform.SelectionChanged();
            }

            _known = now;
            _knownSelection = InputSelection();
        }

        // The leaves of the block composed before and now write again.
        private void ShowComposition()
        {
            BlockId now = _editor.Composition is null ? default : _editor.CompositionStart.Block;
            Written(_composingBlock);
            if (now != _composingBlock)
            {
                Written(now);
            }

            _composingBlock = now;

            void Written(BlockId id)
            {
                if (id != default && _rows.TryGetValue(id, out BlockRow? row))
                {
                    row.Version.Set(row.Version.Peek() + 1);
                }
            }
        }

        private void Compose(BlockId block, int start, int end, ReadOnlySpan<char> text, int cursor, ReadOnlySpan<ImeAttributeRun> clauses)
        {
            if (_options.ReadOnly || block != _inputBlock)
            {
                return;
            }

            string composed = text.ToString();
            if (_clauses.Length < clauses.Length)
            {
                _clauses = new ImeAttributeRun[clauses.Length];
                _clauseLooks = new SpanStyle[clauses.Length];
            }

            _clauseCount = clauses.Length;
            for (int i = 0; i < clauses.Length; i++)
            {
                _clauses[i] = clauses[i];
                _clauseLooks[i] = TextFieldState.LookOf(clauses[i]);
            }

            _composeCursor = Math.Clamp(cursor, 0, composed.Length);
            FromInputMethod(start, end, composed, () =>
            {
                // A composition that starts on a range of the block other than the selection (a reconversion) composes over that
                // range; one over a selection across blocks deletes it first, in the editor.
                if (_editor.Composition is null && !SelectionIs(start, end) && _editor.Selection.Anchor.Block == _editor.Selection.Focus.Block)
                {
                    _ = _editor.Select(RangeOf(start, end));
                }

                _ = _editor.Compose(composed, Now());
            });
        }

        private void Replace(BlockId block, int start, int end, ReadOnlySpan<char> text)
        {
            if (_options.ReadOnly || block != _inputBlock)
            {
                return;
            }

            string inserted = text.ToString();
            _clauseCount = 0;
            FromInputMethod(start, end, inserted, () =>
            {
                TimeSpan now = Now();
                if (_editor.Composition is not null)
                {
                    // The text committed in the place of the text being composed; none drops it. A commit sends nothing, and a line
                    // break the input method commits alone stays in the block (design §13.1, "チャットの送信").
                    if (inserted.Length == 0)
                    {
                        _editor.CancelComposition();
                    }
                    else
                    {
                        _ = _editor.Compose(inserted, now);
                        _ = _editor.CommitComposition(now);
                    }

                    return;
                }

                if (_editor.Selection.Anchor.Block == _editor.Selection.Focus.Block && !SelectionIs(start, end))
                {
                    _ = _editor.Select(RangeOf(start, end));
                }

                if (inserted.Length > 0)
                {
                    _ = _editor.Insert(inserted, now);
                }
                else if (_editor.Selection.Anchor != _editor.Selection.Focus)
                {
                    _ = _editor.Delete(forward: false, now);
                }
            });
        }

        private void SelectFromInputMethod(BlockId block, TextSelection selection)
        {
            if (block != _inputBlock || TextAt(block) is null)
            {
                return;
            }

            if (ComposingIn(block) is { } composing)
            {
                // The caret in the text being composed, which is the field's alone until the commit.
                _composeCursor = Math.Clamp(selection.Caret - _editor.CompositionStart.Offset, 0, composing.Length);
                _knownSelection = InputSelection();
                if (_rows.TryGetValue(block, out BlockRow? row))
                {
                    Invalidate(row.Caret);
                }

                return;
            }

            FromInputMethod(0, 0, string.Empty, () => _editor.Select(RangeOf(selection.Anchor, selection.Caret)));
        }

        // Writes the text being composed to the document as it is, and ends the composition.
        private void EndComposition()
        {
            if (_editor.Composition is null)
            {
                return;
            }

            _clauseCount = 0;
            FromInputMethod(0, 0, string.Empty, () => _editor.CommitComposition(Now()));
        }

        private void CopyInput(BlockId block, int start, Span<char> into)
        {
            string text = block == _inputBlock ? InputText() : string.Empty;
            start = Math.Clamp(start, 0, text.Length);
            text.AsSpan(start, Math.Min(into.Length, text.Length - start)).CopyTo(into);
        }

        private bool BoundsOfInput(BlockId block, int start, int end, out Rect bounds)
        {
            bounds = default;
            if (block != _inputBlock)
            {
                return false;
            }

            LayoutEngine.RunLayoutPass(_tree);
            if (!_rows.TryGetValue(block, out BlockRow? row) || !LaysOut(row))
            {
                // The input method asks again when the field tells it the layout is there (TSF's TS_E_NOLAYOUT).
                _layoutOwed = true;
                return false;
            }

            Edges inner = _tree.Nodes.GetRef(row.Leaf).Text!.PaddingBorder;
            Vector2 origin = WindowOrigin(_tree, row.Leaf) + new Vector2(inner.Left, inner.Top);
            if (!LaidOut(row, out TextLeaf leaf))
            {
                // An empty block: the caret's box at the start of its line.
                if (!CaretRect(row, out Rect caret))
                {
                    _layoutOwed = true;
                    return false;
                }

                bounds = new Rect(origin.X + caret.X, origin.Y + caret.Y, 1, caret.Height);
                return true;
            }

            int length = InputText().Length;
            int from = Math.Min(InputToShown(row, Math.Clamp(start, 0, length)), leaf.Length);
            int to = Math.Min(InputToShown(row, Math.Clamp(end, 0, length)), leaf.Length);
            Rect first = TextCaret.CaretGeometry(leaf, from, Affinity.Downstream).Rect;
            Rect last = TextCaret.CaretGeometry(leaf, to, Affinity.Upstream).Rect;
            float left = Math.Min(first.X, last.X);
            float top = Math.Min(first.Y, last.Y);
            float right = Math.Max(first.X + first.Width, last.X + last.Width);
            if (first.Y == last.Y && TextCaret.TurnedExtent(leaf, from, to) is { } parts)
            {
                (left, right) = parts;
            }

            float bottom = Math.Max(first.Y + first.Height, last.Y + last.Height);
            bounds = new Rect(origin.X + left, origin.Y + top, Math.Max(right - left, 1), bottom - top);
            return true;
        }

        private bool PositionOfInput(BlockId block, Vector2 point, out int position)
        {
            position = 0;
            if (block != _inputBlock || !_rows.TryGetValue(block, out BlockRow? row) || !LaysOut(row))
            {
                return false;
            }

            if (!LaidOut(row, out TextLeaf leaf))
            {
                return true;
            }

            Edges inner = leaf.PaddingBorder;
            Vector2 local = point - WindowOrigin(_tree, row.Leaf) - new Vector2(inner.Left, inner.Top);
            int line = TextCaret.LineAt(leaf, local.Y, out _, out _);
            int shown = TextCaret.HitTestText(leaf, Math.Max(line, 0), local.X).TextOffset;
            int composed = ComposingIn(block)?.Length ?? 0;
            int at = composed > 0 ? ToShown(row, _editor.CompositionStart.Offset) : int.MaxValue;
            position = shown > at && shown <= at + composed ? _editor.CompositionStart.Offset + (shown - at) : FromShown(row, shown);
            return true;
        }

        // The input method's client of one block of the field (design §13.1, "IME", "見せる範囲"): the field makes another when the
        // block changes, so that the input method takes the new block in one attach, as when the focus moves from one field to another
        // (design §4.7). A client of a block the field no longer gives answers for none.
        private sealed class BlockInput(RichTextFieldState owner, BlockId block) : ITextInputClient
        {
            private bool Current => owner._input == this;

            int ITextInputClient.Length => Current ? owner.InputText().Length : 0;

            TextSelection ITextInputClient.Selection => Current ? owner.InputSelection() : default;

            (int Start, int End)? ITextInputClient.Composition =>
                Current && owner.ComposingIn(block) is { } composing && owner.TextAt(block) is { } text
                    ? (
                        Math.Clamp(owner._editor.CompositionStart.Offset, 0, text.Text.Length),
                        Math.Clamp(owner._editor.CompositionStart.Offset, 0, text.Text.Length) + composing.Length
                    )
                    : null;

            bool ITextInputClient.ReadOnly => owner._options.ReadOnly;

            TextInputKind ITextInputClient.Kind => TextInputKind.Text;

            NodeHandle ITextInputClient.ShownText => default;

            void ITextInputClient.Select(TextSelection selection)
            {
                if (Current)
                {
                    owner.SelectFromInputMethod(block, selection);
                }
            }

            void ITextInputClient.CopyText(int start, Span<char> into)
            {
                if (Current)
                {
                    owner.CopyInput(block, start, into);
                }
            }

            bool ITextInputClient.BoundsOf(int start, int end, out Rect bounds)
            {
                bounds = default;
                return Current && owner.BoundsOfInput(block, start, end, out bounds);
            }

            bool ITextInputClient.PositionAt(Vector2 point, out int position)
            {
                position = 0;
                return Current && owner.PositionOfInput(block, point, out position);
            }

            void ITextInputClient.Replace(int start, int end, ReadOnlySpan<char> text)
            {
                if (Current)
                {
                    owner.Replace(block, start, end, text);
                }
            }

            void ITextInputClient.Compose(int start, int end, ReadOnlySpan<char> text, int cursor, ReadOnlySpan<ImeAttributeRun> clauses)
            {
                if (Current)
                {
                    owner.Compose(block, start, end, text, cursor, clauses);
                }
            }

            void ITextInputClient.EndComposition()
            {
                if (Current)
                {
                    owner.EndComposition();
                }
            }
        }
    }
}
