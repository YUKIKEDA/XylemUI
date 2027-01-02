using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent scroll bar (design §13.1, "The scroll group"), drawn as WinUI's: Fluent v9 has no scroll bar of its own
// (question 1 of the fourth PR of row B10). The values come from WinUI at microsoft-ui-xaml 3f2cbed9,
// controls/dev/CommonStyles/ScrollBar_themeresources.xaml, unless a comment names another file.
public static partial class Fluent
{
    // ScrollBarSize (line 180): the arrows' length along the axis.
    private const float ScrollBarArrowLength = 12;

    // The thin thumb's box across the axis, ScrollBarVerticalThumbMinWidth (line 182), moved toward the outer edge by
    // ScrollBarThumbOffset (line 177); its fill is inset by half the transparent ScrollBarThumbStrokeThickness (line 185), which
    // leaves a line of 2 thin and of 6 expanded (the box grows to ScrollBarSize, lines 586 to 596).
    private const float ThinThumbBox = 8;
    private const float ThumbOffset = 2;
    private const float ThumbInset = 3;

    // ScrollBarCornerRadius (line 190); the track's corners are twice it (line 702's converter of 2x).
    private const float ScrollBarCorner = 3;

    // The caret drawn as large as ScrollBarButtonArrowIconFontSize's 8 of Segoe (line 186), and ScrollBarButtonArrowScalePressed
    // (line 187); the arrow's glyph keeps 4 from the bar's end (ScrollBarVerticalDecreaseMargin and the others, lines 195 to 198).
    // Segoe's caret at 8 is 8 across and 6 deep; Fluent's Caret Filled 16 at 16 is the same caret, while its Filled 12 at 8 was half as large.
    private const float ArrowGlyphSize = 16;
    private const float ArrowGlyphPressed = 16 * 0.875f;
    private const float ArrowEndMargin = 4;

    // ScrollBarExpandDuration and ScrollBarContractDuration (lines 173 and 176), with KeySpline 0,0,0,1 (line 587); and
    // ScrollBarOpacityChangeDuration (line 174), linear.
    private static readonly TimeSpan ScrollBarExpandTime = TimeSpan.FromMilliseconds(167);
    private static readonly TimeSpan ScrollBarFadeTime = TimeSpan.FromMilliseconds(83);

    /// <summary>
    /// Makes the options of a scroll bar (<see cref="Primitive.ScrollBar"/>, <see cref="Primitive.ScrollBars"/>) drawn as WinUI's
    /// (design §13.1, "The scroll group"): thin, the thumb is a line of 2 near the outer edge with rounded ends; expanded, it grows
    /// to 6 in the middle of the bar along WinUI's curve in 167 ms, and the track and the arrows fade in over 83 ms. Hidden, the
    /// thumb fades out over 83 ms. When the OS asks for less motion, each change jumps to its end. The track is filled with the
    /// fallback color of WinUI's in-app acrylic, the thumb with <c>ControlStrongFillColorDefault</c>
    /// (<c>ControlStrongFillColorDisabled</c> when disabled), and the arrows are carets of
    /// Fluent System Icons at 8; in high contrast the thumb and the arrows take ButtonText (Highlight under the pointer or pressed)
    /// and the track Window. The pieces read the theme provided where the bar is made; the options themselves need none.
    /// </summary>
    /// <param name="visibility">When the bar shows.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <returns>The options, whose <see cref="ScrollBarOptions.Track"/>, <see cref="ScrollBarOptions.Thumb"/>, and
    /// <see cref="ScrollBarOptions.Arrow"/> make the theme's pieces.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="visibility"/> is not a value of its enum.</exception>
    public static ScrollBarOptions ScrollBarOptions(ScrollBarVisibility visibility = ScrollBarVisibility.System, ScrollBarStyle? style = null) =>
        new()
        {
            Visibility = visibility,
            Track = look => new ScrollBarPiece(ScrollBarPieceKind.Track, look, style, annotated: false).Element,
            Thumb = look => new ScrollBarPiece(ScrollBarPieceKind.Thumb, look, style, annotated: false).Element,
            Arrow = (arrow, look) =>
                new ScrollBarPiece(
                    arrow == ScrollBarArrow.Start ? ScrollBarPieceKind.Start : ScrollBarPieceKind.End,
                    look,
                    style,
                    annotated: false
                ).Element,
        };

