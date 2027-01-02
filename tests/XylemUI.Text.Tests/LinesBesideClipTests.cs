using System.Numerics;
using static XylemUI.Elements;

namespace XylemUI.Text.Tests;

// The lines of a text that are wholly outside the clip, which the display list leaves out (design §5.0, "Lines beside the clip",
// roadmap row T27).
[Collection(UiThreadGroup.Name)]
public sealed class LinesBesideClipTests(UiThreadFixture ui)
{
    private const int Left = 150;
    private const int Top = 120;
    private const int Right = 250;
    private const int Bottom = 180;

    // Three lines whose ink is taller than they are.
    private const string Text = "nHg\nHn HnH\ngn";
    private static readonly TextStyle Style = new(FontRequest.Default, 20, TestFont.Japanese, 0.4f);
    private static readonly Color Ink = Color.FromRgb(0x202020);
    private static readonly Color Red = Color.FromRgb(0xFF0000);
    private static readonly Color Selected = Color.FromRgb(0x80C0FF);

    /// <summary>
    /// What a text draws past the box of its line.
    /// </summary>
    public enum Past
    {
        /// <summary>Glyphs taller than the line.</summary>
        Glyph,

        /// <summary>Glyphs that reach to the right, farther than the box of their font.</summary>
        GlyphToTheRight,

        /// <summary>Glyphs that reach to the left, farther than the box of their font.</summary>
        GlyphToTheLeft,

        /// <summary>A shadow moved up and to the right.</summary>
        Shadow,

        /// <summary>A blurred shadow.</summary>
        BlurredShadow,

        /// <summary>A double underline.</summary>
        DoubleUnderline,

        /// <summary>A thick wavy underline.</summary>
        WavyUnderline,

        /// <summary>A thick overline.</summary>
        Overline,

        /// <summary>The blurred shadow of an underline.</summary>
        ShadowOfUnderline,

        /// <summary>The backgrounds of a range and of the selection, which end with their line.</summary>
        Backgrounds,

        /// <summary>The background of the spaces at the end of a line that runs right to left, which hang on its left.</summary>
        HangingSpaces,
    }

    /// <summary>Gets each thing drawn past a line, for a text moved up and down and one moved sideways.</summary>
    public static MatrixTheoryData<Past, bool> PastOnEachAxis => new(Enum.GetValues<Past>(), [false, true]);

    /// <summary>Gets the five transforms at each scale.</summary>
    public static MatrixTheoryData<int, float> TransformsAtEachScale => new([0, 1, 2, 3, 4], [1, 1.5f]);

    /// <summary>
    /// A text moved past each side of its clip draws everything that reaches into the clip, and nothing once it is far outside.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of three lines, 8 px high with 20 px glyphs, with each thing that draws past the box of a line; a clip of
    ///   100 x 60 at (150, 120).
    ///
    /// Steps:
    /// - Move the text across the clip by steps of 3.5 px, from above to below at the middle, and from left to right.
    /// - At each place, draw it without the clip and with it, and read what each frame writes.
    ///
    /// Expected:
    /// - Under the clip, only things the whole text has are written. None of those left out reaches into the clip.
    /// - At the first and the last place, and at some place on the way, nothing or less than the whole is written.
    /// - At some place a thing that reaches into the clip is of a text whose box is outside it, but for the backgrounds.
    /// </remarks>
    /// <param name="past">What the text draws past its box.</param>
    /// <param name="sideways">Whether the text moves from left to right.</param>
    [Theory]
    [MemberData(nameof(PastOnEachAxis))]
    public void TextMovedAcrossTheClip_DrawsAllThatReachesIntoIt(Past past, bool sideways) =>
        ui.Invoke(() =>
        {
            using Font font = past is Past.GlyphToTheLeft or Past.GlyphToTheRight
                ? TestFont.OpenWithFalseBox(past == Past.GlyphToTheLeft)
                : TestFont.Open();
            TextLayout layout = Layout(past);
            float x = 0;
            float y = 0;
            bool clipped = false;
            Size size = default;
            using var scene = new TextScene(font);
            Mount(scene, context =>
            {
                size = context.LayoutText(layout, float.PositiveInfinity);
                using DrawingScope scope = clipped ? context.PushClip(Left, Top, Right - Left, Bottom - Top, default) : context.PushOpacity(1);
                context.DrawText(layout, x, y, Ink);
            });
            Redraw(scene);

            const float Far = 400;
            bool reached = false;
            int left = 0;
            for (float at = -Far; at <= Far; at += 3.5f)
            {
                x = 200 - (size.Width / 2) + (sideways ? at : 0);
                y = 150 - (size.Height / 2) + (sideways ? 0 : at);
                clipped = false;
                Redraw(scene);
                List<Mark> whole = Read(scene);
                clipped = true;
                Redraw(scene);
                List<Mark> written = Read(scene);

                Assert.Subset(whole.ToHashSet(), written.ToHashSet());
                var kept = written.ToHashSet();
                Assert.DoesNotContain(whole, mark => !kept.Contains(mark) && InClip(mark));
                left += written.Count < whole.Count ? 1 : 0;
                bool outside = x + size.Width <= Left || x >= Right || y + size.Height <= Top || y >= Bottom;
                reached |= outside && whole.Exists(mark => InClip(mark));
                if (at is -Far or > Far - 3.5f)
                {
                    Assert.NotEmpty(whole);
                    Assert.Empty(written);
                }
            }

            Assert.InRange(left, 2, 229);

            // The false box of the font is for the sides; the overline and the underlines end with their line there.
            bool reaches = past switch
            {
                Past.Glyph or Past.DoubleUnderline or Past.WavyUnderline or Past.Overline => !sideways,
                Past.Backgrounds => false,
                Past.HangingSpaces => sideways,
                _ => true,
            };
            Assert.True(reached || !reaches);
        });

