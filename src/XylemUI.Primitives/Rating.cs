using System.Reflection;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The rating (design §13.1, "The selection group", "Rating").
/// </content>
public static partial class Primitive
{
    private static readonly RatingOptions DefaultRatingOptions = new();

    /// <summary>
    /// Makes a rating (design §13.1, "Rating"): a row of <see cref="RatingOptions.Max"/> stars, each made once by
    /// <paramref name="item"/> from a signal of what it shows, which its element reads to draw itself, so that a change of the value
    /// makes no element. The release of a press on a star gives its value, or half of it on its left half with a step of 0.5; with
    /// <see cref="RatingOptions.AllowClear"/>, a press on the star of the value and one left of the stars take the value away. The
    /// pointer over the stars shows the value a press would give. Right and Up raise the value by the step, Left and Down lower it,
    /// and End gives the largest; Home, and Left or Down from the smallest value, take the value away, or give the smallest without
    /// <see cref="RatingOptions.AllowClear"/>. To assistive technology it is a slider read as a rating. A value the app writes outside
    /// the range is shown at its end and kept in the signal. It has no look.
    /// </summary>
    /// <param name="value">The value, <see langword="null"/> for none, written both ways.</param>
    /// <param name="item">Makes the element of a star from the signal of what it shows: a node of the current tree with no parent.</param>
    /// <param name="options">The stars, the step, and the input; the defaults when <see langword="null"/>.</param>
    /// <returns>The rating.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, there is no current scope, or no tables of
    /// a locale are provided.</exception>
    /// <exception cref="ArgumentException">An element is no node, is of another tree, or has a parent.</exception>
    public static Element Rating(Signal<double?> value, Func<IReadOnlySignal<RatingItem>, Element> item, RatingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(item);
        RequireScope(nameof(Rating));
        return new RatingState(value, item, options ?? DefaultRatingOptions).Element;
    }

    // One rating: its value, the value the pointer shows, its stars' signals, and what it tells assistive technology.
    private sealed class RatingState : INodeWatcher, IAccessibilityRange
    {
        private readonly Signal<double?> _value;
        private readonly RatingOptions _options;
        private readonly IReadOnlySignal<PrimitiveStrings> _strings;
        private readonly Signal<RatingItem>[] _items;
        private readonly NodeHandle[] _stars;
        private readonly UiTree _tree;
        private readonly NodeHandle _root;

        // The value under the pointer, which a press would give; NaN while the pointer is not over the stars.
        private readonly Signal<double> _preview = Signal.Create(double.NaN);

        // The value's or the placeholder's label, kept while the number and the strings are the same (Issue #1537).
        private KeptText _label;

        // The strings last checked by IsOwn, and whether their class is the framework's.
        private PrimitiveStrings? _checked;
        private bool _own;

        private bool _pressed;
        private int _pointerId;

        public RatingState(Signal<double?> value, Func<IReadOnlySignal<RatingItem>, Element> item, RatingOptions options)
        {
            (_value, _options) = (value, options);
            _strings = PrimitiveStrings.Use();
            _items = new Signal<RatingItem>[options.Max];
            _stars = new NodeHandle[options.Max];
            var stars = new Element[options.Max];
            for (int i = 0; i < stars.Length; i++)
            {
                _items[i] = Signal.Create(new RatingItem(i, 0, RatingItemStates.None));
                stars[i] = item(_items[i]);
            }

            Element root = Row(stars);
            (_tree, _root) = (root.Tree!, root.Node);
            for (int i = 0; i < stars.Length; i++)
            {
                _stars[i] = stars[i].Node;
            }

            _tree.SetPartAccessibility(_root, Roles.Slider);
            _tree.SetAccessibilityRange(_root, this);
            if (!options.IsReadOnly)
            {
                // A read-only rating takes no input, and with no handler of assistive technology the tree writes it read-only
                // (design §13.1, "Rating", PR #1047's question 12).
                _tree.SetNodeWatcher(_root, this);
                root = root.Focusable()
                    .PartKeyContext(PrimitiveKeyBindings.RatingContext)
                    .OnActionsOf<SliderAction>(Act)
                    .OnSetRangeValue(v => Write(FromUser(v)))
                    .OnIncrement(() => Write(Raised()))
                    .OnDecrement(() => Write(Lowered()))
                    .On(PointerEventKind.Down, EventPhase.Bubble, Down)
                    .On(PointerEventKind.Move, EventPhase.Bubble, Move)
                    .On(PointerEventKind.Up, EventPhase.Bubble, Up)
                    .On(PointerEventKind.Leave, EventPhase.Bubble, Leave)
                    .On(PointerEventKind.Cancel, EventPhase.Bubble, Cancel);
            }

            Element = root;
            _ = Effect.Create(Show);
            _ = Effect.Create(Describe);
        }

