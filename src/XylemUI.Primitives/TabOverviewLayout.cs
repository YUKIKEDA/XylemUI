namespace XylemUI.Primitives;

/// <summary>
/// The sizes of a tab overview (design §13.1, "タブの一覧", questions Q31 and D, and question 2 of the overview,
/// https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7934101357): the columns and the width of the cards, and the size of a
/// tab's picture, as libadwaita 1.7.0 computes them.
/// </summary>
internal static class TabOverviewLayout
{
    /// <summary>
    /// The space between the cards and around them, in logical pixels (libadwaita's adw-tab-grid.c line 23, <c>SPACING</c>).
    /// </summary>
    public const float Spacing = 5;

    // libadwaita's adw-tab-grid.c lines 39 to 54.
    private const int MinColumns = 2;
    private const int MaxColumns = 8;
    private const double MinCardWidth = 100;
    private const double MaxCardWidth = 500;
    private const double SingleTabMaxPart = 0.5;
    private const double SmallGridWidth = 360;
    private const double SmallGridPart = 1;
    private const double SmallNaturalWidth = 200;
    private const double LargeGridWidth = 2560;
    private const double LargeGridPart = 0.85;
    private const double LargeNaturalWidth = 360;

    // libadwaita's adw-tab-view.c lines 26 to 29.
    private const float PictureWidth = 500;
    private const float MinPictureWidth = 250;
    private const float MinPictureHeight = 200;
    private const float MaxPictureHeight = 600;

    /// <summary>
    /// Returns the number of columns (adw-tab-grid.c lines 476 to 497, <c>get_n_columns</c>): as many cards of a natural width, 200 in a
    /// narrow grid to 360 in a wide one, as fill the grid, 2 to 8, and no more than the tabs.
    /// </summary>
    /// <param name="width">The grid's width.</param>
    /// <param name="tabs">The number of tabs.</param>
    /// <returns>The number of columns, at least 1.</returns>
    public static int Columns(float width, int tabs)
    {
        int most = Math.Clamp(tabs, 1, MaxColumns);
        double natural = double.Lerp(SmallNaturalWidth, LargeNaturalWidth, Part(width));
        return (int)Math.Clamp(Math.Ceiling(width / natural), Math.Min(MinColumns, most), most);
    }

    /// <summary>
    /// Returns the width of a card (adw-tab-grid.c lines 499 to 522, <c>get_tab_width</c>): the columns share the grid's width, less of
    /// it in a wide grid and when the tabs are fewer than the columns that fit, and 100 to 500.
    /// </summary>
    /// <param name="width">The grid's width.</param>
    /// <param name="tabs">The number of tabs.</param>
    /// <returns>The width, a whole number of logical pixels.</returns>
    public static float CardWidth(float width, int tabs)
    {
        int columns = Columns(width, tabs);
        double total = width * double.Lerp(SmallGridPart, LargeGridPart, Part(width));
        total *= SingleTabMaxPart + ((1 - SingleTabMaxPart) * columns / Columns(width, MaxColumns));
        return (float)Math.Clamp(Math.Ceiling((total - (Spacing * (columns + 1))) / columns), MinCardWidth, MaxCardWidth);
    }

    /// <summary>
    /// Returns the size of a tab's picture for a content of a size (adw-tab-view.c lines 1138 to 1160), in logical pixels: 500 wide,
    /// or as wide as a height of 200 or 600 makes it, and at least 250 wide.
    /// </summary>
    /// <param name="content">The size of the content's box, above 0.</param>
    /// <returns>The size, of the content's ratio.</returns>
    public static Size PictureSize(Size content)
    {
        float ratio = content.Width / content.Height;
        float width = PictureWidth;
        float height = width / ratio;
        if (height < MinPictureHeight || height > MaxPictureHeight)
        {
            height = Math.Clamp(height, MinPictureHeight, MaxPictureHeight);
            width = height * ratio;
        }

        if (width < MinPictureWidth)
        {
            width = MinPictureWidth;
            height = width / ratio;
        }

        return new Size(width, height);
    }

    // How far a grid is from the narrow one to the wide one, eased out by a cubic (libadwaita's ADW_EASE_OUT_CUBIC).
    private static double Part(float width)
    {
        double left = 1 - Math.Clamp((width - SmallGridWidth) / (LargeGridWidth - SmallGridWidth), 0, 1);
        return 1 - (left * left * left);
    }
}
