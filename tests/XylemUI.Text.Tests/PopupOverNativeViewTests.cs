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
                read.Add((CoverageOf(scene.Window.List), CoverageOf(Assert.Single(scene.Tree.Popups.Opened).List)));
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
    /// - A ClearType window on a target that shows native views, with two open popups that have a text; the first has a box that draws
    ///   a native view while a signal is true.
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
                Column(
                    Box().Width(10).Height(10).Popup(open, () => Column(Elements.Text("W"), View(view, shows))),
                    Box().Width(10).Height(10).Popup(open, () => Elements.Text("H"))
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
                IReadOnlyList<PopupHandle> popups = scene.Tree.Popups.Opened;
                Assert.Equal(2, popups.Count);
                return (CoverageOf(popups[0].List), CoverageOf(popups[1].List));
            }
        });

    private TextScene Scene(bool layers)
    {
        var scene = new TextScene(_font, new Target { LayersNativeViews = layers });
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

    private sealed class Part : INativeView
    {
        public void Attached(nint layer) { }

        public void Resized(int width, int height) { }

        public void Detached() { }

        public void Refused() { }
    }
}