    /// <summary>
    /// A text node moved past each side of its clip draws everything that reaches into the clip, also from the overhang it keeps.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text node with each thing that draws past the box of a line, in a box of 100 x 60 at (150, 120) that clips, and the same
    ///   text in a box that does not. The window's scale is 1 and 1.5.
    ///
    /// Steps:
    /// - Move the node across the box by steps of 3.5 px with a transform, which runs no layout, and draw both at each place.
    ///
    /// Expected:
    /// - In the box that clips, only things the whole text has are written. None of those left out reaches into the clip.
    /// - At the first and the last place nothing is written, and the node keeps an overhang.
    /// - At some place something that reaches into the clip is of a node whose box is outside it, but for the backgrounds.
    /// </remarks>
    /// <param name="past">What the text draws past its box.</param>
    /// <param name="sideways">Whether the text moves from left to right.</param>
    [Theory]
    [MemberData(nameof(PastOnEachAxis))]
    public void NodeMovedAcrossTheClip_DrawsAllThatReachesIntoIt(Past past, bool sideways) =>
        ui.Invoke(() =>
        {
            foreach (float scale in new[] { 1, 1.5f })
            {
                using Font font = past is Past.GlyphToTheLeft or Past.GlyphToTheRight
                    ? TestFont.OpenWithFalseBox(past == Past.GlyphToTheLeft)
                    : TestFont.Open();
                using var open = new TextScene(font);
                using var clipped = new TextScene(font);
                (Element openMover, Element openText) = MountNode(open, past, Overflow.Visible);
                (Element mover, Element text) = MountNode(clipped, past, Overflow.Hidden);
                open.Window.Resize(new Size(400, 300), scale);
                clipped.Window.Resize(new Size(400, 300), scale);
                Redraw(clipped);

                Rect size = clipped.Tree.Nodes.GetRef(text.Node).Layout.Rect;
                TextLeaf leaf = clipped.Leaf(text);
                const float Far = 400;
                bool reached = false;
                for (float at = -Far; at <= Far; at += 3.5f)
                {
                    float x = 200 - (size.Width / 2) + (sideways ? at : 0);
                    float y = 150 - (size.Height / 2) + (sideways ? 0 : at);
                    var move = Matrix3x2.CreateTranslation(x - Left, y - Top);
                    open.Tree.SetTransform(openMover.Node, move);
                    clipped.Tree.SetTransform(mover.Node, move);
                    Redraw(open);
                    Redraw(clipped);
                    List<Mark> whole = Read(open);
                    List<Mark> written = Read(clipped);

                    var kept = written.ToHashSet();
                    var all = whole.ToHashSet();
                    Assert.Equal([], written.Where(mark => !all.Contains(mark)).Select(mark => $"added at {at}, scale {scale}: {mark}"));
                    Assert.Equal(
                        [],
                        whole.Where(mark => !kept.Contains(mark) && InClip(mark, scale)).Select(mark => $"missing at {at}, scale {scale}: {mark}")
                    );
                    bool outside = x + size.Width <= Left || x >= Right || y + size.Height <= Top || y >= Bottom;
                    reached |= outside && whole.Exists(mark => InClip(mark, scale));
                    if (at is -Far or > Far - 3.5f)
                    {
                        Assert.NotEmpty(whole);
                        Assert.Empty(written);
                        Assert.InRange(leaf.Overhang, 0, TextLeaf.FarOverhang - 1);
                    }
                }

                bool reaches = past switch
                {
                    Past.Glyph or Past.DoubleUnderline or Past.WavyUnderline or Past.Overline => !sideways,
                    Past.Backgrounds => false,
                    Past.HangingSpaces => sideways,
                    _ => true,
                };
                Assert.True(reached || !reaches);
            }
        });

