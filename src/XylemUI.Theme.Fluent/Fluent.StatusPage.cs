using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent empty state and result screen (row B6, design §13.1, "残りの 5 つのテーマだけの部品"): theme-only parts with no source in
// Fluent v9, laid out as WinUI's empty state of its TableView sample (microsoft-ui-xaml 3f2cbed9,
// Samples/TableViewSampleApp/Pages/EmptyStatePage.xaml lines 15 to 44) in Fluent v9's tokens, and read as libadwaita's
// AdwStatusPage (adw-status-page.ui lines 5 to 8 and 25; adw-status-page.c line 273).
public static partial class Fluent
{
    // The sample's StackPanel: at most 320 wide (line 19); its circle 64 across (line 21) with the icon at 32 (D1); the result's
    // icon at 48 alone (D2).
    private const float StatusPageMaxWidth = 320;
    private const float EmptyStateCircle = 64;
    private const float EmptyStateIconSize = 32;
    private const float ResultIconSize = 48;

    /// <summary>
    /// Makes an empty state drawn from WinUI's TableView sample in Fluent v9's tokens (design §13.1, "残りの 5 つのテーマだけの部品"; the
    /// owner's decisions of questions 2, 5, 7, and 8, 2026-12-21): centered in its room, at most 320 wide, its children 12 apart; the
    /// picture, the icon at 32 in colorNeutralForeground3 in a circle of 64 filled with colorSubtleBackgroundHover and stroked with
    /// colorNeutralStroke3 (D1), or the app's element; the title in Subtitle1 and colorNeutralForeground1; the description in Body1
    /// and colorNeutralForeground2, both centered line by line where they wrap (question 7); then the actions in a row 8 apart (D3). Assistive technology reads it as a group named by the
    /// title and described by the description, as libadwaita's AdwStatusPage; the picture is out of the accessibility tree. It does
    /// not announce itself when it shows: an app that wants that uses the announcement of row AX5 (question 6).
    /// </summary>
    /// <param name="options">What it says and shows.</param>
    /// <param name="actions">The actions, such as buttons, each a node of the current tree with no parent.</param>
    /// <returns>The empty state.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The title is empty, or an action or the picture is no node, is of another tree, or has a
    /// parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element EmptyState(EmptyStateOptions options, params ReadOnlySpan<Element> actions)
    {
        ArgumentNullException.ThrowIfNull(options);
        CheckNotEmpty(options.Title, nameof(options), "The title is empty.");
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element? picture = null;
        if (options.Image is { } image)
        {
            picture = image();
        }
        else if (options.Icon is { } glyph)
        {
            Element icon = Primitive.Icon(glyph, EmptyStateIconSize);
            Element circle = Elements
                .Column(icon)
                .Width(EmptyStateCircle)
                .Height(EmptyStateCircle)
                .CornerRadius(EmptyStateCircle / 2)
                .AlignItems(AlignItems.Center)
                .JustifyContent(JustifyContent.Center);
            float border = -1;
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                FluentColors c = t.Colors;
                float width = t.Sizes.StrokeWidths.StrokeWidthThin;
                if (width != border)
                {
                    border = width;
                    _ = circle.Border(width, c.ColorNeutralStroke3);
                }

                // Forced colors make the fill Canvas (as the info badge's are); the stroke and the glyph stay.
                Color fill = t.Variant == ThemeVariant.HighContrast ? c.ColorNeutralBackground1 : c.ColorSubtleBackgroundHover;
                _ = circle.Background(fill).BorderPaint(c.ColorNeutralStroke3);
                _ = icon.Foreground(c.ColorNeutralForeground3);
            });
            picture = circle;
        }

        return StatusPage(theme, options.Title, options.Description, picture, actions);
    }

    /// <summary>
    /// Makes a result screen laid out as an empty state (<see cref="EmptyState"/>; the owner's decisions of questions 2 and 9,
    /// 2026-12-21): its picture is the severity's filled icon at 48 alone, as Fluent v9's MessageBar picks it (Info, CheckmarkCircle,
    /// Warning, DiamondDismiss) in the info bar's color of the severity (D2), or the app's icon in that color, or the app's element.
    /// The severity is shown by the icon's shape and color and does not change the role: assistive technology reads a group named
    /// by the title, which says what happened, and described by the description.
    /// </summary>
    /// <param name="options">What it says and shows.</param>
    /// <param name="actions">The actions, such as buttons, each a node of the current tree with no parent.</param>
    /// <returns>The result screen.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The severity is not a value of <see cref="InfoSeverity"/>.</exception>
    /// <exception cref="ArgumentException">The title is empty, or an action or the picture is no node, is of another tree, or has a
    /// parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Result(ResultOptions options, params ReadOnlySpan<Element> actions)
    {
        ArgumentNullException.ThrowIfNull(options);
        CheckNotEmpty(options.Title, nameof(options), "The title is empty.");
        InfoSeverity severity = options.Severity;
        if (severity > InfoSeverity.Error)
        {
            throw new ArgumentOutOfRangeException(nameof(options), severity, "The severity is not a value of InfoSeverity.");
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element picture;
        if (options.Image is { } image)
        {
            picture = image();
        }
        else
        {
            Element icon = Primitive.Icon(options.Icon ?? ResultIcon(severity), ResultIconSize);
            _ = Effect.Create(() =>
            {
                FluentColors c = theme.Get().Colors;
                _ = icon.Foreground(SeverityGlyphColor(c, severity));
            });
            picture = icon;
        }

        return StatusPage(theme, options.Title, options.Description, picture, actions);
    }

    // The column the empty state and the result screen share: the picture, the title, the description, and the actions, centered.
    private static Element StatusPage(
        IReadOnlySignal<FluentTheme> theme,
        string title,
        string? description,
        Element? picture,
        ReadOnlySpan<Element> actions
    )
    {
        // The title and the description are centered line by line where they wrap (question 7; libadwaita's adw-status-page.ui
        // lines 39 to 42 and 54 to 57). The alignment is set on the two texts alone, so that the actions and the picture the app
        // gives keep their own.
        Element titleText = Elements.Text(title).TextAlignment(TextAlignment.Center);
        Element? descriptionText = description is null ? null : Elements.Text(description).TextAlignment(TextAlignment.Center);
        Element? actionRow = actions.IsEmpty ? null : Elements.Row(actions).AlignItems(AlignItems.Center);
        var children = new List<Element>(4);
        if (picture is { } p)
        {
            children.Add(p.Accessible(new AccessibilityInfo { Excluded = true }));
        }

        children.Add(titleText);
        if (descriptionText is { } d)
        {
            children.Add(d);
        }

        if (actionRow is { } a)
        {
            children.Add(a);
        }

        Element column = Elements.Column([.. children]).MaxWidth(StatusPageMaxWidth).AlignItems(AlignItems.Center);
        Element root = Elements
            .Column(column)
            .WidthFraction(1)
            .HeightFraction(1)
            .AlignItems(AlignItems.Center)
            .JustifyContent(JustifyContent.Center)
            .Accessible(new AccessibilityInfo { Role = SemanticsRole.Group })
            .LabelledBy(titleText);
        if (descriptionText is { } described)
        {
            _ = root.DescribedBy(described);
        }

        // The layout values are written only when the theme's change: writing one again, though equal, writes a new style.
        (float Gap, float ActionGap, FluentTextStyle Title, FluentTextStyle Body) last = (-1, -1, default, default);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            FluentTypography type = t.Typography;
            FluentSpacing spacing = t.Spacing;
            (float Gap, float ActionGap, FluentTextStyle Title, FluentTextStyle Body) now = (
                spacing.SpacingVerticalM,
                spacing.SpacingHorizontalS,
                type.Subtitle1,
                type.Body1
            );
            if (now != last)
            {
                last = now;
                _ = column.Gap(now.Gap);
                _ = actionRow?.Gap(now.ActionGap);
                _ = titleText.FontSize(now.Title.FontSize).LineHeight(now.Title.LineHeight).FontWeight(now.Title.Weight);
                _ = descriptionText?.FontSize(now.Body.FontSize).LineHeight(now.Body.LineHeight).FontWeight(now.Body.Weight);
            }

            _ = titleText.Foreground(c.ColorNeutralForeground1);
            _ = descriptionText?.Foreground(c.ColorNeutralForeground2);
        });
        return root;
    }

    // The filled icon of a severity at 48 (getIntentIcon.tsx lines 6 to 20, as the info bar picks it at 20).
    private static IconGlyph ResultIcon(InfoSeverity severity) =>
        severity switch
        {
            InfoSeverity.Success => FluentIcons.CheckmarkCircle48Filled,
            InfoSeverity.Warning => FluentIcons.Warning48Filled,
            InfoSeverity.Error => FluentIcons.DiamondDismiss48Filled,
            _ => FluentIcons.Info48Filled,
        };

    // The color of a severity's filled icon, which the info bar and the result screen share.
    private static Color SeverityGlyphColor(FluentColors c, InfoSeverity severity) =>
        severity switch
        {
            InfoSeverity.Success => c.ColorStatusSuccessForeground1,
            InfoSeverity.Warning => c.ColorStatusWarningForeground3,
            InfoSeverity.Error => c.ColorStatusDangerForeground1,
            _ => c.ColorNeutralForeground3,
        };

    // Throws when a title, a label, or a key the part shows is empty, with the message that names it.
    private static void CheckNotEmpty(string text, string paramName, string message)
    {
        if (string.IsNullOrEmpty(text))
        {
            throw new ArgumentException(message, paramName);
        }
    }
}
