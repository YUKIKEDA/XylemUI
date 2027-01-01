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
    private static readonly TextStyle Style = new(FontRequest.Default, 20, TestFont.Japanese, 8);
    private static readonly Color Ink = Color.FromRgb(0x202020);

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

        /// <summary>A thick overline.</summary>
        Overline,

        /// <summary>The blurred shadow of an underline.</summary>
        ShadowOfUnderline,

        /// <summary>The backgrounds of a range and of the selection, which end with their line.</summary>
        Backgrounds,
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
                reached |= outside && whole.Exists(InClip);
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
                Past.Glyph or Past.DoubleUnderline or Past.Overline => !sideways,
                Past.Backgrounds => false,
                _ => true,
            };
            Assert.True(reached || !reaches);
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
    /// - A text 20 px below its clip, which writes nothing.
    ///
    /// Steps:
    /// - Give it a shadow 40 px above it; then take the shadow away.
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
                context.DrawText(layout, 180, Bottom + 20, Ink);
            });
            Redraw(scene);
            Redraw(scene);
            Assert.Empty(Read(scene));

            Range(layout, new SpanStyle(Shadows: [new TextShadow(Color.FromRgb(0xFF0000), new Vector2(0, -40), 0)]));
            Redraw(scene);
            Assert.Contains(Read(scene), mark => mark.Tag == CommandTag.StretchedGlyphs && InClip(mark));

            Range(layout, default);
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
    /// - Each draw function is called once. Each row's two rectangles are written. Only the texts of the rows in the box are.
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
                Column()
                    .Width(200)
                    .Height(100)
                    .Overflow(Overflow.Hidden, Overflow.Hidden)
                    .Children([
                        .. Enumerable
                            .Range(0, drawn.Length)
                            .Select(row =>
                            {
                                var layout = new TextLayout("nn", Style);
                                return Elements
                                    .Text("HH")
                                    .FontSize(20)
                                    .Height(30)
                                    .FlexShrink(0)
                                    .Background(Color.FromRgb(0xEEEEEE))
                                    .OnPointerDown(_ => pressed = row)
                                    .Draw(
                                        (DrawingContext context, Rect box) =>
                                        {
                                            drawn[row]++;
                                            context.FillRect(box.X, box.Y, 5, 5, Ink);
                                            _ = context.LayoutText(layout, float.PositiveInfinity);
                                            context.DrawText(layout, box.X + 50, box.Y + 5, Ink);
                                        }
                                    );
                            }),
                    ])
            );
            Redraw(scene);

            Assert.All(drawn, count => Assert.Equal(1, count));
            List<Mark> marks = Read(scene);
            Assert.Equal(2 * drawn.Length, marks.Count(mark => mark.Tag == CommandTag.FillRect));
            Assert.Equal(4 * 4, marks.Count(mark => mark.Tag == CommandTag.GlyphRun));

            scene.Mouse(PointerInputKind.Down, 10, 95, PointerButton.Left);
            Assert.Equal(3, pressed);
            pressed = -1;
            scene.Mouse(PointerInputKind.Up, 10, 95, PointerButton.Left);
            scene.Mouse(PointerInputKind.Down, 10, 110, PointerButton.Left);
            Assert.Equal(-1, pressed);
        });

    private static TextLayout Layout(Past past)
    {
        var layout = new TextLayout(Text, Style);
        switch (past)
        {
            case Past.Shadow:
                Range(layout, new SpanStyle(Shadows: [new TextShadow(Color.FromRgb(0xFF0000), new Vector2(45, -35), 0)]));
                break;
            case Past.BlurredShadow:
                Range(layout, new SpanStyle(Shadows: [new TextShadow(Color.FromRgb(0xFF0000), default, 24)]));
                break;
            case Past.DoubleUnderline:
                Range(layout, new SpanStyle(Decoration: new TextDecoration(DecorationLines.Underline, DecorationStyle.Double, Thickness: 12)));
                break;
            case Past.Overline:
                Range(layout, new SpanStyle(Decoration: new TextDecoration(DecorationLines.Overline | DecorationLines.LineThrough, Thickness: 30)));
                break;
            case Past.ShadowOfUnderline:
                Range(
                    layout,
                    new SpanStyle(
                        Decoration: new TextDecoration(DecorationLines.Underline),
                        Shadows: [new TextShadow(Color.FromRgb(0xFF0000), new Vector2(-45, 35), 20)]
                    )
                );
                break;
            case Past.Backgrounds:
                Range(layout, new SpanStyle(Background: Color.FromRgb(0xFFFF00)));
                _ = (layout.Leaf.Selection ??= new LeafSelection()).Set(2, 9, Color.FromRgb(0x80C0FF), null);
                break;
            default:
                break;
        }

        return layout;
    }

    // Gives the whole text one look.
    private static void Range(TextLayout layout, in SpanStyle look)
    {
        var writer = new TextRangeWriter();
        writer.Reset();
        writer.Open(0, look, -1);
        writer.Close(Text.Length);
        writer.Finish(Text.Length);
        _ = layout.Leaf.TakeRanges(writer, out _);
    }

    private static bool InClip(Mark mark) => mark.Right > Left && mark.Left < Right && mark.Bottom > Top && mark.Top < Bottom;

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
                case CommandTag.Shadow:
                    ShadowCommand shadow = reader.ReadShadow();
                    float reach = shadow.Spread + (3 * shadow.Sigma);
                    (float x, float y) = (shadow.X + shadow.Offset.X, shadow.Y + shadow.Offset.Y);
                    marks.Add(new Mark(tag, x - reach, y - reach, x + shadow.Width + reach, y + shadow.Height + reach, shadow.Color));
                    break;
                case CommandTag.StretchedGlyphs:
                    foreach (StretchedGlyph glyph in reader.ReadStretchedGlyphs(out Color color))
                    {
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
        scene.Tree.MarkRootsToBuild();
        scene.Window.RequestFrame();
        scene.Draw();
    }

    private readonly record struct Mark(CommandTag Tag, float Left, float Top, float Right, float Bottom, Color Color);
}