    /// <summary>
    /// A text node outside the clip is drawn when a change of its look makes it reach into the clip, and not after the change back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text node 90 px below the clip of its box, drawn once, so that it keeps its overhang and writes nothing.
    ///
    /// Steps:
    /// - Give it, without a layout: a shadow of its own, a shadow of its range, a shadow of the box around it, and a thicker line
    ///   through it;
    ///   then a shadow farther than the overhang can hold, with the node moved as far. Take each away again.
    ///
    /// Expected:
    /// - With each, something that reaches into the clip is written. After each, nothing is.
    /// </remarks>
    /// <param name="change">What changes.</param>
    [Theory]
    [InlineData("own shadow")]
    [InlineData("shadow of a range")]
    [InlineData("shadow around")]
    [InlineData("decoration")]
    [InlineData("far shadow")]
    public void LookChangedOutsideTheClip_IsDrawn(string change) =>
        ui.Invoke(() =>
        {
            using Font font = TestFont.Open();
            using var scene = new TextScene(font);
            (Element mover, Element text) = MountNode(scene, Past.Overline, Overflow.Hidden, thickness: 1);
            float below = change == "far shadow" ? 600 : 90;
            scene.Tree.SetTransform(mover.Node, Matrix3x2.CreateTranslation(20, Bottom - Top + below));
            TextLeaf leaf = scene.Leaf(text);
            TextShadows shadow = [new TextShadow(Red, new Vector2(0, -below - 20), 0)];
            Redraw(scene);
            Assert.Empty(Read(scene));
            Assert.InRange(leaf.Overhang, 0, TextLeaf.FarOverhang - 1);

            for (int i = 0; i < 2; i++)
            {
                Change(true);
                Redraw(scene);
                Assert.Contains(Read(scene), mark => InClip(mark));
                Assert.Equal(change is "far shadow" or "decoration", leaf.Overhang == TextLeaf.FarOverhang);
                Change(false);
                Redraw(scene);
                Assert.Empty(Read(scene));
            }

            void Change(bool on)
            {
                var line = new TextDecoration(DecorationLines.LineThrough, Thickness: on && change == "decoration" ? 200 : 1);
                switch (change)
                {
                    case "own shadow" or "far shadow":
                        scene.Tree.SetTextShadows(text.Node, on ? shadow : null);
                        break;
                    case "shadow around":
                        scene.Tree.SetTextShadows(mover.Node, on ? shadow : null);
                        break;
                    default:
                        Assert.False(Range(leaf, new SpanStyle(Decoration: line, Shadows: on && change != "decoration" ? shadow : null)));
                        break;
                }
            }
        });

    /// <summary>
    /// A text node outside the clip is drawn when its text grows past its box into the clip.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text node of a fixed height 30 px above the clip of its box, which writes nothing.
    ///
    /// Steps:
    /// - Give it a text of eight lines, whose last lines are in the clip, and the short text again.
    ///
    /// Expected:
    /// - The lines in the clip are written, and then nothing.
    /// </remarks>
    [Fact]
    public void TextGrownIntoTheClip_IsDrawn() =>
        ui.Invoke(() =>
        {
            using Font font = TestFont.Open();
            using var scene = new TextScene(font);
            (Element mover, Element text) = MountNode(scene, Past.Glyph, Overflow.Hidden, height: 10);
            scene.Tree.SetTransform(mover.Node, Matrix3x2.CreateTranslation(20, -50));
            scene.Tree.SetText(text.Node, "n");
            Redraw(scene);
            Assert.Empty(Read(scene));

            scene.Tree.SetText(text.Node, "n\nn\nn\nn\nn\nn\nn\nn\nn\nn\nn\nn");
            Redraw(scene);
            Assert.Contains(Read(scene), mark => InClip(mark));

            scene.Tree.SetText(text.Node, "n");
            Redraw(scene);
            Assert.Empty(Read(scene));
        });

