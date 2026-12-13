using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent split view.
public static partial class Fluent
{
    /// <summary>
    /// Makes a split view (<see cref="Primitive.SplitView{T, TKey}"/>) whose splitters, unless the options make their own, are lines
    /// drawn from Fluent 2's tokens (design §13.1, "Stepper と区切りの値"): <c>strokeWidthThin</c> of <c>colorNeutralStroke1</c>
    /// (react-table's resize handle and react-drawer's separator), and <c>strokeWidthThick</c> of <c>colorCompoundBrandStroke</c>
    /// while dragged or focused. The thick line is centered on the thin one and painted over the edges of the panes on both sides, so
    /// that the panes do not move; a pane whose content paints over its edge hides that half. The band the pointer presses is <see cref="SplitViewOptions.HitThickness"/>, whose default is the theme's 8
    /// (the owner's decision of question 8 on Issue #1089). The density changes none of the sizes.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the panes apart.</typeparam>
    /// <param name="panes">The items, one pane for each, in order along the axis.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="pane">The function that describes an item's pane; it is called again when the items change.</param>
    /// <param name="content">Makes a pane's content from its item's signal: a node of the current tree with no parent.</param>
    /// <param name="options">The axis, the step of the arrows, and the splitters' look and band; the defaults, with the theme's
    /// line, when <see langword="null"/>. An app's own <see cref="SplitViewOptions.Splitter"/> is kept.</param>
    /// <returns>The split view's box.</returns>
    /// <exception cref="ArgumentNullException">An argument other than the options is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element SplitView<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> panes,
        Func<T, TKey> key,
        Func<T, SplitPane> pane,
        Func<IReadOnlySignal<T>, Element> content,
        SplitViewOptions? options = null
    )
        where TKey : notnull
    {
        options ??= DefaultSplitView;
        if (options.Splitter is null)
        {
            IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
            options = options with { Splitter = look => SplitterLine(theme, look) };
        }

        return Primitive.SplitView(panes, key, pane, content, options);
    }

    private static readonly SplitViewOptions DefaultSplitView = new();

    // A splitter's line: a box as thick as strokeWidthThin in the layout, with a strokeWidthThick child centered on it, over the
    // panes on both sides by half the difference, that shows while the splitter is dragged or focused (the owner's answer to
    // question c, https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7668579456). The child's color is a paint, so a press, a release, or a move of the
    // focus lays nothing out.
    private static Element SplitterLine(IReadOnlySignal<FluentTheme> theme, SplitterLook look)
    {
        bool across = look.Orientation == SemanticsOrientation.Vertical;
        Element strong = Elements.Box().HitTestVisible(false);
        Element line = Elements.Box(strong).HitTestVisible(false);

        // The line fills its slot along the splitter, which the split view stretches across the panes.
        _ = across ? line.HeightFraction(1) : line.WidthFraction(1);
        float laidThin = -1;
        float laidThick = -1;
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            SplitterLooks looks = SplitterLooks.Of(t);
            bool active = look.IsDragging.Get() || look.IsFocused.Get();
            _ = line.Background(looks.Line);
            _ = strong.Background(active ? looks.Active : looks.Clear);
            float thin = t.Sizes.StrokeWidths.StrokeWidthThin;
            float thick = t.Sizes.StrokeWidths.StrokeWidthThick;
            if (laidThin != thin || laidThick != thick)
            {
                (laidThin, laidThick) = (thin, thick);
                float over = -(thick - thin) / 2;
                if (across)
                {
                    _ = line.Width(thin);
                    _ = strong.Width(thick).Absolute(left: over, top: 0, bottom: 0);
                }
                else
                {
                    _ = line.Height(thin);
                    _ = strong.Height(thick).Absolute(left: 0, top: over, right: 0);
                }
            }
        });
        return line;
    }

    // The colors of a splitter's line (design §13.1, "Stepper と区切りの値"): colorNeutralStroke1, and colorCompoundBrandStroke while
    // dragged or focused; in high contrast ButtonText (colorNeutralForegroundOnBrand there) and Highlight (colorCompoundBrandStroke
    // there). They are made once for each theme, so that the line's effect allocates nothing.
    private sealed class SplitterLooks
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FluentTheme, SplitterLooks> _made = new();

        private SplitterLooks(FluentTheme theme)
        {
            FluentColors c = theme.Colors;
            Line = theme.Variant == ThemeVariant.HighContrast ? c.ColorNeutralForegroundOnBrand : c.ColorNeutralStroke1;
            Active = c.ColorCompoundBrandStroke;
            Clear = c.ColorTransparentBackground;
        }

        public Paint Line { get; }

        public Paint Active { get; }

        public Paint Clear { get; }

        public static SplitterLooks Of(FluentTheme theme)
        {
            if (!_made.TryGetValue(theme, out SplitterLooks? made))
            {
                made = new SplitterLooks(theme);
                _made.AddOrUpdate(theme, made);
            }

            return made;
        }
    }
}
