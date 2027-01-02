using static XylemUI.Elements;

namespace XylemUI.Text.Tests;

// The text of popups over a native view (design §5.0.6, "層"): their picture is transparent, so it is gray, and the text of the lists
// under the view keeps the window's ClearType.
[Collection(UiThreadGroup.Name)]
public sealed class PopupOverNativeViewTests(UiThreadFixture ui) : IDisposable
{
    private static readonly TextRenderingParameters ClearType = TextRenderingParameters.Default with { Coverage = GlyphCoverage.Rgb };

    private readonly Font _font = TestFont.Open();

    public void Dispose() => _font.Dispose();

    /// <summary>
    /// The text of a popup is gray while the window's tree has a native view, and only then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A ClearType window with a text, a box that draws a native view while a signal is true, and an anchor with an open popup that
    ///   has a text; a target that shows native views, or one that does not.
    ///
    /// Steps:
    /// - Read the coverage of both texts with no view, with the view, and with no view again.
    ///
    /// Expected:
    /// - The window's text is ClearType in all three. The popup's is ClearType, gray, ClearType with the first target, and ClearType in
    ///   all three with the other, which draws every list into one picture.
    /// </remarks>
    /// <param name="layers">Whether the target shows native views.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PopupText_IsGrayOverAViewOfTheWindow(bool layers) =>
        ui.Invoke(() =>
        {
            using TextScene scene = Scene(layers);
            var shows = Signal.Create(false);
            var open = Signal.Create(true);
            var view = new Part();
            scene.Mount(() => Column(Elements.Text("W"), View(view, shows), Box().Width(10).Height(10).Popup(open, () => Elements.Text("H"))));
            Settle(scene);

            var read = new List<(GlyphCoverage Window, GlyphCoverage Popup)>();
            foreach (bool show in (bool[])[false, true, false])
            {
                shows.Set(show);
                Settle(scene);
                read.Add((CoverageOf(scene.Window.List), CoverageOf(Assert.Single(scene.Tree.MainWindow.Popups.Opened).List)));
            }

            GlyphCoverage over = layers ? GlyphCoverage.Gray : GlyphCoverage.Rgb;
            Assert.Equal([(GlyphCoverage.Rgb, GlyphCoverage.Rgb), (GlyphCoverage.Rgb, over), (GlyphCoverage.Rgb, GlyphCoverage.Rgb)], read);
        });

    /// <summary>
    /// A native view in a popup makes the text of the popups after it gray, also in a frame that builds neither the window's list nor
    /// theirs for another reason; the popup's own text is under the view and stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A ClearType window on a target that shows native views, with an open popup that has a text, a box that draws a native view while
    ///   a signal is true, and an anchor with another open popup, which has a text.
    ///
    /// Steps:
    /// - Show the view, then hide it; after each, read the coverage of the two popups' texts and how often the window's list was built.
    ///
    /// Expected:
    /// - ClearType and gray, then ClearType in both. The window's list was not built again.
    /// </remarks>
    [Fact]
    public void ViewInAPopup_MakesTheTextOfLaterPopupsGray() =>
        ui.Invoke(() =>
        {
            using TextScene scene = Scene(layers: true);
            var shows = Signal.Create(false);
            var open = Signal.Create(true);
            var view = new Part();
            scene.Mount(() =>
                Box()
                    .Width(10)
                    .Height(10)
                    .Popup(open, () =>
                        Column(Elements.Text("W"), View(view, shows), Box().Width(10).Height(10).Popup(open, () => Elements.Text("H")))
                    )
            );
            Settle(scene);
            int builds = scene.Window.MainBuilds;

            shows.Set(true);
            Settle(scene);
            (GlyphCoverage, GlyphCoverage) shown = Read();
            shows.Set(false);
            Settle(scene);

            Assert.Equal((GlyphCoverage.Rgb, GlyphCoverage.Gray), shown);
            Assert.Equal((GlyphCoverage.Rgb, GlyphCoverage.Rgb), Read());
            Assert.Equal(builds, scene.Window.MainBuilds);

            (GlyphCoverage, GlyphCoverage) Read()
            {
                IReadOnlyList<PopupHandle> popups = scene.Tree.MainWindow.Popups.Opened;
                Assert.Equal(2, popups.Count);
                return (CoverageOf(popups[0].List), CoverageOf(popups[1].List));
            }
        });

