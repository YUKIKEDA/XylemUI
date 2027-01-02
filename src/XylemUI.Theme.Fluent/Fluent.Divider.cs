using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent divider (design §13.1, "区切り線").
public static partial class Fluent
{
    // Fluent's lengths of a divider (useDividerStyles.styles.ts lines 13 to 16): the room between the content and the lines, the
    // inset at both ends, and the line before the content at the start (after it at the end).
    private const float DividerContentSpacing = 12;
    private const float DividerInset = 12;
    private const float DividerEndLength = 8;

    /// <summary>
    /// Makes a divider with no content, drawn as Fluent v9's (design §13.1, "区切り線"): a line of
    /// <see cref="FluentStrokeWidths.StrokeWidthThin"/> across the width (horizontal), or down the height, at least 20 (vertical).
    /// To assistive technology it is a separator of its orientation.
    /// </summary>
    /// <param name="appearance">The look, which sets the line's color.</param>
    /// <param name="vertical">Whether the line runs from top to bottom.</param>
    /// <param name="inset">Whether 12 is left at both ends of the line.</param>
    /// <returns>The divider.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="appearance"/> is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Divider(DividerAppearance appearance = DividerAppearance.Default, bool vertical = false, bool inset = false)
    {
        CheckDivider(appearance, DividerAlignment.Center);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element root;
        Element line;
        if (vertical)
        {
            // Fluent's vertical divider is at least 20 high (useDividerStyles.styles.ts line 193), and its inset is a margin above and
            // below (line 210), so the line is the root itself.
            root = line = Elements.Box().MinHeight(20);
            if (inset)
            {
                _ = root.Margin(0, DividerInset);
            }
        }
        else
        {
            // The horizontal divider is as wide as its parent (line 130), and its inset is a padding at both ends (line 147).
            line = Elements.Box();
            root = Elements.Box(line).WidthFraction(1);
            if (inset)
            {
                _ = root.Padding(DividerInset, 0);
            }
        }

        SeparatorOf(root, vertical);
        _ = line.PixelThickness(vertical ? LineAxis.Width : LineAxis.Height);
        _ = Effect.Create(() =>
        {
            FluentTheme current = theme.Get();
            float stroke = current.Sizes.StrokeWidths.StrokeWidthThin;
            _ = (vertical ? line.Width(stroke) : line.Height(stroke)).Background(DividerLine(current.Colors, appearance));
        });
        return root;
    }

