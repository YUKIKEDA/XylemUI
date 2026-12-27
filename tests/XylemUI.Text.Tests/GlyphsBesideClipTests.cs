using System.Numerics;
using static XylemUI.Elements;

namespace XylemUI.Text.Tests;

// The glyphs of a line that are beside the clip, which the display list leaves out (design §5.0, "Glyphs beside the clip", roadmap
// row T25).
[Collection(UiThreadGroup.Name)]
public sealed class GlyphsBesideClipTests(UiThreadFixture ui) : IDisposable
{
    private static readonly TextStyle Style = new(FontRequest.Default, 20, TestFont.Japanese, float.NaN);
    private static readonly Color Ink = Color.FromRgb(0x202020);
    private static readonly string Long = string.Concat(Enumerable.Repeat("nH n", 500));

    private readonly Font _font = TestFont.Open();

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// A line longer than its clip writes only the glyphs near the clip, each where the whole line has it, and leaves out none that
    /// reaches into the clip.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line of 2,000 characters, drawn from x = -5,000 inside a clip of 100 x 60 at (50, 40), at scales 1 and 1.5; plain, moved
    ///   by a fraction, scaled by 0.8, mirrored, turned by 30 degrees, and turned by 90 degrees.
    ///
    /// Steps:
    /// - Draw the line without the clip and with it.
    ///
    /// Expected:
    /// - Every glyph written under the clip is one of the whole line. No point of a glyph left out is in the clip. At most 256
    ///   glyphs are written: the clip shows about 20, and the line is cut in blocks of 64.
    /// </remarks>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void LongLine_WritesTheGlyphsNearTheClip(int mode) =>
        ui.Invoke(() =>
        {
            var clip = new Rect(50, 40, 100, 60);
            Matrix3x2 transform = Transform(mode);

            // The line runs through the middle of the clip, 5,000 px from its start.
            Assert.True(Matrix3x2.Invert(transform, out Matrix3x2 inverse));
            Vector2 at = Vector2.Transform(new Vector2(100, 70), inverse) - new Vector2(5_000, 12);
            bool clipped = false;
            using var scene = new TextScene(_font);
            Mount(scene, context =>
            {
                var layout = new TextLayout(Long, Style);
                _ = context.LayoutText(layout, float.PositiveInfinity);
                using DrawingScope outer = clipped ? context.PushClip(clip.X, clip.Y, clip.Width, clip.Height, default) : context.PushOpacity(1);
                using DrawingScope scope = context.PushTransform(transform);
                context.DrawText(layout, at.X, at.Y, Ink);
            });
            foreach (float scale in (float[])[1, 1.5f])
            {
                scene.Window.Resize(new Size(400, 300), scale);
                clipped = false;
                Redraw(scene);
                GlyphInstance[] whole = scene.Window.List.Glyphs.ToArray();
                clipped = true;
                Redraw(scene);
                var written = scene.Window.List.Glyphs.ToArray().ToHashSet();

                Assert.InRange(written.Count, 1, 256);
                Assert.Subset(whole.ToHashSet(), written);

                // From the pixels the text is placed in to logical pixels: a move is in the glyphs' places already.
                float textScale = mode <= 1 ? 1 : MathF.Sqrt(MathF.Abs(transform.GetDeterminant()));
                Matrix3x2 back = Matrix3x2.CreateScale(1 / (scale * textScale)) * (mode <= 1 ? Matrix3x2.Identity : transform);
                foreach (GlyphInstance glyph in whole.Where(glyph => !written.Contains(glyph)))
                {
                    for (int step = 0; step < 25; step++)
                    {
                        var corner = new Vector2(glyph.X + (glyph.Width * (step % 5) / 4f), glyph.Y + (glyph.Height * (step / 5) / 4f));
                        Vector2 point = Vector2.Transform(corner, back);
                        Assert.False(
                            point.X > clip.X && point.X < clip.X + clip.Width && point.Y > clip.Y && point.Y < clip.Y + clip.Height,
                            $"a glyph at {point} was left out"
                        );
                    }
                }
            }
        });

