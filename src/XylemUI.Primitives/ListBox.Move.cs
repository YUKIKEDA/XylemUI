using System.Numerics;
using System.Runtime.InteropServices;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The list box's requests to move rows (design §13.1, "Reordering").
/// </content>
public static partial class Primitive
{
    // What a list box's row carries while it is dragged: the list it is of, so that no other list takes it (the answer to design
    // §13.1's question 33). The list keeps the rows that move.
    private sealed class ListMoveDrag(object owner)
    {
        public object Owner { get; } = owner;
    }

    private partial class ListBoxState<T, TKey> : INodeWatcher
    {
        // The keys of the rows a move takes, in the order of the items, and whether they are the selected rows.
        private readonly List<TKey> _moving = [];
        private readonly List<int> _movingIndices = [];
        private bool _movingSelected;

        // The pointer's last position over the list in the drag, in the window's logical pixels (a change of the items may move the
        // box itself), and whether the items changed during the drag: the layout after the change shows the place again from that
        // position, with no move of the pointer (design §13.1, "Reordering"; the owner's answer in PR #1567's comment 7949797167,
        // Issue #1568). A drag that ends before that layout leaves the flag to the next drag, whose own position is the one read.
        private Vector2 _dragAt;
        private bool _placeAgain;

        // The focused row a key's move asked for, which the list brings into view when the app writes the items inside the call.
        private TKey _reveal = default!;
        private bool _hasReveal;

        // The drag: its value, the key of the row dragged, and the place among the items where the rows would go (the index of the
        // item they would go before, the count for the end); -1 while the pointer is over no place of the list.
        private ListMoveDrag? _dragValue;

        // The signal of the drag the row being made takes (MakeRow), and the one the rows of a list whose rows do not move share.
        private IReadOnlySignal<bool>? _makingMoving;
        private Signal<bool>? _notMoving;

        // Whether the made rows follow their shifts (StartSliding).
        private bool _sliding;
        private TKey _dragKey = default!;
        private bool _dragging;
        private int _gap = -1;

        // Whether the rows move (design §13.1, "Reordering"): a list with groups does not move its rows, as WinUI's does not (round 3's
        // question 16).
        protected virtual bool CanMove => _settings.OnMove is not null;

        // The rows a move takes from a row: the selected rows in the order of the items when the row is selected, and else the row
        // alone (round 1's question 11, WinUI's ListViewBase_Partial_Reorder.cpp lines 624 to 630). The keys go into the list's own
        // buffer; the first and the last index are returned.
        private (int First, int Last) Gather(TKey k)
        {
            _moving.Clear();
            _movingSelected = _mode != SelectionMode.None && selection.PeekSelected(k);
            if (!_movingSelected)
            {
                _moving.Add(k);
                int at = IndexOf(k);
                return (at, at);
            }

            // The selected keys found by their indices and put in the items' order, so that a few rows selected among many items take
            // no walk of the items; a selection that holds the keys left out (after Select all) walks them.
            if (!selection.HoldsLeftOut)
            {
                _movingIndices.Clear();
                foreach (TKey held in selection.HeldKeys)
                {
                    if (TryIndexOf(held, out int index))
                    {
                        _movingIndices.Add(index);
                    }
                }

                Span<int> indices = CollectionsMarshal.AsSpan(_movingIndices);
                HeapSort.Sort(indices);
                foreach (int index in indices)
                {
                    _moving.Add(KeyAt(index));
                }

                return (indices[0], indices[^1]);
            }

            int first = -1;
            int last = -1;
            for (int i = 0; i < _items.Count; i++)
            {
                TKey item = KeyAt(i);
                if (selection.PeekSelected(item))
                {
                    _moving.Add(item);
                    first = first < 0 ? i : first;
                    last = i;
                }
            }

            return (first, last);
        }

        private bool Moving(int index) => _movingSelected ? selection.PeekSelected(KeyAt(index)) : Keys.Equals(KeyAt(index), _moving[0]);

