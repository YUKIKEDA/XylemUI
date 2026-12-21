using System.Runtime.CompilerServices;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The colors a Fluent button takes from a theme, made once for each theme and appearance (design §13.2, "setter"), so that a
/// button's effect allocates nothing when the theme changes. The values are those of Fluent v9 (microsoft/fluentui 1f59fc2), read
/// through the theme's tokens: <c>useButtonStyles.styles.ts</c> for the base (lines 40 to 101), the appearances (lines 137 to 288),
/// the focus indicator (lines 105 to 114), and the disabled looks (lines 322 to 430); <c>useToggleButtonStyles.styles.ts</c> for the
/// checked looks; <c>useMenuButtonStyles.styles.ts</c> for the open (expanded) looks; and <c>useSplitButtonStyles.styles.ts</c> for the
/// primary split button's divider. In high contrast, the button's forced-colors overrides take the OS's colors (design §13.1,
/// "ハイコントラストの上書き", question 20).
/// </summary>
internal sealed class ButtonLooks
{
    // The looks made for a theme: one for each appearance, then the hyperlink button's. The theme is a weak key, so that the entry
    // goes with it.
    private static readonly ConditionalWeakTable<FluentTheme, ButtonLooks[]> _made = new();

    private ButtonLooks(FluentTheme theme, ButtonAppearance? appearance)
    {
        FluentColors c = theme.Colors;
        Paint transparentStroke = c.ColorTransparentStroke;
        Radius = theme.Radii.BorderRadiusMedium;
        Disabled = new PaintStyle
        {
            Background = c.ColorNeutralBackgroundDisabled,
            BorderPaint = c.ColorNeutralStrokeDisabled,
            Foreground = c.ColorNeutralForegroundDisabled,
        };

        // Fluent's focus indicator (lines 105 to 114): the border's color and a ring of the thin stroke inside it in the same color.
        // The transparent outline of 2 outside it is not drawn (design §13.1, question 19).
        FocusVisible = new PaintStyle { BorderPaint = c.ColorStrokeFocus2, InnerRing = FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThin) };

