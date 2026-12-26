using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The widths of a table's columns (design §13.1, "Table", and the answers to questions 2 to 6 of row B4's seventh PR).
/// </content>
public static partial class Primitive
{
    private sealed partial class TableGrid<T, TKey, TColumnKey>
    {
        // The width of a column that fits its content before any of its cells is measured: WinUI's table view's
        // (TableViewColumn.h line 20; the answer to question 4).
        private const float FitBeforeMeasured = 120;

        // The widest content measured in each column whose width fits it, which only grows (the answer to question 3); a column
        // that becomes such a column again, or that the column menu fits again, starts from the cells made then.
        private readonly Dictionary<TColumnKey, float> _fit = [];
        private readonly Dictionary<TColumnKey, ColumnWidthKind> _kinds = [];
        private readonly Signal<int> _fitVersion = Signal.Create(0);
        private readonly Signal<int> _refits = Signal.Create(0);

        // The widths resolved for the columns, and which of them are shares still to divide the room.
        private float[] _resolved = [];
        private bool[] _sharing = [];

        // The list of columns whose widths the columns' range holds, by their indices.
        private IReadOnlyList<TableColumn<T, TColumnKey>>? _applied;

        // A change of widths from a drag or the keys: the list it started on, the widths then, the widths it works out, the columns it
        // wrote, the widths the columns were made with, and the logical pixels of a share's weight.
        private IReadOnlyList<TableColumn<T, TColumnKey>>? _changing;
        private float[] _from = [];
        private float[] _to = [];
        private bool[] _wrote = [];
        private ColumnWidth[] _was = [];
        private float _pixelsPerWeight;

        // Measures the columns whose width fits their content: the widest of the cells made, the header's included, kept while it grows.
        private void TrackFit()
        {
            _ = _refits.Get();
            IReadOnlyList<TableColumn<T, TColumnKey>> list = _columns.Get();
            int count = _cells.Count;
            bool grew = false;
            if (_kinds.Count > list.Count)
            {
                ForgetGone(list);
            }

            for (int i = 0; i < list.Count; i++)
            {
                TableColumn<T, TColumnKey> column = list[i];
                ColumnWidthKind kind = column.Width.Get().Kind;
                if (!_kinds.TryGetValue(column.Key, out ColumnWidthKind was) || was != kind)
                {
                    _kinds[column.Key] = kind;
                    grew |= kind == ColumnWidthKind.Fit && _fit.Remove(column.Key);
                }

                if (kind != ColumnWidthKind.Fit || !ReferenceEquals(list, _applied) || i >= count)
                {
                    continue;
                }

                float measured = _cells.MeasuredWidth(i);
                if (!float.IsNaN(measured) && (!_fit.TryGetValue(column.Key, out float widest) || measured > widest))
                {
                    _fit[column.Key] = measured;
                    grew = true;
                }
            }

            if (grew)
            {
                _fitVersion.Set(_fitVersion.Peek() + 1);
            }
        }

        // Lets go of what the table keeps for the columns that are gone.
        private void ForgetGone(IReadOnlyList<TableColumn<T, TColumnKey>> list)
        {
            List<TColumnKey>? gone = null;
            foreach (TColumnKey columnKey in _kinds.Keys)
            {
                if (IndexOfColumn(columnKey, list) < 0)
                {
                    (gone ??= []).Add(columnKey);
                }
            }

            foreach (TColumnKey columnKey in gone ?? [])
            {
                _ = _kinds.Remove(columnKey);
                _ = _fit.Remove(columnKey);
            }
        }

