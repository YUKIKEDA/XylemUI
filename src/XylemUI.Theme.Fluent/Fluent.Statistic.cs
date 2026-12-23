using XylemUI.Text;

namespace XylemUI.Theme.Fluent;

// The Fluent statistic (row B6, design §13.1, "残りの 5 つのテーマだけの部品"): a theme-only part with no source in Fluent v9, laid out
// as Ant Design 6.7.4's Statistic (components/statistic/Statistic.tsx lines 176 to 206) in Fluent v9's tokens.
public static partial class Fluent
{
    // The value's figures all one width (libadwaita's .numeric, stylesheet/widgets/_labels.scss lines 78 to 80), so that a value
    // that changes does not move its digits.
    private static readonly SpanStyle TabularFigures = new(Features: new FontFeatures(FontFeature.Create("tnum")));

    /// <summary>
    /// Makes a statistic of a text value, as <see cref="Statistic(string, IReadOnlySignal{decimal}, NumberFormatter, StatisticOptions?)"/>
    /// lays out a number.
    /// </summary>
    /// <param name="label">The label above the value; not empty.</param>
    /// <param name="value">The value's text, written again when it changes.</param>
    /// <param name="options">The text before and after the value; <see langword="null"/> for none.</param>
    /// <returns>The statistic.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="label"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Statistic(string label, IReadOnlySignal<string> value, StatisticOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        CheckNotEmpty(label, nameof(label), "The label is empty.");
        string? prefix = options?.Prefix;
        string? suffix = options?.Suffix;
        return StatisticOf(
            label,
            Elements.Text(
                (ref text) =>
                {
                    WriteAffix(ref text, prefix);
                    using (text.Style(TabularFigures))
                    {
                        text.Write(value.Get().AsSpan());
                    }

                    WriteAffix(ref text, suffix);
                }
            )
        );
    }

    /// <summary>
    /// Makes a statistic drawn from Ant Design's Statistic in Fluent v9's tokens (design §13.1, "残りの 5 つのテーマだけの部品"; the
    /// owner's decisions of questions 10 to 13, 2026-12-21): the label in Body1 and colorNeutralForeground2, then 4 below it (D4) the
    /// value in Title3 and colorNeutralForeground1, written by the formatter in the locale's way, its figures one width
    /// (<c>tnum</c>). The text before the value, the value, and the text after it are one text node, so that assistive technology
    /// reads them together after the label; the statistic adds no role. It has no countdown and no loading look: an app moves the
    /// value's signal with its own clock, and puts a <see cref="SkeletonItem"/> while it loads.
    /// </summary>
    /// <param name="label">The label above the value; not empty.</param>
    /// <param name="value">The value, written again when it changes.</param>
    /// <param name="format">The formatter that writes the value (design §4.11).</param>
    /// <param name="options">The text before and after the value; <see langword="null"/> for none.</param>
    /// <returns>The statistic.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> or <paramref name="format"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="label"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Statistic(string label, IReadOnlySignal<decimal> value, NumberFormatter format, StatisticOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(format);
        CheckNotEmpty(label, nameof(label), "The label is empty.");
        string? prefix = options?.Prefix;
        string? suffix = options?.Suffix;
        return StatisticOf(
            label,
            Elements.Text(
                (ref text) =>
                {
                    WriteAffix(ref text, prefix);
                    using (text.Style(TabularFigures))
                    {
                        text.Write(format.Of(value.Get()));
                    }

                    WriteAffix(ref text, suffix);
                }
            )
        );
    }

    private static void WriteAffix(ref NodeTextWriter text, string? affix)
    {
        if (affix is not null)
        {
            text.Write(affix.AsSpan());
        }
    }

    // The column of the label and the value.
    private static Element StatisticOf(string label, Element valueText)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element labelText = Elements.Text(label);
        Element root = Elements.Column(labelText, valueText).AlignItems(AlignItems.FlexStart);

        // Compared with the values the part wrote last, not with the node's: the root is the element the app receives, so a gap the
        // app chained on it stays at a light and dark switch (PR #1573's review).
        (float Gap, FluentTextStyle Label, FluentTextStyle Value) last = (-1, default, default);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            (float Gap, FluentTextStyle Label, FluentTextStyle Value) now = (t.Spacing.SpacingVerticalXS, t.Typography.Body1, t.Typography.Title3);
            if (now != last)
            {
                last = now;
                _ = root.Gap(now.Gap);
                _ = labelText.FontSize(now.Label.FontSize).LineHeight(now.Label.LineHeight).FontWeight(now.Label.Weight);
                _ = valueText.FontSize(now.Value.FontSize).LineHeight(now.Value.LineHeight).FontWeight(now.Value.Weight);
            }

            _ = labelText.Foreground(c.ColorNeutralForeground2);
            _ = valueText.Foreground(c.ColorNeutralForeground1);
        });
        return root;
    }
}
