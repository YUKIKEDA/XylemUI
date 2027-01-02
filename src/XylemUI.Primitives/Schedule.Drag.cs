using System.Numerics;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The drag that moves an appointment of a schedule and changes its length (design §13.1, "予定表", "ドラッグ").
/// </content>
public static partial class Primitive
{
    private sealed partial class ScheduleState<TKey>
    {
        // The scroll at an edge has the drag and drop's speed (design §7, "Drag and drop", "Auto-scroll at the edge"). It starts inside
        // the edge, not past it: the all-day row, which is a target of its own, lies right above the hours.
        private const float DragScrollMax = 20;
        private const float DragScrollSpeed = 50;

        // The looks of the target: the parts of an appointment over midnight in two days, and a bar.
        private const int TargetParts = 3;
        private const int TargetBar = 2;

        private const float DraggedOpacity = 0.4f;

        // How long a pointer stands at the left or the right edge before the schedule turns to the days before or after, and again
        // while it stays (design §13.1, "予定表", "ドラッグ").
        private static readonly TimeSpan TurnDelay = TimeSpan.FromSeconds(1);

        private readonly ScrollState _scroll = new();
        private readonly Signal<bool> _dragging = Signal.Create(false);
        private readonly Signal<bool> _refused = Signal.Create(false);
        private readonly Signal<bool> _touched = Signal.Create(false);
        private readonly Signal<int> _landing = Signal.Create(0);
        private readonly Signal<int> _boxed = Signal.Create(0);
        private readonly Signal<string> _reason = Signal.Create(string.Empty);
        private readonly Signal<bool> _reasonOpen = Signal.Create(false);
        private readonly Signal<ScheduleSegment<TKey>>[] _targets = new Signal<ScheduleSegment<TKey>>[TargetParts];
        private readonly Signal<bool>[] _targetShown = new Signal<bool>[TargetParts];
        private readonly Signal<bool> _always = Signal.Create(true);

        // What the drag makes at each cell and row the pointer has been in: a pointer that comes back finds it, with no new appointment.
        private readonly ScheduleDragMemo<
            (ScheduleCell Cell, (ScheduleTimelineRowKind Kind, string Name) Row),
            (Appointment<TKey> After, bool Refused)
        > _madeAt = new();

        // The press that may become a drag, and the drag: what it holds of which appointment, from which cell, and the appointment it
        // would make now. The pointer is in the window's logical pixels.
        private NodeHandle _body;
        private NodeHandle _reasonAnchor;
        private bool _armed;
        private ScheduleGrip _grip;
        private Appointment<TKey>? _before;
        private Appointment<TKey>? _after;
        private ScheduleCell _from;
        private ScheduleCell _to;

        // In a timeline, the rows of the press and of the pointer.
        private (ScheduleTimelineRowKind Kind, string Name) _fromRow;
        private (ScheduleTimelineRowKind Kind, string Name) _toRow;
        private Vector2 _pressedAt;
        private Vector2 _pointer;
        private int _pointerId;
        private WindowInput? _input;
        private DragScroller? _scroller;
        private AppointmentChange<TKey>? _landed;

        // For a change of a series, the appointments placed before it: the change lands with the next ones.
        private object? _landedIn;

        // The wait at an edge that turns to other days: -1 at the left, 1 at the right, 0 elsewhere. Then whether the days shown are to
        // change by it, whether the app has given the appointment since they did, and whether the slot holds the focus for it.
        private ITimer? _turnTimer;
        private int _turn;
        private bool _turned;
        private bool _given;
        private bool _slotForDrag;

        // The days shown when the layout was last read.
        private IReadOnlyList<DateOnly>? _shown;

        // The box whose cursor shows that its edge resizes.
        private NodeHandle _edged;

        private bool Changes => _options.Change is not null || AsksScope;

        // Whether the view shown takes a drag: the month has none yet (row SC4's rest, Issue #1956).
        private bool TakesDrags => !_view.Peek().IsMonth;

        // What the drag puts on the root: the press, the moves, and the release of every box, so that a box costs no handler of its own.
        private Element WithDrag(Element root)
        {
            if (Changes || _options.Delete is not null)
            {
                _ = Effect.Create(Land);
                _ = Effect.Create(FocusLanded);
            }

            if (!Changes && !OpensNew)
            {
                return root;
            }

            _ = Effect.Create(FollowDays);
            if (WindowControls.Current.TryUse(out WindowControls? controls))
            {
                IReadOnlySignal<bool> active = controls.IsActive;
                _ = Effect.Create(() =>
                {
                    if (!active.Get())
                    {
                        CancelDrag();
                    }
                });
            }

            Scope.OnCleanup(() =>
            {
                StopScroller();
                _turn = 0;
                _turnTimer?.Dispose();
                _turnTimer = null;
            });
            return root.On(PointerEventKind.Down, EventPhase.Bubble, Down)
                .On(PointerEventKind.Move, EventPhase.Bubble, Moved)
                .On(PointerEventKind.Up, EventPhase.Bubble, Up)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, Canceled)
                .On(PointerEventKind.LongPress, EventPhase.Bubble, LongPressed);
        }

