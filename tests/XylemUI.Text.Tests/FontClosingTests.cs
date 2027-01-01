namespace XylemUI.Text.Tests;

// The closing of fonts that were not used (design §4.5, "使っていないフォントを閉じる"): a font keeps its identity and metrics while its
// contents close, and the next read opens its file again; a font the OS removed has no glyphs; and Core closes the fonts of the
// provider that were not read for 30 seconds, 10 at a time when the UI thread has no work, one a frame when it never has. The tests
// open copies of the test font from files of their own and install no font.
[Collection(UiThreadGroup.Name)]
public sealed class FontClosingTests(UiThreadFixture ui) : IDisposable
{
    private readonly List<string> _files = [];

    public void Dispose()
    {
        foreach (string file in _files)
        {
            File.Delete(file);
        }
    }

    /// <summary>
    /// A closed font opens its file again when its contents are read: the same font, with the same bytes and the same shaping, and
    /// the read is stamped with the font's clock.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A copy of the test font opened from its file and made closable with a test clock; "Ab" shaped once.
    ///
    /// Steps:
    /// - Advance the clock 5 s; close the contents; shape "Ab" again; read the bytes.
    ///
    /// Expected:
    /// - After the close: the font is closed, not disposed and not empty, and its metrics are the same.
    /// - After the shaping: it is open, the glyphs are the ones of the first shaping, the bytes are the file's, and the last read
    ///   is the clock's time.
    /// </remarks>
    [Fact]
    public void ClosedFont_OpensItsFileAgainWhenRead() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            string path = Copy();
            using Font font = Font.FromFile(path);
            font.MakeClosable(time);
            var shaper = new TextShaper();
            ShapedGlyph[] before = shaper.Shape(font, "Ab", TestFont.Japanese).ToArray();
            (int, int, int) metrics = (font.UnitsPerEm, font.Ascent, font.Descent);

            time.Advance(TimeSpan.FromSeconds(5));
            font.CloseContents();
            (bool, bool, bool, (int, int, int)) closed = (font.IsClosed, font.IsDisposed, font.IsEmpty, (font.UnitsPerEm, font.Ascent, font.Descent));
            ShapedGlyph[] after = shaper.Shape(font, "Ab", TestFont.Japanese).ToArray();

