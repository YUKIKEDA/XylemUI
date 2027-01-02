using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent description list (row B6, design §13.1, "残りの 5 つのテーマだけの部品"): a theme-only part with no source in Fluent v9,
// in Fluent v9's tokens. Its horizontal form lines the values up beside a column of keys, as Ant Design's bordered horizontal
// descriptions; its stacked form is laid out as libadwaita 1.7.0's property rows (stylesheet/widgets/_lists.scss lines 161 to 171;
// adw-action-row.c lines 53 to 55).
//
// An item is made before its list, and For adds items later, so an item does not know the list's form; it takes it from its parent:
// - Its columns are a subgrid. In the horizontal list, a grid, they are the list's two columns; in the stacked list, a column, a
//   subgrid has no parent grid and falls back to one automatic column, which puts the value below the key.
// - Its key has no text style of its own and inherits the one the list has for keys. The value's Body1 is on a box around the value.
public static partial class Fluent
{
    /// <summary>
    /// Makes a description list with the keys in a column beside the values, as
    /// <see cref="DescriptionList(DescriptionListOptions, ReadOnlySpan{Element})"/> with no options.
    /// </summary>
    /// <param name="items">The items, each a node of the current tree with no parent; none to fill it with <c>For</c>.</param>
    /// <returns>The list.</returns>
    /// <exception cref="ArgumentException">An item is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DescriptionList(params ReadOnlySpan<Element> items) => DescriptionList(null, items);

    /// <summary>
    /// Makes a description list (design §13.1, "残りの 5 つのテーマだけの部品"; the owner's decisions of questions 3, 17, and 18 and of
    /// D6 and D7, 2026-12-21): its items (<see cref="DescriptionItem(string, Element)"/>) from top to bottom, 16 apart
    /// (spacingVerticalL), which assistive technology reads as a list of items. Items that change come into it with <c>For</c>. An
    /// app that lets the person copy the values puts the list in a selection area (design §4.10).
    /// </summary>
    /// <param name="options">Where the values go; <see langword="null"/> for beside their keys.</param>
    /// <param name="items">The items, each a node of the current tree with no parent; none to fill it with <c>For</c>.</param>
    /// <returns>The list.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The layout is not a value of <see cref="DescriptionListLayout"/>, or the largest
    /// width of the keys is negative or not a finite number.</exception>
    /// <exception cref="ArgumentException">An item is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DescriptionList(DescriptionListOptions? options, params ReadOnlySpan<Element> items)
    {
        options ??= new DescriptionListOptions();
        if (options.Layout is not (DescriptionListLayout.Horizontal or DescriptionListLayout.Stacked))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Layout, "The layout is not a value of DescriptionListLayout.");
        }

        if (options.MaxKeyWidth is { } width && !(width >= 0 && float.IsFinite(width)))
        {
            throw new ArgumentOutOfRangeException(nameof(options), width, "The largest width of the keys is negative or not a finite number.");
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        bool stacked = options.Layout == DescriptionListLayout.Stacked;
        Element list = stacked
            ? Elements.Column(items).AlignItems(AlignItems.FlexStart)
            : Elements.Grid([options.MaxKeyWidth is { } limit ? Track.FitContent(limit) : Track.Auto, Track.Fr(1)], [], items);
        _ = list.PartAccessible(new AccessibilityInfo { Role = SemanticsRole.List });

        // Compared with the values the part wrote last, not with the node's: the list is the element the app receives, so a gap the
        // app chained on it stays at a light and dark switch (PR #1573's review).
        (float Column, float Row, FluentTextStyle Key) last = (-1, -1, default);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            (float Column, float Row, FluentTextStyle Key) now = (
                t.Spacing.SpacingHorizontalS,
                t.Spacing.SpacingVerticalL,
                stacked ? t.Typography.Caption1 : t.Typography.Body1
            );
            if (now != last)
            {
                last = now;
                _ = stacked ? list.Gap(now.Row) : ThemeLayout.GridGaps(list, now.Column, now.Row);

                // The style of the keys, which inherit it.
                _ = list.FontSize(now.Key.FontSize).LineHeight(now.Key.LineHeight).FontWeight(now.Key.Weight);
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
    /// Makes an item of a description list (design §13.1, "残りの 5 つのテーマだけの部品"): the key in colorNeutralForeground2 and the
    /// value, such as a text, a link, or a chip, in Body1 and colorNeutralForeground1 unless it sets its own, with no colon after the
    /// key (D6). The list says where the value goes: 8 beside the key (spacingHorizontalS), the first line of both on one baseline
    /// and the key in Body1, or 2 below it (spacingVerticalXXS), the key in Caption1. Assistive technology reads it as an item of the
    /// list, which takes its name from the key and the value in turn.
    /// </summary>
    /// <param name="key">The key; not empty.</param>
    /// <param name="value">The value, a node of the current tree with no parent.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty, or the value is no node, is of another window, or has a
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

        // The box carries the value's text style, and keeps the value at its own width at the start of the column.
        Element valueBox = Elements.Column(value).AlignItems(AlignItems.FlexStart);
        Element item = Elements
            .Grid([Track.Subgrid()], [], keyText, valueBox)
            .GridColumn(1, span: 2)
            .AlignItems(AlignItems.Baseline)
            .PartAccessible(new AccessibilityInfo { Role = SemanticsRole.ListItem });

        // Compared with the values the part wrote last, not with the node's: the item is the element the app receives, so a gap the
        // app chained on it stays at a light and dark switch (PR #1573's review).
        (float Column, float Row, FluentTextStyle Value) last = (-1, -1, default);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            (float Column, float Row, FluentTextStyle Value) now = (t.Spacing.SpacingHorizontalS, t.Spacing.SpacingVerticalXXS, t.Typography.Body1);
            if (now != last)
            {
                last = now;

                // Both gaps are the item's own, so that a gap the app chains on the list moves the items apart and not the values
                // from the keys.
                _ = ThemeLayout.GridGaps(item, now.Column, now.Row);
                _ = valueBox.FontSize(now.Value.FontSize).LineHeight(now.Value.LineHeight).FontWeight(now.Value.Weight);
            }

            // The value takes the item's color, as a text, a link, or a chip in it does.
            _ = item.Foreground(c.ColorNeutralForeground1);
            _ = keyText.Foreground(c.ColorNeutralForeground2);
        });
        return item;
    }
}