        // The base's hover and press, which the outline button keeps for its border and its text.
        var baseHovered = new PaintStyle
        {
            Background = c.ColorNeutralBackground1Hover,
            BorderPaint = c.ColorNeutralStroke1Hover,
            Foreground = c.ColorNeutralForeground1Hover,
        };
        var basePressed = new PaintStyle
        {
            Background = c.ColorNeutralBackground1Pressed,
            BorderPaint = c.ColorNeutralStroke1Pressed,
            Foreground = c.ColorNeutralForeground1Pressed,
        };
        Divider = null;
        switch (appearance)
        {
            case ButtonAppearance.Primary:
                (Background, Border, Foreground) = (c.ColorBrandBackground, transparentStroke, c.ColorNeutralForegroundOnBrand);
                Hovered = new PaintStyle
                {
                    Background = c.ColorBrandBackgroundHover,
                    BorderPaint = transparentStroke,
                    Foreground = c.ColorNeutralForegroundOnBrand,
                };
                Pressed = new PaintStyle
                {
                    Background = c.ColorBrandBackgroundPressed,
                    BorderPaint = transparentStroke,
                    Foreground = c.ColorNeutralForegroundOnBrand,
                };
                Checked = new PaintStyle
                {
                    Background = c.ColorBrandBackgroundSelected,
                    BorderPaint = transparentStroke,
                    Foreground = c.ColorNeutralForegroundOnBrand,
                };
                Open = new PaintStyle { Background = c.ColorBrandBackgroundSelected };
                Disabled = Disabled with { BorderPaint = transparentStroke };
                Divider = c.ColorNeutralStrokeOnBrand;
                break;
            case ButtonAppearance.Outline:
                (Background, Border, Foreground) = (c.ColorTransparentBackground, c.ColorNeutralStroke1, c.ColorNeutralForeground1);
                Hovered = baseHovered with { Background = c.ColorTransparentBackgroundHover };
                Pressed = basePressed with { Background = c.ColorTransparentBackgroundPressed };
                Checked = new PaintStyle { Background = c.ColorTransparentBackgroundSelected, BorderPaint = c.ColorNeutralStroke1 };
                Open = new PaintStyle { BorderPaint = c.ColorNeutralStroke1Selected, Foreground = c.ColorNeutralForeground1Selected };
                Disabled = Disabled with { Background = c.ColorTransparentBackground };
                break;
            case ButtonAppearance.Subtle:
                (Background, Border, Foreground) = (c.ColorSubtleBackground, transparentStroke, c.ColorNeutralForeground2);
                Hovered = new PaintStyle
                {
                    Background = c.ColorSubtleBackgroundHover,
                    BorderPaint = transparentStroke,
                    Foreground = c.ColorNeutralForeground2Hover,
                };
                Pressed = new PaintStyle
                {
                    Background = c.ColorSubtleBackgroundPressed,
                    BorderPaint = transparentStroke,
                    Foreground = c.ColorNeutralForeground2Pressed,
                };
                Checked = new PaintStyle
                {
                    Background = c.ColorSubtleBackgroundSelected,
                    BorderPaint = transparentStroke,
                    Foreground = c.ColorNeutralForeground2Selected,
                };
                Open = new PaintStyle { Background = c.ColorSubtleBackgroundSelected, Foreground = c.ColorNeutralForeground2Selected };
                Disabled = Disabled with { Background = c.ColorTransparentBackground, BorderPaint = transparentStroke };
                break;
            case ButtonAppearance.Transparent:
                (Background, Border, Foreground) = (c.ColorTransparentBackground, transparentStroke, c.ColorNeutralForeground2);
                Hovered = new PaintStyle
                {
                    Background = c.ColorTransparentBackgroundHover,
                    BorderPaint = transparentStroke,
                    Foreground = c.ColorNeutralForeground2BrandHover,
                };
                Pressed = new PaintStyle
                {
                    Background = c.ColorTransparentBackgroundPressed,
                    BorderPaint = transparentStroke,
                    Foreground = c.ColorNeutralForeground2BrandPressed,
                };
                Checked = new PaintStyle
                {
                    Background = c.ColorTransparentBackgroundSelected,
                    BorderPaint = transparentStroke,
                    Foreground = c.ColorNeutralForeground2BrandSelected,
                };
                Open = new PaintStyle { Background = c.ColorTransparentBackgroundSelected, Foreground = c.ColorNeutralForeground2BrandSelected };
                Disabled = Disabled with { Background = c.ColorTransparentBackground, BorderPaint = transparentStroke };
                break;
            case null:
                // The hyperlink button (question 2 of row B1's fifth PR): WinUI's and Avalonia's shape, the button's padding with a
                // transparent background that the subtle hover fills, and the link's text colors; no underline, and no border in any
                // theme: WinUI's HyperlinkButtonBorderBrush is transparent in each of its themes, high contrast too
                // (HyperlinkButton_themeresources.xaml), where colorTransparentStroke would draw WindowText around the link.
                Color clear = c.ColorTransparentBackground;
                (Background, Border, Foreground) = (clear, clear, c.ColorBrandForegroundLink);
                Hovered = new PaintStyle { Background = c.ColorSubtleBackgroundHover, Foreground = c.ColorBrandForegroundLinkHover };
                Pressed = new PaintStyle { Background = c.ColorSubtleBackgroundPressed, Foreground = c.ColorBrandForegroundLinkPressed };
                Checked = Open = default;
                Disabled = Disabled with { Background = clear, BorderPaint = clear };
                break;
            default:
                (Background, Border, Foreground) = (c.ColorNeutralBackground1, c.ColorNeutralStroke1, c.ColorNeutralForeground1);
                (Hovered, Pressed) = (baseHovered, basePressed);
                Checked = new PaintStyle
                {
                    Background = c.ColorNeutralBackground1Selected,
                    BorderPaint = c.ColorNeutralStroke1,
                    Foreground = c.ColorNeutralForeground1Selected,
                };
                Open = new PaintStyle
                {
                    Background = c.ColorNeutralBackground1Selected,
                    BorderPaint = c.ColorNeutralStroke1Selected,
                    Foreground = c.ColorNeutralForeground1Selected,
                };
                break;
        }

        // The subtle button's icon (useButtonStyles.styles.ts lines 205 to 206 and 220 to 221): colorNeutralForeground2BrandHover
        // and Pressed while the button is hovered and pressed; the other appearances' icons take the button's text color.
        if (appearance == ButtonAppearance.Subtle)
        {
            (IconHovered, IconPressed) = (c.ColorNeutralForeground2BrandHover, c.ColorNeutralForeground2BrandPressed);
        }

        // The compound button's secondary text (useCompoundButtonStyles.styles.ts lines 17 to 35, 56 to 131, and 154 to 170):
        // colorNeutralForeground2 and its Hover and Pressed; the transparent button's Brand Hover and Pressed; the primary
        // button's colorNeutralForegroundOnBrand in each state; colorNeutralForegroundDisabled while disabled.
        (Secondary, SecondaryHovered, SecondaryPressed) = appearance switch
        {
            ButtonAppearance.Primary => (c.ColorNeutralForegroundOnBrand, c.ColorNeutralForegroundOnBrand, c.ColorNeutralForegroundOnBrand),
            ButtonAppearance.Transparent => (c.ColorNeutralForeground2, c.ColorNeutralForeground2BrandHover, c.ColorNeutralForeground2BrandPressed),
            _ => (c.ColorNeutralForeground2, c.ColorNeutralForeground2Hover, c.ColorNeutralForeground2Pressed),
        };
        SecondaryDisabled = c.ColorNeutralForegroundDisabled;

