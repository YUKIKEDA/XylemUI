using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The time picker's field and columns (design §13.1, "The date and time group", "DatePicker と TimePicker", "TimePicker").
/// </content>
public static partial class Primitive
{
    // One time picker: a segmented field of the time that opens a popup of columns, in the order of the field's segments.
    private sealed class RollingTimePicker(Signal<TimeOnly?> value, TimePickerOptions options) : RollingPickerState
    {
        private SegmentedFieldState _field = null!;
        private NodeHandle _anchor;
        private IReadOnlySignal<bool>? _use24;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;

        // What the open popup's columns are, and the format of the time they make.
        private SegmentKind[] _kinds = [];
        private DateFormatter? _format;

        protected override Func<Element, bool, Element>? Item => options.Item;

        protected override Func<PickerButton, Element, Element>? ButtonLook => options.Button;

        protected override Func<Element, Element>? Panel => options.Panel;

        protected override ShowMotion? Motion => options.Motion;

        protected override PickerLook? Look => options.Look;

        public Element Build()
        {
            if (options.Use24HourFormat is null && Localization.Use24HourFormat.TryUse(out IReadOnlySignal<bool>? use24))
            {
                _use24 = use24;
            }

            // The field makes the button, whose name is read before the picker's own start below.
            _strings = PrimitiveStrings.Use();

            // The field is the one a DateTimeField of the time is, with the popup's state for assistive technology (design §13.1,
            // "TimePicker の欄").
            _field = new SegmentedFieldState(
                SegmentedFieldMode.Time,
                new DateTimeFieldOptions
                {
                    ShowSeconds = options.ShowSeconds,
                    Use24HourFormat = options.Use24HourFormat,
                    Required = options.Required,
                    Problem = options.Problem,
                    Segment = options.Segment,
                    Field = options.Field,
                    SideDress = options.SideDress,
                    SegmentDress = options.SegmentDress,
                    Invalid = options.Invalid is { } invalid ? (invalid, Signal.Create(false)) : null,
                }
            )
            {
                Expanded = IsOpenSignal,
                Expand = Expand,
                Collapse = Close,
                Button = OpenButton,
            };
            Element anchor = Box(_field.Build(null, null, value));
            Start(anchor.Tree!);
            _anchor = anchor.Node;
            MakeBlock(_anchor);
            return anchor.PartKeyContext(PrimitiveKeyBindings.DatePickerContext).OnActionsOf<SelectAction>(FieldAction);
        }

        // The button that opens the popup, for the pointer (Issue #2091): as a calendar date picker's, it takes no focus and is no stop
        // of Tab, and assistive technology's Expand and Collapse open and close it.
        private Element OpenButton() =>
            FieldButton(options.ButtonContent?.Invoke() ?? Elements.Text("▾"), Toggle, ButtonAccessibility).OnExpand(Expand).OnCollapse(Close);

        private AccessibilityInfo ButtonAccessibility() =>
            new()
            {
                Role = SemanticsRole.Button,
                Name = _strings.Get().OpenTimePickerLabel,
                States = SemanticsStates.Expandable | (IsOpenSignal.Get() ? SemanticsStates.Expanded : 0),
            };

        protected override string DialogName(PrimitiveStrings strings) => strings.TimePickerDialHelpText;

        // Opens the popup: the field is read first, so that the time typed is the one the columns show, and takes the focus, so that
        // the popup gives it back there.
        protected override void Expand()
        {
            if (IsOpen)
            {
                return;
            }

            _field.Read();
            if (!InField(Tree.Focus.Focused))
            {
                _ = Tree.Focus.FocusFirstIn(_anchor);
            }

            OpenPopup();
        }