        public Element Element { get; }

        /// <inheritdoc/>
        public SemanticsRange? Range => new(0, _options.Max, Shown() ?? 0, _options.Step, _options.Step);

        /// <inheritdoc/>
        public string? ValueText
        {
            get
            {
                // WinUI's RatingControlAutomationPeer.cpp lines 28 to 52.
                PrimitiveStrings strings = _strings.Get();
                if (!IsOwn(strings))
                {
                    return Shown() is { } shown ? strings.RatingValueLabel(shown, _options.Max)
                        : Placeholder() is { } community ? strings.RatingCommunityValueLabel(community, _options.Max)
                        : strings.RatingUnsetLabel;
                }

                if (Shown() is { } value)
                {
                    return _label.TryGet(strings, 0, value, out string? same)
                        ? same
                        : _label.Keep(strings, 0, value, strings.RatingValueLabel(value, _options.Max));
                }

                if (Placeholder() is { } placeholder)
                {
                    return _label.TryGet(strings, 1, placeholder, out string? same)
                        ? same
                        : _label.Keep(strings, 1, placeholder, strings.RatingCommunityValueLabel(placeholder, _options.Max));
                }

                return strings.RatingUnsetLabel;
            }
        }

        /// <inheritdoc/>
        public string? Name => null;

        // Whether the strings are an object of the framework's classes: the base and its locales' classes, in this assembly and in
        // XylemUI.Primitives.Translations, whose texts depend on the number and the locale's tables alone. An app's override
        // (PrimitiveStrings.Override, design §4.11, "差し替え") can read other state in its labels, so its text is asked for each
        // time, as before Issue #1537. The check runs once for each strings object, when the locale or the override changes.
        private bool IsOwn(PrimitiveStrings strings)
        {
            if (!ReferenceEquals(strings, _checked))
            {
                Assembly assembly = strings.GetType().Assembly;
                _own = assembly == typeof(PrimitiveStrings).Assembly || assembly.GetName().Name == "XylemUI.Primitives.Translations";
                _checked = strings;
            }

            return _own;
        }

        /// <inheritdoc/>
        public void AfterLayout() { }

        /// <inheritdoc/>
        public void DisabledChanged()
        {
            // A disabled rating gets no pointer's events: the press and the value it shows end here.
            if (_tree.Nodes.IsAlive(_root) && (_tree.Nodes.GetRef(_root).Pseudo & PseudoState.Disabled) != 0)
            {
                _pressed = false;
                Preview(double.NaN);
            }
        }

        // The value shown: the app's, within 0 and the number of stars; null for none, and for NaN.
        private double? Shown() => _value.Peek() is { } value && !double.IsNaN(value) ? Math.Clamp(value, 0, _options.Max) : null;

        private double? Placeholder() => _options.Placeholder is { } value && !double.IsNaN(value) ? Math.Clamp(value, 0, _options.Max) : null;

        // Each star's fill and states, from the value under the pointer, else the value, else the placeholder; and the value to
        // assistive technology.
        private void Show()
        {
            _ = _value.Get();
            double preview = _preview.Get();
            RatingItemStates states = RatingItemStates.None;
            double shown;
            if (!double.IsNaN(preview))
            {
                (shown, states) = (preview, RatingItemStates.Preview);
            }
            else if (Shown() is { } own)
            {
                shown = own;
            }
            else if (Placeholder() is { } placeholder)
            {
                (shown, states) = (placeholder, RatingItemStates.Placeholder);
            }
            else
            {
                shown = 0;
            }

            for (int i = 0; i < _items.Length; i++)
            {
                var next = new RatingItem(i, Math.Clamp(shown - i, 0, 1), states);
                if (_items[i].Peek() != next)
                {
                    _items[i].Set(next);
                }
            }

            _tree.MarkAccessibilitySelf(_root);
        }

        // The kind of part assistive technology reads, in the window's language (WinUI's RatingControlAutomationPeer.cpp lines 17 to
        // 19).
        private void Describe()
        {
            PrimitiveStrings strings = _strings.Get();
            if (_tree.Nodes.IsAlive(_root))
            {
                _tree.SetAccessibilityRoleDescription(_root, strings.RatingRoleDescription);
            }
        }

        // A value brought to the nearest step.
        private double Snap(double value) => Math.Round(value / _options.Step, MidpointRounding.AwayFromZero) * _options.Step;

