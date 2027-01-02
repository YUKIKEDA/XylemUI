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

    // The spaces of Fluent v9's message bar: spacingHorizontalM at the start; and while it is wrapped, spacingVerticalMNudge above it and
    // above the actions, and spacingVerticalS below, which its bottomReflowSpacer keeps with no actions (useMessageBarStyles.styles.ts
    // lines 20, 38 to 41, and 44 to 60; useMessageBarActionsStyles.styles.ts lines 28 to 35).
    private static readonly ThemeLayout.BarWrapSpacing MessageBarSpacing = new(Start: 12, Top: 10, AboveActions: 10, Bottom: 8);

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
    /// <exception cref="ArgumentException">The content has no title, or the element of its action is no node, is of another window, or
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

    // The message bar's panel: the icon, the title and the message, the action, and the close button; on one line while they fit, and
    // with the message below the title and the action below both when they do not (Fluent v9's singleline and multiline layouts; the
    // message on a line of its own is the owner's decision, design §13.1, and WinUI's InfoBarPanel.cpp lines 93 to 110).
    private static Element MessageBarPanel(IReadOnlySignal<FluentTheme> theme, InfoBarParts parts)
    {
        Element icon = Elements.Box(Primitive.Icon(SeverityIcon(parts.Severity), MessageBarIconSize)).Padding(0, 0, 8, 0);
        Element body = parts.Message is { } message ? Elements.Row(parts.Title, message) : Elements.Row(parts.Title);

        // The space after the title is a character in Fluent v9 (useMessageBarTitleStyles.styles.ts line 18), so there is none between
        // the lines when the message goes below the title.
        _ = ThemeLayout.WrapRow(ThemeLayout.ColumnGap(body, MessageBarTitleSpace)).Padding(0, 0, 12, 0);
        Element? held = parts.Action is { } action ? Elements.Box(action) : null;
        Element? actions = held is { } box ? Elements.Row(box).JustifyContent(JustifyContent.FlexEnd).Padding(0, 0, 12, 0) : null;
        Element? end = parts.CloseButton is { } close ? Elements.Box(DressCloseButton(theme, close)).Padding(0, 0, 12, 0) : null;
        Element row = (actions, end) switch
        {
            ({ } a, { } e) => Elements.Row(icon, body, a, e),
            ({ } a, null) => Elements.Row(icon, body, a),
            (null, { } e) => Elements.Row(icon, body, e),
            _ => Elements.Row(icon, body),
        };
        _ = row.MinHeight(MessageBarMinHeight);

        // The bar's width and the action's size are what can change whether one line holds the parts. The size is read from a box around
        // the action: its row is as wide as the bar while it is wrapped, and the action may have a size state of the app's.
        var wrap = new ThemeLayout.BarWrap(row, icon, body, actions, end, MessageBarSpacing);
        var size = new LayoutSizeState();
        var actionSize = new LayoutSizeState();
        _ = row.LayoutSize(size);
        _ = held?.LayoutSize(actionSize);
        _ = Effect.Create(() =>
        {
            _ = actionSize.Size.Get();
            if (size.Size.Get().Width is > 0 and float width)
            {
                wrap.Fit(width);
            }
        });
        Element title = parts.Title;

        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            FluentTextStyle body1 = t.Typography.Body1;
            FluentTextStyle strong = t.Typography.Body1Strong;
            (Color back, Color border) = parts.Severity switch
            {
                InfoSeverity.Success => (c.ColorStatusSuccessBackground1, c.ColorStatusSuccessBorder1),
                InfoSeverity.Warning => (c.ColorStatusWarningBackground1, c.ColorStatusWarningBorder1),
                InfoSeverity.Error => (c.ColorStatusDangerBackground1, c.ColorStatusDangerBorder1),
                _ => (c.ColorNeutralBackground3, c.ColorNeutralStroke1),
            };
            Color glyph = SeverityGlyphColor(c, parts.Severity);
            _ = row.Border(t.Sizes.StrokeWidths.StrokeWidthThin, border);

            _ = row.Background(back)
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
