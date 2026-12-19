using System.Numerics;
using XylemUI.Primitives;
using static XylemUI.Elements;

namespace XylemUI.Theme.Fluent;

// The Fluent expander.
public static partial class Fluent
{
    // WinUI's opening and closing (Expander.xaml lines 43 to 44 and 56 to 57): 0.333 s along (0, 0, 0, 1), and 0.167 s along
    // (1, 1, 0, 1).
    private static readonly ExpandMotion WinUiExpandMotion = new(
        TimeSpan.FromSeconds(0.333),
        Curve.CubicBezier(0, 0, 0, 1),
        TimeSpan.FromSeconds(0.167),
        Curve.CubicBezier(1, 1, 0, 1)
    );

    private static readonly ExpanderOptions DefaultExpander = new();

    /// <summary>
    /// Makes an expander (<see cref="Primitive.Expander"/>) with WinUI's sizes and Fluent 2's colors (design §13.1, "Expander" in
    /// "値の表" and "Expander の色"; the owner's decisions of row B3's questions 5 and 10 on Issue #1089): a header at least 48 high
    /// with a padding of 16 before it, a border, and corners of 4, and at its end a button of 32 by 32 that holds a chevron of 12,
    /// 20 after the header and 8 before the end. The chevron points down (up for <see cref="ExpandDirection.Up"/>) and turns half
    /// a turn as the content opens, along the same motion as the content's height. Only the chevron's button changes its fill while
    /// the header is hovered or pressed. While the content is open, the header's two corners on its side are square. The content
    /// lies in a box at least 48 high with a padding of 16 and a border on the three sides away from the header. Unless the options
    /// give one, the motion is WinUI's: 0.333 s to open and 0.167 s to close. The density changes none of the sizes.
    /// </summary>
    /// <param name="isExpanded">Whether the content is open.</param>
    /// <param name="header">The header's content: a node of the current tree with no parent.</param>
    /// <param name="content">Makes the content: a node of the current tree with no parent.</param>
    /// <param name="options">The direction, the heading's level, and the motion; the defaults, with WinUI's motion, when
    /// <see langword="null"/>. An app's own <see cref="ExpanderOptions.Motion"/> is kept.</param>
    /// <returns>The expander's box.</returns>
    /// <exception cref="ArgumentNullException">An argument other than the options is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The heading's level is below 1, or the direction is no value of
    /// <see cref="ExpandDirection"/>.</exception>
    /// <exception cref="ArgumentException">The header is no node, is of another tree, or has a parent.</exception>
    [UiThreadOnly]
    public static Element Expander(Signal<bool> isExpanded, Element header, Func<Element> content, ExpanderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        options ??= DefaultExpander;
        bool up = options.Direction == ExpandDirection.Up;
        options = options with { Motion = options.Motion ?? WinUiExpandMotion, Frame = parts => new ExpanderDress(theme, parts, up).Frame };
        return Primitive.Expander(isExpanded, header, () => ExpanderContent(theme, content(), up), options);
    }

