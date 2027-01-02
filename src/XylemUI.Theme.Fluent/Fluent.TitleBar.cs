using System.Runtime.CompilerServices;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent title bar.
public static partial class Fluent
{
    // The bar's heights and the buttons' width in logical pixels (design §13.2, "タイトルバーの見た目", decided in PR #1012's
    // question 19 and in Issue #995): the spike's 32, WinUI's expanded 48 (TitleBar_themeresources.xaml line 78), and the spike's 46,
    // which the density does not change.
    private const float TitleBarCompactHeight = 32;
    private const float TitleBarExpandedHeight = 48;
    private const float TitleBarButtonWidth = 46;

    // The size the buttons' glyphs are drawn at: the 16 px glyphs of the four, so that their strokes match.
    private const float TitleBarGlyphSize = 10;

    /// <summary>
    /// Makes the title bar of a window whose tree draws its own (<see cref="Primitive.TitleBar"/>), drawn as Fluent's: a row 32 high,
    /// or 48 with <see cref="TitleBarHeight.Expanded"/> in <see cref="TitleBarStyle.Height"/>, across its parent that holds the
    /// content on the left, in the theme's <see cref="FluentTypography.Caption1"/> where the content sets no text style of its own,
    /// and the minimize, maximize, and close buttons (<see cref="Primitive.TitleBarButton"/>), 46 wide and as high as the bar, on the
    /// right; in a narrow window the content is clipped at the buttons' left edge and the buttons stay. The maximize button shows
    /// the restore glyph while the window is maximized, and takes the theme's disabled foreground while it is
    /// disabled (<see cref="WindowControls.CanMaximize"/>). The title and the glyphs take the theme's foreground, and its disabled
    /// foreground while the window is inactive; the bar paints no background, so the root box or Mica shows behind it. In a window
    /// with the OS's title bar the buttons take no room and the OS's show.
    /// </summary>
    /// <param name="content">The title and the app's parts: a node of the current tree with no parent.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <returns>The title bar.</returns>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; the window provides no <see cref="WindowControls"/>
    /// here; or no window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element TitleBar(Element content, TitleBarStyle? style = null)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        WindowControls controls = WindowControls.Current.Use();

        // The content box takes the width the buttons leave: it asks for the whole row and shrinks, while each button keeps its width.
        // Its minimum width is 0, below its content's smallest width, so the buttons stay in a narrow window, and it clips what
        // overflows sideways (design §13.2, "大きさ"; GPUI's title bar, whose content is overflow_x_hidden and w_full, keeps its window
        // controls in the same way). It clips only across: a Hidden axis would make it a scroll container, which clips both axes and
        // would cut a focus ring or a shadow that reaches above or below the bar.
        Element title = Elements
            .Row(content)
            .AlignItems(AlignItems.Center)
            .WidthFraction(1)
            .MinWidth(0)
            .HeightFraction(1)
            .Overflow(Overflow.Clip, Overflow.Visible);

        // The content's text is cut with an ellipsis at its end where the bar is too narrow for it (design §13.2, "題を切ること",
        // decided in Issue #1105; WinUI's TitleBar trims its title and subtitle with CharacterEllipsis, TitleBar.xaml lines 241 and
        // 256): the text inherits it from the content's box, so the content's own TextTrimming wins, and a text field keeps None.
        // No tooltip shows the whole text; the accessibility tree reads it.
        _ = title.TextTrimming(TextTrimming.End);
        Element minimize = TitleBarButton(WindowControlArea.Minimize, Primitive.Icon(FluentIcons.Subtract16Regular, TitleBarGlyphSize));
        Element maximize = TitleBarButton(
            WindowControlArea.Maximize,
            Elements.Show(
                controls.IsMaximized,
                static () => Primitive.Icon(FluentIcons.SquareMultiple16Regular, TitleBarGlyphSize),
                static () => Primitive.Icon(FluentIcons.Maximize16Regular, TitleBarGlyphSize)
            )
        );
        Element close = TitleBarButton(WindowControlArea.Close, Primitive.Icon(FluentIcons.Dismiss16Regular, TitleBarGlyphSize));
        float height = style?.Height == TitleBarHeight.Expanded ? TitleBarExpandedHeight : TitleBarCompactHeight;
        Element row = Elements.Row(title, minimize, maximize, close).WidthFraction(1).Height(height);
        Element bar = Primitive.TitleBar(row);
        if (style?.Background is { } background)
        {
            _ = bar.Background(background);
        }

