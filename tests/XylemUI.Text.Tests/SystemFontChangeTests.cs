using XylemUI.Text.LineBreak;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Text.Tests;

// What Core does when the OS's fonts change (design §4.5, "OS のフォントの変化"): the text is measured again, every window builds its
// lists again, and the fonts the change retired are closed once every window that draws has drawn. The tests install no font: a
// provider over the test font raises the change itself, and retires the fonts the test gives it.
[Collection(UiThreadGroup.Name)]
public sealed class SystemFontChangeTests(UiThreadFixture ui) : IDisposable
{
    private readonly Font _font = TestFont.Open();

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// A change measures the window's text again in its next frame, which builds the window's list, and closes the fonts it
    /// retired after that frame, not before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of the text "nn", drawn once, over a provider that retires a second font at the change.
    ///
    /// Steps:
    /// - Raise the change; run the frame it asked for.
    ///
    /// Expected:
    /// - Before the frame: the leaf is marked for layout, a frame is asked for, one window is waited for, and the retired font is
    ///   open. After it: the window's list was built once more, the leaf was shaped at the new generation, nothing is waited
    ///   for, and the retired font is closed, after the atlas forgot it.
    /// </remarks>
    [Fact]
    public void Change_MeasuresAgain_AndClosesTheRetiredFontsAfterTheFrame() =>
        ui.Invoke(() =>
        {
            using var fonts = new ChangingFonts(_font);
            var rasterizer = new TestRasterizer();
            using var scene = new TextScene(fonts, new GlyphAtlas(rasterizer));
            scene.Text.FontChanges.Attach(scene.Window);
            Element text = default;
            scene.Mount(() => text = Elements.Text("nn"));
            using Font retired = TestFont.Open();
            fonts.Retired.Add(retired);
            int builds = scene.Window.MainBuilds;
            int generation = scene.Leaf(text).Shaped!.FontGeneration;

            fonts.Raise();
            Assert.NotEqual(DirtyFlags.None, scene.Tree.Nodes.GetRef(text.Node).Dirty.SelfDirty & DirtyFlags.Layout);
            Assert.True(scene.Scheduler.Pending);
            Assert.Equal(1, scene.Text.FontChanges.Waiting);
            Assert.False(retired.IsEmpty);

            scene.Scheduler.Run();
            Assert.Equal(builds + 1, scene.Window.MainBuilds);
            Assert.Equal(generation + 1, scene.Leaf(text).Shaped!.FontGeneration);
            Assert.Equal(0, scene.Text.FontChanges.Waiting);
            Assert.Equal([retired], rasterizer.Forgotten);
            Assert.True(retired.IsEmpty);
        });

    /// <summary>
    /// With no window that draws, the fonts the change retired are closed at once; a hidden window drops its list, and builds it
    /// again when it is shown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of the text "nn", drawn once and then hidden, over a provider that retires a second font at the change.
    ///
    /// Steps:
    /// - Raise the change. Show the window and run the frame it asks for.
    ///
    /// Expected:
    /// - At the change: nothing is waited for, the retired font is closed, and the window's list holds no command. After the
    ///   frame: the list holds the text's glyph run again.
    /// </remarks>
    [Fact]
    public void Change_WithTheWindowHidden_ClosesAtOnce_AndBuildsTheListWhenShown() =>
        ui.Invoke(() =>
        {
            using var fonts = new ChangingFonts(_font);
            using var scene = new TextScene(fonts);
            scene.Text.FontChanges.Attach(scene.Window);
            scene.Mount(() => Elements.Text("nn"));
            scene.Window.SetVisible(false);
            using Font retired = TestFont.Open();
            fonts.Retired.Add(retired);

            fonts.Raise();
            Assert.Equal(0, scene.Text.FontChanges.Waiting);
            Assert.True(retired.IsEmpty);
            Assert.Equal(0, scene.Window.List.CommandCount);

            scene.Window.SetVisible(true);
            scene.Scheduler.Run();
            Assert.Single(scene.GlyphRuns());
        });

