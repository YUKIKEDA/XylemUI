using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The meter (design §13.1, "The status and notification group", "Meter").
/// </content>
public static partial class Primitive
{
    private static readonly MeterOptions DefaultMeterOptions = new();

    /// <summary>
    /// Makes a meter (design §13.1, "Meter"): a value in a known range, such as a disk's use, which the user only reads. A value
    /// outside the range is shown at its end, and NaN, which goes to <see cref="ErrorReporting"/>, at the minimum. The meter gives its
    /// look where the value is in the range and the region it is in (<see cref="MeterView"/>), as HTML's <c>meter</c> element finds
    /// it from the low and high boundaries and the optimum point. To assistive technology it is a meter, read-only, with the value
    /// in the range.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="options">The range, the regions, the look, and the value text; the defaults when <see langword="null"/>.</param>
    /// <returns>The meter.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The options' <see cref="MeterOptions.Maximum"/> is not above their
    /// <see cref="MeterOptions.Minimum"/>.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, there is no current scope, or no tables of
    /// a locale are provided.</exception>
    /// <exception cref="ArgumentException">The element of the look is no node, is of another window, or has a parent.</exception>
    public static Element Meter(IReadOnlySignal<double> value, MeterOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        options ??= DefaultMeterOptions;

        // The check of two fields together, which their init accessors cannot make (design §13.1, "The shape of the API").
        if (!(options.Maximum > options.Minimum))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Maximum, "The Maximum of a meter is above its Minimum.");
        }

        RequireScope(nameof(Meter));
        return new MeterPart(value, options).Element;
    }

    // One meter: the value it shows, where it is in the range and its region, and what it tells assistive technology.
    private sealed class MeterPart : IAccessibilityRange
    {
        private readonly IReadOnlySignal<double> _value;
        private readonly MeterOptions _options;
        private readonly IReadOnlySignal<LocaleData> _locale = Localization.Data.Use();
        private readonly Signal<double> _fraction = Signal.Create(0.0);
        private readonly Signal<MeterRegion> _region = Signal.Create(MeterRegion.Optimum);
        private readonly UiTree _tree;
        private readonly NodeHandle _root;

        // The boundaries and the optimum point, brought into the range as HTML brings them.
        private readonly double _low;
        private readonly double _high;
        private readonly double _optimum;

        // The value shown, within the range; whether the app's value was NaN (reported once until it is a number again).
        private double _shown;
        private bool _wasNaN;

        public MeterPart(IReadOnlySignal<double> value, MeterOptions options)
        {
            (_value, _options) = (value, options);
            (double min, double max) = (options.Minimum, options.Maximum);
            _low = Math.Clamp(options.Low ?? min, min, max);
            _high = Math.Clamp(options.High ?? max, _low, max);
            _optimum = Math.Clamp(options.Optimum ?? RangeMath.ValueAt(0.5, min, max), min, max);
            _shown = min;
            Element root = options.Indicator is { } indicator ? Box(indicator(new MeterView(_fraction, _region))) : Box();
            (_tree, _root) = (root.Tree!, root.Node);
            _tree.SetPartAccessibility(_root, Roles.Meter);
            _tree.SetAccessibilityRange(_root, this);
            Element = root;
            _ = Effect.Create(Show);
        }

        public Element Element { get; }

        /// <inheritdoc/>
        public SemanticsRange? Range => new SemanticsRange(_options.Minimum, _options.Maximum, _shown);

        /// <inheritdoc/>
        public string? ValueText => _options.ValueText?.Invoke(_shown) ?? _locale.Get().PercentFormat.Of(_fraction.Peek()).ToString();

        /// <inheritdoc/>
        public string? Name => null;

        // The region a value is in (the HTML Standard, "The meter element"): with the optimum point between the boundaries, between
        // them is the optimum region and the rest suboptimal; with it below the low boundary, up to the low boundary is the optimum
        // region, up to the high one suboptimal, and the rest even less good; above the high boundary, the same from the other end.
        internal static MeterRegion RegionOf(double value, double low, double high, double optimum)
        {
            if (optimum >= low && optimum <= high)
            {
                return value >= low && value <= high ? MeterRegion.Optimum : MeterRegion.Suboptimal;
            }

            if (optimum < low)
            {
                return value <= low ? MeterRegion.Optimum
                    : value <= high ? MeterRegion.Suboptimal
                    : MeterRegion.Poor;
            }

            return value >= high ? MeterRegion.Optimum
                : value >= low ? MeterRegion.Suboptimal
                : MeterRegion.Poor;
        }

        // The value shown, where it is, and its region, from the app's value; the window's language changes what assistive
        // technology reads.
        private void Show()
        {
            double value = _value.Get();
            _ = _locale.Get();
            bool nan = double.IsNaN(value);
            if (nan && !_wasNaN)
            {
                ErrorReporting.Report(
                    new ArgumentException("The value of a meter is a number, not NaN; it is shown at the minimum."),
                    ExceptionSource.Effect
                );
            }

            _wasNaN = nan;
            (double min, double max) = (_options.Minimum, _options.Maximum);
            _shown = nan ? min : Math.Clamp(value, min, max);
            double fraction = RangeMath.FractionOf(_shown, min, max);
            if (_fraction.Peek() != fraction)
            {
                _fraction.Set(fraction);
            }

            MeterRegion region = RegionOf(_shown, _low, _high, _optimum);
            if (_region.Peek() != region)
            {
                _region.Set(region);
            }

            _tree.MarkAccessibilitySelf(_root);
        }
    }
}