    private enum ScrollBarPieceKind : byte
    {
        Track,
        Thumb,
        Start,
        End,

        // An annotated bar's ghost of the thumb, drawn as the expanded thumb.
        Ghost,
    }

    // One piece of a bar: a box whose draw function paints it from the bar's state, the animations, and the theme. An effect turns
    // the state into the animations' targets, and another draws the piece again when the theme or an animation's value changes, by
    // giving the box the other of two draw functions (the slider's way, SliderDress). A piece of an annotated bar takes that bar's
    // colors and arrows (Fluent.AnnotatedScrollBar.cs).
    private sealed class ScrollBarPiece
    {
        private readonly ScrollBarPieceKind _kind;
        private readonly bool _annotated;
        private readonly bool _vertical;
        private readonly ScrollBarStyle? _style;
        private readonly IReadOnlySignal<FluentTheme> _theme;
        private readonly IReadOnlySignal<ScrollBarState> _state;
        private readonly Animation _fade;
        private readonly Animation? _expand;
        private readonly GlyphText? _glyph;
        private readonly GlyphText? _pressedGlyph;
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private ScrollBarLooks? _looks;
        private bool _flip;
        private bool _started;

        public ScrollBarPiece(ScrollBarPieceKind kind, ScrollBarLook look, ScrollBarStyle? style, bool annotated)
        {
            _kind = kind;
            _annotated = annotated;
            _vertical = look.Orientation == SemanticsOrientation.Vertical;
            _style = style;
            _theme = FluentTheme.UseForControl();
            _state = look.State;
            _fade = Animation.Create(ScrollBarFadeTime);
            if (kind is ScrollBarPieceKind.Thumb or ScrollBarPieceKind.Ghost)
            {
                _expand = Animation.Create(ScrollBarExpandTime, Curve.DecelerateMid);
            }
            else if (kind != ScrollBarPieceKind.Track)
            {
                // The carets point along the bar, away from the content's middle (WinUI's glyphs U+EDDA, U+EDD9, U+EDDC, and U+EDDB of
                // Segoe Fluent Icons, lines 258, 301, 344, and 387).
                IconGlyph icon =
                    kind == ScrollBarPieceKind.Start
                        ? _vertical
                            ? FluentIcons.CaretUp16Filled
                            : FluentIcons.CaretLeft16Filled
                        : _vertical
                            ? FluentIcons.CaretDown16Filled
                            : FluentIcons.CaretRight16Filled;
                _glyph = new GlyphText(icon, ArrowGlyphSize);
                _pressedGlyph = new GlyphText(icon, ArrowGlyphPressed);
            }

            _one = Draw;
            _other = DrawAgain;
            Element = Elements.Box().Draw(_one);

            // A look for each state the piece is drawn by, so that a change of one draws the piece again; the draw function reads the
            // states. The track changes only when disabled.
            _ = Element.Disabled(default(PaintStyle));
            if (kind != ScrollBarPieceKind.Track)
            {
                _ = Element.Hovered(default(PaintStyle)).Pressed(default(PaintStyle));
            }

            if (kind is ScrollBarPieceKind.Start or ScrollBarPieceKind.End)
            {
                float length = annotated ? AnnotatedArrowLength : ScrollBarArrowLength;
                _ = _vertical ? Element.Height(length) : Element.Width(length);
            }

            _ = Effect.Create(Follow);

            // The theme's colors are looked up here, on a change of the theme, and not in each frame's draw: the look-up of the
            // table was a fifth of the pieces' drawing in the scroll scene of measurement 2 (docs/benchmarks/b10-fluent-bars.md).
            _ = Effect.Create(() =>
            {
                _looks = ScrollBarLooks.Of(_theme.Get());
                _ = _fade.Value.Get();
                _ = _expand?.Value.Get();
                _flip = !_flip;
                _ = Element.Draw(_flip ? _other : _one);
            });
        }

        public Element Element { get; }

