using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent flip view of row B4's 13e (design §13.1, "FlipView の値"): WinUI's FlipView at microsoft-ui-xaml 3f2cbed9 in Fluent 2's
// tokens. FR is controls/dev/CommonStyles/FlipView_themeresources.xaml, CA controls/dev/CommonStyles/Common_themeresources_any.xaml,
// and AB controls/dev/Materials/Acrylic/AcrylicBrush_themeresources.xaml.
public static partial class Fluent
{
    /// <summary>
    /// Makes a flip view (<see cref="Primitive.FlipView{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Signal{TKey}, Func{IReadOnlySignal{T}, Element}, FlipViewOptions{T}?)"/>)
    /// drawn as WinUI's FlipView in Fluent's tokens: the box on <see cref="FluentColors.ColorNeutralBackground1"/> with the corners
    /// 4 and no border; the buttons 16 by 38 (38 by 16 in a vertical one), 1 in from the box's edges, with the corners 4, on the
    /// fallback color of WinUI's in-app acrylic, holding a caret of Fluent System Icons at 8 in <c>ControlStrongFillColorDefault</c>,
    /// <see cref="FluentColors.ColorNeutralForeground2"/> under the pointer and pressed, drawn at 0.875 of its size while pressed, and
    /// <c>ControlStrongFillColorDisabled</c> at the end with no page that way. In high contrast the box and the buttons are on
    /// ButtonFace, the buttons with a border of 1 in ButtonText and a ButtonText caret, Highlight with a HighlightText caret under
    /// the pointer and pressed, and a GrayText caret at the end. The box and the pages draw Fluent's focus ring inside them while the
    /// keyboard's focus is on them. A button the options give wins over the theme's.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, in the order of the pages.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="current">The key of the page shown.</param>
    /// <param name="page">Makes a page.</param>
    /// <param name="options">The flip view's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The flip view's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element FlipView<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> current,
        Func<IReadOnlySignal<T>, Element> page,
        FlipViewOptions<T>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(page);
        var look = new FlipLook(FluentTheme.UseForControl(), options?.Orientation == SemanticsOrientation.Vertical);
        return look.Dress(Primitive.FlipView(items, key, current, look.Pages(page), FlipLook.Options(options, look)));
    }

    /// <summary>
    /// Makes a flip view of the items of a list signal drawn as
    /// <see cref="FlipView{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Signal{TKey}, Func{IReadOnlySignal{T}, Element}, FlipViewOptions{T}?)"/>
    /// draws one.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, in the order of the pages.</param>
    /// <param name="current">The key of the page shown.</param>
    /// <param name="page">Makes a page.</param>
    /// <param name="options">The flip view's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The flip view's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element FlipView<T, TKey>(
        ListSignal<T, TKey> items,
        Signal<TKey> current,
        Func<IReadOnlySignal<T>, Element> page,
        FlipViewOptions<T>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(page);
        var look = new FlipLook(FluentTheme.UseForControl(), options?.Orientation == SemanticsOrientation.Vertical);
        return look.Dress(Primitive.FlipView(items, current, look.Pages(page), FlipLook.Options(options, look)));
    }

    // The Fluent look of one flip view: the box's ground and corners, and the buttons' content.
    private sealed class FlipLook(IReadOnlySignal<FluentTheme> theme, bool vertical)
    {
        // ControlCornerRadius (FR line 98).
        private const float Corner = 4;

        // The caret drawn as large as FlipViewButtonFontSize's 8 of Segoe (FR line 74), and FlipViewButtonScalePressed (FR line 75)
        // while pressed, about the caret's middle. Segoe's caret at 8 is 8 across and 6 deep; Fluent's Caret Filled 16 at 16 is the same caret, while its Filled 12 at 8 was half as large.
        private const float ArrowSize = 16;

        // The buttons' Margin of 1 (FR lines 300 to 303), and their size along and across the orientation (FR lines 300 to 303).
        private const float ButtonMargin = 1;
        private const float ButtonThin = 16;
        private const float ButtonLong = 38;

        // The mark the caret reads its button's hover and press from: one for every flip view's buttons.
        private static readonly StateGroup ButtonGroup = new();

        public static FlipViewOptions<T> Options<T>(FlipViewOptions<T>? options, FlipLook look)
        {
            FlipViewOptions<T> given = options ?? new FlipViewOptions<T>();
            return given with { Button = given.Button ?? look.Button };
        }

        // The box (FR lines 79 and 98): no border, the corners 4, on FlipViewBackground (FR lines 6, 29, and 52), with the focus ring
        // inside it (FR line 90).
        public Element Dress(Element box)
        {
            _ = box.CornerRadius(Corner);
            _ = Effect.Create(() =>
            {
                FlipLooks looks = FlipLooks.Of(theme.Get());
                _ = box.Background(looks.Box).FocusVisible(looks.Focus);
            });
            return box;
        }

        // The pages the app makes, each with the focus ring inside it (FI line 20), on the node the app's function returns.
        public Func<IReadOnlySignal<T>, Element> Pages<T>(Func<IReadOnlySignal<T>, Element> page) =>
            item =>
            {
                Element made = page(item);
                _ = Effect.Create(() =>
                {
                    FlipLooks looks = FlipLooks.Of(theme.Get());
                    _ = made.FocusVisible(looks.Focus);
                });
                return made;
            };

        // A button's content: the face, 1 in from the button's edges, holding the caret in its middle. The carets point the way the
        // button pages (U+EDDA, U+EDD9, U+EDDC, and U+EDDB of Segoe Fluent Icons, FR lines 145, 193, 241, and 289). The caret is a
        // text leaf, whose own color would win over the colors of its states (design §5.0, "The color of text"; Issue #1658), so a
        // box around it holds the colors and the scale, and passes the color down.
        private Element Button(FlipButtonLook button)
        {
            bool back = button.Direction == ScrollDirection.Backward;
            IconGlyph glyph =
                vertical ? (back ? FluentIcons.CaretUp16Filled : FluentIcons.CaretDown16Filled)
                : back ? FluentIcons.CaretLeft16Filled
                : FluentIcons.CaretRight16Filled;
            Element arrow = Elements.Box(Primitive.Icon(glyph, ArrowSize));
            Element face = Elements
                .Row(arrow)
                .Width(vertical ? ButtonLong : ButtonThin)
                .Height(vertical ? ButtonThin : ButtonLong)
                .CornerRadius(Corner)
                .JustifyContent(JustifyContent.Center)
                .AlignItems(AlignItems.Center)
                .StateGroup(ButtonGroup);
            _ = Effect.Create(() =>
            {
                FlipLooks looks = FlipLooks.Of(theme.Get());
                _ = face.Background(looks.Face).Border(looks.FaceBorder, looks.FaceBorderPaint).Hovered(looks.FaceActive).Pressed(looks.FaceActive);
                _ = arrow
                    .Foreground(looks.Arrow)
                    .GroupHovered(ButtonGroup, looks.ArrowHovered)
                    .GroupPressed(ButtonGroup, looks.ArrowPressed)
                    .Disabled(looks.ArrowDisabled);
            });
            return Elements.Box(face).Padding(ButtonMargin);
        }
    }

    // The colors of a flip view for each theme, made once for each theme. Light and dark: the box SolidBackgroundFillColorBase as
    // colorNeutralBackground1 (design §13.1, "WinUI から写す部品の色"); the buttons AcrylicInAppFillColorDefaultBrush in every state
    // (FR lines 7 to 9 and 53 to 55) by its fallback color, #F9F9F9 light and #2C2C2C dark (AB lines 96 and 44), as in-app acrylic
    // waits for v1.x (design §13.2), with no border (FR lines 5 and 51); the carets ControlStrongFillColorDefault, #72000000 light and
    // #8BFFFFFF dark (CA lines 232 and 22), TextFillColorSecondary as colorNeutralForeground2 under the pointer and pressed (FR lines
    // 10 to 12 and 56 to 58), and ControlStrongFillColorDisabled, #51000000 light and #3FFFFFFF dark (CA lines 233 and 23), at the end.
    // High contrast (FR lines 27 to 48): the box and the buttons ButtonFace, the buttons' border of 1 ButtonText; under the pointer
    // and pressed, Highlight with the border kept; the carets ButtonText, HighlightText under the pointer and pressed, and GrayText
    // at the end; as the high-contrast tokens carry them (FluentTokens.g.cs).
    private sealed class FlipLooks
    {
        private static readonly ConditionalWeakTable<FluentTheme, FlipLooks> Made = new();

        // FlipViewButtonScalePressed (FR line 75).
        private static readonly Matrix3x2 PressedScale = Matrix3x2.CreateScale(0.875f);

        private FlipLooks(FluentTheme theme)
        {
            FluentColors c = theme.Colors;
            Focus = new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) };
            Color hovered;
            switch (theme.Variant)
            {
                case ThemeVariant.HighContrast:
                    Box = Face = c.ColorBrandBackground;
                    FaceBorder = 1;
                    FaceBorderPaint = c.ColorNeutralForegroundOnBrand;
                    FaceActive = new PaintStyle { Background = c.ColorBrandBackgroundHover };
                    Arrow = c.ColorNeutralForegroundOnBrand;
                    hovered = c.ColorNeutralForeground2Hover;
                    ArrowDisabled = new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled };
                    break;
                case ThemeVariant.Dark:
                    Box = c.ColorNeutralBackground1;
                    Face = Color.FromRgb(0x2C2C2C);
                    Arrow = new Color(0xFF, 0xFF, 0xFF, 0x8B);
                    hovered = c.ColorNeutralForeground2;
                    ArrowDisabled = new PaintStyle { Foreground = new Color(0xFF, 0xFF, 0xFF, 0x3F) };
                    break;
                default:
                    Box = c.ColorNeutralBackground1;
                    Face = Color.FromRgb(0xF9F9F9);
                    Arrow = new Color(0, 0, 0, 0x72);
                    hovered = c.ColorNeutralForeground2;
                    ArrowDisabled = new PaintStyle { Foreground = new Color(0, 0, 0, 0x51) };
                    break;
            }

            ArrowHovered = new PaintStyle { Foreground = hovered };
            ArrowPressed = new PaintStyle { Foreground = hovered, Transform = PressedScale };
        }

        public Color Box { get; }

        // Fluent's focus ring inside the box and the pages, as the lists' rows draw it.
        public PaintStyle Focus { get; }

        public Color Face { get; }

        public float FaceBorder { get; }

        public Color FaceBorderPaint { get; }

        // The face's look under the pointer and pressed: empty where it does not change.
        public PaintStyle FaceActive { get; }

        public Color Arrow { get; }

        public PaintStyle ArrowHovered { get; }

        public PaintStyle ArrowPressed { get; }

        public PaintStyle ArrowDisabled { get; }

        public static FlipLooks Of(FluentTheme theme)
        {
            if (!Made.TryGetValue(theme, out FlipLooks? made))
            {
                made = new FlipLooks(theme);
                Made.AddOrUpdate(theme, made);
            }

            return made;
        }
    }
}
