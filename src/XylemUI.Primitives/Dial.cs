using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The dial (design §13.1, "The selection group", "Dial").
/// </content>
public static partial class Primitive
{
    private static readonly DialOptions DefaultDialOptions = new();

    /// <summary>
    /// Makes a dial (design §13.1, "Dial"): a knob whose value turns between <see cref="DialOptions.StartAngle"/> and
    /// <see cref="DialOptions.EndAngle"/>. A circular press moves the value to the angle of the pointer and drags on; a horizontal or
    /// vertical drag moves it by how far the pointer moves, twice the width or the height for the whole range. A press takes the
    /// focus and the pointer, and the wheel goes on to the ancestors. The arrows, Page Up, Page Down, Home, and End move the value
    /// as a slider's do, and stop at the ends with <see cref="DialOptions.Wrap"/> too. The user's values are brought to the step. A
    /// value the app writes outside the range is shown at the end of the range and kept in the signal. It has no look:
    /// <see cref="DialOptions.Face"/> makes it, and draws the arc and the mark by reading the value.
    /// </summary>
    /// <param name="value">The value, written both ways.</param>
    /// <param name="options">The range, the steps, the angles, the input, and the look; the defaults when <see langword="null"/>.</param>
    /// <returns>The dial.</returns>
    /// <exception cref="ArgumentException">The options' <see cref="DialOptions.Minimum"/> is above their
    /// <see cref="DialOptions.Maximum"/>, or the face is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Dial(Signal<double> value, DialOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        options ??= DefaultDialOptions;
        if (options.Minimum > options.Maximum)
        {
            throw new ArgumentException("The Minimum of a dial is not above its Maximum.", nameof(options));
        }

