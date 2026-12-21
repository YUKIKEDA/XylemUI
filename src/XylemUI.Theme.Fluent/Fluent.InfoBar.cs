using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent info bar (row B6, design §13.1, "The status and notification group", "Theme"): Fluent v9's MessageBar at 1f59fc2
// (react-message-bar), and the close button that the info bar, the toast, and the teaching tip share.
public static partial class Fluent
{
    // The message bar's values (useMessageBarStyles.styles.ts lines 14 to 36): the padding at its start spacingHorizontalM, at least
    // 36 high, the icon fontSizeBase500 with spacingHorizontalS after it; the body's, the actions', and the dismiss's padding at
    // their end spacingHorizontalM (useMessageBarBodyStyles.styles.ts line 15; useMessageBarActionsStyles.styles.ts lines 19 to 25).
    private const float MessageBarMinHeight = 36;
    private const float MessageBarIconSize = 20;

    // The space MessageBarTitle's "::after" puts between the title and the message (useMessageBarTitleStyles.styles.ts lines 17 to
    // 19): a space of body1, about a quarter of its size.
    private const float MessageBarTitleSpace = 4;

    /// <summary>
    /// Makes an info bar (<see cref="Primitive.InfoBar"/>) drawn as Fluent v9's MessageBar (design §13.1, "Theme"): a box with a
    /// border of 1 and the corners borderRadiusMedium, at least 36 high, on colorNeutralBackground3 with colorNeutralStroke1 for an
    /// informational one, and the status colors' Background1 and Border1 for success, warning, and error. The severity's filled icon
    /// at 20 comes first (Info, CheckmarkCircle, Warning, DiamondDismiss; colorNeutralForeground3 or the status's foreground), then the
    /// title in body1Strong and the message in body1 on one line, the action, and the close button, a transparent button with
    /// Dismiss20Regular. When they do not fit on one line, the message goes below the title and the action below the text, as Fluent
    /// v9's automatic reflow does (the owner's decision of question 9, 2026-12-21).
    /// </summary>
    /// <param name="isOpen">Whether the info bar shows.</param>
    /// <param name="content">What it says and offers.</param>
    /// <returns>The info bar.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The content has no title, or the element of its action is no node, is of another tree, or
    /// has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, there is no
    /// current scope, or no tables of a locale are provided.</exception>
    [UiThreadOnly]
    public static Element InfoBar(Signal<bool> isOpen, InfoBarContent content)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        return Primitive.InfoBar(isOpen, content, new InfoBarOptions { Panel = parts => MessageBarPanel(theme, parts) });
    }

    // The message bar's panel: the icon, the text and the action in a row that wraps, and the close button.
    private static Element MessageBarPanel(IReadOnlySignal<FluentTheme> theme, InfoBarParts parts)
    {
        Element icon = Elements.Box(Primitive.Icon(SeverityIcon(parts.Severity), MessageBarIconSize)).Padding(0, 0, 8, 0);
        Element body = parts.Message is { } message ? Elements.Row(parts.Title, message) : Elements.Row(parts.Title);
        _ = ThemeLayout.WrapRow(body.Gap(MessageBarTitleSpace)).Padding(0, 0, 12, 0);
        Element text = ThemeLayout.Grow(body);
        Element inner;
        if (parts.Action is { } action)
        {
            Element actions = ThemeLayout.Grow(Elements.Row(action).JustifyContent(JustifyContent.FlexEnd).Padding(0, 0, 12, 0));
            inner = Elements.Row(text, actions).AlignItems(AlignItems.Center);
            _ = ThemeLayout.WrapRow(inner);
        }
        else
        {
            inner = Elements.Row(text).AlignItems(AlignItems.Center);
        }

        Element row = parts.CloseButton is { } close
            ? Elements.Row(icon, ThemeLayout.Grow(inner), Elements.Box(DressCloseButton(theme, close)).Padding(0, 0, 12, 0))
            : Elements.Row(icon, ThemeLayout.Grow(inner));
        _ = row.AlignItems(AlignItems.Center).MinHeight(MessageBarMinHeight).Padding(12, 0, 0, 0);
        Element title = parts.Title;

        // The border's width is set only when the theme's changes: setting a layout value again, though equal, writes a new style.
        float borderWidth = -1;
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            FluentTextStyle body1 = t.Typography.Body1;
            FluentTextStyle strong = t.Typography.Body1Strong;
            (Color back, Color border, Color glyph) = parts.Severity switch
            {
                InfoSeverity.Success => (c.ColorStatusSuccessBackground1, c.ColorStatusSuccessBorder1, c.ColorStatusSuccessForeground1),
                InfoSeverity.Warning => (c.ColorStatusWarningBackground1, c.ColorStatusWarningBorder1, c.ColorStatusWarningForeground3),
                InfoSeverity.Error => (c.ColorStatusDangerBackground1, c.ColorStatusDangerBorder1, c.ColorStatusDangerForeground1),
                _ => (c.ColorNeutralBackground3, c.ColorNeutralStroke1, c.ColorNeutralForeground3),
            };
            float width = t.Sizes.StrokeWidths.StrokeWidthThin;
            if (width != borderWidth)
            {
                borderWidth = width;
                _ = row.Border(width, border);
            }

            _ = row.Background(back)
                .BorderPaint(border)
                .CornerRadius(t.Radii.BorderRadiusMedium)
                .Foreground(c.ColorNeutralForeground1)
                .FontWeight(body1.Weight)
                .FontSize(body1.FontSize)
                .LineHeight(body1.LineHeight);
            _ = icon.Foreground(glyph);
            _ = title.FontWeight(strong.Weight);
        });
        return row;
    }

    // The filled icon of a severity, as Fluent v9's MessageBar picks it (getIntentIcon.tsx lines 6 to 20) at 20.
    private static IconGlyph SeverityIcon(InfoSeverity severity) =>
        severity switch
        {
            InfoSeverity.Success => FluentIcons.CheckmarkCircle20Filled,
            InfoSeverity.Warning => FluentIcons.Warning20Filled,
            InfoSeverity.Error => FluentIcons.DiamondDismiss20Filled,
            _ => FluentIcons.Info20Filled,
        };

    /// <summary>
    /// Gives the empty close button of an info bar, a toast, or a teaching tip the look of a medium Fluent icon button of the
    /// transparent appearance with Dismiss20Regular, as Fluent v9's MessageBar stories dismiss with
    /// <c>&lt;Button appearance="transparent" icon={&lt;DismissRegular /&gt;} /&gt;</c> (the owner's decision of question 8,
    /// 2026-12-21).
    /// </summary>
    /// <param name="theme">The theme the button follows.</param>
    /// <param name="close">The close button.</param>
    /// <returns>The same close button.</returns>
    internal static Element DressCloseButton(IReadOnlySignal<FluentTheme> theme, Element close)
    {
        _ = ThemeLayout.CloseFace(close, Centered(Primitive.Icon(FluentIcons.Dismiss20Regular, IconSizeOf(ButtonSize.Medium))));
        ButtonDress.Dress(
            theme,
            close,
            default,
            ButtonAppearance.Transparent,
            null,
            ButtonSize.Medium,
            ButtonShape.Rounded,
            ButtonKind.IconOnly,
            joinable: false
        );
        return close;
    }
}
