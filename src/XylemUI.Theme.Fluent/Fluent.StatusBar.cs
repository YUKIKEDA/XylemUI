using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

public static partial class Fluent
{
    /// <summary>
    /// Makes a status bar (<see cref="Primitive.StatusBar"/>) for the bottom of a window, built from Fluent 2's tokens, as neither
    /// Fluent v9 nor WinUI has the part (design §13.1, "The navigation group", "Theme"): a line of strokeWidthThin in
    /// colorNeutralStroke2 at the top, a ground of colorNeutralBackground3, and Caption1 text in colorNeutralForeground2, with
    /// 12 at the sides and 4 above and below, 25 high with one line of text.
    /// </summary>
    /// <param name="content">The content, a node of the current tree with no parent.</param>
    /// <returns>The status bar, a box that holds the content.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element StatusBar(Element content)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element bar = Primitive.StatusBar(content);

        // The sizes are compared with those the part wrote last, not with the node's: the bar is the element the app receives, so a
        // size the app chained on it stays at a light and dark switch (design §13.2, "アプリが重ねた見た目").
        (float X, float Y, float Line, FluentTextStyle? Text) laid = default;
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentTextStyle text = t.Typography.Caption1;
            (float X, float Y, float Line, FluentTextStyle? Text) lay = (
                t.Spacing.SpacingHorizontalM,
                t.Spacing.SpacingVerticalXS,
                t.Sizes.StrokeWidths.StrokeWidthThin,
                text
            );
            Color line = t.Colors.ColorNeutralStroke2;
            if (laid != lay)
            {
                laid = lay;
                _ = bar.Padding(lay.X, lay.Y)
                    .Border(new BorderWidths(0, lay.Line, 0, 0), line)
                    .FontSize(text.FontSize)
                    .LineHeight(text.LineHeight)
                    .FontWeight(text.Weight);
            }

            _ = bar.Background(t.Colors.ColorNeutralBackground3).Foreground(t.Colors.ColorNeutralForeground2).BorderPaint(line);
        });
        return bar;
    }
}
