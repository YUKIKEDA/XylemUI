using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent annotated scroll bar (design §13.1, "Theme.Fluent's look of the annotated scroll bar"). Fluent v9 has none, so the
// values come from WinUI at microsoft-ui-xaml 3f2cbed9, controls/dev/AnnotatedScrollBar/, and those WinUI's has not from the plain
// Fluent bar (Fluent.ScrollBar.cs). The marks are drawn as zed v1.25.3 draws its markers (crates/editor/src/element.rs).
public static partial class Fluent
{
    // The arrows' length along the axis: WinUI's ScrollButtonStyle is 16 at the least (AnnotatedScrollBar_themeresources.xaml lines
    // 43 and 44); across, the arrow is as thick as the track (Issue #1310, question 1 of the seventh PR).
    private const float AnnotatedArrowLength = 16;

    // The room between a label and the track, WinUI's Slider's outer tick bar margin (controls/dev/CommonStyles/
    // Slider_themeresources.xaml line 413).
    private const float AnnotatedLabelGap = 4;

    // The detail label's size, AnnotatedScrollBarTooltipMaxWidth and AnnotatedScrollBarTooltipMinHeight
    // (AnnotatedScrollBar_themeresources.xaml lines 38 and 39).
    private const float DetailMaxWidth = 360;
    private const float DetailMinHeight = 40;

    // zed's markers: the track's border before the columns, the least length of a mark in a column, and the length of a mark across
    // the whole track (ScrollbarLayout's BORDER_WIDTH, MIN_MARKER_HEIGHT, and LINE_MARKER_HEIGHT, element.rs lines 10396 to 10398).
    private const float MarkBorder = 1;
    private const float ColumnMarkMinLength = 5;
    private const float LineMarkLength = 2;

    /// <summary>
    /// Makes the options of an annotated scroll bar (<see cref="Primitive.AnnotatedScrollBar(IScrollable, SemanticsOrientation,
    /// AnnotatedScrollBarOptions?)"/>) drawn as WinUI's (design §13.1, "Theme.Fluent's look of the annotated scroll bar"): the
    /// plain Fluent bar's expanded shape, its thumb 6 thick in the accent color (<c>colorCompoundBrandBackground</c>, Highlight in
    /// high contrast), the track always filled, and the arrows 16 long in WinUI's text colors. The labels are
    /// <c>body1</c> in <c>colorNeutralForeground1</c>, 4 from the track. The detail label is in Fluent's tooltip, at most 360 wide
    /// and at least 40 high, in <c>body1Strong</c>, around what <paramref name="detail"/> makes. The ghost of the thumb is the
    /// thumb's shape in <c>AccentFillColorDisabled</c>. The marks are drawn as zed draws its markers: a kind in a column takes the
    /// column's share of the track less a border of 1, and is at least 5 long; a kind with no column takes the whole track less
    /// the border and is 2 long. In high contrast every mark is CanvasText.
    /// </summary>
    /// <param name="visibility">When the bar shows; always, by default.</param>
    /// <param name="style">The colors of the track, the thumb, and the arrows the app sets; <see langword="null"/> for the theme's.</param>
    /// <param name="marks">The look of each kind of mark: <c>marks[kind]</c>; a kind with no entry is not drawn.
    /// <see langword="null"/> draws no marks.</param>
    /// <param name="detail">What makes the content of the detail label, given the position under the pointer;
    /// <see langword="null"/> shows none.</param>
    /// <returns>The options, whose <see cref="AnnotatedScrollBarOptions.Bar"/>, <see cref="AnnotatedScrollBarOptions.Mark"/>,
    /// <see cref="AnnotatedScrollBarOptions.Label"/>, <see cref="AnnotatedScrollBarOptions.Detail"/>, and
    /// <see cref="AnnotatedScrollBarOptions.Ghost"/> make the theme's pieces; the app adds the marks and the labels.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="visibility"/> is not a value of its enum.</exception>
    public static AnnotatedScrollBarOptions AnnotatedScrollBarOptions(
        ScrollBarVisibility visibility = ScrollBarVisibility.Always,
        ScrollBarStyle? style = null,
        IReadOnlyList<FluentScrollMark>? marks = null,
        Func<IReadOnlySignal<double>, Element>? detail = null
    )
    {
        var bar = new ScrollBarOptions
        {
            Visibility = visibility,
            Track = look => new ScrollBarPiece(ScrollBarPieceKind.Track, look, style, annotated: true).Element,
            Thumb = look => new ScrollBarPiece(ScrollBarPieceKind.Thumb, look, style, annotated: true).Element,
            Arrow = (arrow, look) =>
                new ScrollBarPiece(
                    arrow == ScrollBarArrow.Start ? ScrollBarPieceKind.Start : ScrollBarPieceKind.End,
                    look,
                    style,
                    annotated: true
                ).Element,
        };
        return new AnnotatedScrollBarOptions
        {
            Bar = bar,
            Mark = marks is null ? null : MarkLooks(marks, bar.Thickness),
            Label = AnnotatedLabel,
            Detail = detail is null ? null : at => DetailFrame(detail(at)),
            Ghost = look => new ScrollBarPiece(ScrollBarPieceKind.Ghost, look, style, annotated: true).Element,
        };
    }