        protected override PickerColumn[] MakeColumns(LocaleData locale, PrimitiveStrings strings)
        {
            bool use24 = options.Use24HourFormat ?? Untracked(_use24 ?? Signal.Create(false));
            DateFormatter format = DateFormatter.FromSkeleton(locale, options.ShowSeconds ? "jms" : "jm", use24);
            _format = format;
            var segments = new DateTimeSegments(format, locale.Names);
            TimeOnly start = value.Peek() ?? TimeOnly.FromDateTime(Tree.Time.GetLocalNow().DateTime);
            _kinds = new SegmentKind[segments.Count];
            var columns = new PickerColumn[segments.Count];
            int step = options.MinuteIncrement;
            for (int i = 0; i < columns.Length; i++)
            {
                SegmentKind kind = segments.KindOf(i);
                _kinds[i] = kind;
                columns[i] = kind switch
                {
                    SegmentKind.Hour12 => new PickerColumn(
                        PickerPart.Hour,
                        strings.TimePickerHourLabel,
                        Labels(segments, i, 12, static h => new TimeOnly(h + 1 == 12 ? 0 : h + 1, 0)),
                        loop: true,
                        (start.Hour + 11) % 12
                    ),
                    SegmentKind.Hour24 => new PickerColumn(
                        PickerPart.Hour,
                        strings.TimePickerHourLabel,
                        Labels(segments, i, 24, static h => new TimeOnly(h, 0)),
                        loop: true,
                        start.Hour
                    ),
                    SegmentKind.Minute => new PickerColumn(
                        PickerPart.Minute,
                        strings.TimePickerMinuteLabel,
                        Labels(segments, i, (59 / step) + 1, m => new TimeOnly(0, m * step)),
                        loop: true,
                        start.Minute / step
                    ),
                    SegmentKind.Second => new PickerColumn(
                        PickerPart.Second,
                        strings.DateTimeSecondLabel,
                        Labels(segments, i, 60, static s => new TimeOnly(0, 0, s)),
                        loop: true,
                        start.Second
                    ),
                    _ => new PickerColumn(
                        PickerPart.DayPeriod,
                        strings.DateTimeDayPeriodLabel,
                        Labels(segments, i, 2, static p => new TimeOnly(p * 12, 0)),
                        loop: false,
                        start.Hour >= 12 ? 1 : 0
                    ),
                };
            }

            return columns;
        }

        protected override bool CanConfirm(PickerColumn[] columns) => true;

        protected override string TextOf(PickerColumn[] columns) => _format!.Of(Compose(columns)).ToString();

        protected override void Write(PickerColumn[] columns) => value.Set(Compose(columns));

        private TimeOnly Compose(PickerColumn[] columns)
        {
            int hour = 0;
            int minute = 0;
            int second = 0;
            bool pm = false;
            for (int i = 0; i < columns.Length; i++)
            {
                int at = columns[i].Value;
                switch (_kinds[i])
                {
                    case SegmentKind.Hour12:
                        hour = (at + 1) % 12;
                        break;
                    case SegmentKind.Hour24:
                        hour = at;
                        break;
                    case SegmentKind.Minute:
                        minute = at * options.MinuteIncrement;
                        break;
                    case SegmentKind.Second:
                        second = at;
                        break;
                    default:
                        pm = at == 1;
                        break;
                }
            }

            if (pm && hour < 12)
            {
                hour += 12;
            }

            return new TimeOnly(hour, minute, second);
        }

        // The rows' texts of a column: the segment's text for each item's time, in the field's digits and day period names.
        private static string[] Labels(DateTimeSegments segments, int segment, int count, Func<int, TimeOnly> timeOf)
        {
            var labels = new string[count];
            for (int i = 0; i < count; i++)
            {
                segments.Load(DateTime.MinValue + timeOf(i).ToTimeSpan());
                labels[i] = segments.TextOf(segment)!;
            }

            return labels;
        }

        // Alt+Down, Alt+Up, and F4 open and close the popup (design §13.1, "開閉"); the field's own keys are the segments'.
        private void FieldAction(in ActionEvent<SelectAction> e)
        {
            if (e.Action.Step == SelectStep.Toggle)
            {
                Toggle();
                return;
            }

            e.Propagate();
        }
    }
}
