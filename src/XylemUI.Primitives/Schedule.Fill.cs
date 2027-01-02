using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The order in which the boxes of the hours are made (Issue #2074): those in view with the frame that shows the days, the others over
/// the next frames.
/// </content>
public static partial class Primitive
{
    private sealed partial class ScheduleState<TKey>
    {
        // The boxes made between two looks at the clock.
        private const int FillStep = 8;

        // The boxes out of view that a frame makes at most. Their layout, with the shaping of their text, comes after the clock was looked
        // at and takes several times as long as making them: with the time alone as the limit, one frame took 70 boxes and ran late.
        private const int FillMost = 32;

        // The time a frame has for making them, which stops a slow machine or a slow look of the app's earlier.
        private static readonly TimeSpan FillTime = TimeSpan.FromMilliseconds(2);

        // The columns of the days, and whether one of them has appointments without a box.
        private readonly List<DayFill> _fills = [];
        private readonly Signal<bool> _filling = Signal.Create(false);

        // Made with the schedule, so that the first frame that fills allocates nothing for it.
        private readonly Filler _filler;

        // The appointment that takes the focus once it has a box.
        private ScheduleSegment<TKey>? _wanted;

        // The segments of a day that have a box now: those with one before, those in view, and those the keys may go to; then, of the
        // others, as many as there are boxes to take and as the frame has asked for.
        private ScheduleSegment<TKey>[] Choose(DayFill day, ScheduleSegment<TKey>[] segments)
        {
            float perMinute = _options.HourHeight / 60;
            float top = _scroll.OffsetValue.Y / perMinute;
            float bottom = top + (_scroll.ViewportValue.Height / perMinute);
            bool[] made = new bool[segments.Length];
            int left = segments.Length;
            for (int i = 0; i < segments.Length; i++)
            {
                ScheduleSegment<TKey> at = segments[i];
                made[i] = i == 0 || (at.Start < bottom && at.End > top) || day.Rows.Has(at.Appointment.Key) || IsNeeded(at.Appointment.Key);
                left -= made[i] ? 1 : 0;
            }

            int more = Math.Max(ReusesBoxes ? day.Rows.Count - (segments.Length - left) : 0, 0) + day.TakeMore();
            for (int i = 0; i < segments.Length && more > 0 && left > 0; i++)
            {
                if (!made[i])
                {
                    made[i] = true;
                    more--;
                    left--;
                }
            }

            day.Left = left;
            return left == 0 ? segments : [.. segments.Where((_, i) => made[i])];
        }

        // Whether an appointment has a box wherever it is: the selected one, which Tab stops at, and the one that takes the focus.
        private bool IsNeeded(TKey key) =>
            (_selected.Peek() is { } selected && Keys.Equals(selected.Key, key))
            || (_wanted is { } wanted && Keys.Equals(wanted.Appointment.Key, key));

        // Makes what comes into view, or is selected, at once while boxes are left to make. After the last one, a scroll costs nothing here.
        private void FillInView()
        {
            if (!_filling.Get())
            {
                return;
            }

            _ = _scroll.Offset.Get();
            _ = _scroll.Viewport.Get();
            _ = _selected.Get();
            _filler.Start();
            FillAll();
        }

        private void FillAll()
        {
            foreach (DayFill day in _fills)
            {
                day.Ask(more: 0);
            }
        }

        // Gives an appointment a box now, whatever the frame's time, and the focus with it.
        private void FocusOnceMade(ScheduleSegment<TKey> segment)
        {
            _wanted = segment;
            FillAll();
            ReactiveRuntime.WhenSettled(() =>
            {
                _wanted = null;
                if (BoxOf(segment) is { IsNone: false } box)
                {
                    _ = _tree.WindowOfPart(_root).Focus.Focus(box);
                }
            });
        }

        private NodeHandle BoxOf(ScheduleSegment<TKey> segment)
        {
            foreach ((NodeHandle node, ScheduleSegment<TKey> at) in _boxes)
            {
                if (at == segment)
                {
                    return node;
                }
            }

            return default;
        }

        // The first box of an appointment, and its first segment of the hours for one that has no box yet.
        private NodeHandle BoxOf(TKey key, out ScheduleSegment<TKey>? unmade)
        {
            unmade = null;
            foreach ((NodeHandle node, ScheduleSegment<TKey> at) in _boxes)
            {
                if (Keys.Equals(at.Appointment.Key, key))
                {
                    return node;
                }
            }

            // The month makes all of its boxes, and does not ask the app for the days of the other views.
            if (_view.Peek().IsMonth)
            {
                return default;
            }

            foreach (ScheduleSegment<TKey>[] day in _layout.Get().Timed)
            {
                foreach (ScheduleSegment<TKey> segment in day)
                {
                    if (Keys.Equals(segment.Appointment.Key, key))
                    {
                        unmade = segment;
                        return default;
                    }
                }
            }

            return default;
        }

        // A day's column: its rows, and how many of its appointments have no box.
        private sealed class DayFill
        {
            private readonly Signal<int> _asked = Signal.Create(0);
            private int _more;

            public ScheduleRows<TKey> Rows { get; } = new();

            public int Left { get; set; }

            // The boxes are chosen again while some are left, with so many more out of view.
            public void Ask(int more)
            {
                if (Left > 0)
                {
                    _more = more;
                    _asked.Set(_asked.Peek() + 1);
                }
            }

            // The boxes out of view asked for, once; read by what chooses the boxes, which then runs at the next Ask.
            public int TakeMore()
            {
                _ = _asked.Get();
                (int more, _more) = (_more, 0);
                return more;
            }
        }

        // Makes the boxes out of view, FillStep at a time in the order of the days, up to FillMost and FillTime a frame.
        private sealed class Filler(ScheduleState<TKey> schedule) : Ticking
        {
            private bool _runs;
            private bool _waits;

            // The frame that shows the days makes none out of view: it has those in view to make.
            public void Start()
            {
                if (!_runs)
                {
                    (_runs, _waits) = (true, true);
                    schedule._tree.WindowOfPart(schedule._root).Animations.Add(this);
                }
            }

            internal override bool Tick(TimeSpan now)
            {
                if (_waits)
                {
                    _waits = false;
                    return true;
                }

                TimeProvider time = schedule._tree.WindowOfPart(schedule._root).Time;
                long start = time.GetTimestamp();
                int asked = 0;
                while (schedule._fills.Find(static day => day.Left > 0) is { } day)
                {
                    day.Ask(FillStep);
                    asked += FillStep;
                    if (asked >= FillMost || time.GetElapsedTime(start) >= FillTime)
                    {
                        return true;
                    }
                }

                schedule._filling.Set(false);
                _runs = false;
                return false;
            }
        }
    }
}