    /// <summary>
    /// A window hidden after the change, before it drew, is not waited for, and neither is one that closed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows of the text "nn" over one provider, both drawn once; the provider retires a second font at each change.
    ///
    /// Steps:
    /// - Raise the change; hide the first window. Detach the second window, as a window that closes does.
    ///
    /// Expected:
    /// - After the change two windows are waited for; after the hide one, and the font is open; after the detach none, and the
    ///   font is closed.
    /// </remarks>
    [Fact]
    public void Change_HiddenOrClosedWindows_AreNotWaitedFor() =>
        ui.Invoke(() =>
        {
            using var fonts = new ChangingFonts(_font);
            using var first = new TextScene(fonts);
            first.Text.FontChanges.Attach(first.Window);
            using GlyphAtlas secondAtlas = new(new TestRasterizer());
            WindowFrames second = SecondWindow(first, secondAtlas);
            first.Text.FontChanges.Attach(second);
            first.Mount(() => Elements.Text("nn"));
            using Font retired = TestFont.Open();
            fonts.Retired.Add(retired);

            fonts.Raise();
            Assert.Equal(2, first.Text.FontChanges.Waiting);

            first.Window.SetVisible(false);
            Assert.Equal(1, first.Text.FontChanges.Waiting);
            Assert.False(retired.IsEmpty);

            first.Text.FontChanges.Detach(second);
            Assert.Equal(0, first.Text.FontChanges.Waiting);
            Assert.True(retired.IsEmpty);
        });

    /// <summary>
    /// A text layout a draw function keeps, laid out before the change and only drawn after it, is shaped again at the width it
    /// was laid out at before it is drawn.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose draw function lays a text layout of "nn nn" out at 24.4 (two lines) in its first call only, and draws it
    ///   in every call.
    ///
    /// Steps:
    /// - Raise the change; run the frame.
    ///
    /// Expected:
    /// - The layout's text was shaped at the new generation, and its lines were broken at 24.4 again: 24.4 wide, not the 53.28 of
    ///   one line.
    /// </remarks>
    [Fact]
    public void Change_KeptTextLayout_IsShapedAgainBeforeItIsDrawn() =>
        ui.Invoke(() =>
        {
            using var fonts = new ChangingFonts(_font);
            using var scene = new TextScene(fonts);
            scene.Text.FontChanges.Attach(scene.Window);
            var layout = new TextLayout("nn nn", new TextStyle(FontRequest.Default, 20, TestFont.Japanese, float.NaN));
            bool laid = false;
            scene.Mount(() =>
                Box()
                    .Width(200)
                    .Height(100)
                    .Draw(
                        (DrawingContext context, Rect box) =>
                        {
                            if (!laid)
                            {
                                _ = context.LayoutText(layout, 24.4f);
                                laid = true;
                            }

                            context.DrawText(layout, 0, 0, Color.FromRgb(0x000000));
                        }
                    )
            );
            int generation = layout.Leaf.Shaped!.FontGeneration;

            fonts.Raise();
            scene.Scheduler.Run();
            Assert.Equal(generation + 1, layout.Leaf.Shaped!.FontGeneration);
            Assert.Equal(24.4f, layout.Leaf.ContentWidth, 3);
        });

