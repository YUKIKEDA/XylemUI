using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent timeline (row B6, design §13.1, "残りの 5 つのテーマだけの部品"): a theme-only part with no source in Fluent v9, laid out
// as Ant Design 6.7.4's Timeline (components/timeline/Timeline.tsx, an ordered list of Steps of type "dot"; style/index.ts lines 253,
// 257, and 264) and MUI v9.6.0's (packages/mui-lab/src/Timeline) in Fluent v9's tokens.
public static partial class Fluent
{
    // The marker: a dot of 10 (Ant Design's itemHeadSize) or an icon of 16 (D5), in a gutter as wide as the icon so that the rail
    // stays in one place whichever an item has.
    private const float TimelineDot = 10;
    private const float TimelineIcon = 16;

    /// <summary>
    /// Makes a timeline (design §13.1, "残りの 5 つのテーマだけの部品"; the owner's decisions of questions 14 and 15, 2026-12-21): its
    /// items (<see cref="TimelineItem"/>) from top to bottom, 20 apart (spacingVerticalXL, D5), which assistive technology reads as a
    /// list of items, as Ant Design's <c>ol</c> and MUI's <c>ul</c>. Items that change come into it with <c>For</c>
    /// (<see cref="ElementExtensions.For{T, TKey}(Element, IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Func{IReadOnlySignal{T}, Element})"/>);
    /// it is not virtualized.
    /// </summary>
    /// <param name="items">The items, each a node of the current tree with no parent; none to fill it with <c>For</c>.</param>
    /// <returns>The timeline.</returns>
    /// <exception cref="ArgumentException">An item is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Timeline(params ReadOnlySpan<Element> items)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element list = Elements.Column(items).PartAccessible(new AccessibilityInfo { Role = SemanticsRole.List });