        // The layer of the targets in the grid of the hours or in the all-day row, which the pointer goes through but for the handles of
        // a touch. Its boxes are made when a drag starts.
        private Element DragLayer(bool allDay)
        {
            Element layer = allDay
                ? Elements.Row(Elements.Show(_dragging, () => Target(TargetBar, PlaceOfDay)), Handles())
                : Elements.Row(
                    Elements.Show(_dragging, () => Target(0, PlaceOfDay)),
                    Elements.Show(_dragging, () => Target(1, PlaceOfDay)),
                    Handles()
                );
            Fill(layer.Node);
            _tree.SetPartAccessibility(layer.Node, new AccessibilityInfo { Excluded = true });
            return layer;

            Element Handles() => TouchHandles(key => FirstOf(key, allDay), allDay, PlaceOfDay, holds: null);
        }

        // Where a day is across the grid of the days, and how wide, as parts of the grid's width.
        private (float Left, float Width) PlaceOfDay(int day)
        {
            float width = 1f / _dates.Get().Count;
            return (day * width, width);
        }

        // A box that shows where the appointment would go, with its look, and its times in the first.
        private Element Target(int part, Func<int, (float Left, float Width)> place) =>
            Target(Computed.Create(_targets[part].Get), Computed.Create(_targetShown[part].Get), part == TargetBar, part == 0, place);

        private Element Target(
            Computed<ScheduleSegment<TKey>> segment,
            Computed<bool> shown,
            bool allDay,
            bool hasTimes,
            Func<int, (float Left, float Width)> place
        )
        {
            Element box = Elements.Row(Look(segment, allDay, isPlaced: true, _always).FlexGrow(1).MinWidth(0)).HitTestVisible(false);
            _dress.Target?.Invoke(box, _refused);
            if (hasTimes)
            {
                box = Elements.Row(box.FlexGrow(1).MinWidth(0), TargetTimes(segment)).HitTestVisible(false);
            }

            NodeHandle node = box.Node;
            _ = Effect.Create(() => _tree.SetVisibility(node, shown.Get() ? Visibility.Visible : Visibility.Hidden));
            _ = Effect.Create(() => PlaceBox(node, segment.Get(), allDay, place));
            return box;
        }

        // The times next to a target whose look has no room for them: under it, or over it at the end of the day.
        private Element TargetTimes(Computed<ScheduleSegment<TKey>> segment)
        {
            Element times = Elements.Text(
                (ref NodeTextWriter text) =>
                {
                    Appointment<TKey> at = segment.Get().Appointment;
                    WriteTimes(ref text, at.Start, at.End, at.AllDay);
                }
            );
            Element label = Elements.Row(times);
            Tell(label, SchedulePart.TargetTimes);
            _ = Effect.Create(() =>
            {
                ScheduleSegment<TKey> at = segment.Get();
                bool isLast = at.End > DayMinutes - 60;
                bool shown = (at.End - at.Start) * _options.HourHeight / 60 < _dress.TimesFrom;
                _tree.SetVisibility(label.Node, shown ? Visibility.Visible : Visibility.Hidden);
                LengthPercentageAuto all = LengthPercentageAuto.Percent(1);
                var inset = new EdgeInsets<LengthPercentageAuto>(
                    LengthPercentageAuto.Px(0),
                    isLast ? LengthPercentageAuto.Auto : all,
                    LengthPercentageAuto.Auto,
                    isLast ? all : LengthPercentageAuto.Auto
                );
                SetPlace(label.Node, inset, Length.Auto, Length.Auto);
            });
            return label;
        }

        // The round handles at the ends of an appointment that a long press selected, on the box that is found for it: a finger is too wide
        // for the edges.
        private Element TouchHandles(Func<TKey, ScheduleSegment<TKey>?> find, bool allDay, Func<int, (float Left, float Width)> place, Action? holds)
        {
            Computed<ScheduleSegment<TKey>?> segment = Computed.Create(() =>
            {
                if (!_touched.Get() || _dragging.Get() || _selected.Get() is not { } chosen || !CanMove(chosen))
                {
                    return null;
                }

                return find(chosen.Key);
            });
            return Elements.Show(Computed.Create(() => segment.Get() is not null), () =>
            {
                Element box = Elements.Row(Handle(segment, ScheduleGrip.Start, allDay, holds), Handle(segment, ScheduleGrip.End, allDay, holds));
                _ = Effect.Create(() =>
                {
                    if (segment.Get() is { } at)
                    {
                        PlaceBox(box.Node, at, allDay, place);
                    }
                });
                return box;
            });
        }