        // The state as the animations' targets: the thumb shows at once and fades out when hidden (WinUI's MouseIndicator sets its
        // opacity, NoIndicator animates it, lines 455 to 480) and grows when expanded; the track and the arrows fade in and out with
        // the expanded state. The first state is taken as it is.
        private void Follow()
        {
            ScrollBarState state = _state.Get();
            float shown = _kind is ScrollBarPieceKind.Thumb or ScrollBarPieceKind.Ghost
                ? (state == ScrollBarState.Hidden ? 0 : 1)
                : (state == ScrollBarState.Expanded ? 1 : 0);
            float expanded = state == ScrollBarState.Expanded ? 1 : 0;
            if (!_started)
            {
                _started = true;
                _fade.Set(shown);
                _expand?.Set(expanded);
                return;
            }

            if (_kind is ScrollBarPieceKind.Thumb or ScrollBarPieceKind.Ghost && shown == 1)
            {
                _fade.Set(1);
            }
            else
            {
                _fade.AnimateTo(shown);
            }

            _expand?.AnimateTo(expanded);
        }

        private void Draw(DrawingContext context, Rect box) => Paint(context, box);

        private void DrawAgain(DrawingContext context, Rect box) => Paint(context, box);

        private void Paint(DrawingContext context, Rect box)
        {
            float opacity = _fade.Value.Get();
            if (opacity <= 0)
            {
                return;
            }

            ScrollBarLooks looks = _looks!;
            PartStates states = Primitive.StatesOf(Element);
            switch (_kind)
            {
                case ScrollBarPieceKind.Track:
                    context.FillRect(box.X, box.Y, box.Width, box.Height, Fade(TrackColor(looks, states), opacity), default);
                    break;
                case ScrollBarPieceKind.Thumb:
                case ScrollBarPieceKind.Ghost:
                    PaintThumb(context, box, looks, states, opacity);
                    break;
                default:
                    PaintArrow(context, box, looks, states, opacity);
                    break;
            }
        }

        // The thumb's box across the axis grows from 8, 2 toward the outer edge, to the bar's thickness; its fill is inset by 3 on
        // every side, the half of WinUI's transparent stroke that a shape takes inside (shape.cpp lines 121 to 122). Disabled, it
        // takes ScrollBarThumbFillDisabled (line 29), as question 2 of the fourth PR decided, or the app's disabled color, never its
        // enabled one (ScrollBarStyle); WinUI's thumb template also fades it out (line 404), which the theme does not copy.
        private void PaintThumb(DrawingContext context, Rect box, ScrollBarLooks looks, PartStates states, float opacity)
        {
            float t = _expand!.Value.Get();
            float across = _vertical ? box.Width : box.Height;
            float along = _vertical ? box.Height : box.Width;
            float size = ThinThumbBox + ((across - ThinThumbBox) * t);
            float start = ((across - size) / 2) + (ThumbOffset * (1 - t)) + ThumbInset;
            float width = size - (2 * ThumbInset);
            float length = along - (2 * ThumbInset);
            if (width <= 0 || length <= 0)
            {
                return;
            }

            Color color =
                _kind == ScrollBarPieceKind.Ghost ? looks.Ghost
                : (states & PartStates.Disabled) != 0 ? _style?.ThumbDisabled ?? looks.ThumbDisabled
                : _style?.Thumb
                    ?? (
                        _annotated ? looks.AccentThumb
                        : (states & PartStates.Pressed) != 0 ? looks.ThumbPressed
                        : (states & PartStates.Hovered) != 0 ? looks.ThumbHovered
                        : looks.Thumb
                    );

            // High contrast has no ghost: its Window color would cover the marks under it.
            if (_kind == ScrollBarPieceKind.Ghost && color.A == 0)
            {
                return;
            }

            float radius = Math.Min(ScrollBarCorner, width / 2);
            var radii = new CornerRadii(radius, radius, radius, radius);
            Color fill = Fade(color, opacity);
            if (_vertical)
            {
                context.FillRect(box.X + start, box.Y + ThumbInset, width, length, fill, radii);
            }
            else
            {
                context.FillRect(box.X + ThumbInset, box.Y + start, length, width, fill, radii);
            }
        }

