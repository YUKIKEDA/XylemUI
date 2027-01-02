using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The header of a table (design §13.1, "Table", "The header row"; the answers to questions 5, 7, 10 to 12 of row B4's seventh PR).
/// </content>
public static partial class Primitive
{
    private sealed partial class TableGrid<T, TKey, TColumnKey>
    {
        // The band at a header's right edge that a press drags the column's width from, in logical pixels: a split view's band's
        // default thickness (SplitViewOptions.HitThickness).
        private const float GripWidth = 8;

        // How many times the keyboard step a key with Shift changes a width: WinUI's resize gripper's (ResizeGripper.cpp line 20).
        private const float LargeSteps = 4;

        private static readonly AccessibilityInfo NoHeaderNode = new() { Role = SemanticsRole.None };

        private readonly Dictionary<TColumnKey, HeaderCell> _headerOf = [];
        private readonly Dictionary<NodeHandle, HeaderCell> _headerAt = [];
        private readonly Dictionary<NodeHandle, HeaderCell> _gripAt = [];
        private NodeHandle _header;

        // The header Tab stops at: the one focused last, else the first column's.
        private TColumnKey _headerStop = default!;
        private bool _hasHeaderStop;
        private NodeHandle _stopNode;

        // The column whose header takes the focus once the range makes it (FocusColumn).
        private TColumnKey _focusLater = default!;
        private bool _hasFocusLater;

        // A drag of a header's edge.
        private HeaderCell? _dragged;
        private int _pointerId;
        private float _pressedAt;

        // The column whose width the keys change (design §13.1, round 2's question 6), and the widths from before.
        private HeaderCell? _resizing;

        // The announcements of the widths the keys give: the last header and width told, the width before a change that Esc puts back,
        // and the header whose fit waits for its measured width.
        private BurstAnnouncer? _widthAnnouncer;
        private HeaderCell? _toldHeader;
        private float _toldWidth;
        private float _widthBefore;
        private HeaderCell? _fitAsked;
        private ColumnWidth[] _before = [];
        private IReadOnlyList<TableColumn<T, TColumnKey>>? _beforeList;

        // Makes the header: a row of the cells of the columns' range, in a box that cuts it at the table's width; the row follows the
        // box of the rows across. The row is no node of the accessibility tree, so that the column headers sit in the table itself:
        // as a row, AccessKit gives UIA a nameless data item, which NVDA read on entering the table (design §13.1, "Table", "The
        // header row"; the owner's decision on PR #1475). WinUI's TableView has a peer for each column header and none for their row
        // (TableViewColumnHeaderAutomationPeer.cpp).
        private Element MakeHeader()
        {
            Element row = Box().VirtualCells(_cells, _columns, ColumnKey, MakeHeaderCell);
            _header = row.Node;
            Tree.SetStyle(_header, Tree.WrittenStyleOf(_header) with { FlexShrink = 0 });
            Tree.SetPartAccessibility(_header, NoHeaderNode);
            _ = row.Focusable()
                .PartKeyContext(
                    HeaderKeyContext is { } more ? PrimitiveKeyBindings.TableHeaderContext + " " + more : PrimitiveKeyBindings.TableHeaderContext
                )
                .OnActionsOf<TableAction>(Act)
                .OnAction<DataGridActions.SortColumn>(SortFocused)
                .OnAction<DataGridActions.ClearSort>(ClearSortOf)
                .OnAction<DataGridActions.OpenFilter>(OpenFilterOf)
                .OnAction<DataGridActions.ClearFilter>(ClearFilterOf)
                .OnAction<DataGridActions.ClearAllFilters>(ClearFiltersOf)
                .OnAction<DataGridActions.MoveColumnPrevious>(MovePrevious)
                .OnAction<DataGridActions.MoveColumnNext>(MoveNext)
                .OnAction<DataGridActions.CancelColumnMove>(CancelMove)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, HeaderFocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, HeaderFocusOut)
                .On(PointerEventKind.Down, EventPhase.Bubble, GripDown)
                .On(PointerEventKind.Move, EventPhase.Bubble, GripMoved)
                .On(PointerEventKind.Up, EventPhase.Bubble, GripUp)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, GripCancel)
                .On(PointerEventKind.Down, EventPhase.Bubble, MoveDown)
                .On(PointerEventKind.Move, EventPhase.Bubble, MoveMoved)
                .On(PointerEventKind.Up, EventPhase.Bubble, MoveUp)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, MoveLost);
            _ = Effect.Create(() => Tree.SetTransform(_header, Matrix3x2.CreateTranslation(-List.Scroll.Offset.Get().X, 0)));
            _ = Effect.Create(ChooseHeaderStop);
            _widthAnnouncer = BurstAnnouncer.Use(Tree, AnnouncePriority.Normal, WidthText);

            // The range's readers make the headers of a column scrolled into view in the flush that follows the scroll. This effect
            // reads the range through two computed values, so that it is deeper than the header row's cells, and runs after them in
            // the same cycle of the flush: the header takes the focus in the frame of the key, before the layout (question 7).
            Computed<IndexRange> range = Computed.Create(() =>
            {
                _ = _columns.Get();
                return _cells.Range.Get();
            });
            Computed<IndexRange> made = Computed.Create(range.Get);
            _ = Effect.Create(() =>
            {
                _ = made.Get();
                FocusLater();
            });
            Element clip = Box(row).Overflow(Overflow.Clip, Overflow.Visible);
            if (_options.HeaderRow is not { } look)
            {
                return clip;
            }

            Element header = look(clip);
            ErrorNode.Verify(Tree, header, "The header a table's look makes must be a node of the same window with no parent.");
            return header;
        }

        // The direction of a table's header, which sorts nothing, and its filter, which hides nothing.
        private static readonly IReadOnlySignal<SortDirection?> Unsorted = Signal.Create<SortDirection?>(null);
        private static readonly IReadOnlySignal<bool> Unfiltered = Signal.Create(false);

        // Whether a node is the ancestor or under it.
        private bool Within(NodeHandle node, NodeHandle ancestor)
        {
            for (NodeHandle at = node; !at.IsNone; at = Tree.Nodes.GetRef(at).Parent)
            {
                if (at == ancestor)
                {
                    return true;
                }
            }

            return false;
        }

        // The direction assistive technology reads on a sorted column's header.
        private static SemanticsSortDirection SemanticsOf(SortDirection direction) =>
            direction == SortDirection.Ascending ? SemanticsSortDirection.Ascending : SemanticsSortDirection.Descending;

        // The header TableOptions.HeaderCell makes around a header's content and its grip (design §13.1, "Table", "The table's
        // looks"); a row of the two when the options give no look.
        private Element LookHeader(Element content, Element grip, Element filter, TColumnKey columnKey)
        {
            if (_options.HeaderCell is not { } look)
            {
                return filter.IsNone ? Row(content, grip) : Row(content, filter, grip);
            }

            Element cell = look(
                new TableHeaderLook(content, grip, IsLast(columnKey), _meetsEnd!, SortOf?.Invoke(columnKey) ?? Unsorted)
                {
                    Filter = filter,
                    IsFiltered = FilteredOf?.Invoke(columnKey) ?? Unfiltered,
                }
            );
            ErrorNode.Verify(Tree, cell, "The header a table's look makes must be a node of the same window with no parent.");
            return cell;
        }

        private Element MakeHeaderCell(IReadOnlySignal<TableColumn<T, TColumnKey>> column)
        {
            TableColumn<T, TColumnKey> made = column.Get();
            Element content = made.Header();
            ErrorNode.Verify(Tree, content, "The header of a table's column must be a node of the same window with no parent.");
            Element grip = Box();
            Tree.SetStyle(
                grip.Node,
                Tree.WrittenStyleOf(grip.Node) with
                {
                    Position = Position.Absolute,
                    Inset = new EdgeInsets<LengthPercentageAuto>(
                        LengthPercentageAuto.Auto,
                        LengthPercentageAuto.Px(0),
                        LengthPercentageAuto.Px(0),
                        LengthPercentageAuto.Px(0)
                    ),
                    Width = Length.Px(GripWidth),
                }
            );
            _ = Effect.Create(() => grip.Cursor(column.Get().IsResizable ? CursorKind.ResizeEW : CursorKind.Arrow));
            Element filter = FilterButton?.Invoke(made.Key) ?? default;
            Element cell = LookHeader(content, grip, filter, made.Key).Focusable();
            var header = new HeaderCell(made.Key, cell.Node, grip.Node);
            _headerOf[made.Key] = header;
            _headerAt[cell.Node] = header;
            _gripAt[grip.Node] = header;
            TColumnKey columnKey = made.Key;
            NodeHandle node = cell.Node;
            IReadOnlySignal<SortDirection?>? sorted = SortOf?.Invoke(columnKey);
            IReadOnlySignal<bool>? filtered = filter.IsNone ? null : FilteredOf?.Invoke(columnKey);
            _ = Effect.Create(() =>
            {
                AccessibilityInfo info = InfoOf(_headerInfo, SemanticsRole.ColumnHeader, IndexOfColumn(columnKey, _columns.Get()));
                if (sorted?.Get() is { } direction && info.Table is { } table)
                {
                    info = info with { Table = table with { SortDirection = SemanticsOf(direction) } };
                }

                // A filtered column's header is read with its state after its name (design §13.1, "絞り込みの形").
                if (filtered?.Get() == true)
                {
                    info = info with { Description = _strings!.Get().FilteredStateLabel };
                }

                Tree.SetPartAccessibility(node, info);
            });
            if (Sorts is { } sorts)
            {
                NodeHandle gripNode = grip.Node;
                NodeHandle filterNode = filter.Node;
                _ = cell.On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) =>
                {
                    // The click that ends a drag of the header moved the column, and sorts nothing; nor does a press of the filter button.
                    if (
                        e.ClickCount > 0
                        && !Within(e.TargetNode, gripNode)
                        && (filterNode.IsNone || !Within(e.TargetNode, filterNode))
                        && !TakeMovedClick()
                    )
                    {
                        sorts(columnKey, (e.Modifiers & KeyModifiers.Shift) != 0);
                    }
                });
            }

            if (_options.ColumnMenu is { } menu)
            {
                _ = cell.ContextMenu(() => menu(columnKey));
            }

            HeaderMade?.Invoke(columnKey, cell);

            Tree.SetTabStop(node, false);
            Scope.OnCleanup(() =>
            {
                if (_headerOf.TryGetValue(columnKey, out HeaderCell? kept) && kept == header)
                {
                    _ = _headerOf.Remove(columnKey);
                }

                _ = _headerAt.Remove(node);
                _ = _gripAt.Remove(header.Grip);
                if (_stopNode == node)
                {
                    _stopNode = default;
                }

                if (_resizing == header)
                {
                    EndResizing(keep: true);
                }

                if (_moved == header)
                {
                    EndMove(drop: false);
                }

                _ = _sliding.Remove(node);

                ShowHeaderStop();
            });
            ShowHeaderStop();
            return cell;
        }

        // The header Tab stops at: the one focused last while its column is there, else the first column's.
        private void ChooseHeaderStop()
        {
            IReadOnlyList<TableColumn<T, TColumnKey>> list = _columns.Get();
            if (_hasHeaderStop && IndexOfColumn(_headerStop, list) < 0)
            {
                (_headerStop, _hasHeaderStop) = (default!, false);
            }

            ShowHeaderStop();
        }

        // The column menu's "並べ替えを解除" on a header of a data grid.
        private void ClearSortOf(in ActionEvent<DataGridActions.ClearSort> e)
        {
            if (ClearsSort is not { } clears || HeaderOf(e.TargetNode) is not { } header || !clears(header.Key))
            {
                e.Propagate();
            }
        }

        // Alt+Down and the column menu's "絞り込み…" on a header of a data grid open its column's filter.
        private void OpenFilterOf(in ActionEvent<DataGridActions.OpenFilter> e)
        {
            if (OpensFilter is not { } opens || HeaderOf(e.TargetNode) is not { } header || !opens(header.Key))
            {
                e.Propagate();
            }
        }

        // The column menu's "絞り込みを解除" on a header of a data grid.
        private void ClearFilterOf(in ActionEvent<DataGridActions.ClearFilter> e)
        {
            if (ClearsFilter is not { } clears || HeaderOf(e.TargetNode) is not { } header || !clears(header.Key))
            {
                e.Propagate();
            }
        }

        // The column menu's "すべての絞り込みを解除" on a header of a data grid.
        private void ClearFiltersOf(in ActionEvent<DataGridActions.ClearAllFilters> e)
        {
            if (ClearsFilters is not { } clears || HeaderOf(e.TargetNode) is null || !clears())
            {
                e.Propagate();
            }
        }

        // Enter or Space on a header of a data grid sorts by its column.
        private void SortFocused(in ActionEvent<DataGridActions.SortColumn> e)
        {
            if (Sorts is { } sorts && HeaderOf(e.TargetNode) is { } header)
            {
                sorts(header.Key, e.Action.Extend);
            }
            else
            {
                e.Propagate();
            }
        }

        private bool TryHeaderStop(out TColumnKey columnKey)
        {
            if (_hasHeaderStop)
            {
                columnKey = _headerStop;
                return true;
            }

            IReadOnlyList<TableColumn<T, TColumnKey>> list = _columnList;
            columnKey = list.Count > 0 ? list[0].Key : default!;
            return list.Count > 0;
        }

        // Marks the stop: its header when it is made, else the header row, whose focus goes on to it (HeaderFocusIn).
        private void ShowHeaderStop()
        {
            NodeHandle stop =
                TryHeaderStop(out TColumnKey columnKey) && _headerOf.TryGetValue(columnKey, out HeaderCell? header) ? header.Node : default;
            if (stop != _stopNode)
            {
                if (Tree.Nodes.IsAlive(_stopNode))
                {
                    Tree.SetTabStop(_stopNode, false);
                }

                _stopNode = stop;
                if (!stop.IsNone)
                {
                    Tree.SetTabStop(stop, true);
                }
            }

            if (Tree.Nodes.IsAlive(_header))
            {
                Tree.SetTabStop(_header, stop.IsNone && _columnList.Count > 0);
            }
        }

        private void HeaderFocusIn(in FocusEvent e)
        {
            if (e.TargetNode == _header)
            {
                // Tab while the stop's header is not made: the focus goes on to it, which the box scrolls into view.
                if (TryHeaderStop(out TColumnKey stop) && IndexOfColumn(stop, _columnList) is int index and >= 0)
                {
                    FocusColumn(index);
                }

                return;
            }

            if (HeaderOf(e.TargetNode) is { } header)
            {
                (_headerStop, _hasHeaderStop) = (header.Key, true);
                ShowHeaderStop();
                if (!e.IsWindowReturn && IndexOfColumn(header.Key, _columnList) is int at and >= 0)
                {
                    RevealColumn(at);
                }
            }
        }

        // The focus leaving the header whose width the keys change keeps the width.
        private void HeaderFocusOut(in FocusEvent e)
        {
            if (_resizing is { } resizing && e.TargetNode == resizing.Node)
            {
                EndResizing(keep: true);
            }
        }

        // Focuses a column's header, scrolling the box of the rows so that the column shows: the range then makes the header at once.
        private void FocusColumn(int index)
        {
            IReadOnlyList<TableColumn<T, TColumnKey>> list = _columnList;
            RevealColumn(index);
            if (_headerOf.TryGetValue(list[index].Key, out HeaderCell? header))
            {
                _hasFocusLater = false;
                _ = Tree.WindowOfPart(_header).Focus.Focus(header.Node);
            }
            else
            {
                (_focusLater, _hasFocusLater) = (list[index].Key, true);
            }
        }

        // Focuses the header FocusColumn asked for, now that the range made it; a column the range did not make loses the ask.
        private void FocusLater()
        {
            if (!_hasFocusLater)
            {
                return;
            }

            _hasFocusLater = false;
            if (_headerOf.TryGetValue(_focusLater, out HeaderCell? header))
            {
                _ = Tree.WindowOfPart(_header).Focus.Focus(header.Node);
            }

            _focusLater = default!;
        }

        // Scrolls the box across as little as shows the whole column, its start when it is wider than the viewport; a data grid's
        // current cell scrolls its column into view too (DataGridState).
        public void RevealColumn(int index)
        {
            if (index < _cells.CountValue)
            {
                RevealSpan(index, _cells.PositionValue(index), _cells.WidthValue(index));
            }
        }

        // Scrolls so that the column at an index shows, at a position across the row and of a width: its own, or those it takes when
        // it moves (MoveByKey), before the layout places it there.
        private void RevealSpan(int index, float position, float size)
        {
            // A frozen column stays where it is; another comes into the part of the viewport past the frozen ones (design §3.4, "先頭の列の
            // 固定", derived).
            int frozen = _cells.FrozenValue;
            if (index < frozen)
            {
                return;
            }

            float start = RowsStart() + position;
            float end = start + size;
            Vector2 offset = List.Scroll.OffsetValue;
            float width = List.Scroll.ViewportValue.Width;
            float before = frozen == 0 ? 0 : _cells.PositionValue(frozen);
            float x = offset.X;
            if (end - width > x)
            {
                x = end - width;
            }

            if (start - before < x)
            {
                x = start - before;
            }

            if (x != offset.X)
            {
                List.Scroll.ScrollTo(new Vector2(x, offset.Y));
            }
        }

        private HeaderCell? HeaderOf(NodeHandle node)
        {
            for (NodeHandle at = node; !at.IsNone && at != _header; at = Tree.Nodes.GetRef(at).Parent)
            {
                if (_headerAt.TryGetValue(at, out HeaderCell? header))
                {
                    return header;
                }
            }

            return null;
        }

        // An action of the header, from the focused header or the header the column menu opened from.
        private void Act(in ActionEvent<TableAction> e)
        {
            IReadOnlyList<TableColumn<T, TColumnKey>> list = _columnList;
            if (HeaderOf(e.TargetNode) is not { } header || IndexOfColumn(header.Key, list) is not (int index and >= 0))
            {
                e.Propagate();
                return;
            }

            TableColumn<T, TColumnKey> column = list[index];
            TableAction action = e.Action;
            float step = _options.KeyboardStep * (action.Large ? LargeSteps : 1);
            switch (action.Step)
            {
                case TableStep.Previous:
                    FocusColumn(Math.Max(0, index - 1));
                    break;
                case TableStep.Next:
                    FocusColumn(Math.Min(list.Count - 1, index + 1));
                    break;
                case TableStep.First:
                    FocusColumn(0);
                    break;
                case TableStep.Last:
                    FocusColumn(list.Count - 1);
                    break;
                case TableStep.Narrow or TableStep.Widen when column.IsResizable:
                    Step(list, index, action.Step == TableStep.Narrow ? -step : step);
                    break;
                case TableStep.Resize when column.IsResizable:
                    StartResizing(header, list);
                    break;
                case TableStep.Fit when column.IsResizable:
                    _fitAsked = header;
                    Fit(column);
                    break;
                case TableStep.Commit when _resizing is not null:
                    EndResizing(keep: true);
                    break;
                case TableStep.Cancel when _resizing is not null:
                    EndResizing(keep: false);
                    break;
                default:
                    e.Propagate();
                    break;
            }
        }

        // Changes a column's width by one step of the keys.
        private void Step(IReadOnlyList<TableColumn<T, TColumnKey>> list, int index, float delta)
        {
            if (BeginChange(list))
            {
                float width = ChangeBy(index, delta);
                EndChange();
                TellWidth(_headerOf.GetValueOrDefault(list[index].Key), width);
            }
        }

        // Announces the width the keys gave a column (row AX5); a drag's is not announced.
        private void TellWidth(HeaderCell? header, float width)
        {
            if (header is not null)
            {
                (_toldHeader, _toldWidth) = (header, width);
                _widthAnnouncer?.Changed();
            }
        }

        // The header's name and the width in whole pixels, as WinUI's TableView reads them (TableView_Keyboard.cpp lines 179 to 204).
        private string WidthText(PrimitiveStrings strings) =>
            strings.ColumnWidthMessage(Tree.WindowOfPart(_header).AccessibleTextOf(_toldHeader!.Node), (int)MathF.Round(_toldWidth));

        // Starts changing a column's width from the keys: the header's row takes the keys of the change until Enter, Esc, or the
        // focus leaving the header.
        private void StartResizing(HeaderCell header, IReadOnlyList<TableColumn<T, TColumnKey>> list)
        {
            EndResizing(keep: true);
            if (_before.Length < list.Count)
            {
                _before = new ColumnWidth[list.Count];
            }

            for (int i = 0; i < list.Count; i++)
            {
                _before[i] = list[i].Width.Get();
            }

            (_resizing, _beforeList) = (header, list);
            _widthBefore = _cells.WidthOf(IndexOfColumn(header.Key, list));
            Tree.SetKeyContext(_header, PrimitiveKeyBindings.TableHeaderContext + " " + PrimitiveKeyBindings.ResizingContext, part: true);
            if (Tree.WindowOfPart(_header).Focus.Focused != header.Node)
            {
                _ = Tree.WindowOfPart(_header).Focus.Focus(header.Node);
            }
        }

        // Ends the change from the keys, keeping its widths or putting back those from before.
        private void EndResizing(bool keep)
        {
            if (_resizing is null)
            {
                return;
            }

            if (!keep && _beforeList is { } list && ReferenceEquals(list, _columnList))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    list[i].Width.Set(_before[i]);
                }

                if (IndexOfColumn(_resizing.Key, list) is int index and >= 0 && _cells.WidthOf(index) != _widthBefore)
                {
                    TellWidth(_resizing, _widthBefore);
                }
            }

            (_resizing, _beforeList) = (null, null);
            if (Tree.Nodes.IsAlive(_header))
            {
                Tree.SetKeyContext(_header, PrimitiveKeyBindings.TableHeaderContext, part: true);
            }
        }

        // A press on a header's edge drags the column's width; a second press of a double click fits it to the cells made.
        private void GripDown(in PointerEvent e)
        {
            if (e.Button != PointerButton.Left || _dragged is not null || GripOf(e.TargetNode) is not { } header)
            {
                return;
            }

            IReadOnlyList<TableColumn<T, TColumnKey>> list = _columnList;
            if (IndexOfColumn(header.Key, list) is not (int index and >= 0) || !list[index].IsResizable)
            {
                return;
            }

            e.StopPropagation();
            if (e.ClickCount == 2)
            {
                Fit(list[index]);
                return;
            }

            if (BeginChange(list))
            {
                e.Capture(new Element(Tree, header.Grip));
                (_dragged, _pointerId, _pressedAt) = (header, e.PointerId, e.Position.X);
            }
        }

        private void GripMoved(in PointerEvent e)
        {
            if (_dragged is not { } header || e.PointerId != _pointerId)
            {
                return;
            }

            e.StopPropagation();
            if (_changing is { } list && IndexOfColumn(header.Key, list) is int index and >= 0)
            {
                _ = ChangeBy(index, e.Position.X - _pressedAt);
            }
        }

        private void GripUp(in PointerEvent e)
        {
            if (_dragged is not null && e.PointerId == _pointerId && e.Button == PointerButton.Left)
            {
                e.StopPropagation();
                EndDrag();
            }
        }

        // A lost capture ends the drag as a release does.
        private void GripCancel(in PointerEvent e)
        {
            if (_dragged is not null && e.PointerId == _pointerId)
            {
                EndDrag();
            }
        }

        private void EndDrag()
        {
            _dragged = null;
            EndChange();
        }

        private HeaderCell? GripOf(NodeHandle node) => _gripAt.TryGetValue(node, out HeaderCell? header) ? header : null;

        // A header the table made: its column's key, its node, and the band at its edge.
        private sealed class HeaderCell(TColumnKey key, NodeHandle node, NodeHandle grip)
        {
            public TColumnKey Key { get; } = key;

            public NodeHandle Node { get; } = node;

            public NodeHandle Grip { get; } = grip;
        }
    }
}
