using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The date picker's field and columns (design §13.1, "The date and time group", "DatePicker と TimePicker").
/// </content>
public static partial class Primitive
{
    // The columns of a date picker.
    private enum DatePart : byte
    {
        Day,
        Month,
        Year,
    }

    // One date picker: its field, a button that shows the day, the month, and the year each in its own text, and its columns.
    private sealed class RollingDatePicker : RollingPickerState
    {
        private readonly Signal<DateOnly?> _value;
        private readonly DatePickerOptions _options;
        private readonly Signal<string> _day = Signal.Create(string.Empty);
        private readonly Signal<string> _month = Signal.Create(string.Empty);
        private readonly Signal<string> _year = Signal.Create(string.Empty);
        private NodeHandle _field;

        // The formats of the columns and of the field's texts, and the locale they were made for.
        private DateFormatter? _dayFormat;
        private DateFormatter? _monthFormat;
        private DateFormatter? _yearFormat;
        private LocaleData? _formatLocale;

        // What the open popup's columns are, and the range and the date the popup opened with: a part with no column keeps the
        // date's (Avalonia's DatePickerPresenter.cs lines 541 to 543 and 567 at 12.1.4).
        private DatePart[] _parts = [];
        private DateOnly _min;
        private DateOnly _max;
        private DateOnly _opened;

        public RollingDatePicker(Signal<DateOnly?> value, DatePickerOptions options)
        {
            if (options is { Min: { } min, Max: { } max } && min > max)
            {
                throw new ArgumentException("The Min of a date picker is not after its Max.", nameof(options));
            }

            if (!options.ShowDay && !options.ShowMonth && !options.ShowYear)
            {
                throw new ArgumentException("A date picker shows one column at least.", nameof(options));
            }

            (_value, _options) = (value, options);
        }

        protected override Func<Element, bool, Element>? Item => _options.Item;

        protected override Func<PickerButton, Element, Element>? ButtonLook => _options.Button;

        protected override Func<Element, Element>? Panel => _options.Panel;

        protected override ShowMotion? Motion => _options.Motion;

        protected override PickerLook? Look => _options.Look;

        public Element Build()
        {
            Element row = Row();
            Start(row.Tree!);

            // The texts are made again when the locale changes, so that they follow its order.
            IReadOnlySignal<IReadOnlyList<LocaleData>> locale = Computed.Create<IReadOnlyList<LocaleData>>(() => [Locale.Get()]);
            row = row.For(locale, static l => l, l => Texts(l.Get()));
            Element field = (_options.Field?.Invoke(row) ?? row).Focusable();
            _field = field.Node;
            _options.Look?.FieldFocus?.Invoke(field);
            MakeBlock(_field);
            _ = Effect.Create(ShowValue);
            return field.PartKeyContext(PrimitiveKeyBindings.PickerFieldContext).OnClick(Toggle).OnActionsOf<SelectAction>(FieldAction);
        }

        protected override string DialogName(PrimitiveStrings strings) => strings.DatePickerHelpText;

        // Opens the popup from the field: the field takes the focus first, so that the popup gives it back to the field when it
        // closes (design §13.1, "開閉").
        protected override void Expand()
        {
            if (IsOpen)
            {
                return;
            }

            if (!InField(Tree.Focus.Focused) && Tree.Focus.CanFocus(_field))
            {
                _ = Tree.Focus.Focus(_field);
            }

            OpenPopup();
        }

        protected override PickerColumn[] MakeColumns(LocaleData locale, PrimitiveStrings strings)
        {
            DateOnly today = DateOnly.FromDateTime(Tree.Time.GetLocalNow().DateTime);
            _min = _options.Min ?? YearsAway(today, -100);
            _max = _options.Max ?? YearsAway(today, 100);
            DateOnly start = _value.Peek() ?? today;
            _opened =
                start < _min ? _min
                : start > _max ? _max
                : start;
            Formats(locale);
            _parts = PartsOf(locale);
            var columns = new PickerColumn[_parts.Length];
            for (int i = 0; i < columns.Length; i++)
            {
                columns[i] = _parts[i] switch
                {
                    DatePart.Day => new PickerColumn(PickerPart.Day, strings.DateTimeDayLabel, DayLabels(), loop: true, _opened.Day - 1),
                    DatePart.Month => new PickerColumn(PickerPart.Month, strings.DateTimeMonthLabel, MonthLabels(), loop: true, _opened.Month - 1),
                    _ => new PickerColumn(PickerPart.Year, strings.DateTimeYearLabel, YearLabels(), loop: false, _opened.Year - _min.Year),
                };
            }

            return columns;
        }

        // A date the columns make in the range; a day the month does not have (February 30th) makes none (design §13.1, "使える範囲").
        protected override bool CanConfirm(PickerColumn[] columns) => Compose(columns) is { } date && date >= _min && date <= _max;

        // As the field's value to assistive technology (ShowValue).
        protected override string TextOf(PickerColumn[] columns) => string.Join(' ', columns.Select(static column => column.Label));

        protected override void Write(PickerColumn[] columns)
        {
            if (Compose(columns) is { } date)
            {
                _value.Set(date);
            }
        }

