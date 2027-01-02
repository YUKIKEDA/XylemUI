using System.Numerics;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The moves of a data grid's columns by their headers (design §13.1, "列の順"; the owner's answers on Issue #1822's comments
/// 8088014485, 8088157260, 8088229329 and 8116220848): the keys that move the focused header's column one place, and the drag of a
/// header, which the other headers make room for. The grid asks the app for each move; the app's list of columns is the order.
/// </content>
public static partial class Primitive
{
    private sealed partial class TableGrid<T, TKey, TColumnKey>
    {
        // The scroll across while a drag is near the rows' box's left or right edge: the room that scrolls and the speed, as a drag
        // and drop's (design §7, "Drag and drop", "Auto-scroll at the edge"; the owner's answer on Issue #1822's comment 8116220848).
        private const float MoveScrollMax = 20;
        private const float MoveScrollSpeed = 50;

        // How the other headers slide to make room: WinUI's TableView, as its ListView's DragBetween
        // (TableView_ColumnReorder.cpp lines 523, 593 to 598, and 603 to 613).
        private static readonly TimeSpan SlideDuration = TimeSpan.FromMilliseconds(200);
        private static readonly Curve SlideCurve = Curve.CubicBezier(0.1f, 0.9f, 0.2f, 1.0f);

        // The headers that slide during a drag, whose transform follows its changes over SlideDuration.
        private readonly HashSet<NodeHandle> _sliding = [];

        // A press on a header that may drag it: the header, the pointer, and where the press came down, in the window.
        private HeaderCell? _movePressed;
        private int _movePointer;
        private Vector2 _movePressedAt;
        private float _movePointerX;

        // The drag: the header, its column's index before it, the indexes it can go to, and how far into the header the press came
        // down, across the header row.
        private HeaderCell? _moved;
        private int _moveFrom;
        private int _moveFirst;
        private int _moveLast;
        private float _moveGrab;
        private bool _movedClick;
        private MoveScroller? _moveScroller;
        private WindowFrames? _moveFrames;

        // Control, Shift, and the left arrow on a header: its column one place before.
        private void MovePrevious(in ActionEvent<DataGridActions.MoveColumnPrevious> e)
        {
            if (!MoveByKey(e.TargetNode, -1))
            {
                e.Propagate();
            }
        }

        private void MoveNext(in ActionEvent<DataGridActions.MoveColumnNext> e)
        {
            if (!MoveByKey(e.TargetNode, 1))
            {
                e.Propagate();
            }
        }

        // Asks to move a header's column one place: the key is the header's on every header of a grid whose columns move, moved or
        // not, as WinUI's TableView takes the chord (TableView_Keyboard.cpp lines 316 and 317). The column comes into view in its new
        // place, and its header keeps the focus.
        private bool MoveByKey(NodeHandle target, int step)
        {
            if (Moves is not { } moves || HeaderOf(target) is not { } header)
            {
                return false;
            }

            IReadOnlyList<TableColumn<T, TColumnKey>> list = _columnList;
            int from = IndexOfColumn(header.Key, list);
            int to = from + step;
            if (_moved is not null || from < 0 || !CanMove!(header.Key) || !MoveAllowed(from, to, list.Count))
            {
                return true;
            }

            float width = _cells.WidthValue(from);
            float position = step < 0 ? _cells.PositionValue(to) : _cells.PositionValue(from) + _cells.WidthValue(to);
            if (moves(header.Key, to))
            {
                RevealSpan(to, position, width);
            }

            return true;
        }

        // Whether a column may move from one index to another: within the columns, and not across the border of the frozen ones, so
        // that the same columns stay frozen (WinUI's TableView_ColumnReorder.cpp lines 47 to 65; WCT's DataGridColumnHeader.cs lines
        // 725 and 726). The border is the one the app sets, which holds while the frozen columns are too wide to stay.
        private bool MoveAllowed(int from, int to, int count)
        {
            if (to < 0 || to >= count || to == from)
            {
                return false;
            }

            int frozen = Math.Min(_cells.FrozenCount, count);
            return frozen == 0 || (from < frozen) == (to < frozen);
        }

        // The first and the last index a column can go to from its own.
        private (int First, int Last) MoveRange(int from, int count)
        {
            int frozen = Math.Min(_cells.FrozenCount, count);
            return frozen == 0 ? (0, count - 1)
                : from < frozen ? (0, frozen - 1)
                : (frozen, count - 1);
        }