        // The first box of an appointment in the days, in the row of whole days or in the hours.
        private ScheduleSegment<TKey>? FirstOf(TKey key, bool allDay)
        {
            ScheduleLayout<TKey> layout = _layout.Get();
            if (allDay)
            {
                return Find(layout.AllDay, key);
            }

            foreach (ScheduleSegment<TKey>[] day in layout.Timed)
            {
                if (Find(day, key) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        private static ScheduleSegment<TKey>? Find(ScheduleSegment<TKey>[] segments, TKey key)
        {
            foreach (ScheduleSegment<TKey> segment in segments)
            {
                if (Keys.Equals(segment.Appointment.Key, key))
                {
                    return segment;
                }
            }

            return null;
        }

        // The days shown, of the month, of the timeline, or of the days' grid, whose appointments an effect then follows.
        private object Placed() =>
            _isMonth.Get() ? _month.Get()
            : _isTimeline.Get() ? _timelinePlaced.Get()
            : _isColumns.Get() ? _columnsPlaced.Get()
            : _layout.Get();

        private IReadOnlyList<DateOnly> DatesPlaced()
        {
            if (_isTimeline.Get())
            {
                _ = _timeline.Get();
                return _dates.Get();
            }

            if (_isColumns.Get())
            {
                return _columnsShown.Get().Dates;
            }

            return _isMonth.Get() ? _month.Get().Dates : _layout.Get().Dates;
        }

        // The appointment of a key among those shown, as the app gave it last.
        private Appointment<TKey>? Given(TKey key) =>
            _isMonth.Get() ? _month.Get().Find(key)
            : _isTimeline.Get() || _isColumns.Get() ? _timelineGiven.Get().FirstOrDefault(one => Keys.Equals(one.Key, key))
            : InLayout(_layout.Get(), key);

        // The appointment of a key that the app gave last. The boxes follow a change of its data later than an effect may run.
        private static Appointment<TKey>? InLayout(ScheduleLayout<TKey> layout, TKey key)
        {
            if (Find(layout.AllDay, key) is { } bar)
            {
                return bar.Appointment;
            }

            foreach (ScheduleSegment<TKey>[] day in layout.Timed)
            {
                if (Find(day, key) is { } found)
                {
                    return found.Appointment;
                }
            }

            return null;
        }

        // A handle outside an edge of the box: the room that takes the finger, with the theme's look at the edge. A press tells the grid of
        // the resources that it holds the box.
        private Element Handle(Computed<ScheduleSegment<TKey>?> segment, ScheduleGrip grip, bool allDay, Action? holds)
        {
            const float Room = 32;
            Element dot = Elements.Box();
            Tell(dot, SchedulePart.Handle);
            bool isStart = grip == ScheduleGrip.Start;

            // Against the edge, in the middle of it.
            JustifyContent side = isStart ? JustifyContent.End : JustifyContent.Start;
            Element handle = (allDay ? Elements.Row(dot) : Elements.Column(dot)).AlignItems(AlignItems.Center).JustifyContent(side);
            LengthPercentageAuto auto = LengthPercentageAuto.Auto;
            var past = LengthPercentageAuto.Px(-Room);
            var zero = LengthPercentageAuto.Px(0);
            EdgeInsets<LengthPercentageAuto> inset =
                allDay ? (isStart ? new(past, zero, auto, auto) : new(auto, zero, past, auto))
                : isStart ? new(zero, past, auto, auto)
                : new(auto, auto, zero, past);
            SetPlace(handle.Node, inset, Length.Px(Room), allDay ? Length.Percent(1) : Length.Px(Room));
            return handle.On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) =>
            {
                if (e.Button == PointerButton.Left && !_dragging.Peek() && segment.Get() is { } at)
                {
                    e.StopPropagation();
                    holds?.Invoke();
                    Arm(e, at.Appointment, grip);
                    Start();
                }
            });
        }

        // Puts a box in the layer over all the days, not in a day's column.
        private void PlaceBox(NodeHandle node, in ScheduleSegment<TKey> at, bool allDay, Func<int, (float Left, float Width)> place)
        {
            (float left, float width) = place(at.Day);
            if (allDay)
            {
                SetLine(node, left, width * at.Days, at.Lane * _dress.AllDayHeight, _dress.AllDayHeight);
            }
            else
            {
                SetPlace(node, left, at.Start / DayMinutes, width, (at.End - at.Start) / DayMinutes);
            }
        }

        // The box that a node of the schedule is in, or none.
        private NodeHandle BoxAt(NodeHandle node)
        {
            while (!node.IsNone && node != _root && !_boxes.ContainsKey(node))
            {
                node = _tree.Nodes.GetRef(node).Parent;
            }

            return node == _root ? default : node;
        }

        private static bool IsInRow(in ScheduleSegment<TKey> segment) => segment.End == 0;

        // What a place in the window holds of a box: an edge or its middle.
        private ScheduleGrip GripOf(NodeHandle box, Vector2 at, WindowInput input)
        {
            ScheduleSegment<TKey> segment = _boxes[box];
            Rect rect = input.Frames.WindowBox(box);
            (float along, float length) = IsInRow(segment) ? (at.X - rect.X, rect.Width) : (at.Y - rect.Y, rect.Height);
            return ScheduleDragMath.GripAt(along, length, !segment.ContinuesBefore, !segment.ContinuesAfter);
        }

        private void Down(in PointerEvent e)
        {
            _reasonOpen.Set(false);
            _wasTraced = false;
            if (e.PointerType != PointerType.Touch)
            {
                _touched.Set(false);
            }

            // A touch and a pen start with a long press, as a drag and drop does.
            if (!TakesDrags || e.Button != PointerButton.Left || e.PointerType != PointerType.Mouse || Drags)
            {
                return;
            }

            if (_rows is { } rows)
            {
                _ = rows.Arm(e);
                return;
            }

            NodeHandle box = BoxAt(e.TargetNode);
            if (box.IsNone && TakesTrace(e.TargetNode))
            {
                e.StopPropagation();
                Arm(e, null, ScheduleGrip.Whole);
                return;
            }

            if (box.IsNone || !CanMove(_boxes[box].Appointment))
            {
                return;
            }

            // The press is the schedule's: a drag source around it starts none.
            e.StopPropagation();
            Arm(e, _boxes[box].Appointment, GripOf(box, e.Position, e.Input));
        }

        private void LongPressed(in PointerEvent e)
        {
            if (!TakesDrags)
            {
                return;
            }

            if (_rows is { } rows)
            {
                if (!Drags)
                {
                    _ = rows.ArmLong(e);
                }

                return;
            }

            NodeHandle box = BoxAt(e.TargetNode);
            if (box.IsNone && !Drags && TakesTrace(e.TargetNode))
            {
                e.StopPropagation();
                Arm(e, null, ScheduleGrip.Whole);
                Start();
                return;
            }

            if (box.IsNone || Drags)
            {
                return;
            }

            e.StopPropagation();
            ScheduleSegment<TKey> at = _boxes[box];
            _ = _tree.WindowOfPart(_root).Focus.Focus(box);
            _selected.Set(at.Appointment);
            if (CanMove(at.Appointment))
            {
                _touched.Set(true);
                Arm(e, at.Appointment, ScheduleGrip.Whole);
                Start();
            }
        }

        // Whether a drag has begun: of an appointment, or over free times.
        private bool Drags => _dragging.Peek() || _traced.Peek() is not null;

        // Whether the press holds no appointment: its drag traces the times of a new one.
        private bool Traces => _before is null;

        private void Arm(in PointerEvent e, Appointment<TKey>? appointment, ScheduleGrip grip)
        {
            (_armed, _given, _turned, _slotForDrag) = (true, true, false, false);
            _grip = grip;
            _before = appointment;
            _pressedAt = e.Position;
            _pointer = e.Position;
            _pointerId = e.PointerId;
            _input = e.Input;
        }

        private void Moved(in PointerEvent e)
        {
            if (!_armed)
            {
                ShowEdge(e);
                return;
            }

            if (e.PointerId != _pointerId)
            {
                return;
            }

            _pointer = e.Position;
            if (!Drags)
            {
                // Past the OS's drag size, in physical pixels, as a drag and drop.
                Vector2 moved = Vector2.Abs(e.Position - _pressedAt) * e.Input.Frames.Scale;
                TextEditingSettings sizes = _tree.TextEditing;
                if (moved.X <= sizes.DragWidth && moved.Y <= sizes.DragHeight)
                {
                    return;
                }

                Start();
            }

            e.StopPropagation();
            Follow();
        }

        // The resize cursor over an edge of a box, before a press.
        private void ShowEdge(in PointerEvent e)
        {
            bool shows = Changes && TakesDrags && e.PointerType == PointerType.Mouse;
            NodeHandle box = default;
            CursorKind? cursor = null;
            if (shows && _rows is { } rows)
            {
                cursor = rows.EdgeCursor(e.TargetNode, e.Position, e.Input, out box);
            }
            else if (shows)
            {
                box = BoxAt(e.TargetNode);
                cursor =
                    box.IsNone || !CanMove(_boxes[box].Appointment) || GripOf(box, e.Position, e.Input) == ScheduleGrip.Whole ? null
                    : IsInRow(_boxes[box]) ? CursorKind.ResizeEW
                    : CursorKind.ResizeNS;
            }

            if (!_edged.IsNone && _edged != box && _tree.Nodes.IsAlive(_edged))
            {
                _tree.SetCursor(_edged, null);
            }

            _edged = box;
            if (!box.IsNone)
            {
                _tree.SetCursor(box, cursor);
            }
        }

        private void Start()
        {
            _toRow = _fromRow;
            _from = CellAt(_pressedAt);
            _to = _from;
            if (_before is not { } before)
            {
                _ = ClearStretch();

                // The keys go to what has the focus, Escape for the trace included. The slot takes it where it is, with no scroll.
                if (_rows is { } rows)
                {
                    rows.FocusTraceSlot(_from);
                }
                else
                {
                    _slotDate.Set(_from.Date);
                    if (!_from.IsDay)
                    {
                        _slotIndex.Set(_from.Minute / _options.SlotMinutes);
                    }

                    _ = _tree.WindowOfPart(_root).Focus.Focus(_slot);
                }

                Trace(ScheduleDragMath.RangeOf(_from, _from, _options.SlotMinutes));
                _input!.CapturePointer(_pointerId, _root);
                return;
            }

            _after = before;
            _madeAt.Start();
            _refused.Set(false);
            for (int i = 0; i < TargetParts; i++)
            {
                _targets[i] ??= Signal.Create(default(ScheduleSegment<TKey>));
                _targetShown[i] ??= Signal.Create(false);
                _targets[i].Set(new ScheduleSegment<TKey>(before, 0, 1, 0, DayMinutes, 0, 1, ContinuesBefore: false, ContinuesAfter: false));
            }

            ShowTarget(before);
            MarkDragged(DraggedOpacity);

            // The root lives as long as the schedule, and the box of an appointment may go with the app's data. The drag has begun by
            // then: the box that had the capture gets a cancel, which would end a press that is no drag.
            _dragging.Set(true);
            _input!.CapturePointer(_pointerId, _root);
            ShowCursor();
        }

        private void ShowCursor()
        {
            CursorKind? cursor =
                _refused.Peek() ? CursorKind.NotAllowed
                : _grip == ScheduleGrip.Whole ? null
                : _from.IsDay || _isTimeline.Get() ? CursorKind.ResizeEW
                : CursorKind.ResizeNS;
            _tree.SetCursor(_root, cursor);
        }

        private void MarkDragged(float opacity)
        {
            _rows?.MarkDragged(_before!.Key, opacity);
            foreach ((NodeHandle node, ScheduleSegment<TKey> at) in _boxes)
            {
                if (Keys.Equals(at.Appointment.Key, _before!.Key))
                {
                    _tree.SetOpacity(node, opacity);
                }
            }
        }

        // The cell under a place in the window: a day of the all-day row above the hours, else a slot. The scroll's position is read by
        // itself, since the boxes follow it at the next layout.
        private ScheduleCell CellAt(Vector2 at)
        {
            if (_rows is { } rows)
            {
                return rows.CellAt(at, out _toRow);
            }

            IReadOnlyList<DateOnly> dates = _dates.Get();
            Rect days = _input!.Frames.WindowBox(_days);
            Rect body = _input.Frames.WindowBox(_body);
            int day = Math.Clamp((int)((at.X - days.X) / days.Width * dates.Count), 0, dates.Count - 1);
            return at.Y < body.Y
                ? new ScheduleCell(dates[day], -1)
                : ScheduleDragMath.SlotAt(dates[day], (at.Y - body.Y + _scroll.OffsetValue.Y) / (24 * _options.HourHeight), _options.SlotMinutes);
        }

        // Follows the pointer to its cell. Nothing is done, and nothing allocated, while it stays in one.
        private void Follow()
        {
            var row = _toRow;
            ScheduleCell to = CellAt(_pointer);
            if (Traces)
            {
                to = TraceCell(to);
                if (to != _to)
                {
                    _to = to;
                    Trace(ScheduleDragMath.RangeOf(_from, to, _options.SlotMinutes));
                }
            }
            else if (to != _to || _toRow != row)
            {
                _to = to;
                if (!_madeAt.TryGet((to, _toRow), out (Appointment<TKey> After, bool Refused) made))
                {
                    made = Apply(_before!, to);
                    _madeAt.Add((to, _toRow), made);
                }

                (Appointment<TKey> after, bool refused) = made;
                if (after != _after || _toRow != row)
                {
                    _after = after;

                    // Its own times are no change to ask about.
                    refused = refused || (after != _before && _options.CanChange?.Invoke(new AppointmentChange<TKey>(_before!, after)) == false);
                    if (_dragging.Peek())
                    {
                        _refused.Set(refused);
                        ShowTarget(after);
                        ShowCursor();
                    }
                }
            }

            if (Drags && EdgeScrolls())
            {
                _scroller ??= new DragScroller(this);
                _tree.WindowOfPart(_root).Animations.Add(_scroller);
            }

            WaitToTurn(!_dragging.Peek() ? 0 : _rows?.TurnAt(_pointer, _pressedAt, DragScrollMax) ?? TurnAt());
        }

        // The appointment that the drag makes in a cell, the same one when it stays, and whether what the pointer is over takes none: the
        // heading of a group, and a folded one. Between two resources, the one the drag held it in becomes the other.
        private (Appointment<TKey> After, bool Refused) Apply(Appointment<TKey> before, ScheduleCell to)
        {
            Appointment<TKey> after = ScheduleDragMath.Apply(before, _grip, _from, to, _options.SlotMinutes);
            if (_rows is null)
            {
                return (after, false);
            }

            if (_toRow.Kind == ScheduleTimelineRowKind.Group)
            {
                return (after, true);
            }

            IReadOnlyList<string> resources = ScheduleDragMath.ResourcesAfter(before.Resources, ResourceOf(_fromRow), ResourceOf(_toRow));
            return (ReferenceEquals(resources, before.Resources) ? after : after with { Resources = resources }, false);
        }

        private static string? ResourceOf((ScheduleTimelineRowKind Kind, string Name) row) =>
            row.Kind == ScheduleTimelineRowKind.Resource ? row.Name : null;

        // Whether the pointer is in the room at an edge that scrolls.
        private bool EdgeScrolls() => _rows is { } rows ? rows.PastEdge(_pointer, _pressedAt, DragScrollMax) != Vector2.Zero : PastEdge() != 0;

        // The times traced, shown in the grid or in the timeline's row.
        private void Trace(in ScheduleRange range)
        {
            _traced.Set(range);
            _rows?.ShowRange(range);
        }

        // The edge that the pointer is at, in the room inside it or past it. A press there counts only once the pointer has moved that
        // way by the OS's drag size.
        private int TurnAt()
        {
            Rect days = _input!.Frames.WindowBox(_days);
            float moved = (_pointer.X - _pressedAt.X) * _input.Frames.Scale;
            float least = _tree.TextEditing.DragWidth;
            return _pointer.X < days.X + DragScrollMax && moved < -least ? -1
                : _pointer.X >= days.X + days.Width - DragScrollMax && moved > least ? 1
                : 0;
        }

        // Starts the wait when the pointer comes to an edge, and ends it when it leaves.
        private void WaitToTurn(int turn)
        {
            if (turn == _turn || _ui is null)
            {
                return;
            }

            _turn = turn;
            if (_turnTimer is null)
            {
                _turnTimer = _tree
                    .WindowOfPart(_root)
                    .Time.CreateTimer(static state => ((ScheduleState<TKey>)state!).TurnTick(), this, TurnDelay, Timeout.InfiniteTimeSpan);
                return;
            }

            _ = _turnTimer.Change(turn == 0 ? Timeout.InfiniteTimeSpan : TurnDelay, Timeout.InfiniteTimeSpan);
        }

        // The timer may fire on another thread: its work runs on the UI thread.
        private void TurnTick()
        {
            if (SynchronizationContext.Current != _ui)
            {
                _ui!.Post(static state => ((ScheduleState<TKey>)state!).Turn(), this);
                return;
            }

            Turn();
        }

        // Shows the days before or after, as Page Up and Page Down, and waits again. The drag goes on from FollowDays.
        private void Turn()
        {
            // A tick posted before the pointer left the edge finds nothing to wait for.
            if (_turn == 0)
            {
                return;
            }

            int days = _turn * _view.Peek().Step;
            DateOnly date = ScheduleDate(_date.Peek(), days);
            if (date == _date.Peek())
            {
                return;
            }

            // The box that has the focus goes with its days, and Escape needs a focus in the schedule: the slot takes it, at the target
            // or the nearest place that shows whole, so that the hours do not scroll to it.
            if (_boxes.ContainsKey(_tree.WindowOfPart(_root).Focus.Focused))
            {
                _slotForDrag = true;
                _rows?.StayInRow(_toRow);
                _slotDate.Set(ScheduleDate(_to.Date, days));
                float height = _options.HourHeight * _options.SlotMinutes / 60;
                float top = (_rows?.Scroll ?? _scroll).OffsetValue.Y;
                int first = (int)MathF.Ceiling(top / height);
                int last = (int)((top + _tree.WindowBoxOf(_body).Height) / height) - 1;
                _slotIndex.Set(Math.Clamp(_to.IsDay ? first : _to.Minute / _options.SlotMinutes, first, Math.Max(first, last)));
                _ = _tree.WindowOfPart(_root).Focus.Focus(_slot);
            }

            _turned = true;
            _ = _turnTimer!.Change(TurnDelay, Timeout.InfiniteTimeSpan);
            _date.Set(date);
        }

        // Puts the target's boxes where the schedule would show the appointment.
        private void ShowTarget(Appointment<TKey> appointment)
        {
            if (_rows is { } rows)
            {
                rows.ShowTarget(appointment, _toRow);
                return;
            }

            ShowParts(appointment, _layout.Get());
        }

        // Shows the parts of the target in the days, in a line that is free among those placed there.
        private void ShowParts(Appointment<TKey> appointment, ScheduleLayout<TKey> layout)
        {
            IReadOnlyList<DateOnly> dates = _dates.Get();
            bool bar = ScheduleDragMath.IsBar(appointment);
            int part = 0;
            if (bar)
            {
                part = TargetBar;
                if (ScheduleLayout<TKey>.TryPlaceDays(appointment, dates, out ScheduleSegment<TKey> at))
                {
                    Show(part++, at with { Lane = LaneOf(layout, at) });
                }
            }
            else
            {
                for (int day = 0; day < dates.Count && part < TargetBar; day++)
                {
                    if (ScheduleLayout<TKey>.TryPlaceHours(appointment, dates[day], day, Least, out ScheduleSegment<TKey> at))
                    {
                        Show(part++, at);
                    }
                }
            }

            for (int i = 0; i < TargetParts; i++)
            {
                if (bar ? i < TargetBar || part == TargetBar : i >= part)
                {
                    _targetShown[i].Set(false);
                }
            }

            void Show(int index, ScheduleSegment<TKey> at)
            {
                _targets[index].Set(at);
                _targetShown[index].Set(true);
            }
        }

        // The line of the all-day row for a target: its own while the bar is only moved, else the first with room on its days, and the
        // last one when none has.
        private static int LaneOf(ScheduleLayout<TKey> layout, in ScheduleSegment<TKey> target)
        {
            int lanes = Math.Clamp(layout.AllDayRows, 1, AllDayLines);
            for (int lane = 0; lane < lanes; lane++)
            {
                bool free = true;
                foreach (ScheduleSegment<TKey> other in layout.AllDay)
                {
                    free &=
                        other.Lane != lane
                        || other.Day >= target.Day + target.Days
                        || other.Day + other.Days <= target.Day
                        || Keys.Equals(other.Appointment.Key, target.Appointment.Key);
                }

                if (free)
                {
                    return lane;
                }
            }

            return lanes - 1;
        }

        // How far the pointer is into the room at an edge of the hours that scrolls them, at most DragScrollMax: negative at the top,
        // positive at the bottom, 0 elsewhere. A press near an edge scrolls only once the pointer has moved that way.
        private float PastEdge()
        {
            Rect body = _input!.Frames.WindowBox(_body);
            float top = _pointer.Y - body.Y;
            float bottom = body.Y + body.Height - _pointer.Y;
            if (_from.IsDay && (Traces || _grip != ScheduleGrip.Whole))
            {
                return 0;
            }

            return top >= 0 && top < DragScrollMax && _pointer.Y < _pressedAt.Y ? top - DragScrollMax
                : top >= 0 && bottom < DragScrollMax && _pointer.Y > _pressedAt.Y ? Math.Min(DragScrollMax - bottom, DragScrollMax)
                : 0;
        }

        private bool ScrollAtEdge(TimeSpan elapsed)
        {
            if (_rows is { } rows)
            {
                return ScrollRows(rows, elapsed);
            }

            float past = Drags ? PastEdge() : 0;
            if (past == 0)
            {
                return false;
            }

            // The first tick starts the clock. A tick that scrolls no more stops; the pointer's next move starts it again.
            if (elapsed == TimeSpan.Zero)
            {
                return true;
            }

            Vector2 offset = _scroll.OffsetValue;
            _scroll.ScrollTo(offset with { Y = offset.Y + (past * DragScrollSpeed * (float)elapsed.TotalSeconds) });
            if (_scroll.OffsetValue == offset)
            {
                return false;
            }

            Follow();
            return Drags;
        }

        // The scroll of a grid of resources at its edges, along the time and across the resources at once.
        private bool ScrollRows(ResourceGrid rows, TimeSpan elapsed)
        {
            Vector2 past = Drags ? rows.PastEdge(_pointer, _pressedAt, DragScrollMax) : Vector2.Zero;
            if (past == Vector2.Zero)
            {
                return false;
            }

            if (elapsed == TimeSpan.Zero)
            {
                return true;
            }

            if (!rows.ScrollBy(past * DragScrollSpeed * (float)elapsed.TotalSeconds))
            {
                return false;
            }

            Follow();
            return Drags;
        }

        private void Up(in PointerEvent e)
        {
            if (!_armed || e.PointerId != _pointerId || e.Button != PointerButton.Left)
            {
                return;
            }

            if (Traces)
            {
                ScheduleRange? traced = _traced.Peek();
                EndDrag();
                if (traced is not { } range)
                {
                    return;
                }

                if (_rows is { } rows)
                {
                    _wasTraced = true;
                    rows.EndTrace(range);
                }
                else
                {
                    EndTrace(range);
                }

                return;
            }

            (Appointment<TKey> before, Appointment<TKey> after) = (_before!, _after ?? _before!);
            bool drops = _dragging.Peek() && !_refused.Peek() && after != before;
            AppointmentSeries? series = null;
            try
            {
                series = drops ? SeriesOf(before) : null;
            }
            finally
            {
                // The target stays where it was dropped while the user is asked which occurrences move there.
                if (series is null)
                {
                    EndDrag();
                }
                else
                {
                    HoldDrag();
                }
            }

            if (series is not null)
            {
                _rows?.StayInRow(_toRow);
                ChooseScope(series, before, after);
            }
            else if (drops)
            {
                Tell(new AppointmentChange<TKey>(before, after));
            }
        }

        // Asks the app for the change, after the drag has ended, so that an exception of the app's leaves none.
        private void Tell(in AppointmentChange<TKey> change)
        {
            if (_options.Change!(change) is { } reason)
            {
                ShowReason(change.Before.Key, reason);
                return;
            }

            (_landed, _landedIn) = (change, null);
            if (_rows is { } rows)
            {
                rows.FocusDropped(change.Before.Key);
            }
            else if (!_slotForDrag)
            {
                FocusAppointment(change.Before.Key);
            }

            _landing.Set(_landing.Peek() + 1);
        }

        // Shows why the app refused, next to the appointment, which stays where it was, or where the drag ended when the days shown do not
        // have it.
        private void ShowReason(TKey key, string reason)
        {
            Rect root = _tree.WindowBoxOf(_root);
            var box = new Rect(Math.Clamp(_pointer.X, root.X, root.X + root.Width), Math.Clamp(_pointer.Y, root.Y, root.Y + root.Height), 0, 0);
            foreach ((NodeHandle node, ScheduleSegment<TKey> at) in _boxes)
            {
                if (Keys.Equals(at.Appointment.Key, key))
                {
                    box = _tree.WindowBoxOf(node);
                    if (!IsInRow(at) && !_view.Peek().IsMonth)
                    {
                        // The part of it that shows: the drag may have scrolled it away.
                        Rect body = _tree.WindowBoxOf(_body);
                        float top = Math.Clamp(box.Y, body.Y, body.Y + body.Height);
                        box = box with { Y = top, Height = Math.Clamp(box.Y + box.Height, top, body.Y + body.Height) - top };
                    }

                    break;
                }
            }

            box = _rows?.BoxOf(key) ?? box;
            var inset = new EdgeInsets<LengthPercentageAuto>(
                LengthPercentageAuto.Px(box.X - root.X),
                LengthPercentageAuto.Px(box.Y - root.Y),
                LengthPercentageAuto.Auto,
                LengthPercentageAuto.Auto
            );
            SetPlace(_reasonAnchor, inset, Length.Px(box.Width), Length.Px(box.Height));
            _reason.Set(reason);
            _reasonOpen.Set(true);
        }

        // The node the reason's popup opens against, over the appointment refused. The popup leaves the focus where it is.
        private Element ReasonAnchor()
        {
            Element anchor = Elements.Box().HitTestVisible(false);
            _reasonAnchor = anchor.Node;
            _tree.SetPartAccessibility(anchor.Node, new AccessibilityInfo { Excluded = true });
            SetPlace(anchor.Node, default, Length.Px(0), Length.Px(0));
            return anchor.Flyout(
                _reasonOpen,
                () =>
                {
                    Element text = LiveText.Polite(_reason.Get);
                    return _dress.Popup?.Invoke(text) ?? text;
                },
                new FlyoutOptions { ShowMode = FlyoutShowMode.Transient }
            );
        }

        // Once the app's data has the change, which may come after the release. The days make their boxes after this effect, so what needs
        // the appointment's box waits for the next one.
        private void Land()
        {
            _ = _landing.Get();
            _ = DatesPlaced();
            if (_editing)
            {
                // The standard editor has the focus, and gives it back as it closes, which lands again.
                return;
            }

            LeaveDeleted();
            if (_landed is not { } landed)
            {
                return;
            }

            if (_landedIn is not null)
            {
                // Any new data has the series: its occurrences may have other keys, or one of them the times this one had.
                if (_landedIn != Placed())
                {
                    _boxed.Set(_boxed.Peek() + 1);
                }

                return;
            }

            Appointment<TKey>? now = Given(landed.Before.Key);
            if (now is null)
            {
                _landed = null;
            }
            else if (now != landed.Before)
            {
                _boxed.Set(_boxed.Peek() + 1);
            }
        }

        // The focus goes with the appointment changed, whose box is another in another day, and assistive technology reads it anew with
        // its new times. A focus that has gone elsewhere stays there.
        private void FocusLanded()
        {
            _ = _boxed.Get();
            if (_dragging.Peek())
            {
                // The boxes that other days made.
                MarkDragged(DraggedOpacity);
            }

            if (_editing || _landed is not { } landed)
            {
                return;
            }

            bool ofSeries = _landedIn is not null;
            (_landed, _landedIn) = (null, null);
            if (_rows is not null)
            {
                // A resource's own list shows the change some effects later: until then the box it leaves has the appointment as it was.
                ReactiveRuntime.WhenSettled(() => FocusLandedIn(landed, ofSeries));
                return;
            }

            if (ofSeries)
            {
                FocusSeries(landed);
                return;
            }

            NodeHandle focused = _tree.WindowOfPart(_root).Focus.Focused;
            if (_boxes.TryGetValue(focused, out ScheduleSegment<TKey> at) && Keys.Equals(at.Appointment.Key, landed.Before.Key))
            {
                _activeDate = _shown![at.Day];
                _tree.RenewAccessibility(focused);
                _selected.Set(at.Appointment);
            }
            else if (!_tree.Nodes.IsAlive(focused) || (_slotForDrag && focused == _slot))
            {
                FocusAppointment(landed.Before.Key);
            }
        }

        // As above, in the rows or the columns of the resources, unless another view has come since.
        private void FocusLandedIn(in AppointmentChange<TKey> landed, bool ofSeries)
        {
            if (_rows is not { } rows)
            {
                return;
            }

            if (ofSeries)
            {
                FocusSeries(landed);
                return;
            }

            NodeHandle focused = _tree.WindowOfPart(_root).Focus.Focused;
            if (rows.AppointmentAt(focused) is { } changed && Keys.Equals(changed.Key, landed.Before.Key))
            {
                _tree.RenewAccessibility(focused);
                _selected.Set(changed);
            }
            else if (!_tree.Nodes.IsAlive(focused) || (_slotForDrag && focused == _slot))
            {
                rows.FocusNear(landed.Before.Key);
            }
        }

        // Gives the focus to an appointment, unless one of its boxes has it.
        private void FocusAppointment(TKey key)
        {
            if (_boxes.TryGetValue(_tree.WindowOfPart(_root).Focus.Focused, out ScheduleSegment<TKey> at) && Keys.Equals(at.Appointment.Key, key))
            {
                return;
            }

            NodeHandle box = BoxOf(key, out ScheduleSegment<TKey>? unmade);
            if (unmade is { } segment)
            {
                FocusOnceMade(segment);
            }
            else
            {
                _ = _tree.WindowOfPart(_root).Focus.Focus(box);
            }
        }

        // The drag ends with no change when the days change other than by its own wait at an edge, or when the app no longer gives its
        // appointment; when the app gives it with other times, the drag goes on from them. Other days have the appointment no more, or
        // later, when the app reads them only then: that ends nothing.
        private void FollowDays()
        {
            IReadOnlyList<DateOnly> dates = DatesPlaced();
            if (_question is { } question)
            {
                Follow(question, dates);
                return;
            }

            if (!_armed)
            {
                _shown = dates;
                return;
            }

            bool sameDays = ReferenceEquals(_shown, dates);
            _shown = dates;
            if (Traces)
            {
                if (!sameDays)
                {
                    _ = CancelDrag();
                }

                return;
            }

            Appointment<TKey>? now = Given(_before!.Key);

            bool turned = !sameDays && _turned;
            if (turned)
            {
                (_turned, _given) = (false, false);
            }

            if ((!sameDays && !turned) || (now is null ? _given : now.ReadOnly))
            {
                CancelDrag();
                return;
            }

            _given |= now is not null;
            _before = now ?? _before;

            // What the drag made came from the appointment as it was.
            _madeAt.Clear();
            if (_dragging.Peek())
            {
                MarkDragged(DraggedOpacity);
                _boxed.Set(_boxed.Peek() + 1);
                _to = default;
                Follow();
            }
        }

        private void Canceled(in PointerEvent e)
        {
            if (_armed && e.PointerId == _pointerId && e.TargetNode == _root)
            {
                EndDrag();
            }
            else if (!Drags)
            {
                _armed = false;
            }
        }

        // Ends the drag with no change, and lets the pointer go. Returns whether there was one.
        private bool CancelDrag()
        {
            if (!_armed)
            {
                return false;
            }

            (bool dragged, WindowInput? input, int pointer) = (Drags, _input, _pointerId);
            EndDrag();
            if (dragged)
            {
                input!.CapturePointer(pointer, default);
            }

            return dragged;
        }

        // The pointer has let the appointment go, and its target stays.
        private void HoldDrag()
        {
            StopScroller();
            WaitToTurn(0);
            _tree.SetCursor(_root, null);
            _armed = false;
        }

        private void EndDrag()
        {
            HoldDrag();
            if (_dragging.Peek())
            {
                MarkDragged(1);
                _dragging.Set(false);
                _refused.Set(false);
            }

            _traced.Set(null);
            (_before, _after, _input) = (null, null, null);

            // What the drag made goes with it; the room stays for the next drag.
            _madeAt.Clear();
        }

        private void StopScroller()
        {
            if (_scroller is not null)
            {
                _scroller.Since = null;
                _scroller.LeaveClock();
            }
        }

        // The scroll at an edge, on the window's animation list.
        private sealed class DragScroller(ScheduleState<TKey> schedule) : Ticking
        {
            public TimeSpan? Since { get; set; }

            internal override bool Tick(TimeSpan now)
            {
                TimeSpan elapsed = Since is { } since ? now - since : TimeSpan.Zero;
                Since = now;
                bool runs = schedule.ScrollAtEdge(elapsed);
                if (!runs)
                {
                    Since = null;
                }

                return runs;
            }
        }
    }
}
