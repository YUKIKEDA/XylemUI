using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent table and tree table of row B4's 13c (design §13.1, "表と列のあるツリーの値", and the owner's decision in Issue #1095's
// comment 7977088267): WinUI's TableView at microsoft-ui-xaml 3f2cbed9 in Fluent 2's tokens, the high-contrast system colors, the
// density, the lines, the banded rows, and the goldens. A table of 300 by 200 is at the window's top left, of three columns 100 wide
// and the rows r0 to r49; with the standard density its header is 32 high and row n is at y 32 (n + 1).
public sealed class FluentTableTests
{
    private static readonly HighContrastColors Black = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0x75E9FC),
        GrayText: Color.FromRgb(0xA6A6A6),
        Highlight: Color.FromRgb(0x8EE3F0),
        HighlightText: Color.FromRgb(0x263B50),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    private static readonly string[] FirstRows = ["r0", "r1", "r2", "r3"];

    /// <summary>
    /// The table has a frame of 1 in colorNeutralStroke2 with the corners 4 on the subtle ground; a cell's line is colorNeutralStroke2; a row is 32 high with a line of 1 below it; its ground
    /// is 3 in from the sides and 2 from the top and the bottom with the corners 4; a cell's content is 12 in from the cell's start;
    /// a selected row shows a frame of 1 in the brand's color at the ground's place, over 83 ms, on the subtle hover's ground.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the table with r1 selected.
    ///
    /// Steps:
    /// - Settle; read the frame, and r0's and r1's rows, grounds, frames, and first contents.
    ///
    /// Expected:
    /// - The frame's border 1 of colorNeutralStroke2 and corners 4, on colorSubtleBackground; a cell's line colorNeutralStroke2; rows of 300 (the columns) by 32 at y 33 and 65 with a bottom border of 1 in
    ///   colorNeutralStroke2; grounds 3 and 2 in, with the corners 4, r0's colorSubtleBackground and r1's
    ///   colorSubtleBackgroundHover; the selection's frames at the grounds' boxes, of 1 in colorCompoundBrandBackground, at opacity 0
    ///   and 1, with a transition of the opacity of 83 ms; the contents at x 13 (the frame's 1 and the padding's 12).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_HasTableViewsSizes_TheGroundAndTheFrame()
    {
        await using Scene scene = await Scene.StartAsync(ThemeVariant.Light, select: "r1");
        FluentColors c = scene.Colors;
        RowParts r0 = scene.RowOf("r0");
        RowParts r1 = scene.RowOf("r1");
        NodeVisual frame = scene.Visual(scene.Frame.Node);

        Assert.Equal((new BorderWidths(1, 1, 1, 1), (Paint?)c.ColorNeutralStroke2), (scene.Widths(scene.Frame.Node), frame.BorderPaint));
        Assert.Equal(new CornerRadii(4), frame.Radii);
        Assert.Equal((Paint?)c.ColorSubtleBackground, frame.Background);
        Assert.Equal((Paint?)c.ColorNeutralStroke2, scene.Visual(scene.CellOf("r0", 0)).BorderPaint);
        Assert.Equal((new Rect(1, 33, 300, 32), new Rect(1, 65, 300, 32)), (scene.BoxOf(r0.Root), scene.BoxOf(r1.Root)));
        Assert.Equal((new BorderWidths(0, 0, 0, 1), (Paint?)c.ColorNeutralStroke2), (scene.Widths(r0.Root), scene.Visual(r0.Root).BorderPaint));
        Assert.Equal((new Rect(4, 35, 294, 28), new Rect(4, 67, 294, 28)), (scene.BoxOf(r0.Ground), scene.BoxOf(r1.Ground)));
        Assert.Equal((scene.BoxOf(r0.Ground), scene.BoxOf(r1.Ground)), (scene.BoxOf(r0.Indicator), scene.BoxOf(r1.Indicator)));
        Assert.Equal(new CornerRadii(4), scene.Visual(r0.Ground).Radii);
        Assert.Equal(
            ((Paint?)c.ColorSubtleBackground, (Paint?)c.ColorSubtleBackgroundHover),
            (scene.Visual(r0.Ground).Background, scene.Visual(r1.Ground).Background)
        );
        Assert.Equal((0f, 1f), (scene.Visual(r0.Indicator).Opacity, scene.Visual(r1.Indicator).Opacity));
        Assert.Equal((Paint?)c.ColorCompoundBrandBackground, scene.Visual(r1.Indicator).BorderPaint);
        Assert.Equal(TimeSpan.FromMilliseconds(83), scene.Visual(r1.Indicator).Transitions!.OpacityDuration);
        Assert.Equal(13f, scene.BoxOf(scene.Contents[("r0", 0)]).X);
    }

    /// <summary>
    /// A row's ground follows TableView's states: the subtle hover and press when not selected, the subtle press under the pointer
    /// and the subtle hover pressed when selected; the text is colorNeutralForeground1 in every state; the frame has no look of a
    /// state; the focus ring is the ground's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the sizes.
    ///
    /// Steps:
    /// - Read the looks the rows' state group lays over r0's and r1's grounds and frames, and the rows' text.
    ///
    /// Expected:
    /// - r0: colorSubtleBackgroundHover and colorSubtleBackgroundPressed; r1: colorSubtleBackgroundPressed and
    ///   colorSubtleBackgroundHover; no foreground in the states and colorNeutralForeground1 on the rows; no paint in the frames'
    ///   states; a focus-visible inner ring on the grounds.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_States_FollowTableView()
    {
        await using Scene scene = await Scene.StartAsync(ThemeVariant.Light, select: "r1");
        FluentColors c = scene.Colors;
        GroupStyles r0 = scene.Visual(scene.RowOf("r0").Ground).States!.Group!;
        GroupStyles r1 = scene.Visual(scene.RowOf("r1").Ground).States!.Group!;
        GroupStyles? frame = scene.Visual(scene.RowOf("r1").Indicator).States?.Group;

        Assert.Equal(
            ((Paint?)c.ColorSubtleBackgroundHover, (Paint?)c.ColorSubtleBackgroundPressed),
            (r0.Hovered!.Value.Background, r0.Pressed!.Value.Background)
        );
        Assert.Equal(
            ((Paint?)c.ColorSubtleBackgroundPressed, (Paint?)c.ColorSubtleBackgroundHover),
            (r1.Hovered!.Value.Background, r1.Pressed!.Value.Background)
        );
        Assert.Equal(((Color?)null, (Color?)null), (r1.Hovered!.Value.Foreground, r1.Pressed!.Value.Foreground));
        Assert.Equal((Color?)c.ColorNeutralForeground1, scene.Visual(scene.RowOf("r1").Root).Foreground);
        Assert.Equal(((Paint?)null, (Paint?)null), (frame?.Hovered?.BorderPaint, frame?.Pressed?.BorderPaint));
        Assert.NotNull(r0.Focus!.FocusVisible!.Value.InnerRing);
    }

    /// <summary>
    /// In high contrast a row paints no fill in any state; its frame shows in Highlight while hovered or pressed, and when selected,
    /// and in ButtonText when selected and hovered or pressed; the table and its header are on Window with WindowText, and the lines
    /// and the frame are GrayText.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in high contrast of the black scheme, of the table with r1 selected.
    ///
    /// Steps:
    /// - Settle; read r0's and r1's grounds, frames, and their states; the table's frame, a header's text, and a row's line.
    ///
    /// Expected:
    /// - The grounds Window, with no background in any state; r0's frame Highlight, at opacity 0, shown at 1 while hovered or
    ///   pressed; r1's Highlight at 1, ButtonText while hovered or pressed; the table's frame and the row's line GrayText; the rows'
    ///   and the header's text WindowText; the table's and the header's grounds Window, the header's line and separator GrayText.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_InHighContrast_TakesTheSystemColors()
    {
        await using Scene scene = await Scene.StartAsync(ThemeVariant.HighContrast, select: "r1");
        RowParts r0 = scene.RowOf("r0");
        RowParts r1 = scene.RowOf("r1");
        NodeVisual ground0 = scene.Visual(r0.Ground);
        NodeVisual ground1 = scene.Visual(r1.Ground);
        NodeVisual frame0 = scene.Visual(r0.Indicator);
        NodeVisual frame1 = scene.Visual(r1.Indicator);

        Assert.Equal(((Paint?)Black.Window, (Paint?)Black.Window), (ground0.Background, ground1.Background));
        Assert.Equal(
            ((Paint?)null, (Paint?)null, (Paint?)null, (Paint?)null),
            (
                ground0.States?.Group?.Hovered?.Background,
                ground0.States?.Group?.Pressed?.Background,
                ground1.States?.Group?.Hovered?.Background,
                ground1.States?.Group?.Pressed?.Background
            )
        );
        Assert.Equal(((Paint?)Black.Highlight, 0f), (frame0.BorderPaint, frame0.Opacity));
        Assert.Equal(((float?)1, (float?)1), (frame0.States!.Group!.Hovered!.Value.Opacity, frame0.States.Group.Pressed!.Value.Opacity));
        Assert.Equal(((Paint?)Black.Highlight, 1f), (frame1.BorderPaint, frame1.Opacity));
        Assert.Equal(
            ((Paint?)Black.ButtonText, (Paint?)Black.ButtonText),
            (frame1.States!.Group!.Hovered!.Value.BorderPaint, frame1.States.Group.Pressed!.Value.BorderPaint)
        );
        Assert.Equal(
            ((Paint?)Black.GrayText, (Paint?)Black.GrayText),
            (scene.Visual(scene.Frame.Node).BorderPaint, scene.Visual(r0.Root).BorderPaint)
        );
        Assert.Equal(
            ((Color?)Black.WindowText, (Color?)Black.WindowText),
            (scene.Visual(r0.Root).Foreground, scene.Visual(scene.HeaderOf(0).Root).Foreground)
        );
        NodeVisual header = scene.Visual(scene.HeaderRow);
        Assert.Equal(
            ((Paint?)Black.Window, (Paint?)Black.Window, (Paint?)Black.GrayText, (Paint?)Black.GrayText),
            (scene.Visual(scene.Frame.Node).Background, header.Background, header.BorderPaint, scene.Visual(scene.HeaderOf(0).Separator).Background)
        );
    }

    /// <summary>
    /// The density sets a row's and the header's height, the line below them included, and the cells' padding: a row starts at its
    /// index times the height, with the horizontal lines and without, as WinUI's rows; a cell's content of 20 (body1's line height)
    /// starts the padding above below the row's top and 12 in; the ground and the selected row's frame are 3 in from the sides and 2
    /// from the row's top and bottom, the line included, as WinUI's; the selected row's frame and the focus ring move no content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, light, with each density, with the horizontal lines or none, r1 selected and focused; the cells' contents are 20
    ///   high.
    ///
    /// Steps:
    /// - Settle; read the header row's box, r0's to r3's boxes, r0's and r1's first contents, and r1's ground and frame.
    ///
    /// Expected:
    /// - The header row the height high from y 1; row n at y 1 + height × (n + 1), each the height high; each content at x 13 and the
    ///   padding above below its row's top: 32 and 6 by default, 24 and 2 compact, 40 and 10 comfortable. r1's ground and frame at
    ///   x 4 and 2 below its top, 294 wide and the height less 4 high.
    /// </remarks>
    /// <param name="density">The density.</param>
    /// <param name="lines">Whether the rows have the horizontal lines.</param>
    /// <param name="height">The row's and the header's height.</param>
    /// <param name="padding">The cells' padding above.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(TableDensity.Standard, true, 32, 6)]
    [InlineData(TableDensity.Standard, false, 32, 6)]
    [InlineData(TableDensity.Compact, true, 24, 2)]
    [InlineData(TableDensity.Compact, false, 24, 2)]
    [InlineData(TableDensity.Comfortable, true, 40, 10)]
    [InlineData(TableDensity.Comfortable, false, 40, 10)]
    public async Task Density_RowsStartAtTheirIndexTimesTheHeight(TableDensity density, bool lines, float height, float padding)
    {
        var style = new TableStyle { Density = density, GridLines = lines ? TableGridLines.All : TableGridLines.Vertical };
        await using Scene scene = await Scene.StartAsync(ThemeVariant.Light, select: "r1", style: style);
        _ = scene.App.Focus(new Element(scene.App.Tree, scene.RowOf("r1").Root));
        _ = scene.App.PumpAndSettle();
        Rect header = scene.BoxOf(scene.HeaderRow);
        float[] tops = [.. FirstRows.Select(r => scene.BoxOf(scene.RowOf(r).Root).Y)];
        float[] heights = [.. FirstRows.Select(r => scene.BoxOf(scene.RowOf(r).Root).Height)];
        Rect r0 = scene.BoxOf(scene.Contents[("r0", 0)]);
        Rect r1 = scene.BoxOf(scene.Contents[("r1", 0)]);
        Rect ground = scene.BoxOf(scene.RowOf("r1").Ground);
        Rect frame = scene.BoxOf(scene.RowOf("r1").Indicator);

        Assert.Equal((1f, height), (header.Y, header.Height));
        Assert.Equal([.. Enumerable.Range(1, 4).Select(n => 1 + (height * n))], tops);
        Assert.All(heights, h => Assert.Equal(height, h));
        Assert.Equal((13f, tops[0] + padding, 13f, tops[1] + padding), (r0.X, r0.Y, r1.X, r1.Y));
        Assert.Equal((new Rect(4, tops[1] + 2, 294, height - 4), new Rect(4, tops[1] + 2, 294, height - 4)), (ground, frame));
    }

    /// <summary>
    /// The grid lines are a line of 1 below each row and at the end of each cell; Horizontal keeps the rows' alone, Vertical the
    /// cells' alone, and None neither; the headers' lines between them show in every case. In a frame, the last column's and the
    /// last header's lines, and the line below the row whose end meets the frame's bottom, are left out while they meet the frame,
    /// as WinUI's (the owner's decision in Issue #1095's comment 7994914944): they keep their width of 1 with no color. Without a frame they show.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, light, with each value of the grid lines, and with All and no frame. Its 3 columns of 100 end 2 past the
    ///   frame's inside, 298 wide, and no row's end meets the box's bottom at the start.
    ///
    /// Steps:
    /// - Settle; read r0's bottom border, the border of r0's first and last cells and the last cell's color, the frame's border, r0's
    ///   bottom color, and whether the first and last headers' separators show. Scroll to the end down and across; read the last row
    ///   r49's bottom border and its color, r49's last cell's color, and whether the last header's separator shows.
    ///
    /// Expected:
    /// - All: 1; 1 and 1, the line's color; r0's the line's color; both separators shown. Horizontal: 1; none on the cells.
    ///   Vertical: 0; 1 and 1. None: 0; none on the cells. Borderless: the frame 0. At the end: r49's border as r0's; in a frame,
    ///   no color on r49's line and on its last cell's, and the last separator hidden; without one, the line's color and shown.
    /// </remarks>
    /// <param name="lines">The grid lines.</param>
    /// <param name="borderless">Whether the table has no frame.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(TableGridLines.All, false)]
    [InlineData(TableGridLines.Horizontal, false)]
    [InlineData(TableGridLines.Vertical, false)]
    [InlineData(TableGridLines.None, false)]
    [InlineData(TableGridLines.All, true)]
    public async Task GridLines_DrawTheRowsAndTheCellsLines_LeavingOutThoseOnTheFrame(TableGridLines lines, bool borderless)
    {
        await using Scene scene = await Scene.StartAsync(ThemeVariant.Light, style: new TableStyle { GridLines = lines, Borderless = borderless });
        Paint? line = scene.Colors.ColorNeutralStroke2;
        Paint? none = default(Color);
        bool across = lines is TableGridLines.All or TableGridLines.Horizontal;
        bool down = lines is TableGridLines.All or TableGridLines.Vertical;
        NodeHandle first = scene.CellOf("r0", 0);
        NodeHandle last = scene.CellOf("r0", 2);

        Assert.Equal(across ? 1f : 0f, scene.Widths(scene.RowOf("r0").Root).Bottom);
        Assert.Equal((down ? 1f : 0f, down ? 1f : 0f), (scene.Widths(first).Right, scene.Widths(last).Right));
        Assert.Equal(borderless ? 0f : 1f, scene.Widths(scene.Frame.Node).Left);
        Assert.Equal((true, true), (scene.Shown(scene.HeaderOf(0).Separator), scene.Shown(scene.HeaderOf(2).Separator)));
        if (down)
        {
            Assert.Equal(line, scene.Visual(last).BorderPaint);
        }

        if (across)
        {
            Assert.Equal(line, scene.Visual(scene.RowOf("r0").Root).BorderPaint);
        }

        scene.Scroll.ScrollTo(new Vector2(10_000, 10_000));
        _ = scene.App.PumpAndSettle();
        Assert.Equal(across ? 1f : 0f, scene.Widths(scene.RowOf("r49").Root).Bottom);
        Assert.Equal(borderless, scene.Shown(scene.HeaderOf(2).Separator));
        if (across)
        {
            Assert.Equal(borderless ? line : none, scene.Visual(scene.RowOf("r49").Root).BorderPaint);
        }

        if (down)
        {
            Assert.Equal(borderless ? line : none, scene.Visual(scene.CellOf("r49", 2)).BorderPaint);
        }
    }

    /// <summary>
    /// With the banded style every other row's ground is colorSubtleBackgroundPressed, from the second, by the row's index: a row
    /// inserted at the top flips the made rows' bands, and a selected row keeps the selection's ground.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, light, banded, with r3 selected.
    ///
    /// Steps:
    /// - Settle; read the grounds of r0 to r3. Insert "new" at the top; settle; read them again.
    ///
    /// Expected:
    /// - colorSubtleBackground, colorSubtleBackgroundPressed, colorSubtleBackground, colorSubtleBackgroundHover; then
    ///   colorSubtleBackgroundPressed, colorSubtleBackground, colorSubtleBackgroundPressed, colorSubtleBackgroundHover.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Banded_EveryOtherRow_ByItsIndex()
    {
        await using Scene scene = await Scene.StartAsync(ThemeVariant.Light, select: "r3", style: new TableStyle { Banded = true });
        FluentColors c = scene.Colors;
        Paint?[] Grounds() => [.. FirstRows.Select(r => scene.Visual(scene.RowOf(r).Ground).Background)];

        Paint?[] before = Grounds();
        scene.Items.Set([.. scene.Items.Get().Prepend("new")]);
        _ = scene.App.PumpAndSettle();
        Paint?[] after = Grounds();

        Assert.Equal([c.ColorSubtleBackground, c.ColorSubtleBackgroundPressed, c.ColorSubtleBackground, c.ColorSubtleBackgroundHover], before);
        Assert.Equal([c.ColorSubtleBackgroundPressed, c.ColorSubtleBackground, c.ColorSubtleBackgroundPressed, c.ColorSubtleBackgroundHover], after);
    }

    /// <summary>
    /// A header is the table's ground with colorNeutralForeground2 text, 12 in, with a line of 1 below the header row; it has no
    /// look of a hover or a press (the table cannot sort yet); its grip shows a line of 1 at its end, of colorNeutralStrokeAccessible,
    /// only while pressed; in high contrast the line is Highlight.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, light and in high contrast.
    ///
    /// Steps:
    /// - Settle; read the header row's bottom border, the first header's text, its content's box, its own states, and its grip's
    ///   line and the line's states; press the first grip and settle; read the line's pressed state.
    ///
    /// Expected:
    /// - Light: a bottom border of 1 in colorNeutralStroke2; colorNeutralForeground2; the content at x 13; no hovered or pressed
    ///   look on the header; the separator colorNeutralStroke2; the grip 8 wide; the line 1 wide, at the grip's end, with no paint at rest and colorNeutralStrokeAccessible while the
    ///   grip is pressed, which the grip is after the press. High contrast: the line Highlight while pressed.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Header_HasTheSecondaryText_AndTheGripsLineWhilePressed(ThemeVariant variant)
    {
        await using Scene scene = await Scene.StartAsync(variant);
        FluentColors c = scene.Colors;
        HeaderParts header = scene.HeaderOf(0);
        NodeVisual line = scene.Visual(header.GripLine);
        Rect grip = scene.BoxOf(header.Grip);
        scene.App.Pointer.Move((int)(grip.X + (grip.Width / 2)), (int)(grip.Y + (grip.Height / 2)));
        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();
        bool pressed = (scene.App.Tree.Nodes.GetRef(header.Grip).Pseudo & PseudoState.Pressed) != 0;
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Color expectedLine = variant == ThemeVariant.HighContrast ? Black.Highlight : c.ColorNeutralStrokeAccessible;
        Assert.Equal((Paint?)expectedLine, line.States!.Group!.Pressed!.Value.Background);
        Assert.True(pressed);
        Assert.Equal(
            (1f, grip.X + grip.Width),
            (scene.BoxOf(header.GripLine).Width, scene.BoxOf(header.GripLine).X + scene.BoxOf(header.GripLine).Width)
        );
        Assert.Null(line.Background);
        if (variant == ThemeVariant.Light)
        {
            NodeVisual headerRow = scene.Visual(scene.HeaderRow);
            Assert.Equal((1f, (Paint?)c.ColorNeutralStroke2), (scene.Widths(scene.HeaderRow).Bottom, headerRow.BorderPaint));
            Assert.Equal((Color?)c.ColorNeutralForeground2, scene.Visual(header.Root).Foreground);
            Assert.Equal(13f, scene.BoxOf(scene.HeaderContents[0]).X);
            Assert.Equal((null, null), (scene.Visual(header.Root).States?.Hovered, scene.Visual(header.Root).States?.Pressed));
            Assert.Equal((Paint?)c.ColorNeutralStroke2, scene.Visual(header.Separator).Background);
            Assert.Equal(8f, grip.Width);
        }
    }

    /// <summary>
    /// In each variant a row's text reaches 4.5 against its ground in every state, and a selected row's frame 3.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, banded, with r1 selected, in each variant.
    ///
    /// Steps:
    /// - Settle; for r0, r1, and r2 at rest, hovered, and pressed, work out the contrast of the rows' text with the ground over the
    ///   table's, and of r1's frame with its ground.
    ///
    /// Expected:
    /// - Every text reaches 4.5 and every frame 3.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Row_EachState_TextAndFrameStandOut(ThemeVariant variant)
    {
        await using Scene scene = await Scene.StartAsync(variant, select: "r1", style: new TableStyle { Banded = true });
        Color table = scene.Visual(scene.Frame.Node).Background!.Value.Color;
        Color window = RootBoxVisual(scene.App).Background!.Value.Color;
        var failures = new List<string>();
        foreach (string item in new[] { "r0", "r1", "r2" })
        {
            RowParts row = scene.RowOf(item);
            NodeVisual ground = scene.Visual(row.Ground);
            NodeVisual frame = scene.Visual(row.Indicator);
            Color text = scene.Visual(row.Root).Foreground!.Value;
            PaintStyle?[] states = [null, ground.States?.Group?.Hovered, ground.States?.Group?.Pressed];
            PaintStyle?[] frames = [null, frame.States?.Group?.Hovered, frame.States?.Group?.Pressed];
            for (int i = 0; i < states.Length; i++)
            {
                Color under = Over(states[i]?.Background?.Color ?? ground.Background!.Value.Color, Over(table, window));
                double textContrast = FluentButtonContrastTests.Contrast(text, under);
                double frameContrast =
                    item == "r1" ? FluentButtonContrastTests.Contrast((frames[i]?.BorderPaint ?? frame.BorderPaint!.Value).Color, under) : 3;
                if (textContrast < 4.5 || frameContrast < 3)
                {
                    failures.Add($"{item} {i}: text {textContrast:F2}, frame {frameContrast:F2}");
                }
            }
        }

        Assert.Empty(failures);
    }

    /// <summary>
    /// A tree table's expander column starts each cell with the indent of 16 for each level below the first and a gutter of 24 with
    /// the chevron of 12 at its center, the content's padding of 12 after it; a node without children keeps the gutter empty.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a tree table of "a" (open, with "a1") and "b", in three columns 100 wide.
    ///
    /// Steps:
    /// - Settle; read the first contents of "a", "a1", and "b", and whether each chevron shows.
    ///
    /// Expected:
    /// - The contents at x 1 + 24 + 12, 1 + 16 + 24 + 12, and 1 + 24 + 12; "a" shows the open chevron alone; "a1" and "b" neither.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TreeTable_ExpanderColumn_HasTheIndentAndTheGutter()
    {
        var contents = new Dictionary<(string, int), Element>();
        var children = new Dictionary<string, string[]>
        {
            ["a"] = ["a1"],
            ["a1"] = [],
            ["b"] = [],
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent
                    .TreeTable(
                        Signal.Create<IReadOnlyList<string>>(["a", "b"]),
                        s => s,
                        s => Signal.Create<IReadOnlyList<string>>(children[s]),
                        s => children[s].Length > 0,
                        Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a" }),
                        Columns(contents, text: false),
                        new SelectionModel<string>(SelectionMode.Single),
                        s => s
                    )
                    .Width(300)
                    .Height(200),
            Options(Light) with
            {
                Width = 400,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        float X(string item) => app.Frames.WindowBox(contents[(item, 0)].Node).X;
        (bool, bool) Chevrons(string item)
        {
            NodeHandle lead = app.Tree.Nodes.GetRef(Parent(app, Parent(app, contents[(item, 0)].Node))).FirstChild;
            NodeHandle closed = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(lead).FirstChild).FirstChild;
            NodeHandle open = app.Tree.Nodes.GetRef(closed).NextSibling;
            return (!app.Tree.Nodes.GetRef(closed).Layout.Style.Hidden, !app.Tree.Nodes.GetRef(open).Layout.Style.Hidden);
        }

        Assert.Equal((37f, 53f, 37f), (X("a"), X("a1"), X("b")));
        Assert.Equal(((false, true), (false, false), (false, false)), (Chevrons("a"), Chevrons("a1"), Chevrons("b")));
    }

    /// <summary>
    /// A table, tree table, or data grid in a frame of a fixed height makes only the rows and the columns it shows, and a scroll
    /// makes only the ones that come in (Issue #1883).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Fluent table, tree table, or data grid, of 10,000 rows (roots without children) and 100 columns 100 wide, 400 by 600
    ///   in a window of 500 by 700; each cell made counted.
    ///
    /// Steps:
    /// - Settle; scroll across by 3 pixels 30 times, settling each time; then down by 3 pixels 30 times.
    ///
    /// Expected:
    /// - At most 300 cells are made first: about 19 rows of 32 shown and those the range keeps around them, of the 4 columns shown
    ///   and those around them. A table that grows to all its rows' height makes 10,000 rows (70,000 cells).
    /// - At most 100 cells are made by each scroll: the column or the rows that come in, not a cell in every row.
    /// </remarks>
    /// <param name="part">The part: table, tree, or grid.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("table")]
    [InlineData("tree")]
    [InlineData("grid")]
    public async Task FixedHeightFrame_MakesOnlyTheRowsAndColumnsItShows(string part)
    {
        int made = 0;
        NodeHandle cell = default;
        var columns = Signal.Create<IReadOnlyList<TableColumn<int, int>>>([
            .. Enumerable
                .Range(0, 100)
                .Select(i => new TableColumn<int, int>(
                    i,
                    () => Box().Height(24),
                    item =>
                    {
                        made++;
                        Element content = Box().Height(20);
                        cell = content.Node;
                        return content;
                    },
                    Signal.Create(ColumnWidth.Fixed(100))
                )),
        ]);
        var rows = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 10_000)]);
        var none = Signal.Create<IReadOnlyList<int>>([]);
        var selection = new SelectionModel<int>(SelectionMode.Single);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                (
                    part == "tree"
                        ? Fluent.TreeTable(
                            rows,
                            static i => i,
                            _ => none,
                            static _ => false,
                            Signal.Create<IReadOnlySet<int>>(new HashSet<int>()),
                            columns,
                            selection,
                            static i => $"r{i}"
                        )
                    : part == "grid" ? Fluent.DataGrid(rows, static i => i, columns, selection)
                    : Fluent.Table(rows, static i => i, columns, selection)
                )
                    .Width(400)
                    .Height(600),
            Options(Light) with
            {
                Width = 500,
                Height = 700,
            }
        );
        _ = app.PumpAndSettle();
        int first = made;
        NodeHandle node = cell;
        ScrollState? scroll = null;
        while (!node.IsNone && (scroll = app.Tree.ScrollStateOf(node)) is null)
        {
            node = app.Tree.Nodes.GetRef(node).Parent;
        }

        made = 0;
        for (int i = 1; i <= 30; i++)
        {
            scroll!.ScrollTo(new Vector2(3 * i, 0));
            _ = app.PumpAndSettle();
        }

        int across = made;
        made = 0;
        for (int i = 1; i <= 30; i++)
        {
            scroll!.ScrollTo(new Vector2(90, 3 * i));
            _ = app.PumpAndSettle();
        }

        Assert.InRange(first, 1, 300);
        Assert.InRange(across, 0, 100);
        Assert.InRange(made, 0, 100);
    }

    /// <summary>
    /// With the Fluent look, banded, a scroll down and across in steady state allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, light, banded, scrolled to (40, 40) and warmed by 20 scrolls each way.
    ///
    /// Steps:
    /// - Scroll down and back by 4 pixels 1,000 times, settling each time; then across.
    ///
    /// Expected:
    /// - No byte is allocated either way.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ScrollDownAndAcross_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync(ThemeVariant.Light, style: new TableStyle { Banded = true }, columns: 10);
        ScrollState scroll = scene.Scroll;
        scroll.ScrollTo(new Vector2(40, 40));
        _ = scene.App.PumpAndSettle();
        void Down(int i)
        {
            scroll.ScrollTo(new Vector2(40, i % 2 == 0 ? 44 : 40));
            _ = scene.App.PumpAndSettle();
        }

        void Across(int i)
        {
            scroll.ScrollTo(new Vector2(i % 2 == 0 ? 44 : 40, 40));
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 20; i++)
        {
            Down(i);
            Across(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Down);
        _ = PerformanceAssert.DoesNotAllocate(1_000, Across);
    }

    /// <summary>
    /// With the Fluent look, banded, a change of the selected row in steady state allocates nothing: a row's effect only sets the
    /// colors, which are made once for each theme.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, light, banded, warmed by 20 changes of the selection between r1 and r2.
    ///
    /// Steps:
    /// - Select r1 and r2 by turns 1,000 times, settling each time.
    ///
    /// Expected:
    /// - No byte is allocated.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_SelectAnotherRow_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync(ThemeVariant.Light, style: new TableStyle { Banded = true });
        void Select(int i)
        {
            scene.Selection.Select(i % 2 == 0 ? "r1" : "r2");
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 20; i++)
        {
            Select(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Select);
    }

    /// <summary>
    /// The rows' and the headers' text is body1: 14, Regular, with the line height 20.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, light, whose cells and headers are text.
    ///
    /// Steps:
    /// - Settle; read the text style of r0's first cell and of the first header.
    ///
    /// Expected:
    /// - Both body1's size and weight, and a line height of 20 (the style keeps it as a ratio of the size).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Text_IsBody1()
    {
        await using Scene scene = await Scene.StartAsync(ThemeVariant.Light, text: true);
        FluentTextStyle body = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null, null).Typography.Body1;
        TextStyle cell = scene.App.Tree.TextStyleOf(scene.Contents[("r0", 0)]);
        TextStyle header = scene.App.Tree.TextStyleOf(scene.HeaderContents[0]);
        float height = body.LineHeight;

        Assert.Equal((body.FontSize, body.Weight, height), (cell.Size, cell.Font.Weight, MathF.Round(cell.LineHeight * cell.Size, 3)));
        Assert.Equal((body.FontSize, body.Weight, height), (header.Size, header.Font.Weight, MathF.Round(header.LineHeight * header.Size, 3)));
    }

    /// <summary>
    /// The looks and the scroll bars the app gives in the options win over the theme's, and the theme still gives the rest.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, light, whose options give a row look of its own, which keeps the cells, and scroll bars always shown with a
    ///   thumb of their own.
    ///
    /// Steps:
    /// - Settle; read whether the app's row look ran and its thumb was made, and r0's first content's x.
    ///
    /// Expected:
    /// - Both; the content at x 13, in the theme's cell (the frame's 1 and the padding's 12).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_TheAppsLooksAndScrollBarsWin()
    {
        bool row = false;
        bool thumb = false;
        var options = new TableOptions<string, string, int>
        {
            Row = look =>
            {
                row = true;
                return Column(look.Cells);
            },
            ScrollBars = new ScrollBarOptions
            {
                Visibility = ScrollBarVisibility.Always,
                Thumb = _ =>
                {
                    thumb = true;
                    return Box();
                },
            },
        };
        await using Scene scene = await Scene.StartAsync(ThemeVariant.Light, options: options);

        Assert.Equal((true, true), (row, thumb));
        Assert.Equal(13f, scene.BoxOf(scene.Contents[("r0", 0)]).X);
    }

    /// <summary>
    /// The grip's line shows only while the grip is dragged: the change of a width from the keys, which keeps the focus on the
    /// header, does not press the grip, so the line does not show (WinUI's gripper takes no focus).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, light, with a column menu whose item is Resize column; the first header focused.
    ///
    /// Steps:
    /// - Shift+F10; Enter (Resize column); Right; read the grip's pseudo-state; Esc.
    ///
    /// Expected:
    /// - The menu opened for column 0; the grip not pressed, so its line has no paint.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Grip_ResizingFromTheKeys_ShowsNoLine()
    {
        var opened = new List<int>();
        var options = new TableOptions<string, string, int>
        {
            ColumnMenu = column =>
            {
                opened.Add(column);
                return Column(Primitive.MenuItem(new TableActions.ResizeColumn(), _ => Box().Width(100).Height(20)));
            },
        };
        await using Scene scene = await Scene.StartAsync(ThemeVariant.Light, options: options);
        HeaderParts header = scene.HeaderOf(0);
        _ = scene.App.Focus(new Element(scene.App.Tree, header.Root));
        _ = scene.App.PumpAndSettle();

        scene.App.Keyboard.Press(Key.F10, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();
        bool pressed = (scene.App.Tree.Nodes.GetRef(header.Grip).Pseudo & PseudoState.Pressed) != 0;
        scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([0], opened);
        Assert.False(pressed);
        Assert.Null(scene.Visual(header.GripLine).Background);
    }

    /// <summary>
    /// The light, dark, and high-contrast tables match their goldens: a table with a selected row and a row under the pointer, and a
    /// compact banded table with the horizontal lines alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of each variant, 640 by 240, drawn by WARP, of two tables side by side of three columns 100 wide with text.
    ///
    /// Steps:
    /// - Settle; move the pointer to the first table's r3 (100, 151); settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches the golden.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-table-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-table-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-table-high-contrast.png")]
    public async Task Tables_EachVariant_MatchTheirGoldens(ThemeVariant variant, string golden)
    {
        var selected = new SelectionModel<string>(SelectionMode.Single);
        selected.Select("r1");
        var none = new SelectionModel<string>(SelectionMode.Single);
        string[] rows = [.. Enumerable.Range(0, 8).Select(i => $"r{i}")];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                        Fluent.Table(Signal.Create<IReadOnlyList<string>>(rows), s => s, Columns(null, text: true), selected).Width(304).Height(228),
                        Fluent
                            .Table(
                                Signal.Create<IReadOnlyList<string>>(rows),
                                s => s,
                                Columns(null, text: true),
                                none,
                                style: new TableStyle
                                {
                                    Density = TableDensity.Compact,
                                    GridLines = TableGridLines.Horizontal,
                                    Banded = true,
                                }
                            )
                            .Width(304)
                            .Height(228)
                    )
                    .Gap(16)
                    .Padding(6),
            Options(Appearance(variant)) with
            {
                Width = 640,
                Height = 240,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        app.Pointer.Move(100, 151);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    // Three columns (or more) 100 wide: their headers "Name", "Size", and "Kind", and their cells the item and the column's index as
    // text, or a box of 20 by 20 that the dictionary keeps.
    private static Signal<IReadOnlyList<TableColumn<string, int>>> Columns(
        Dictionary<(string Item, int Column), Element>? contents,
        bool text,
        Dictionary<int, Element>? headers = null,
        int count = 3
    )
    {
        string[] names = ["Name", "Size", "Kind"];
        return Signal.Create<IReadOnlyList<TableColumn<string, int>>>([
            .. Enumerable
                .Range(0, count)
                .Select(i => new TableColumn<string, int>(
                    i,
                    () =>
                    {
                        Element header = text ? Elements.Text(i < names.Length ? names[i] : $"C{i}") : Box().Width(20).Height(20);
                        headers?.TryAdd(i, header);
                        return header;
                    },
                    item =>
                    {
                        Element cell = text ? Elements.Text(() => i == 0 ? item.Get() : $"{item.Get()}.{i}") : Box().Width(20).Height(20);
                        contents?.TryAdd((item.Get(), i), cell);
                        return cell;
                    },
                    Signal.Create(ColumnWidth.Fixed(100))
                )),
        ]);
    }

    private static SystemAppearance Appearance(ThemeVariant variant) =>
        variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };

    private static Color Over(Color color, Color ground)
    {
        float a = color.A / 255f;
        return new Color(
            (byte)MathF.Round((color.R * a) + (ground.R * (1 - a))),
            (byte)MathF.Round((color.G * a) + (ground.G * (1 - a))),
            (byte)MathF.Round((color.B * a) + (ground.B * (1 - a)))
        );
    }

    private static NodeHandle Parent(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Parent;

    // The table's frame, the app, the cells' contents and the headers' by the row and the column, and the parts of a row and a
    // header from them: a cell's content is in the padded row the look makes, which is the cell, in the row's cells, which is between
    // the ground and the selection's frame; a header's content is in the padded row, followed by the separator, the focus ring, and
    // the grip, whose last child is the line.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<(string, int), Element> _contents = [];

        private readonly Dictionary<int, Element> _headers = [];

        private Scene() { }

        public HeadlessApp App { get; private set; } = null!;

        public FluentColors Colors { get; private set; } = null!;

        public Element Frame { get; private set; }

        public Signal<IReadOnlyList<string>> Items { get; private set; } = null!;

        public SelectionModel<string> Selection { get; private set; } = null!;

        public Dictionary<(string Item, int Column), NodeHandle> Contents => _contents.ToDictionary(p => p.Key, p => p.Value.Node);

        public Dictionary<int, NodeHandle> HeaderContents => _headers.ToDictionary(p => p.Key, p => p.Value.Node);

        public NodeHandle HeaderRow => Parent(App, Parent(App, Parent(App, HeaderOf(0).Root)));

        public ScrollState Scroll => App.Tree.ScrollStateOf(Parent(App, RowOf("r0").Root))!;

        public static async Task<Scene> StartAsync(
            ThemeVariant variant,
            string? select = null,
            TableStyle? style = null,
            int columns = 3,
            bool text = false,
            TableOptions<string, string, int>? options = null
        )
        {
            var scene = new Scene();
            var selection = new SelectionModel<string>(SelectionMode.Single);
            scene.Selection = selection;
            if (select is not null)
            {
                selection.Select(select);
            }

            scene.Items = Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, 50).Select(i => $"r{i}")]);
            Signal<IReadOnlyList<TableColumn<string, int>>> made = Columns(scene._contents, text, scene._headers, columns);
            scene.App = await HeadlessApp.StartAsync(
                () => scene.Frame = Fluent.Table(scene.Items, s => s, made, selection, options, style).Width(300).Height(200),
                Options(Appearance(variant)) with
                {
                    Width = 400,
                    Height = 300,
                }
            );
            _ = scene.App.PumpAndSettle();
            scene.Colors = FluentTheme.Create(variant, Density.Standard, null, variant == ThemeVariant.HighContrast ? Black : null).Colors;
            return scene;
        }

        public NodeHandle CellOf(string item, int column) => Parent(App, _contents[(item, column)].Node);

        public RowParts RowOf(string item)
        {
            NodeHandle cells = Parent(App, CellOf(item, 0));
            NodeHandle root = Parent(App, cells);
            return new RowParts(root, App.Tree.Nodes.GetRef(root).FirstChild, App.Tree.Nodes.GetRef(cells).NextSibling);
        }

        public HeaderParts HeaderOf(int column)
        {
            NodeHandle content = Parent(App, _headers[column].Node);
            NodeHandle root = Parent(App, content);
            NodeHandle separator = App.Tree.Nodes.GetRef(content).NextSibling;
            NodeHandle ring = App.Tree.Nodes.GetRef(separator).NextSibling;
            NodeHandle grip = App.Tree.Nodes.GetRef(ring).NextSibling;
            return new HeaderParts(root, separator, grip, App.Tree.Nodes.GetRef(grip).LastChild);
        }

        public NodeVisual Visual(NodeHandle node) => App.Tree.Nodes.GetRef(node).Visual!;

        // The widths of a node's border, each 0 or 1 (or -1 for another).
        public BorderWidths Widths(NodeHandle node)
        {
            EdgeInsets<LengthPercentage> border = App.Tree.Nodes.GetRef(node).Layout.Style.Border;
            static float Of(LengthPercentage side) =>
                side.Equals(LengthPercentage.Px(1)) ? 1
                : side.Equals(LengthPercentage.Px(0)) ? 0
                : -1;
            return new BorderWidths(Of(border.Left), Of(border.Top), Of(border.Right), Of(border.Bottom));
        }

        public Rect BoxOf(NodeHandle node) => App.Frames.WindowBox(node);

        public bool Shown(NodeHandle node) => !App.Tree.Nodes.GetRef(node).Layout.Style.Hidden;

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }

    private readonly record struct RowParts(NodeHandle Root, NodeHandle Ground, NodeHandle Indicator);

    private readonly record struct HeaderParts(NodeHandle Root, NodeHandle Separator, NodeHandle Grip, NodeHandle GripLine);
}
