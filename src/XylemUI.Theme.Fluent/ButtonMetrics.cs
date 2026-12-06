using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The dimensions of a Fluent button of one size in one theme (design §13.1, "寸法"), made once for each theme and size, so that a
/// button's effect allocates nothing when the theme changes. The values are those of Fluent v9's button
/// (<c>useButtonStyles.styles.ts</c> at microsoft/fluentui 1f59fc2: the spacing constants of lines 17 to 21, the medium button of
/// lines 63 to 69, the small and the large of lines 291 to 318, the icon alone of lines 502 to 522, and the icons of lines 126 to 136
/// and 524 to 551), its menu button's chevron (<c>useMenuButtonStyles.styles.ts</c>, the menu icon), and its compound button
/// (<c>useCompoundButtonStyles.styles.ts</c>, the sizes, the icon, and the secondary content), read through the theme's tokens.
/// </summary>
internal sealed class ButtonMetrics
{
    // The looks made for a theme, one for each size. The theme is a weak key, so that the entry goes with it.
    private static readonly ConditionalWeakTable<FluentTheme, ButtonMetrics[]> _made = new();

    private ButtonMetrics(FluentTheme theme, ButtonSize size)
    {
        FluentSpacing s = theme.Spacing;
        FluentTypography type = theme.Typography;
        FluentSizes sizes = theme.Sizes;
        BorderWidth = sizes.StrokeWidths.StrokeWidthThin;
        switch (size)
        {
            case ButtonSize.Small:
                (PaddingX, PaddingY, PaddingYWithIcon, MinWidth) = (s.SpacingHorizontalS, 3, 1, 64);
                (Text, IconSize, IconGap, IconOnly, IconOnlyPadding) = (type.Caption1, 20, s.SpacingHorizontalXS, sizes.IconButtonSmall, 1);
                ChevronSize = 12;
                Compound = new Edges(s.SpacingHorizontalS, s.SpacingHorizontalS, s.SpacingHorizontalS, s.SpacingHorizontalMNudge);
                (CompoundText, SecondarySize) = (type.Body1, 12);
                break;
            case ButtonSize.Large:
                (PaddingX, PaddingY, PaddingYWithIcon, MinWidth) = (s.SpacingHorizontalL, 8, 7, 96);
                (Text, IconSize, IconGap, IconOnly, IconOnlyPadding) = (type.Subtitle2, 24, s.SpacingHorizontalSNudge, sizes.IconButtonLarge, 7);
                ChevronSize = 16;
                Compound = new Edges(s.SpacingHorizontalL, 18, s.SpacingHorizontalL, s.SpacingHorizontalXL);
                (CompoundText, SecondarySize) = (type.Subtitle2, 14);
                break;
            default:
                (PaddingX, PaddingY, PaddingYWithIcon, MinWidth) = (s.SpacingHorizontalM, 5, 5, 96);
                (Text, IconSize, IconGap, IconOnly, IconOnlyPadding) = (type.Body1Strong, 20, s.SpacingHorizontalSNudge, sizes.IconButtonMedium, 5);
                ChevronSize = 12;
                Compound = new Edges(s.SpacingHorizontalM, 14, s.SpacingHorizontalM, s.SpacingHorizontalL);
                (CompoundText, SecondarySize) = (type.Body1Strong, 12);
                break;
        }

        ChevronGap = s.SpacingHorizontalXS;
        CompoundIconGap = s.SpacingHorizontalM;
    }

    /// <summary>Gets the left and right padding.</summary>
    public float PaddingX { get; }

    /// <summary>Gets the top and bottom padding of a button without an icon.</summary>
    public float PaddingY { get; }

    /// <summary>Gets the top and bottom padding of a button with an icon, which keeps its height with the larger line.</summary>
    public float PaddingYWithIcon { get; }

    /// <summary>Gets the smallest width of a button with content.</summary>
    public float MinWidth { get; }

    /// <summary>Gets the width of the border.</summary>
    public float BorderWidth { get; }

    /// <summary>Gets the text of the content.</summary>
    public FluentTextStyle Text { get; }

    /// <summary>Gets the size of the icon.</summary>
    public float IconSize { get; }

    /// <summary>Gets the space between the icon and the content.</summary>
    public float IconGap { get; }

    /// <summary>Gets the width and the height of a button that holds an icon alone (<see cref="FluentSizes"/>).</summary>
    public float IconOnly { get; }

    /// <summary>Gets the padding of a button that holds an icon alone.</summary>
    public float IconOnlyPadding { get; }

    /// <summary>Gets the size of a menu button's chevron.</summary>
    public float ChevronSize { get; }

    /// <summary>Gets the space between the content and the chevron.</summary>
    public float ChevronGap { get; }

    /// <summary>Gets the padding of a compound button: left, top, right, bottom.</summary>
    public Edges Compound { get; }

    /// <summary>Gets the text of a compound button's content.</summary>
    public FluentTextStyle CompoundText { get; }

    /// <summary>Gets the size of a compound button's secondary text, whose line height is its size (Fluent's <c>100%</c>).</summary>
    public float SecondarySize { get; }

    /// <summary>Gets the space between a compound button's icon and its content.</summary>
    public float CompoundIconGap { get; }

    /// <summary>
    /// Returns the dimensions of a size in a theme: the ones made the first time they were asked for, with no allocation after that.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <param name="size">The size, a value of its enum.</param>
    /// <returns>The dimensions.</returns>
    public static ButtonMetrics Of(FluentTheme theme, ButtonSize size)
    {
        if (!_made.TryGetValue(theme, out ButtonMetrics[]? made))
        {
            made = [new(theme, ButtonSize.Small), new(theme, ButtonSize.Medium), new(theme, ButtonSize.Large)];
            _made.AddOrUpdate(theme, made);
        }

        return made[(int)size];
    }

    /// <summary>
    /// The four sides of a padding.
    /// </summary>
    /// <param name="Left">The left.</param>
    /// <param name="Top">The top.</param>
    /// <param name="Right">The right.</param>
    /// <param name="Bottom">The bottom.</param>
    internal readonly record struct Edges(float Left, float Top, float Right, float Bottom)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Edges";
            }

            var text = RecordText.Begin("Edges");
            return RecordText.End(text, PrintMembers(text));
        }
    }
}