        if (theme.Variant == ThemeVariant.HighContrast)
        {
            if (appearance is { } one)
            {
                HighContrast(c, one);
            }
            else
            {
                // The hyperlink button's: WinUI's high-contrast HyperlinkButton keeps a transparent background when hovered and
                // pressed (HyperlinkButton_themeresources.xaml), and Fluent's link keeps LinkText; the subtle hover's Highlight would
                // lie under the link's color.
                Hovered = new PaintStyle { Background = c.ColorTransparentBackground, Foreground = c.ColorBrandForegroundLinkHover };
                Pressed = new PaintStyle { Background = c.ColorTransparentBackground, Foreground = c.ColorBrandForegroundLinkPressed };
            }
        }
    }

    /// <summary>Gets the background.</summary>
    public Paint Background { get; private set; }

    /// <summary>Gets the paint of the border.</summary>
    public Paint Border { get; private set; }

    /// <summary>Gets the color of the text.</summary>
    public Color Foreground { get; private set; }

    /// <summary>Gets the radius of a rounded button's corners.</summary>
    public float Radius { get; }

    /// <summary>Gets what the hovered state lays over the look.</summary>
    public PaintStyle Hovered { get; private set; }

    /// <summary>Gets what the pressed state lays over the look.</summary>
    public PaintStyle Pressed { get; private set; }

    /// <summary>Gets what the checked state lays over the look of a toggle button.</summary>
    public PaintStyle Checked { get; private set; }

    /// <summary>Gets what the open state lays over the look of a drop-down button.</summary>
    public PaintStyle Open { get; private set; }

    /// <summary>Gets what the disabled state lays over the look.</summary>
    public PaintStyle Disabled { get; private set; }

    /// <summary>Gets what the focus-visible state lays over the look: Fluent's focus indicator.</summary>
    public PaintStyle FocusVisible { get; }

    /// <summary>
    /// Gets the color of the line between a split button's parts where it is not the border's: the primary button's
    /// <c>colorNeutralStrokeOnBrand</c>; <see langword="null"/> for the border's.
    /// </summary>
    public Color? Divider { get; private set; }

    /// <summary>
    /// Gets the color of the icons, made without one of their own, while the button is hovered: the subtle button's
    /// <c>colorNeutralForeground2BrandHover</c>; <see langword="null"/> where the icons take the button's text color.
    /// </summary>
    public Color? IconHovered { get; private set; }

    /// <summary>
    /// Gets the color of the icons while the button is pressed: the subtle button's <c>colorNeutralForeground2BrandPressed</c>;
    /// <see langword="null"/> where the icons take the button's text color.
    /// </summary>
    public Color? IconPressed { get; private set; }

    /// <summary>
    /// Gets the color of a compound button's secondary text at rest.
    /// </summary>
    public Color Secondary { get; private set; }

    /// <summary>
    /// Gets the color of a compound button's secondary text while the button is hovered.
    /// </summary>
    public Color SecondaryHovered { get; private set; }

    /// <summary>
    /// Gets the color of a compound button's secondary text while the button is pressed.
    /// </summary>
    public Color SecondaryPressed { get; private set; }

    /// <summary>
    /// Gets the color of a compound button's secondary text while the button is disabled.
    /// </summary>
    public Color SecondaryDisabled { get; private set; }

    /// <summary>
    /// Returns the colors of an appearance in a theme: the ones made the first time they were asked for, with no allocation after
    /// that.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <param name="appearance">The appearance, a value of its enum; <see langword="null"/> for the hyperlink button's.</param>
    /// <returns>The colors.</returns>
    public static ButtonLooks Of(FluentTheme theme, ButtonAppearance? appearance)
    {
        if (!_made.TryGetValue(theme, out ButtonLooks[]? made))
        {
            made =
            [
                new(theme, ButtonAppearance.Standard),
                new(theme, ButtonAppearance.Primary),
                new(theme, ButtonAppearance.Outline),
                new(theme, ButtonAppearance.Subtle),
                new(theme, ButtonAppearance.Transparent),
                new(theme, null),
            ];
            _made.AddOrUpdate(theme, made);
        }

        return made[appearance is { } one ? (int)one : made.Length - 1];
    }

    /// <summary>
    /// Returns the ring of the focus indicator inside a node's border (design §13.1, "focus-visible"): colorStrokeFocus2 of the
    /// width given; in high contrast, a ring of HighlightText with one of Highlight inside it, each of the thin stroke, so that one
    /// of the two shows on a face of Highlight (a primary, checked, or open button) and on one of HighlightText (a hovered one), where
    /// a ring of Highlight alone vanished on the first (design §13.1, "ハイコントラストのフォーカス"; question 8 of row B1's fifth
    /// PR, after WinUI's focus visual of two brushes).
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <param name="width">The ring's width outside high contrast.</param>
    /// <returns>The ring.</returns>
    public static InnerRing FocusRing(FluentTheme theme, float width)
    {
        FluentColors c = theme.Colors;
        return theme.Variant == ThemeVariant.HighContrast
            ? new InnerRing(c.ColorNeutralForeground1Hover, theme.Sizes.StrokeWidths.StrokeWidthThin, c.ColorBrandBackgroundHover)
            : new InnerRing(c.ColorStrokeFocus2, width);
    }

    // Fluent's forced-colors overrides (question 20), with the OS's colors read from the high-contrast tokens that hold them:
    // Highlight is colorBrandBackgroundHover, HighlightText colorNeutralForeground1Hover, ButtonFace colorBrandBackground, and
    // GrayText colorNeutralForegroundDisabled (FluentTokens.g.cs, FluentColors.HighContrast).
    private void HighContrast(FluentColors c, ButtonAppearance appearance)
    {
        Color highlight = c.ColorBrandBackgroundHover;
        Color highlightText = c.ColorNeutralForeground1Hover;
        Color gray = c.ColorNeutralForegroundDisabled;

        // The base's hover and press (lines 83 to 101): HighlightText under a border and text of Highlight, with forcedColorAdjust
        // none. Every appearance keeps them: the media query's rules come after the appearances' own, so they win over the outline's
        // and the subtle one's backgrounds and borders, and the transparent one sets only its background (lines 271 to 280), which
        // is taken here as the base's too, so that a checked transparent button's Highlight does not show under the hover's text of
        // Highlight. WinUI's high-contrast Button and SubtleButton take the same pair: SystemColorHighlightTextColor under
        // SystemColorHighlightColor (Button_themeresources.xaml). The primary button's are its own (lines 168 to 185), the same.
        var hovered = new PaintStyle
        {
            Background = highlightText,
            BorderPaint = highlight,
            Foreground = highlight,
        };
        (Hovered, Pressed) = (hovered, hovered);
        if (appearance == ButtonAppearance.Primary)
        {
            (Background, Border, Foreground) = (highlight, highlightText, highlightText);
            Divider = highlightText;
        }

        // A checked toggle button's (useToggleButtonStyles.styles.ts, highContrast): the highlight with its text.
        Checked = new PaintStyle
        {
            Background = highlight,
            BorderPaint = highlight,
            Foreground = highlightText,
        };

        // An open drop-down button's: the expanded looks take the selected tokens, which are Highlight and HighlightText here
        // (colorNeutralBackground1Selected and colorNeutralForeground1Selected), as a pair, so that the outline's, which sets the
        // text alone, does not draw HighlightText on the transparent background.
        Open = Checked;

        // The subtle button's icon (lines 229 to 237): Highlight while hovered and pressed.
        if (appearance == ButtonAppearance.Subtle)
        {
            (IconHovered, IconPressed) = (highlight, highlight);
        }

        // The compound button's secondary text (useCompoundButtonStyles.styles.ts): Highlight while hovered and pressed (lines 39 to
        // 53), Canvas on the subtle button (lines 102 to 113), HighlightText at rest on the primary button (lines 76 to 80), and
        // GrayText while disabled (lines 173 to 190). The primary button's rest rule is no hover rule, and the base's hover rule is
        // the more specific, so its hover and press are Highlight too (Issue #1360's comment 7909034754).
        Color hoveredSecondary = appearance == ButtonAppearance.Subtle ? c.ColorNeutralBackground1 : highlight;
        (SecondaryHovered, SecondaryPressed, SecondaryDisabled) = (hoveredSecondary, hoveredSecondary, gray);
        if (appearance == ButtonAppearance.Primary)
        {
            Secondary = highlightText;
        }

        // The disabled button's (lines 371 to 406): gray text and border on the button's face.
        Disabled = new PaintStyle
        {
            Background = c.ColorBrandBackground,
            BorderPaint = gray,
            Foreground = gray,
        };
    }
}