        // The arrow's part of the track, with the track's rounded end at the bar's end, and the caret in the room the end's margin
        // leaves; pressed, the caret is drawn at 0.875 of its size.
        private void PaintArrow(DrawingContext context, Rect box, ScrollBarLooks looks, PartStates states, float opacity)
        {
            bool start = _kind == ScrollBarPieceKind.Start;
            float corner = Math.Min(2 * ScrollBarCorner, Math.Min(box.Width, box.Height) / 2);
            CornerRadii radii = _vertical
                ? start
                    ? new CornerRadii(corner, corner, 0, 0)
                    : new CornerRadii(0, 0, corner, corner)
                : start
                    ? new CornerRadii(corner, 0, 0, corner)
                    : new CornerRadii(0, corner, corner, 0);
            context.FillRect(box.X, box.Y, box.Width, box.Height, Fade(TrackColor(looks, states), opacity), radii);
            ArrowColors arrows = _annotated ? looks.AnnotatedArrows : looks.Arrows;
            Color color =
                (states & PartStates.Disabled) != 0 ? _style?.ArrowDisabled ?? arrows.Disabled
                : _style?.Arrow is { } own ? own
                : (states & PartStates.Pressed) != 0 ? arrows.Pressed
                : (states & PartStates.Hovered) != 0 ? arrows.Hovered
                : arrows.Rest;
            GlyphText glyph = (states & PartStates.Pressed) != 0 ? _pressedGlyph! : _glyph!;
            float x = box.X;
            float y = box.Y;
            float width = box.Width;
            float height = box.Height;
            if (_vertical)
            {
                height -= ArrowEndMargin;
                y += start ? ArrowEndMargin : 0;
            }
            else
            {
                width -= ArrowEndMargin;
                x += start ? ArrowEndMargin : 0;
            }

            glyph.Draw(context, x, y, width, height, Fade(color, opacity));
        }

        // The track's color: disabled, the app's disabled color or the theme's, as the thumb's and the arrows' (ScrollBarStyle).
        private Color TrackColor(ScrollBarLooks looks, PartStates states) =>
            (states & PartStates.Disabled) != 0 ? _style?.TrackDisabled ?? looks.Track : _style?.Track ?? looks.Track;

        private static Color Fade(Color color, float opacity) =>
            opacity >= 1 ? color : new Color(color.R, color.G, color.B, (byte)((color.A * opacity) + 0.5f));
    }

    // The colors of a scroll bar for each theme, made once for each theme. Light and dark (lines 4 to 59 and 116 to 171): the thumb
    // ControlStrongFillColorDefault in every state and ControlStrongFillColorDisabled disabled; the arrows ControlStrongFillColorDefault,
    // TextFillColorSecondary under the pointer and pressed, and ControlStrongFillColorDisabled disabled
    // (controls/dev/CommonStyles/Common_themeresources_any.xaml lines 6, 22, and 23 dark, 216, 232, and 233 light); the track
    // AcrylicInAppFillColorDefaultBrush's fallback color, #2C2C2C dark and #F9F9F9 light
    // (controls/dev/Materials/Acrylic/AcrylicBrush_themeresources.xaml lines 44 and 96), as in-app acrylic waits for v1.x (design
    // §13.2). High contrast (lines 60 to 115, through dxaml/xcp/dxaml/themes/generic.xaml lines 2011 to 2093): the thumb and the
    // arrows ButtonText, Highlight under the pointer and pressed, GrayText disabled; the track Window.
    //
    // An annotated bar's (controls/dev/AnnotatedScrollBar/AnnotatedScrollBar_themeresources.xaml): the thumb
    // AccentFillColorDefault in every state (lines 11, 21, and 31), as colorCompoundBrandBackground, which is Highlight in high
    // contrast; disabled, the plain bar's, as WinUI's annotated bar has no disabled thumb. The arrows TextFillColorPrimary,
    // Secondary under the pointer, Tertiary pressed, and Disabled (lines 6 to 9 and 16 to 19; Common_themeresources_any.xaml lines
    // 5 to 8 dark, 215 to 218 light), and in high contrast ButtonText, Highlight, Highlight, and GrayText (lines 26 to 29). The ghost
    // AccentFillColorDisabled (AnnotatedScrollBar.xaml line 81; Common_themeresources_any.xaml lines 38 and 248). In high contrast
    // WinUI's is Window (line 468), the window's own color, which shows nothing but covers the marks under it; the theme draws none.
    private sealed class ScrollBarLooks
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FluentTheme, ScrollBarLooks> _made = new();

