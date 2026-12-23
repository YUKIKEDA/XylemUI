using XylemUI.Primitives;
using static XylemUI.Elements;

namespace XylemUI.Theme.Fluent;

// The Fluent color picker and its parts (design §13.1, "色の選択のテーマ"): the parts' looks from Fluent v9's react-color-picker
// (microsoft/fluentui f9720c35ba), the default layout and what Fluent v9 lacks from WinUI's ColorPicker (microsoft-ui-xaml
// 63a885f3d6).
public static partial class Fluent
{
    // The thumbs' size and the rails' thickness (useColorSliderStyles.styles.ts lines 37 and 38, useColorAreaStyles.styles.ts line 32).
    private const float ColorThumbSize = 20;

    // The checkerboard's square (WinUI's ColorHelpers.cpp line 9).
    private const float CheckerSize = 4;

    /// <summary>
    /// Makes a color picker laid out as WinUI's <c>ColorPicker</c>, its parts drawn as Fluent v9's: the area and, unless the options
    /// leave it out, the box of the color at its right; the hue slider; the opacity slider when the options include the alpha; then a
    /// select of RGB or HSV with the hex field at its right, and the number fields of the chosen form, each with its name at its right,
    /// and the opacity's last when the options include the alpha. The parts are 4 apart (Fluent v9's <c>spacingVerticalXS</c>). The
    /// area and the sliders are as wide as the picker, the area at least 300 wide, as in Fluent v9's column.
    /// </summary>
    /// <param name="color">The color, written both ways.</param>
    /// <param name="options">What the picker shows; the defaults when <see langword="null"/>.</param>
    /// <returns>The picker.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ColorPicker(Signal<HsvColor> color, ColorPickerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(color);
        options ??= new ColorPickerOptions();
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();