        // Asks the app to move the gathered rows to a place among the items: before the first item at or after it that does not move,
        // or to the end. A move that leaves the order as it is (the rows are next to each other and would go before the item after
        // the last of them) asks nothing. Returns whether it asked.
        private bool Ask(int first, int last, int place)
        {
            int count = _items.Count;
            int before = Math.Clamp(place, 0, count);
            while (before < count && Moving(before))
            {
                before++;
            }

            if (last - first + 1 == _moving.Count && before == last + 1)
            {
                return false;
            }

            MoveTarget<TKey> target = before < count ? new(KeyAt(before), AtEnd: false) : new(default!, AtEnd: true);
            _settings.OnMove!(_moving, target);
            return true;
        }

        // Alt and an arrow (design §13.1, "Reordering", the answer to question 31): the rows go a number of places toward the start,
        // before the item that many places before the first of them, or toward the end, past the item that many places after the last
        // of them: one along a list, and in a grid view, across its lines, as many as the focus moves, so that a row moved alone goes
        // where the focus would go (design §13.1, "GridView", PR #1505's proposal 11 and the owner's answer in Issue #1095's comment
        // 7906488679). At an end, rows apart gather there. The focused row is brought into view when the app writes the moved items
        // inside the call.
        private void MoveBy(Row row, int places)
        {
            (int first, int last) = Gather(row.Key);
            (_reveal, _hasReveal) = (row.Key, true);

            // The reveal waits for the items the app writes in the call; an app that writes none (it refused the move, or writes it
            // later) leaves no reveal that a later change of the items would run.
            if (!Ask(first, last, places > 0 ? last + 1 + places : first + places) || ItemsUnchanged())
            {
                _hasReveal = false;
            }
        }

        // Brings the focused row a key's move asked for into view, once the list has the moved items. The effect is made after the
        // virtualized rows', so that the rows have the items' new order when it runs.
        private void RevealMoved()
        {
            _ = items.Get();
            if (!_hasReveal)
            {
                return;
            }

            _hasReveal = false;
            if (TryIndexOf(_reveal, out int index))
            {
                _list.ScrollToIndex(RowIndex(index));
            }
        }

        // A row of a list whose rows move is a drag source (design §7, "Drag and drop"; §13.1, "Reordering"): the drag's preview is the
        // app's MovePreview of the rows that move, or the row's look made again for its item (the answer to question 30).
        private void MakeDraggable(Element element, Row row, IReadOnlySignal<T> item)
        {
            _ = element.DragSource(
                () => BeginDrag(row.Key),
                new DragSourceOptions
                {
                    Preview = () =>
                        _settings.MovePreview is { } preview
                            ? preview(_moving)
                            : look(new ListRowLook<T>(item, Signal.Create(selection.PeekSelected(row.Key)), Signal.Create(true))),
                    Allowed = DragEffects.Move,
                    Ended = _ => EndDrag(),
                }
            );
        }

        // The list's box takes its own rows' drags, and no other's (question 33), and watches its layout for the place a change of the
        // items moves (AfterLayout).
        private void AcceptMoves(Element box)
        {
            // The value of the rows' drags, made with the list so that a drag's start allocates nothing for it.
            _dragValue = new ListMoveDrag(this);
            _ = box.DropTarget(
                new DropTargetOptions<ListMoveDrag>
                {
                    CanDrop = drag => drag.Owner == this,
                    Accepts = DragEffects.Move,
                    Enter = Over,
                    Over = Over,
                    Leave = DragLeft,
                    Drop = Dropped,
                }
            );
            _tree.SetNodeWatcher(_box, this);
            _ = Effect.Create(ScrolledInDrag);
        }

        private void Over(in DragEvent<ListMoveDrag> e)
        {
            _dragAt = e.Position + BoxOrigin();
            DragOver(e);
        }

        // The items changed: during a drag, the next layout shows the place again (AfterLayout).
        private void NotePlaceAgain() => _placeAgain = _dragging;

        // After the layout of the changed items, the place under the pointer's last position, and every made row's shift for it: the
        // rows that stayed have new indices. With the pointer over no place of the list, every row is at its own already.
        void INodeWatcher.AfterLayout()
        {
            if (!_placeAgain)
            {
                return;
            }

            _placeAgain = false;
            if (_dragging && _gap >= 0)
            {
                _gap = PlaceAt(_dragAt - BoxOrigin());
                ShowGap();
            }
        }