    // The content's box (ER 86 to 88, EX 114): a padding of 16 and a least height of 48, the fill of the content, and a border on
    // the three sides away from the header, whose two corners away from the header are round.
    private static Element ExpanderContent(IReadOnlySignal<FluentTheme> theme, Element content, bool up)
    {
        Element box = Box(content).Padding(ExpanderSizes.ContentPadding).MinHeight(ExpanderSizes.MinHeight);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            ExpanderLooks looks = ExpanderLooks.Of(t);
            float stroke = t.Sizes.StrokeWidths.StrokeWidthThin;
            float r = ExpanderSizes.Radius;
            _ = box.Background(looks.ContentFill)
                .Border(up ? new BorderWidths(stroke, stroke, stroke, 0) : new BorderWidths(stroke, 0, stroke, stroke), looks.ContentBorder)
                .CornerRadius(up ? new CornerRadii(r, r, 0, 0) : new CornerRadii(0, 0, r, r));
        });
        return box;
    }

    // WinUI's sizes of an expander (Expander_themeresources.xaml, ER; Expander.xaml, EX). The density changes none of them (design
    // §13.1, round 2's question 11).
    private static class ExpanderSizes
    {
        // ER line 77: ExpanderMinHeight, the header's and the content's.
        public const float MinHeight = 48;

        // ER line 80: ExpanderHeaderPadding, 16 before the header and none elsewhere.
        public const float HeaderPadding = 16;

        // ER line 81: ExpanderChevronMargin, 20 before the chevron's button and 8 after it.
        public const float ChevronBefore = 20;

        public const float ChevronAfter = 8;

        // ER line 84: ExpanderChevronButtonSize.
        public const float ChevronButton = 32;

        // ER line 85: ExpanderChevronGlyphSize.
        public const float ChevronGlyph = 12;

        // ER line 86: ExpanderContentPadding.
        public const float ContentPadding = 16;

        // EX line 26: ControlCornerRadius, the expander's and the chevron button's (ER line 280).
        public const float Radius = 4;

        // ER lines 14 and 62: ExpanderHeaderBorderThickness, 1, and 2 in high contrast; ER line 72: ExpanderChevronBorderThickness,
        // 2 in high contrast and none otherwise.
        public const float HighContrastBorder = 2;
    }

    // One expander header's look: the frame of the header and the chevron's button inside the primitive's button, the button's
    // fill, border, corners, and text color, and the chevron's turn. The chevron button's fill and border are drawn by the header's
    // draw function where the button lies, so that they follow the header's hover and press (ER lines 122 to 165). The colors are
    // read from looks made once for each theme, which allocates nothing.
    private sealed class ExpanderDress
    {
        private readonly Element _button;
        private readonly Element _frame;
        private readonly Element _chevronBox;
        private readonly Element _chevron;
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private FluentTheme? _theme;
        private bool _flip;
        private float _laidBorder = -1;

        public ExpanderDress(IReadOnlySignal<FluentTheme> theme, DisclosureParts parts, bool up)
        {
            _button = parts.Button;

            // ChevronDown12Regular and ChevronUp12Regular for WinUI's E70D and E70E (ER lines 82 to 85 and 284; the up style's
            // line 490).
            _chevron = Primitive.Icon(up ? FluentIcons.ChevronUp12Regular : FluentIcons.ChevronDown12Regular, ExpanderSizes.ChevronGlyph);
            _chevronBox = Row(_chevron)
                .Width(ExpanderSizes.ChevronButton)
                .Height(ExpanderSizes.ChevronButton)
                .Margin(ExpanderSizes.ChevronBefore, 0, ExpanderSizes.ChevronAfter, 0)
                .AlignItems(AlignItems.Center)
                .JustifyContent(JustifyContent.Center)
                .HitTestVisible(false);
            _frame = Row(parts.Header, _chevronBox).AlignItems(AlignItems.Center).JustifyContent(JustifyContent.SpaceBetween);
            _ = _button.Padding(ExpanderSizes.HeaderPadding, 0, 0, 0);

            // The chevron turns half a turn as the content's height goes from closed to open (the owner's decision of row B3's
            // question 5), about its center.
            Element chevron = _chevron;
            parts.Moved = factor => chevron.Transform(Matrix3x2.CreateRotation(factor * MathF.PI));
            _one = Draw;
            _other = DrawAgain;
            _ = _button.Draw(_one);
            IReadOnlySignal<bool> open = parts.IsOpen;
            _ = Effect.Create(() => Apply(theme.Get(), open.Get(), up));
        }

        // The frame the primitive puts inside its button.
        public Element Frame => _frame;

        private void Apply(FluentTheme theme, bool open, bool up)
        {
            ExpanderLooks looks = ExpanderLooks.Of(theme);
            bool themeChanged = !ReferenceEquals(theme, _theme);
            _theme = theme;
            float r = ExpanderSizes.Radius;

            // While the content is open, the header's two corners on its side are square (EX lines 33 to 35 and 62 to 64).
            CornerRadii corners =
                !open ? new CornerRadii(r)
                : up ? new CornerRadii(0, 0, r, r)
                : new CornerRadii(r, r, 0, 0);
            _ = _button
                .Background(looks.HeaderFill)
                .Border(looks.HeaderBorderWidth, looks.HeaderBorder)
                .Foreground(looks.HeaderText)
                .CornerRadius(corners)
                .Hovered(looks.Hovered)
                .Pressed(looks.Pressed)
                .Disabled(looks.Disabled)
                .FocusVisible(looks.Focus);

            // The header is at least 48 high with its border (ER line 77); the frame centers the header and the chevron in it.
            if (_laidBorder != looks.HeaderBorderWidth)
            {
                _laidBorder = looks.HeaderBorderWidth;
                _ = _frame.MinHeight(ExpanderSizes.MinHeight - (2 * looks.HeaderBorderWidth));
            }

            if (themeChanged)
            {
                _flip = !_flip;
                _ = _button.Draw(_flip ? _other : _one);
            }
        }

        private void Draw(DrawingContext context, Rect box) => DrawChevronButton(context, box);

        private void DrawAgain(DrawingContext context, Rect box) => DrawChevronButton(context, box);

        // The chevron's button: its fill and border for the header's state (ER lines 15 to 24 and 63 to 72), where its box lies.
        private void DrawChevronButton(DrawingContext context, Rect box)
        {
            if (
                _theme is not { } theme
                || !Primitive.TryLaidOutBox(_frame, out Rect frame)
                || !Primitive.TryLaidOutBox(_chevronBox, out Rect chevron)
            )
            {
                return;
            }

            ExpanderLooks looks = ExpanderLooks.Of(theme);
            PartStates states = Primitive.StatesOf(_button);
            bool disabled = (states & PartStates.Disabled) != 0;
            bool pressed = !disabled && (states & PartStates.Pressed) != 0;
            bool hovered = !disabled && !pressed && (states & PartStates.Hovered) != 0;
            Color fill =
                pressed ? looks.ChevronFillPressed
                : hovered ? looks.ChevronFillHovered
                : looks.ChevronFill;
            Color edge =
                disabled ? looks.ChevronBorderDisabled
                : pressed || hovered ? looks.ChevronBorderActive
                : looks.ChevronBorder;
            Border? border = looks.ChevronBorderWidth > 0 ? new Border(new BorderWidths(looks.ChevronBorderWidth), edge) : null;
            if (fill.A == 0 && border is null)
            {
                return;
            }

            context.FillRect(
                box.X + frame.X + chevron.X,
                box.Y + frame.Y + chevron.Y,
                chevron.Width,
                chevron.Height,
                fill,
                new CornerRadii(ExpanderSizes.Radius),
                border
            );
        }
    }

    // The colors of an expander (design §13.1, "Expander の色"): WinUI's resources (ER lines 5 to 26) through the table of
    // question 10 (CardBackgroundFillColorDefault is colorNeutralCardBackground, CardBackgroundFillColorSecondary
    // colorNeutralBackground2, CardStrokeColorDefault colorNeutralStroke2, TextFillColorPrimary colorNeutralForeground1,
    // TextFillColorDisabled colorNeutralForegroundDisabled, and SubtleFillColorTransparent, Secondary, and Tertiary
    // colorSubtleBackground, Hover, and Pressed). In high contrast, WinUI's system colors (ER lines 53 to 74) read from the tokens
    // that hold the OS's colors (ButtonFace is colorBrandBackground, ButtonText colorNeutralForegroundOnBrand, Highlight
    // colorBrandBackgroundHover, Window colorNeutralBackground1, WindowText colorNeutralForeground1, and GrayText
    // colorNeutralForegroundDisabled; FluentColors.HighContrast). They are made once for each theme.
    private sealed class ExpanderLooks
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FluentTheme, ExpanderLooks> _made = new();

        private ExpanderLooks(FluentTheme theme)
        {
            FluentColors c = theme.Colors;
            Focus = new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) };
            if (theme.Variant == ThemeVariant.HighContrast)
            {
                Color buttonFace = c.ColorBrandBackground;
                Color buttonText = c.ColorNeutralForegroundOnBrand;
                Color highlight = c.ColorBrandBackgroundHover;
                Color grayText = c.ColorNeutralForegroundDisabled;
                HeaderFill = buttonFace;
                HeaderText = buttonText;
                HeaderBorder = buttonText;
                HeaderBorderWidth = ExpanderSizes.HighContrastBorder;
                Hovered = new PaintStyle { Foreground = highlight, BorderPaint = highlight };
                Pressed = Hovered;
                Disabled = new PaintStyle { Foreground = grayText, BorderPaint = grayText };
                ChevronFill = buttonFace;
                ChevronFillHovered = c.ColorTransparentBackground;
                ChevronFillPressed = c.ColorTransparentBackground;
                ChevronBorder = buttonText;
                ChevronBorderActive = highlight;
                ChevronBorderDisabled = grayText;
                ChevronBorderWidth = ExpanderSizes.HighContrastBorder;
                ContentFill = c.ColorNeutralBackground1;
                ContentBorder = c.ColorNeutralForeground1;
                return;
            }

            HeaderFill = c.ColorNeutralCardBackground;
            HeaderText = c.ColorNeutralForeground1;
            HeaderBorder = c.ColorNeutralStroke2;
            HeaderBorderWidth = theme.Sizes.StrokeWidths.StrokeWidthThin;

            // The header's text and border do not change while hovered or pressed (ER lines 7 to 13); the looks are there so that
            // a change of the state draws the chevron's button again.
            Hovered = new PaintStyle { Foreground = HeaderText, BorderPaint = HeaderBorder };
            Pressed = Hovered;
            Disabled = new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled, BorderPaint = HeaderBorder };
            ChevronFill = c.ColorSubtleBackground;
            ChevronFillHovered = c.ColorSubtleBackgroundHover;
            ChevronFillPressed = c.ColorSubtleBackgroundPressed;
            ChevronBorder = c.ColorTransparentStroke;
            ChevronBorderActive = c.ColorTransparentStroke;
            ChevronBorderDisabled = c.ColorTransparentStroke;
            ContentFill = c.ColorNeutralBackground2;
            ContentBorder = c.ColorNeutralStroke2;
        }

        public Color HeaderFill { get; }

        public Color HeaderText { get; }

        public Color HeaderBorder { get; }

        public float HeaderBorderWidth { get; }

        public PaintStyle Hovered { get; }

        public PaintStyle Pressed { get; }

        public PaintStyle Disabled { get; }

        public PaintStyle Focus { get; }

        public Color ChevronFill { get; }

        public Color ChevronFillHovered { get; }

        public Color ChevronFillPressed { get; }

        public Color ChevronBorder { get; }

        public Color ChevronBorderActive { get; }

        public Color ChevronBorderDisabled { get; }

        public float ChevronBorderWidth { get; }

        public Color ContentFill { get; }

        public Color ContentBorder { get; }

        public static ExpanderLooks Of(FluentTheme theme)
        {
            if (!_made.TryGetValue(theme, out ExpanderLooks? made))
            {
                made = new ExpanderLooks(theme);
                _made.AddOrUpdate(theme, made);
            }

            return made;
        }
    }
}