            Assert.Equal((true, false, false, metrics), closed);
            Assert.False(font.IsClosed);
            Assert.Equal(before, after);
            Assert.Equal(File.ReadAllBytes(path), font.Data.ToArray());
            Assert.Equal(time.GetTimestamp(), font.LastRead);
        });

    /// <summary>
    /// A closed font whose file is gone becomes a font without glyphs when it is read: no exception, every character shapes to
    /// glyph 0, and it gives no bytes (design §4.5, "開き直す").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A copy of the test font opened from its file, made closable, and closed; its file deleted.
    ///
    /// Steps:
    /// - Shape "Ab"; read the bytes.
    ///
    /// Expected:
    /// - The font is empty and not disposed; the shaping gives two glyphs of id 0; the bytes are empty.
    /// </remarks>
    [Fact]
    public void ClosedFontWithoutItsFile_HasNoGlyphs() =>
        ui.Invoke(() =>
        {
            string path = Copy();
            using Font font = Font.FromFile(path);
            font.MakeClosable(new TestTime());
            font.CloseContents();
            File.Delete(path);

            ShapedGlyph[] glyphs = new TextShaper().Shape(font, "Ab", TestFont.Japanese).ToArray();

            Assert.True(font.IsEmpty);
            Assert.False(font.IsDisposed);
            Assert.Equal([0u, 0u], glyphs.Select(glyph => glyph.GlyphId));
            Assert.True(font.Data.IsEmpty);
        });

    /// <summary>
    /// A closed font whose file was emptied becomes a font without glyphs when it is read, as one whose file is gone: no exception
    /// (design §4.5, "開き直す"; review B2 of PR #2304).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A copy of the test font opened from its file, made closable, and closed; its file then written with no bytes.
    ///
    /// Steps:
    /// - Shape "Ab"; read the bytes.
    ///
    /// Expected:
    /// - The font is empty and not disposed; the shaping gives two glyphs of id 0; the bytes are empty.
    /// </remarks>
    [Fact]
    public void ClosedFontWithAnEmptyFile_HasNoGlyphs() =>
        ui.Invoke(() =>
        {
            string path = Copy();
            using Font font = Font.FromFile(path);
            font.MakeClosable(new TestTime());
            font.CloseContents();
            File.WriteAllBytes(path, []);

            ShapedGlyph[] glyphs = new TextShaper().Shape(font, "Ab", TestFont.Japanese).ToArray();

            Assert.True(font.IsEmpty);
            Assert.False(font.IsDisposed);
            Assert.Equal([0u, 0u], glyphs.Select(glyph => glyph.GlyphId));
            Assert.True(font.Data.IsEmpty);
        });

    /// <summary>
    /// Covering a glyph's ink box (the reach of a long line drawn in part, PR #2265) reads a closed font's contents through the read
    /// that opens them again, and a font without glyphs covers nothing and does not throw.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two copies of the test font opened from their files, the first made closable, the second retired; a third copy open, as
    ///   the reference. The glyph of "A" shaped with the reference.
    ///
    /// Steps:
    /// - Close the first's contents and cover the glyph with it; cover the same glyph with the reference; cover it with the retired
    ///   font.
    ///
    /// Expected:
    /// - The first is open again, not disposed, and its reach is the reference's; the retired font is empty and its reach is infinite on both
    ///   sides.
    /// </remarks>
    [Fact]
    public void ClosedOrEmptyFont_CoversAGlyph() =>
        ui.Invoke(() =>
        {
            using Font closed = Font.FromFile(Copy());
            closed.MakeClosable(new TestTime());
            using Font retired = Font.FromFile(Copy());
            retired.Retire();
            using Font reference = Font.FromFile(Copy());
            uint glyph = new TextShaper().Shape(reference, "A", TestFont.Japanese).ToArray()[0].GlyphId;

            closed.CloseContents();
            closed.Cover(glyph);
            reference.Cover(glyph);
            retired.Cover(glyph);

            Assert.Equal((false, false), (closed.IsClosed, closed.IsDisposed));
            Assert.Equal((reference.ReachLeft, reference.ReachRight), (closed.ReachLeft, closed.ReachRight));
            Assert.True(retired.IsEmpty);
            Assert.Equal((float.PositiveInfinity, float.PositiveInfinity), (retired.ReachLeft, retired.ReachRight));
        });

    /// <summary>
    /// A font the OS removed has no glyphs from then on, also with its file still there; one the app disposed keeps throwing
    /// (design §4.5, "アプリが直に持つ Font").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two copies of the test font opened from their files.
    ///
    /// Steps:
    /// - Retire the first and shape "A" with it; dispose the second and shape "A" with it.
    ///
    /// Expected:
    /// - The first is empty, not disposed, and shapes to glyph 0; the second throws <see cref="ObjectDisposedException"/>.
    /// </remarks>
    [Fact]
    public void RetiredFont_HasNoGlyphs_AndDisposedFontThrows() =>
        ui.Invoke(() =>
        {
            using Font retired = Font.FromFile(Copy());
            Font disposed = Font.FromFile(Copy());
            var shaper = new TextShaper();

            retired.Retire();
            disposed.Dispose();

            Assert.Equal((true, false), (retired.IsEmpty, retired.IsDisposed));
            Assert.Equal([0u], shaper.Shape(retired, "A", TestFont.Japanese).ToArray().Select(glyph => glyph.GlyphId));
            _ = Assert.Throws<ObjectDisposedException>(() => shaper.Shape(disposed, "A", TestFont.Japanese).ToArray());
        });

    /// <summary>
    /// When the UI thread has no work, the look closes the fonts not read for 30 s, 10 at a time, and makes the rasterizers forget
    /// their faces; the atlas keeps their glyphs, and the text draws the same without asking the rasterizer again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of the text "nn" drawn once with a provider of 12 closable fonts (the first draws the text), on a test clock.
    ///
    /// Steps:
    /// - Advance the clock 31 s (the timer's look at 30 s finds no font read more than 30 s before); look for fonts to close; look
    ///   again; draw the window again after a change of its text's color.
    ///
    /// Expected:
    /// - The first look closes 10 fonts and arms the timer again; the second closes the other 2 and does not arm it.
    /// - The rasterizer forgot the 12 fonts; the drawing measured no glyph, and drew the same glyphs from the same places of the atlas.
    /// </remarks>
    [Fact]
    public void Idle_ClosesTenAtATime_AndKeepsTheGlyphs() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var fonts = new ClosableFonts(time, Enumerable.Range(0, 12).Select(_ => Copy()));
            var rasterizer = new TestRasterizer();
            using var scene = new TextScene(fonts, new GlyphAtlas(rasterizer), time);
            scene.Text.FontChanges.Time = time;
            scene.Text.FontChanges.Attach(scene.Window);
            var color = Signal.Create(Color.FromRgb(0));
            scene.Mount(() => Elements.Text("nn").Foreground(color));
            scene.Scheduler.Run();
            List<GlyphInstance[]> drawn = scene.GlyphRuns();
            foreach (Font font in fonts.All.Skip(1))
            {
                _ = font.HarfBuzzFont;
            }

            time.Advance(TimeSpan.FromSeconds(31));
            scene.Text.FontChanges.LookForUnused();
            int first = fonts.All.Count(font => font.IsClosed);
            int timers = time.PendingTimers;
            scene.Text.FontChanges.LookForUnused();
            int second = fonts.All.Count(font => font.IsClosed);
            rasterizer.Measured.Clear();
            color.Set(Color.FromRgb(0x202020));
            scene.Scheduler.Run();

            Assert.Equal((10, 1, 12), (first, timers, second));
            Assert.Equal(fonts.All.OrderBy(font => font.Id), rasterizer.Forgotten.OrderBy(font => font.Id));
            Assert.Empty(rasterizer.Measured);
            Assert.Equal(drawn, scene.GlyphRuns());
        });

    /// <summary>
    /// A hidden or minimized window runs no frame, so a frame it asked for does not make the UI thread busy: the look closes fonts as
    /// when no window waits (review B1 of PR #2304).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of the text "nn" drawn once with a provider of 3 closable fonts, on a test clock.
    ///
    /// Steps:
    /// - Hide the window; change its text's color, which asks for a frame; run the scheduler; advance the clock 31 s; look for
    ///   fonts to close.
    ///
    /// Expected:
    /// - The window still waits for its frame, and the look closed the 3 fonts.
    /// </remarks>
    [Fact]
    public void HiddenWindowWaitingForAFrame_IsNotBusy() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var fonts = new ClosableFonts(time, Enumerable.Range(0, 3).Select(_ => Copy()));
            using var scene = new TextScene(fonts, new GlyphAtlas(new TestRasterizer()), time);
            scene.Text.FontChanges.Time = time;
            scene.Text.FontChanges.Attach(scene.Window);
            var color = Signal.Create(Color.FromRgb(0));
            scene.Mount(() => Elements.Text("nn").Foreground(color));
            scene.Scheduler.Run();

            scene.Window.SetVisible(false);
            color.Set(Color.FromRgb(0x202020));
            scene.Scheduler.Run();
            time.Advance(TimeSpan.FromSeconds(31));
            scene.Text.FontChanges.LookForUnused();

            Assert.True(scene.Window.IsFrameRequested);
            Assert.Equal(3, fonts.All.Count(font => font.IsClosed));
        });

    /// <summary>
    /// The rasterizers of an atlas forget a closed font's face once, also when windows share the atlas (an app's windows share one,
    /// PR #2154); a window with an atlas of its own has its rasterizers forget it too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of the text "nn" drawn once with a provider of 3 closable fonts, on a test clock; a second window over the same
    ///   text tools and the first's atlas, and a third with an atlas of its own; all three attached.
    ///
    /// Steps:
    /// - Advance the clock 31 s; look for fonts to close.
    ///
    /// Expected:
    /// - The 3 fonts are closed; the shared atlas's rasterizer forgot each once, and the third atlas's rasterizer forgot each once.
    /// </remarks>
    [Fact]
    public void SharedAtlas_ForgetsEachFaceOnce() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var fonts = new ClosableFonts(time, Enumerable.Range(0, 3).Select(_ => Copy()));
            var shared = new TestRasterizer();
            using var scene = new TextScene(fonts, new GlyphAtlas(shared), time);
            scene.Text.FontChanges.Time = time;
            scene.Text.FontChanges.Attach(scene.Window);
            WindowFrames second = Window(scene, scene.Window.Atlas);
            var own = new TestRasterizer();
            using GlyphAtlas ownAtlas = new(own);
            WindowFrames third = Window(scene, ownAtlas);
            scene.Text.FontChanges.Attach(second);
            scene.Text.FontChanges.Attach(third);
            scene.Mount(() => Elements.Text("nn"));
            scene.Scheduler.Run();

            time.Advance(TimeSpan.FromSeconds(31));
            scene.Text.FontChanges.LookForUnused();

            Assert.Equal(3, fonts.All.Count(font => font.IsClosed));
            Assert.Equal(fonts.All.OrderBy(font => font.Id), shared.Forgotten.OrderBy(font => font.Id));
            Assert.Equal(fonts.All.OrderBy(font => font.Id), own.Forgotten.OrderBy(font => font.Id));
        });

    /// <summary>
    /// A font read in the last 30 s stays open, and a frame arms the look's timer again (design §4.5, "使っている、の見方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of the text "nn" drawn once with a provider of one closable font, on a test clock; the look's timer has fired.
    ///
    /// Steps:
    /// - Advance the clock 20 s and draw a new text; advance 20 s more and look for fonts to close.
    ///
    /// Expected:
    /// - The font is open after the look (read 20 s before it), and the look armed its timer again.
    /// </remarks>
    [Fact]
    public void FontReadInTheLast30Seconds_StaysOpen() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var fonts = new ClosableFonts(time, [Copy()]);
            using var scene = new TextScene(fonts, new GlyphAtlas(new TestRasterizer()), time);
            scene.Text.FontChanges.Time = time;
            scene.Text.FontChanges.Attach(scene.Window);
            var text = Signal.Create("nn");
            scene.Mount(() => Elements.Text(() => text.Get()));
            scene.Scheduler.Run();

            time.Advance(TimeSpan.FromSeconds(20));
            text.Set("nnn");
            scene.Scheduler.Run();
            time.Advance(TimeSpan.FromSeconds(20));
            scene.Text.FontChanges.LookForUnused();

            Assert.False(fonts.All[0].IsClosed);
            Assert.Equal(1, time.PendingTimers);
        });

    /// <summary>
    /// When a window waits for a frame at every look for 30 s, frames close one font each (design §4.5, "動き続けるアプリ"); a look
    /// with no work closes them 10 at a time again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of the text "nn" drawn once with a provider of 3 closable fonts, on a test clock.
    ///
    /// Steps:
    /// - Ask for a frame; advance the clock 31 s, so that the timer looks at 10, 20, and 30 s and finds a frame asked for each time;
    ///   run a frame; run a second frame.
    ///
    /// Expected:
    /// - After the looks: frames close, and no font was closed. After the first frame: 1 closed; after the second: 2.
    /// </remarks>
    [Fact]
    public void BusyFor30Seconds_ClosesOneFontAFrame() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var fonts = new ClosableFonts(time, Enumerable.Range(0, 3).Select(_ => Copy()));
            using var scene = new TextScene(fonts, new GlyphAtlas(new TestRasterizer()), time);
            scene.Text.FontChanges.Time = time;
            scene.Text.FontChanges.Attach(scene.Window);
            var color = Signal.Create(Color.FromRgb(0));
            scene.Mount(() => Elements.Text("nn").Foreground(color));
            scene.Scheduler.Run();

            color.Set(Color.FromRgb(0x202020));
            time.Advance(TimeSpan.FromSeconds(31));
            (bool, int) looked = (scene.Text.FontChanges.ClosesInFrames, fonts.All.Count(font => font.IsClosed));
            scene.Scheduler.Run();
            int one = fonts.All.Count(font => font.IsClosed);
            color.Set(Color.FromRgb(0x404040));
            scene.Scheduler.Run();

            Assert.Equal((true, 0), looked);
            Assert.Equal((1, 2), (one, fonts.All.Count(font => font.IsClosed)));
        });

    // Another window over the scene's text tools, drawing into the given atlas, as an app's second window does.
    private static WindowFrames Window(TextScene scene, GlyphAtlas atlas)
    {
        var tree = new UiTree(scene.Text);
        Handle<UiNode> root = tree.CreateNode(new LayoutStyle());
        var frames = new WindowFrames(tree, root, new NoTarget(), atlas, new TextScene.Frames(), Color.FromRgb(0xFFFFFF));
        frames.Resize(new Size(100, 100), 1);
        return frames;
    }

    private string Copy()
    {
        string path = Path.Combine(Path.GetTempPath(), $"xylemui-closing-{Guid.NewGuid():N}.ttf");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestSans.ttf"), path);
        _files.Add(path);
        return path;
    }

    // Closable copies of the test font, as the OS's provider opens its fonts: the first is the one every text gets.
    private sealed class ClosableFonts : IFontProvider, IRetiringFontProvider, IDisposable
    {
        private readonly TestFontProvider _inner;
        private readonly TimeProvider _time;

        public ClosableFonts(TimeProvider time, IEnumerable<string> paths)
        {
            _time = time;
            foreach (string path in paths)
            {
                var font = Font.FromFile(path);
                font.MakeClosable(time);
                All.Add(font);
            }

            _inner = new TestFontProvider(All[0]);
        }

        public event Action? FontsChanged
        {
            add { }
            remove { }
        }

        public List<Font> All { get; } = [];

        IReadOnlyCollection<Font> IRetiringFontProvider.Retired => [];

        public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request) =>
            _inner.ResolveFont(text, start, language, request);

        public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language) => _inner.FontFamilies(language);

        public void CloseRetired() { }

        // As the OS's provider does: the fonts not read for 30 s, in the order they were opened.
        public bool CloseUnused(List<Font> closed, int most)
        {
            long before = _time.GetTimestamp() - (long)(_time.TimestampFrequency * FontCloser.Unused.TotalSeconds);
            bool open = false;
            foreach (Font font in All)
            {
                if (font.IsClosed)
                {
                    continue;
                }

                if (most > 0 && font.LastRead < before)
                {
                    font.CloseContents();
                    closed.Add(font);
                    most--;
                }
                else
                {
                    open = true;
                }
            }

            return open;
        }

        public void Dispose()
        {
            _inner.Dispose();
            foreach (Font font in All)
            {
                font.Dispose();
            }
        }
    }
}
