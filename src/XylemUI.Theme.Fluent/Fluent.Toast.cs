using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent toast (row B6, design §13.1, "The status and notification group", "Theme"): Fluent v9's Toast at 1f59fc2
// (react-toast).
public static partial class Fluent
{
    // The toaster's width (useToasterStyles.styles.ts line 17), its offsets from the window's edges (getPositionStyles.ts line 21:
    // 20 across, 0 when centered, and 16 along), and each toast's margin above it (useToastContainerStyles.styles.ts line 16).
    private const float ToastWidth = 292;
    private const float ToastOffsetAcross = 20;
    private const float ToastOffsetAlong = 16;
    private const float ToastMarginTop = 16;

    // The height of the toast's first grid row, which the close button in its last column sets: a medium Fluent button is 32 high
    // (a line of 20, a padding of 5, and a border of 1 above and below). The title keeps it, so that the message starts below the
    // button as in Fluent v9's grid, though the close button is outside the title's column.
    private const float ToastTitleRowHeight = 32;

    /// <summary>
    /// Returns the options of a toast host (<see cref="Toasts.Use"/>) that draw its toasts as Fluent v9's Toast (design §13.1,
    /// "Theme"; the owner's decision of question 7, 2026-12-21): 292 wide, 20 from the window's side edge (none when centered) and
    /// 16 from its top or bottom edge, with the toast container's margin of 16 above it. The toast is colorNeutralBackground1 with a
    /// border of 1 of colorTransparentStroke, the corners borderRadiusMedium, shadow8, and a padding of 12. Its title is semibold 14
    /// on a line of 20 after the severity's filled icon at 16 (8 apart), with the close button at its end (a transparent button with
    /// Dismiss20Regular, 12 from the title); the message is body1 6 below it, and the action a link 16 below that. It fades in over
    /// 400 ms and out over 400 ms along curveEasyEase, as the toast container's CollapseDelayed fades.
    /// </summary>
    /// <param name="placement">Where the toasts show.</param>
    /// <returns>The options.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static ToastHostOptions ToastHostOptions(ToastPlacement placement = ToastPlacement.BottomEnd)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        return new ToastHostOptions
        {
            Placement = placement,
            Panel = parts => ToastPanel(theme, parts, placement),
            Motion = ShowMotion
                .Fade(FluentMotion.DurationSlower, FluentMotion.CurveEasyEase)
                .Exit(FluentMotion.DurationSlower, FluentMotion.CurveEasyEase),
        };
    }

    // The toast: the title row (useToastTitleStyles.styles.ts lines 14 to 36), the body (useToastBodyStyles.styles.ts lines 13 to
    // 22), and the footer (useToastFooterStyles.styles.ts lines 14 to 21) in the second column of the toast's grid
    // (useToastStyles.styles.ts lines 12 to 24), after the icon's column; the close button, the title's action, in the last column
    // (useToastTitleStyles.styles.ts lines 31 to 37), which the body and the footer do not reach. The close button comes last in the
    // tree as well, after the action: the keyboard reaches the action first (F6 into the toast lands on it), as the parts are
    // ordered (design §13.1, "通知").
    private static Element ToastPanel(IReadOnlySignal<FluentTheme> theme, ToastParts parts, ToastPlacement placement)
    {
        Element icon = Elements.Box(Primitive.Icon(SeverityIcon16(parts.Severity), 16)).Padding(0, 2, 8, 0);
        Element close = Elements.Box(DressCloseButton(theme, parts.CloseButton)).Padding(12, 0, 0, 0);
        Element title = Elements.Box(parts.Title).MinHeight(ToastTitleRowHeight);
        Span<Element> column = [title, default, default];
        int count = 1;
        Element? message = parts.Message is { } text ? Elements.Box(text).Padding(0, 6, 0, 0) : null;
        if (message is { } body)
        {
            column[count++] = body;
        }

        if (parts.Action is { } action)
        {
            ButtonDress.Dress(theme, action, default, null, null, ButtonSize.Medium, ButtonShape.Rounded, ButtonKind.Content, joinable: false);
            column[count++] = Elements.Row(action).Padding(0, 16, 0, 0).Gap(14).AlignItems(AlignItems.Center);
        }

        Element toast = Elements
            .Row(icon, ThemeLayout.Grow(Elements.Column(column[..count])), close)
            .AlignItems(AlignItems.FlexStart)
            .Width(ToastWidth)
            .Padding(12)
            .Border(1, default(Color));
        Element wrap = Elements.Box(toast);
        bool centered = placement is ToastPlacement.BottomCenter or ToastPlacement.TopCenter;
        bool top = placement is ToastPlacement.TopStart or ToastPlacement.TopCenter or ToastPlacement.TopEnd;
        float across = centered ? 0 : ToastOffsetAcross;
        _ = wrap.Margin(across, top ? ToastOffsetAlong + ToastMarginTop : ToastMarginTop, across, top ? 0 : ToastOffsetAlong);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            FluentTextStyle body1 = t.Typography.Body1;
            float radius = t.Radii.BorderRadiusMedium;
            _ = wrap.CornerRadius(radius).Shadow(t.Shadows.Shadow8.Ambient);
            _ = toast
                .Background(c.ColorNeutralBackground1)
                .Foreground(c.ColorNeutralForeground1)
                .BorderPaint(c.ColorTransparentStroke)
                .CornerRadius(radius)
                .Shadow(t.Shadows.Shadow8.Key)
                .FontSize(body1.FontSize)
                .LineHeight(20)
                .FontWeight(t.Typography.Body1Strong.Weight);
            _ = icon.Foreground(
                parts.Severity switch
                {
                    InfoSeverity.Success => c.ColorStatusSuccessForeground1,
                    InfoSeverity.Warning => c.ColorStatusWarningForeground1,
                    InfoSeverity.Error => c.ColorStatusDangerForeground1,
                    _ => c.ColorNeutralForeground2,
                }
            );
            if (message is { } body)
            {
                _ = body.FontWeight(body1.Weight).LineHeight(body1.LineHeight);
            }
        });
        return wrap;
    }

    // The filled icon of a severity at 16, as Fluent v9's ToastTitle picks it for its intent (useToastTitle.tsx lines 62 to 76).
    private static IconGlyph SeverityIcon16(InfoSeverity severity) =>
        severity switch
        {
            InfoSeverity.Success => FluentIcons.CheckmarkCircle16Filled,
            InfoSeverity.Warning => FluentIcons.Warning16Filled,
            InfoSeverity.Error => FluentIcons.DiamondDismiss16Filled,
            _ => FluentIcons.Info16Filled,
        };
}
