using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The widths of the columns beside a timeline's time, which the user changes as a table's (design §13.1, "予定表のタイムライン",
/// "左の欄"): a drag of the end of a column's head, a double press there, and the keys of a table's header.
/// </content>
public static partial class Primitive
{
    private sealed partial class ScheduleState<TKey>
    {
        private sealed partial class TimelineRows
        {
            // The narrowest the user makes a column: a row can still be told.
            private const float LeastWidth = 40;

            // The band at the end of a head that a press drags from, and the keys' steps: a table's.
            private const float GripWidth = 8;
            private const float KeyStep = 10;
            private const float LargeKeyStep = 40;

            // By column, the head made and its grip; none for one that is not made or whose width the app keeps.
            private readonly NodeHandle[] _columnHeads;
            private readonly NodeHandle[] _grips;
            private NodeHandle _headRow;

            // The column whose head Tab stops at; -1 when the user can change none.
            private int _columnStop = -1;

            // The column whose head takes the focus once the scroll makes it, or -1.
            private int _columnAwaited = -1;

            // The drag under way: its column, or -1, its pointer, where it began, and the column's width and widest then.
            private int _dragged = -1;
            private int _pointerId;
            private float _pressedAt;
            private float _from;
            private float _widest;

            private BurstAnnouncer? _widthAnnouncer;
            private int _toldColumn;
            private float _toldWidth;

            private bool CanResize(int column) => column == 0 ? _options.IsResourceNameResizable : _options.ResourceColumns[column - 1].IsResizable;

            private Signal<float> WidthOf(int column) => column == 0 ? _options.ResourceNameWidth : _options.ResourceColumns[column - 1].Width;

            private string ColumnName(int column, PrimitiveStrings strings) =>
                column == 0 ? strings.ScheduleResourceNameLabel : _options.ResourceColumns[column - 1].Header;

            // The place of a column's head. The texts are read with each row, so that only one whose width the keys change is read.
            private Element ColumnHead(int column)
            {
                Element text = Elements.Text(column == 0 ? string.Empty : _options.ResourceColumns[column - 1].Header).TextTrimming(TextTrimming.End);
                if (!CanResize(column))
                {
                    Element kept = Box(text);
                    _tree.SetPartAccessibility(kept.Node, new AccessibilityInfo { Excluded = true });
                    _s.Tell(kept, SchedulePart.TimelineColumnHeader);
                    return kept;
                }

                Element grip = Box().Absolute(null, 0, 0, 0).Width(GripWidth).Cursor(CursorKind.ResizeEW);
                _s.Tell(grip, SchedulePart.TimelineColumnGrip);
                Element cell = Box(text).Focusable().TabStop(false);
                _tree.AppendChild(cell.Node, grip.Node);
                _tree.SetPartAccessibility(text.Node, new AccessibilityInfo { Excluded = true });
                _ = Effect.Create(() =>
                    _tree.SetPartAccessibility(
                        cell.Node,
                        new AccessibilityInfo { Role = SemanticsRole.ColumnHeader, Name = ColumnName(column, _s._strings.Get()) }
                    )
                );
                _s.Tell(cell, SchedulePart.TimelineColumnHeader);
                (_columnHeads[column], _grips[column]) = (cell.Node, grip.Node);
                Scope.OnCleanup(() =>
                {
                    if (_columnHeads[column] == cell.Node)
                    {
                        (_columnHeads[column], _grips[column]) = (default, default);
                        SyncColumnStop();
                    }
                });
                SyncColumnStop();
                return cell;
            }

            // Gives the row of the heads what changes the widths.
            private void TakeWidths(Element head)
            {
                _headRow = head.Node;
                _columnStop = NextColumn(-1, 1);
                if (_columnStop < 0)
                {
                    return;
                }

                _widthAnnouncer = BurstAnnouncer.Use(_tree, AnnouncePriority.Normal, strings =>
                    strings.ColumnWidthMessage(ColumnName(_toldColumn, strings), (int)MathF.Round(_toldWidth))
                );
                _ = head.Focusable()
                    .PartKeyContext(PrimitiveKeyBindings.TableHeaderContext)
                    .OnActionsOf<TableAction>(ActOnColumn)
                    .On(PointerEventKind.Down, EventPhase.Bubble, GripDown)
                    .On(PointerEventKind.Move, EventPhase.Bubble, GripMoved)
                    .On(PointerEventKind.Up, EventPhase.Bubble, GripUp)
                    .On(PointerEventKind.Cancel, EventPhase.Bubble, GripCancel);
                SyncColumnStop();

                // Read through two computed values, this runs after the cells of a new range are made (Table.Header.cs).
                Computed<IndexRange> range = Computed.Create(() =>
                {
                    _ = _cells.Frozen.Get();
                    return _cells.Range.Get();
                });
                Computed<IndexRange> made = Computed.Create(range.Get);
                _ = Effect.Create(() =>
                {
                    _ = made.Get();
                    if (_columnAwaited >= 0 && !_columnHeads[_columnAwaited].IsNone)
                    {
                        _ = _tree.WindowOfPart(_s._root).Focus.Focus(_columnHeads[_columnAwaited]);
                    }

                    _columnAwaited = -1;
                });
            }

            // The next column the user can change, or -1.
            private int NextColumn(int column, int sign)
            {
                column += sign;
                while (column >= 0 && column < _besides && !CanResize(column))
                {
                    column += sign;
                }

                return column < _besides ? column : -1;
            }

            // One head is a stop of Tab; the row of the heads is while that head is not made, as in a view too narrow to keep the columns.
            private void SyncColumnStop()
            {
                bool isMade = false;
                for (int i = 0; i < _besides; i++)
                {
                    if (!_columnHeads[i].IsNone && _tree.Nodes.IsAlive(_columnHeads[i]))
                    {
                        _tree.SetTabStop(_columnHeads[i], i == _columnStop);
                        isMade |= i == _columnStop;
                    }
                }

                if (_columnStop >= 0 && _tree.Nodes.IsAlive(_headRow))
                {
                    _tree.SetTabStop(_headRow, !isMade);
                }
            }

            private bool ColumnFocusIn(NodeHandle node)
            {
                if (_columnStop >= 0 && node == _headRow)
                {
                    FocusColumn(_columnStop);
                    return true;
                }

                int column = Array.IndexOf(_columnHeads, node);
                if (column < 0)
                {
                    return false;
                }

                _columnStop = column;
                SyncColumnStop();
                return true;
            }

            private void FocusColumn(int column)
            {
                if (column < 0)
                {
                    return;
                }

                if (_cells.Frozen.Get() == 0)
                {
                    float start = _cells.PositionOf(column);
                    float width = _list.Scroll.Viewport.Get().Width;
                    System.Numerics.Vector2 offset = _list.Scroll.OffsetValue;
                    float x = Math.Min(Math.Max(offset.X, _cells.PositionOf(column + 1) - width), start);
                    _list.Scroll.ScrollTo(offset with { X = x });
                }

                if (_columnHeads[column].IsNone)
                {
                    _columnAwaited = column;
                }
                else
                {
                    _ = _tree.WindowOfPart(_s._root).Focus.Focus(_columnHeads[column]);
                }
            }

            private void ActOnColumn(in ActionEvent<TableAction> e)
            {
                int column = Array.IndexOf(_columnHeads, e.TargetNode);
                if (column < 0)
                {
                    e.Propagate();
                    return;
                }

                switch (e.Action.Step)
                {
                    case TableStep.Previous:
                        FocusColumn(NextColumn(column, -1));
                        break;
                    case TableStep.Next:
                        FocusColumn(NextColumn(column, 1));
                        break;
                    case TableStep.First:
                        FocusColumn(NextColumn(-1, 1));
                        break;
                    case TableStep.Last:
                        FocusColumn(NextColumn(_besides, -1));
                        break;
                    case TableStep.Narrow or TableStep.Widen:
                        float step = e.Action.Large ? LargeKeyStep : KeyStep;
                        Begin(column);
                        SetWidth(column, _from + (e.Action.Step == TableStep.Narrow ? -step : step));

                        // The column has it from the next flush on.
                        (_toldColumn, _toldWidth) = (column, WidthOf(column).Peek());
                        _widthAnnouncer?.Changed();
                        break;
                    default:
                        e.Propagate();
                        break;
                }
            }

            // Takes the width a change begins at, and the widest it makes: the time keeps half of the view.
            private void Begin(int column)
            {
                _from = _cells.WidthOf(column);
                _widest = Math.Max(LeastWidth, _from + (_list.Scroll.Viewport.Get().Width / 2) - _beside.Get());
            }

            // A width the app or a smaller window put past a limit stays until the user moves it back.
            private void SetWidth(int column, float width) =>
                WidthOf(column).Set(Math.Clamp(width, Math.Min(_from, LeastWidth), Math.Max(_from, _widest)));

            private void GripDown(in PointerEvent e)
            {
                int column = Array.IndexOf(_grips, e.TargetNode);
                if (column < 0 || e.Button != PointerButton.Left || _dragged >= 0)
                {
                    return;
                }

                e.StopPropagation();
                Begin(column);
                if (e.ClickCount == 2)
                {
                    SetWidth(column, _cells.MeasuredWidth(column));
                    return;
                }

                e.Capture(new Element(_tree, e.TargetNode));
                (_dragged, _pointerId, _pressedAt) = (column, e.PointerId, e.Position.X);
            }

            private void GripMoved(in PointerEvent e)
            {
                if (_dragged >= 0 && e.PointerId == _pointerId)
                {
                    e.StopPropagation();
                    SetWidth(_dragged, _from + e.Position.X - _pressedAt);
                }
            }

            private void GripUp(in PointerEvent e)
            {
                if (_dragged >= 0 && e.PointerId == _pointerId && e.Button == PointerButton.Left)
                {
                    e.StopPropagation();
                    _dragged = -1;
                }
            }

            // A lost capture ends the drag as a release does.
            private void GripCancel(in PointerEvent e)
            {
                if (_dragged >= 0 && e.PointerId == _pointerId)
                {
                    _dragged = -1;
                }
            }
        }
    }
}
