namespace XylemUI.Theme.Fluent;

// The bubble of what the user said in a chat (design §13.1, "チャットの見本と吹き出し").
public static partial class Fluent
{
    // The part of the row a bubble leaves free at the start: the bubble takes at most 80 % of the row (design §13.1, decided in
    // Issue #2189's comment 8114802574).
    private const float ChatBubbleFreeFraction = 0.2f;

    /// <summary>
    /// Makes the bubble of what the user said in a chat, drawn as the user's message of Fluent's Copilot parts (design §13.1,
    /// "チャットの見本と吹き出し"): the content on <see cref="FluentColors.ColorNeutralBackground3"/> with every corner
    /// <see cref="FluentRadii.BorderRadiusXLarge"/>, <see cref="FluentSpacing.SpacingVerticalS"/> above and below and
    /// <see cref="FluentSpacing.SpacingHorizontalL"/> at the sides, in <see cref="FluentTypography.Body1"/> and
    /// <see cref="FluentColors.ColorNeutralForeground1"/>, with a border of <see cref="FluentColors.ColorTransparentStroke"/> that
    /// shows only in high contrast. The bubble sits at the end of the row and is at most 80 % of the row's width; the fifth left free
    /// is the row's first child, at its start, so a row laid out right to left (row P03b) puts it on the right and the bubble on the
    /// left. The content takes the bubble's width: a word wider than the bubble breaks inside it, and content of a fixed width
    /// wider than the bubble is cut at its padding box and corners. The answers of a chat are not put in a bubble.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent, such as the attachments above the text.</param>
    /// <returns>The row that holds the bubble, as wide as its parent.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ChatBubble(Element content)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();

        // The bubble may shrink below its content's least width (CSS's min-width: 0), and the content takes the bubble's width, so
        // that a word wider than the bubble breaks inside it, as Copilot's bubble does with overflow-wrap: anywhere
        // (UserMessage/useUserMessageStyles.styles.raw.js, lines 84 to 95). Content of a fixed width wider than the bubble is cut
        // at the bubble's padding box and its round corners, which the clip takes on each draw without a layer (design §5,
        // "角丸のクリップ"). Copilot never has such content: an attachment is at most 180 wide and the list of them wraps.
        Element bubble = Elements
            .Column(content)
            .AlignItems(AlignItems.Stretch)
            .FlexShrink(1)
            .MinWidth(0)
            .Overflow(XylemUI.Overflow.Hidden, XylemUI.Overflow.Hidden);

        // The row keeps a fifth of its width free at the start and puts the bubble at the end: the bubble shrinks into the rest, and
        // its text wraps there. The free box is the first child, so it stays at the start when the row is laid out right to left.
        Element root = Elements
            .Row(Elements.Box().WidthFraction(ChatBubbleFreeFraction).FlexShrink(0), bubble)
            .JustifyContent(JustifyContent.SpaceBetween)
            .AlignItems(AlignItems.Start)
            .WidthFraction(1);
        _ = Effect.Create(() =>
        {
            FluentTheme current = theme.Get();
            FluentColors c = current.Colors;
            FluentTextStyle text = current.Typography.Body1;
            _ = bubble
                .Padding(current.Spacing.SpacingHorizontalL, current.Spacing.SpacingVerticalS)
                .CornerRadius(current.Radii.BorderRadiusXLarge)
                .Background(new Paint(c.ColorNeutralBackground3))
                .Border(current.Sizes.StrokeWidths.StrokeWidthThin, new Paint(c.ColorTransparentStroke))
                .FontSize(text.FontSize)
                .LineHeight(text.LineHeight)
                .FontWeight(text.Weight)
                .Foreground(c.ColorNeutralForeground1);
        });
        return root;
    }
}
