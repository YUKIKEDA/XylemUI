namespace XylemUI.Theme.Fluent;

// The Fluent description list (row B6, design §13.1, "残りの 5 つのテーマだけの部品"): a theme-only part with no source in Fluent v9,
// laid out as libadwaita 1.7.0's property rows (stylesheet/widgets/_lists.scss lines 161 to 171; adw-action-row.c lines 53 to 55)
// in Fluent v9's tokens. The form with the keys in a column beside the values comes after row P02f2's subgrid (Issue #1528).
public static partial class Fluent
{
    /// <summary>
    /// Makes a description list (design §13.1, "残りの 5 つのテーマだけの部品"; the owner's decisions of questions 3, 17, and 18 and of
    /// D6, 2026-12-21): its items (<see cref="DescriptionItem(string, Element)"/>) from top to bottom, 16 apart (spacingVerticalL),
    /// which assistive technology reads as a list of items. Items that change come into it with <c>For</c>. An app that lets the
    /// person copy the values puts the list in a selection area (design §4.10).
    /// </summary>
    /// <param name="items">The items, each a node of the current tree with no parent; none to fill it with <c>For</c>.</param>
    /// <returns>The list.</returns>
    /// <exception cref="ArgumentException">An item is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DescriptionList(params ReadOnlySpan<Element> items)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element list = Elements.Column(items).AlignItems(AlignItems.FlexStart).Accessible(new AccessibilityInfo { Role = SemanticsRole.List });

        // Compared with the values the part wrote last, not with the node's: the list is the element the app receives, so a gap the
        // app chained on it stays at a light and dark switch (PR #1573's review).
        float gap = -1;
        _ = Effect.Create(() =>
        {
            float now = theme.Get().Spacing.SpacingVerticalL;
            if (now != gap)
            {
                gap = now;
                _ = list.Gap(now);
            }
        });
        return list;
    }

    /// <summary>
    /// Makes an item of a description list of a text value, as <see cref="DescriptionItem(string, Element)"/> lays out an element,
    /// the value in the item's Body1 and colorNeutralForeground1.
    /// </summary>
    /// <param name="key">The key; not empty.</param>
    /// <param name="value">The value.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DescriptionItem(string key, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        CheckNotEmpty(key, nameof(key), "The key is empty.");
        return DescriptionItemOf(key, Elements.Text(value));
    }

    /// <summary>
    /// Makes an item of a description list (design §13.1, "残りの 5 つのテーマだけの部品"): the key in Caption1 and
    /// colorNeutralForeground2, and 2 below it (spacingVerticalXXS, D6) the value, such as a text, a link, or a chip, in Body1 and colorNeutralForeground1 unless it sets its own, with no colon
    /// after the key, as libadwaita's property row. Assistive technology reads it as an item of the list, which takes its name from
    /// the key and the value in turn.
    /// </summary>
    /// <param name="key">The key; not empty.</param>
    /// <param name="value">The value, a node of the current tree with no parent.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty, or the value is no node, is of another tree, or has a
    /// parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DescriptionItem(string key, Element value)
    {
        CheckNotEmpty(key, nameof(key), "The key is empty.");
        return DescriptionItemOf(key, value);
    }

    private static Element DescriptionItemOf(string key, Element value)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element keyText = Elements.Text(key);
        Element item = Elements
            .Column(keyText, value)
            .AlignItems(AlignItems.FlexStart)
            .Accessible(new AccessibilityInfo { Role = SemanticsRole.ListItem });

        // Compared with the values the part wrote last, not with the node's: the item is the element the app receives, so a gap or a
        // text style the app chained on it stays at a light and dark switch (PR #1573's review).
        (float Gap, FluentTextStyle Key, FluentTextStyle Value) last = (-1, default, default);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            (float Gap, FluentTextStyle Key, FluentTextStyle Value) now = (t.Spacing.SpacingVerticalXXS, t.Typography.Caption1, t.Typography.Body1);
            if (now != last)
            {
                last = now;
                _ = item.Gap(now.Gap);
                _ = keyText.FontSize(now.Key.FontSize).LineHeight(now.Key.LineHeight).FontWeight(now.Key.Weight);
                _ = item.FontSize(now.Value.FontSize).LineHeight(now.Value.LineHeight).FontWeight(now.Value.Weight);
            }

            // The value takes the item's text style and color, as a text, a link, or a chip in it does.
            _ = item.Foreground(c.ColorNeutralForeground1);
            _ = keyText.Foreground(c.ColorNeutralForeground2);
        });
        return item;
    }
}