    /// <summary>
    /// The ink of a popup over a native view holds its text, also in the frame that rasterizes the letters, where their boxes are known
    /// only after the list is written.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window on a target that shows native views, with a native view and an open popup whose text is "H" alone.
    ///
    /// Steps:
    /// - Draw the first frame, then build the popup again. After each, compare the popup's ink with the box of its glyph.
    ///
    /// Expected:
    /// - The glyph's box, both times.
    /// </remarks>
    [Fact]
    public void PopupInk_HoldsItsText() =>
        ui.Invoke(() =>
        {
            using TextScene scene = Scene(layers: true);
            var open = Signal.Create(true);
            scene.Mount(() => Column(View(new Part(), Signal.Create(true)), Box().Width(10).Height(10).Popup(open, () => Elements.Text("H"))));

            scene.Draw();
            Check();
            Settle(scene);
            PopupHandle popup = Assert.Single(scene.Tree.MainWindow.Popups.Opened);
            popup.NeedsBuild = true;
            scene.Draw();
            Check();

            void Check()
            {
                DisplayList list = Assert.Single(scene.Tree.MainWindow.Popups.Opened).List;
                GlyphInstance glyph = Assert.Single(list.Glyphs.ToArray());
                Assert.True(glyph.Width > 0);
                Assert.Equal(
                    new System.Numerics.Vector4(glyph.X, glyph.Y, glyph.X + glyph.Width, glyph.Y + glyph.Height),
                    list.Ink(1000, 1000, out _)
                );
            }
        });

    /// <summary>
    /// The text of the developer tools' overlay, and of their graph, is gray while the window has a native view, as they are then drawn over it.
    /// </summary>
    /// <param name="graph">Whether what draws is the graph, and not the overlay.</param>
    /// <remarks>
    /// Preconditions:
    /// - A ClearType window with a text and a box that draws a native view while a signal is true, on a target that shows native views;
    ///   an overlay or a graph that draws a letter.
    ///
    /// Steps:
    /// - Read the coverage of the window's text and of the overlay's with no view, with the view, and with no view again.
    ///
    /// Expected:
    /// - The window's is ClearType in all three. The overlay's is ClearType, gray, ClearType.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OverlayText_IsGrayOverAViewOfTheWindow(bool graph) =>
        ui.Invoke(() =>
        {
            using TextScene scene = Scene(layers: true);
            var shows = Signal.Create(false);
            var view = new Part();
            scene.Mount(() => Column(Elements.Text("W"), View(view, shows)));
            var overlay = new LetterOverlay();
            if (graph)
            {
                scene.Window.SetGraph(overlay);
            }
            else
            {
                scene.Window.SetOverlay(overlay);
            }

            Settle(scene);

            var read = new List<(GlyphCoverage Window, GlyphCoverage Overlay)>();
            foreach (bool show in (bool[])[false, true, false])
            {
                shows.Set(show);
                Settle(scene);
                read.Add((CoverageOf(scene.Window.List), CoverageOf(overlay.List!)));
            }

            Assert.Equal(
                [(GlyphCoverage.Rgb, GlyphCoverage.Rgb), (GlyphCoverage.Rgb, GlyphCoverage.Gray), (GlyphCoverage.Rgb, GlyphCoverage.Rgb)],
                read
            );
        });

    private TextScene Scene(bool layers)
    {
        var scene = new TextScene(_font, target: new Target { LayersNativeViews = layers });
        scene.Window.TextRendering = ClearType;
        return scene;
    }

    private static Element View(Part view, Signal<bool> shows) =>
        Box()
            .Width(20)
            .Height(20)
            .Background(Computed.Create(() => new Paint(Color.FromRgb(shows.Get() ? 1u : 2u))))
            .Draw(
                (context, bounds) =>
                {
                    if (shows.Peek())
                    {
                        context.NativeView(view, bounds.X, bounds.Y, bounds.Width, bounds.Height);
                    }
                }
            );

    private static void Settle(TextScene scene)
    {
        for (int i = 0; i < 10 && scene.Scheduler.Pending; i++)
        {
            scene.Draw();
        }

        Assert.False(scene.Scheduler.Pending);
    }

    // The coverage of the one text of a list, whose other commands are the boxes' fills.
    private static GlyphCoverage CoverageOf(DisplayList list)
    {
        var found = new List<GlyphCoverage>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            if (tag == CommandTag.GlyphRun)
            {
                found.Add(reader.ReadGlyphRun().Coverage);
            }
            else
            {
                Assert.Equal(CommandTag.FillRect, tag);
                _ = reader.ReadFillRect();
            }
        }

        return Assert.Single(found);
    }

    private sealed class Target : IRenderTarget
    {
        public bool LayersNativeViews { get; init; }

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class LetterOverlay : IWindowOverlay
    {
        private readonly TextLayout _letter = new(
            "X",
            new TextStyle(FontRequest.Default, 24, TextLanguage.FromTag("en"), float.NaN, Color.FromRgb(0))
        );

        public DisplayList? List { get; private set; }

        public Handle<UiNode> Draw(WindowFrames frames, DisplayList list)
        {
            List = list;
            var context = new DrawingContext(list, default, frames, Color.FromRgb(0));
            _ = context.LayoutText(_letter, float.PositiveInfinity);
            context.DrawText(_letter, 0, 0);
            return default;
        }
    }

    private sealed class Part : INativeView
    {
        public bool IsOpaque => true;

        public void Attached(nint layer, INativeViewSite site) { }

        public void Resized(int width, int height, float scale) { }

        public void Detached() { }

        public void Refused() { }
    }
}
