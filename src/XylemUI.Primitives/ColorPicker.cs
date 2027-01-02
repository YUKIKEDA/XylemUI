using System.Globalization;
using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The parts of a color picker (design §13.1, "選ぶ組の残り", "色の選択"): the area, the sliders, the hex field, and the number fields,
/// which share one <see cref="HsvColor"/> signal so that an app lays out the ones it needs.
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a color area (design §13.1, "選ぶ組の残り", "色の選択"): a square whose width is the saturation, from 0 at the left, and
    /// whose height is the value, from 0 at the bottom, and a thumb that a transform centers on the color, so that a change runs no
    /// layout. A press moves the color there and drags on. The arrows move the saturation and the value by 1 percent, and with
    /// Control by 10, stopping at the edges. The area takes the focus, and is a slider to assistive technology, which reads the
    /// color's name and its hue, saturation, and value. The hue and the alpha do not change.
    /// </summary>
    /// <param name="color">The color, written both ways.</param>
    /// <param name="options">The look; the defaults when <see langword="null"/>.</param>
    /// <returns>The area.</returns>
    /// <exception cref="ArgumentException">An element made for the area is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element ColorArea(Signal<HsvColor> color, ColorAreaOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(color);
        RequireScope(nameof(ColorArea));
        return new ColorAreaState(color, options ?? ColorDefaults.Area).Element;
    }

    /// <summary>
    /// Makes a color slider (design §13.1, "選ぶ組の残り", "色の選択"): a <see cref="Slider(Signal{double}, SliderOptions?)"/> of one
    /// channel of the color, from 0 to 359 degrees for the hue and from 0 to 100 percent for the others, in steps of 1. Page Up,
    /// Page Down, and Control with an arrow move it by 30 degrees or 10 percent. The hue goes on from the other end when an arrow
    /// or a page would leave its range from an end; the other channels stop. The other channels do not change.
    /// </summary>
    /// <param name="color">The color, written both ways.</param>
    /// <param name="channel">The channel the slider moves.</param>
    /// <param name="options">The orientation and the look; the defaults when <see langword="null"/>.</param>
    /// <returns>The slider.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channel"/> is no value of <see cref="HsvChannel"/>.</exception>
    /// <exception cref="ArgumentException">An element made for the slider is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element ColorSlider(Signal<HsvColor> color, HsvChannel channel, ColorSliderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(color);
        if (channel is not (HsvChannel.Hue or HsvChannel.Saturation or HsvChannel.Value or HsvChannel.Alpha))
        {
            throw new ArgumentOutOfRangeException(nameof(channel), channel, "The channel is not a value of HsvChannel.");
        }

        RequireScope(nameof(ColorSlider));
        options ??= ColorDefaults.Slider;
        bool hue = channel == HsvChannel.Hue;
        Signal<double> number = Signal.Create(ChannelOf(color.Peek(), channel));
        Bind(color, number, c => ChannelOf(c, channel), (c, n) => WithChannel(c, channel, n));
        var look = new ColorSliderLook(color, channel, options.Orientation);
        Func<ColorSliderLook, Element>? track = options.Track;
        Func<Element>? thumb = options.Thumb;
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        return Slider(
            number,
            new SliderOptions
            {
                Maximum = hue ? 359 : 100,
                Step = 1,
                LargeStep = hue ? 30 : 10,
                Orientation = options.Orientation,
                Track = () => track?.Invoke(look) ?? Box(),
                Thumb = thumb is null ? null : _ => thumb(),
                Wraps = hue,
                DefaultName = () =>
                    channel switch
                    {
                        HsvChannel.Hue => strings.Get().ColorChannelHueLabel,
                        HsvChannel.Saturation => strings.Get().ColorChannelSaturationLabel,
                        HsvChannel.Value => strings.Get().ColorChannelValueLabel,
                        _ => strings.Get().ColorChannelAlphaLabel,
                    },
                KeyContext = PrimitiveKeyBindings.ColorSliderContext,
            }
        );
    }

    /// <summary>
    /// Makes a color's hex field (design §13.1, "選ぶ組の残り", "色の選択"): a <see cref="TextField"/> that shows the color as
    /// <c>#RRGGBB</c>, or <c>#RRGGBBAA</c> with <see cref="ColorHexFieldOptions.IncludeAlpha"/>. Enter and the focus leaving the
    /// field read the text: 3, 4, 6, or 8 hexadecimal digits, with or without the <c>#</c>, the alpha last; 3 and 4 digits are each
    /// doubled. 3 and 6 digits keep the color's alpha; so do 4 and 8 without <see cref="ColorHexFieldOptions.IncludeAlpha"/>, whose
    /// alpha digits the field drops, as it shows no alpha. Text it cannot read goes back to the color's. A gray keeps the color's
    /// hue.
    /// </summary>
    /// <param name="color">The color, written both ways.</param>
    /// <param name="options">What the field writes; the defaults when <see langword="null"/>.</param>
    /// <returns>The field.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element ColorHexField(Signal<HsvColor> color, ColorHexFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(color);
        RequireScope(nameof(ColorHexField));
        return new ColorHexFieldState(color, options ?? ColorDefaults.HexField).Element;
    }

    /// <summary>
    /// Makes a color's number field (design §13.1, "選ぶ組の残り", "色の選択"): a <see cref="NumberBox(Signal{double?}, NumberBoxOptions?)"/> of one channel of the color
    /// in sRGB (0 to 255) or in HSV (0 to 359 degrees for the hue, 0 to 100 percent for the others), in whole numbers, which reads
    /// the text at Enter and when the focus leaves it. The hue goes on from the other end; an empty field puts the color's number
    /// back. A channel of sRGB that makes a gray keeps the color's hue; the alpha does not change with it.
    /// </summary>
    /// <param name="color">The color, written both ways.</param>
    /// <param name="component">The number the field edits.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="component"/> is no value of <see cref="ColorComponent"/>.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element ColorNumberField(Signal<HsvColor> color, ColorComponent component) => ColorNumberField(color, component, null);

    /// <summary>
    /// Makes a color's number field whose box a theme makes from the number and the options (Fluent.ColorNumberField).
    /// </summary>
    /// <param name="color">The color, written both ways.</param>
    /// <param name="component">The number the field edits.</param>
    /// <param name="box">Makes the box; the primitive's NumberBox when <see langword="null"/>.</param>
    /// <returns>The field.</returns>
    internal static Element ColorNumberField(Signal<HsvColor> color, ColorComponent component, Func<Signal<double?>, NumberBoxOptions, Element>? box)
    {
        ArgumentNullException.ThrowIfNull(color);
        if (component is < ColorComponent.Red or > ColorComponent.Alpha)
        {
            throw new ArgumentOutOfRangeException(nameof(component), component, "The component is not a value of ColorComponent.");
        }

        RequireScope(nameof(ColorNumberField));
        Signal<double?> number = Signal.Create<double?>(ComponentOf(color.Peek(), component));
        Bind(color, number, c => ComponentOf(c, component), (c, n) => n is { } value ? WithComponent(c, component, value) : c);
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        var settings = new NumberBoxOptions
        {
            Min = 0,
            Max = component switch
            {
                ColorComponent.Red or ColorComponent.Green or ColorComponent.Blue => 255,
                ColorComponent.Hue => 359,
                _ => 100,
            },
            Step = 1,
            Wrap = component == ColorComponent.Hue,
            SpinButtons = false,
            DefaultName = () =>
                component switch
                {
                    ColorComponent.Red => strings.Get().ColorChannelRedLabel,
                    ColorComponent.Green => strings.Get().ColorChannelGreenLabel,
                    ColorComponent.Blue => strings.Get().ColorChannelBlueLabel,
                    ColorComponent.Hue => strings.Get().ColorChannelHueLabel,
                    ColorComponent.Saturation => strings.Get().ColorChannelSaturationLabel,
                    ColorComponent.Value => strings.Get().ColorChannelValueLabel,
                    _ => strings.Get().ColorChannelAlphaLabel,
                },
        };
        return box?.Invoke(number, settings) ?? NumberBox(number, settings);
    }

    // Keeps a part's number and the color the same, each way: the color's change writes the number, and the user's number writes
    // the color. A number that gives the color back unchanged (an emptied field) writes the color's number again.
    private static void Bind<T>(Signal<HsvColor> color, Signal<T> number, Func<HsvColor, T> read, Func<HsvColor, T, HsvColor> write)
    {
        _ = Effect.Create(() =>
        {
            T next = read(color.Get());
            if (!EqualityComparer<T>.Default.Equals(number.Peek(), next))
            {
                number.Set(next);
            }
        });
        _ = Effect.Create(() =>
        {
            T value = number.Get();
            HsvColor current = color.Peek();
            T shown = read(current);
            if (EqualityComparer<T>.Default.Equals(value, shown))
            {
                return;
            }

            HsvColor next = write(current, value);
            if (next == current)
            {
                number.Set(shown);
                return;
            }

            color.Set(next);
        });
    }

    // A channel as a slider shows it: degrees, or whole percent. A hue from 359.5 rounds to 360, which is 0 on the circle and past the
    // slider's maximum of 359, as the number field shows it.
    private static double ChannelOf(HsvColor color, HsvChannel channel) =>
        channel switch
        {
            HsvChannel.Hue => Math.Round(color.Hue) % 360,
            HsvChannel.Saturation => Math.Round(color.Saturation * 100),
            HsvChannel.Value => Math.Round(color.Value * 100),
            _ => Math.Round(color.Alpha * 100),
        };

    private static HsvColor WithChannel(HsvColor color, HsvChannel channel, double number)
    {
        float unit = (float)Math.Clamp(number / 100, 0, 1);
        return channel switch
        {
            HsvChannel.Hue => new HsvColor(Hue(number), color.Saturation, color.Value, color.Alpha),
            HsvChannel.Saturation => new HsvColor(color.Hue, unit, color.Value, color.Alpha),
            HsvChannel.Value => new HsvColor(color.Hue, color.Saturation, unit, color.Alpha),
            _ => new HsvColor(color.Hue, color.Saturation, color.Value, unit),
        };
    }

    // A component as a number field shows it, in whole numbers.
    private static double ComponentOf(HsvColor color, ColorComponent component)
    {
        switch (component)
        {
            case ColorComponent.Red:
                return color.ToColor().R;
            case ColorComponent.Green:
                return color.ToColor().G;
            case ColorComponent.Blue:
                return color.ToColor().B;
            case ColorComponent.Hue:
                return Math.Round(color.Hue) % 360;
            default:
                HsvChannel channel = component switch
                {
                    ColorComponent.Saturation => HsvChannel.Saturation,
                    ColorComponent.Value => HsvChannel.Value,
                    _ => HsvChannel.Alpha,
                };
                return ChannelOf(color, channel);
        }
    }

    private static HsvColor WithComponent(HsvColor color, ColorComponent component, double number)
    {
        if (component is ColorComponent.Hue or ColorComponent.Saturation or ColorComponent.Value or ColorComponent.Alpha)
        {
            HsvChannel channel = component switch
            {
                ColorComponent.Hue => HsvChannel.Hue,
                ColorComponent.Saturation => HsvChannel.Saturation,
                ColorComponent.Value => HsvChannel.Value,
                _ => HsvChannel.Alpha,
            };
            return WithChannel(color, channel, number);
        }

        Color rgb = color.ToColor();
        byte b = (byte)Math.Clamp(Math.Round(number), 0, 255);
        rgb = component switch
        {
            ColorComponent.Red => rgb with { R = b },
            ColorComponent.Green => rgb with { G = b },
            _ => rgb with { B = b },
        };
        HsvColor next = HsvColor.FromColor(rgb, color.Hue);
        return new HsvColor(next.Hue, next.Saturation, next.Value, color.Alpha);
    }

    // A hue in degrees, at least 0 and below 360.
    private static float Hue(double degrees)
    {
        float hue = (float)(degrees % 360);
        return hue < 0 ? hue + 360
            : hue >= 360 ? 0
            : hue;
    }

    /// <summary>
    /// Reads hexadecimal digits as a color: 3, 4, 6, or 8 digits, with or without a '#', the alpha last; 3 and 4 are each doubled
    /// (design §13.1, "色の選択", Issue #1595's decisions 2 and 7).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="color">The color read; opaque when the digits have no alpha.</param>
    /// <param name="hasAlpha">Whether the digits have the alpha.</param>
    /// <returns>Whether the text is a color.</returns>
    internal static bool TryParseHex(ReadOnlySpan<char> text, out Color color, out bool hasAlpha)
    {
        color = default;
        hasAlpha = false;
        text = text.Trim();
        if (text.StartsWith('#'))
        {
            text = text[1..];
        }

        Span<byte> digits = stackalloc byte[8];
        int length = text.Length;
        if (length is not (3 or 4 or 6 or 8))
        {
            return false;
        }

        for (int i = 0; i < length; i++)
        {
            int digit = HexDigit(text[i]);
            if (digit < 0)
            {
                return false;
            }

            digits[i] = (byte)digit;
        }

        bool shortForm = length <= 4;
        int channels = shortForm ? length : length / 2;
        Span<byte> values = stackalloc byte[4];
        values[3] = 255;
        for (int c = 0; c < channels; c++)
        {
            values[c] = shortForm ? (byte)(digits[c] * 17) : (byte)((digits[c * 2] * 16) + digits[(c * 2) + 1]);
        }

        color = new Color(values[0], values[1], values[2], values[3]);
        hasAlpha = length is 4 or 8;
        return true;
    }

    private static int HexDigit(char c) =>
        c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'a' and <= 'f' => c - 'a' + 10,
            >= 'A' and <= 'F' => c - 'A' + 10,
            _ => -1,
        };

    /// <summary>
    /// Returns the color as #RRGGBB, or #RRGGBBAA with the alpha, in capitals, as the swatch picker writes it (PR #1047).
    /// </summary>
    /// <param name="color">The color.</param>
    /// <param name="alpha">Whether to write the alpha.</param>
    /// <returns>The text.</returns>
    internal static string HexOf(Color color, bool alpha) =>
        alpha
            ? string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}{color.A:X2}")
            : string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}");

    // One color area: its color, its thumb, and a drag.
    private sealed class ColorAreaState : INodeWatcher, IAccessibilityRange
    {
        private readonly Signal<HsvColor> _color;
        private readonly UiTree _tree;
        private readonly NodeHandle _root;
        private readonly NodeHandle _thumb;
        private readonly IReadOnlySignal<PrimitiveStrings> _strings = PrimitiveStrings.Use();

        // The value text, kept while the color's whole numbers are the same, so that a read allocates once for each color.
        private (int Hue, int Saturation, int Value) _textOf = (-1, -1, -1);
        private string? _text;
        private PrimitiveStrings? _textStrings;

        private bool _dragging;
        private WindowInput? _input;
        private int _pointerId;

        public ColorAreaState(Signal<HsvColor> color, ColorAreaOptions options)
        {
            _color = color;
            Element look = options.Look?.Invoke(new ColorAreaLook(color)) ?? DefaultLook(color);
            Element thumb = options.Thumb?.Invoke() ?? Box();
            Element root = Column(look, thumb);
            if (options.Look is null)
            {
                // The default size of the default look, 300 by 300 (Fluent v9's minimum, useColorAreaStyles.styles.ts lines 33 and
                // 34), is the root's, so that a size the app gives the area takes its place and the layers fill it.
                _ = root.Width(300).Height(300);
            }

            (_tree, _root, _thumb) = (root.Tree!, root.Node, thumb.Node);
            LayoutStyle style = _tree.WrittenStyleOf(_thumb);
            _tree.SetStyle(
                _thumb,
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
            _tree.SetPartAccessibility(_root, new AccessibilityInfo { Role = SemanticsRole.Slider });
            _tree.SetAccessibilityRange(_root, this);
            _tree.SetNodeWatcher(_root, this);
            Element = root.Focusable()
                .PartKeyContext(PrimitiveKeyBindings.ColorAreaContext)
                .OnActionsOf<ColorAreaAction>(Act)
                .On(PointerEventKind.Down, EventPhase.Bubble, Down)
                .On(PointerEventKind.Move, EventPhase.Bubble, Move)
                .On(PointerEventKind.Up, EventPhase.Bubble, Up)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, Cancel);
            FieldContext.AttachPart(Element);
            _ = Effect.Create(Show);
        }

        public Element Element { get; }

        /// <inheritdoc/>
        public SemanticsRange? Range => null;

        /// <inheritdoc/>
        public string? ValueText
        {
            get
            {
                HsvColor c = _color.Peek();
                var key = ((int)Math.Round(c.Hue) % 360, (int)Math.Round(c.Saturation * 100), (int)Math.Round(c.Value * 100));
                PrimitiveStrings strings = _strings.Get();
                if (_text is null || key != _textOf || !ReferenceEquals(strings, _textStrings))
                {
                    (_textOf, _textStrings, _text) = (key, strings, ColorNames.ValueText(c, strings));
                }

                return _text;
            }
        }

        /// <inheritdoc/>
        public string? Name => _strings.Get().ColorAreaLabel;

        /// <inheritdoc/>
        public void AfterLayout() => Place();

        /// <inheritdoc/>
        public void DisabledChanged()
        {
            if (_dragging && _tree.Nodes.IsAlive(_root) && (_tree.Nodes.GetRef(_root).Pseudo & PseudoState.Disabled) != 0)
            {
                WindowInput? input = _input;
                int pointer = _pointerId;
                (_dragging, _input) = (false, null);
                input?.CapturePointer(pointer, default);
            }
        }

        // The three layers of the default look, which fill the area; the hue's layer follows the color's hue. The layers are placed
        // over the look and give it no size; the look grows to the area's size, whose default the root holds.
        private static Element DefaultLook(Signal<HsvColor> color)
        {
            Computed<Paint> hue = Computed.Create<Paint>(() => new HsvColor(color.Get().Hue, 1, 1).ToColor());
            return Column(
                    Box().Absolute(0, 0, 0, 0).Background(ColorDefaults.AreaWhite),
                    Box().Absolute(0, 0, 0, 0).Background(ColorDefaults.AreaBlack)
                )
                .FlexGrow(1)
                .Background(hue);
        }

        // Moves the thumb to the color and tells assistive technology that the value changed.
        private void Show()
        {
            _ = _color.Get();
            _ = _strings.Get();
            Place();
            _tree.MarkAccessibilitySelf(_root);
        }

        // The thumb's transform: its center on the saturation along the width and the value up the height.
        private void Place()
        {
            if (!_tree.Nodes.IsAlive(_root) || !_tree.Nodes.IsAlive(_thumb))
            {
                return;
            }

            HsvColor c = _color.Peek();
            (float width, float height) = Inner();
            Rect box = _tree.Nodes.GetRef(_thumb).Layout.Rect;
            _tree.SetTransform(
                _thumb,
                Matrix3x2.CreateTranslation((c.Saturation * width) - (box.Width / 2), ((1 - c.Value) * height) - (box.Height / 2))
            );
        }

        // The size of the root's padding box.
        private (float Width, float Height) Inner()
        {
            ref readonly LayoutState layout = ref _tree.Nodes.GetRef(_root).Layout;
            return (
                Math.Max(0, layout.Rect.Width - layout.Border.Left - layout.Border.Right),
                Math.Max(0, layout.Rect.Height - layout.Border.Top - layout.Border.Bottom)
            );
        }

        // Writes the saturation and the value at a point; the hue and the alpha stay.
        private void SetAt(in PointerEvent e)
        {
            ref readonly LayoutState layout = ref _tree.Nodes.GetRef(_root).Layout;
            (float width, float height) = Inner();
            float s = width > 0 ? Math.Clamp((e.LocalPosition.X - layout.Border.Left) / width, 0, 1) : 0;
            float v = height > 0 ? 1 - Math.Clamp((e.LocalPosition.Y - layout.Border.Top) / height, 0, 1) : 0;
            Write(s, v);
        }

        private void Write(float saturation, float value)
        {
            HsvColor c = _color.Peek();
            if (c.Saturation == saturation && c.Value == value)
            {
                return;
            }

            _color.Set(new HsvColor(c.Hue, saturation, value, c.Alpha));
        }

        private void Down(in PointerEvent e)
        {
            if (e.Button != PointerButton.Left || _dragging)
            {
                return;
            }

            e.Capture(new Element(_tree, _root));
            (_dragging, _input, _pointerId) = (true, e.Input, e.PointerId);
            if (_tree.WindowOfPart(_root).Focus.Focused != _root && _tree.WindowOfPart(_root).Focus.CanFocus(_root))
            {
                _ = _tree.WindowOfPart(_root).Focus.Focus(_root);
            }

            SetAt(e);
            e.StopPropagation();
        }

        private void Move(in PointerEvent e)
        {
            if (!_dragging || e.PointerId != _pointerId)
            {
                return;
            }

            e.StopPropagation();
            SetAt(e);
        }

        private void Up(in PointerEvent e)
        {
            if (!_dragging || e.PointerId != _pointerId || e.Button != PointerButton.Left)
            {
                return;
            }

            e.StopPropagation();
            (_dragging, _input) = (false, null);
        }

        private void Cancel(in PointerEvent e)
        {
            if (_dragging && e.PointerId == _pointerId)
            {
                (_dragging, _input) = (false, null);
            }
        }

        // An arrow: 1 percent, or 10 with Control, to the whole percent, stopping at the edges (Issue #1595's decisions 7 and 5); Home
        // and End: the whole way to the edge.
        private void Act(in ActionEvent<ColorAreaAction> e)
        {
            HsvColor c = _color.Peek();
            int step =
                e.Action.ToEdge ? 100
                : e.Action.Large ? 10
                : 1;
            float s = Math.Clamp((float)Math.Round(c.Saturation * 100) + (e.Action.Saturation * step), 0, 100) / 100;
            float v = Math.Clamp((float)Math.Round(c.Value * 100) + (e.Action.Value * step), 0, 100) / 100;
            Write(s, v);
        }
    }

    // One hex field: the text the user edits, which the color writes again when it changes or when the text is read.
    private sealed class ColorHexFieldState
    {
        private readonly Signal<HsvColor> _color;
        private readonly bool _alpha;
        private readonly Signal<string> _text;
        private Color _shown;

        public ColorHexFieldState(Signal<HsvColor> color, ColorHexFieldOptions options)
        {
            (_color, _alpha) = (color, options.IncludeAlpha);
            _shown = color.Peek().ToColor();
            _text = Signal.Create(HexOf(_shown, _alpha));
            IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
            var settings = new TextFieldOptions
            {
                OnSubmit = _ => Read(),
                MaxLength = 9,
                DefaultName = () => strings.Get().ColorHexLabel,
            };
            Element = (options.Field?.Invoke(_text, settings) ?? TextField(_text, settings)).On(
                FocusEventKind.FocusOut,
                EventPhase.Bubble,
                (in FocusEvent _) => Read()
            );

            // The text is written again only when the color's 8-bit channels change, so a drag in the area allocates no text.
            _ = Effect.Create(() =>
            {
                Color now = _color.Get().ToColor();
                if (now != _shown)
                {
                    _shown = now;
                    _text.Set(HexOf(now, _alpha));
                }
            });
        }

        public Element Element { get; }

        // Reads the text: a color it can read becomes the value, keeping the hue of a gray; then the text shows the color's.
        private void Read()
        {
            HsvColor current = _color.Peek();

            if (TryParseHex(_text.Peek(), out Color read, out bool hasAlpha))
            {
                // Digits without the alpha keep the color's; so does a field that writes no alpha, which drops the alpha's digits
                // rather than set an alpha it does not show (Issue #1595's decision).
                HsvColor next = HsvColor.FromColor(read, current.Hue);
                next = new HsvColor(next.Hue, next.Saturation, next.Value, hasAlpha && _alpha ? next.Alpha : current.Alpha);
                if (next.ToColor() != current.ToColor())
                {
                    _color.Set(next);
                    return;
                }
            }

            string own = HexOf(_shown, _alpha);
            if (_text.Peek() != own)
            {
                _text.Set(own);
            }
        }
    }

    // The defaults of the color parts, in a class of their own so that an app that makes none of them neither builds them in the
    // static constructor of Primitive nor keeps their types (row B2b's NativeAOT check, PR #1600).
    private static class ColorDefaults
    {
        internal static readonly ColorAreaOptions Area = new();
        internal static readonly ColorSliderOptions Slider = new();
        internal static readonly ColorHexFieldOptions HexField = new();

        // The white that fades out from left to right and the black that fades in from top to bottom over the pure hue: in the
        // sRGB-encoded values the back buffer blends in, the three layers are V·((1−S)+S·H), the exact color (design §13.1, "色の選択",
        // "描き方").
        internal static readonly GradientBrush AreaWhite = GradientBrush.Linear(
            90,
            [new GradientStop(0, new Color(255, 255, 255)), new GradientStop(1, new Color(255, 255, 255, 0))]
        );

        internal static readonly GradientBrush AreaBlack = GradientBrush.Linear(
            180,
            [new GradientStop(0, new Color(0, 0, 0, 0)), new GradientStop(1, new Color(0, 0, 0))]
        );
    }
}
