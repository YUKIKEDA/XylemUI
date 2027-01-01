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

    // Of 2,000 characters too: a line read from left to right with Hebrew words in it, and one read from right to left with Latin ones.
    private static readonly string Mixed = string.Concat(Enumerable.Repeat("nH \u05D0\u05D1\u05D2 12 ", 200));
    private static readonly string Turned = string.Concat(Enumerable.Repeat("\u05D0\u05D1 nH \u05D2 12", 200))[..1_999] + " ";

    private readonly Font _font = TestFont.Open();

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// A line longer than its clip writes only the glyphs near the clip, each where the whole line has it, and leaves out none that
    /// reaches into the clip.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line of 2,000 characters, drawn from x = -5,000 inside a clip of 100 x 60 at (50, 40), at scales 1 and 1.5; plain, moved
    ///   by a fraction, scaled by 0.8, mirrored, turned by 30 degrees, and turned by 90 degrees. The line is of Latin letters, or of
    ///   Latin and Hebrew words read from left to right or from right to left, whose glyphs are not in the order of the text.
    ///
    /// Steps:
    /// - Draw the line without the clip and with it.
    ///
    /// Expected:
    /// - Every glyph written under the clip is one of the whole line. No point of a glyph left out is in the clip. At most 256
    ///   glyphs are written: the clip shows about 20, and the line is cut in blocks of 64.
    /// </remarks>
    /// <param name="mode">How the line is placed.</param>
    /// <param name="text">Which line.</param>
    [Theory]
    [InlineData(0, "latin")]
    [InlineData(1, "latin")]
    [InlineData(2, "latin")]
    [InlineData(3, "latin")]
    [InlineData(4, "latin")]
    [InlineData(5, "latin")]
    [InlineData(0, "mixed")]
    [InlineData(4, "mixed")]
    [InlineData(0, "turned")]
    [InlineData(3, "turned")]
    public void LongLine_WritesTheGlyphsNearTheClip(int mode, string text) =>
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
                var layout = new TextLayout(LineOf(text), Style);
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
    /// A line drawn again from its kept places is drawn anew when the clip it left glyphs out under changes, or its place along it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A kept layout and a new one of the same 2,000 characters, Latin, or mixed as above, drawn at one place in a clip 100 px wide, for 3 frames.
    ///
    /// Steps:
    /// - Move the clip by 200 px, move the line by 200 px under it, there and back, make the clip wider, and take it away; draw 3
    ///   frames each time.
    ///
    /// Expected:
    /// - In each frame both layouts write the same glyphs, and after 3 frames the kept one holds its places.
    /// </remarks>
    /// <param name="text">Which line.</param>
    [Theory]
    [InlineData("latin")]
    [InlineData("mixed")]
    [InlineData("turned")]
    public void KeptLine_IsDrawnAnewUnderAnotherClip(string text) =>
        ui.Invoke(() =>
        {
            var kept = new TextLayout(LineOf(text), Style);
            float left = 50;
            float width = 100;
            float at = -3_000;
            using var scene = new TextScene(_font);
            Mount(scene, context =>
            {
                DrawIn(context, kept, at, left, width);
                DrawIn(context, new TextLayout(LineOf(text), Style), at, left, width);
            });
            (float Left, float Width, float Move)[] steps =
            [
                (50, 100, 0),
                (250, 100, 0),
                (250, 100, 200),
                (250, 100, 0),
                (250, 140, 0),
                (-10_000, 40_000, 0),
            ];
            foreach ((float x, float w, float move) in steps)
            {
                at = move - 3_000;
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
    ///   wide from its left end, from 5,000 px on, and up to its right end; without a selection and with one from 5 to 1,995. The line
    ///   is of Latin letters, or mixed as above.
    ///
    /// Steps:
    /// - Draw the line without the clip and with it.
    ///
    /// Expected:
    /// - The glyphs under the clip are a part of the whole line's, each with its color, and no glyph beside them reaches into the
    ///   clip. At most 256 are written.
    /// - The rectangles and the lines, cut to the clip, are the whole line's.
    /// </remarks>
    /// <param name="text">Which line.</param>
    /// <param name="selected">Whether the line has the selection.</param>
    [Theory]
    [InlineData("latin", false)]
    [InlineData("latin", true)]
    [InlineData("mixed", false)]
    [InlineData("mixed", true)]
    [InlineData("turned", false)]
    [InlineData("turned", true)]
    public void LongLineWithRanges_DrawsWhatTheWholeLineDraws(string text, bool selected) =>
        ui.Invoke(() =>
        {
            var layout = new TextLayout(LineOf(text), Style);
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

    /// <summary>
    /// What the clip leaves whole: a line that is not long, a line of a font that tells no box, and a line in a rounded clip.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line drawn from x = -500 in a clip 100 px wide: 255 characters; 2,000 characters in the test font with the box of its
    ///   head table emptied; and 2,000 characters in a clip with round corners.
    ///
    /// Steps:
    /// - Draw the line without the clip and with it.
    ///
    /// Expected:
    /// - The same glyphs both times.
    /// </remarks>
    /// <param name="length">The line's characters.</param>
    /// <param name="boxed">Whether the font tells its box.</param>
    /// <param name="radius">The clip's corner radius.</param>
    [Theory]
    [InlineData(255, true, 0)]
    [InlineData(2_000, false, 0)]
    [InlineData(2_000, true, 8)]
    public void LineNotCut_IsWrittenWhole(int length, bool boxed, float radius) =>
        ui.Invoke(() =>
        {
            using Font font = boxed ? TestFont.Open() : TestFont.OpenWithoutBox();
            Assert.Equal(boxed, float.IsFinite(font.ReachLeft) && float.IsFinite(font.ReachRight));
            bool clipped = false;
            using var scene = new TextScene(font);
            Mount(scene, context =>
            {
                var layout = new TextLayout(Long[..length], Style);
                _ = context.LayoutText(layout, float.PositiveInfinity);
                using DrawingScope scope = clipped ? context.PushClip(50, 0, 100, 300, new CornerRadii(radius)) : context.PushOpacity(1);
                context.DrawText(layout, -500, 10, Ink);
            });
            Redraw(scene);
            GlyphInstance[] whole = scene.Window.List.Glyphs.ToArray();
            clipped = true;
            Redraw(scene);

            Assert.True(whole.Length > length / 2);
            Assert.Equal(whole, scene.Window.List.Glyphs.ToArray());
        });

    /// <summary>
    /// A glyph whose ink reaches farther than the box of its font says is not left out of the clip.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test font with a box 1 unit wide and an em of 200 units: the ink of its letters reaches more than 2 em to the right of
    ///   their origins, or to the left. A line of 2,000 characters, drawn from x = -4,000 in a clip 100 px wide.
    ///
    /// Steps:
    /// - Draw the line without the clip and with it.
    ///
    /// Expected:
    /// - Fewer than half of the glyphs are written under the clip, and none of those left out reaches into it.
    /// </remarks>
    /// <param name="left">Whether the ink is left of the origins.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GlyphBeyondTheFontsBox_IsWritten(bool left) =>
        ui.Invoke(() =>
        {
            using Font font = TestFont.OpenWithFalseBox(left);
            Assert.InRange(left ? font.ReachLeft : font.ReachRight, 1, 1.01f);
            bool clipped = false;
            using var scene = new TextScene(font);
            Mount(scene, context =>
            {
                var layout = new TextLayout(Long, Style);
                _ = context.LayoutText(layout, float.PositiveInfinity);
                using DrawingScope scope = clipped ? context.PushClip(50, 0, 100, 300, default) : context.PushOpacity(1);
                context.DrawText(layout, -4_000, 10, Ink);
            });
            Redraw(scene);
            GlyphInstance[] whole = scene.Window.List.Glyphs.ToArray();
            clipped = true;
            Redraw(scene);
            var written = new HashSet<GlyphInstance>(scene.Window.List.Glyphs.ToArray());

            Assert.InRange(written.Count, 1, whole.Length / 2);
            Assert.True((left ? font.ReachLeft : font.ReachRight) > 2);
            Assert.DoesNotContain(whole, glyph => !written.Contains(glyph) && glyph.X < 150 && glyph.X + glyph.Width > 50);
        });

    /// <summary>
    /// The shadow of a long line is drawn whole, while its text is cut at the clip.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line of 2,000 characters in one range with a red shadow, not blurred, drawn from x = -5,000 in a clip 200 px wide.
    ///
    /// Steps:
    /// - Draw the line in a clip wider than it and in the narrow one, and read the glyphs of the shadow and of the text.
    ///
    /// Expected:
    /// - The same glyphs of the shadow both times. Those of the text are at most 256 in the narrow clip, and more than 1,000 in the wide one.
    /// </remarks>
    [Fact]
    public void ShadowOfALongLine_IsWrittenWhole() =>
        ui.Invoke(() =>
        {
            var layout = new TextLayout(Long, Style);
            var writer = new TextRangeWriter();
            writer.Reset();
            writer.Open(0, new SpanStyle(Shadows: [new TextShadow(Color.FromRgb(0xFF0000), new Vector2(3, 4), 0)]), -1);
            writer.Close(Long.Length);
            writer.Finish(Long.Length);
            _ = layout.Leaf.TakeRanges(writer, out _);
            bool clipped = false;
            using var scene = new TextScene(_font);
            Mount(scene, context =>
            {
                _ = context.LayoutText(layout, float.PositiveInfinity);
                using DrawingScope scope = context.PushClip(clipped ? 0 : -10_000, 0, clipped ? 200 : 60_000, 300, default);
                context.DrawText(layout, -5_000, 10, Ink);
            });
            Redraw(scene);
            (StretchedGlyph[] whole, int wholeText) = ReadShadow(scene);
            clipped = true;
            Redraw(scene);
            (StretchedGlyph[] cut, int cutText) = ReadShadow(scene);

            Assert.True(whole.Length > 1_000);
            Assert.Equal(whole, cut);
            Assert.True(wholeText > 1_000);
            Assert.InRange(cutText, 1, 256);
        });

    // The glyphs of the shadow in the last frame, and how many the text has.
    private static (StretchedGlyph[] Shadow, int Text) ReadShadow(TextScene scene)
    {
        StretchedGlyph[] shadow = [];
        int text = 0;
        DisplayListReader reader = scene.Window.List.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            if (tag == CommandTag.StretchedGlyphs)
            {
                shadow = [.. shadow, .. reader.ReadStretchedGlyphs(out _)];
            }
            else if (tag == CommandTag.GlyphRun)
            {
                text += reader.ReadGlyphRun().Glyphs.Length;
            }
            else if (tag == CommandTag.PushState)
            {
                _ = reader.ReadState(out _);
            }
            else
            {
                Assert.Equal(CommandTag.Pop, tag);
                reader.ReadPop();
            }
        }

        return (shadow, text);
    }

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

    private static void DrawIn(DrawingContext context, TextLayout layout, float x, float left, float width)
    {
        _ = context.LayoutText(layout, float.PositiveInfinity);
        using DrawingScope scope = context.PushClip(left, 0, width, 300, default);
        context.DrawText(layout, x, 10, Ink);
    }

    private static string LineOf(string text) =>
        text switch
        {
            "mixed" => Mixed,
            "turned" => Turned,
            _ => Long,
        };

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
        scene.Tree.MainWindow.MarkRootsToBuild();
        scene.Window.RequestFrame();
        scene.Draw();
    }
}