    /// <summary>
    /// The first frames that find a text partly and wholly outside the clip allocate nothing: how far it draws is kept in its leaf.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text node of seven lines, drawn inside the clip of its box, in a scene of its own each time.
    ///
    /// Steps:
    /// - 10 times each, counting the bytes of the frame alone: move it so that the clip cuts it between its lines, and draw; then from
    ///   there wholly above the clip, and draw.
    ///
    /// Expected:
    /// - 0 bytes in the two frames. The first writes some of the lines, the second none.
    /// </remarks>
    [Fact]
    public void FirstFramesBesideTheClip_AllocateNothing() =>
        ui.Invoke(() =>
        {
            using Font font = TestFont.Open();
            TextScene? scene = null;
            Element mover = default;
            Element text = default;
            int whole = 0;
            _ = PerformanceAssert.DoesNotAllocate(10, _ => MountInside(), _ => MoveTo(-58));
            AssertPartly();
            _ = PerformanceAssert.DoesNotAllocate(
                10,
                _ =>
                {
                    MountInside();
                    MoveTo(-58);
                    AssertPartly();
                },
                _ => MoveTo(-300)
            );
            Assert.Empty(Read(scene!));
            scene!.Dispose();

            void MountInside()
            {
                scene?.Dispose();
                scene = new TextScene(font);
                (mover, text) = MountNode(scene, Past.Glyph, Overflow.Hidden);
                scene.Tree.SetText(text.Node, "n\nn\nn\nn\nn\nn\nn");
                Redraw(scene);
                Redraw(scene);
                whole = Read(scene).Count;
                Assert.Equal(TextLeaf.UnknownOverhang, scene.Leaf(text).LineOverhang);
                scene.Tree.SetTransform(mover.Node, Matrix3x2.Identity);
                Redraw(scene);
            }

            void MoveTo(float y)
            {
                scene!.Tree.SetTransform(mover.Node, Matrix3x2.CreateTranslation(0, y));
                Redraw(scene);
            }

            void AssertPartly()
            {
                Assert.NotEqual(TextLeaf.UnknownOverhang, scene!.Leaf(text).LineOverhang);
                Assert.InRange(Read(scene).Count, 1, whole - 1);
            }
        });