    /// <summary>
    /// A line drawn again from its kept places is drawn anew when the clip it left glyphs out under changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A kept layout and a new one of the same 2,000 characters, drawn at one place in a clip 100 px wide, for 3 frames.
    ///
    /// Steps:
    /// - Move the clip by 200 px, make it wider, and take it away; draw 3 frames each time.
    ///
    /// Expected:
    /// - In each frame both layouts write the same glyphs, and after 3 frames the kept one holds its places.
    /// </remarks>
    [Fact]
    public void KeptLine_IsDrawnAnewUnderAnotherClip() =>
        ui.Invoke(() =>
        {
            var kept = new TextLayout(Long, Style);
            float left = 50;
            float width = 100;
            using var scene = new TextScene(_font);
            Mount(scene, context =>
            {
                DrawIn(context, kept, left, width);
                DrawIn(context, new TextLayout(Long, Style), left, width);
            });
            foreach ((float x, float w) in ((float, float)[])[(50, 100), (250, 100), (250, 140), (-10_000, 40_000)])
            {
                left = x;
                width = w;
                for (int frame = 0; frame < 3; frame++)
                {
                    Redraw(scene);
                    ReadOnlySpan<GlyphInstance> glyphs = scene.Window.List.Glyphs;
                    int half = glyphs.Length / 2;
                    Assert.True(half > 0);
                    Assert.Equal(glyphs[half..].ToArray(), glyphs[..half].ToArray());
                }

                Assert.NotNull(kept.Placed!.Atlas);
            }
        });

    /// <summary>
    /// A long line with ranges, selected or not, draws under a clip the glyphs, the backgrounds, and the lines that the whole line
    /// draws there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line of 2,000 characters in ranges of 7: a color, a background, an underline, and none, in turn; drawn in a clip 200 px
    ///   wide from its start, from 5,000 px on, and up to its end; without a selection and with one from 5 to 1,995.
    ///
    /// Steps:
    /// - Draw the line without the clip and with it.
    ///
    /// Expected:
    /// - The glyphs under the clip are a part of the whole line's, each with its color, and no glyph beside them reaches into the
    ///   clip. At most 256 are written.
    /// - The rectangles and the lines, cut to the clip, are the whole line's.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LongLineWithRanges_DrawsWhatTheWholeLineDraws(bool selected) =>
        ui.Invoke(() =>
        {
            var layout = new TextLayout(Long, Style);
            var writer = new TextRangeWriter();
            SpanStyle[] looks =
            [
                new(Color: Color.FromRgb(0xC00000)),
                new(Background: Color.FromRgb(0xFFFF00)),
                new(Decoration: new TextDecoration(DecorationLines.Underline)),
                default,
            ];
            writer.Reset();
            for (int at = 0; at < Long.Length; at += 7)
            {
                writer.Open(at, looks[(at / 7) % looks.Length], -1);
                writer.Close(Math.Min(at + 7, Long.Length));
            }

            writer.Finish(Long.Length);
            _ = layout.Leaf.TakeRanges(writer, out _);
            if (selected)
            {
                _ = (layout.Leaf.Selection ??= new LeafSelection()).Set(5, 1_995, Color.FromRgb(0x80C0FF), null);
            }

            float left = 0;
            bool clipped = false;
            float width = 0;
            using var scene = new TextScene(_font);
            Mount(scene, context =>
            {
                width = context.LayoutText(layout, float.PositiveInfinity).Width;
                if (!clipped)
                {
                    context.DrawText(layout, left, 10, Ink);
                    return;
                }

                using (context.PushClip(0, 0, 200, 300, default))
                {
                    context.DrawText(layout, left, 10, Ink);
                }
            });
            foreach (int place in (int[])[0, 1, 2])
            {
                left = place switch
                {
                    0 => 0,
                    1 => -5_000,
                    _ => 200 - width,
                };
                clipped = false;
                Redraw(scene);
                ((GlyphInstance Glyph, Color Color)[] wholeGlyphs, List<TextScene.Drawn> wholeShapes) = Read(scene);
                clipped = true;
                Redraw(scene);
                ((GlyphInstance Glyph, Color Color)[] glyphs, List<TextScene.Drawn> shapes) = Read(scene);

                Assert.InRange(glyphs.Length, 1, 256);
                int first = Array.IndexOf(wholeGlyphs, glyphs[0]);
                Assert.True(first >= 0);
                Assert.Equal(wholeGlyphs[first..(first + glyphs.Length)], glyphs);
                Assert.DoesNotContain(wholeGlyphs[..first], drawn => drawn.Glyph.X + drawn.Glyph.Width > 0);
                Assert.DoesNotContain(wholeGlyphs[(first + glyphs.Length)..], drawn => drawn.Glyph.X < 200);
                Assert.Equal(wholeShapes, shapes);
            }
        });