        // A scroll during the drag moves the rows under the pointer's last position: the place again (the owner's decision in PR
        // #1577's comment 7956320705). The watcher above runs before the layout's scroll position is written, so a list that keeps
        // its anchor in view (an item put in before it) moves the place here, in the same frame.
        private void ScrolledInDrag()
        {
            _ = _list.Scroll.Offset.Get();
            if (!_dragging || _gap < 0)
            {
                return;
            }

            int place = PlaceAt(_dragAt - BoxOrigin());
            if (place != _gap)
            {
                _gap = place;
                ShowGap();
            }
        }

        void INodeWatcher.DisabledChanged() { }

        // The top left of the box's border box in the window's logical pixels, the corner the drag's events measure from.
        private Vector2 BoxOrigin()
        {
            Rect box = _tree.WindowBoxOf(_box);
            return new Vector2(box.X, box.Y);
        }

        private ListMoveDrag BeginDrag(TKey k)
        {
            _ = Gather(k);
            (_dragKey, _dragging, _gap) = (k, true, -1);
            StartSliding();
            ShowMoving();
            return _dragValue!;
        }

        // Whether the drag moves the row of a key: the gathered rows, the selected rows when the dragged row is selected.
        private bool MovesKey(TKey k) => _moving.Count > 0 && (_movingSelected ? selection.PeekSelected(k) : Keys.Equals(k, _moving[0]));

        // The rows follow their shifts while a drag goes on and while they slide back after it (ListBoxOptions.MoveTransition): the
        // transition is set on the made rows, and on the rows made meanwhile (MakeRow), until items are written (ItemsChanged). A
        // drag that starts while rows slide back goes on from where they are.
        private void StartSliding()
        {
            if (_sliding || _settings.MoveTransition is null)
            {
                return;
            }

            _sliding = true;
            foreach (KeyValuePair<TKey, Row> pair in _rowOf)
            {
                Slide(pair.Value.Node, on: true);
            }
        }

        private void StopSliding()
        {
            if (!_sliding)
            {
                return;
            }

            _sliding = false;
            foreach (KeyValuePair<TKey, Row> pair in _rowOf)
            {
                Slide(pair.Value.Node, on: false);
            }
        }

        private void Slide(NodeHandle node, bool on)
        {
            if (_settings.MoveTransition is { } motion && _tree.Nodes.IsAlive(node))
            {
                _tree.SetTransition(node, NodeTransitions.Kind.Transform, on ? motion.Duration : TimeSpan.Zero, motion.Curve);
            }
        }

        // Writes the made rows' signals of the drag, at its start and at its end.
        private void ShowMoving()
        {
            foreach (KeyValuePair<TKey, Row> pair in _rowOf)
            {
                pair.Value.Moving?.Set(_dragging && MovesKey(pair.Key));
            }
        }

        // The pointer over the list: the place where the rows would go, by the middles of the items' rows, and the rows moved to show
        // it (question 29).
        private void DragOver(in DragEvent<ListMoveDrag> e)
        {
            int place = PlaceAt(e.Position);
            if (place != _gap)
            {
                // Items written during the drag stopped the slides; the next place starts them again.
                _gap = place;
                StartSliding();
                ShowGap();
            }
        }

        private void DragLeft(in DragEvent<ListMoveDrag> e)
        {
            if (_gap >= 0)
            {
                _gap = -1;
                ShowGap();
            }
        }

        private void Dropped(in DragEvent<ListMoveDrag> e)
        {
            int place = PlaceAt(e.Position);
            if (_dragging && HasKey(_dragKey))
            {
                (int first, int last) = Gather(_dragKey);
                _ = Ask(first, last, place);
            }
        }

        // The end of the drag, whichever way it ended: the rows go back to their places.
        private void EndDrag()
        {
            _dragging = false;
            _gap = -1;
            ShowGap();
            ShowMoving();
        }