    /// <summary>
    /// In a transform, a text moved across the clip draws everything that reaches into the clip, and nothing once it is far outside.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text of three lines, in a clip of 100 x 60 at (150, 120), at scales 1 and 1.5; moved by a fraction, scaled by 0.8,
    ///   mirrored, turned by 30 degrees, and turned by 90 degrees.
    ///
    /// Steps:
    /// - Move the text across the clip from above to below by steps of 3.5 px, and draw it at each place without the clip and with it.
    ///
    /// Expected:
    /// - Under the clip, only glyphs the whole text has are written. No point of one left out is in the clip.
    /// - Nothing is written at the first and the last place, and something on the way.
    /// </remarks>
    /// <param name="mode">The transform.</param>
    /// <param name="scale">The window's scale.</param>
    [Theory]
    [MemberData(nameof(TransformsAtEachScale))]
    public void TextInATransform_DrawsAllThatReachesIntoTheClip(int mode, float scale) =>
        ui.Invoke(() =>
        {
            Matrix3x2 transform = mode switch
            {
                0 => Matrix3x2.CreateTranslation(3.3f, 5.6f),
                1 => Matrix3x2.CreateScale(0.8f),
                2 => Matrix3x2.CreateScale(-1, 1),
                3 => Matrix3x2.CreateRotation(MathF.PI / 6),
                _ => Matrix3x2.CreateRotation(MathF.PI / 2),
            };
            Assert.True(Matrix3x2.Invert(transform, out Matrix3x2 inverse));
            using Font font = TestFont.Open();
            TextLayout layout = Layout(Past.Glyph);
            Vector2 at = default;
            bool clipped = false;
            using var scene = new TextScene(font);
            Mount(scene, context =>
            {
                _ = context.LayoutText(layout, float.PositiveInfinity);
                using DrawingScope outer = clipped ? context.PushClip(Left, Top, Right - Left, Bottom - Top, default) : context.PushOpacity(1);
                using DrawingScope scope = context.PushTransform(transform);
                context.DrawText(layout, at.X, at.Y, Ink);
            });
            scene.Window.Resize(new Size(400, 300), scale);

            // From the pixels the text is placed in to logical pixels: a move is in the glyphs' places already.
            float textScale = mode == 0 ? 1 : MathF.Sqrt(MathF.Abs(transform.GetDeterminant()));
            Matrix3x2 back = Matrix3x2.CreateScale(1 / (scale * textScale)) * (mode == 0 ? Matrix3x2.Identity : transform);
            bool any = false;
            for (float move = -350; move <= 350; move += 3.5f)
            {
                at = Vector2.Transform(new Vector2(200, 150 + move), inverse);
                clipped = false;
                Redraw(scene);
                GlyphInstance[] whole = scene.Window.List.Glyphs.ToArray();
                clipped = true;
                Redraw(scene);
                var written = scene.Window.List.Glyphs.ToArray().ToHashSet();

                Assert.NotEmpty(whole);
                Assert.Subset(whole.ToHashSet(), written);
                any |= written.Count > 0;
                if (MathF.Abs(move) == 350)
                {
                    Assert.Empty(written);
                }

                foreach (GlyphInstance glyph in whole.Where(glyph => !written.Contains(glyph)))
                {
                    for (int step = 0; step < 25; step++)
                    {
                        var corner = new Vector2(glyph.X + (glyph.Width * (step % 5) / 4f), glyph.Y + (glyph.Height * (step / 5) / 4f));
                        Vector2 point = Vector2.Transform(corner, back);
                        Assert.False(point.X > Left && point.X < Right && point.Y > Top && point.Y < Bottom, $"a glyph at {point} was left out");
                    }
                }
            }

            Assert.True(any);
        });

    /// <summary>
    /// A text whose look changes while it is outside the clip is drawn when the new look reaches into it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text 90 px below its clip, which writes nothing.
    ///
    /// Steps:
    /// - Give it a shadow 110 px above it; then take the shadow away.
    ///
    /// Expected:
    /// - The shadow is written, and then nothing.
    /// </remarks>
    [Fact]
    public void ShadowGivenOutsideTheClip_IsDrawn() =>
        ui.Invoke(() =>
        {
            using Font font = TestFont.Open();
            TextLayout layout = Layout(Past.Glyph);
            using var scene = new TextScene(font);
            Mount(scene, context =>
            {
                _ = context.LayoutText(layout, float.PositiveInfinity);
                using DrawingScope scope = context.PushClip(Left, Top, Right - Left, Bottom - Top, default);
                context.DrawText(layout, 180, Bottom + 90, Ink);
            });
            Redraw(scene);
            Redraw(scene);
            Assert.Empty(Read(scene));

            _ = Range(layout, new SpanStyle(Shadows: [new TextShadow(Color.FromRgb(0xFF0000), new Vector2(0, -110), 0)]));
            Redraw(scene);
            Assert.Contains(Read(scene), mark => mark.Tag == CommandTag.StretchedGlyphs && InClip(mark));

            _ = Range(layout, default);
            Redraw(scene);
            Assert.Empty(Read(scene));
        });