        // Fluent v9's root is a column that stretches its parts, and the area has a least width alone
        // (useColorPickerStyles.styles.ts lines 16 to 20, useColorAreaStyles.styles.ts line 33).
        Element area = ColorArea(color).FlexGrow(1).FlexShrink(0);
        Element top = options.ShowsPreview ? Row(area, ColorPreview(color, theme)) : Row(area);
        Element hue = ColorSlider(color, ColorChannel.Hue);
        Element entry = ColorEntry(color, options.IncludeAlpha, theme);
        Element picker = options.IncludeAlpha ? Column(top, hue, ColorSlider(color, ColorChannel.Alpha), entry) : Column(top, hue, entry);
        _ = Effect.Create(() => picker.Gap(theme.Get().Spacing.SpacingVerticalXS));
        return picker;
    }

    /// <summary>
    /// Makes a color area (<see cref="Primitive.ColorArea(Signal{HsvColor}, ColorAreaOptions?)"/>) drawn as Fluent v9's
    /// <c>ColorArea</c>: 300 by 300 unless the app gives it a size, its three layers inside a border of 1 in
    /// <see cref="FluentColors.ColorNeutralStroke1"/> with corners of <see cref="FluentRadii.BorderRadiusMedium"/>, 6 above what
    /// comes under it, and a thumb of 20 filled with the color: a circle with an edge of 1 in
    /// <see cref="FluentColors.ColorNeutralForeground4"/>, Fluent's <c>shadow4</c>, and a ring of 2 inside in
    /// <see cref="FluentColors.ColorNeutralBackground1"/>; the focus draws the edge in <see cref="FluentColors.ColorStrokeFocus2"/>.
    /// The colors stay in high contrast.
    /// </summary>
    /// <param name="color">The color, written both ways.</param>
    /// <returns>The area.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ColorArea(Signal<HsvColor> color)
    {
        ArgumentNullException.ThrowIfNull(color);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        var group = new StateGroup();
        Computed<Paint> pure = Computed.Create<Paint>(() => new HsvColor(color.Get().Hue, 1, 1).ToColor());
        Computed<Paint> fill = Computed.Create<Paint>(() => color.Get().ToColor());
        Element area = Primitive.ColorArea(
            color,
            new ColorAreaOptions
            {
                Look = areaLook =>
                {
                    Element look = Column(
                            Box().Absolute(0, 0, 0, 0).Background(ColorLayers.White),
                            Box().Absolute(0, 0, 0, 0).Background(ColorLayers.Black)
                        )
                        .FlexGrow(1)
                        .Background(pure)
                        .Overflow(XylemUI.Overflow.Clip, XylemUI.Overflow.Clip);
                    _ = Effect.Create(() =>
                    {
                        FluentTheme t = theme.Get();
                        _ = look.Border(t.Sizes.StrokeWidths.StrokeWidthThin, t.Colors.ColorNeutralStroke1).CornerRadius(t.Radii.BorderRadiusMedium);
                    });
                    return look;
                },
                Thumb = () => ColorThumb(theme, fill, group),
            }
        );
        _ = area.StateGroup(group).Width(300).Height(300);
        _ = Effect.Create(() => area.Margin(0, 0, 0, theme.Get().Spacing.SpacingVerticalSNudge));
        return area;
    }

    /// <summary>
    /// Makes a color slider (<see cref="Primitive.ColorSlider(Signal{HsvColor}, ColorChannel, ColorSliderOptions?)"/>) drawn as Fluent
    /// v9's <c>ColorSlider</c> and <c>AlphaSlider</c>: at least 32 across and 200 along (280 when vertical), a rail of 20 with corners
    /// of <see cref="FluentRadii.BorderRadiusMedium"/> and a line of 1 in <see cref="FluentColors.ColorTransparentStroke"/> around it,
    /// and the thumb of <see cref="ColorArea(Signal{HsvColor})"/>. The hue's rail runs through the hues, the saturation's and the
    /// value's from 0 to 1 of the color, and the opacity's from transparent to the opaque color over WinUI's checkerboard, inside a
    /// border of 1 in <see cref="FluentColors.ColorNeutralStroke1"/>. The hue's thumb is the pure hue, the others the color. The
    /// rails grow to the right, or up when vertical.
    /// </summary>
    /// <param name="color">The color, written both ways.</param>
    /// <param name="channel">The channel the slider moves.</param>
    /// <param name="orientation">The orientation.</param>
    /// <returns>The slider.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channel"/> is no value of <see cref="ColorChannel"/>, or
    /// <paramref name="orientation"/> is neither horizontal nor vertical.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ColorSlider(
        Signal<HsvColor> color,
        ColorChannel channel,
        SemanticsOrientation orientation = SemanticsOrientation.Horizontal
    )
    {
        ArgumentNullException.ThrowIfNull(color);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        bool vertical = orientation == SemanticsOrientation.Vertical;
        Computed<Paint> fill = Computed.Create<Paint>(() =>
            channel == ColorChannel.Hue ? new HsvColor(color.Get().Hue, 1, 1).ToColor() : color.Get().ToColor()
        );
        return Primitive.ColorSlider(
            color,
            channel,
            new ColorSliderOptions
            {
                Orientation = orientation,
                Track = look => ColorRail(color, look.Channel, vertical, theme),
                Thumb = () =>
                {
                    // The slider focuses the thumb's outer box, which the disc inside it follows.
                    var group = new StateGroup();
                    return ColorThumb(theme, fill, group).StateGroup(group);
                },
            }
        );
    }

    /// <summary>
    /// Makes a color's hex field (<see cref="Primitive.ColorHexField(Signal{HsvColor}, ColorHexFieldOptions?)"/>) drawn as
    /// <see cref="TextField(Signal{string}, TextFieldOptions?, InputAppearance, InputSize?)"/>.
    /// </summary>
    /// <param name="color">The color, written both ways.</param>
    /// <param name="options">What the field writes and reads; the defaults when <see langword="null"/>.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ColorHexField(Signal<HsvColor> color, ColorHexFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(color);
        return Primitive.ColorHexField(color, (options ?? new ColorHexFieldOptions()) with { Field = static (text, o) => TextField(text, o) });
    }

    /// <summary>
    /// Makes a color's number field (<see cref="Primitive.ColorNumberField(Signal{HsvColor}, ColorComponent)"/>) drawn as
    /// <see cref="NumberBox(Signal{double?}, NumberBoxOptions?, InputAppearance, NumberBoxSize)"/>, with no spin buttons.
    /// </summary>
    /// <param name="color">The color, written both ways.</param>
    /// <param name="component">The number the field edits.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="component"/> is no value of <see cref="ColorComponent"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ColorNumberField(Signal<HsvColor> color, ColorComponent component)
    {
        ArgumentNullException.ThrowIfNull(color);
        return Primitive.ColorNumberField(color, component, static (number, o) => NumberBox(number, o));
    }

    // A thumb (useColorSliderStyles.styles.ts lines 115 to 139, useColorAreaStyles.styles.ts lines 42 to 65): a disc of 20 with an
    // edge of 1 in colorNeutralForeground4 and shadow4, which holds a ring of 2 in colorNeutralBackground1 filled with the color.
    // The disc's own background is colorNeutralBackground1, which a color with alpha shows through, as the alpha slider's thumb
    // (useAlphaSliderStyles.styles.ts lines 33 to 37). The focus draws the edge in colorStrokeFocus2 (useColorSliderStyles.styles.ts
    // lines 172 to 176); disabled, the ring takes colorNeutralForegroundDisabled, as Fluent.Slider's thumb.
    private static Element ColorThumb(IReadOnlySignal<FluentTheme> theme, IReadOnlySignal<Paint> fill, StateGroup group)
    {
        Element ring = Box().HitTestVisible(false).Width(ColorThumbSize - 2).Height(ColorThumbSize - 2).Background(fill);
        Element disc = Box(ring).HitTestVisible(false).Width(ColorThumbSize).Height(ColorThumbSize);
        Element thumb = Box(disc).HitTestVisible(false).Width(ColorThumbSize).Height(ColorThumbSize);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            float circle = t.Radii.BorderRadiusCircular;
            var focus = new PaintStyle
            {
                BorderPaint = c.ColorStrokeFocus2,
                InnerRing = ButtonLooks.FocusRing(t, t.Sizes.StrokeWidths.StrokeWidthThin),
            };
            _ = ring.Border(t.Sizes.StrokeWidths.StrokeWidthThick, c.ColorNeutralBackground1)
                .CornerRadius(circle)
                .Disabled(new PaintStyle { Background = c.ColorNeutralForegroundDisabled });
            _ = disc.Border(t.Sizes.StrokeWidths.StrokeWidthThin, c.ColorNeutralForeground4)
                .Background(c.ColorNeutralBackground1)
                .CornerRadius(circle)
                .Shadow(t.Shadows.Shadow4.Key)
                .GroupFocusVisible(group, focus);
            _ = thumb.CornerRadius(circle).Shadow(t.Shadows.Shadow4.Ambient);
        });
        return thumb;
    }

    // A slider's rail, 20 thick and at least 200 long (280 when vertical), in the middle of a track at least 32 across
    // (useColorSliderStyles.styles.ts lines 37 to 56 and 73 to 110). Each rail is layers of solid colors that follow the color over
    // gradients made once, so that a change of the color allocates nothing.
    private static Element ColorRail(Signal<HsvColor> color, ColorChannel channel, bool vertical, IReadOnlySignal<FluentTheme> theme)
    {
        Element rail;
        switch (channel)
        {
            case ColorChannel.Hue:
                rail = Box().Background(vertical ? ColorLayers.HueUp : ColorLayers.HueRight);
                break;
            case ColorChannel.Saturation:
                // V·((1−t)+t·H): the pure hue, white fading out along the rail, and black at 1 − V over it.
                Computed<Paint> hue = Computed.Create<Paint>(() => new HsvColor(color.Get().Hue, 1, 1).ToColor());
                Computed<Paint> dark = Computed.Create<Paint>(() => new Color(0, 0, 0, (byte)Math.Round((1 - color.Get().Value) * 255)));
                rail = Column(
                        Box().Absolute(0, 0, 0, 0).Background(vertical ? ColorLayers.WhiteDown : ColorLayers.WhiteLeft),
                        Box().Absolute(0, 0, 0, 0).Background(dark)
                    )
                    .Background(hue);
                break;
            case ColorChannel.Value:
                // t·C at the value 1: the color at the value 1, and black fading out along the rail.
                Computed<Paint> bright = Computed.Create<Paint>(() =>
                {
                    HsvColor c = color.Get();
                    return new HsvColor(c.Hue, c.Saturation, 1).ToColor();
                });
                rail = Column(Box().Absolute(0, 0, 0, 0).Background(vertical ? ColorLayers.BlackDown : ColorLayers.BlackLeft)).Background(bright);
                break;
            default:
                // t·C + (1−t)·K, the checkerboard K on colorNeutralBackground1: the opaque color, the background fading out along the
                // rail, and the checkerboard fading out with it (useAlphaSliderStyles.styles.ts lines 24 and 25).
                Computed<Paint> opaque = Computed.Create<Paint>(() =>
                {
                    HsvColor c = color.Get();
                    return new HsvColor(c.Hue, c.Saturation, c.Value).ToColor();
                });
                Element back = Box().Absolute(0, 0, 0, 0);
                Element checker = Box().Absolute(0, 0, 0, 0);
                rail = Column(back, checker).Background(opaque);
                _ = Effect.Create(() =>
                {
                    FluentTheme t = theme.Get();
                    _ = back.Background(ColorLayers.Fade(t.Colors.ColorNeutralBackground1, vertical));
                    _ = checker.Draw(new Checkerboard(CheckerColor(t), fades: true).Draw);
                    _ = rail.Border(t.Sizes.StrokeWidths.StrokeWidthThin, t.Colors.ColorNeutralStroke1);
                });
                break;
        }

        rail = rail.Overflow(XylemUI.Overflow.Clip, XylemUI.Overflow.Clip);
        _ = vertical ? rail.Width(ColorThumbSize).MinHeight(280) : rail.Height(ColorThumbSize).MinWidth(200);
        Element track = vertical
            ? Row(rail).JustifyContent(JustifyContent.Center).MinWidth(32)
            : Column(rail).JustifyContent(JustifyContent.Center).MinHeight(32);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            _ = rail.CornerRadius(t.Radii.BorderRadiusMedium);
            if (channel != ColorChannel.Alpha)
            {
                _ = rail.Border(t.Sizes.StrokeWidths.StrokeWidthThin, t.Colors.ColorTransparentStroke);
            }
        });
        return track;
    }

    // The box of the color at the right of the area, 44 wide and 12 from it (WinUI's ColorPicker.xaml line 219), the color over the
    // checkerboard (line 230) inside the area's border.
    private static Element ColorPreview(Signal<HsvColor> color, IReadOnlySignal<FluentTheme> theme)
    {
        Computed<Paint> fill = Computed.Create<Paint>(() => color.Get().ToColor());
        Element checker = Box().Absolute(0, 0, 0, 0);
        Element shown = Box().Absolute(0, 0, 0, 0).Background(fill);
        Element preview = Column(checker, shown).Width(44).FlexShrink(0).Margin(12, 0, 0, 6).Overflow(XylemUI.Overflow.Clip, XylemUI.Overflow.Clip);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            _ = checker.Draw(new Checkerboard(CheckerColor(t), fades: false).Draw);
            _ = preview.Border(t.Sizes.StrokeWidths.StrokeWidthThin, t.Colors.ColorNeutralStroke1).CornerRadius(t.Radii.BorderRadiusMedium);
        });
        return preview;
    }

    // WinUI's text entry (ColorPicker.xaml lines 352 to 419): a select of RGB or HSV, 120 wide, with the hex field, 132 wide, at the
    // right of its row; under them the number fields of the chosen form, 120 wide and 12 apart, each with its name 8 at its right;
    // the opacity's last.
    private static Element ColorEntry(Signal<HsvColor> color, bool alpha, IReadOnlySignal<FluentTheme> theme)
    {
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        Signal<ColorForm> form = Signal.Create(ColorForm.Rgb);
        Element select = Select(form, ColorLayers.Forms, static f => Elements.Text(f == ColorForm.Rgb ? "RGB" : "HSV"))
            .MinWidth(120)
            .Width(120)
            .Accessible(Computed.Create(() => new AccessibilityInfo { Name = strings.Get().ColorModelLabel }));
        Element hex = ColorHexField(color, new ColorHexFieldOptions { IncludeAlpha = alpha }).Width(132);
        Element head = Row(select, Box().FlexGrow(1), hex);

        Element Line(ColorComponent component, Func<PrimitiveStrings, string> name)
        {
            Element label = Elements.Text(() => name(strings.Get()));
            _ = Effect.Create(() =>
            {
                FluentTextStyle body = theme.Get().Typography.Body1;
                _ = label.FontSize(body.FontSize).LineHeight(body.LineHeight);
            });
            return Row(ColorNumberField(color, component).Width(120), label).Gap(8).AlignItems(AlignItems.Center).Margin(0, 12, 0, 0);
        }

        Computed<bool> rgb = Computed.Create(() => form.Get() == ColorForm.Rgb);
        Element channels = Show(
            rgb,
            () =>
                Column(
                    Line(ColorComponent.Red, static s => s.ColorChannelRedLabel),
                    Line(ColorComponent.Green, static s => s.ColorChannelGreenLabel),
                    Line(ColorComponent.Blue, static s => s.ColorChannelBlueLabel)
                ),
            () =>
                Column(
                    Line(ColorComponent.Hue, static s => s.ColorChannelHueLabel),
                    Line(ColorComponent.Saturation, static s => s.ColorChannelSaturationLabel),
                    Line(ColorComponent.Value, static s => s.ColorChannelValueLabel)
                )
        );
        return alpha ? Column(head, channels, Line(ColorComponent.Alpha, static s => s.ColorChannelAlphaLabel)) : Column(head, channels);
    }

    // WinUI's SystemListLowColor: #19000000 in the light theme, #19FFFFFF in the dark and the high contrast ones (generic.xaml lines
    // 4150, 225, and 2001).
    private static Color CheckerColor(FluentTheme theme) =>
        theme.Variant == ThemeVariant.Light ? new Color(0, 0, 0, 0x19) : new Color(0xFF, 0xFF, 0xFF, 0x19);

    // The form of the number fields, as WinUI's ColorRepresentationComboBox (ColorPicker.xaml lines 363 to 365).
    private enum ColorForm : byte
    {
        Rgb,
        Hsv,
    }

    // The gradients of the rails and the area, made once, and the forms of the number fields; in a class of their own, so that an
    // app without a color part does not keep them in Fluent's static constructor.
    private static class ColorLayers
    {
        internal static readonly ColorForm[] Forms = [ColorForm.Rgb, ColorForm.Hsv];

        internal static readonly GradientBrush White = GradientBrush.Linear(
            90,
            [new(0, new Color(255, 255, 255)), new(1, new Color(255, 255, 255, 0))]
        );

        internal static readonly GradientBrush Black = GradientBrush.Linear(180, [new(0, new Color(0, 0, 0, 0)), new(1, new Color(0, 0, 0))]);

        internal static readonly GradientBrush WhiteLeft = White;

        internal static readonly GradientBrush WhiteDown = GradientBrush.Linear(
            0,
            [new(0, new Color(255, 255, 255)), new(1, new Color(255, 255, 255, 0))]
        );

        internal static readonly GradientBrush BlackLeft = GradientBrush.Linear(90, [new(0, new Color(0, 0, 0)), new(1, new Color(0, 0, 0, 0))]);

        internal static readonly GradientBrush BlackDown = GradientBrush.Linear(0, [new(0, new Color(0, 0, 0)), new(1, new Color(0, 0, 0, 0))]);

        // Red, yellow, lime, aqua, blue, fuchsia, red: Fluent v9's stops (useColorSliderStyles.styles.ts lines 16 to 25) in the order
        // its -90deg (useColorSlider.ts line 103) lays them from the left, the hue growing to the right or up.
        internal static readonly GradientBrush HueRight = GradientBrush.Linear(90, HueStops());

        internal static readonly GradientBrush HueUp = GradientBrush.Linear(0, HueStops());

        private static readonly Dictionary<(Color, bool), GradientBrush> _fades = [];

        // The background from the transparent end of the alpha's rail, fading out toward the opaque end; made once for each color.
        internal static GradientBrush Fade(Color background, bool vertical)
        {
            if (!_fades.TryGetValue((background, vertical), out GradientBrush? brush))
            {
                brush = GradientBrush.Linear(vertical ? 0 : 90, [new(0, background), new(1, background with { A = 0 })]);
                _fades[(background, vertical)] = brush;
            }

            return brush;
        }

        private static GradientStop[] HueStops() =>
            [
                new(0, new Color(255, 0, 0)),
                new(1f / 6, new Color(255, 255, 0)),
                new(2f / 6, new Color(0, 255, 0)),
                new(3f / 6, new Color(0, 255, 255)),
                new(4f / 6, new Color(0, 0, 255)),
                new(5f / 6, new Color(255, 0, 255)),
                new(1, new Color(255, 0, 0)),
            ];
    }

    // WinUI's checkerboard (ColorHelpers.cpp lines 375 to 404): squares of 4 that alternate along both axes, the square at the
    // origin blank. It is drawn as bands of 4 along the longer axis, each a gradient that switches every 4 between transparent and
    // the checker's color, the next band shifted by 4 (design §13.1, "市松模様の描き方"), under the clip of the parent's overflow, which
    // follows its inner corners. A board that fades takes the checker's alpha down to 0 at the opaque end, as the alpha's rail draws
    // it. The two phases' gradients are kept for the last length and made again only when the box's length or direction changes.
    private sealed class Checkerboard(Color color, bool fades)
    {
        private readonly GradientBrush?[] _bands = new GradientBrush?[2];
        private float _length;
        private bool _down;

        public void Draw(DrawingContext context, Rect box)
        {
            bool down = box.Height > box.Width;
            float length = down ? box.Height : box.Width;
            float across = down ? box.Width : box.Height;
            if (length <= 0 || across <= 0)
            {
                return;
            }

            if (length != _length || down != _down)
            {
                (_length, _down) = (length, down);
                _bands[0] = Band(length, 0, down);
                _bands[1] = Band(length, 1, down);
            }

            for (int band = 0; band * CheckerSize < across; band++)
            {
                GradientBrush brush = _bands[band % 2]!;
                float at = band * CheckerSize;
                float thickness = Math.Min(CheckerSize, across - at);
                if (down)
                {
                    context.FillRect(box.X + at, box.Y, thickness, length, new Paint(default, brush), default);
                }
                else
                {
                    context.FillRect(box.X, box.Y + at, length, thickness, new Paint(default, brush), default);
                }
            }
        }

        // A band's gradient: a square is filled when its index along the band plus the band's phase is odd. A vertical board's rail
        // fades from the bottom, as the rail grows up; its squares count from the top, as WinUI's.
        private GradientBrush Band(float length, int phase, bool down)
        {
            int count = (int)Math.Ceiling(length / CheckerSize);
            var stops = new GradientStop[count * 2];
            for (int i = 0; i < count; i++)
            {
                float from = Math.Min(1, i * CheckerSize / length);
                float to = Math.Min(1, (i + 1) * CheckerSize / length);
                bool filled = (i + phase) % 2 == 1;
                float middle = (from + to) / 2;
                float along = down ? 1 - middle : middle;
                byte a =
                    !filled ? (byte)0
                    : fades ? (byte)Math.Round(color.A * (1 - along))
                    : color.A;
                Color c = color with { A = a };
                stops[2 * i] = new GradientStop(from, c);
                stops[(2 * i) + 1] = new GradientStop(to, c);
            }

            return GradientBrush.Linear(down ? 180 : 90, stops);
        }
    }
}
