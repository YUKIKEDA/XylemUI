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
    /// - Every glyph written under the clip is one of the whole line. No point of a glyph left out is in the clip. Fewer than 60
    ///   glyphs are written.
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

                Assert.InRange(written.Count, 1, 60);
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