    /// <summary>
    /// A node outside the clip of a scrolled box writes no text, and keeps its place for the pointer, its box, and its draw function.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A clipped box 100 px high with 20 rows of 30 px. Each row has a background, a text, a press handler, and a draw function
    ///   that fills a rectangle and draws a text.
    ///
    /// Steps:
    /// - Draw it, and read the display list.
    ///
    /// Expected:
    /// - Each draw function is called once. Each row's two rectangles are written. The texts of the rows in the box are, and none
    ///   80 px below it.
    /// - The pointer finds a row in the box, and none below it.
    /// </remarks>
    [Fact]
    public void RowsOutsideTheClip_KeepAllButTheirText() =>
        ui.Invoke(() =>
        {
            using Font font = TestFont.Open();
            int[] drawn = new int[20];
            int pressed = -1;
            using var scene = new TextScene(font);
            scene.Mount(() =>
            {
                Element[] rows =
                [
                    .. Enumerable
                        .Range(0, drawn.Length)
                        .Select(row =>
                        {
                            var layout = new TextLayout("nn", Style);
                            Element text = Elements
                                .Text("HH")
                                .FontSize(20)
                                .Height(30)
                                .FlexShrink(0)
                                .Background(Color.FromRgb(0xEEEEEE))
                                .Draw(
                                    (DrawingContext context, Rect box) =>
                                    {
                                        drawn[row]++;
                                        context.FillRect(box.X, box.Y, 5, 5, Ink);
                                        _ = context.LayoutText(layout, float.PositiveInfinity);
                                        context.DrawText(layout, box.X + 50, box.Y + 5, Ink);
                                    }
                                );
                            scene.Tree.AddPointerHandler(text.Node, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => pressed = row);
                            return text;
                        }),
                ];
                return Column(rows).Width(200).Height(100).Overflow(Overflow.Hidden, Overflow.Hidden);
            });
            Array.Clear(drawn);
            Redraw(scene);

            Assert.All(drawn, count => Assert.Equal(1, count));
            List<Mark> marks = Read(scene);
            Assert.Equal(2 * drawn.Length, marks.Count(mark => mark.Tag == CommandTag.FillRect));
            List<Mark> glyphs = marks.FindAll(mark => mark.Tag == CommandTag.GlyphRun);
            Assert.Equal(4 * 4, glyphs.Count(mark => mark.Top < 120));
            Assert.InRange(glyphs.Max(mark => mark.Top), 0, 180);

            scene.Mouse(PointerInputKind.Down, 10, 95, PointerButton.Left);
            Assert.Equal(3, pressed);
            pressed = -1;
            scene.Mouse(PointerInputKind.Up, 10, 95, PointerButton.Left);
            scene.Mouse(PointerInputKind.Down, 10, 110, PointerButton.Left);
            Assert.Equal(-1, pressed);
        });

    private static TextLayout Layout(Past past)
    {
        var layout = new TextLayout(TextOf(past), Style);
        if (LookOf(past) != default)
        {
            _ = Range(layout, LookOf(past));
        }

        if (past == Past.Backgrounds)
        {
            _ = (layout.Leaf.Selection ??= new LeafSelection()).Set(2, 9, Selected, null);
        }

        return layout;
    }

    // The text that draws this. A right-to-left mark gives a line its direction.
    private static string TextOf(Past past) => past == Past.HangingSpaces ? "\u200FnHg            \n\u200FHn" : Text;

    // The look of the whole text that draws this.
    private static SpanStyle LookOf(Past past) =>
        past switch
        {
            Past.Shadow => new SpanStyle(Shadows: [new TextShadow(Red, new Vector2(45, -35), 0)]),
            Past.BlurredShadow => new SpanStyle(Shadows: [new TextShadow(Red, default, 24)]),
            Past.DoubleUnderline => new SpanStyle(Decoration: new TextDecoration(DecorationLines.Underline, DecorationStyle.Double, Thickness: 12)),
            Past.WavyUnderline => new SpanStyle(Decoration: new TextDecoration(DecorationLines.Underline, DecorationStyle.Wavy, Thickness: 12)),
            Past.Overline => new SpanStyle(Decoration: new TextDecoration(DecorationLines.Overline | DecorationLines.LineThrough, Thickness: 30)),
            Past.ShadowOfUnderline => new SpanStyle(
                Decoration: new TextDecoration(DecorationLines.Underline),
                Shadows: [new TextShadow(Red, new Vector2(-45, 35), 20)]
            ),
            Past.Backgrounds or Past.HangingSpaces => new SpanStyle(Background: Color.FromRgb(0xFFFF00)),
            _ => default,
        };

    // A box of 100 x 60 at the clip, with the text in a box of its own that a transform moves.
    private static (Element Mover, Element Text) MountNode(
        TextScene scene,
        Past past,
        Overflow overflow,
        float thickness = 0,
        float height = float.NaN
    )
    {
        Element mover = default;
        Element text = default;
        scene.Mount(() =>
        {
            SpanStyle look =
                thickness > 0 ? new SpanStyle(Decoration: new TextDecoration(DecorationLines.Overline, Thickness: thickness)) : LookOf(past);
            text = Elements
                .Text(
                    (ref w) =>
                    {
                        if (look == default)
                        {
                            w.Write(TextOf(past));
                            return;
                        }

                        using (w.Style(look))
                        {
                            w.Write(TextOf(past));
                        }
                    }
                )
                .FontSize(20)
                .LineHeight(8)
                .Foreground(Ink);
            if (!float.IsNaN(height))
            {
                _ = text.Height(height);
            }

            mover = Row(text.FlexShrink(0)).AlignItems(AlignItems.Start).Width(100).Height(60).FlexShrink(0);
            return Box(Row(mover).Width(Right - Left).Height(Bottom - Top).Overflow(overflow, overflow)).Padding(Left, Top, 0, 0);
        });
        if (past == Past.Backgrounds)
        {
            scene.Tree.SetTextSelection(text.Node, 2, 9, Selected, null);
        }

        return (mover, text);
    }

