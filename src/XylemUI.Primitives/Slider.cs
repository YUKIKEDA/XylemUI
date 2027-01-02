using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The slider and the range slider (design §13.1, "The selection group", "Slider" and "The range slider").
/// </content>
public static partial class Primitive
{
    private static readonly SliderOptions DefaultSliderOptions = new();

    /// <summary>
    /// Makes a slider (design §13.1, "Slider"): the track, which gives the slider its size, and a thumb that a transform moves to
    /// the value, so that a change of the value runs no layout. A press on the track moves the value there and drags on; a press on
    /// the thumb drags it from where it was pressed. A press takes the focus and the pointer, wins over a scroll container's touch
    /// drag, and the wheel goes on to the ancestors. The arrows, Page Up, Page Down, Home, and End move the value. A value the app
    /// writes outside the range is shown at the end of the range and kept in the signal; the user's values are brought into the
    /// range and to the step. It has no look: <see cref="SliderOptions.Track"/> and <see cref="SliderOptions.Thumb"/> make it.
    /// </summary>
    /// <param name="value">The value, written both ways.</param>
    /// <param name="options">The range, the steps, the orientation, and the look; the defaults when <see langword="null"/>.</param>
    /// <returns>The slider.</returns>
    /// <exception cref="ArgumentException">The options' <see cref="SliderOptions.Minimum"/> is above their
    /// <see cref="SliderOptions.Maximum"/>, or an element made for the slider is no node, is of another tree, or has a
    /// parent.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Slider(Signal<double> value, SliderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        options = CheckSlider(options);
        RequireScope(nameof(Slider));
        return new SliderState(value, null, options).Element;
    }

    /// <summary>
    /// Makes a range slider (design §13.1, "The range slider"): a slider of two thumbs, the start and the end, which do not pass each
    /// other and can meet. Tab stops at each, and each is a slider to assistive technology, whose range the other thumb narrows. A
    /// press on the track moves the nearer thumb; a press where the two meet moves the one the first move goes toward, and none
    /// when it does not move. The rest is as the slider of one value.
    /// </summary>
    /// <param name="value">The start and the end, written both ways.</param>
    /// <param name="options">The range, the steps, the orientation, the names of the thumbs, and the look; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The slider.</returns>
    /// <exception cref="ArgumentException">The options' <see cref="SliderOptions.Minimum"/> is above their
    /// <see cref="SliderOptions.Maximum"/>, or an element made for the slider is no node, is of another tree, or has a
    /// parent.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Slider(Signal<SliderRange> value, SliderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        options = CheckSlider(options);
        RequireScope(nameof(Slider));
        return new SliderState(null, value, options).Element;
    }

    // The check of two fields together, which their init accessors cannot make (design §13.1, "The shape of the API").
    private static SliderOptions CheckSlider(SliderOptions? options)
    {
        options ??= DefaultSliderOptions;
        if (options.Minimum > options.Maximum)
        {
            throw new ArgumentException("The Minimum of a slider is not above its Maximum.", nameof(options));
        }

        return options;
    }

    // One slider: its value, its thumbs, a drag, and the layout the thumbs' transforms are made from.
    private sealed class SliderState : INodeWatcher
    {
        // How long the value tip stays after a pointer's release (Flutter's _minimumInteractionTime, slider.dart line 1226).
        private static readonly TimeSpan TipAfterRelease = TimeSpan.FromMilliseconds(500);

        private readonly Signal<double>? _single;
        private readonly Signal<SliderRange>? _range;
        private readonly SliderOptions _options;
        private readonly UiTree _tree;
        private readonly NodeHandle _root;
        private readonly SliderThumbState[] _thumbs;
        private readonly bool _vertical;
        private readonly IReadOnlySignal<LocaleData> _locale = Localization.Data.Use();

        // The number's text of each thumb, by SliderThumb, kept while its value and the locale's format are the same (Issue #1537).
        private readonly KeptText[] _texts = new KeptText[3];

        // The drag: its thumb (none while two thumbs that meet wait for the first move), its pointer, where it holds the thumb from
        // the thumb's center along the axis, and the value when it started.
        private bool _dragging;
        private SliderThumbState? _dragged;
        private WindowInput? _input;
        private int _pointerId;
        private float _grab;
        private float _pressedAt;
        private SliderRange _startSignal;

        public SliderState(Signal<double>? single, Signal<SliderRange>? range, SliderOptions options)
        {
            (_single, _range, _options) = (single, range, options);
            _vertical = options.Orientation == SemanticsOrientation.Vertical;
            Element track = options.Track?.Invoke() ?? Box();
            if (single is not null)
            {
                _thumbs = [new SliderThumbState(this, SliderThumb.Single, MakeThumb(SliderThumb.Single))];
            }
            else
            {
                _thumbs =
                [
                    new SliderThumbState(this, SliderThumb.Start, MakeThumb(SliderThumb.Start)),
                    new SliderThumbState(this, SliderThumb.End, MakeThumb(SliderThumb.End)),
                ];
            }

            Element root =
                _thumbs.Length == 1
                    ? (_vertical ? Row(track, _thumbs[0].Element) : Column(track, _thumbs[0].Element))
                    : (_vertical ? Row(track, _thumbs[0].Element, _thumbs[1].Element) : Column(track, _thumbs[0].Element, _thumbs[1].Element));
            (_tree, _root) = (root.Tree!, root.Node);
            foreach (SliderThumbState thumb in _thumbs)
            {
                thumb.Build();
            }

            _tree.SetNodeWatcher(_root, this);
            if (_thumbs.Length == 1)
            {
                // The app holds the slider, whose thumb takes the focus: the thumb has the information the app gives the slider
                // (design §4.4.1, "枠に付けた情報") and the label of the field around it.
                _tree.SetFocusTarget(_root, _thumbs[0].Node);
                FieldContext.AttachPart(_thumbs[0].Element);
            }
            else if (FieldContext.Current.Use() is not null)
            {
                // The field names the group of the two thumbs, which keep their own names, as it names a date range's two fields. A
                // thumb with no name of its own has the group's, the name the app gives the slider or else the field's label, as
                // Fluent v9's (useRangeSlider.ts, getLabelFallback).
                _tree.SetPartAccessibility(_root, new AccessibilityInfo { Role = SemanticsRole.Group });
                FieldContext.AttachPart(root);
                if (options.StartName is null)
                {
                    _ = _thumbs[0].Element.LabelledBy(root);
                }

                if (options.EndName is null)
                {
                    _ = _thumbs[1].Element.LabelledBy(root);
                }
            }

            Element = root.PartKeyContext(options.KeyContext)
                .OnActionsOf<SliderAction>(Act)
                .On(PointerEventKind.Down, EventPhase.Bubble, Down)
                .On(PointerEventKind.Move, EventPhase.Bubble, Move)
                .On(PointerEventKind.Up, EventPhase.Bubble, Up)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, Cancel);
            _ = Effect.Create(Show);
        }

        public Element Element { get; }

        public SliderOptions Options => _options;

        // The value as assistive technology reads it: the app's text, else the number in the window's locale, so that a screen
        // reader speaks the number shown and not its share of the thumb's range (issue #1043, item 5).
        // The app's text is asked for at each read, as it may read more than the value.
        public string ValueTextOf(SliderThumb thumb)
        {
            double value = ValueOf(thumb);
            if (_options.ValueText is { } text)
            {
                return text(value);
            }

            NumberFormatter format = _locale.Get().DecimalFormat;
            ref KeptText kept = ref _texts[(int)thumb];
            return kept.TryGet(format, 0, value, out string? same) ? same : kept.Keep(format, 0, value, format.Of(value).ToString());
        }

        public UiTree Tree => _tree;

        public NodeHandle Root => _root;

        public bool Vertical => _vertical;

        // The change of an arrow: the step, or a hundredth of the range for a slider that takes any value.
        public double SmallStep => _options.Step > 0 ? _options.Step : RangeMath.PartOf(_options.Minimum, _options.Maximum, 100);

        // The change of Page Up and Page Down: the large step, else ten steps, else a tenth of the range.
        public double LargeStep =>
            _options.LargeStep > 0 ? _options.LargeStep
            : _options.Step > 0 ? RangeMath.TenOf(_options.Step)
            : RangeMath.PartOf(_options.Minimum, _options.Maximum, 10);

        // The value shown: the app's, brought into the range; a range slider's start no further than its end.
        public SliderRange Shown(bool track)
        {
            double min = _options.Minimum;
            double max = _options.Maximum;
            if (_single is not null)
            {
                double v = Math.Clamp(Value(track ? _single.Get() : _single.Peek()), min, max);
                return new SliderRange(v, v);
            }

            SliderRange r = track ? _range!.Get() : _range!.Peek();
            double end = Math.Clamp(Value(r.End), min, max);
            return new SliderRange(Math.Clamp(Value(r.Start), min, end), end);
        }

        // The bounds a thumb can take: the range, narrowed by the other thumb of a range slider.
        public (double Low, double High) BoundsOf(SliderThumb thumb)
        {
            SliderRange shown = Shown(track: false);
            return thumb switch
            {
                SliderThumb.Start => (_options.Minimum, shown.End),
                SliderThumb.End => (shown.Start, _options.Maximum),
                _ => (_options.Minimum, _options.Maximum),
            };
        }

        public double ValueOf(SliderThumb thumb)
        {
            SliderRange shown = Shown(track: false);
            return thumb == SliderThumb.End ? shown.End : shown.Start;
        }

        // Writes a thumb's value from the user or assistive technology: to the nearest step (a value halfway between two goes away
        // from the minimum), into the thumb's bounds. Returns whether the signal changed.
        public bool Set(SliderThumb thumb, double value)
        {
            (double low, double high) = BoundsOf(thumb);
            double step = _options.Step;
            if (step > 0)
            {
                value = RangeMath.ToStep(value, _options.Minimum, step);
            }

            value = Math.Clamp(value, low, high);
            if (_single is not null)
            {
                if (_single.Peek().Equals(value))
                {
                    return false;
                }

                _single.Set(value);
                return true;
            }

            SliderRange old = _range!.Peek();
            SliderRange next = thumb == SliderThumb.Start ? old with { Start = value } : old with { End = value };
            if (old == next)
            {
                return false;
            }

            _range.Set(next);
            return true;
        }

        // Sets a value and ends the change when the signal changed: a key, and assistive technology.
        public void SetAndEnd(SliderThumb thumb, double value)
        {
            SliderRange start = Written();
            _ = Set(thumb, value);
            EndIfChanged(start);
        }

        // The signal's value as a range: a slider of one value has it at both ends.
        private SliderRange Written()
        {
            if (_single is not null)
            {
                double v = _single.Peek();
                return new SliderRange(v, v);
            }

            return _range!.Peek();
        }

        // A change ends when the signal's value differs from the one at its start (design §13.1, "The end of a change"): the same
        // test for a drag, a key, and assistive technology.
        private void EndIfChanged(SliderRange start)
        {
            if (!Written().Equals(start))
            {
                _options.ChangeEnd?.Invoke();
            }
        }

        /// <inheritdoc/>
        public void AfterLayout() => Place();

        /// <inheritdoc/>
        public void DisabledChanged()
        {
            // A drag ends when the slider is disabled, as at the release (design §13.1, "Slider").
            if (_dragging && _tree.Nodes.IsAlive(_root) && (_tree.Nodes.GetRef(_root).Pseudo & PseudoState.Disabled) != 0)
            {
                WindowInput? input = _input;
                int pointer = _pointerId;
                EndDrag();
                input?.CapturePointer(pointer, default);
            }
        }

        // An empty box when the app gives no element.
        private Element MakeThumb(SliderThumb thumb) => _options.Thumb?.Invoke(thumb) ?? Box();

        // The value as a number to show: NaN at the minimum.
        private double Value(double value) => double.IsNaN(value) ? _options.Minimum : value;

        // Moves the thumbs to the value and tells assistive technology that their ranges and value texts changed, also when the
        // window's locale changes the text. The transform marks a thumb whose
        // place changed (UiTree.SetTransform); the mark here is for the one whose place did not: the other thumb of a range slider,
        // whose range the change narrows, and a value the range clamps.
        private void Show()
        {
            _ = Shown(track: true);
            _ = _locale.Get();
            Place();
            foreach (SliderThumbState thumb in _thumbs)
            {
                _tree.MarkAccessibilitySelf(thumb.Node);
            }
        }

        // The fraction of the track a value is at, from the start of the axis the value grows from.
        private double FractionOf(double value) => RangeMath.FractionOf(value, _options.Minimum, _options.Maximum);

        // The thumbs' transforms from the value and the last layout: along the axis by the fraction of the room the thumb can move
        // in, and centered across it.
        private void Place()
        {
            if (!_tree.Nodes.IsAlive(_root))
            {
                return;
            }

            SliderRange shown = Shown(track: false);
            foreach (SliderThumbState thumb in _thumbs)
            {
                if (!_tree.Nodes.IsAlive(thumb.Node))
                {
                    continue;
                }

                double value = thumb.Kind == SliderThumb.End ? shown.End : shown.Start;
                float along = (float)(Forward(FractionOf(value)) * Room(thumb.Node));
                (float width, float height) = Inner();
                Rect box = _tree.Nodes.GetRef(thumb.Node).Layout.Rect;
                Matrix3x2 transform = _vertical
                    ? Matrix3x2.CreateTranslation((width - box.Width) / 2, along)
                    : Matrix3x2.CreateTranslation(along, (height - box.Height) / 2);
                _tree.SetTransform(thumb.Node, transform);
            }
        }

        // The fraction from the left or the top: a horizontal slider grows to the right, a vertical one up, and the other way reversed.
        private double Forward(double fraction) => _vertical != _options.IsDirectionReversed ? 1 - fraction : fraction;

        // The size of the root's padding box, where the thumbs are placed.
        private (float Width, float Height) Inner()
        {
            ref readonly LayoutState layout = ref _tree.Nodes.GetRef(_root).Layout;
            return (
                Math.Max(0, layout.Rect.Width - layout.Border.Left - layout.Border.Right),
                Math.Max(0, layout.Rect.Height - layout.Border.Top - layout.Border.Bottom)
            );
        }

        // How far a thumb moves along the axis: the root's length less the thumb's.
        private float Room(NodeHandle thumb)
        {
            (float width, float height) = Inner();
            Rect box = _tree.Nodes.GetRef(thumb).Layout.Rect;
            return Math.Max(0, _vertical ? height - box.Height : width - box.Width);
        }

        // The point's place along the axis, in the root's padding box.
        private float Along(in PointerEvent e)
        {
            ref readonly LayoutState layout = ref _tree.Nodes.GetRef(_root).Layout;
            return _vertical ? e.LocalPosition.Y - layout.Border.Top : e.LocalPosition.X - layout.Border.Left;
        }

        // The center of a thumb along the axis at its value.
        private float CenterOf(SliderThumbState thumb)
        {
            Rect box = _tree.Nodes.GetRef(thumb.Node).Layout.Rect;
            float length = _vertical ? box.Height : box.Width;
            return (float)(Forward(FractionOf(ValueOf(thumb.Kind))) * Room(thumb.Node)) + (length / 2);
        }

        // The value at which a thumb's center lies at a place along the axis.
        private double ValueAt(SliderThumbState thumb, float along)
        {
            Rect box = _tree.Nodes.GetRef(thumb.Node).Layout.Rect;
            float room = Room(thumb.Node);
            double fraction = room > 0 ? Math.Clamp((along - ((_vertical ? box.Height : box.Width) / 2)) / room, 0, 1) : 0;
            return RangeMath.ValueAt(Forward(fraction), _options.Minimum, _options.Maximum);
        }

        // A press: on a thumb, it drags from where it is held; on the track, it moves the nearer thumb there and drags on. Two
        // thumbs that meet under the press wait for the first move.
        private void Down(in PointerEvent e)
        {
            if (e.Button != PointerButton.Left || _dragging)
            {
                return;
            }

            // The capture first: it sends the node the press captured before a cancel, which ends no drag yet.
            e.Capture(new Element(_tree, _root));
            float along = Along(e);
            SliderThumbState? hit = null;
            foreach (SliderThumbState thumb in _thumbs)
            {
                if (_tree.IsInSubtree(e.TargetNode, thumb.Node))
                {
                    hit = thumb;
                }
            }

            SliderRange shown = Shown(track: false);
            _startSignal = Written();
            _dragging = true;
            _input = e.Input;
            _pointerId = e.PointerId;
            _pressedAt = along;
            bool meet = _thumbs.Length == 2 && shown.Start == shown.End;
            if (hit is not null && meet)
            {
                // Two thumbs that meet: the first move chooses (Flutter's range_slider.dart lines 622 to 643).
                _dragged = null;
                _grab = along - CenterOf(hit);
                Focus(hit);
            }
            else if (hit is not null)
            {
                _dragged = hit;
                _grab = along - CenterOf(hit);
                Focus(hit);
            }
            else
            {
                _dragged = Nearer(along);
                _grab = 0;
                Focus(_dragged);
                _ = Set(_dragged.Kind, ValueAt(_dragged, along));
            }

            if (_dragged is { } dragged)
            {
                dragged.OpenTip(e.PointerType == PointerType.Touch ? TipInput.Touch : TipInput.Mouse);
            }

            e.StopPropagation();
        }

        // The thumb nearer a place on the track: by the middle of the two values; for two that meet, the side of the place.
        private SliderThumbState Nearer(float along)
        {
            if (_thumbs.Length == 1)
            {
                return _thumbs[0];
            }

            double value = ValueAt(_thumbs[0], along);
            SliderRange shown = Shown(track: false);
            return value > RangeMath.ValueAt(0.5, shown.Start, shown.End) || (shown.Start == shown.End && value > shown.Start)
                ? _thumbs[1]
                : _thumbs[0];
        }

        private void Move(in PointerEvent e)
        {
            if (!_dragging || e.PointerId != _pointerId)
            {
                return;
            }

            e.StopPropagation();
            float along = Along(e);
            if (_dragged is null)
            {
                if (along == _pressedAt)
                {
                    return;
                }

                // Toward the larger values the end thumb moves, toward the smaller the start thumb.
                bool larger = Forward(along > _pressedAt ? 1 : 0) == 1;
                _dragged = larger ? _thumbs[1] : _thumbs[0];
                Focus(_dragged);
                _dragged.OpenTip(e.PointerType == PointerType.Touch ? TipInput.Touch : TipInput.Mouse);
            }

            _ = Set(_dragged.Kind, ValueAt(_dragged, along - _grab));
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

        // Ends a drag; the change ends when the signal changed since the press. The value tip hides after a while.
        private void EndDrag()
        {
            SliderThumbState? dragged = _dragged;
            (_dragging, _dragged, _input) = (false, null, null);
            dragged?.HideTipAfter(TipAfterRelease);
            EndIfChanged(_startSignal);
        }

        private void Focus(SliderThumbState thumb)
        {
            if (_tree.WindowOfPart(_root).Focus.Focused != thumb.Node && _tree.WindowOfPart(_root).Focus.CanFocus(thumb.Node))
            {
                _ = _tree.WindowOfPart(_root).Focus.Focus(thumb.Node);
            }
        }

        // The keys, from the focused thumb; each change that moves the value ends a change and shows the value tip.
        private void Act(in ActionEvent<SliderAction> e)
        {
            SliderThumbState? thumb = null;
            foreach (SliderThumbState each in _thumbs)
            {
                if (each.Node == e.TargetNode)
                {
                    thumb = each;
                }
            }

            if (thumb is null)
            {
                e.Propagate();
                return;
            }

            double value = ValueOf(thumb.Kind);
            (double low, double high) = BoundsOf(thumb.Kind);
            double reversed = _options.IsDirectionReversed ? -1 : 1;
            double next = e.Action.Step switch
            {
                SliderStep.Increase => value + (reversed * SmallStep),
                SliderStep.Decrease => value - (reversed * SmallStep),
                SliderStep.IncreaseLarge => value + LargeStep,
                SliderStep.DecreaseLarge => value - LargeStep,
                SliderStep.ToMinimum => low,
                _ => high,
            };

            // A slider that wraps goes on from the other end when a step would leave the range from its end, as WinUI's color
            // spectrum (ColorHelpers.cpp lines 20 to 95, IncrementColorChannel).
            if (_options.Wraps && e.Action.Step is not (SliderStep.ToMinimum or SliderStep.ToMaximum))
            {
                next =
                    next > high && value >= high ? low
                    : next < low && value <= low ? high
                    : next;
            }

            SetAndEnd(thumb.Kind, next);
            thumb.OpenTip(TipInput.Keyboard);
        }
    }

    // How the value tip was opened, which sets how far from the thumb it shows (design §13.1, "The value tip").
    private enum TipInput : byte
    {
        Keyboard,
        Mouse,
        Touch,
    }

    // One thumb of a slider: its node, what it tells assistive technology, and its value tip.
    private sealed class SliderThumbState : IAccessibilityRange
    {
        private static readonly SendOrPostCallback Fire = static state => ((SliderThumbState)state!).Elapsed();

        private readonly SliderState _slider;
        private readonly Signal<bool> _tipOpen = Signal.Create(false);
        private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
        private PopupBlock? _tip;
        private PopupOptions[]? _tipOptions;
        private ITimer? _timer;
        private bool _hiding;
        private TimeSpan _hideAt;

        public SliderThumbState(SliderState slider, SliderThumb kind, Element element)
        {
            (_slider, Kind, Element) = (slider, kind, element);
            Node = element.Node;
        }

        public SliderThumb Kind { get; }

        public Element Element { get; }

        public NodeHandle Node { get; }

        /// <inheritdoc/>
        public SemanticsRange? Range
        {
            get
            {
                (double low, double high) = _slider.BoundsOf(Kind);
                return new SemanticsRange(low, high, _slider.ValueOf(Kind), _slider.SmallStep, _slider.LargeStep);
            }
        }

        /// <inheritdoc/>
        public string? ValueText => _slider.ValueTextOf(Kind);

        /// <inheritdoc/>
        public string? Name => _slider.Tree.AppAccessibilityOf(_slider.Root)?.Name ?? _slider.Options.DefaultName?.Invoke();

        // Places the thumb over the track, takes the focus, and tells assistive technology it is a slider.
        public void Build()
        {
            UiTree tree = _slider.Tree;
            LayoutStyle style = tree.WrittenStyleOf(Node);
            tree.SetStyle(
                Node,
                style with
                {
                    Position = Position.Absolute,
                    Inset = new EdgeInsets<LengthPercentageAuto>(
                        LengthPercentageAuto.Px(0),
                        LengthPercentageAuto.Px(0),
                        LengthPercentageAuto.Auto,
                        LengthPercentageAuto.Auto
                    ),
                }
            );
            SliderOptions options = _slider.Options;
            Func<string>? name = Kind switch
            {
                SliderThumb.Start => options.StartName,
                SliderThumb.End => options.EndName,
                _ => null,
            };
            if (name is null)
            {
                tree.SetPartAccessibility(Node, new AccessibilityInfo { Role = SemanticsRole.Slider, Orientation = options.Orientation });
            }
            else
            {
                // Read again when the signals the name reads change, as the app's strings of another language (Issue #2534).
                NodeHandle node = Node;
                _ = Effect.Create(() =>
                {
                    string text = name();
                    if (tree.Nodes.IsAlive(node))
                    {
                        tree.SetPartAccessibility(
                            node,
                            new AccessibilityInfo
                            {
                                Role = SemanticsRole.Slider,
                                Name = text,
                                Orientation = options.Orientation,
                            }
                        );
                    }
                });
            }

            tree.SetAccessibilityRange(Node, this);
            _ = Element
                .Focusable()
                .OnSetRangeValue(value => _slider.SetAndEnd(Kind, value))
                .OnIncrement(() => _slider.SetAndEnd(Kind, _slider.ValueOf(Kind) + _slider.SmallStep))
                .OnDecrement(() => _slider.SetAndEnd(Kind, _slider.ValueOf(Kind) - _slider.SmallStep))
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut);
            if (options.ValueTip is { } content)
            {
                // One set of options for each input, made once.
                _tipOptions = [TipOptions(12), TipOptions(20), TipOptions(44)];
                _tip = PopupBlock.Create(tree, Node, _tipOpen, () => Box(content(Kind)), _tipOptions[0]);
            }

            // A tick the timer posted before it was disposed finds nothing to hide.
            Scope.OnCleanup(() =>
            {
                _hiding = false;
                _timer?.Dispose();
                _timer = null;
            });
        }

        // Shows the value tip, at the distance of the input that opened it: 12, 20, or 44 logical pixels from the thumb, as WinUI's
        // tooltip (ToolTip_Partial.h lines 10 to 13; a pen's press is the mouse's, Slider_Partial.cpp lines 512 to 518), over a
        // horizontal slider's thumb and left of a vertical one's.
        public void OpenTip(TipInput input)
        {
            if (_tip is null)
            {
                return;
            }

            StopTimer();

            // The block keeps a copy of the options it is given: the placement tells whether they are the ones of this input.
            PopupOptions options = _tipOptions![(int)input];
            bool same = _tip.Options.Placement == options.Placement;
            if (_tipOpen.Peek() && same)
            {
                return;
            }

            // A tip open at another distance opens again at the new one: the placement is read when the popup opens.
            if (_tipOpen.Peek())
            {
                _tipOpen.Set(false);
            }

            if (!same)
            {
                _tip.Options = options;
            }

            _tipOpen.Set(true);
        }

        // The tip's options at a distance from the thumb; one that does not fit goes to the other side, as every popup's (design §7.3).
        private PopupOptions TipOptions(float distance) =>
            new()
            {
                IsTooltip = true,
                Placement = _slider.Vertical
                    ? new PopupPlacement(PopupAnchor.Left, PopupAnchor.Left, new Vector2(-distance, 0))
                    : new PopupPlacement(PopupAnchor.Top, PopupAnchor.Top, new Vector2(0, -distance)),
            };

        // Hides the value tip after a delay on the window's clock, as the tooltip waits (design §13.1, "Tooltip").
        public void HideTipAfter(TimeSpan delay)
        {
            if (_tip is null || !_tipOpen.Peek())
            {
                return;
            }

            _hiding = true;
            _hideAt = _slider.Tree.WindowOfPart(_slider.Root).Time.GetElapsedTime(0) + delay;
            if (_ui is null)
            {
                Elapsed();
                return;
            }

            if (_timer is null)
            {
                _timer = _slider
                    .Tree.WindowOfPart(_slider.Root)
                    .Time.CreateTimer(static state => ((SliderThumbState)state!).Tick(), this, delay, Timeout.InfiniteTimeSpan);
            }
            else
            {
                _ = _timer.Change(delay, Timeout.InfiniteTimeSpan);
            }
        }

        // A tip a key showed stays until the thumb loses the focus.
        private void FocusOut(in FocusEvent e)
        {
            if (e.TargetNode == Node)
            {
                StopTimer();
                if (_tipOpen.Peek())
                {
                    _tipOpen.Set(false);
                }
            }
        }

        private void StopTimer()
        {
            _hiding = false;
            _ = _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }

        // The timer may fire on another thread: its work runs on the UI thread.
        private void Tick()
        {
            if (SynchronizationContext.Current != _ui)
            {
                _ui!.Post(Fire, this);
                return;
            }

            Elapsed();
        }

        private void Elapsed()
        {
            if (!_hiding)
            {
                return;
            }

            // A callback posted before this wait started finds time left, and waits for it.
            if (_ui is not null && TimerWait.Left(_hideAt, _slider.Tree.WindowOfPart(_slider.Root).Time.GetElapsedTime(0)) is { } left)
            {
                HideTipAfter(left);
                return;
            }

            _hiding = false;
            if (_tipOpen.Peek())
            {
                _tipOpen.Set(false);
            }
        }
    }
}
