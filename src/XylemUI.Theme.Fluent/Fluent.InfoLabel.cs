using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent label with an info button (row B9, design §13.1, "文字の入力の組", "情報ボタン付きのラベル"): Fluent v9's react-infolabel at
// microsoft/fluentui f9720c35. B is InfoButton/useInfoButtonStyles.styles.ts, U is InfoButton/useInfoButton.tsx, and L is
// InfoLabel/useInfoLabelStyles.styles.ts.
public static partial class Fluent
{
    // The surface's widest (B line 101).
    private const float InfoMaxWidth = 264;

    // The small popover's padding, which the small and medium labels' flyouts take (U lines 25 to 29; react-popover's
    // usePopoverSurfaceStyles.styles.ts line 53); the large label's takes the medium popover's 16.
    private const float InfoSmallPadding = 12;

    // The popover's arrow (withArrow, U line 70): 6 high on the small popover and 8 on the medium one (react-popover's
    // usePopoverSurfaceStyles.styles.ts lines 14 to 18).
    private const float InfoSmallArrow = 6;
    private const float InfoArrow = 8;

    /// <summary>
    /// Makes a label with an info button (<see cref="Primitive.InfoLabel"/>) drawn as Fluent v9's InfoLabel: the label's text in
    /// <see cref="FluentTypography.Caption1"/>, <see cref="FluentTypography.Body1"/>, or <see cref="FluentTypography.Subtitle2"/> for
    /// the three sizes, and after it a button of no background in <see cref="FluentColors.ColorNeutralForeground2"/> with corners of
    /// <see cref="FluentRadii.BorderRadiusMedium"/> holding the info icon of 12, 16, or 20, regular, and filled while the pointer is
    /// over it or its flyout is open. Under the pointer it takes the transparent hover's background and the brand's hover text, and
    /// while it is open the selected ones. The flyout goes above the button from its start (U line 66) on the popover's surface, at
    /// most 264 wide, its text Caption1 with a padding of 12, or Body1 with 16 for the large label. Its arrow, 6 high (8 for the
    /// large label), points from the side it was placed on at the button's center (design §7.3, "The side it was placed on"), and the
    /// flyout goes as much further from the button for it; a placement with no one side toward the button has no arrow.
    /// </summary>
    /// <param name="label">The label: usually a text.</param>
    /// <param name="info">What the flyout shows.</param>
    /// <param name="options">The button's look and the flyout's place; the app's button look takes the button the theme dressed,
    /// and a flyout's motion left <see langword="null"/> is the popover's.</param>
    /// <param name="size">The size.</param>
    /// <returns>The row that holds the label and the button.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a value of <see cref="InfoLabelSize"/>.</exception>
    /// <exception cref="ArgumentException">The options' flyout is not standard; or the label is no node, is of another window, or has a
    /// parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element InfoLabel(Element label, Func<Element> info, InfoLabelOptions? options = null, InfoLabelSize size = InfoLabelSize.Medium)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (size > InfoLabelSize.Large)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of InfoLabelSize.");
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        options ??= new InfoLabelOptions();
        var dress = new InfoButtonDress(theme, size);
        FlyoutOptions flyout = options.Flyout ?? new FlyoutOptions { Placement = new PopupPlacement(PopupAnchor.TopLeft, PopupAnchor.TopRight) };
        flyout = flyout with { Placement = WithArrow(flyout.Placement, dress.Arrow) };
        Func<Element, Element>? app = options.Button;
        Element row = Primitive.InfoLabel(
            label,
            () => dress.Surface(info()),
            options with
            {
                Flyout = flyout with { Motion = flyout.Motion ?? PopoverMotion(flyout.Placement) },
                ButtonContent = dress.Content,
                Button = button =>
                {
                    Element dressed = dress.Button(button);
                    return app?.Invoke(dressed) ?? dressed;
                },
            }
        );

