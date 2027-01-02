using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The thickness of borders, lines, and inner rings in whole physical pixels (row W3, design §6.1.1, "枠と区切り線の太さ"): the same
// at every place, in the layout and in the display list, at each scale of Windows and after the scale changes.
[Collection(UiThreadGroup.Name)]
public sealed class PixelThicknessTests(UiThreadFixture ui)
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
    /// The four sides of a border, which are rounded at once, get the thickness that each gets alone, in the draw stage and in the layout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Every thickness from 0 to 20 physical pixels in steps of 1/512, which include the middles of two pixels and values on both sides
    ///   of the tolerance; a negative one; NaN.
    ///
    /// Steps:
    /// - Round four of them, each on a side of its own, and each alone; do the same with Snap, at 125 % and 150 %.
    ///
    /// Expected:
    /// - Every side equals the value rounded alone.
    /// </remarks>
    [Fact]
    public void Round_FourSides_EqualsEachAlone()
    {
        for (int i = 0; i <= 20 * 512; i++)
        {
            float a = i / 512f;
            (float b, float c, float d) = (MathF.BitIncrement(a), 20 - a, i % 2 == 0 ? -a : float.NaN);
            Assert.Equal(
                new BorderWidths(PixelThickness.Round(a), PixelThickness.Round(b), PixelThickness.Round(c), PixelThickness.Round(d)),
                PixelThickness.Round(new BorderWidths(a, b, c, d))
            );
            foreach (float scale in new[] { 1.25f, 1.5f })
            {
                Assert.Equal(
                    new Edges(
                        PixelThickness.Snap(a, scale),
                        PixelThickness.Snap(b, scale),
                        PixelThickness.Snap(c, scale),
                        PixelThickness.Snap(d, scale)
                    ),
                    PixelThickness.Snap(new Edges(a, b, c, d), scale)
                );
            }
        }
    }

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
    public void Line_BetweenFilledBoxes_KeepsItsPixels(float scale, float thickness) =>
        ui.Invoke(() =>
        {
            for (int at = 1; at < 20; at++)
            {
                using var scene = new Scene();
                scene.Mount(
                    () => Column(Box().Height(at).Background(Red), Line(Box().Height(thickness).Background(Green)), Box().Height(7).Background(Blue)),
                    scale
                );

                List<FillRectCommand> fills = Fills(scene.Frames.List);
                Assert.Equal(PixelThickness.Round(thickness * scale), fills[1].Height);
                Assert.Equal(fills[0].Y + fills[0].Height, fills[1].Y);
                Assert.Equal(fills[1].Y + fills[1].Height, fills[2].Y);
            }
        });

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
    public void Line_AtTheEndOfABox_EndsWithTheBox(float scale) =>
        ui.Invoke(() =>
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
        });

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
    public void Border_AroundAFilledChild_IsNotCovered(float scale, float thickness) =>
        ui.Invoke(() =>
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
        });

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
    public void Resize_ToAnotherScale_LaysOutTheThicknessAgain() =>
        ui.Invoke(() =>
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
                    Column(
                            Line(Box().Height(1).Background(Green)),
                            Box().Height(10).Background(Blue),
                            Box(Box().Absolute(0, 0, 0, 0).Background(Red)).Height(20).Border(new BorderWidths(1), new Paint(Blue))
                        )
                        .Width(80)
                        .Height(60)
                );
        });

    /// <summary>
    /// A line of a draw function has the same pixels of thickness at every place, and the edge it is held by is where a rectangle's is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at the scale; a line of the thickness at a place from 0 to 19.75 in steps of a quarter.
    ///
    /// Steps:
    /// - Write a rectangle of the line's box, then the line held by its start and by its end, along each axis.
    ///
    /// Expected:
    /// - Each line is the whole pixels its thickness rounds to; the first starts and the second ends where the rectangle does.
    /// </remarks>
    [Theory]
    [MemberData(nameof(ScalesAndThicknesses))]
    public void FillLine_AtEveryPlace_KeepsItsPixels(float scale, float thickness)
    {
        float pixels = PixelThickness.Round(thickness * scale);
        for (float at = 0; at < 20; at += 0.25f)
        {
            var list = new DisplayList();
            list.Reset(scale);
            list.FillRect(3, at, 30, thickness, Red);
            list.FillLine(3, at, 30, thickness, LineAxis.Height, Green);
            list.FillLine(3, at, 30, thickness, LineAxis.Height, Green, fromEnd: true);
            list.FillRect(at, 3, thickness, 30, Red);
            list.FillLine(at, 3, thickness, 30, LineAxis.Width, Green);
            list.FillLine(at, 3, thickness, 30, LineAxis.Width, Green, fromEnd: true);

            List<FillRectCommand> fills = Fills(list);
            Assert.Equal((fills[0].Y, pixels), (fills[1].Y, fills[1].Height));
            Assert.Equal((fills[0].Y + fills[0].Height, pixels), (fills[2].Y + fills[2].Height, fills[2].Height));
            Assert.Equal((fills[3].X, pixels), (fills[4].X, fills[4].Width));
            Assert.Equal((fills[3].X + fills[3].Width, pixels), (fills[5].X + fills[5].Width, fills[5].Width));
        }
    }

    /// <summary>
    /// A line with corners greater than its thickness on the edge that stays keeps their radius: it is that edge of a deeper box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at 150 %.
    ///
    /// Steps:
    /// - Write a line of 1 along the bottom of a box that ends at 20, with bottom corners of 4.
    ///
    /// Expected:
    /// - A shape of 6 pixels of height with corners of 6 ends at 30, clipped to the 2 pixels above 30.
    /// </remarks>
    [Fact]
    public void FillLine_CornersDeeperThanTheLine_KeepTheirRadius()
    {
        var list = new DisplayList();
        list.Reset(1.5f);
        list.FillLine(0, 19, 40, 1, LineAxis.Height, Green, new CornerRadii(0, 0, 4, 4), fromEnd: true);

        DisplayListReader reader = list.GetReader();
        Assert.True(reader.TryNext(out CommandTag tag));
        Assert.Equal(CommandTag.PushState, tag);
        StateCommand state = reader.ReadState(out _);
        Assert.True(reader.TryNext(out tag));
        Assert.Equal(CommandTag.Shape, tag);
        ShapeCommand shape = reader.ReadShape();
        Assert.Equal((24f, 6f), (shape.Y, shape.Height));
        Assert.Equal(new CornerRadii(0, 0, 6, 6), shape.Radii);
        Assert.Equal(new System.Numerics.Vector4(0, 28, 60, 30), state.ClipRect);
    }

    /// <summary>
    /// Inside a transform that scales, a line is drawn as it is given, and with no axis it is the rectangle.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at 150 %.
    ///
    /// Steps:
    /// - Write a line of 1 in a scope that scales by 2, then a rectangle and a line of no axis outside it.
    ///
    /// Expected:
    /// - The first is 1.5 pixels thick; the last two are equal.
    /// </remarks>
    [Fact]
    public void FillLine_Scaled_OrWithNoAxis_IsTheRectangle()
    {
        var list = new DisplayList();
        list.Reset(1.5f);
        list.PushTransform(System.Numerics.Matrix3x2.CreateScale(2));
        list.FillLine(0, 5, 40, 1, LineAxis.Height, Green);
        list.Pop();
        list.FillRect(0, 5, 40, 1, Red);
        list.FillLine(0, 5, 40, 1, LineAxis.None, Red);

        List<FillRectCommand> fills = Fills(list);
        Assert.Equal(1.5f, fills[0].Height);
        Assert.Equal(fills[1], fills[2]);
    }

    /// <summary>
    /// The two colors of an inner ring are whole pixels at every place, their sum is the nearest to the sum given, and they touch.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window at the scale; at a place from 0 to 19, a focused box of 40 x 30 with an inner ring of two colors, each of the width.
    ///
    /// Steps:
    /// - Draw the window for each place, and read the two shapes.
    ///
    /// Expected:
    /// - The first ring is the pixels its width rounds to, the second the rest of the rounded sum, and the second starts where the
    ///   first ends on all four sides.
    /// </remarks>
    /// <param name="scale">The window's scale.</param>
    /// <param name="width">The width of each color, in logical pixels.</param>
    /// <param name="first">The pixels of the first color.</param>
    /// <param name="second">The pixels of the second color.</param>
    [Theory]
    [InlineData(1f, 1.5f, 2f, 1f)]
    [InlineData(1f, 2.5f, 3f, 2f)]
    [InlineData(1.25f, 1f, 1f, 2f)]
    [InlineData(1.5f, 1.5f, 2f, 3f)]
    [InlineData(1.75f, 2f, 4f, 3f)]
    [InlineData(2f, 1f, 2f, 2f)]
    public void InnerRing_AtEveryPlace_KeepsItsPixels(float scale, float width, float first, float second) =>
        ui.Invoke(() =>
        {
            for (int at = 0; at < 20; at++)
            {
                using var scene = new Scene();
                scene.Mount(
                    () =>
                    {
                        Element box = Box().Width(40).Height(30).Margin(at, at, 0, 0);
                        _ = box.FocusVisible(new PaintStyle { InnerRing = new InnerRing(Red, width, Blue) });
                        UiWindow.Current!.Tree.SetPseudoState(box.Node, PseudoState.FocusVisible, on: true);
                        return Box(box);
                    },
                    scale
                );

                List<ShapeCommand> rings = Shapes(scene.Frames.List);
                Assert.Equal(2, rings.Count);
                Assert.Equal(new BorderWidths(first), rings[0].BorderWidths);
                Assert.Equal(new BorderWidths(second), rings[1].BorderWidths);
                Assert.Equal(
                    (rings[0].X + first, rings[0].Y + first, rings[0].Width - (2 * first), rings[0].Height - (2 * first)),
                    (rings[1].X, rings[1].Y, rings[1].Width, rings[1].Height)
                );
            }
        });

    private static Element Line(Element box, LineAxis axis = LineAxis.Height) => box.PixelThickness(axis);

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
            else if (tag == CommandTag.PushState)
            {
                _ = reader.ReadState(out _);
            }
            else if (tag == CommandTag.Pop)
            {
                reader.ReadPop();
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
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() => _tree.AppendChild(_root, root().Node));
            }
            finally
            {
                UiWindow.Current = null;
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
