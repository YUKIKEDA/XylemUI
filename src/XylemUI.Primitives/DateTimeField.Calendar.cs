using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The calendar of a segmented date and time field (design §13.1, "カレンダーのボタン（行 B12a）"): a button after each field's
/// segments opens a calendar of one day, whose day writes the date's segments and keeps the time's.
/// </content>
public static partial class Primitive
{
    private sealed partial class SegmentedFieldState
    {
        private readonly Signal<bool> _calendarOpen = Signal.Create(false);

        // The field whose button opened the calendar: 0, or 1 for a range's end.
        private readonly Signal<int> _calendarSide = Signal.Create(0);
        private PopupBlock? _block;
        private CalendarState? _calendar;
        private Signal<DateOnly?> _chosen = Signal.Create<DateOnly?>(null);
        private NodeHandle _popupRoot;

        // Whether the fields have the calendar's button: a field of a time alone has none (design §13.1, "名前").
        private bool HasCalendar => _mode != SegmentedFieldMode.Time && _options.ShowCalendarButton;

        private bool CalendarIsOpen => _block?.Popup is { Closing: false };

        // The calendar takes the days of the field alone: the field's Min, Max, and DayDisabled decide them, and the calendar's own
        // given too are refused, so that the days the field takes and the days the calendar lets be pressed never differ (the owner's
        // decision, Issue #2289's comment 8121231698).
        private static void VerifyCalendar(DateTimeFieldOptions options)
        {
            if (options.Calendar is { } calendar && (calendar.Min is not null || calendar.Max is not null || calendar.DayDisabled is not null))
            {
                throw new ArgumentException(
                    "The calendar of a date and time field takes the field's Min, Max, and DayDisabled; give them in the field's options.",
                    nameof(options)
                );
            }
        }

        // The block of the popup, against the box of the field whose button opens it (PopupBlock.OpenAt).
        private void MakeCalendar()
        {
            _block = PopupBlock.Create(
                _tree,
                default,
                _calendarOpen,
                Popup,
                new PopupOptions
                {
                    Placement = PopupPlacement.Below,
                    ConsumeOutsidePress = true,
                    Motion = _options.Motion,
                },
                _ => _calendar?.FocusEntry()
            );

            // A press outside closes the calendar alone, consumed as a calendar date picker's, and the fields are read then, as on
            // leaving them (decided, Issue #2289's comment 8284296075); Esc reads nothing. A press in the field itself (a segment, or a
            // calendar button) does not leave it, so it reads nothing either.
            _block.OutsidePressed = hit =>
            {
                if (hit.IsNone || !Within(hit, _root))
                {
                    Read();
                }
            };
        }

        // The button of a field: as a calendar date picker's, it takes no focus and is no stop of Tab, and assistive technology's
        // Expand and Collapse open and close it (design §13.1, "CalendarDatePicker から導いたこと").
        private Element CalendarButton(Side side) =>
            FieldButton(
                    _options.CalendarButtonContent?.Invoke() ?? Elements.Text("▾"),
                    () => ToggleCalendar(side),
                    () => CalendarButtonAccessibility(side)
                )
                .OnExpand(() => OpenCalendar(side))
                .OnCollapse(CloseCalendar);

        private AccessibilityInfo CalendarButtonAccessibility(Side side) =>
            new()
            {
                Role = SemanticsRole.Button,
                Name = _strings.Get().OpenCalendarLabel,
                States = SemanticsStates.Expandable | (_calendarOpen.Get() && _calendarSide.Get() == side.Index ? SemanticsStates.Expanded : 0),
            };

        private void ToggleCalendar(Side side)
        {
            if (CalendarIsOpen && _calendarSide.Peek() == side.Index)
            {
                CloseCalendar();
            }
            else
            {
                OpenCalendar(side);
            }
        }

        // Opens the calendar of a field. The field takes the focus first, so that the popup gives it back there when it closes; the
        // segments are not read, so that an empty time is not found wrong before a day is chosen (design §13.1, "開いた時の月").
        private void OpenCalendar(Side side)
        {
            if (_block is not { } block || side.Segments is null)
            {
                return;
            }

            if (CalendarIsOpen)
            {
                if (_calendarSide.Peek() == side.Index)
                {
                    return;
                }

                block.Dismiss();
            }

            if (!Within(_tree.WindowOfPart(_root).Focus.Focused, side.Root))
            {
                Activate(side, 0);
                _ = _tree.WindowOfPart(_root).Focus.Focus(side.Nodes[0]);
            }

            _calendarSide.Set(side.Index);
            block.OpenAt(side.Box);
        }

        private void CloseCalendar() => _block?.Dismiss();