        // Resolves the columns' widths in logical pixels and gives them to the columns' range: fixed widths and fitted ones first,
        // within their bounds, and then the shares divide the room the viewport has left across.
        private void ResolveWidths()
        {
            IReadOnlyList<TableColumn<T, TColumnKey>> list = _columns.Get();
            _ = _fitVersion.Get();
            float viewport = List.Scroll.Viewport.Get().Width;
            int n = list.Count;
            if (_resolved.Length < n)
            {
                _resolved = new float[n];
                _sharing = new bool[n];
            }

            float taken = 0;
            bool shares = false;
            for (int i = 0; i < n; i++)
            {
                TableColumn<T, TColumnKey> column = list[i];
                ColumnWidth width = column.Width.Get();
                _sharing[i] = width.IsRatio;
                if (width.IsRatio)
                {
                    shares = true;
                    continue;
                }

                float pixels = width.IsFit ? (_fit.TryGetValue(column.Key, out float widest) ? widest : FitBeforeMeasured) : width.Value;
                _resolved[i] = column.Bound(pixels);
                taken += _resolved[i];
            }

            if (shares)
            {
                Share(list, n, viewport - RowsInset() - taken);
            }

            if (_fitAsked is { } asked && _fit.ContainsKey(asked.Key))
            {
                _fitAsked = null;
                if (IndexOfColumn(asked.Key, list) is int fitted and >= 0)
                {
                    TellWidth(asked, _resolved[fitted]);
                }
            }

            ReadOnlySpan<float> widths = _resolved.AsSpan(0, n);
            if (!ReferenceEquals(list, _applied) || _cells.CountValue != n)
            {
                _cells.SetWidths(widths);
                _applied = list;
                return;
            }

            // A drag of one column changes one width, or with shares every share's: those are written at once, so that the rows are
            // told once, not once a column.
            int changed = 0;
            int last = -1;
            for (int i = 0; i < n; i++)
            {
                if (_cells.WidthValue(i) != widths[i])
                {
                    changed++;
                    last = i;
                }
            }

            if (changed > 1)
            {
                _cells.SetWidths(widths);
            }
            else if (last >= 0)
            {
                _cells.SetWidth(last, widths[last]);
            }
        }

        // Divides the room among the shares by their weights (the answer to question 2; WinUI's table view, TableView_Layout.cpp lines
        // 58 to 162): the shares that would fall outside their column's bounds on the side that is broken more are held at the bound
        // and taken out, and the others divide what is left again, until none is outside.
        private void Share(IReadOnlyList<TableColumn<T, TColumnKey>> list, int n, float room)
        {
            while (true)
            {
                float weights = 0;
                for (int i = 0; i < n; i++)
                {
                    weights += _sharing[i] ? list[i].Width.Get().Value : 0;
                }

                if (weights <= 0)
                {
                    return;
                }

                float perWeight = room / weights;
                float under = 0;
                float over = 0;
                for (int i = 0; i < n; i++)
                {
                    if (_sharing[i])
                    {
                        TableColumn<T, TColumnKey> column = list[i];
                        float share = perWeight * column.Width.Get().Value;
                        float high = Math.Max(column.MinWidth, column.MaxWidth);
                        under += Math.Max(0, column.MinWidth - share);
                        over += Math.Max(0, share - high);
                    }
                }

                bool holdUnder = under > 0 && under >= over;
                bool holdOver = over > 0 && over >= under;
                for (int i = 0; i < n; i++)
                {
                    if (!_sharing[i])
                    {
                        continue;
                    }

                    TableColumn<T, TColumnKey> column = list[i];
                    float share = perWeight * column.Width.Get().Value;
                    if (!holdUnder && !holdOver)
                    {
                        _resolved[i] = share;
                        _sharing[i] = false;
                    }
                    else if ((holdUnder && share < column.MinWidth) || (holdOver && share > Math.Max(column.MinWidth, column.MaxWidth)))
                    {
                        _resolved[i] = column.Bound(share);
                        room -= _resolved[i];
                        _sharing[i] = false;
                    }
                }
            }
        }

        // The box's padding across, which its rows do not take.
        private float RowsInset() => RowsStart() + (Tree.Nodes.IsAlive(_body) ? PaddingOf(_body).Right : 0);

        // Where the rows start across in the box's viewport: its left padding.
        private float RowsStart() => Tree.Nodes.IsAlive(_body) ? PaddingOf(_body).Left : 0;