        // The place among the items under a point in the box's border box: the index of the item whose row's first half holds the
        // point, or the index after an item whose second half does; the rows' positions are those of the layout, measured or
        // estimated, not moved by the gap.
        private int PlaceAt(Vector2 position)
        {
            if (_tree.VirtualHostOf(_box) is not { } host || host.Count == 0)
            {
                return 0;
            }

            Vector2 point = position + _list.Scroll.OffsetValue;
            float main = MainOf(point) - MainStart(host.Horizontal);
            int index = host.IndexAt(Math.Max(main, 0));
            if (Lines is { } lines)
            {
                // A grid view: the tile under the point along its line, by the halves of the tiles across (the owner's answer in Issue
                // #1095's comment 7906488679); past the line's last tile, after it. An item that takes the line goes by its halves along.
                IndexRange line = lines.LineOf(index);
                float cross = host.Horizontal ? point.Y : point.X;
                for (int r = line.Start; r < line.End; r++)
                {
                    int column = lines.ColumnOf(r);
                    if (column < 0)
                    {
                        break;
                    }

                    if (cross < lines.ColumnStart(column) + (lines.TileCross / 2))
                    {
                        return r;
                    }

                    if (r == line.End - 1)
                    {
                        return line.End;
                    }
                }
            }

            return main >= host.PositionOf(index) + (host.LengthOf(index) / 2) ? index + 1 : index;
        }

        private float MainOf(Vector2 point) => _settings.Orientation == SemanticsOrientation.Horizontal ? point.X : point.Y;

        // Where the rows start in the box's border box along the axis: past its border and its padding.
        private float MainStart(bool horizontal)
        {
            ref UiNode box = ref _tree.Nodes.GetRef(_box);
            float basis = box.Parent.IsNone ? 0 : _tree.Nodes.GetRef(box.Parent).Layout.Rect.Width;
            Edges border = box.Layout.Border;
            Edges padding = EdgeInsets.ResolveOrZero(box.Layout.Style.Padding, basis);
            return horizontal ? border.Left + padding.Left : border.Top + padding.Top;
        }

        // Moves the made rows to show the place, as Flutter's reorderable list opens a gap (widgets/reorderable_list.dart lines 1315 to
        // 1340): the rows between the dragged row and the place move by its length, toward where it was, and the dragged row moves to
        // the place. With no place, every row is back at its own.
        private void ShowGap()
        {
            foreach (KeyValuePair<TKey, Row> pair in _rowOf)
            {
                PlaceRow(pair.Value);
            }
        }

        // The shift of one made row for the drag's place; a row made while the drag goes on takes it too (MakeRow). In a grid view a row
        // moves to the tile one place before or after its own, and the dragged row to the tile of the place.
        private void PlaceRow(Row row)
        {
            float shift = 0;
            Vector2 tile = Vector2.Zero;
            if (
                _dragging
                && _gap >= 0
                && _tree.VirtualHostOf(_box) is { } host
                && TryIndexOf(_dragKey, out int dragged)
                && TryIndexOf(row.Key, out int index)
            )
            {
                float length = host.LengthOf(dragged);
                if (host.Tiles is { } lines && _tiles is not null)
                {
                    int to =
                        index == dragged
                            ? (
                                _gap < dragged ? _gap
                                : _gap > dragged + 1 ? _gap - 1
                                : dragged
                            )
                        : _gap <= index && index < dragged ? index + 1
                        : dragged < index && index < _gap ? index - 1
                        : index;
                    Rect from = lines.RectOf(index, host.Horizontal);
                    Rect at = lines.RectOf(to, host.Horizontal);
                    tile = new Vector2(at.X - from.X, at.Y - from.Y);
                }
                else if (index == dragged)
                {
                    shift =
                        _gap < dragged ? host.PositionOf(_gap) - host.PositionOf(dragged)
                        : _gap > dragged + 1 ? host.PositionOf(_gap) - length - host.PositionOf(dragged)
                        : 0;
                }
                else if (_gap <= index && index < dragged)
                {
                    shift = length;
                }
                else if (dragged < index && index < _gap)
                {
                    shift = -length;
                }
            }

            if (_tiles is null)
            {
                tile = _settings.Orientation == SemanticsOrientation.Horizontal ? new Vector2(shift, 0) : new Vector2(0, shift);
            }

            if (tile == Vector2.Zero && !row.Shifted)
            {
                return;
            }

            row.Shifted = tile != Vector2.Zero;
            Matrix3x2? move = tile == Vector2.Zero ? null : Matrix3x2.CreateTranslation(tile);
            if (_tree.Nodes.IsAlive(row.Node))
            {
                _tree.SetTransform(row.Node, move);
            }
        }
    }
}