        RequireScope(nameof(Dial));
        return new DialState(value, options).Element;
    }

    // One dial: its value, a drag, and what it tells assistive technology.
    private sealed class DialState : INodeWatcher, IAccessibilityRange
    {
        private readonly Signal<double> _value;
        private readonly DialOptions _options;
        private readonly UiTree _tree;
        private readonly NodeHandle _root;
        private readonly IReadOnlySignal<LocaleData> _locale = Localization.Data.Use();

        // The drag: its pointer, where it was pressed, the position (0 to 1) then, and the value when it started.
        private bool _dragging;

        // The number's text, kept while the value and the locale's format are the same (Issue #1537).
        private KeptText _text;
        private WindowInput? _input;
        private int _pointerId;
        private Vector2 _pressedAt;
        private double _positionAtPress;
        private double _startSignal;

        public DialState(Signal<double> value, DialOptions options)
        {
            (_value, _options) = (value, options);
            Element face = options.Face?.Invoke() ?? Box();
            (_tree, _root) = (face.Tree!, face.Node);
            _tree.SetPartAccessibility(_root, Roles.Slider);
            _tree.SetAccessibilityRange(_root, this);
            _tree.SetNodeWatcher(_root, this);
            Element = face.Focusable()
                .PartKeyContext(PrimitiveKeyBindings.SliderContext)
                .OnActionsOf<SliderAction>(Act)
                .OnSetRangeValue(SetAndEnd)
                .OnIncrement(() => SetAndEnd(Shown() + SmallStep))
                .OnDecrement(() => SetAndEnd(Shown() - SmallStep))
                .On(PointerEventKind.Down, EventPhase.Bubble, Down)
                .On(PointerEventKind.Move, EventPhase.Bubble, Move)
                .On(PointerEventKind.Up, EventPhase.Bubble, Up)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, Cancel);
            _ = Effect.Create(Show);
        }

        public Element Element { get; }

        /// <inheritdoc/>
        public SemanticsRange? Range => new(_options.Minimum, _options.Maximum, Shown(), SmallStep, LargeStep);

        /// <inheritdoc/>
        /// <remarks>The app's text, asked for at each read as it may read more than the value, else the number in the window's locale
        /// (issue #1043, item 5), the same string while the value and the format are the same.</remarks>
        public string? ValueText
        {
            get
            {
                double shown = Shown();
                if (_options.ValueText is { } text)
                {
                    return text(shown);
                }

                NumberFormatter format = _locale.Get().DecimalFormat;
                return _text.TryGet(format, 0, shown, out string? same) ? same : _text.Keep(format, 0, shown, format.Of(shown).ToString());
            }
        }

        /// <inheritdoc/>
        public string? Name => null;

        // The change of an arrow: the step, or a hundredth of the range for a dial that takes any value.
        private double SmallStep => _options.Step > 0 ? _options.Step : (_options.Maximum - _options.Minimum) / 100;

        // The change of Page Up and Page Down: the large step, else ten steps, else a tenth of the range.
        private double LargeStep =>
            _options.LargeStep > 0 ? _options.LargeStep
            : _options.Step > 0 ? _options.Step * 10
            : (_options.Maximum - _options.Minimum) / 10;

        /// <inheritdoc/>
        public void AfterLayout() { }

        /// <inheritdoc/>
        public void DisabledChanged()
        {
            // A drag ends when the dial is disabled, as at the release (design §13.1, "Slider").
            if (_dragging && _tree.Nodes.IsAlive(_root) && (_tree.Nodes.GetRef(_root).Pseudo & PseudoState.Disabled) != 0)
            {
                WindowInput? input = _input;
                int pointer = _pointerId;
                EndDrag();
                input?.CapturePointer(pointer, default);
            }
        }

        // The value shown: the app's, brought into the range; NaN at the minimum.
        private double Shown()
        {
            double value = _value.Peek();
            return Math.Clamp(double.IsNaN(value) ? _options.Minimum : value, _options.Minimum, _options.Maximum);
        }

        // The value's place in the range, from 0 at the minimum to 1 at the maximum.
        private double PositionOf(double value)
        {
            double span = _options.Maximum - _options.Minimum;
            return span > 0 ? (value - _options.Minimum) / span : 0;
        }

        // Writes the user's value: to the nearest step (a value halfway between two goes away from the minimum), into the range.
        private void Set(double value)
        {
            double step = _options.Step;
            if (step > 0)
            {
                value = _options.Minimum + (Math.Round((value - _options.Minimum) / step, MidpointRounding.AwayFromZero) * step);
            }

            value = Math.Clamp(value, _options.Minimum, _options.Maximum);
            if (!_value.Peek().Equals(value))
            {
                _value.Set(value);
            }
        }

        // Sets a value and ends the change when the signal changed: a key, and assistive technology.
        private void SetAndEnd(double value)
        {
            double start = _value.Peek();
            Set(value);
            EndIfChanged(start);
        }

        private void EndIfChanged(double start)
        {
            if (!_value.Peek().Equals(start))
            {
                _options.ChangeEnd?.Invoke();
            }
        }

        // A change of the value or of the window's locale tells assistive technology; the face redraws by reading the signal itself.
        private void Show()
        {
            _ = _value.Get();
            _ = _locale.Get();
            _tree.MarkAccessibilitySelf(_root);
        }

        // The position (0 to 1) a point gives, or NaN for none: by its angle for a circular dial, as Qt Quick's circularPositionAt
        // (qquickdial.cpp lines 165 to 198), else by how far it is from the press (linearPositionAt, lines 200 to 221).
        private double PositionAt(Vector2 point)
        {
            Rect box = _tree.Nodes.GetRef(_root).Layout.Rect;
            double position = PositionOf(Shown());
            if (_options.InputMode != DialInputMode.Circular)
            {
                double distance = _options.InputMode == DialInputMode.Horizontal ? point.X - _pressedAt.X : _pressedAt.Y - point.Y;
                double area = (_options.InputMode == DialInputMode.Horizontal ? box.Width : box.Height) * 2;
                return area > 0 ? Math.Clamp(_positionAtPress + (distance / area), 0, 1) : _positionAtPress;
            }

            double start = _options.StartAngle;
            double end = _options.EndAngle;
            if (end == start)
            {
                return double.NaN;
            }

            // The angle from the top, clockwise, of the point around the center.
            double yy = (box.Height / 2.0) - point.Y;
            double xx = point.X - (box.Width / 2.0);
            double alpha = xx != 0 || yy != 0 ? (-Math.Atan2(yy, xx) / Math.PI * 180) + 90 : 0;
            if (alpha < start && alpha + 360 < end)
            {
                alpha += 360;
            }
            else if (alpha >= end && alpha - 360 >= start)
            {
                alpha -= 360;
            }

            if (_options.Wrap)
            {
                // Out of the angles, to the nearer end.
                if ((alpha < start || alpha > end) && Math.Abs(alpha - start) > Math.Abs(end - alpha - 360))
                {
                    alpha += 360;
                }
                else if ((alpha < start || alpha > end) && Math.Abs(alpha - start - 360) < Math.Abs(end - alpha))
                {
                    alpha -= 360;
                }
            }
            else
            {
                // As near the angle of the value as can be, so that a drag past an end stays there.
                double angle = start + (position * (end - start));
                if (Math.Abs(angle - alpha) > Math.Abs(angle - (alpha + 360)))
                {
                    alpha += 360;
                }

                if (Math.Abs(angle - alpha) > Math.Abs(angle - (alpha - 360)))
                {
                    alpha -= 360;
                }
            }

            double at = Math.Clamp((alpha - start) / (end - start), 0, 1);

            // Without Wrap, a jump of more than half of an arc of 180 degrees or more is the seam, which the value does not cross (Qt
            // Quick's isLargeChange, lines 247 to 252, and handleMove, line 282). Qt compares the signed arc, so its check never holds
            // for an end angle below the start angle; the absolute arc here holds for both directions (design §13.1, "Dial").
            return !_options.Wrap && Math.Abs(end - start) >= 180 && Math.Abs(at - position) > 0.5 ? double.NaN : at;
        }

        private void MoveTo(Vector2 point)
        {
            double at = PositionAt(point);
            if (!double.IsNaN(at))
            {
                Set(_options.Minimum + (at * (_options.Maximum - _options.Minimum)));
            }
        }

        // A press takes the focus and the pointer; a circular one moves the value to its angle (design §13.1, "Dial").
        private void Down(in PointerEvent e)
        {
            if (e.Button != PointerButton.Left || _dragging)
            {
                return;
            }

            // The capture first: it sends the node the press captured before a cancel, which ends no drag yet.
            e.Capture(new Element(_tree, _root));
            (_dragging, _input, _pointerId) = (true, e.Input, e.PointerId);
            _startSignal = _value.Peek();
            _pressedAt = e.LocalPosition;
            _positionAtPress = PositionOf(Shown());
            if (_tree.Focus.Focused != _root && _tree.Focus.CanFocus(_root))
            {
                _ = _tree.Focus.Focus(_root);
            }

            if (_options.InputMode == DialInputMode.Circular)
            {
                MoveTo(e.LocalPosition);
            }

            e.StopPropagation();
        }

        private void Move(in PointerEvent e)
        {
            if (!_dragging || e.PointerId != _pointerId)
            {
                return;
            }

            e.StopPropagation();
            MoveTo(e.LocalPosition);
        }

        private void Up(in PointerEvent e)
        {
            if (!_dragging || e.PointerId != _pointerId || e.Button != PointerButton.Left)
            {
                return;
            }

            e.StopPropagation();
            EndDrag();
        }

        // A lost capture (the window went inactive) ends the drag as a release does.
        private void Cancel(in PointerEvent e)
        {
            if (_dragging && e.PointerId == _pointerId)
            {
                EndDrag();
            }
        }

        private void EndDrag()
        {
            (_dragging, _input) = (false, null);
            EndIfChanged(_startSignal);
        }

        // The keys; each that moves the value ends a change. They stop at the ends, also with Wrap.
        private void Act(in ActionEvent<SliderAction> e)
        {
            if (e.TargetNode != _root)
            {
                e.Propagate();
                return;
            }

            double value = Shown();
            double next = e.Action.Step switch
            {
                SliderStep.Increase => value + SmallStep,
                SliderStep.Decrease => value - SmallStep,
                SliderStep.IncreaseLarge => value + LargeStep,
                SliderStep.DecreaseLarge => value - LargeStep,
                SliderStep.ToMinimum => _options.Minimum,
                _ => _options.Maximum,
            };
            SetAndEnd(next);
        }
    }
}