        private Edges PaddingOf(NodeHandle node) =>
            EdgeInsets.ResolveOrZero(Tree.Nodes.GetRef(node).Layout.Style.Padding, List.Scroll.ViewportValue.Width);

        // Starts a change of widths on a column: false when the range does not hold the widths of the columns read now.
        private bool BeginChange(IReadOnlyList<TableColumn<T, TColumnKey>> list)
        {
            int n = list.Count;
            if (!ReferenceEquals(list, _applied) || _cells.CountValue != n)
            {
                return false;
            }

            if (_from.Length < n)
            {
                (_from, _to, _wrote, _was) = (new float[n], new float[n], new bool[n], new ColumnWidth[n]);
            }

            float sharePixels = 0;
            float weights = 0;
            for (int i = 0; i < n; i++)
            {
                _from[i] = _cells.WidthOf(i);
                _was[i] = list[i].Width.Get();
                _wrote[i] = false;
                if (_was[i].IsRatio)
                {
                    (sharePixels, weights) = (sharePixels + _from[i], weights + _was[i].Value);
                }
            }

            _pixelsPerWeight = weights > 0 && sharePixels > 0 ? sharePixels / weights : 1;
            _changing = list;
            return true;
        }

        // Changes a column's width by a number of logical pixels from where the change began: in pixels, for a table that grows; or,
        // for one that keeps its width, from the columns after it as it grows and to the next as it shrinks, as shares (the answer to
        // question 6; zed's redistributable_columns.rs lines 406 to 460). Returns the width it gives the column.
        private float ChangeBy(int index, float delta)
        {
            if (_changing is not { } list)
            {
                return _cells.WidthOf(index);
            }

            TableColumn<T, TColumnKey> column = list[index];
            if (_options.ResizeMode == ColumnResizeMode.Grow)
            {
                float width = column.Bound(_from[index] + delta);
                column.Width.Set(ColumnWidth.Fixed(width));
                return width;
            }

            int n = list.Count;
            _from.AsSpan(0, n).CopyTo(_to);
            if (delta > 0)
            {
                Give(list, index, Math.Min(delta, Math.Max(0, column.MaxWidth - _to[index])), from: index + 1, step: 1);
            }
            else if (delta < 0 && index + 1 < n && list[index + 1].IsResizable)
            {
                Give(list, index + 1, Math.Min(-delta, Math.Max(0, list[index + 1].MaxWidth - _to[index + 1])), from: index, step: -1);
            }

            for (int i = 0; i < n; i++)
            {
                bool changed = _to[i] != _from[i];
                if (changed)
                {
                    list[i].Width.Set(ColumnWidth.Ratio(Math.Max(_to[i], 0.01f) / _pixelsPerWeight));
                }
                else if (_wrote[i])
                {
                    list[i].Width.Set(_was[i]);
                }

                _wrote[i] = changed;
            }

            return _to[index];
        }

        // Gives a column up to an amount, taken from the resizable columns from one index on in a direction, each down to its minimum.
        private void Give(IReadOnlyList<TableColumn<T, TColumnKey>> list, int to, float amount, int from, int step)
        {
            float left = amount;
            for (int i = from; left > 0 && i >= 0 && i < list.Count; i += step)
            {
                if (!list[i].IsResizable)
                {
                    continue;
                }

                float take = Math.Min(left, Math.Max(0, _to[i] - list[i].MinWidth));
                _to[i] -= take;
                left -= take;
            }

            _to[to] += amount - left;
        }

        // Ends a change of widths.
        private void EndChange() => _changing = null;

        // Puts back the widths the columns had when the change began.
        private void PutBack()
        {
            if (_changing is not { } list)
            {
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                list[i].Width.Set(_was[i]);
            }
        }

        // Fits a column to the cells made now: its width fits its content, measured again from them (the answer to question 5).
        private void Fit(TableColumn<T, TColumnKey> column)
        {
            column.Width.Set(ColumnWidth.Fit);
            if (_fit.Remove(column.Key))
            {
                _refits.Set(_refits.Peek() + 1);
            }
        }
    }
}
