using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The progress (design §13.1, "The status and notification group", "Progress").
/// </content>
public static partial class Primitive
{
    private static readonly ProgressOptions DefaultProgressOptions = new();

    /// <summary>
    /// Makes a progress (design §13.1, "Progress"): ProgressBar and ProgressRing in one part, whose bar or ring is the look
    /// (<see cref="ProgressOptions.Indicator"/>). A value from 0 to 1 is how far the work is; a value outside is shown at the end of
    /// the range, and NaN, which goes to <see cref="ErrorReporting"/>, as 0. <see langword="null"/> makes it indeterminate: the
    /// window's frames move <see cref="ProgressView.Phase"/>. The look reads it in an effect that has its element drawn again (a new
    /// draw function, as the theme's parts do; a signal read inside a draw function is not followed), so that the motion runs no
    /// layout.
    /// While the OS asks for less motion, the phase stops where it is and no frame is asked for, as an animated image stops; it goes
    /// on from there when the setting goes. To assistive technology it is a progress bar, read-only, with the value in a range of 0
    /// to 1, or with no range while it is indeterminate; the text of an indeterminate progress, of a paused one, or of one in error
    /// is read before its name.
    /// </summary>
    /// <param name="value">The value from 0 to 1; <see langword="null"/> for indeterminate.</param>
    /// <param name="options">The state, the look, and the value text; the defaults when <see langword="null"/>.</param>
    /// <returns>The progress.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, there is no current scope, or no tables of
    /// a locale are provided.</exception>
    /// <exception cref="ArgumentException">The element of the look is no node, is of another tree, or has a parent.</exception>
    public static Element Progress(IReadOnlySignal<double?> value, ProgressOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        RequireScope(nameof(Progress));
        return new ProgressPart(value, options ?? DefaultProgressOptions).Element;
    }

    // One progress: the value it shows, the phase of its indeterminate motion, which the window's animations move while it runs, and
    // what it tells assistive technology.
    private sealed class ProgressPart : Ticking, IAccessibilityRange
    {
        // One round of the phase: Fluent v9's indeterminate bar slides across once in 3000 ms (progressBarMotions.ts line 14); its
        // spinner turns once in 1.5 s (useSpinnerStyles.styles.ts line 58), twice a round.
        private static readonly TimeSpan Round = TimeSpan.FromMilliseconds(3000);

        private readonly IReadOnlySignal<double?> _value;
        private readonly ProgressOptions _options;
        private readonly IReadOnlySignal<ProgressState> _state;
        private readonly IReadOnlySignal<PrimitiveStrings> _strings;
        private readonly IReadOnlySignal<LocaleData> _locale = Localization.Data.Use();
        private readonly Signal<double?> _shown = Signal.Create<double?>(null);
        private readonly Signal<double> _phase = Signal.Create(0.0);
        private readonly UiTree _tree;
        private readonly NodeHandle _root;

        // Whether it is indeterminate, whether the app's value was NaN (reported once until it is a number again), and the frame time
        // the phase last moved at, none until the first frame of a run.
        private bool _indeterminate;
        private bool _wasNaN;
        private TimeSpan? _last;

        public ProgressPart(IReadOnlySignal<double?> value, ProgressOptions options)
        {
            (_value, _options) = (value, options);
            _state = options.State ?? Signal.Create(ProgressState.Normal);
            _strings = PrimitiveStrings.Use();
            Element root = options.Indicator is { } indicator ? Box(indicator(new ProgressView(_shown, _phase, _state))) : Box();
            (_tree, _root) = (root.Tree!, root.Node);
            _tree.SetPartAccessibility(_root, Roles.ProgressBar);
            _tree.SetAccessibilityRange(_root, this);
            _tree.Animations.WatchMotion(this);
            Scope.OnCleanup(() =>
            {
                _tree.Animations.UnwatchMotion(this);
                _tree.Animations.Remove(this);
            });
            Element = root;
            _ = Effect.Create(Show);
        }

        public Element Element { get; }

        /// <inheritdoc/>
        public SemanticsRange? Range => _shown.Peek() is { } value ? new SemanticsRange(0, 1, value) : null;

        /// <inheritdoc/>
        public string? ValueText =>
            _shown.Peek() is { } value ? _options.ValueText?.Invoke(value) ?? _locale.Get().PercentFormat.Of(value).ToString() : null;

        /// <inheritdoc/>
        public string? Name => null;

        /// <inheritdoc/>
        /// <remarks>
        /// The error first, then the pause, then the indeterminate value, as WinUI's ProgressBarAutomationPeer reads one of them
        /// (<c>ProgressBarAutomationPeer.cpp</c> lines 42 to 63).
        /// </remarks>
        public string? NamePrefix
        {
            get
            {
                PrimitiveStrings strings = _strings.Get();
                return _state.Get() switch
                {
                    ProgressState.Error => strings.ProgressErrorLabel,
                    ProgressState.Paused => strings.ProgressPausedLabel,
                    _ => _indeterminate ? strings.ProgressIndeterminateLabel : null,
                };
            }
        }

        /// <inheritdoc/>
        internal override bool Tick(TimeSpan now)
        {
            if (!_indeterminate || _tree.Animations.ReduceMotion)
            {
                return false;
            }

            if (_last is { } last)
            {
                double next = _phase.Peek() + ((now - last).Ticks / (double)Round.Ticks);
                _phase.Set(next - Math.Floor(next));
            }

            _last = now;
            return true;
        }

        /// <inheritdoc/>
        internal override void ReduceMotionChanged()
        {
            if (_tree.Animations.ReduceMotion)
            {
                _tree.Animations.Remove(this);
            }
            else
            {
                Run();
            }
        }

        // The value shown and the motion, from the app's value; the state and the window's language change what assistive technology
        // reads.
        private void Show()
        {
            double? value = _value.Get();
            _ = _state.Get();
            _ = _strings.Get();
            _ = _locale.Get();
            bool nan = value is { } number && double.IsNaN(number);
            if (nan && !_wasNaN)
            {
                ErrorReporting.Report(
                    new ArgumentException("The value of a progress is a number from 0 to 1 or null, not NaN; it is shown as 0."),
                    ExceptionSource.Effect
                );
            }

            _wasNaN = nan;
            double? shown =
                value is not { } given ? null
                : nan ? 0
                : Math.Clamp(given, 0, 1);
            if (_shown.Peek() != shown)
            {
                _shown.Set(shown);
            }

            if (shown is null)
            {
                _indeterminate = true;
                Run();
            }
            else
            {
                _indeterminate = false;
                _tree.Animations.Remove(this);
                if (_phase.Peek() != 0)
                {
                    _phase.Set(0);
                }
            }

            _tree.MarkAccessibilitySelf(_root);
        }

        // Starts the motion of an indeterminate progress, unless it runs or the OS asks for less motion: the first frame takes the
        // time the phase moves from.
        private void Run()
        {
            if (_indeterminate && Slot < 0 && !_tree.Animations.ReduceMotion)
            {
                _last = null;
                _tree.Animations.Add(this);
            }
        }
    }
}
