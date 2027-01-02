using System.Numerics;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent slider, range slider, and dial (design §13.1, "選ぶ組", "テーマ", "目盛り", "値の吹き出し").
public static partial class Fluent
{
    // Fluent's smallest width of a horizontal slider and height of a vertical one (useSliderStyles.styles.ts, 120px).
    private const float SliderLength = 120;

    // The room tick marks take outside the thumb's row: WinUI's SliderOutsideTickBarThemeHeight of 4 and the margin of 4 between
    // the tick bar and the track's row (Slider_themeresources.xaml at microsoft-ui-xaml 63a885f3d6, lines 5, 413, and 415).
    private const float TickLength = 4;
    private const float TickGap = 4;

    // The least room between two tick marks drawn; closer ones are drawn every k-th (question 5 of PR #1047).
    private const float TickRoom = 20;

    /// <summary>
    /// Makes a slider (<see cref="Primitive.Slider(Signal{double}, SliderOptions?)"/>) drawn as Fluent v9's: a rail of 4 (2 when
    /// small) with rounded ends, filled with the brand's color up to the value, and a thumb of 20 (16): a disc of the window's
    /// background with an edge of <see cref="FluentColors.ColorNeutralStroke1"/> around a dot of the brand's color. The track and
    /// the thumb the options give win over the theme's, as does the value tip, which <paramref name="showValueTip"/> turns off.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="size">The size.</param>
    /// <param name="tickFrequency">The values between tick marks, from the minimum; 0 draws none.</param>
    /// <param name="tickPlacement">Where the tick marks are drawn.</param>
    /// <param name="showValueTip">Whether the value tip shows while the thumb is pressed and after a key moved it.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <returns>The slider.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum, or
    /// <paramref name="tickFrequency"/> is negative or not a finite number.</exception>
    /// <exception cref="ArgumentException">The options' <see cref="SliderOptions.Minimum"/> is above their
    /// <see cref="SliderOptions.Maximum"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Slider(
        Signal<double> value,
        SliderOptions? options = null,
        SliderSize size = SliderSize.Medium,
        double tickFrequency = 0,
        TickPlacement tickPlacement = TickPlacement.Inline,
        bool showValueTip = true,
        SliderStyle? style = null
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        CheckSlider(size, tickFrequency, tickPlacement);
        var dress = new SliderDress(options ?? new SliderOptions(), size, tickFrequency, tickPlacement, style, () => value.Get(), null);
        return SettingsField.Mark(dress.Mark(Primitive.Slider(value, dress.Options(showValueTip))));
    }

    /// <summary>
    /// Makes a range slider (<see cref="Primitive.Slider(Signal{SliderRange}, SliderOptions?)"/>) drawn as Fluent v9's, as
    /// <see cref="Slider(Signal{double}, SliderOptions?, SliderSize, double, TickPlacement, bool, SliderStyle?)"/>: the rail is
    /// filled between the two values, each of which has a thumb.
    /// </summary>
    /// <param name="value">The range.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="size">The size.</param>
    /// <param name="tickFrequency">The values between tick marks, from the minimum; 0 draws none.</param>
    /// <param name="tickPlacement">Where the tick marks are drawn.</param>
    /// <param name="showValueTip">Whether the value tip shows while a thumb is pressed and after a key moved it.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <returns>The range slider.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum, or
    /// <paramref name="tickFrequency"/> is negative or not a finite number.</exception>
    /// <exception cref="ArgumentException">The options' <see cref="SliderOptions.Minimum"/> is above their
    /// <see cref="SliderOptions.Maximum"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Slider(
        Signal<SliderRange> value,
        SliderOptions? options = null,
        SliderSize size = SliderSize.Medium,
        double tickFrequency = 0,
        TickPlacement tickPlacement = TickPlacement.Inline,
        bool showValueTip = true,
        SliderStyle? style = null
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        CheckSlider(size, tickFrequency, tickPlacement);
        var dress = new SliderDress(options ?? new SliderOptions(), size, tickFrequency, tickPlacement, style, null, () => value.Get());
        return SettingsField.Mark(dress.Mark(Primitive.Slider(value, dress.Options(showValueTip))));
    }

    /// <summary>
    /// Makes a dial (<see cref="Primitive.Dial(Signal{double}, DialOptions?)"/>) drawn from the slider's tokens (design §13.1,
    /// question 9 of PR #1047): a face of 64 (48 when small), on it the arc from <see cref="DialOptions.StartAngle"/> to
    /// <see cref="DialOptions.EndAngle"/> in the rail's color and width, the arc up to the value in the brand's color, and at the
    /// value the slider's thumb as the mark; tick marks outside the arc. A face the options give wins over the theme's. A dial has no
    /// value tip: an app that shows the value draws it in its face.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="size">The size.</param>
    /// <param name="tickFrequency">The values between tick marks, from the minimum; 0 draws none.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <returns>The dial.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a value of its enum, or
    /// <paramref name="tickFrequency"/> is negative or not a finite number.</exception>
    /// <exception cref="ArgumentException">The options' <see cref="DialOptions.Minimum"/> is above their
    /// <see cref="DialOptions.Maximum"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Dial(
        Signal<double> value,
        DialOptions? options = null,
        SliderSize size = SliderSize.Medium,
        double tickFrequency = 0,
        SliderStyle? style = null
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        CheckSlider(size, tickFrequency, TickPlacement.Inline);
        DialOptions settings = options ?? new DialOptions();
        if (settings.Face is not null)
        {
            return Primitive.Dial(value, settings);
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        var face = new DialFace(theme, value, settings, size, tickFrequency, style);
        return Primitive.Dial(value, settings with { Face = face.Make });
    }

    private static void CheckSlider(SliderSize size, double tickFrequency, TickPlacement tickPlacement)
    {
        if (size is not (SliderSize.Medium or SliderSize.Small))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of SliderSize.");
        }

        if (!double.IsFinite(tickFrequency) || tickFrequency < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tickFrequency), tickFrequency, "The tick frequency is 0 or a finite number above 0.");
        }

        if (tickPlacement is < TickPlacement.Inline or > TickPlacement.Outside)
        {
            throw new ArgumentOutOfRangeException(nameof(tickPlacement), tickPlacement, "The placement is not a value of TickPlacement.");
        }
    }

    // The tick marks of a range drawn along a length of pixels: one at each frequency from the minimum, or at every k-th so that
    // the drawn ones are at least TickRoom apart (question 5 of PR #1047). Their number is a double, as a range can have more than
    // an integer counts; where the marks have no room at all, the one at the minimum is drawn (Issue #1181).
    private readonly struct TickMarks
    {
        private readonly double _frequency;
        private readonly double _span;
        private readonly double _last;
        private readonly double _stride;

        public TickMarks(double minimum, double maximum, double frequency, double length)
        {
            // A span that a double does not hold is taken by halves, and the frequency with it.
            double span = maximum - minimum;
            (_span, _frequency) = double.IsFinite(span) ? (span, frequency) : ((maximum / 2) - (minimum / 2), frequency / 2);
            _last = Math.Floor((_span / _frequency) + 1e-9);
            double room = _frequency / _span * length;
            _stride = room >= TickRoom ? 1 : Math.Ceiling(TickRoom / room);
        }

        // The place in the range of the n-th mark drawn, 0 at the minimum and 1 at the maximum; NaN when there are no more.
        public double At(int n)
        {
            double i = n == 0 ? 0 : n * _stride;
            return double.IsFinite(i) && i <= _last ? i * _frequency / _span : double.NaN;
        }
    }

    // The fraction of the range a value is at; NaN at the minimum, as the primitive shows it.
    private static double FractionOf(double value, double minimum, double maximum)
    {
        return double.IsNaN(value) ? 0 : RangeMath.FractionOf(Math.Clamp(value, minimum, maximum), minimum, maximum);
    }

    // A slider's track and thumbs (useSliderStyles.styles.ts): the track is the box the slider's size comes from, 32 high (24 when
    // small; more for tick marks outside) and at least 120 long, and its draw function paints the rail, the progress, and the tick
    // marks, reading the value and the pseudo-states of the slider's root and the track, so that a change of the value draws it
    // again with no layout. The thumb is a disc of the brand's color under a ring of the window's background, 0.2 of the thumb
    // wide, with an edge of 0.05 of it in colorNeutralStroke1 (the thumb's inset box shadow and its ::before); the ring takes no
    // pointer. The hover and the press of the whole slider change the disc's and the progress's colors, as Fluent's root :hover and
    // :active write them (useSliderStyles.styles.ts lines 72 to 83): the slider's root is a state group's mark (design §2.13,
    // "親の状態に従う子の見た目").
    private sealed class SliderDress
    {
        private readonly StateGroup _group = new();
        private readonly SliderOptions _options;
        private readonly bool _vertical;
        private readonly bool _small;
        private readonly double _tickFrequency;
        private readonly TickPlacement _tickPlacement;
        private readonly SliderStyle? _style;
        private readonly Func<double>? _single;
        private readonly Func<SliderRange>? _range;
        private readonly IReadOnlySignal<FluentTheme> _theme;
        private readonly IReadOnlySignal<LocaleData> _locale;
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private Element _track;
        private Element _root;
        private bool _flip;

        public SliderDress(
            SliderOptions options,
            SliderSize size,
            double tickFrequency,
            TickPlacement tickPlacement,
            SliderStyle? style,
            Func<double>? single,
            Func<SliderRange>? range
        )
        {
            (_options, _tickFrequency, _tickPlacement, _style, _single, _range) = (options, tickFrequency, tickPlacement, style, single, range);
            _vertical = options.Orientation == SemanticsOrientation.Vertical;
            _small = size == SliderSize.Small;
            _theme = FluentTheme.UseForControl();
            _locale = Localization.Data.Use();
            _one = Draw;
            _other = DrawAgain;
        }

        private float ThumbSize => _small ? 16 : 20;

        // Marks the slider's root with the key the track and the thumbs follow.
        public Element Mark(Element root)
        {
            _root = root.StateGroup(_group);
            return root;
        }

        // The options with the theme's parts where the app's are null (question 14 of PR #1047).
        public SliderOptions Options(bool showValueTip) =>
            _options with
            {
                Track = _options.Track ?? MakeTrack,
                Thumb = _options.Thumb ?? MakeThumb,
                ValueTip = showValueTip ? _options.ValueTip ?? MakeTip : null,
            };

        private Element MakeTrack()
        {
            float across = _small ? 24 : 32;
            if (_tickFrequency > 0 && _tickPlacement != TickPlacement.Inline)
            {
                across = Math.Max(across, ThumbSize + (2 * (TickGap + TickLength)));
            }

            _track = Elements.Box().Draw(_one);

            // A look for each state of the root and the track's own Disabled, so that a change of one draws the track again
            // (UiTree.SetPseudoState); the draw function reads the states.
            _ = _track.GroupHovered(_group, default).GroupPressed(_group, default).Disabled(default(PaintStyle));
            _ = _vertical ? _track.Width(across).MinHeight(SliderLength) : _track.Height(across).MinWidth(SliderLength);
            _ = Effect.Create(() =>
            {
                _ = _theme.Get();
                _ = _single?.Invoke();
                _ = _range?.Invoke();
                _flip = !_flip;
                _ = _track.Draw(_flip ? _other : _one);
            });
            return _track;
        }

        private Element MakeThumb(SliderThumb thumb)
        {
            float side = ThumbSize;
            float edge = side * 0.05f;

            // The sizes and the widths are the size's, set once; the effect writes the colors alone, which lays nothing out.
            Element ring = Elements
                .Box()
                .HitTestVisible(false)
                .Width(side - (2 * edge))
                .Height(side - (2 * edge))
                .Border((side * 0.2f) - edge, default(Color));
            Element disc = Elements.Box(ring).Width(side).Height(side).Border(edge, default(Color));
            _ = Effect.Create(() =>
            {
                FluentTheme theme = _theme.Get();
                SliderLooks looks = SliderLooks.Of(theme);
                float radius = theme.Radii.BorderRadiusCircular;
                _ = disc.Background(_style?.Thumb ?? looks.Progress)
                    .BorderPaint(looks.Edge)
                    .CornerRadius(radius)
                    .GroupHovered(_group, _style?.Hovered ?? looks.ThumbHovered)
                    .GroupPressed(_group, _style?.Pressed ?? looks.ThumbPressed)
                    .Disabled(_style?.Disabled ?? looks.ThumbDisabled)
                    .FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) });
                _ = ring.BorderPaint(looks.Ring).CornerRadius(radius);
            });
            return disc;
        }

        // The value tip, on Fluent's tooltip board (TooltipBoard) in Caption1.
        private Element MakeTip(SliderThumb thumb)
        {
            var text = new TipText(_options, _locale, () =>
                _single is { } single ? single()
                : thumb == SliderThumb.End ? _range!().End
                : _range!().Start
            );
            return TooltipBoard(_theme, Elements.Box(Elements.Text(text.Write)), static theme => theme.Typography.Caption1);
        }

        private void Draw(DrawingContext context, Rect box) => Paint(context, box);

        private void DrawAgain(DrawingContext context, Rect box) => Paint(context, box);

        // The rail along the middle of the track, between the thumb's centers at the ends of its travel, filled from the minimum's
        // end to the value (between a range's values); then the tick marks.
        private void Paint(DrawingContext context, Rect box)
        {
            FluentTheme theme = _theme.Get();
            SliderLooks looks = SliderLooks.Of(theme);
            PartStates states = Primitive.StatesOf(_root) | Primitive.StatesOf(_track);
            bool disabled = (states & PartStates.Disabled) != 0;
            Paint rail = disabled ? _style?.Disabled?.BorderPaint ?? looks.RailDisabled : _style?.Rail ?? looks.Rail;
            Paint progress =
                disabled ? _style?.Disabled?.Background ?? looks.ProgressDisabled
                : (states & PartStates.Pressed) != 0 ? _style?.Pressed?.Background ?? looks.ProgressPressed
                : (states & PartStates.Hovered) != 0 ? _style?.Hovered?.Background ?? looks.ProgressHovered
                : _style?.Progress ?? looks.Progress;

            float thumb = ThumbSize;
            float thickness = _small ? 2 : 4;
            float length = Math.Max(0, (_vertical ? box.Height : box.Width) - thumb);
            float across = _vertical ? box.Width : box.Height;
            var radii = new CornerRadii(Math.Min(theme.Radii.BorderRadiusXLarge, thickness / 2));

            double low;
            double high;
            if (_single is { } single)
            {
                (low, high) = (0, FractionOf(single(), _options.Minimum, _options.Maximum));
            }
            else
            {
                SliderRange range = _range!();
                double end = FractionOf(range.End, _options.Minimum, _options.Maximum);
                (low, high) = (Math.Min(FractionOf(range.Start, _options.Minimum, _options.Maximum), end), end);
            }

            // Along the axis from the left or the top: a horizontal slider grows to the right, a vertical one up, reversed the
            // other way, as the primitive places the thumbs.
            bool fromEnd = _vertical != _options.IsDirectionReversed;
            float a = (float)((fromEnd ? 1 - high : low) * length);
            float b = (float)((fromEnd ? 1 - low : high) * length);
            float middle = (across - thickness) / 2;
            float start = thumb / 2;
            if (_vertical)
            {
                context.FillRect(box.X + middle, box.Y + start, thickness, length, rail, radii);
                context.FillRect(box.X + middle, box.Y + start + a, thickness, b - a, progress, radii);
            }
            else
            {
                context.FillRect(box.X + start, box.Y + middle, length, thickness, rail, radii);
                context.FillRect(box.X + start + a, box.Y + middle, b - a, thickness, progress, radii);
            }

            DrawTicks(context, box, looks, disabled, length, across, thickness);
        }

        // The tick marks: every tickFrequency from the minimum, every k-th when closer than TickRoom. Inline ones are gaps of 1 across
        // the rail in colorNeutralBackground1 (HighlightText in high contrast), Fluent's steps (useSliderStyles.styles.ts lines 143
        // to 160), at each mark 1 wide ending at each mark inside the rail's ends; outside ones are lines of 1 by 4 in the rail's color, 4 from the thumb's row.
        private void DrawTicks(DrawingContext context, Rect box, SliderLooks looks, bool disabled, float length, float across, float thickness)
        {
            if (_tickFrequency <= 0 || _options.Maximum <= _options.Minimum)
            {
                return;
            }

            var ticks = new TickMarks(_options.Minimum, _options.Maximum, _tickFrequency, length);
            float thumb = ThumbSize;
            float start = thumb / 2;
            bool fromEnd = _vertical != _options.IsDirectionReversed;
            Color outside = disabled ? looks.TickDisabled : looks.Tick;
            for (int i = 0; ticks.At(i) is var fraction && !double.IsNaN(fraction); i++)
            {
                float at = start + (float)((fromEnd ? 1 - fraction : fraction) * length);
                if (_tickPlacement == TickPlacement.Inline)
                {
                    if (i == 0 || fraction >= 1)
                    {
                        continue;
                    }

                    float middle = (across - thickness) / 2;
                    if (_vertical)
                    {
                        context.FillLine(box.X + middle, box.Y + at - 1, thickness, 1, LineAxis.Height, looks.InlineTick, fromEnd: true);
                    }
                    else
                    {
                        context.FillLine(box.X + at - 1, box.Y + middle, 1, thickness, LineAxis.Width, looks.InlineTick, fromEnd: true);
                    }

                    continue;
                }

                float near = (across / 2) - (thumb / 2) - TickGap - TickLength;
                float far = (across / 2) + (thumb / 2) + TickGap;
                bool before = _tickPlacement is TickPlacement.TopLeft or TickPlacement.Outside;
                bool after = _tickPlacement is TickPlacement.BottomRight or TickPlacement.Outside;
                if (_vertical)
                {
                    if (before)
                    {
                        context.FillLine(box.X + near, box.Y + MathF.Floor(at), TickLength, 1, LineAxis.Height, outside);
                    }

                    if (after)
                    {
                        context.FillLine(box.X + far, box.Y + MathF.Floor(at), TickLength, 1, LineAxis.Height, outside);
                    }
                }
                else
                {
                    if (before)
                    {
                        context.FillLine(box.X + MathF.Floor(at), box.Y + near, 1, TickLength, LineAxis.Width, outside);
                    }

                    if (after)
                    {
                        context.FillLine(box.X + MathF.Floor(at), box.Y + far, 1, TickLength, LineAxis.Width, outside);
                    }
                }
            }
        }
    }

    /// <summary>
    /// The text of a value tip: the app's <see cref="SliderOptions.ValueText"/>, else the number in the window's language, written
    /// into the text node's own buffer (design §13.1, "テーマ"; the perf rule's text that changes every frame). The number makes no
    /// string, so a drag of any slider, with a step or without, allocates nothing for the tip; the app's text is the app's string.
    /// </summary>
    /// <param name="options">The slider's options: its range and the app's text.</param>
    /// <param name="locales">The window's locale data.</param>
    /// <param name="value">Reads the thumb's value.</param>
    internal sealed class TipText(SliderOptions options, IReadOnlySignal<LocaleData> locales, Func<double> value)
    {
        /// <summary>
        /// Writes the text of the value now.
        /// </summary>
        /// <param name="text">The text node's writer.</param>
        public void Write(ref NodeTextWriter text)
        {
            double shown = Math.Clamp(value(), options.Minimum, options.Maximum);
            LocaleData locale = locales.Get();
            if (options.ValueText is { } made)
            {
                text.Write(made(shown));
                return;
            }

            text.Write(locale.DecimalFormat.Of(shown));
        }
    }

    // A dial's face (design §13.1, question 9 of PR #1047): the slider's rail and progress as arcs of the rail's width, the slider's
    // thumb at the value as the mark, and the tick marks as lines of 4 outside the rail, 2 from its edge. The face's draw function
    // reads the value and its own pseudo-states.
    private sealed class DialFace(
        IReadOnlySignal<FluentTheme> theme,
        Signal<double> value,
        DialOptions options,
        SliderSize size,
        double tickFrequency,
        SliderStyle? style
    )
    {
        private Element _face;
        private bool _flip;
        private DrawFunc? _one;
        private DrawFunc? _other;

        private float Thumb => size == SliderSize.Small ? 16 : 20;

        public Element Make()
        {
            float side = size == SliderSize.Small ? 48 : 64;
            _one = Draw;
            _other = DrawAgain;

            // The face keeps its size in a row or a column too short for it: Fluent's dial is at least its size (question 9).
            _face = Elements
                .Box()
                .Width(side)
                .Height(side)
                .MinWidth(side)
                .MinHeight(side)
                .Draw(_one)
                .Hovered(default(PaintStyle))
                .Pressed(default(PaintStyle))
                .Disabled(default(PaintStyle));
            _ = Effect.Create(() =>
            {
                FluentTheme current = theme.Get();
                _ = value.Get();
                _ = _face
                    .CornerRadius(current.Radii.BorderRadiusCircular)
                    .FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(current, current.Sizes.StrokeWidths.StrokeWidthThick) });
                _flip = !_flip;
                _ = _face.Draw(_flip ? _other! : _one!);
            });
            return _face;
        }

        private void Draw(DrawingContext context, Rect box) => Paint(context, box);

        private void DrawAgain(DrawingContext context, Rect box) => Paint(context, box);

        private void Paint(DrawingContext context, Rect box)
        {
            FluentTheme current = theme.Get();
            SliderLooks looks = SliderLooks.Of(current);
            PartStates states = Primitive.StatesOf(_face);
            bool disabled = (states & PartStates.Disabled) != 0;
            Paint rail = disabled ? style?.Disabled?.BorderPaint ?? looks.RailDisabled : style?.Rail ?? looks.Rail;
            Paint progress =
                disabled ? style?.Disabled?.Background ?? looks.ProgressDisabled
                : (states & PartStates.Pressed) != 0 ? style?.Pressed?.Background ?? looks.ProgressPressed
                : (states & PartStates.Hovered) != 0 ? style?.Hovered?.Background ?? looks.ProgressHovered
                : style?.Progress ?? looks.Progress;
            Paint mark =
                disabled ? progress
                : style?.Thumb is { } thumbPaint && (states & (PartStates.Hovered | PartStates.Pressed)) == 0 ? thumbPaint
                : progress;

            float thumb = Thumb;
            float thickness = size == SliderSize.Small ? 2 : 4;
            float cx = box.X + (box.Width / 2);
            float cy = box.Y + (box.Height / 2);
            float radius = Math.Max(0, (Math.Min(box.Width, box.Height) / 2) - (thumb / 2));
            float start = (float)options.StartAngle;
            float sweep = (float)(options.EndAngle - options.StartAngle);
            double fraction = FractionOf(value.Get(), options.Minimum, options.Maximum);
            float at = start + (float)(fraction * sweep);
            context.DrawArc(cx, cy, radius, start, sweep, new Stroke(rail, thickness, LineCap.Round));
            if (fraction > 0)
            {
                context.DrawArc(cx, cy, radius, start, at - start, new Stroke(progress, thickness, LineCap.Round));
            }

            if (tickFrequency > 0 && options.Maximum > options.Minimum && sweep != 0)
            {
                var ticks = new TickMarks(options.Minimum, options.Maximum, tickFrequency, Math.Abs(sweep * Math.PI / 180 * radius));
                float inner = radius + (thickness / 2) + 2;
                Color tick = disabled ? looks.TickDisabled : looks.Tick;
                for (int i = 0; ticks.At(i) is var fractionAt && !double.IsNaN(fractionAt); i++)
                {
                    double angle = (start + (fractionAt * sweep)) * Math.PI / 180;
                    var along = new Vector2((float)Math.Sin(angle), (float)-Math.Cos(angle));
                    Vector2 from = new Vector2(cx, cy) + (along * inner);
                    Vector2 to = new Vector2(cx, cy) + (along * (inner + TickLength));
                    context.DrawLine(from.X, from.Y, to.X, to.Y, new Stroke(tick, 1));
                }
            }

            // The mark: the slider's thumb, a disc of the window's background with its edge around a disc of the brand's color.
            double markAngle = at * Math.PI / 180;
            float mx = cx + (float)(Math.Sin(markAngle) * radius);
            float my = cy - (float)(Math.Cos(markAngle) * radius);
            float edge = thumb * 0.05f;
            context.FillEllipse(mx, my, thumb / 2, thumb / 2, looks.Ring);
            context.DrawEllipse(
                mx,
                my,
                (thumb / 2) - (edge / 2),
                (thumb / 2) - (edge / 2),
                new Stroke(disabled ? looks.ProgressDisabled : looks.Edge, edge)
            );
            context.FillEllipse(mx, my, thumb * 0.3f, thumb * 0.3f, mark);
        }
    }

    // The colors of a slider, a range slider, and a dial (useSliderStyles.styles.ts lines 72 to 103): the rail
    // colorNeutralStrokeAccessible; the progress and the thumb colorCompoundBrandBackground with its hover and pressed; the thumb's
    // ring colorNeutralBackground1 and its edge colorNeutralStroke1; disabled, the rail colorNeutralBackgroundDisabled and the
    // progress, the thumb, and its edge colorNeutralForegroundDisabled. In forced colors the rail is CanvasText, the progress and the
    // thumb Highlight, and disabled all three GrayText: the tokens' values in high contrast, but for the disabled rail, which takes
    // GrayText (colorNeutralForegroundDisabled). The tick marks outside the rail take the rail's color, and
    // colorNeutralForegroundDisabled disabled (WinUI's SliderTickBarFill and SliderTickBarFillDisabled); inline ones are gaps in
    // colorNeutralBackground1, HighlightText (colorNeutralForegroundInverted) in high contrast. Made once for each theme.
    private sealed class SliderLooks
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FluentTheme, SliderLooks> _made = new();

        private SliderLooks(FluentColors c, bool highContrast)
        {
            Rail = c.ColorNeutralStrokeAccessible;
            RailDisabled = highContrast ? c.ColorNeutralForegroundDisabled : c.ColorNeutralBackgroundDisabled;
            Progress = c.ColorCompoundBrandBackground;
            ProgressHovered = c.ColorCompoundBrandBackgroundHover;
            ProgressPressed = c.ColorCompoundBrandBackgroundPressed;
            ProgressDisabled = c.ColorNeutralForegroundDisabled;
            Ring = c.ColorNeutralBackground1;
            Edge = c.ColorNeutralStroke1;
            Tick = c.ColorNeutralStrokeAccessible;
            TickDisabled = c.ColorNeutralForegroundDisabled;
            InlineTick = highContrast ? c.ColorNeutralForegroundInverted : c.ColorNeutralBackground1;
            ThumbHovered = new PaintStyle { Background = ProgressHovered };
            ThumbPressed = new PaintStyle { Background = ProgressPressed };
            ThumbDisabled = new PaintStyle { Background = ProgressDisabled, BorderPaint = c.ColorNeutralForegroundDisabled };
        }

        public Color Rail { get; }

        public Color RailDisabled { get; }

        public Color Progress { get; }

        public Color ProgressHovered { get; }

        public Color ProgressPressed { get; }

        public Color ProgressDisabled { get; }

        public Color Ring { get; }

        public Color Edge { get; }

        public Color Tick { get; }

        public Color TickDisabled { get; }

        public Color InlineTick { get; }

        public PaintStyle ThumbHovered { get; }

        public PaintStyle ThumbPressed { get; }

        public PaintStyle ThumbDisabled { get; }

        public static SliderLooks Of(FluentTheme theme)
        {
            if (!_made.TryGetValue(theme, out SliderLooks? made))
            {
                made = new SliderLooks(theme.Colors, theme.Variant == ThemeVariant.HighContrast);
                _made.AddOrUpdate(theme, made);
            }

            return made;
        }
    }
}
