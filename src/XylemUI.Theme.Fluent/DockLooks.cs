using System.Runtime.CompilerServices;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The colors of the Fluent dock for one theme (design §13.1, "ドッキング", "見た目"). They are made once for each theme, so that an
/// effect that reads them allocates nothing.
/// </summary>
internal sealed class DockLooks
{
    private static readonly ConditionalWeakTable<FluentTheme, DockLooks> Made = new();

    private DockLooks(FluentTheme theme)
    {
        FluentColors c = theme.Colors;
        FluentStrokeWidths widths = theme.Sizes.StrokeWidths;
        bool highContrast = theme.Variant == ThemeVariant.HighContrast;
        Color highlight = c.ColorCompoundBrandStroke;
        Face = highContrast ? c.ColorTransparentBackground : c.ColorBrandBackground2;
        FaceBorder = highContrast ? highlight : c.ColorBrandStroke1;
        FaceWidth = highContrast ? widths.StrokeWidthThick : widths.StrokeWidthThin;
        Surface = c.ColorNeutralBackground1;
        Strip = c.ColorNeutralBackground2;
        Line = c.ColorNeutralStroke2;
        ActiveMark = highlight;

        // colorNeutralStroke1 is the text's color in high contrast, far from Highlight.
        Mark = c.ColorNeutralStroke1;
    }

    /// <summary>
    /// Gets the fill of the face that shows where a dragged tab will be.
    /// </summary>
    public Paint Face { get; }

    /// <summary>
    /// Gets the line around the face.
    /// </summary>
    public Paint FaceBorder { get; }

    /// <summary>
    /// Gets the width of the line around the face.
    /// </summary>
    public float FaceWidth { get; }

    /// <summary>
    /// Gets the background of a tool that slides out.
    /// </summary>
    public Paint Surface { get; }

    /// <summary>
    /// Gets the background of the names folded to an edge.
    /// </summary>
    public Paint Strip { get; }

    /// <summary>
    /// Gets the line between the names folded to an edge and the content, and under the titles of the tools.
    /// </summary>
    public Paint Line { get; }

    /// <summary>
    /// Gets the mark of the selected tab of the group the focus is in.
    /// </summary>
    public Color ActiveMark { get; }

    /// <summary>
    /// Gets the mark of the selected tab of the other groups.
    /// </summary>
    public Color Mark { get; }

    /// <summary>
    /// Returns the colors for a theme, made at its first use.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The colors.</returns>
    public static DockLooks Of(FluentTheme theme)
    {
        if (!Made.TryGetValue(theme, out DockLooks? looks))
        {
            looks = new DockLooks(theme);
            Made.AddOrUpdate(theme, looks);
        }

        return looks;
    }

    /// <summary>
    /// Returns the color of the mark of a group's selected tab.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <param name="active">Whether the focus is in the group.</param>
    /// <returns>The color.</returns>
    public static Color MarkOf(FluentTheme theme, bool active)
    {
        DockLooks looks = Of(theme);
        return active ? looks.ActiveMark : looks.Mark;
    }
}