        // A press on a header, not on its grip, may drag it.
        private void MoveDown(in PointerEvent e)
        {
            _movedClick = false;
            if (
                Moves is null
                || e.Button != PointerButton.Left
                || _moved is not null
                || _dragged is not null
                || GripOf(e.TargetNode) is not null
                || HeaderOf(e.TargetNode) is not { } header
                || !CanMove!(header.Key)
            )
            {
                _movePressed = null;
                return;
            }

            (_movePressed, _movePointer, _movePressedAt) = (header, e.PointerId, e.Position);

            // The headers follow their transforms from the press, from no shift: a transition jumps from no transform and from one it
            // has not drawn, and the frames before the drag starts draw them once, so that the first shift slides.
            foreach (HeaderCell other in _headerOf.Values)
            {
                if (other != header && _sliding.Add(other.Node))
                {
                    _ = new Element(Tree, other.Node).Transition(NodeProperties.Transform, SlideDuration, SlideCurve);
                    Tree.SetTransform(other.Node, Matrix3x2.Identity);
                }
            }
        }

        private void MoveMoved(in PointerEvent e)
        {
            if (e.PointerId != _movePointer || (_movePressed is null && _moved is null))
            {
                return;
            }

            _movePointerX = e.Position.X;
            if (_moved is null)
            {
                // Past the OS's drag size, in physical pixels, as a drag and drop (design §7, "Drag and drop").
                Vector2 moved = Vector2.Abs(e.Position - _movePressedAt) * e.Input.Frames.Scale;
                TextEditingSettings sizes = Tree.TextEditing;
                if (moved.X <= sizes.DragWidth && moved.Y <= sizes.DragHeight)
                {
                    return;
                }

                if (!StartMove(_movePressed!, e.Input.Frames))
                {
                    _movePressed = null;
                    return;
                }

                e.Capture(new Element(Tree, _moved!.Node));
            }

            e.StopPropagation();
            ShowMove();
            ScrollWhileMoving();
        }

        private void MoveUp(in PointerEvent e)
        {
            if (e.PointerId != _movePointer || e.Button != PointerButton.Left)
            {
                return;
            }

            _movePressed = null;
            if (_moved is not null)
            {
                e.StopPropagation();
                _movedClick = true;
                _movePointerX = e.Position.X;
                EndMove(drop: true);
            }
            else
            {
                StopSliding();
            }
        }

        // A lost capture ends the drag with no move.
        private void MoveLost(in PointerEvent e)
        {
            if (e.PointerId == _movePointer)
            {
                _movePressed = null;
                if (_moved is null)
                {
                    StopSliding();
                }

                EndMove(drop: false);
            }
        }

        // Escape during a drag.
        private void CancelMove(in ActionEvent<DataGridActions.CancelColumnMove> e)
        {
            if (_moved is null)
            {
                e.Propagate();
                return;
            }

            _movePressed = null;
            EndMove(drop: false);
        }

        // Whether the click that follows the up came after a drag, which sorts nothing; it is taken once.
        private bool TakeMovedClick()
        {
            bool moved = _movedClick;
            _movedClick = false;
            return moved;
        }

        // Starts the drag of a header whose column has somewhere to go; an editing cell commits at the drop (MoveColumn).
        private bool StartMove(HeaderCell header, WindowFrames frames)
        {
            IReadOnlyList<TableColumn<T, TColumnKey>> list = _columnList;
            int from = IndexOfColumn(header.Key, list);
            if (from < 0)
            {
                return false;
            }

            (int first, int last) = MoveRange(from, list.Count);
            if (first == last)
            {
                return false;
            }

            (_moved, _moveFrom, _moveFirst, _moveLast, _moveFrames) = (header, from, first, last, frames);
            _moveGrab = HeaderX(_movePressedAt.X) - Left(from);
            return true;
        }

        // The text of a column's header, which a screen reader reads as the column's name; null while the header is not made.
        public string? HeaderTextOf(TColumnKey columnKey) =>
            _headerOf.TryGetValue(columnKey, out HeaderCell? header) ? Tree.WindowOfPart(_header).AccessibleTextOf(header.Node) : null;

        // A pointer's place across the window in the header row's frame: the row moves with the rows' box's scroll.
        private float HeaderX(float windowX) => windowX - _moveFrames!.WindowBox(_header).X;

        // The start of a column's header across the header row as drawn: a frozen one is moved by the scroll to stay in view.
        private float Left(int index) => _cells.PositionValue(index) + (index < _cells.FrozenValue ? List.Scroll.OffsetValue.X : 0);

        // The index the dragged column would go to now: a header is passed once the pointer enters it (TableView_ColumnReorder.cpp
        // lines 641 to 652).
        private int MoveTarget()
        {
            float x = HeaderX(_movePointerX);
            int to = _moveFirst;
            for (int i = _moveFirst; i <= _moveLast; i++)
            {
                if (i == _moveFrom)
                {
                    continue;
                }

                float left = Left(i);
                bool passed = i < _moveFrom ? x >= left + _cells.WidthValue(i) : x > left;
                to += passed ? 1 : 0;
            }

            return to;
        }