        private DateOnly? Compose(PickerColumn[] columns)
        {
            int year = _opened.Year;
            int month = _opened.Month;
            int day = -1;
            for (int i = 0; i < columns.Length; i++)
            {
                int value = columns[i].Value;
                switch (_parts[i])
                {
                    case DatePart.Day:
                        day = value + 1;
                        break;
                    case DatePart.Month:
                        month = value + 1;
                        break;
                    default:
                        year = _min.Year + value;
                        break;
                }
            }

            int days = DateTime.DaysInMonth(year, month);
            if (day < 0)
            {
                // A picker that shows no day keeps the day it opened with, or the month's last.
                day = Math.Min(_opened.Day, days);
            }

            return day <= days ? new DateOnly(year, month, day) : null;
        }

        // The field's texts in the locale's order of yMd: a text for each part shown.
        private Element Texts(LocaleData locale)
        {
            DatePart[] parts = PartsOf(locale);
            var texts = new Element[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                IReadOnlySignal<string> text = TextOf(parts[i]);
                Element shown = Elements.Text(text.Get);
                texts[i] = _options.Look?.FieldText is { } look ? look(PartOf(parts[i]), i, shown) : shown;
            }

            // A theme that shares the field among the texts has the row fill the field.
            Element row = Row(texts);
            return _options.Look?.FieldText is null ? row : row.FlexGrow(1).MinWidth(0);
        }

        private static PickerPart PartOf(DatePart part) =>
            part switch
            {
                DatePart.Day => PickerPart.Day,
                DatePart.Month => PickerPart.Month,
                _ => PickerPart.Year,
            };

        private Signal<string> TextOf(DatePart part) =>
            part switch
            {
                DatePart.Day => _day,
                DatePart.Month => _month,
                _ => _year,
            };

        // Writes the value to the texts, or the columns' names without one (Issue #1002, PR 4's question 3), and the texts joined as
        // the field's value to assistive technology.
        private void ShowValue()
        {
            LocaleData locale = Locale.Get();
            PrimitiveStrings strings = Strings.Get();
            DateOnly? value = _value.Get();
            Formats(locale);
            _day.Set(value is { } d ? _dayFormat!.Of(d).ToString() : strings.DateTimeDayLabel);
            _month.Set(value is { } m ? _monthFormat!.Of(m).ToString() : strings.DateTimeMonthLabel);
            _year.Set(value is { } y ? _yearFormat!.Of(y).ToString() : strings.DateTimeYearLabel);
            DatePart[] parts = PartsOf(locale);
            var shown = new string[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                shown[i] = TextOf(parts[i]).Peek();
            }

            Tree.SetPartAccessibility(_field, new AccessibilityInfo { Role = SemanticsRole.Button, Value = string.Join(' ', shown) });
        }

        private void Formats(LocaleData locale)
        {
            if (_formatLocale == locale)
            {
                return;
            }

            _dayFormat = DateFormatter.FromSkeleton(locale, "d", use24HourFormat: false);
            _monthFormat = DateFormatter.FromSkeleton(locale, _options.MonthSkeleton, use24HourFormat: false);
            _yearFormat = DateFormatter.FromSkeleton(locale, "y", use24HourFormat: false);
            _formatLocale = locale;
        }

        // The parts shown, in the order of the fields of the locale's yMd (design §13.1, "列": CLDR's pattern, not .NET's).
        private DatePart[] PartsOf(LocaleData locale)
        {
            var parts = new List<DatePart>(3);
            foreach (DatePatternItem item in DateFormatter.FromSkeleton(locale, "yMd", use24HourFormat: false).Items)
            {
                DatePart? part = item.Symbol switch
                {
                    'd' when _options.ShowDay => DatePart.Day,
                    'M' or 'L' when _options.ShowMonth => DatePart.Month,
                    'y' when _options.ShowYear => DatePart.Year,
                    _ => null,
                };
                if (part is { } p && !parts.Contains(p))
                {
                    parts.Add(p);
                }
            }

            return [.. parts];
        }

        private string[] DayLabels()
        {
            var labels = new string[31];
            for (int day = 1; day <= 31; day++)
            {
                labels[day - 1] = _dayFormat!.Of(new DateOnly(2000, 1, day)).ToString();
            }

            return labels;
        }

        private string[] MonthLabels()
        {
            var labels = new string[12];
            for (int month = 1; month <= 12; month++)
            {
                labels[month - 1] = _monthFormat!.Of(new DateOnly(2000, month, 1)).ToString();
            }

            return labels;
        }

        private string[] YearLabels()
        {
            var labels = new string[_max.Year - _min.Year + 1];
            for (int i = 0; i < labels.Length; i++)
            {
                labels[i] = _yearFormat!.Of(new DateOnly(_min.Year + i, 1, 1)).ToString();
            }

            return labels;
        }

        // The keys of the field: Enter and Space open the popup, and Alt+Down, Alt+Up, and F4 open and close it (design §13.1,
        // "開閉").
        private void FieldAction(in ActionEvent<SelectAction> e)
        {
            switch (e.Action.Step)
            {
                case SelectStep.Toggle:
                    Toggle();
                    break;
                case SelectStep.Open:
                    Expand();
                    break;
                default:
                    e.Propagate();
                    break;
            }
        }
    }
}
