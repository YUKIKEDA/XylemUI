using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent pips pager (design §13.1, "The navigation group", "Theme"; the owner's answers in Issue #1258, comment 7950336670). C is
// Fluent v9's react-carousel/library/src/components/CarouselNavButton/useCarouselNavButtonStyles.styles.ts at microsoft/fluentui
// f9720c35, and P is WinUI's controls/dev/PipsPager/PipsPager_themeresources.xaml at microsoft-ui-xaml 3f2cbed9, whose buttons
// before and after the pips Fluent v9 has not.
public static partial class Fluent
{
    // C's dot, its selected dot, and the button around both (lines 20 to 21, 66, and 75).
    private const float PipDot = 8;
    private const float PipWide = 16;
    private const float PipBox = 24;

    // The glyph of the buttons before and after, and its scale while pressed. P draws Segoe's EDDB and EDDC at 8 (lines 102 to 106), a
    // caret 8 across and 6 deep; Fluent's Caret Filled 16 at 16 is the same caret, 8.1 by 6.0, while its Filled 12 at 8 was 4.0 by 2.7.
    private const float PipArrow = 16;
    private const float PipArrowPressed = 0.875f;

    /// <summary>
    /// Makes a pips pager (<see cref="Primitive.PipsPager(IReadOnlySignal{int}, Signal{int}, Func{PipLook, Element}, PipsPagerOptions?)"/>) drawn as Fluent v9's <c>CarouselNav</c> (design §13.1, "The navigation
    /// group", "Theme"): each page is a dot of 8 in a button of 24, in the text's color at 60 %, 75 % while hovered, and 100 % while
    /// pressed; the selected page's is 16 wide and at 100 %. The buttons before and after the pips, which Fluent v9 has not, take
    /// WinUI's size, 24 with a caret 8 across and 6 deep that shrinks while pressed, in the pips' colors.
    /// </summary>
    /// <param name="count">The number of pages; a number below 0 counts as 0.</param>
    /// <param name="selected">The selected page, from 0, written both ways.</param>
    /// <param name="options">The direction, how many pips show, and the buttons; Fluent's arrows where their icons are
    /// <see langword="null"/>.</param>
    /// <param name="appearance">The color of the selected page's pip.</param>
    /// <returns>The pager.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="count"/> or <paramref name="selected"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="appearance"/>, or a value of <paramref name="options"/>, is not a
    /// value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element PipsPager(
        IReadOnlySignal<int> count,
        Signal<int> selected,
        PipsPagerOptions? options = null,
        PipsPagerAppearance appearance = PipsPagerAppearance.Neutral
    )
    {
        if (appearance > PipsPagerAppearance.Brand)
        {
            throw new ArgumentOutOfRangeException(nameof(appearance), appearance, "The appearance is not a value of PipsPagerAppearance.");
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        PipsPagerOptions given = options ?? new PipsPagerOptions();
        bool vertical = given.Orientation == SemanticsOrientation.Vertical;
        (IconGlyph back, IconGlyph on) = vertical
            ? (FluentIcons.CaretUp16Filled, FluentIcons.CaretDown16Filled)
            : (FluentIcons.CaretLeft16Filled, FluentIcons.CaretRight16Filled);
        return Primitive.PipsPager(
            count,
            selected,
            look => Pip(theme, look, vertical, appearance == PipsPagerAppearance.Brand),
            given with
            {
                PreviousIcon = given.PreviousIcon ?? (() => Primitive.Icon(back, PipArrow)),
                NextIcon = given.NextIcon ?? (() => Primitive.Icon(on, PipArrow)),
            },
            (button, icon) => DressPipArrow(theme, button, icon)
        );
    }

    // A pip: a dot in the middle of a button of 24, which grows along the row while its page is selected, so that no other pip moves.
    private static Element Pip(IReadOnlySignal<FluentTheme> theme, PipLook look, bool vertical, bool brand)
    {
        var group = new StateGroup();
        Element dot = Elements.Box().Width(PipDot).Height(PipDot).CornerRadius(PipDot / 2).HitTestVisible(false);
        Element pip = Centered(dot).Width(PipBox).Height(PipBox).StateGroup(group);
        IReadOnlySignal<bool> selected = look.IsSelected;
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            bool on = selected.Get();
            float along = on ? PipWide : PipDot;
            _ = vertical ? dot.Height(along) : dot.Width(along);
            PipLooks looks = PipLooks.Of(t, on, on && brand);
            _ = dot.Background(looks.Dot)
                .Opacity(looks.Opacity)
                .GroupHovered(group, looks.DotHovered)
                .GroupPressed(group, looks.DotPressed)
                .Disabled(looks.DotDisabled);
            _ = pip.CornerRadius(t.Radii.BorderRadiusMedium)
                .Background(looks.Ground)
                .Hovered(looks.GroundHovered)
                .Pressed(looks.GroundHovered)
                .Disabled(looks.GroundDisabled)
                .FocusVisible(looks.Focus);
        });
        return pip;
    }

    // A button before or after the pips: P's 24 with its caret of 8 by 6, in the pips' colors. The border of 1, clear but in high contrast,
    // is P's.
    private static void DressPipArrow(IReadOnlySignal<FluentTheme> theme, Element button, Element icon)
    {
        var group = new StateGroup();
        _ = button.Width(PipBox).Height(PipBox).Padding(((PipBox - PipArrow) / 2) - 1).Border(1, default(Color)).StateGroup(group);
        _ = icon.HitTestVisible(false);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            PipLooks looks = PipLooks.Of(t, on: false, brand: false);
            _ = icon.Foreground(looks.Arrow)
                .Opacity(looks.Opacity)
                .GroupHovered(group, looks.ArrowHovered)
                .GroupPressed(group, looks.ArrowPressed)
                .Disabled(looks.ArrowDisabled);
            _ = button.CornerRadius(t.Radii.BorderRadiusMedium).Hovered(looks.ArrowBorder).Pressed(looks.ArrowBorder).FocusVisible(looks.Focus);
        });
    }

    /// <summary>
    /// The colors of a pip and of the arrows beside the pips, made once for each theme so that a change of the selection or of the
    /// theme allocates nothing (C lines 33 to 103). In high contrast they are P's: a pip selected, hovered, or pressed is
    /// HighlightText on Highlight, the others ButtonText on ButtonFace, and an arrow hovered or pressed is Highlight in a border of
    /// it (the owner's answer in Issue #1258). Highlight is colorBrandBackgroundHover, HighlightText colorNeutralForeground1Hover,
    /// ButtonFace colorBrandBackground, and ButtonText colorNeutralForegroundOnBrand, as <see cref="DocumentTabLooks"/> reads them.
    /// </summary>
    private sealed class PipLooks
    {
        private static readonly ConditionalWeakTable<FluentTheme, PipLooks[]> Made = new();

        private PipLooks(FluentTheme t, bool on, bool brand)
        {
            FluentColors c = t.Colors;
            Matrix3x2 shrunk = Matrix3x2.CreateScale(PipArrowPressed);
            Focus = new PaintStyle { InnerRing = ButtonLooks.FocusRing(t, t.Sizes.StrokeWidths.StrokeWidthThick) };
            Arrow = c.ColorNeutralForeground1;
            DotDisabled = new PaintStyle { Background = c.ColorNeutralForegroundDisabled, Opacity = 1 };
            ArrowDisabled = new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled, Opacity = 1 };
            if (t.Variant == ThemeVariant.HighContrast)
            {
                Color highlight = c.ColorBrandBackgroundHover;
                Color text = c.ColorNeutralForeground1Hover;
                Color face = c.ColorBrandBackground;
                Opacity = 1;
                Dot = on ? text : c.ColorNeutralForegroundOnBrand;
                DotHovered = DotPressed = new PaintStyle { Background = text };
                Ground = on ? highlight : face;
                GroundHovered = new PaintStyle { Background = highlight };
                GroundDisabled = new PaintStyle { Background = face };
                ArrowHovered = new PaintStyle { Foreground = highlight };
                ArrowPressed = new PaintStyle { Foreground = highlight, Transform = shrunk };
                ArrowBorder = new PaintStyle { BorderPaint = highlight };
                return;
            }

            Opacity = on ? 1 : 0.6f;
            Dot = brand ? c.ColorCompoundBrandBackground : c.ColorNeutralForeground1;
            DotHovered = brand ? new PaintStyle { Background = c.ColorCompoundBrandBackgroundHover } : new PaintStyle { Opacity = 0.75f };
            DotPressed = brand ? new PaintStyle { Background = c.ColorCompoundBrandBackgroundPressed } : new PaintStyle { Opacity = on ? 0.65f : 1 };
            ArrowHovered = new PaintStyle { Opacity = 0.75f };
            ArrowPressed = new PaintStyle { Opacity = 1, Transform = shrunk };
        }

        /// <summary>Gets the opacity of the dot and of an arrow at rest.</summary>
        public float Opacity { get; }

        /// <summary>Gets the button's ground at rest.</summary>
        public Color Ground { get; }

        /// <summary>Gets the button's look while hovered or pressed.</summary>
        public PaintStyle GroundHovered { get; }

        /// <summary>Gets the button's look while disabled.</summary>
        public PaintStyle GroundDisabled { get; }

        /// <summary>Gets the look of a button while the keyboard's focus is on it.</summary>
        public PaintStyle Focus { get; }

        /// <summary>Gets the dot's color.</summary>
        public Color Dot { get; }

        /// <summary>Gets the dot's look while its button is hovered.</summary>
        public PaintStyle DotHovered { get; }

        /// <summary>Gets the dot's look while its button is pressed.</summary>
        public PaintStyle DotPressed { get; }

        /// <summary>Gets the dot's look while its button is disabled.</summary>
        public PaintStyle DotDisabled { get; }

        /// <summary>Gets the arrow's color.</summary>
        public Color Arrow { get; }

        /// <summary>Gets the arrow's look while its button is hovered.</summary>
        public PaintStyle ArrowHovered { get; }

        /// <summary>Gets the arrow's look while its button is pressed.</summary>
        public PaintStyle ArrowPressed { get; }

        /// <summary>Gets the arrow's look while its button is disabled.</summary>
        public PaintStyle ArrowDisabled { get; }

        /// <summary>Gets the look of an arrow's button while hovered or pressed.</summary>
        public PaintStyle ArrowBorder { get; }

        /// <summary>
        /// Returns the colors in a theme: the ones made the first time they were asked for.
        /// </summary>
        /// <param name="theme">The theme.</param>
        /// <param name="on">Whether the pip's page is selected.</param>
        /// <param name="brand">Whether the dot takes the brand's color.</param>
        /// <returns>The colors.</returns>
        public static PipLooks Of(FluentTheme theme, bool on, bool brand)
        {
            if (!Made.TryGetValue(theme, out PipLooks[]? made))
            {
                made = [new(theme, on: false, brand: false), new(theme, on: true, brand: false), new(theme, on: true, brand: true)];
                Made.AddOrUpdate(theme, made);
            }

            int index = on ? 1 : 0;
            return made[brand ? 2 : index];
        }
    }
}