        // Compared with the values the part wrote last, not with the node's: the list is the element the app receives, so a gap the
        // app chained on it stays at a light and dark switch (PR #1573's review).
        float gap = -1;
        _ = Effect.Create(() =>
        {
            float now = theme.Get().Spacing.SpacingVerticalXL;
            if (now != gap)
            {
                gap = now;
                _ = list.Gap(now);
            }
        });
        return list;
    }

    /// <summary>
    /// Makes a timeline item (design §13.1, "残りの 5 つのテーマだけの部品"; the owner's decisions of questions 15 and 16 and of D5 and
    /// D8, 2026-12-21): the marker, a dot of 10 in colorBrandBackground or the severity's color, or the icon at 16 in that color,
    /// centered on the first line; the rail of 2 (strokeWidthThick) in colorNeutralStroke2 from the item before to the item after,
    /// none before the first or after the last; and 12 after the rail (spacingHorizontalM) the time in Caption1 and
    /// colorNeutralForeground2, the title in Body1Strong and colorNeutralForeground1, and the content in Body1. With
    /// <see cref="TimelineTimePosition.Opposite"/> the time goes on the other side of the rail, the two sides as wide as each other.
    /// Assistive technology reads it as an item of the list, its time, title, and content in turn; the marker is a look alone.
    /// </summary>
    /// <param name="options">What it says and shows.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The severity or the time's position is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">The title is empty, or the content is no node, is of another window, or has a
    /// parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element TimelineItem(TimelineItemOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        CheckNotEmpty(options.Title, nameof(options), "The title is empty.");
        if (options.Severity > InfoSeverity.Error || options.TimePosition > TimelineTimePosition.Opposite)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The severity and the time's position are values of their enums.");
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        return new TimelineItemDress(theme, options).Element;
    }

    // The item's look: the gutter's draw function is swapped between two made once when the theme changes, so that the rail is drawn
    // again in the new values.
    private sealed class TimelineItemDress
    {
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private readonly Element _root;
        private readonly float _markerSize;
        private float _markerTop;
        private float _gap;
        private float _rail;
        private Color _railColor;
        private bool _flip;

        public TimelineItemDress(IReadOnlySignal<FluentTheme> theme, TimelineItemOptions options)
        {
            (_one, _other) = (Paint, PaintAgain);
            bool opposite = options.TimePosition == TimelineTimePosition.Opposite;
            InfoSeverity? severity = options.Severity;
            Element title = Elements.Text(options.Title);
            Element? time = options.Time is { } t ? Elements.Text(t) : null;
            Element? content = options.Content?.Invoke();

            _markerSize = options.Icon is null ? TimelineDot : TimelineIcon;
            Element marker = options.Icon is { } glyph
                ? Primitive.Icon(glyph, TimelineIcon)
                : Elements.Box().Width(TimelineDot).Height(TimelineDot).CornerRadius(TimelineDot / 2);
            Element gutter = Elements.Column(marker).Width(TimelineIcon).FlexShrink(0).AlignItems(AlignItems.Center).Draw(_one);

            var lines = new List<Element>(3);
            if (time is { } above && !opposite)
            {
                lines.Add(above);
            }

            lines.Add(title);
            if (content is { } c)
            {
                lines.Add(c);
            }

            Element body = Elements.Column([.. lines]).AlignItems(AlignItems.FlexStart);
            Element? timeColumn = opposite && time is { } aside ? Elements.Column(aside).AlignItems(AlignItems.FlexEnd) : null;
            _root = opposite
                ? Elements.Grid([Track.Fr(1), Track.Px(TimelineIcon), Track.Fr(1)], [Track.Auto], timeColumn ?? Elements.Box(), gutter, body)
                : Elements.Row(gutter, body.FlexGrow(1).MinWidth(0));
            _ = _root.PartAccessible(new AccessibilityInfo { Role = SemanticsRole.ListItem });

            // Compared with the values the part wrote last, not with the nodes': the item is the element the app receives and the
            // content is the app's, so a gap or a text style the app chained on them stays at a light and dark switch (PR #1573's
            // review).
            (float Gap, float Between, FluentTextStyle Time, FluentTextStyle Title, FluentTextStyle Body) last = (-1, -1, default, default, default);
            _ = Effect.Create(() =>
            {
                FluentTheme current = theme.Get();
                FluentColors colors = current.Colors;
                FluentTypography type = current.Typography;
                (float Gap, float Between, FluentTextStyle Time, FluentTextStyle Title, FluentTextStyle Body) now = (
                    current.Spacing.SpacingVerticalXL,
                    current.Spacing.SpacingHorizontalM,
                    type.Caption1,
                    type.Body1Strong,
                    type.Body1
                );
                if (now != last)
                {
                    last = now;
                    _ = _root.Gap(now.Between);
                    _ = time?.FontSize(now.Time.FontSize).LineHeight(now.Time.LineHeight).FontWeight(now.Time.Weight);
                    _ = title.FontSize(now.Title.FontSize).LineHeight(now.Title.LineHeight).FontWeight(now.Title.Weight);
                    _ = content?.FontSize(now.Body.FontSize).LineHeight(now.Body.LineHeight).FontWeight(now.Body.Weight);

                    // The marker is centered on the first line: the time's above the title, else the title's. The time on the
                    // other side is centered on the title's line too.
                    float first = time is not null && !opposite ? now.Time.LineHeight : now.Title.LineHeight;
                    _markerTop = (first - _markerSize) / 2;
                    _ = marker.Margin(0, _markerTop, 0, 0);
                    _ = timeColumn?.Margin(0, (now.Title.LineHeight - now.Time.LineHeight) / 2, 0, 0);
                }

                // Forced colors make the marker CanvasText, whatever its severity: the brand's fill is Canvas there.
                Color tint =
                    current.Variant == ThemeVariant.HighContrast ? colors.ColorNeutralForeground1
                    : severity is { } s ? SeverityGlyphColor(colors, s)
                    : colors.ColorBrandBackground;
                _ = options.Icon is null ? marker.Background(tint) : marker.Foreground(tint);
                _ = time?.Foreground(colors.ColorNeutralForeground2);
                _ = title.Foreground(colors.ColorNeutralForeground1);
                _ = content?.Foreground(colors.ColorNeutralForeground1);
                (_gap, _rail, _railColor) = (now.Gap, current.Sizes.StrokeWidths.StrokeWidthThick, colors.ColorNeutralStroke2);
                _flip = !_flip;
                _ = gutter.Draw(_flip ? _other : _one);
            });
        }

        public Element Element => _root;

        private void PaintAgain(DrawingContext context, Rect box) => Paint(context, box);

        // The rail: up from the marker across the gap to the item before, and down from the marker to the item's end, where the
        // gap to the next item's rail begins.
        private void Paint(DrawingContext context, Rect box)
        {
            (bool before, bool after) = ThemeLayout.Siblings(_root);
            float x = box.X + ((box.Width - _rail) / 2);
            float top = box.Y + _markerTop;
            if (before)
            {
                context.FillLine(x, box.Y - _gap, _rail, _gap + top - box.Y, LineAxis.Width, _railColor);
            }

            if (after)
            {
                float bottom = top + _markerSize;
                context.FillLine(x, bottom, _rail, box.Y + box.Height - bottom, LineAxis.Width, _railColor);
            }
        }
    }
}