    /// <summary>
    /// Makes a divider with content, drawn as Fluent v9's (design §13.1, "区切り線"): the content in
    /// <see cref="FluentTypography.Caption1"/> with a line of <see cref="FluentStrokeWidths.StrokeWidthThin"/> on each side, 12 from
    /// it, each line at least 8 long. The lines fill the room the content leaves; at the start or the end the line before (after)
    /// the content is 8. A vertical divider is at least 84 high. To assistive technology it is a separator of its orientation, named
    /// by the content's text.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="appearance">The look, which sets the colors of the lines and of the content.</param>
    /// <param name="alignment">Where the content sits along the line.</param>
    /// <param name="vertical">Whether the lines run from top to bottom.</param>
    /// <param name="inset">Whether 12 is left at both ends.</param>
    /// <returns>The divider.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Divider(
        Element content,
        DividerAppearance appearance = DividerAppearance.Default,
        DividerAlignment alignment = DividerAlignment.Center,
        bool vertical = false,
        bool inset = false
    )
    {
        CheckDivider(appearance, alignment);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();

        // Fluent's lines are the ::before and ::after of a flex row that grow with a minimum of 8 (useDividerStyles.styles.ts lines
        // 34 to 44 and 135 to 141). Here the root is a row (a column when vertical) of the content alone, which keeps room for a line
        // of 8 and the spacing of 12 at each end and puts the content at the start, the center, or the end of the rest; the root's
        // draw function draws each line from the root's end to 12 from the content, whose size the content's layout size gives. A
        // row needs no grid's layout code. Each line is drawn across the middle moved down to a whole pixel, since the center of a
        // line of 16 put a line of 1 across two rows of pixels at half their color, which the golden showed as no line.
        float room = DividerEndLength + DividerContentSpacing;
        float end = inset ? DividerInset : 0;
        Element middle = Elements.Box(content);
        var size = new LayoutSizeState();
        _ = middle.LayoutSize(size);
        JustifyContent place = alignment switch
        {
            DividerAlignment.Start => JustifyContent.Start,
            DividerAlignment.End => JustifyContent.End,
            _ => JustifyContent.Center,
        };
        Element root;
        if (vertical)
        {
            // The vertical inset is a margin above and below (line 210), out of the root's box.
            root = Elements.Column(middle).JustifyContent(place).AlignItems(AlignItems.Center).Padding(0, room, 0, room).MinHeight(84);
            if (inset)
            {
                _ = root.Margin(0, DividerInset);
            }

            end = 0;
        }
        else
        {
            root = Elements.Row(middle).JustifyContent(place).AlignItems(AlignItems.Center).Padding(end + room, 0, end + room, 0).WidthFraction(1);
        }

        var lines = new DividerLines(theme, appearance, alignment, vertical, end, size);
        SeparatorOf(root, vertical);
        _ = root.LabelledBy(middle).Draw(lines.First);
        bool flip = false;
        _ = Effect.Create(() =>
        {
            FluentTheme current = theme.Get();
            FluentColors c = current.Colors;
            FluentTextStyle text = current.Typography.Caption1;
            _ = root.FontSize(text.FontSize).LineHeight(text.LineHeight).FontWeight(text.Weight).Foreground(DividerText(c, appearance));

            // A node is drawn again when its draw function changes: the lines swap theirs when the theme or the content's size
            // changes.
            _ = size.Size.Get();
            flip = !flip;
            _ = root.Draw(flip ? lines.Again : lines.First);
        });
        return root;
    }

    // The two lines of a divider with content, drawn by the root's draw function. Two functions draw them the same, so that an
    // effect can swap the root's function to draw them again.
    private sealed class DividerLines
    {
        private readonly IReadOnlySignal<FluentTheme> _theme;
        private readonly DividerAppearance _appearance;
        private readonly DividerAlignment _alignment;
        private readonly bool _vertical;
        private readonly float _end;
        private readonly LayoutSizeState _content;

        public DividerLines(
            IReadOnlySignal<FluentTheme> theme,
            DividerAppearance appearance,
            DividerAlignment alignment,
            bool vertical,
            float end,
            LayoutSizeState content
        )
        {
            (_theme, _appearance, _alignment, _vertical, _end, _content) = (theme, appearance, alignment, vertical, end, content);
            First = Draw;
            Again = DrawAgain;
        }

        public DrawFunc First { get; }

        public DrawFunc Again { get; }

        private void Draw(DrawingContext context, Rect box) => Lines(context, box);

        private void DrawAgain(DrawingContext context, Rect box) => Lines(context, box);

        // The lines along the root's box: from its start (past the inset) to 12 before the content, and from 12 after the content to
        // its end. The content sits where the row's justification put it in the room between the root's paddings.
        private void Lines(DrawingContext context, Rect box)
        {
            FluentTheme theme = _theme.Get();
            float stroke = theme.Sizes.StrokeWidths.StrokeWidthThin;
            Color color = DividerLine(theme.Colors, _appearance);
            Size content = _content.Size.Get();
            float from = _vertical ? box.Y : box.X;
            float length = _vertical ? box.Height : box.Width;
            float extent = _vertical ? content.Height : content.Width;
            float room = DividerEndLength + DividerContentSpacing;
            float start = from + _end + room;
            float free = length - (2 * (_end + room)) - extent;
            float at = _alignment switch
            {
                DividerAlignment.Start => start,
                DividerAlignment.End => start + free,
                _ => start + (free / 2),
            };
            float before = MathF.Round(at - DividerContentSpacing);
            float after = MathF.Round(at + extent + DividerContentSpacing);
            float first = from + _end;
            float last = from + length - _end;
            if (_vertical)
            {
                float x = box.X + MathF.Floor((box.Width - stroke) / 2);
                context.FillLine(x, first, stroke, MathF.Max(0, before - first), LineAxis.Width, color);
                context.FillLine(x, after, stroke, MathF.Max(0, last - after), LineAxis.Width, color);
            }
            else
            {
                float y = box.Y + MathF.Floor((box.Height - stroke) / 2);
                context.FillLine(first, y, MathF.Max(0, before - first), stroke, LineAxis.Height, color);
                context.FillLine(after, y, MathF.Max(0, last - after), stroke, LineAxis.Height, color);
            }
        }
    }

    // The separator Fluent's root is (useDivider.ts lines 42 to 50): role separator with aria-orientation.
    private static void SeparatorOf(Element root, bool vertical) =>
        _ = root.PartAccessible(
            new AccessibilityInfo
            {
                Role = SemanticsRole.Separator,
                Orientation = vertical ? SemanticsOrientation.Vertical : SemanticsOrientation.Horizontal,
            }
        );

    // The line's color of each appearance (useDividerStyles.styles.ts lines 81 to 124).
    private static Color DividerLine(FluentColors c, DividerAppearance appearance) =>
        appearance switch
        {
            DividerAppearance.Brand => c.ColorBrandStroke1,
            DividerAppearance.Strong => c.ColorNeutralStroke1,
            DividerAppearance.Subtle => c.ColorNeutralStroke3,
            _ => c.ColorNeutralStroke2,
        };

    // The content's color of each appearance (the same lines).
    private static Color DividerText(FluentColors c, DividerAppearance appearance) =>
        appearance switch
        {
            DividerAppearance.Brand => c.ColorBrandForeground1,
            DividerAppearance.Strong => c.ColorNeutralForeground1,
            DividerAppearance.Subtle => c.ColorNeutralForeground3,
            _ => c.ColorNeutralForeground2,
        };

    private static void CheckDivider(DividerAppearance appearance, DividerAlignment alignment)
    {
        if (appearance is < DividerAppearance.Default or > DividerAppearance.Subtle)
        {
            throw new ArgumentOutOfRangeException(nameof(appearance), appearance, "The appearance is not a value of DividerAppearance.");
        }

        if (alignment is < DividerAlignment.Center or > DividerAlignment.End)
        {
            throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "The alignment is not a value of DividerAlignment.");
        }
    }
}
