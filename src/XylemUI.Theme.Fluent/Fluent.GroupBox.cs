using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent group box.
public static partial class Fluent
{
    /// <summary>
    /// Makes a group box (<see cref="Primitive.GroupBox(Element, Element)"/>) in the frame of Fluent's outline card (design §13.1,
    /// "GroupBox の値"; the owner's decision of row B3's question 6 on Issue #1089): a border of <c>strokeWidthThin</c> in
    /// <c>colorNeutralStroke1</c> with corners of <c>borderRadiusMedium</c> around a padding of 12, the header at the top inside it
    /// in body1Strong, and 12 between the header and the content. The border takes its width from the padding, as Fluent's border
    /// takes no room. A disabled group box draws its text in <c>colorNeutralForegroundDisabled</c> and its border in
    /// <c>colorNeutralStrokeDisabled</c>. The density changes none of the sizes.
    /// </summary>
    /// <param name="header">The header: a node of the current tree with no parent, usually an <see cref="Primitive.AccessText"/>.</param>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <returns>The group box.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    /// <exception cref="ArgumentException">The header or the content is no node, is of another window, or has a parent.</exception>
    [UiThreadOnly]
    public static Element GroupBox(Element header, Element content)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element group = Primitive.GroupBox(header, content, out Element title);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            float stroke = t.Sizes.StrokeWidths.StrokeWidthThin;
            FluentTextStyle strong = t.Typography.Body1Strong;

            // useCardStyles.styles.ts lines 43 to 44 and 164: the medium card's padding and gap; lines 62, 165, and 257 to 262: the
            // outline's border, corners, and fill; line 49 and lines 72 to 75: its text, and the disabled colors.
            _ = group
                .Padding(GroupBoxSizes.Padding - stroke)
                .Gap(GroupBoxSizes.Padding)
                .Border(stroke, c.ColorNeutralStroke1)
                .CornerRadius(t.Radii.BorderRadiusMedium)
                .Background(c.ColorTransparentBackground)
                .Foreground(c.ColorNeutralForeground1)
                .Disabled(new PaintStyle { BorderPaint = c.ColorNeutralStrokeDisabled, Foreground = c.ColorNeutralForegroundDisabled });

            // react-label's medium and semibold (useLabelStyles.styles.ts lines 39 to 52).
            _ = title.FontSize(strong.FontSize).LineHeight(strong.LineHeight).FontWeight(strong.Weight);
        });
        return group;
    }

    // The group box's sizes. The density changes none of them (design §13.1, round 2's question 11).
    private static class GroupBoxSizes
    {
        // useCardStyles.styles.ts line 164: the medium card's --fui-Card--size, its padding and its gap.
        public const float Padding = 12;
    }
}
