namespace XylemUI.Primitives;

public static partial class Primitive
{
    // The copy of the rows (design §13.1, "表のコピー"; the owner's decisions on Issue #2331's comments 8285285821 and 8285307519):
    // text only, on text::Copy.
    private sealed partial class DataGridState<T, TKey, TColumnKey>
    {
        // What the copy reads of where the grid is, found once: the actions run in no scope.
        private IClipboard? _clipboard;
        private IReadOnlySignal<LocaleData>? _locale;
        private IReadOnlySignal<bool>? _use24;

        private void FindCopyParts()
        {
            _ = Clipboard.Current.TryUseInside(out _clipboard);
            _locale = Localization.Data.TryUse(out IReadOnlySignal<LocaleData>? locale) ? locale : null;
            _use24 = Localization.Use24HourFormat.TryUse(out IReadOnlySignal<bool>? use24) ? use24 : null;
        }

        // Of the text's actions the grid has the copy; the others go on. While a cell is in editing its editor's copy is the one: an
        // editor with no text, as a select, copies nothing of the grid.
        private void Copy(in ActionEvent<TextAction> e)
        {
            if (e.Action.Command != TextCommand.Copy || _edit is not null || _clipboard is not { } clipboard || CopiedText() is not { } text)
            {
                e.Propagate();
                return;
            }

            // A clipboard another program holds open keeps what it had.
            _ = clipboard.SetText(text);
        }

        // Whether the grid can take an action now (design §7, "Menu items that name actions"): a copy with a row selected or a current
        // cell. The computation that asks runs again when either changes.
        private bool CanCopy(TextAction action) =>
            action.Command == TextCommand.Copy && (Selection.Count > 0 || _current.Get() is not null) && _edit is null;

        // The selected rows in the order they show, a line each, with the cells of the columns in the order they show between tabs; the
        // current cell alone when no row is selected, which in a grid of SelectionMode.None is always. Null when there is no cell.
        private string? CopiedText()
        {
            IReadOnlyList<TableColumn<T, TColumnKey>> columns = _grid.ColumnList;
            if (columns.Count == 0)
            {
                return null;
            }

            var text = new CopyWriter(_locale?.Get(), _use24?.Get() ?? false);
            try
            {
                int left = Mode == SelectionMode.None ? 0 : Selection.PeekCount;
                bool any = false;
                IReadOnlyList<T> items = ItemsRead;
                for (int i = 0; i < items.Count && left > 0; i++)
                {
                    if (!Selection.PeekSelected(KeyOf(items[i])))
                    {
                        continue;
                    }

                    left--;
                    if (any)
                    {
                        text.EndRow();
                    }

                    any = true;
                    for (int c = 0; c < columns.Count; c++)
                    {
                        if (c > 0)
                        {
                            text.EndCell();
                        }

                        WriteCell(items[i], columns[c], ref text);
                    }
                }

                if (!any)
                {
                    if (_written is not { } current || !TryIndexOf(current.Row, out int row))
                    {
                        return null;
                    }

                    int column = _grid.IndexOfColumn(current.Column, columns);
                    if (column < 0)
                    {
                        return null;
                    }

                    WriteCell(items[row], columns[column], ref text);
                }

                return text.ToString();
            }
            finally
            {
                text.Dispose();
            }
        }

        private void WriteCell(T item, TableColumn<T, TColumnKey> column, ref CopyWriter text)
        {
            text.BeginCell();
            _dataOf[column].WriteCopy(item, ref text);
            text.QuoteCell();
        }
    }
}