        private ScrollBarLooks(FluentTheme theme)
        {
            FluentColors c = theme.Colors;
            AccentThumb = c.ColorCompoundBrandBackground;
            switch (theme.Variant)
            {
                case ThemeVariant.HighContrast:
                    // ButtonText, Highlight, GrayText, and Window, as the high-contrast tokens carry them (FluentTokens.g.cs).
                    Thumb = c.ColorNeutralForegroundOnBrand;
                    ThumbHovered = c.ColorCompoundBrandForeground1;
                    ThumbPressed = c.ColorCompoundBrandForeground1;
                    ThumbDisabled = c.ColorNeutralForegroundDisabled;
                    Arrows = new ArrowColors(
                        c.ColorNeutralForegroundOnBrand,
                        c.ColorCompoundBrandForeground1,
                        c.ColorCompoundBrandForeground1,
                        c.ColorNeutralForegroundDisabled
                    );
                    AnnotatedArrows = Arrows;
                    Track = c.ColorNeutralBackground1;
                    Ghost = default;
                    break;
                case ThemeVariant.Dark:
                    Thumb = ThumbHovered = ThumbPressed = new Color(0xFF, 0xFF, 0xFF, 0x8B);
                    ThumbDisabled = new Color(0xFF, 0xFF, 0xFF, 0x3F);
                    Arrows = new ArrowColors(Thumb, new Color(0xFF, 0xFF, 0xFF, 0xC5), new Color(0xFF, 0xFF, 0xFF, 0xC5), ThumbDisabled);
                    AnnotatedArrows = new ArrowColors(
                        new Color(0xFF, 0xFF, 0xFF, 0xFF),
                        new Color(0xFF, 0xFF, 0xFF, 0xC5),
                        new Color(0xFF, 0xFF, 0xFF, 0x87),
                        new Color(0xFF, 0xFF, 0xFF, 0x5D)
                    );
                    Track = Color.FromRgb(0x2C2C2C);
                    Ghost = new Color(0xFF, 0xFF, 0xFF, 0x28);
                    break;
                default:
                    Thumb = ThumbHovered = ThumbPressed = new Color(0, 0, 0, 0x72);
                    ThumbDisabled = new Color(0, 0, 0, 0x51);
                    Arrows = new ArrowColors(Thumb, new Color(0, 0, 0, 0x9E), new Color(0, 0, 0, 0x9E), ThumbDisabled);
                    AnnotatedArrows = new ArrowColors(
                        new Color(0, 0, 0, 0xE4),
                        new Color(0, 0, 0, 0x9E),
                        new Color(0, 0, 0, 0x72),
                        new Color(0, 0, 0, 0x5C)
                    );
                    Track = Color.FromRgb(0xF9F9F9);
                    Ghost = new Color(0, 0, 0, 0x37);
                    break;
            }
        }

        public Color Thumb { get; }

        public Color ThumbHovered { get; }

        public Color ThumbPressed { get; }

        public Color ThumbDisabled { get; }

        public Color AccentThumb { get; }

        public Color Ghost { get; }

        public ArrowColors Arrows { get; }

        public ArrowColors AnnotatedArrows { get; }

        public Color Track { get; }

        public static ScrollBarLooks Of(FluentTheme theme)
        {
            if (!_made.TryGetValue(theme, out ScrollBarLooks? made))
            {
                made = new ScrollBarLooks(theme);
                _made.AddOrUpdate(theme, made);
            }

            return made;
        }
    }

    // The colors of a bar's arrows in their states.
    private readonly struct ArrowColors(Color rest, Color hovered, Color pressed, Color disabled)
    {
        public Color Rest { get; } = rest;

        public Color Hovered { get; } = hovered;

        public Color Pressed { get; } = pressed;

        public Color Disabled { get; } = disabled;
    }
}