    // The glyphs of the last frame with their colors, and its rectangles and lines cut to the first 200 px.
    private static ((GlyphInstance Glyph, Color Color)[] Glyphs, List<TextScene.Drawn> Shapes) Read(TextScene scene)
    {
        var glyphs = new List<(GlyphInstance, Color)>();
        var shapes = new List<TextScene.Drawn>();
        DisplayListReader reader = scene.Window.List.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.FillRect:
                    FillRectCommand rect = reader.ReadFillRect();
                    Cut(rect.X, rect.X + rect.Width, (from, to) =>
                        shapes.Add(new TextScene.Drawn(tag, from, rect.Y, to, rect.Height, rect.Color, 0, null))
                    );
                    break;
                case CommandTag.Line:
                    CurveCommand line = reader.ReadCurve();
                    Cut(line.A, line.C, (from, to) =>
                        shapes.Add(new TextScene.Drawn(tag, from, line.B, to, line.D, line.Color, 0, null, line.Width))
                    );
                    break;
                case CommandTag.GlyphRun:
                    GlyphRunCommand run = reader.ReadGlyphRun();
                    foreach (GlyphInstance glyph in run.Glyphs)
                    {
                        glyphs.Add((glyph, run.Color));
                    }

                    break;
                case CommandTag.PushState:
                    _ = reader.ReadState(out _);
                    break;
                case CommandTag.Pop:
                    reader.ReadPop();
                    break;
                default:
                    Assert.Fail($"The line drew a {tag}.");
                    break;
            }
        }

        return (glyphs.ToArray(), shapes);

        static void Cut(float from, float to, Action<float, float> add)
        {
            from = MathF.Max(from, 0);
            to = MathF.Min(to, 200);
            if (from < to)
            {
                add(from, to);
            }
        }
    }

    private static void DrawIn(DrawingContext context, TextLayout layout, float left, float width)
    {
        _ = context.LayoutText(layout, float.PositiveInfinity);
        using DrawingScope scope = context.PushClip(left, 0, width, 300, default);
        context.DrawText(layout, -3_000, 10, Ink);
    }

    private static Matrix3x2 Transform(int mode) =>
        mode switch
        {
            0 => Matrix3x2.Identity,
            1 => Matrix3x2.CreateTranslation(3.3f, 5.6f),
            2 => Matrix3x2.CreateScale(0.8f),
            3 => Matrix3x2.CreateScale(-1, 1),
            4 => Matrix3x2.CreateRotation(MathF.PI / 6),
            _ => Matrix3x2.CreateRotation(MathF.PI / 2),
        };

    private static void Mount(TextScene scene, Action<DrawingContext> draw) =>
        scene.Mount(() => Box().Width(400).Height(300).Draw((DrawingContext context, Rect box) => draw(context)));

    private static void Redraw(TextScene scene)
    {
        // A frame with nothing marked draws nothing.
        scene.Tree.MarkRootsToBuild();
        scene.Window.RequestFrame();
        scene.Draw();
    }
}