    /// <summary>
    /// A text layout the app keeps, drawn from the places it kept in the atlas, is drawn with the new font in the frame after the
    /// change, as a layout made anew is, and not from the places of the retired font's glyphs (rows T21 and R12 together).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose draw function lays a kept layout of "nn" out in its first call only, and lays out a new layout of the same
    ///   text in every call, and draws both at one place. The text resolves to the test font, which the change retires, and then
    ///   to another font.
    ///
    /// Steps:
    /// - Draw 3 frames, so that the kept layout keeps its places. Switch the font and raise the change; run the frame; draw once
    ///   more.
    ///
    /// Expected:
    /// - Before the change the kept layout holds its places. After it, in both frames, the kept layout's run is the new layout's,
    ///   quad for quad, and not the run before the change; the retired font is closed.
    /// </remarks>
    [Fact]
    public void Change_KeptPlacedLayout_DrawsTheNewFont_NotTheRetiredGlyphs() =>
        ui.Invoke(() =>
        {
            var retired = TestFont.Open();
            using var other = new Font(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestApp-Regular.ttf")));
            using var fonts = new SwitchingFonts(retired, other);
            using var scene = new TextScene(fonts);
            scene.Text.FontChanges.Attach(scene.Window);
            var style = new TextStyle(FontRequest.Default, 20, TestFont.Japanese, float.NaN);
            var kept = new TextLayout("nn", style);
            bool laid = false;
            scene.Mount(() =>
                Box()
                    .Width(200)
                    .Height(100)
                    .Draw(
                        (DrawingContext context, Rect box) =>
                        {
                            if (!laid)
                            {
                                _ = context.LayoutText(kept, float.PositiveInfinity);
                                laid = true;
                            }

                            var anew = new TextLayout("nn", style);
                            _ = context.LayoutText(anew, float.PositiveInfinity);
                            context.DrawText(kept, 10, 10, Color.FromRgb(0x000000));
                            context.DrawText(anew, 10, 10, Color.FromRgb(0x000000));
                        }
                    )
            );
            Redraw(scene);
            Redraw(scene);
            bool placed = kept.Placed?.Atlas is not null;
            GlyphInstance[][] before = Runs(scene);

            fonts.Switch();
            scene.Scheduler.Run();
            GlyphInstance[][] changed = Runs(scene);
            Redraw(scene);
            GlyphInstance[][] after = Runs(scene);

            Assert.True(placed);
            Assert.Equal(before[1], before[0]);
            Assert.Equal(changed[1], changed[0]);
            Assert.NotEqual(before[0], changed[0]);
            Assert.Equal(after[1], after[0]);
            Assert.True(retired.IsEmpty);
        });

    /// <summary>
    /// An ellipsis the fallback gave in a font the change retired is shaped again in the font the fallback gives after the change,
    /// so that no line draws it from the font closed after the frame (design §4.5, "退いたフォント"; design §4.13, "Cache and cost").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test app font registered, which has no ellipsis; a text of ten "n" in its family, 50 px wide, trimmed at End, drawn
    ///   once. The fallback gives the test font until the change, which retires it, and then another copy of the test font.
    ///
    /// Steps:
    /// - Switch the fallback and raise the change; run the frame it asked for.
    ///
    /// Expected:
    /// - Before the change the ellipsis is in the first font. After the frame the first font is closed, and the ellipsis of the
    ///   line is in a font that is open: the second.
    /// </remarks>
    [Fact]
    public void Change_EllipsisFromARetiredFallback_IsShapedAgainInTheNewFont() =>
        ui.Invoke(() =>
        {
            AppFonts.Add(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestApp-Regular.ttf")));
            var retired = TestFont.Open();
            using var other = TestFont.Open();
            using var fonts = new SwitchingFonts(retired, other);
            using var scene = new TextScene(fonts);
            scene.Text.FontChanges.Attach(scene.Window);
            Element text = default;
            scene.Mount(() => Column(text = Elements.Text("nnnnnnnnnn").FontFamily("XylemUI Test App").Width(50).TextTrimming(TextTrimming.End)));
            scene.Draw();
            Assert.Same(retired, EllipsisFont(scene.Leaf(text)));

            fonts.Switch();
            scene.Scheduler.Run();
            Assert.True(retired.IsEmpty);
            Font after = EllipsisFont(scene.Leaf(text));
            Assert.False(after.IsEmpty);
            Assert.Same(other, after);
        });

    /// <summary>
    /// The space a joined line draws for its hard line breaks is shaped again in the font the text resolves to after the change, as
    /// the line is, and not taken from the entry of the font the change retired (Issue #2107).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "nn\nnn" trimmed at Start with all the room it wants, which joins its lines with a space, drawn once. It resolves to
    ///   the test font until the change, which retires it, and then to the test app font.
    /// - The same text in a scene over the test app font alone.
    ///
    /// Steps:
    /// - Read the break's glyph in the scene over the test app font. Switch the font and raise the change; run the frame it asked
    ///   for. Read the glyph of the break.
    ///
    /// Expected:
    /// - The retired font is closed, and the break's glyph and advance are the ones of the scene over the test app font.
    /// </remarks>
    [Fact]
    public void Change_SpaceOfAJoinedLine_IsShapedAgainInTheNewFont() =>
        ui.Invoke(() =>
        {
            var retired = TestFont.Open();
            using var other = new Font(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestApp-Regular.ttf")));
            using var fonts = new SwitchingFonts(retired, other);
            using var scene = new TextScene(fonts);
            scene.Text.FontChanges.Attach(scene.Window);
            Element text = default;
            scene.Mount(() => Row(text = Elements.Text("nn\nnn").TextTrimming(TextTrimming.Start)));
            scene.Draw();
            using var expected = new TextScene(other);
            Element alone = default;
            expected.Mount(() => Row(alone = Elements.Text("nn\nnn").TextTrimming(TextTrimming.Start)));
            expected.Draw();
            LaidGlyph wanted = BreakGlyph(expected.Leaf(alone));

            fonts.Switch();
            scene.Scheduler.Run();
            Assert.True(retired.IsEmpty);
            LaidGlyph space = BreakGlyph(scene.Leaf(text));
            Assert.Equal((wanted.GlyphId, wanted.Advance), (space.GlyphId, space.Advance));
        });

    /// <summary>
    /// A change while the window's target has lost its GPU device waits for the window until the target is made again: the fonts
    /// the change retired stay open while no frame can draw, and the first frame after the target is made again lays out the text
    /// with the new font and closes them (design §4.5, "退いたフォント"; design §5.0.2, "作り直しの時と回数").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of the text "nn", drawn once, whose text resolves to the test font until the change, which retires it, and then
    ///   to another font.
    ///
    /// Steps:
    /// - The target loses its device. Switch the font and raise the change; read the windows waited for, the frame asked for, and
    ///   the retired font. Make the target again; run the frame it asks for.
    ///
    /// Expected:
    /// - While the device is lost: one window is waited for, no frame is asked of the scheduler, the list was not built
    ///   again, and the retired font is open.
    /// - After the frame: the list was built once more, the leaf was shaped at the new generation, its glyph run is not the one
    ///   before the change, nothing is waited for, and the retired font is closed.
    /// </remarks>
    [Fact]
    public void Change_WhileTheTargetIsLost_ClosesTheRetiredFontsAfterItIsMadeAgain() =>
        ui.Invoke(() =>
        {
            var retired = TestFont.Open();
            using var other = new Font(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestApp-Regular.ttf")));
            using var fonts = new SwitchingFonts(retired, other);
            using var scene = new TextScene(fonts);
            scene.Text.FontChanges.Attach(scene.Window);
            Element text = default;
            scene.Mount(() => text = Elements.Text("nn"));
            int builds = scene.Window.MainBuilds;
            int generation = scene.Leaf(text).Shaped!.FontGeneration;
            GlyphInstance[][] before = Runs(scene);
            int requests = scene.Scheduler.Requests;

            scene.Window.TargetLost();
            fonts.Switch();
            (int Waiting, int Asked, int Builds, bool Closed) lost = (
                scene.Text.FontChanges.Waiting,
                scene.Scheduler.Requests - requests,
                scene.Window.MainBuilds - builds,
                retired.IsEmpty
            );
            scene.Window.TargetRecreated();
            scene.Scheduler.Run();

            Assert.Equal((1, 0, 0, false), lost);
            Assert.Equal(builds + 1, scene.Window.MainBuilds);
            Assert.Equal(generation + 1, scene.Leaf(text).Shaped!.FontGeneration);
            Assert.NotEqual(before[0], Runs(scene)[0]);
            Assert.Equal(0, scene.Text.FontChanges.Waiting);
            Assert.True(retired.IsEmpty);
        });

    private static void Redraw(TextScene scene)
    {
        // A frame with nothing marked draws nothing.
        scene.Tree.MainWindow.MarkRootsToBuild();
        scene.Window.RequestFrame();
        scene.Draw();
    }

    // The glyph runs of the window's list, in the order drawn.
    private static GlyphInstance[][] Runs(TextScene scene)
    {
        var runs = new List<GlyphInstance[]>();
        int from = 0;
        foreach (int length in scene.Window.List.RunLengths)
        {
            runs.Add(scene.Window.List.Glyphs.Slice(from, length).ToArray());
            from += length;
        }

        return [.. runs];
    }

    // The glyph of the hard line break (cluster 2) of a joined line.
    private static LaidGlyph BreakGlyph(TextLeaf leaf) =>
        leaf.LineBreaks![leaf.LineBreaks.Committed].Layout.Glyphs.ToArray().Single(g => g.Cluster == 2);

    // The font the committed line of a trimmed leaf draws its ellipsis in.
    private static Font EllipsisFont(TextLeaf leaf)
    {
        ShapingResult result = leaf.Shaped!.Result!;
        LaidGlyph ellipsis = leaf.LineBreaks![leaf.LineBreaks.Committed].Layout.Glyphs.ToArray().Single(g => result.IsEllipsis(g));
        return result.GlyphRuns[ellipsis.Run].Font;
    }

    // A second window of the same text tools, drawn once with an empty tree of its own.
    private static WindowFrames SecondWindow(TextScene first, GlyphAtlas atlas)
    {
        var tree = new UiTree(first.Text);
        NodeHandle root = tree.CreateNode(new LayoutStyle());
        var frames = new WindowFrames(tree, root, new NoTarget(), atlas, new TextScene.Frames(), Color.FromRgb(0xFFFFFF));
        frames.Resize(new Size(100, 100), 1);
        return frames;
    }

    // A font all text resolves to until the test switches to another, which retires the first and raises the change.
    private sealed class SwitchingFonts(Font first, Font second) : IFontProvider, IRetiringFontProvider, IDisposable
    {
        private readonly TestFontProvider _first = new(first);
        private readonly TestFontProvider _second = new(second);
        private readonly List<Font> _retired = [];
        private bool _switched;

        public event Action? FontsChanged;

        IReadOnlyCollection<Font> IRetiringFontProvider.Retired => _retired;

        public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request) =>
            (_switched ? _second : _first).ResolveFont(text, start, language, request);

        public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language) => _first.FontFamilies(language);

        public void Switch()
        {
            _switched = true;
            _retired.Add(first);
            FontsChanged?.Invoke();
        }

        public void CloseRetired()
        {
            foreach (Font font in _retired)
            {
                font.Retire();
            }

            _retired.Clear();
        }

        public bool CloseUnused(List<Font> closed, int most) => false;

        public void Dispose()
        {
            _first.Dispose();
            _second.Dispose();
            first.Dispose();
        }
    }

    // The test font, a change raised by the test, and the fonts it retires at the change, which the test gives.
    private sealed class ChangingFonts(Font font) : IFontProvider, IRetiringFontProvider, IDisposable
    {
        private readonly TestFontProvider _inner = new(font);

        public event Action? FontsChanged;

        public List<Font> Retired { get; } = [];

        IReadOnlyCollection<Font> IRetiringFontProvider.Retired => Retired;

        public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request) =>
            _inner.ResolveFont(text, start, language, request);

        public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language) => _inner.FontFamilies(language);

        public void Raise() => FontsChanged?.Invoke();

        public void CloseRetired()
        {
            foreach (Font retired in Retired)
            {
                retired.Retire();
            }

            Retired.Clear();
        }

        public bool CloseUnused(List<Font> closed, int most) => false;

        public void Dispose() => _inner.Dispose();
    }
}