        // The value 0 the user gives takes the value away, or gives the smallest without AllowClear (WinUI's SetRatingTo,
        // RatingControl.cpp lines 583 to 615).
        private double? Least => _options.AllowClear ? null : _options.Step;

        // A value from assistive technology, which the tree brought into the range: to the nearest step (design §13.1, "Rating").
        private double? FromUser(double value)
        {
            double snapped = Snap(value);
            return snapped <= 0 ? Least : snapped;
        }

        // Right and Up: from none, the smallest value; else a step more, stopping at the largest.
        private double? Raised() => Shown() is { } value ? Math.Min(Snap(value) + _options.Step, _options.Max) : _options.Step;

        // Left and Down: from none, none; from the smallest value, none or the smallest; else a step less.
        private double? Lowered()
        {
            if (Shown() is not { } value)
            {
                return null;
            }

            double snapped = Snap(value);
            return snapped - _options.Step < _options.Step ? Least : snapped - _options.Step;
        }

        private void Write(double? value)
        {
            if (!Nullable.Equals(_value.Peek(), value))
            {
                _value.Set(value);
            }
        }

        // The keys (design §13.1, "Rating"): Page Up and Page Down are none of the rating's, and go on.
        private void Act(in ActionEvent<SliderAction> e)
        {
            if (e.TargetNode != _root)
            {
                e.Propagate();
                return;
            }

            switch (e.Action.Step)
            {
                case SliderStep.Increase:
                    Write(Raised());
                    break;
                case SliderStep.Decrease:
                    Write(Lowered());
                    break;
                case SliderStep.ToMinimum:
                    Write(Least);
                    break;
                case SliderStep.ToMaximum:
                    Write(_options.Max);
                    break;
                default:
                    e.Propagate();
                    break;
            }
        }

        // The value a point along the row gives: the stars before it, and the star under it, or half of it on its left half with a
        // step of 0.5; 0 left of the first star, the largest right of the last.
        private double ValueAt(float x)
        {
            for (int i = 0; i < _stars.Length; i++)
            {
                Rect star = _tree.Nodes.GetRef(_stars[i]).Layout.Rect;
                if (x < star.X)
                {
                    return i;
                }

                if (x < star.X + star.Width)
                {
                    return _options.Step < 1 && x < star.X + (star.Width / 2) ? i + 0.5 : i + 1;
                }
            }

            return _options.Max;
        }

        private void Preview(double value)
        {
            if (!_preview.Peek().Equals(value))
            {
                _preview.Set(value);
            }
        }

        // The press holds the pointer, so that a release left of the stars takes the value away (WinUI's
        // OnPointerPressedBackgroundStackPanel, RatingControl.cpp lines 904 to 915).
        private void Down(in PointerEvent e)
        {
            if (e.Button != PointerButton.Left || _pressed)
            {
                return;
            }

            e.Capture(new Element(_tree, _root));
            (_pressed, _pointerId) = (true, e.PointerId);
            Preview(ValueAt(e.LocalPosition.X));
            e.StopPropagation();
        }

        private void Move(in PointerEvent e)
        {
            if (_pressed && e.PointerId != _pointerId)
            {
                return;
            }

            Preview(ValueAt(e.LocalPosition.X));
        }

        // The release gives the value under it; on the star of the value, it takes the value away with AllowClear (WinUI's
        // OnPointerReleasedBackgroundStackPanel and SetRatingTo, RatingControl.cpp lines 917 to 925 and 583 to 615).
        private void Up(in PointerEvent e)
        {
            if (!_pressed || e.PointerId != _pointerId || e.Button != PointerButton.Left)
            {
                return;
            }

            _pressed = false;
            e.StopPropagation();
            double at = ValueAt(e.LocalPosition.X);
            Write(
                at <= 0 ? Least
                : _options.AllowClear && Shown() == at ? null
                : at
            );

            // The pointer left while it was held: no star is under it now.
            Rect box = _tree.Nodes.GetRef(_root).Layout.Rect;
            if (e.LocalPosition.X < 0 || e.LocalPosition.Y < 0 || e.LocalPosition.X >= box.Width || e.LocalPosition.Y >= box.Height)
            {
                Preview(double.NaN);
            }
        }

        private void Leave(in PointerEvent e)
        {
            if (!_pressed)
            {
                Preview(double.NaN);
            }
        }

        private void Cancel(in PointerEvent e)
        {
            if (_pressed && e.PointerId == _pointerId)
            {
                _pressed = false;
                Preview(double.NaN);
            }
        }
    }
}
