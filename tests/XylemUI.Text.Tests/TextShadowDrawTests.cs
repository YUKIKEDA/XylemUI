using System.Numerics;
using XylemUI.Text.LineBreak;
using static XylemUI.Elements;

namespace XylemUI.Text.Tests;

// The shadows an app gives text (row T14, design §4.8, "文字の影"), up to the display list: where they are written and which the text
// takes, their order, and what has none. The text is 14 px: "n" advances 8.54 px. The images are in TextShadowTests.cs, and the pixels
// in tests/XylemUI.Rendering.D3D11.Tests/TextShadowRenderTests.cs.
[Collection(UiThreadGroup.Name)]
public sealed class TextShadowDrawTests(UiThreadFixture ui) : IDisposable
{
    private const float Size = 14;
    private const float N = 0.61f * Size;
    private static readonly Color Ink = Color.FromRgb(0x202020);
    private static readonly Color Red = Color.FromRgb(0xFF0000);
    private static readonly Color Green = Color.FromRgb(0x00FF00);
    private static readonly Color Blue = Color.FromRgb(0x0000FF);

    private static readonly TextShadows RedShadow = [new(Red, new Vector2(3, 4), 0)];
    private static readonly TextShadows GreenShadow = [new(Green, Vector2.Zero, 0)];
    private static readonly TextShadows BlueShadow = [new(Blue, Vector2.Zero, 4)];

    private readonly Font _font = TestFont.Open();

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// The shadows of a text are drawn before all of its text, the first of them last, so that it lies on top of the others; each is
    /// the text's glyphs moved by its offset.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of two lines, "nn" and "nnn", with a red shadow offset by (3, 4) without blur, one that is transparent, and a blue one
    ///   with a blur radius of 4.
    ///
    /// Steps:
    /// - Mount and draw.
    ///
    /// Expected:
    /// - The blue and the red shadow of the first line (2 glyphs), those of the second (3 glyphs), then the two lines of text. The first
    ///   glyph of each red shadow is (3, 4) from its line's.
    /// </remarks>
    [Fact]
    public void Draw_Shadows_AreUnderAllTheText_TheFirstOnTop() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            scene.Mount(() =>
                Elements.Text("nn\nnnn").Foreground(Ink).TextShadows([RedShadow[0], new(new Color(0, 0, 0, 0), Vector2.Zero, 0), BlueShadow[0]])
            );

            List<Item> items = Read(scene);