        // The label keeps the color around it and takes the text of Fluent's Label of the size (L lines 14 to 20; react-label's
        // Label/useLabelStyles.styles.ts lines 34 to 48); the button's top sits at the text's (L lines 22 to 36).
        _ = row.AlignItems(AlignItems.Start);
        _ = Effect.Create(() =>
        {
            FluentTypography type = theme.Get().Typography;
            FluentTextStyle text = size switch
            {
                InfoLabelSize.Small => type.Caption1,
                InfoLabelSize.Large => type.Subtitle2,
                _ => type.Body1,
            };
            _ = row.FontWeight(text.Weight).FontSize(text.FontSize).LineHeight(text.LineHeight);
        });
        return row;
    }

    // The look of one info button: its two icons, its colors in each state, and its flyout's surface.
    private sealed class InfoButtonDress(IReadOnlySignal<FluentTheme> theme, InfoLabelSize size)
    {
        private readonly Signal<bool> _hovered = Signal.Create(false);
        private IReadOnlySignal<bool> _open = null!;

        // The regular icon, and the filled one while the pointer is over the button or the flyout is open (B lines 38 to 72; U lines
        // 18 to 22, DefaultInfoButtonIcons.tsx lines 11 to 13).
        public Element Content(IReadOnlySignal<bool> open)
        {
            _open = open;
            (IconGlyph regular, IconGlyph filled) = size switch
            {
                InfoLabelSize.Small => (FluentIcons.Info12Regular, FluentIcons.Info12Filled),
                InfoLabelSize.Large => (FluentIcons.Info20Regular, FluentIcons.Info20Filled),
                _ => (FluentIcons.Info16Regular, FluentIcons.Info16Filled),
            };
            Element plain = Primitive.Icon(regular);
            Element full = Primitive.Icon(filled);
            _ = Effect.Create(() =>
            {
                bool on = _hovered.Get() || open.Get();
                _ = ThemeLayout.Show(plain, !on);
                _ = ThemeLayout.Show(full, on);
            });
            return Elements.Row(plain, full);
        }

        // The button's box (B lines 20 to 97): a padding of spacingVerticalXS and spacingHorizontalXS (spacingVerticalXXS for the
        // large label), no background, the brand's text in the hover, the press, and while open; in high contrast, CanvasText, and
        // Canvas on Highlight in the hover, the press, and while open. Its top and bottom reach 2 past the text's line (1 for the
        // large label).
        public Element Button(Element button)
        {
            _ = button
                .On(PointerEventKind.Enter, EventPhase.Bubble, (in PointerEvent _) => _hovered.Set(true))
                .On(PointerEventKind.Leave, EventPhase.Bubble, (in PointerEvent _) => _hovered.Set(false));
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                FluentColors c = t.Colors;
                FluentSpacing s = t.Spacing;
                bool contrast = t.Variant == ThemeVariant.HighContrast;
                float reach = size == InfoLabelSize.Large ? 1 : s.SpacingVerticalXXS;
                if (size == InfoLabelSize.Large)
                {
                    _ = button.Padding(s.SpacingVerticalXXS);
                }
                else
                {
                    _ = button.Padding(s.SpacingHorizontalXS, s.SpacingVerticalXS);
                }

                // Highlight is colorBrandBackgroundHover and Canvas colorNeutralBackground1 in high contrast (FluentTokens.g.cs).
                var lit = new PaintStyle { Background = c.ColorBrandBackgroundHover, Foreground = c.ColorNeutralBackground1 };
                _ = button
                    .Margin(0, -reach, 0, -reach)
                    .CornerRadius(t.Radii.BorderRadiusMedium)
                    .Hovered(
                        contrast
                            ? lit
                            : new PaintStyle { Background = c.ColorTransparentBackgroundHover, Foreground = c.ColorNeutralForeground2BrandHover }
                    )
                    .Pressed(
                        contrast
                            ? lit
                            : new PaintStyle { Background = c.ColorTransparentBackgroundPressed, Foreground = c.ColorNeutralForeground2BrandPressed }
                    )
                    .FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(t, t.Sizes.StrokeWidths.StrokeWidthThick) });
            });

            // The resting colors, and the selected ones while the flyout is open (B lines 63 to 78), which a change of the open state
            // writes alone.
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                FluentColors c = t.Colors;
                (Color background, Color foreground) = (_open.Get(), t.Variant == ThemeVariant.HighContrast) switch
                {
                    (true, true) => (c.ColorBrandBackgroundHover, c.ColorNeutralBackground1),
                    (true, false) => (c.ColorTransparentBackgroundSelected, c.ColorNeutralForeground2BrandSelected),
                    (false, true) => (c.ColorTransparentBackground, c.ColorNeutralForeground1),
                    _ => (c.ColorTransparentBackground, c.ColorNeutralForeground2),
                };
                _ = button.Background(background).Foreground(foreground);
            });
            return button;
        }

        // The height of the popover's arrow: the small popover's, or the medium one's for the large label (U lines 25 to 29).
        public float Arrow => size == InfoLabelSize.Large ? InfoArrow : InfoSmallArrow;

        // The flyout's surface: the popover's, at most 264 wide, with the small popover's padding and Caption1, or the medium one's
        // and Body1 for the large label (B lines 99 to 105, 117 to 122), with the arrow.
        public Element Surface(Element content) =>
            size == InfoLabelSize.Large
                ? PopoverSurface(
                    theme,
                    Elements.Box(content).MaxWidth(InfoMaxWidth - (2 * (PopoverPadding + PopoverBorder))),
                    PopoverPadding,
                    static t => t.Typography.Body1,
                    InfoArrow
                )
                : PopoverSurface(
                    theme,
                    Elements.Box(content).MaxWidth(InfoMaxWidth - (2 * (InfoSmallPadding + PopoverBorder))),
                    InfoSmallPadding,
                    static t => t.Typography.Caption1,
                    InfoSmallArrow
                );
    }
}