    // Gives the whole text one look. Returns whether it needs a layout.
    private static bool Range(TextLayout layout, in SpanStyle look) => Range(layout.Leaf, look);

    private static bool Range(TextLeaf leaf, in SpanStyle look)
    {
        var writer = new TextRangeWriter();
        writer.Reset();
        writer.Open(0, look, -1);
        writer.Close(leaf.Length);
        writer.Finish(leaf.Length);
        _ = leaf.TakeRanges(writer, out bool layout);
        return layout;
    }

    // A mark is in pixels.
    private static bool InClip(Mark mark, float scale = 1) =>
        mark.Right > Left * scale && mark.Left < Right * scale && mark.Bottom > Top * scale && mark.Top < Bottom * scale;

    // What the last frame wrote, each thing with the edges it is drawn in.
    private static List<Mark> Read(TextScene scene)
    {
        var marks = new List<Mark>();
        DisplayListReader reader = scene.Window.List.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.FillRect:
                    FillRectCommand rect = reader.ReadFillRect();
                    marks.Add(new Mark(tag, rect.X, rect.Y, rect.X + rect.Width, rect.Y + rect.Height, rect.Color));
                    break;
                case CommandTag.Line:
                    CurveCommand line = reader.ReadCurve();
                    marks.Add(new Mark(tag, line.A, line.B - (line.Width / 2), line.C, line.D + (line.Width / 2), line.Color));
                    break;
                case CommandTag.Path:
                    PathCommand path = reader.ReadPath();
                    Vector4 around = path.Record.Box;
                    marks.Add(new Mark(tag, around.X, around.Y, around.X + around.Z, around.Y + around.W, path.Color));
                    break;
                case CommandTag.Shadow:
                    ShadowCommand shadow = reader.ReadShadow();
                    float reach = shadow.Spread + (3 * shadow.Sigma);
                    (float x, float y) = (shadow.X + shadow.Offset.X, shadow.Y + shadow.Offset.Y);
                    marks.Add(new Mark(tag, x - reach, y - reach, x + shadow.Width + reach, y + shadow.Height + reach, shadow.Color));
                    break;
                case CommandTag.StretchedGlyphs:
                    foreach (StretchedGlyph glyph in reader.ReadStretchedGlyphs(out Color color))
                    {
                        // The room of a glyph without ink has no size, in the frame that asks the atlas for its shadow alone.
                        if (glyph.Width == 0)
                        {
                            continue;
                        }

                        marks.Add(new Mark(tag, glyph.X, glyph.Y, glyph.X + glyph.Width, glyph.Y + glyph.Height, color));
                    }

                    break;
                case CommandTag.GlyphRun:
                    GlyphRunCommand run = reader.ReadGlyphRun();
                    foreach (GlyphInstance glyph in run.Glyphs)
                    {
                        marks.Add(new Mark(tag, glyph.X, glyph.Y, glyph.X + glyph.Width, glyph.Y + glyph.Height, run.Color));
                    }

                    break;
                case CommandTag.PushState:
                    _ = reader.ReadState(out _);
                    break;
                case CommandTag.Pop:
                    reader.ReadPop();
                    break;
                default:
                    Assert.Fail($"The text drew a {tag}.");
                    break;
            }
        }

        return marks;
    }

    private static void Mount(TextScene scene, Action<DrawingContext> draw) =>
        scene.Mount(() => Box().Width(400).Height(300).Draw((DrawingContext context, Rect box) => draw(context)));

    private static void Redraw(TextScene scene)
    {
        // A frame with nothing marked draws nothing.
        scene.Tree.MainWindow.MarkRootsToBuild();
        scene.Window.RequestFrame();
        scene.Draw();
    }

    private readonly record struct Mark(CommandTag Tag, float Left, float Top, float Right, float Bottom, Color Color);
}