        // The popup: a calendar of one day in the app's panel, a dialog named as a calendar date picker's, not modal.
        private Element Popup()
        {
            Side side = _sides[Math.Min(_calendarSide.Peek(), _sides.Length - 1)];
            DateOnly? shown = DayOf(side);
            (DateOnly min, DateOnly max) = Range();
            CalendarOptions given = _options.Calendar ?? new CalendarOptions();
            CalendarOptions? options = given with
            {
                Min = min,
                Max = max,
                DayDisabled = _options.DayDisabled,

                // An empty end opens at the month of the start: the end is most often near it (design §13.1, "範囲の欄", the author's
                // choice).
                DisplayMonth = given.DisplayMonth
                    ?? (shown is null && side.Index == 1 && DayOf(_sides[0]) is { } start ? Signal.Create(start) : null),
            };
            Action<Element, CalendarPart>? part = null;
            if (_options.CalendarLook is { } look)
            {
                (options, part) = look(options);
            }

            _chosen = Signal.Create(shown);
            CalendarState state = new(CalendarMode.Single, options, part) { OnChosen = () => Chosen(side) };
            Element calendar = state.Build(single: _chosen);
            _calendar = state;

            // A box of the field's own holds the panel, so that the dialog's context and information do not take the calendar's.
            Element panel = Box(_options.Panel?.Invoke(calendar) ?? calendar);
            _popupRoot = panel.Node;
            _tree.SetPartAccessibility(
                _popupRoot,
                new AccessibilityInfo { Role = SemanticsRole.Dialog, Name = Untracked(_strings).DatePickerHelpText }
            );
            return panel
                .PartKeyContext(PrimitiveKeyBindings.DatePickerPopupContext)
                .OnActionsOf<SelectAction>(PopupAction)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, PopupFocusOut);
        }

        // The day a field's calendar shows: its date's segments when they make a date, else its value's day, else none (today's
        // month then). This is the author's choice (design §13.1, "開いた時の月").
        private static DateOnly? DayOf(Side side) =>
            side.Segments?.ReadDate(out DateOnly typed) == true ? typed
            : side.Peek() is { } value ? DateOnly.FromDateTime(value)
            : null;

        // A day chosen: it writes the date's segments and keeps the time's, and the popup closes. With every segment of the fields
        // filled the field is read as Enter reads it; an empty segment left, the time's, takes the focus and nothing is read, so that
        // nothing is found wrong yet (design §13.1, "空の時刻", "選んだ時に読む").
        private void Chosen(Side side)
        {
            if (_chosen.Peek() is not { } day || side.Segments is not { } segments)
            {
                return;
            }

            segments.LoadDate(day);
            side.Edited = true;
            Render(side);
            _block?.Dismiss();
            int empty = segments.FirstEmpty();
            if (empty >= 0)
            {
                Activate(side, empty);
                _ = _tree.WindowOfPart(_root).Focus.Focus(side.Nodes[empty]);
                return;
            }

            foreach (Side other in _sides)
            {
                if (other.Segments?.FirstEmpty() >= 0)
                {
                    return;
                }
            }

            Read();
        }

        // The keys of the segments: Alt+Down, Alt+Up, and F4 open and close the calendar of the field that holds the focus (design
        // §13.1, "CalendarDatePicker から導いたこと"). A time picker's field passes them on to the picker, which opens its columns.
        private void FieldSelectAct(in ActionEvent<SelectAction> e)
        {
            if (!HasCalendar || e.Action.Step != SelectStep.Toggle || !Find(e.TargetNode, out Side? side) || side.KeepsDay)
            {
                e.Propagate();
                return;
            }

            ToggleCalendar(side);
        }

        // The keys of the popup: Alt+Up and F4 close it; Tab moves through it, and past its last stop (the grid) or before its first
        // it closes and the focus goes on from the field, as a calendar date picker's popup.
        private void PopupAction(in ActionEvent<SelectAction> e)
        {
            switch (e.Action.Step)
            {
                case SelectStep.Toggle:
                    CloseCalendar();
                    break;
                case SelectStep.CloseAndFocusNext:
                    if (_calendar?.InGrid(_tree.WindowOfPart(_root).Focus.Focused) == true)
                    {
                        CloseCalendar();
                        _ = _tree.WindowOfPart(_root).Actions.Dispatch(_tree.WindowOfPart(_root).Focus.KeyTarget, new FocusActions.Next());
                    }
                    else
                    {
                        _ = _tree.WindowOfPart(_root).Focus.MoveInTabOrder(backward: false);
                    }

                    break;
                case SelectStep.CloseAndFocusPrevious:
                    if (_calendar?.IsFirstStop(_tree.WindowOfPart(_root).Focus.Focused) == true)
                    {
                        CloseCalendar();
                    }
                    else
                    {
                        _ = _tree.WindowOfPart(_root).Focus.MoveInTabOrder(backward: true);
                    }

                    break;
                default:
                    e.Propagate();
                    break;
            }
        }

        // The focus moved out of the popup and the fields closes the popup, and the fields are read as the focus leaving them reads
        // them: the focus going into the popup read nothing (FocusOut).
        private void PopupFocusOut(in FocusEvent e)
        {
            NodeHandle focused = _tree.WindowOfPart(_root).Focus.Focused;
            if (CalendarIsOpen && !focused.IsNone && !InPopup(focused) && !Within(focused, _root))
            {
                _block!.Dismiss();
                Left();
            }
        }

        private bool InPopup(NodeHandle node) => CalendarIsOpen && !node.IsNone && Within(node, _popupRoot);

        // Whether a node is one of the fields' buttons.
        private bool IsButton(NodeHandle node)
        {
            foreach (Side side in _sides)
            {
                if (!side.Button.IsNone && node == side.Button)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
