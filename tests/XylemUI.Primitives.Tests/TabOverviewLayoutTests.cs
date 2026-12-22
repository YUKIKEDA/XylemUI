namespace XylemUI.Primitives.Tests;

// The sizes of a tab overview (row B5, design §13.1, "タブの一覧"), against libadwaita 1.7.0's formulas worked out by hand.
public sealed class TabOverviewLayoutTests
{
    /// <summary>
    /// The columns and the width of the cards follow the grid's width and the number of tabs.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Compute the columns and the width of a card for a grid's width and a number of tabs.
    ///
    /// Expected:
    /// - 360 wide, narrow: natural width 200, ceil(360 / 200) = 2 columns of ceil((360 - 15) / 2) = 173.
    /// - 2560 wide, wide: natural width 360, ceil(2560 / 360) = 8 columns of ceil((2176 - 45) / 8) = 267.
    /// - 2560 wide with 1 tab: 1 column of 2176 x (0.5 + 0.5 / 8) = 1224 less 10, cut to 500.
    /// - 100 wide with 20 tabs: 2 columns, no card under 100.
    /// </remarks>
    /// <param name="width">The grid's width.</param>
    /// <param name="tabs">The number of tabs.</param>
    /// <param name="columns">The columns expected.</param>
    /// <param name="card">The width of a card expected.</param>
    [Theory]
    [InlineData(360, 20, 2, 173)]
    [InlineData(2560, 20, 8, 267)]
    [InlineData(2560, 1, 1, 500)]
    [InlineData(100, 20, 2, 100)]
    public void Cards_FollowTheWidthAndTheTabs(float width, int tabs, int columns, float card) =>
        Assert.Equal((columns, card), (TabOverviewLayout.Columns(width, tabs), TabOverviewLayout.CardWidth(width, tabs)));

    /// <summary>
    /// A picture is 500 wide, or as wide as a height of 200 or 600 makes it, and at least 250 wide (design §13.1, question D).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Compute the picture's size for a content of 16:9, 4:1, 1:1.5, and 1:3.
    ///
    /// Expected:
    /// - 500 x 281.25, 800 x 200, 400 x 600, and 250 x 750.
    /// </remarks>
    /// <param name="contentWidth">The content's width.</param>
    /// <param name="contentHeight">The content's height.</param>
    /// <param name="width">The picture's width expected.</param>
    /// <param name="height">The picture's height expected.</param>
    [Theory]
    [InlineData(1920, 1080, 500, 281.25f)]
    [InlineData(1200, 300, 800, 200)]
    [InlineData(400, 600, 400, 600)]
    [InlineData(300, 900, 250, 750)]
    public void Picture_KeepsTheRatioWithinTheSizes(float contentWidth, float contentHeight, float width, float height)
    {
        Size size = TabOverviewLayout.PictureSize(new Size(contentWidth, contentHeight));

        Assert.Equal(width, size.Width, 0.01f);
        Assert.Equal(height, size.Height, 0.01f);
    }
}