    // The look of each kind of mark, called in the bar's effect that joins the marks, so that a change of the theme joins them again.
    private static Func<int, ScrollMarkLook> MarkLooks(IReadOnlyList<FluentScrollMark> marks, float thickness)
    {
        FluentScrollMark[] kinds = [.. marks];
        int columns = 0;
        foreach (FluentScrollMark mark in kinds)
        {
            if (mark.Column is int column)
            {
                columns = Math.Max(columns, column + 1);
            }
        }

        // zed's column width: the track less its border, shared by the columns and rounded down (element.rs line 10566).
        float width = columns == 0 ? 0 : MathF.Floor((thickness - MarkBorder) / columns);
        return kind =>
        {
            if ((uint)kind >= (uint)kinds.Length)
            {
                return new ScrollMarkLook(default, 0, 0, 0);
            }

            FluentTheme theme = FluentTheme.UseForControl().Get();
            FluentScrollMark mark = kinds[kind];
            Color color =
                theme.Variant == ThemeVariant.HighContrast
                    ? theme.Colors.ColorNeutralForeground1
                    : mark.Custom ?? MarkColor(theme.Colors, mark.Color);
            return mark.Column is int column
                ? new ScrollMarkLook(color, MarkBorder + (column * width), width, ColumnMarkMinLength)
                : new ScrollMarkLook(color, MarkBorder, thickness - MarkBorder, LineMarkLength, LineMarkLength);
        };
    }

    // The named colors: the text colors of Fluent v9's ghost badge (react-badge's useBadgeStyles.styles.ts lines 148 to 172), and
    // its important one for Neutral (Issue #1310, question 4 of the seventh PR).
    private static Color MarkColor(FluentColors c, ScrollMarkColor color) =>
        color switch
        {
            ScrollMarkColor.Brand => c.ColorBrandForeground1,
            ScrollMarkColor.Danger => c.ColorPaletteRedForeground3,
            ScrollMarkColor.Warning => c.ColorPaletteYellowForeground2,
            ScrollMarkColor.Success => c.ColorPaletteGreenForeground3,
            ScrollMarkColor.Informative => c.ColorNeutralForeground3,
            _ => c.ColorNeutralForeground1,
        };

    // A label: body1 in colorNeutralForeground1 (WinUI's BodyTextBlockStyle, AnnotatedScrollBar.xaml line 14), with the gap to the
    // track at its side toward a vertical track (the right, the left where the text runs right to left) and below, toward a
    // horizontal track; the gap below keeps the labels of a vertical bar apart, and the one at the side those of a horizontal bar.
    private static Element AnnotatedLabel(ScrollLabel label)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        IReadOnlySignal<Locale>? locale = Localization.Locale.TryUse(out IReadOnlySignal<Locale>? found) ? found : null;
        Element box = Elements.Box(Elements.Text(label.Text));
        _ = Effect.Create(() =>
        {
            FluentTheme current = theme.Get();
            FluentTextStyle body = current.Typography.Body1;
            _ = box.Foreground(current.Colors.ColorNeutralForeground1).FontWeight(body.Weight).FontSize(body.FontSize).LineHeight(body.LineHeight);
        });
        _ = Effect.Create(() =>
        {
            bool rtl = locale is not null && Localization.DirectionOf(locale.Get()) == Direction.Rtl;
            _ = box.Padding(rtl ? AnnotatedLabelGap : 0, 0, rtl ? 0 : AnnotatedLabelGap, AnnotatedLabelGap);
        });
        return box;
    }

    // The detail label's frame, Fluent's tooltip as the slider's value tip draws it (Fluent.Slider.cs, useTooltipStyles.styles.ts):
    // colorNeutralBackground1, a border of 1 in colorTransparentStroke, the padding 4, 11, 6, and 11, the corners
    // borderRadiusMedium, and shadow8, at most 360 wide and at least 40 high with the content in the middle (WinUI's ToolTip,
    // AnnotatedScrollBar.xaml lines 48 to 54); the text body1Strong (WinUI's BaseTextBlockStyle, line 63, Issue #1310, question 3
    // of the seventh PR).
    private static Element DetailFrame(Element content)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element tip = Elements
            .Column(content)
            .JustifyContent(JustifyContent.Center)
            .Padding(11, 4, 11, 6)
            .Border(1, default(Color))
            .MaxWidth(DetailMaxWidth)
            .MinHeight(DetailMinHeight);
        Element wrap = Elements.Box(tip);
        _ = Effect.Create(() =>
        {
            FluentTheme current = theme.Get();
            FluentColors c = current.Colors;
            FluentTextStyle text = current.Typography.Body1Strong;
            float radius = current.Radii.BorderRadiusMedium;
            _ = wrap.CornerRadius(radius).Shadow(current.Shadows.Shadow8.Ambient);
            _ = tip.Background(c.ColorNeutralBackground1)
                .Foreground(c.ColorNeutralForeground1)
                .BorderPaint(c.ColorTransparentStroke)
                .CornerRadius(radius)
                .Shadow(current.Shadows.Shadow8.Key)
                .FontWeight(text.Weight)
                .FontSize(text.FontSize)
                .LineHeight(text.LineHeight);
        });
        return wrap;
    }
}