        // Draws the drag: the dragged header follows the pointer within the columns it can go to, and each header it passed slides by
        // its width to the other side, to the place the column leaves.
        private void ShowMove()
        {
            if (_moved is not { } moved)
            {
                return;
            }

            int to = MoveTarget();
            float width = _cells.WidthValue(_moveFrom);
            foreach (HeaderCell header in _headerOf.Values)
            {
                if (header == moved || IndexOfColumn(header.Key, _columnList) is not (int index and >= 0))
                {
                    continue;
                }

                float shift =
                    index >= to && index < _moveFrom ? width
                    : index > _moveFrom && index <= to ? -width
                    : 0;
                if (_sliding.Add(header.Node))
                {
                    _ = new Element(Tree, header.Node).Transition(NodeProperties.Transform, SlideDuration, SlideCurve);
                }

                Tree.SetTransform(header.Node, Matrix3x2.CreateTranslation(shift, 0));
            }

            float start = Left(_moveFrom);
            float least = Math.Min(Left(_moveFirst), start);
            float most = Math.Max(Left(_moveLast) + _cells.WidthValue(_moveLast), start + width) - width;
            float x = Math.Clamp(HeaderX(_movePointerX) - _moveGrab, least, most);
            Tree.SetTransform(moved.Node, Matrix3x2.CreateTranslation(x - start, 0));
        }

        // The headers stop following their transforms and go back to their places at once.
        private void StopSliding()
        {
            foreach (NodeHandle node in _sliding)
            {
                if (Tree.Nodes.IsAlive(node))
                {
                    _ = new Element(Tree, node).Transition(NodeProperties.Transform, TimeSpan.Zero);
                    Tree.SetTransform(node, Matrix3x2.Identity);
                }
            }

            _sliding.Clear();
        }

        // Ends the drag: the headers go back to their places at once, and a drop asks for the move of the column to where it would
        // go, once the editing cell commits.
        private void EndMove(bool drop)
        {
            if (_moved is not { } moved)
            {
                return;
            }

            int to = drop ? MoveTarget() : _moveFrom;
            _moved = null;
            _moveFrames = null;
            StopMoveScroller();
            StopSliding();
            if (Tree.Nodes.IsAlive(moved.Node))
            {
                Tree.SetTransform(moved.Node, Matrix3x2.Identity);
            }

            if (to != _moveFrom && MoveAllowed(_moveFrom, to, _columnList.Count))
            {
                _ = Moves!(moved.Key, to);
            }
        }

        // How far the pointer is into the room at the left or the right edge of the rows' box, at most MoveScrollMax: negative at
        // the left, positive at the right, 0 elsewhere.
        private float PastMoveEdge()
        {
            Rect box = _moveFrames!.WindowBox(_body);
            float left = _movePointerX - box.X;
            float right = box.X + box.Width - _movePointerX;
            return left < MoveScrollMax ? Math.Max(left, 0) - MoveScrollMax
                : right < MoveScrollMax ? MoveScrollMax - Math.Max(right, 0)
                : 0;
        }

        private void ScrollWhileMoving()
        {
            if (_moved is not null && PastMoveEdge() != 0)
            {
                _moveScroller ??= new MoveScroller(this);
                Tree.WindowOfPart(_header).Animations.Add(_moveScroller);
            }
        }

        // Scrolls across while the drag is at an edge; false when it scrolls no more, which stops the ticks until the pointer moves.
        private bool ScrollAtMoveEdge(TimeSpan elapsed)
        {
            float past = _moved is null ? 0 : PastMoveEdge();
            if (past == 0)
            {
                return false;
            }

            // The first tick starts the clock.
            if (elapsed == TimeSpan.Zero)
            {
                return true;
            }

            Vector2 offset = List.Scroll.OffsetValue;
            List.Scroll.ScrollTo(offset with { X = offset.X + (past * MoveScrollSpeed * (float)elapsed.TotalSeconds) });
            if (List.Scroll.OffsetValue == offset)
            {
                return false;
            }

            ShowMove();
            return true;
        }

        private void StopMoveScroller()
        {
            if (_moveScroller is not null)
            {
                _moveScroller.Since = null;
                _moveScroller.LeaveClock();
            }
        }

        // The scroll at an edge, on the window's animation list.
        private sealed class MoveScroller(TableGrid<T, TKey, TColumnKey> grid) : Ticking
        {
            public TimeSpan? Since { get; set; }

            internal override bool Tick(TimeSpan now)
            {
                TimeSpan elapsed = Since is { } since ? now - since : TimeSpan.Zero;
                Since = now;
                bool runs = grid.ScrollAtMoveEdge(elapsed);
                if (!runs)
                {
                    Since = null;
                }

                return runs;
            }
        }
    }
}