            Assert.Equal(
                [
                    (CommandTag.StretchedGlyphs, Blue),
                    (CommandTag.StretchedGlyphs, Red),
                    (CommandTag.StretchedGlyphs, Blue),
                    (CommandTag.StretchedGlyphs, Red),
                    (CommandTag.GlyphRun, Ink),
                    (CommandTag.GlyphRun, Ink),
                ],
                items.Select(i => (i.Tag, i.Color))
            );
            Assert.Equal((items[4].X + 3, items[4].Y + 4), (items[1].X, items[1].Y));
            Assert.Equal((items[5].X + 3, items[5].Y + 4), (items[3].X, items[3].Y));
        });

    /// <summary>
    /// A text takes the shadows of the nearest node around it that has some; its own, and the empty list, replace them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column with a red shadow that holds a text; one with the empty list; one with a green shadow of its own; a column with a blue
    ///   shadow and a text in it; and a text after that column.
    ///
    /// Steps:
    /// - Mount and draw. Take the column's shadows away; draw.
    ///
    /// Expected:
    /// - Shadows red, green, blue, red; then green and blue.
    /// </remarks>
    [Fact]
    public void Draw_ShadowsAreInherited_AndReplacedWhole() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element column = default;
            scene.Mount(() =>
                column = Column(
                        Elements.Text("n"),
                        Elements.Text("n").TextShadows(TextShadows.None),
                        Elements.Text("n").TextShadows(GreenShadow),
                        Column(Elements.Text("n")).TextShadows(BlueShadow),
                        Elements.Text("n")
                    )
                    .TextShadows(RedShadow)
            );

            Color[] first = Shadows(scene);
            _ = column.TextShadows((TextShadows?)null);
            scene.Draw();

            Assert.Equal([Red, Green, Blue, Red], first);
            Assert.Equal([Green, Blue], Shadows(scene));
        });

    /// <summary>
    /// The style of a state gives the text below a node its shadows while the node is in the state, over the node's own; a text's own
    /// shadows stay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column with a red shadow, whose hovered style has a blue one, that holds a text and a text with a green shadow of its own.
    ///
    /// Steps:
    /// - Draw; set the hovered state; draw; make the hovered style's shadows the empty list; draw; end the state; draw.
    ///
    /// Expected:
    /// - Red and green; blue and green; green; red and green.
    /// </remarks>
    [Fact]
    public void Draw_AStateStyle_GivesItsShadows() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element column = default;
            scene.Mount(() => column = Column(Elements.Text("n"), Elements.Text("n").TextShadows(GreenShadow)).TextShadows(RedShadow));
            scene.Tree.SetHoveredStyle(column.Node, new PaintStyle { TextShadows = BlueShadow });
            scene.Draw();
            Color[] normal = Shadows(scene);

            scene.Tree.SetPseudoState(column.Node, PseudoState.Hovered, true);
            scene.Draw();
            Color[] hovered = Shadows(scene);
            scene.Tree.SetHoveredStyle(column.Node, new PaintStyle { TextShadows = TextShadows.None });
            scene.Draw();
            Color[] none = Shadows(scene);
            scene.Tree.SetPseudoState(column.Node, PseudoState.Hovered, false);
            scene.Draw();

            Assert.Equal([Red, Green], normal);
            Assert.Equal([Blue, Green], hovered);
            Assert.Equal([Green], none);
            Assert.Equal([Red, Green], Shadows(scene));
        });

    /// <summary>
    /// A range's shadows replace those of its text, over which the ranges' backgrounds are not drawn: they come first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text with a red shadow: "nn", then "n" in a range with a green shadow, "n" in a range with the empty list, and "nnn" in a range
    ///   with a blue background and no shadows of its own.
    ///
    /// Steps:
    /// - Mount and draw.
    ///
    /// Expected:
    /// - The blue rectangle; the shadows red (2 glyphs), green (1), and red (3); then the text, one run of 7.
    /// </remarks>
    [Fact]
    public void Draw_ARangesShadows_ReplaceTheTexts() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            scene.Mount(() =>
                Elements
                    .Text(
                        (ref w) =>
                        {
                            w.Write("nn".AsSpan());
                            using (w.Style(new SpanStyle(Shadows: GreenShadow)))
                            {
                                w.Write("n".AsSpan());
                            }

                            using (w.Style(new SpanStyle(Shadows: TextShadows.None)))
                            {
                                w.Write("n".AsSpan());
                            }

                            using (w.Style(new SpanStyle(Background: Blue)))
                            {
                                w.Write("nnn".AsSpan());
                            }
                        }
                    )
                    .Foreground(Ink)
                    .TextShadows(RedShadow)
            );

            Assert.Equal(
                [
                    (CommandTag.FillRect, Blue, 0),
                    (CommandTag.StretchedGlyphs, Red, 2),
                    (CommandTag.StretchedGlyphs, Green, 1),
                    (CommandTag.StretchedGlyphs, Red, 3),
                    (CommandTag.GlyphRun, Ink, 7),
                ],
                Read(scene).Select(i => (i.Tag, i.Color, i.Count))
            );
        });

    /// <summary>
    /// A link's hovered style gives its text a shadow while a pointer is over it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nn" in a link whose hovered style has a green shadow, with no other shadow.
    ///
    /// Steps:
    /// - Draw; move the mouse over the text; draw; move it away; draw.
    ///
    /// Expected:
    /// - No shadow; green; no shadow.
    /// </remarks>
    [Fact]
    public void Draw_AHoveredLink_HasTheShadowsOfItsStyle() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            PointerHandler click = (in PointerEvent e) => { };
            scene.Mount(() =>
                Column(
                    Elements.Text(
                        (ref w) =>
                        {
                            using (w.Link(click, hovered: new SpanStyle(Shadows: GreenShadow)))
                            {
                                w.Write("nn".AsSpan());
                            }
                        }
                    )
                )
            );

            Color[] before = Shadows(scene);
            scene.Mouse(PointerInputKind.Move, 5, 5);
            scene.Draw();
            Color[] over = Shadows(scene);
            scene.Mouse(PointerInputKind.Move, 5, 200);
            scene.Draw();

            Assert.Empty(before);
            Assert.Equal([Green], over);
            Assert.Empty(Shadows(scene));
        });

    /// <summary>
    /// Selected text has no shadow, and the selection's background lies over the shadows of the text beside it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nnnnnn" in a range with a line through it, with a red shadow on the text without blur, selected from 2 to 4 in blue on
    ///   green.
    ///
    /// Steps:
    /// - Mount, select, and draw.
    ///
    /// Expected:
    /// - The red shadows of the 2 glyphs on each side; the line's red shadow on each side, 2 "n" wide, moved by 3; the green background;
    ///   then the text in three runs, and its lines.
    /// </remarks>
    [Fact]
    public void Draw_SelectedText_HasNoShadow() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Element text = default;
            scene.Mount(() => text = Decorated("nnnnnn", new TextDecoration(DecorationLines.LineThrough)).Foreground(Ink).TextShadows(RedShadow));
            scene.Tree.SetTextSelection(text.Node, 2, 4, Green, Blue);
            scene.Draw();

            List<Item> items = Read(scene);

            Assert.Equal(
                [
                    (CommandTag.StretchedGlyphs, Red, 2),
                    (CommandTag.StretchedGlyphs, Red, 2),
                    (CommandTag.Line, Red, 0),
                    (CommandTag.Line, Red, 0),
                    (CommandTag.FillRect, Green, 0),
                    (CommandTag.GlyphRun, Ink, 2),
                    (CommandTag.GlyphRun, Blue, 2),
                    (CommandTag.GlyphRun, Ink, 2),
                ],
                items.Take(8).Select(i => (i.Tag, i.Color, i.Count))
            );
            Assert.All(items.Skip(8), i => Assert.Equal(CommandTag.Line, i.Tag));
            Assert.Equal((3, (2 * N) + 3), (items[2].X, items[2].Right), new Near());
            Assert.Equal(((4 * N) + 3, (6 * N) + 3), (items[3].X, items[3].Right), new Near());
        });

    /// <summary>
    /// The shadows of a line read right to left are under its glyphs, the spaces at its end hanging on its left, and leave out each of the
    /// parts that are selected (design §4.2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Alef, bet, "ab", a space, and a line of alef, with a line through them and a red shadow moved by 3 without blur. The first line
    ///   is drawn " abBA", where A and B are alef and bet.
    ///
    /// Steps:
    /// - Mount and draw; select from 1 to 3; draw again.
    ///
    /// Expected:
    /// - The first glyph of the shadow is 3 right of the first glyph of the text.
    /// - With the selection, the lines' shadows in the first line are those of the space, "b", and alef: between the two parts selected
    ///   there is "b"'s.
    /// </remarks>
    [Fact]
    public void Draw_ALineReadRightToLeft_HasItsShadowsUnderItsParts() =>
        ui.Invoke(() =>
        {
            using var hebrew = new Font(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestHebrew.ttf")));
            using var scene = new TextScene(hebrew);
            Element text = default;
            scene.Mount(() =>
                text = Decorated("\u05D0\u05D1ab \n\u05D0", new TextDecoration(DecorationLines.LineThrough)).Foreground(Ink).TextShadows(RedShadow)
            );

            List<Item> items = Read(scene);

            float[] shadows = [.. items.Where(i => i.Tag == CommandTag.StretchedGlyphs).Select(i => i.X)];
            float[] glyphs = [.. items.Where(i => i.Tag == CommandTag.GlyphRun).Select(i => i.X)];
            Assert.Equal(glyphs[0] + 3, shadows[0], 0.05f);

            scene.Tree.SetTextSelection(text.Node, 1, 3, Green, Blue);
            scene.Draw();
            items = Read(scene);

            // The backgrounds, whole pixels, and the shadows of the first line's line through it, with their offset taken off.
            Item[] selected = [.. items.Where(i => i.Tag == CommandTag.FillRect && i.Color == Green).OrderBy(i => i.X)];
            Item[] lines = [.. items.Where(i => i.Tag == CommandTag.Line && i.Color == Red).OrderBy(i => i.Y).ThenBy(i => i.X)];
            Assert.Equal((2, 4), (selected.Length, lines.Length));
            Assert.Equal(selected[0].X, lines[0].Right - 3, 0.6f);
            Assert.Equal((selected[0].Right, selected[1].X), (lines[1].X - 3, lines[1].Right - 3), new Near(0.6f));
            Assert.Equal(selected[1].Right, lines[2].X - 3, 0.6f);
            Assert.True(lines[3].Y > lines[2].Y);
        });

    /// <summary>
    /// In high contrast no text has a shadow, and the shadows are there again after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column with a red shadow, holding a text and a text with a range with a green shadow.
    ///
    /// Steps:
    /// - Set high contrast, as the window does with the system's appearance; draw; set it back; draw.
    ///
    /// Expected:
    /// - No shadow, and the two texts; then red and green.
    /// </remarks>
    [Fact]
    public void Draw_InHighContrast_HasNoShadow() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            scene.Mount(() =>
                Column(
                        Elements.Text("n"),
                        Elements.Text(
                            (ref w) =>
                            {
                                using (w.Style(new SpanStyle(Shadows: GreenShadow)))
                                {
                                    w.Write("n".AsSpan());
                                }
                            }
                        )
                    )
                    .TextShadows(RedShadow)
            );

            scene.Window.HighContrast = true;
            scene.Draw();
            CommandTag[] contrast = [.. Read(scene).Select(i => i.Tag)];
            scene.Window.HighContrast = false;
            scene.Draw();

            Assert.Equal([CommandTag.GlyphRun, CommandTag.GlyphRun], contrast);
            Assert.Equal([Red, Green], Shadows(scene));
        });

    /// <summary>
    /// The lines of a decoration have the text's shadows, each shadow where the line is and as large, moved by the offset: also where the
    /// line leaves room for the glyphs.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nn", letters 30 px further apart, underlined 12 times as thick as the font's line, so that its stems cut the underline,
    ///   with a shadow of blur radius <paramref name="blur"/> and offset (3, 4).
    ///
    /// Steps:
    /// - Mount and draw.
    ///
    /// Expected:
    /// - At least 2 pieces of the line, and as many red shadows after the glyphs' one and before the text: lines without blur, else
    ///   shadows of standard deviation half the radius. Each is its piece's rectangle moved by (3, 4).
    /// </remarks>
    /// <param name="blur">The blur radius.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void Draw_ADecoration_HasShadowsWhereItsLinesAre(float blur) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            var underline = new TextDecoration(DecorationLines.Underline, Thickness: 12);
            scene.Mount(() => Decorated("nn", underline, 30).Foreground(Ink).TextShadows([new(Red, new Vector2(3, 4), blur)]));

            List<Item> items = Read(scene);
            Item[] lines = [.. items.Where(i => i.Tag == CommandTag.Line && i.Color == Ink)];
            Item[] shadows = [.. items.Skip(1).TakeWhile(i => i.Tag != CommandTag.GlyphRun)];

            Assert.Equal(CommandTag.StretchedGlyphs, items[0].Tag);
            Assert.True(lines.Length >= 2);
            Assert.Equal(lines.Length, shadows.Length);
            for (int i = 0; i < lines.Length; i++)
            {
                Assert.Equal((blur == 0 ? CommandTag.Line : CommandTag.Shadow, Red, blur / 2), (shadows[i].Tag, shadows[i].Color, shadows[i].Sigma));
                Assert.Equal((lines[i].X + 3, lines[i].Right + 3), (shadows[i].X, shadows[i].Right), new Near());
                Assert.Equal((lines[i].Y + 4, lines[i].Bottom + 4), (shadows[i].Y, shadows[i].Bottom), new Near());
            }
        });

    /// <summary>
    /// A blurred shadow of a dotted or a dashed line is one for each dot or dash; one without blur is the line, with its pattern.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two texts "nnnn" (34.16 px) with a line through of the style <paramref name="style"/>: one with a shadow of blur radius 2, one
    ///   without blur.
    ///
    /// Steps:
    /// - Mount and draw.
    ///
    /// Expected:
    /// - <paramref name="count"/> blurred shadows, each <paramref name="on"/> px long, <paramref name="period"/> px apart from 0, the last
    ///   ending by the text's end. One line in the shadow's color with the same dash as the text's own.
    /// </remarks>
    /// <param name="style">The line's style.</param>
    /// <param name="on">The length of a dot or dash.</param>
    /// <param name="period">The distance from one to the next.</param>
    /// <param name="count">How many the line has.</param>
    [Theory]
    [InlineData(DecorationStyle.Dotted, 1, 2.5f, 14)]
    [InlineData(DecorationStyle.Dashed, 4, 6, 6)]
    public void Draw_ADottedOrDashedLine_HasAShadowForEachPart(DecorationStyle style, float on, float period, int count) =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            var through = new TextDecoration(DecorationLines.LineThrough, style);
            scene.Mount(() =>
                Column(
                        Decorated("nnnn", through).TextShadows([new(Red, Vector2.Zero, 2)]),
                        Decorated("nnnn", through).TextShadows([new(Green, Vector2.Zero, 0)])
                    )
                    .Foreground(Ink)
            );

            List<Item> items = Read(scene);
            Item[] blurred = [.. items.Where(i => i.Tag == CommandTag.Shadow)];
            Item[] lines = [.. items.Where(i => i.Tag == CommandTag.Line)];

            Assert.Equal(count, blurred.Length);
            for (int i = 0; i < count; i++)
            {
                Assert.Equal((i * period, MathF.Min((i * period) + on, 4 * N)), (blurred[i].X, blurred[i].Right), new Near());
            }

            Assert.Equal([Ink, Green, Ink], lines.Select(l => l.Color));
            Assert.Equal(lines[2] with { Color = Green }, lines[1]);
            Assert.NotNull(lines[1].Dash);
        });

    /// <summary>
    /// The shadow of a wavy line is the wave, moved, with a blur too (https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8298832912).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two texts "nnnn" (34.16 px) with a wavy line through: one with a red shadow of blur radius 2, one with a green one without blur,
    ///   both offset by (3, 4).
    ///
    /// Steps:
    /// - Mount and draw.
    ///
    /// Expected:
    /// - One blurred shadow in red: of the shape of the text's own wave, as wide a line, moved by (3, 4), and left out nowhere. Of the two
    ///   waves of the second text, the green one is at (3, 4) from the text's own.
    /// </remarks>
    [Fact]
    public void Draw_AWavyLine_HasAWavyShadow() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            var through = new TextDecoration(DecorationLines.LineThrough, DecorationStyle.Wavy);
            var offset = new Vector2(3, 4);
            scene.Mount(() =>
                Column(Decorated("nnnn", through).TextShadows([new(Red, offset, 2)]), Decorated("nnnn", through).TextShadows([new(Green, offset, 0)]))
                    .Foreground(Ink)
            );

            List<Item> items = Read(scene);
            Item blurred = Assert.Single(items, i => i.Tag == CommandTag.PathShadow);
            Item[] waves = [.. items.Where(i => i.Tag == CommandTag.Path)];

            Assert.Equal(Red, blurred.Color);
            Assert.Equal([Ink, Green, Ink], waves.Select(w => w.Color));
            Assert.Equal((waves[0].X + 3, waves[0].Y + 4), (blurred.X, blurred.Y), new Near());
            Assert.Equal(waves[2].X + 3, waves[1].X, 2);
            Assert.Equal(waves[2].Y + 4, waves[1].Y, 2);
        });

    /// <summary>
    /// The line under text an input method is composing has no shadow.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nn" with a red shadow, in a range with the decoration of a clause.
    ///
    /// Steps:
    /// - Mount and draw.
    ///
    /// Expected:
    /// - The glyphs' shadow, the text, and the one line.
    /// </remarks>
    [Fact]
    public void Draw_TheLineOfAClause_HasNoShadow() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            scene.Mount(() => Decorated("nn", TextDecoration.Clause(DecorationStyle.Solid, null, 2)).TextShadows(RedShadow));

            Assert.Equal([CommandTag.StretchedGlyphs, CommandTag.GlyphRun, CommandTag.Line], Read(scene).Select(i => i.Tag));
        });

    /// <summary>
    /// A text layout drawn by a draw function has its style's shadows, also in a color given to the draw, else those of the node it is
    /// drawn on; the empty list has none. A second frame, which finds the places kept, draws the same.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a draw function in a column with a red shadow. It draws "n" with no shadows in its style; one with a green shadow; the
    ///   same in a color given; and one with the empty list.
    ///
    /// Steps:
    /// - Draw two frames.
    ///
    /// Expected:
    /// - In both: a red shadow and its text, a green one and its text twice, the second in the color given, and a text alone.
    /// </remarks>
    [Fact]
    public void DrawText_OfALayout_TakesItsStylesShadows_ThenTheNodes() =>
        ui.Invoke(() =>
        {
            var plain = new TextLayout("n", Style());
            var green = new TextLayout("n", Style() with { Shadows = GreenShadow });
            var none = new TextLayout("n", Style() with { Shadows = TextShadows.None });
            Element box = default;
            using var scene = new TextScene(_font);
            scene.Mount(() =>
                Column(
                        box = Box()
                            .Width(100)
                            .Height(100)
                            .Draw(
                                (DrawingContext context, Rect box) =>
                                {
                                    foreach (TextLayout layout in (TextLayout[])[plain, green, none])
                                    {
                                        _ = context.LayoutText(layout, float.PositiveInfinity);
                                    }

                                    context.DrawText(plain, 0, 0);
                                    context.DrawText(green, 0, 20);
                                    context.DrawText(green, 0, 40, Blue);
                                    context.DrawText(none, 0, 60);
                                }
                            )
                    )
                    .Foreground(Ink)
                    .TextShadows(RedShadow)
            );
            List<Item> first = Read(scene);
            scene.Tree.MainWindow.MarkRootsToBuild();
            scene.Draw();

            (CommandTag, Color)[] expected =
            [
                (CommandTag.StretchedGlyphs, Red),
                (CommandTag.GlyphRun, Ink),
                (CommandTag.StretchedGlyphs, Green),
                (CommandTag.GlyphRun, Ink),
                (CommandTag.StretchedGlyphs, Green),
                (CommandTag.GlyphRun, Blue),
                (CommandTag.GlyphRun, Ink),
            ];
            Assert.Equal(expected, first.Select(i => (i.Tag, i.Color)));
            Assert.Equal(first, Read(scene));
        });

    /// <summary>
    /// A layout drawn on a text leaf takes the leaf's own shadows, as it takes the color of the leaf's own text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text with a green shadow of its own and a draw function that draws a layout with no shadows in its style, in a column with a red
    ///   shadow; and a text after it.
    ///
    /// Steps:
    /// - Mount and draw.
    ///
    /// Expected:
    /// - The shadows are green, green, and red.
    /// </remarks>
    [Fact]
    public void DrawText_OnATextLeaf_TakesTheLeafsShadows() =>
        ui.Invoke(() =>
        {
            var plain = new TextLayout("n", Style());
            using var scene = new TextScene(_font);
            scene.Mount(() =>
                Column(
                        Elements
                            .Text("n")
                            .TextShadows(GreenShadow)
                            .Draw(
                                (DrawingContext context, Rect box) =>
                                {
                                    _ = context.LayoutText(plain, float.PositiveInfinity);
                                    context.DrawText(plain, 0, 30);
                                }
                            ),
                        Elements.Text("n")
                    )
                    .TextShadows(RedShadow)
            );

            Assert.Equal([Green, Green, Red], Shadows(scene));
        });

    /// <summary>
    /// A change of the shadows alone draws the text again without laying it out, on a text, a container, and in a text layout's style;
    /// equal shadows change nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column with a text with a red shadow; drawn until no frame is asked for: its mount asks for one, and the
    ///   first size draws without it.
    ///
    /// Steps:
    /// - Give the text a list equal to its own, and count the frames asked for; give it a green one; read the text's shaped result;
    ///   draw. Give the column a blue shadow; draw. Set a text layout's style to one that differs in the shadows alone.
    ///
    /// Expected:
    /// - No frame for the equal list; the others draw green, then green again; the shaped result is the same object throughout, and the
    ///   layout pass did not run. The text layout stays laid out.
    /// </remarks>
    [Fact]
    public void Shadows_Changed_DrawWithNoLayout() =>
        ui.Invoke(() =>
        {
            var layout = new TextLayout("n", Style());
            using var scene = new TextScene(_font);
            Element text = default;
            Element column = default;
            bool laid = false;
            scene.Mount(() =>
                column = Column(
                    text = Elements.Text("n").TextShadows(RedShadow),
                    Box()
                        .Draw(
                            (DrawingContext context, Rect box) =>
                            {
                                layout.SetStyle(Style());
                                _ = context.LayoutText(layout, float.PositiveInfinity);
                                layout.SetStyle(Style() with { Shadows = GreenShadow });
                                laid = layout.Laid;
                            }
                        )
                )
            );
            for (int i = 0; i < 10 && scene.Scheduler.Pending; i++)
            {
                scene.Draw();
            }

            ShapingResult? shaped = scene.Leaf(text).Shaped!.Result;

            Assert.False(scene.Scheduler.Pending);
            int requests = scene.Scheduler.Requests;
            _ = text.TextShadows([.. RedShadow]);
            int requested = scene.Scheduler.Requests - requests;
            _ = text.TextShadows(GreenShadow);
            scene.Draw();
            Color[] changed = Shadows(scene);
            int changedPasses = scene.Window.LayoutPasses;
            _ = column.TextShadows(BlueShadow);
            scene.Draw();

            Assert.Equal(0, requested);
            Assert.Equal([Green], changed);
            Assert.Equal([Green], Shadows(scene));
            Assert.Same(shaped, scene.Leaf(text).Shaped!.Result);
            Assert.Equal((0, 0), (changedPasses, scene.Window.LayoutPasses));
            Assert.True(laid);
        });

    /// <summary>
    /// Changing the shadows of texts and drawing them allocates nothing in the steady state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column whose shadows a signal picks, red or blue, with a text of two lines, a text with a dashed line through and a background,
    ///   and a text with a green shadow of its own, selected in part; warmed up with the iteration.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: set the signal to the iteration's number modulo 2;
    ///   draw.
    ///
    /// Expected:
    /// - 0 bytes in every window.
    /// </remarks>
    [Fact]
    public void SteadyState_ShadowsChanged_AllocateNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new TextScene(_font);
            Signal<TextShadows?> shadows = Signal.Create<TextShadows?>(RedShadow);
            Element selected = default;
            scene.Mount(() =>
                Column(
                        Elements.Text("nn\nnnn"),
                        Decorated("nnnn", new TextDecoration(DecorationLines.LineThrough, DecorationStyle.Dashed), background: Green),
                        selected = Elements.Text("nnnn").TextShadows(GreenShadow)
                    )
                    .TextShadows(shadows)
            );
            scene.Tree.SetTextSelection(selected.Node, 1, 2, Red, Blue);

            void Iteration(int index)
            {
                shadows.Set((index & 1) == 0 ? RedShadow : BlueShadow);
                scene.Draw();
            }

            for (int i = 0; i < 50; i++)
            {
                Iteration(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, Iteration);
        });

    /// <summary>
    /// A picture of a part of the window has the shadows its text takes from the nodes around the part.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column with a red shadow around one with opacity 0.5 and a hovered style, around a text; a target that keeps the picture's list.
    ///
    /// Steps:
    /// - Draw the text into an image; draw the window.
    ///
    /// Expected:
    /// - The picture is the red shadow and the text, with no group around them. The window's list has one shadow again.
    /// </remarks>
    [Fact]
    public void Capture_HasTheShadowsAroundThePart() =>
        ui.Invoke(() =>
        {
            var target = new PictureTarget();
            using var scene = new TextScene(_font, target: target);
            Element inner = default;
            Element text = default;
            scene.Mount(() => Column(inner = Column(text = Elements.Text("n")).Opacity(0.5f)).TextShadows(RedShadow));
            scene.Tree.SetHoveredStyle(inner.Node, new PaintStyle { Foreground = Green });
            ImageHandle image = scene.Tree.MainWindow.Images.Reserve(10, 20);

            Assert.True(scene.Window.Capture(text.Node, image, 1));
            scene.Tree.MainWindow.MarkRootsToBuild();
            scene.Draw();

            Assert.Equal([(CommandTag.StretchedGlyphs, Red), (CommandTag.GlyphRun, Color.FromRgb(0x000000))], target.Picture);
            Assert.Single(Read(scene), i => i.Tag == CommandTag.StretchedGlyphs);
        });

    /// <summary>
    /// Lists of the same shadows in the same order are equal and hash the same; the empty list is <see cref="TextShadows.None"/>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make lists of two shadows in one order, the same again, and the other order; an empty one; read the first.
    ///
    /// Expected:
    /// - The first two are equal, with the same hash code, and the third is not equal to them. The empty one is None. The first has the two
    ///   shadows in the order given, by index and by enumeration.
    /// </remarks>
    [Fact]
    public void TextShadows_AreEqualByTheirShadows()
    {
        TextShadow a = RedShadow[0];
        TextShadow b = BlueShadow[0];
        TextShadows one = [a, b];
        TextShadows same = [a, b];
        TextShadows other = [b, a];
        TextShadows empty = [];
        var read = new List<TextShadow>();
        foreach (TextShadow shadow in one)
        {
            read.Add(shadow);
        }

        Assert.True(one.Equals(same) && one.GetHashCode() == same.GetHashCode());
        Assert.False(one.Equals(other));
        Assert.Same(TextShadows.None, empty);
        Assert.Equal((2, a, b), (one.Count, one[0], one[1]));
        Assert.Equal([a, b], read);
    }

    /// <summary>
    /// A shadow whose blur radius is negative or not finite, or whose offset is not finite, is refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make a list of one shadow with the offset (<paramref name="x"/>, 0) and the blur radius <paramref name="blur"/>.
    ///
    /// Expected:
    /// - <see cref="ArgumentOutOfRangeException"/>.
    /// </remarks>
    /// <param name="x">The offset to the right.</param>
    /// <param name="blur">The blur radius.</param>
    [Theory]
    [InlineData(0, -1)]
    [InlineData(0, float.NaN)]
    [InlineData(0, float.PositiveInfinity)]
    [InlineData(float.NaN, 0)]
    [InlineData(float.NegativeInfinity, 0)]
    public void TextShadows_OfABadValue_Throw(float x, float blur) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => TextShadows.Create([new TextShadow(Red, new Vector2(x, 0), blur)]));

    private static TextStyle Style() => new(FontRequest.Default, Size, TestFont.Japanese, float.NaN);

    private static Element Decorated(string text, TextDecoration decoration, float spacing = 0, Color? background = null) =>
        Elements.Text(
            (ref w) =>
            {
                using (w.Style(new SpanStyle(LetterSpacing: spacing, Background: background, Decoration: decoration)))
                {
                    w.Write(text.AsSpan());
                }
            }
        );

    // The colors of the glyphs' shadows of the last frame, in the order drawn.
    private static Color[] Shadows(TextScene scene) => [.. Read(scene).Where(i => i.Tag == CommandTag.StretchedGlyphs).Select(i => i.Color)];

    // The commands of the last frame that draw, in order.
    private static List<Item> Read(TextScene scene)
    {
        var items = new List<Item>();
        DisplayListReader reader = scene.Window.List.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.StretchedGlyphs:
                    ReadOnlySpan<StretchedGlyph> shadow = reader.ReadStretchedGlyphs(out Color color);
                    items.Add(new Item(tag, color, shadow.Length, shadow[0].X, shadow[0].Y));
                    break;
                case CommandTag.GlyphRun:
                    GlyphRunCommand run = reader.ReadGlyphRun();
                    items.Add(new Item(tag, run.Color, run.Glyphs.Length, run.Glyphs[0].X, run.Glyphs[0].Y));
                    break;
                case CommandTag.FillRect:
                    FillRectCommand rect = reader.ReadFillRect();
                    items.Add(new Item(tag, rect.Color, 0, rect.X, rect.Y, rect.X + rect.Width, rect.Y + rect.Height));
                    break;
                case CommandTag.Line:
                    CurveCommand line = reader.ReadCurve();
                    float half = line.Width / 2;
                    items.Add(new Item(tag, line.Color, 0, line.A, line.B - half, line.C, line.B + half, Dash: line.Dash));
                    break;
                case CommandTag.Shadow:
                    ShadowCommand box = reader.ReadShadow();
                    float x = box.X - box.Spread + box.Offset.X;
                    float y = box.Y - box.Spread + box.Offset.Y;
                    float grown = 2 * box.Spread;
                    items.Add(new Item(tag, box.Color, 0, x, y, x + box.Width + grown, y + box.Height + grown, box.Sigma));
                    break;
                case CommandTag.Path:
                    PathCommand path = reader.ReadPath();
                    items.Add(new Item(tag, path.Color, 0, path.Record.Offset.X, path.Record.Offset.Y));
                    break;
                case CommandTag.PathShadow:
                    PathShadowCommand shadow = reader.ReadPathShadow();
                    ReadOnlySpan<PathRecord> paths = scene.Window.List.Paths;
                    Assert.True(shadow.Shape.Path.Verbs.IsEmpty);
                    Assert.Contains(paths.ToArray(), p =>
                        !p.IsCast && p.Path == paths[shadow.Index + 1].Path && p.Stroke.Width == paths[shadow.Index + 1].Stroke.Width
                    );
                    items.Add(new Item(tag, shadow.Color, 0, shadow.Cast.Offset.X, shadow.Cast.Offset.Y));
                    break;
                case CommandTag.PushOpacity:
                    _ = reader.ReadGroup();
                    break;
                case CommandTag.Pop:
                    reader.ReadPop();
                    break;
                default:
                    Assert.Fail($"The scene drew a {tag}.");
                    break;
            }
        }

        return items;
    }

    // A command: its color, its number of glyphs, and its rectangle; for glyphs, the place of the first.
    private readonly record struct Item(
        CommandTag Tag,
        Color Color,
        int Count,
        float X,
        float Y,
        float Right = 0,
        float Bottom = 0,
        float Sigma = 0,
        Dash? Dash = null
    );

    private sealed class Near(float within = 2e-3f) : IEqualityComparer<(float A, float B)>
    {
        public bool Equals((float A, float B) x, (float A, float B) y) => MathF.Abs(x.A - y.A) < within && MathF.Abs(x.B - y.B) < within;

        public int GetHashCode((float A, float B) obj) => 0;
    }

    // Keeps the tags and the colors of the last picture drawn.
    private sealed class PictureTarget : IRenderTarget
    {
        public List<(CommandTag Tag, Color Color)> Picture { get; } = [];

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public void CaptureInto(DisplayList list, ImageHandle image, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            Picture.Clear();
            DisplayListReader reader = list.GetReader();
            while (reader.TryNext(out CommandTag tag))
            {
                Color color = default;
                if (tag == CommandTag.StretchedGlyphs)
                {
                    _ = reader.ReadStretchedGlyphs(out color);
                }
                else if (tag == CommandTag.GlyphRun)
                {
                    color = reader.ReadGlyphRun().Color;
                }

                Picture.Add((tag, color));
            }
        }

        public PresentResult Present() => PresentResult.Shown;
    }
}
