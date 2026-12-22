using System.Runtime.CompilerServices;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The colors of the Fluent document tabs for one theme (design §13.1, "テーマ", question 10): WinUI's TabView brushes
/// (<c>TabView_themeresources.xaml</c> at microsoft-ui-xaml 3f2cbed, lines 4 to 236) put into Fluent 2's tokens by the design's
/// table, and in high contrast WinUI's system colors read from the tokens that hold the OS's colors (Highlight is
/// colorBrandBackgroundHover, HighlightText colorNeutralForeground1Hover, ButtonFace colorBrandBackground, ButtonText
/// colorNeutralForegroundOnBrand, Window colorNeutralBackground1, WindowText colorNeutralForeground1, and GrayText
/// colorNeutralForegroundDisabled; <c>FluentColors.HighContrast</c>). They are made once for each theme, so that a tab's effect
/// allocates nothing when the theme or the selection changes.
/// </summary>
internal sealed class DocumentTabLooks
{
    private static readonly ConditionalWeakTable<FluentTheme, DocumentTabLooks> Made = new();

    private DocumentTabLooks(FluentTheme theme)
    {
        FluentColors c = theme.Colors;
        HighContrast = theme.Variant == ThemeVariant.HighContrast;
        Focus = new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) };
        if (HighContrast)
        {
            Color highlight = c.ColorBrandBackgroundHover;
            Color highlightText = c.ColorNeutralForeground1Hover;
            Color buttonFace = c.ColorBrandBackground;
            Color buttonText = c.ColorNeutralForegroundOnBrand;
            Color window = c.ColorNeutralBackground1;
            Color windowText = c.ColorNeutralForeground1;
            Color gray = c.ColorNeutralForegroundDisabled;

            // TabViewItemHeader*: ButtonFace under WindowText; Highlight under HighlightText while hovered or pressed; Window under
            // Highlight while selected; Window under GrayText while disabled. TabViewBorderBrush is Highlight and
            // TabViewItemSeparator WindowText; TabViewBackground is ButtonFace.
            (Background, Foreground) = (buttonFace, windowText);
            Hovered = new PaintStyle { Background = highlight, Foreground = highlightText };
            Pressed = Hovered;
            (SelectedBackground, SelectedForeground) = (window, highlight);
            Disabled = new PaintStyle { Background = window, Foreground = gray };
            (Stroke, Separator, StripBackground) = (highlight, windowText, buttonFace);

            // TabViewItemHeaderCloseButton*: ButtonText on ButtonFace with a transparent border of 1 (SubtleFillColorTransparent),
            // ButtonText while hovered or pressed, Highlight on no fill on the selected tab, and GrayText on Window while disabled.
            (CloseBackground, CloseForeground, SelectedCloseForeground, CloseBorder) = (buttonFace, buttonText, highlight, c.ColorSubtleBackground);
            CloseHovered = new PaintStyle { BorderPaint = buttonText };
            ClosePressed = CloseHovered;

            // TabViewItemHeaderPointerOverCloseButton* and TabViewItemHeaderPressedCloseButton*: no fill under HighlightText while
            // a tab that is not selected is hovered or pressed (TabView.xaml lines 320 to 321 and 330 to 331, TabView_themeresources.xaml
            // lines 206 to 207 and 213 to 214), so that the button shows the tab's Highlight; the light and dark themes keep the
            // close button's colors at rest there (lines 47 to 60 and 125 to 138).
            CloseInHoveredTab = new PaintStyle { Background = c.ColorTransparentBackground, Foreground = highlightText };
            CloseDisabled = new PaintStyle
            {
                Background = window,
                Foreground = gray,
                BorderPaint = c.ColorSubtleBackground,
            };
            ButtonBorder = 1;

            // TabViewScrollButton*: ButtonText on ButtonFace with a border of ButtonText, HighlightText on Highlight while hovered
            // or pressed, and GrayText on Window with a border of GrayText while disabled.
            var scrollHovered = new PaintStyle
            {
                Background = highlight,
                Foreground = highlightText,
                BorderPaint = highlight,
            };
            Scroll = new DocumentScrollLook(buttonFace, buttonText, buttonText, scrollHovered, scrollHovered);
            var disabled = new PaintStyle
            {
                Background = window,
                Foreground = gray,
                BorderPaint = gray,
            };
            ScrollDisabled = new DocumentScrollLook(window, gray, gray, disabled, disabled);
        }
        else
        {
            // TabViewItemHeader*: LayerOnMicaBaseAltFillColorTransparent, Secondary, and Default under TextFillColorSecondary,
            // Secondary, and Tertiary; SolidBackgroundFillColorTertiary under TextFillColorPrimary while selected;
            // TextFillColorDisabled while disabled. TabViewBorderBrush is CardStrokeColorDefault, TabViewItemSeparator
            // DividerStrokeColorDefault, and TabViewBackground SubtleFillColorTransparent.
            (Background, Foreground) = (c.ColorTransparentBackground, c.ColorNeutralForeground2);
            Hovered = new PaintStyle { Background = c.ColorSubtleBackgroundHover, Foreground = c.ColorNeutralForeground2 };
            Pressed = new PaintStyle { Background = c.ColorSubtleBackgroundPressed, Foreground = c.ColorNeutralForeground3 };
            (SelectedBackground, SelectedForeground) = (c.ColorNeutralBackground1, c.ColorNeutralForeground1);
            Disabled = new PaintStyle { Background = c.ColorTransparentBackground, Foreground = c.ColorNeutralForegroundDisabled };
            (Stroke, Separator, StripBackground) = (c.ColorNeutralStroke2, c.ColorNeutralStroke2, c.ColorSubtleBackground);

            // TabViewItemHeaderCloseButton*: TextFillColorPrimary on SubtleFillColorTransparent, Secondary, and Tertiary, with
            // TextFillColorSecondary while pressed and TextFillColorDisabled while disabled; no border.
            (CloseBackground, CloseForeground, SelectedCloseForeground, CloseBorder) = (
                c.ColorSubtleBackground,
                c.ColorNeutralForeground1,
                c.ColorNeutralForeground1,
                c.ColorSubtleBackground
            );
            CloseHovered = new PaintStyle { Background = c.ColorSubtleBackgroundHover };
            ClosePressed = new PaintStyle { Background = c.ColorSubtleBackgroundPressed, Foreground = c.ColorNeutralForeground2 };
            CloseDisabled = new PaintStyle { Background = c.ColorSubtleBackground, Foreground = c.ColorNeutralForegroundDisabled };
            ButtonBorder = 0;

            // TabViewScrollButton*: TextFillColorSecondary on SubtleFillColorTransparent, Secondary, and Tertiary;
            // TextFillColorDisabled while disabled.
            Color text = c.ColorNeutralForeground2;
            Scroll = new DocumentScrollLook(
                c.ColorSubtleBackground,
                text,
                c.ColorSubtleBackground,
                new PaintStyle { Background = c.ColorSubtleBackgroundHover },
                new PaintStyle { Background = c.ColorSubtleBackgroundPressed }
            );
            var still = new PaintStyle { Background = c.ColorSubtleBackground };
            ScrollDisabled = new DocumentScrollLook(c.ColorSubtleBackground, c.ColorNeutralForegroundDisabled, c.ColorSubtleBackground, still, still);
        }

        Selected = new PaintStyle { Background = SelectedBackground, Foreground = SelectedForeground };
        SelectedCloseBackground = c.ColorSubtleBackground;
    }

    /// <summary>
    /// Gets a value indicating whether the theme is high contrast.
    /// </summary>
    public bool HighContrast { get; }

    /// <summary>
    /// Gets the background of a tab that is not selected.
    /// </summary>
    public Paint Background { get; }

    /// <summary>
    /// Gets the text color of a tab that is not selected.
    /// </summary>
    public Color Foreground { get; }

    /// <summary>
    /// Gets the look of a tab that is not selected under the pointer.
    /// </summary>
    public PaintStyle Hovered { get; }

    /// <summary>
    /// Gets the look of a tab that is not selected while pressed.
    /// </summary>
    public PaintStyle Pressed { get; }

    /// <summary>
    /// Gets the background of the selected tab, which its curves take too.
    /// </summary>
    public Paint SelectedBackground { get; }

    /// <summary>
    /// Gets the text color of the selected tab.
    /// </summary>
    public Color SelectedForeground { get; }

    /// <summary>
    /// Gets the look of the selected tab, which the pointer and a press keep.
    /// </summary>
    public PaintStyle Selected { get; }

    /// <summary>
    /// Gets the look of a tab that cannot be chosen.
    /// </summary>
    public PaintStyle Disabled { get; }

    /// <summary>
    /// Gets the focus ring of a tab.
    /// </summary>
    public PaintStyle Focus { get; }

    /// <summary>
    /// Gets the color of the strip's line and of the selected tab's outline and curves.
    /// </summary>
    public Paint Stroke { get; }

    /// <summary>
    /// Gets the color of the separators between the tabs.
    /// </summary>
    public Paint Separator { get; }

    /// <summary>
    /// Gets the strip's background.
    /// </summary>
    public Paint StripBackground { get; }

    /// <summary>
    /// Gets the background of a close button.
    /// </summary>
    public Paint CloseBackground { get; }

    /// <summary>
    /// Gets the background of the selected tab's close button (TabViewItemHeaderSelectedCloseButtonBackground).
    /// </summary>
    public Paint SelectedCloseBackground { get; }

    /// <summary>
    /// Gets the glyph color of the close button of a tab that is not selected.
    /// </summary>
    public Color CloseForeground { get; }

    /// <summary>
    /// Gets the glyph color of the selected tab's close button.
    /// </summary>
    public Color SelectedCloseForeground { get; }

    /// <summary>
    /// Gets the border color of a close button.
    /// </summary>
    public Paint CloseBorder { get; }

    /// <summary>
    /// Gets the look of a close button under the pointer.
    /// </summary>
    public PaintStyle CloseHovered { get; }

    /// <summary>
    /// Gets the look of a close button while pressed.
    /// </summary>
    public PaintStyle ClosePressed { get; }

    /// <summary>
    /// Gets the look of the close button of a tab that is not selected while the tab is hovered or pressed: in high contrast, no
    /// fill under HighlightText; <see langword="null"/> in the other themes, whose button keeps its colors at rest.
    /// </summary>
    public PaintStyle? CloseInHoveredTab { get; }

    /// <summary>
    /// Gets the look of the close button of a tab that cannot be chosen.
    /// </summary>
    public PaintStyle CloseDisabled { get; }

    /// <summary>
    /// Gets the border width of the close and scroll buttons: 1 in high contrast, else 0 (TabViewButtonBorderThickness and
    /// TabViewItemHeaderCloseButtonBorderThickness).
    /// </summary>
    public float ButtonBorder { get; }

    /// <summary>
    /// Gets the look of a scroll button that can scroll.
    /// </summary>
    public DocumentScrollLook Scroll { get; }

    /// <summary>
    /// Gets the look of a scroll button at its end.
    /// </summary>
    public DocumentScrollLook ScrollDisabled { get; }

    /// <summary>
    /// Returns the colors for a theme, made at its first use.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The colors.</returns>
    public static DocumentTabLooks Of(FluentTheme theme)
    {
        if (!Made.TryGetValue(theme, out DocumentTabLooks? looks))
        {
            looks = new DocumentTabLooks(theme);
            Made.AddOrUpdate(theme, looks);
        }

        return looks;
    }
}
