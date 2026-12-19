using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// Fluent's tooltip (design §13.1, "Tooltip"): the board that Fluent v9 draws its tooltip on (react-tooltip/library/src/components/
// Tooltip/useTooltipStyles.styles.ts lines 18 to 37), which the slider's value tip and the annotated scroll bar's detail label use too.
public static partial class Fluent
{
    // The board's width at most, Fluent v9's maxWidth (useTooltipStyles.styles.ts line 21).
    private const float TooltipMaxWidth = 240;

    /// <summary>
    /// Gets the frame <see cref="FluentRoot.Wrap"/> provides under <see cref="Primitive.TooltipFrame"/>: Fluent's board around a
    /// tooltip's content (<see cref="TooltipBoard"/>), in <c>caption1</c>, at most 240 wide, in the theme where the tooltip shows.
    /// </summary>
    internal static Func<Element, Element> TooltipFrame { get; } =
        static content =>
            TooltipBoard(FluentTheme.UseForControl(), Elements.Box(content).MaxWidth(TooltipMaxWidth), static theme => theme.Typography.Caption1);

    /// <summary>
    /// Shows Fluent's tooltip for the node (design §13.1, "Tooltip"): <see cref="Primitive.Tooltip(Element, Func{Element},
    /// TooltipOptions?)"/> with the content on Fluent's board, in <c>caption1</c>, at most 240 wide (useTooltipStyles.styles.ts lines
    /// 18 to 37), as WinUI's ToolTip and Fluent v9's Tooltip put the app's content on the theme's board. It shows and hides as the
    /// primitive's does. Under <see cref="FluentRoot.Wrap"/>, the primitive's tooltip has the same board; this one has it wherever
    /// Fluent's theme is provided.
    /// </summary>
    /// <param name="anchor">The node the tooltip is for.</param>
    /// <param name="content">The tooltip's content, made each time it shows.</param>
    /// <param name="options">When it shows and hides, where it goes, and how it moves; the defaults when <see langword="null"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element Tooltip(Element anchor, Func<Element> content, TooltipOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        _ = FluentTheme.UseForControl();
        return Primitive.TooltipFrame.Provide(TooltipFrame, () => Primitive.Tooltip(anchor, content, options));
    }

    /// <summary>
    /// Shows Fluent's tooltip of a text for the node (design §13.1, "Tooltip"): <see cref="Tooltip(Element, Func{Element},
    /// TooltipOptions?)"/> with the text as its content.
    /// </summary>
    /// <param name="anchor">The node the tooltip is for.</param>
    /// <param name="text">The tooltip's text.</param>
    /// <param name="options">When it shows and hides, where it goes, and how it moves; the defaults when <see langword="null"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element Tooltip(Element anchor, string text, TooltipOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Tooltip(anchor, () => Elements.Text(text), options);
    }

    /// <summary>
    /// Puts a tooltip's content on Fluent's board (useTooltipStyles.styles.ts lines 18 to 37): <c>colorNeutralBackground1</c> with
    /// the text in <c>colorNeutralForeground1</c>, a border of 1 in <c>colorTransparentStroke</c>, the padding 4, 11, 6, and 11,
    /// the corners <c>borderRadiusMedium</c>, and <c>shadow8</c>'s two shadows (lines 33 to 36). A node holds one shadow, so the
    /// board is wrapped in a box of its size that casts the ambient one, under the board's key one (PR #1143's question 6).
    /// </summary>
    /// <param name="theme">The theme the board follows.</param>
    /// <param name="board">The board's node, which holds the content and lays it out; the padding and the border are set here.</param>
    /// <param name="text">The style of the board's text, from the theme.</param>
    /// <returns>The box that holds the board.</returns>
    internal static Element TooltipBoard(IReadOnlySignal<FluentTheme> theme, Element board, Func<FluentTheme, FluentTextStyle> text)
    {
        _ = board.Padding(11, 4, 11, 6).Border(1, default(Color));
        Element wrap = Elements.Box(board);
        _ = Effect.Create(() =>
        {
            FluentTheme current = theme.Get();
            FluentColors c = current.Colors;
            FluentTextStyle style = text(current);
            float radius = current.Radii.BorderRadiusMedium;
            _ = wrap.CornerRadius(radius).Shadow(current.Shadows.Shadow8.Ambient);
            _ = board
                .Background(c.ColorNeutralBackground1)
                .Foreground(c.ColorNeutralForeground1)
                .BorderPaint(c.ColorTransparentStroke)
                .CornerRadius(radius)
                .Shadow(current.Shadows.Shadow8.Key)
                .FontWeight(style.Weight)
                .FontSize(style.FontSize)
                .LineHeight(style.LineHeight);
        });
        return wrap;
    }
}