        _ = Effect.Create(() =>
        {
            FluentTheme current = theme.Get();
            TitleBarLooks looks = TitleBarLooks.Of(current);
            FluentTextStyle text = current.Typography.Caption1;
            _ = title.FontWeight(text.Weight).FontSize(text.FontSize).LineHeight(text.LineHeight);
            bool active = controls.IsActive.Get();
            _ = bar.Foreground(
                active
                    ? style?.Foreground ?? current.Colors.ColorNeutralForeground1
                    : style?.InactiveForeground ?? current.Colors.ColorNeutralForegroundDisabled
            );
            _ = minimize.Hovered(style?.ButtonHovered ?? looks.Hovered).Pressed(style?.ButtonPressed ?? looks.Pressed);
            _ = maximize.Hovered(style?.ButtonHovered ?? looks.Hovered).Pressed(style?.ButtonPressed ?? looks.Pressed).Disabled(looks.Disabled);
            _ = close.Hovered(style?.CloseHovered ?? looks.CloseHovered).Pressed(style?.ClosePressed ?? looks.ClosePressed);
        });
        return bar;
    }

    // One button of the bar: the glyph in the middle of a box 46 wide that does not shrink below it, as high as the bar.
    private static Element TitleBarButton(WindowControlArea area, Element glyph)
    {
        Element centered = Elements.Row(glyph).JustifyContent(JustifyContent.Center).AlignItems(AlignItems.Center).WidthFraction(1).HeightFraction(1);
        return Primitive.TitleBarButton(area, centered).Width(TitleBarButtonWidth).MinWidth(TitleBarButtonWidth).HeightFraction(1);
    }

    // The buttons' hovered and pressed looks (design §13.2, "タイトルバーの見た目", decided in PR #1012's question 19): the minimize and
    // maximize buttons lay colorSubtleBackgroundHover and Pressed with the glyph in colorNeutralForeground1Hover and Pressed; the close
    // button lays colorStatusDangerBackground3Hover and Pressed with the glyph in colorNeutralForegroundOnBrand. In high contrast every
    // background is Highlight, and the close glyph, whose token is ButtonText there, takes HighlightText, the color of
    // colorNeutralForeground1Hover and Pressed in that theme. The looks are made once for each theme, so that a bar's effect
    // allocates nothing when the theme or the window's activation changes.
    private sealed class TitleBarLooks(PaintStyle hovered, PaintStyle pressed, PaintStyle disabled, PaintStyle closeHovered, PaintStyle closePressed)
    {
        private static readonly ConditionalWeakTable<FluentTheme, TitleBarLooks> _made = new();

        public PaintStyle Hovered => hovered;

        public PaintStyle Pressed => pressed;

        public PaintStyle Disabled => disabled;

        public PaintStyle CloseHovered => closeHovered;

        public PaintStyle ClosePressed => closePressed;

        public static TitleBarLooks Of(FluentTheme theme)
        {
            if (!_made.TryGetValue(theme, out TitleBarLooks? looks))
            {
                looks = Make(theme.Colors, theme.Variant == ThemeVariant.HighContrast);
                _made.AddOrUpdate(theme, looks);
            }

            return looks;
        }

        private static TitleBarLooks Make(FluentColors c, bool highContrast) =>
            new(
                new PaintStyle { Background = c.ColorSubtleBackgroundHover, Foreground = c.ColorNeutralForeground1Hover },
                new PaintStyle { Background = c.ColorSubtleBackgroundPressed, Foreground = c.ColorNeutralForeground1Pressed },
                new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled },
                new PaintStyle
                {
                    Background = c.ColorStatusDangerBackground3Hover,
                    Foreground = highContrast ? c.ColorNeutralForeground1Hover : c.ColorNeutralForegroundOnBrand,
                },
                new PaintStyle
                {
                    Background = c.ColorStatusDangerBackground3Pressed,
                    Foreground = highContrast ? c.ColorNeutralForeground1Pressed : c.ColorNeutralForegroundOnBrand,
                }
            );
    }
}
