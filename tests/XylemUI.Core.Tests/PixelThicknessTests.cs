using static XylemUI.Elements;

namespace XylemUI.Core.Tests;

// The thickness of borders, lines, and inner rings in whole physical pixels (row W3, design §6.1.1, "枠と区切り線の太さ"): the same
// at every place, in the layout and in the display list, at each scale of Windows and after the scale changes.
public sealed class PixelThicknessTests
{
    private static readonly Color Red = Color.FromRgb(0xCC3333);
    private static readonly Color Green = Color.FromRgb(0x33CC33);
    private static readonly Color Blue = Color.FromRgb(0x3333CC);

    public static MatrixTheoryData<float, float> ScalesAndThicknesses { get; } = new([1, 1.25f, 1.5f, 1.75f, 2], [0.4f, 1, 1.5f, 2]);

    /// <summary>
    /// A thickness goes to the nearest pixel, a half to the greater one, and never below one pixel unless it is 0.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A thickness in physical pixels.
    ///
    /// Steps:
    /// - Round it.
    ///
    /// Expected:
    /// - 0 stays 0; 0.4 is 1; 1.25 is 1; 1.5 and 1.75 are 2; 2.5 is 3.
    /// </remarks>
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0.4f, 1f)]
    [InlineData(1.25f, 1f)]
    [InlineData(1.5f, 2f)]
    [InlineData(1.75f, 2f)]
    [InlineData(2.5f, 3f)]
    public void Round_AThickness_GivesWholePixelsAndAtLeastOne(float physical, float pixels) => Assert.Equal(pixels, PixelThickness.Round(physical));

    /// <summary>
    /// A line between two filled siblings has the same pixels of thickness at every place, touches both, and covers neither.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window at the scale; a column of a filled box of a height from 1 to 19, a horizontal line of the thickness, and a filled box of 7.
    ///
    /// Steps:
    /// - Draw the window for each height, and read the three rectangles.
    ///
    /// Expected:
    /// - The line is always the whole pixels its thickness rounds to, starts at the first box's bottom, and ends at the last box's top.
    /// </remarks>
    [Theory]
    [MemberData(nameof(ScalesAndThicknesses))]
    public void Line_BetweenFilledBoxes_KeepsItsPixels(float scale, float thickness)
    {
        for (int at = 1; at < 20; at++)
        {
            using var scene = new Scene();
            scene.Mount(
                () => Box(Box().Height(at).Background(Red), Line(Box().Height(thickness).Background(Green)), Box().Height(7).Background(Blue)),
                scale
            );

            List<FillRectCommand> fills = Fills(scene.Frames.List);
            Assert.Equal(PixelThickness.Round(thickness * scale), fills[1].Height);
            Assert.Equal(fills[0].Y + fills[0].Height, fills[1].Y);
            Assert.Equal(fills[1].Y + fills[1].Height, fills[2].Y);
        }
    }

    /// <summary>
    /// A line held at the end of its box by an absolute position keeps its pixels and ends where the box ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window at the scale; a filled box of a width from 20 to 39, with a vertical line of 1 at its right edge.
    ///
    /// Steps:
    /// - Draw the window for each width, and read the two rectangles.
    ///
    /// Expected:
    /// - The line is the whole pixels 1 rounds to, and its right edge is the box's.
    /// </remarks>
    [Theory]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(1.75f)]
    public void Line_AtTheEndOfABox_EndsWithTheBox(float scale)
    {
        for (int width = 20; width < 40; width++)
        {
            using var scene = new Scene();
            scene.Mount(
                () => Box(Line(Box().Width(1).Absolute(null, 0, 0, 0).Background(Green), LineAxis.Width)).Width(width).Height(10).Background(Red),
                scale
            );

            List<FillRectCommand> fills = Fills(scene.Frames.List);
            Assert.Equal(PixelThickness.Round(scale), fills[1].Width);
            Assert.Equal(fills[0].X + fills[0].Width, fills[1].X + fills[1].Width);
        }
    }

    /// <summary>
    /// A border is drawn with whole pixels, and a child that fills the space inside it starts and ends where the border does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window at the scale; at a top from 0 to 19, a box of 40 x 30 with a border of the thickness, filled by a child.
    ///
    /// Steps:
    /// - Draw the window for each top, and read the bordered shape and the child's rectangle.
    ///
    /// Expected:
    /// - Every side of the border is the whole pixels the thickness rounds to, and the child lies exactly inside it.
    /// </remarks>
    [Theory]
    [MemberData(nameof(ScalesAndThicknesses))]
    public void Border_AroundAFilledChild_IsNotCovered(float scale, float thickness)
    {
        float pixels = PixelThickness.Round(thickness * scale);
        for (int at = 0; at < 20; at++)
        {
            using var scene = new Scene();
            scene.Mount(
                () =>
                    Box(
                        Box(Box().Absolute(0, 0, 0, 0).Background(Green))
                            .Width(40)
                            .Height(30)
                            .Margin(at, at, 0, 0)
                            .Border(new BorderWidths(thickness), new Paint(Red))
                    ),
                scale
            );

            ShapeCommand shape = Assert.Single(Shapes(scene.Frames.List));
            FillRectCommand child = Assert.Single(Fills(scene.Frames.List));
            Assert.Equal(new BorderWidths(pixels), shape.BorderWidths);
            Assert.Equal(
                (shape.X + pixels, shape.Y + pixels, shape.Width - (2 * pixels), shape.Height - (2 * pixels)),
                (child.X, child.Y, child.Width, child.Height)
            );
        }
    }

    /// <summary>
    /// A new scale at the same logical size lays out the lines and the borders deep in the tree again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window at 100 %: inside two boxes of fixed size, a line of 1, a filled box of 10, and a bordered box with a filled child.
    ///
    /// Steps:
    /// - Resize the window to the same logical size at 150 %, and read the rectangles. Then draw the same tree made at 150 %.
    ///
    /// Expected:
    /// - The line is 2 pixels, the box after it starts at its end, and the whole list is the one of the tree made at 150 %.
    /// </remarks>
    [Fact]
    public void Resize_ToAnotherScale_LaysOutTheThicknessAgain()
    {
        using var moved = new Scene();
        moved.Mount(Root, 1);
        moved.Frames.Resize(new Size(200, 100), 1.5f);
        using var made = new Scene();
        made.Mount(Root, 1.5f);

        List<FillRectCommand> fills = Fills(moved.Frames.List);
        Assert.Equal(2, fills[0].Height);
        Assert.Equal(fills[0].Y + fills[0].Height, fills[1].Y);
        Assert.Equal(Fills(made.Frames.List), fills);
        Assert.Equal(Shapes(made.Frames.List), Shapes(moved.Frames.List));

        static Element Root() =>
            Box(
                Box(
                        Line(Box().Height(1).Background(Green)),
                        Box().Height(10).Background(Blue),
                        Box(Box().Absolute(0, 0, 0, 0).Background(Red)).Height(20).Border(new BorderWidths(1), new Paint(Blue))
                    )
                    .Width(80)
                    .Height(60)
            );
    }

    // Marks a box as a line.
    private static Element Line(Element box, LineAxis axis = LineAxis.Height)
    {
        UiTree tree = UiTree.Current!;
        tree.SetStyle(box.Node, tree.Nodes.GetRef(box.Node).Layout.Style with { Line = axis });
        return box;
    }

    private static List<FillRectCommand> Fills(DisplayList list) => Read(list).Fills;

    private static List<ShapeCommand> Shapes(DisplayList list) => Read(list).Shapes;

    private static (List<FillRectCommand> Fills, List<ShapeCommand> Shapes) Read(DisplayList list)
    {
        var fills = new List<FillRectCommand>();
        var shapes = new List<ShapeCommand>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            if (tag == CommandTag.FillRect)
            {
                fills.Add(reader.ReadFillRect());
            }
            else
            {
                Assert.Equal(CommandTag.Shape, tag);
                shapes.Add(reader.ReadShape());
            }
        }

        return (fills, shapes);
    }

    // A window of 200 x 100 logical pixels with no text.
    private sealed class Scene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly UiTree _tree = new();
        private readonly NodeHandle _root;
        private ScopeHandle _scope;

        public Scene()
        {
            _root = _tree.CreateNode(new LayoutStyle());
            Frames = new WindowFrames(_tree, _root, new CountingTarget(), _atlas, new CountingScheduler(), Color.FromRgb(0x808080));
        }

        public WindowFrames Frames { get; }

        public void Mount(Func<Element> root, float scale)
        {
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() => _tree.AppendChild(_root, root().Node));
            }
            finally
            {
                UiTree.Current = null;
            }

            Frames.Resize(new Size(200, 100), scale);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
        }
    }
}
