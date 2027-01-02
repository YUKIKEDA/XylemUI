using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent dock of row DK3 (design §13.1, "ドッキング", "見た目"): the buttons of the groups and of the title row, the marks of the
// group in use, the colors, the move of a tool that slides out, and the goldens.
public sealed class FluentDockTests
{
    // Windows' black high-contrast theme, for the golden images.
    private static readonly HighContrastColors Black = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0x75E9FC),
        GrayText: Color.FromRgb(0xA6A6A6),
        Highlight: Color.FromRgb(0x8EE3F0),
        HighlightText: Color.FromRgb(0x263B50),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    /// <summary>
    /// The dock matches its goldens: at rest, with a tool slid out, with the face of a drop, and with a group that has the whole dock.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 900 by 560, drawn by WARP, with two groups of documents side by side, the tools "Explorer" and "Search" at
    ///   the left edge and "Output" at the bottom, and "Outline" and "Properties" folded to the right edge; the focus is in the first
    ///   group of documents.
    ///
    /// Steps:
    /// - For "slide", press the folded name of "Properties" and let it slide out; for "drop", drag the tab of "Output" over the
    ///   second group's right side; for "zoom", press Maximize of the first group.
    ///
    /// Expected:
    /// - The frame matches fluent-dock-{scene}-{variant}.png.
    /// </remarks>
    /// <param name="scene">What the image shows.</param>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="name">The variant's name in the file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("rest", ThemeVariant.Light, "light")]
    [InlineData("rest", ThemeVariant.Dark, "dark")]
    [InlineData("rest", ThemeVariant.HighContrast, "high-contrast")]
    [InlineData("slide", ThemeVariant.Light, "light")]
    [InlineData("slide", ThemeVariant.Dark, "dark")]
    [InlineData("slide", ThemeVariant.HighContrast, "high-contrast")]
    [InlineData("drop", ThemeVariant.Light, "light")]
    [InlineData("drop", ThemeVariant.Dark, "dark")]
    [InlineData("drop", ThemeVariant.HighContrast, "high-contrast")]
    [InlineData("zoom", ThemeVariant.Light, "light")]
    [InlineData("zoom", ThemeVariant.Dark, "dark")]
    [InlineData("zoom", ThemeVariant.HighContrast, "high-contrast")]
    public async Task Dock_EachVariant_MatchesItsGolden(string scene, ThemeVariant variant, string name)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        await using Scene dock = await Scene.StartAsync(os, warp: true);
        switch (scene)
        {
            case "slide":
                dock.Press(SemanticsRole.Button, "Properties");
                break;
            case "drop":
                (int x, int y) = dock.At(SemanticsRole.TabItem, "Output");
                dock.App.Pointer.Move(x, y);
                dock.App.Pointer.Down();
                dock.App.Pointer.Move(600, 300);
                _ = dock.App.PumpAndSettle();
                dock.App.Pointer.Move(800, 250);
                _ = dock.App.PumpAndSettle();
                break;
            case "zoom":
                dock.PressAt(567, 20);
                break;
            default:
                break;
        }

        await dock.App.MatchesGoldenAsync($"fluent-dock-{scene}-{name}.png");
    }

    /// <summary>
    /// Text in a panel wraps at its group's width also next to a box wider than the group.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of 700 by 320 with the documents "a.cs" and "b.cs" side by side. The content of "a.cs" is a column of a sentence and a
    ///   box 640 wide.
    ///
    /// Steps:
    /// - Read the boxes of the column and of the sentence.
    ///
    /// Expected:
    /// - Both are narrower than half the window, and the sentence has more than one line.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextNextToAWideBox_WrapsAtTheGroupsWidth()
    {
        Element text = default;
        Element line = default;
        Element column = default;
        var layout = Signal.Create(
            DockLayout
                .Create(id => new DockPanel(Signal.Create(id), () =>
                    id == "b.cs"
                        ? Box()
                        : column = Column(
                            text = Elements.Text("A sentence that is long enough to need two lines or more in half of the window."),
                            line = Elements.Text("A"),
                            Box().Width(640).Height(40).FlexShrink(0)
                        )
                ))
                .Open("a.cs")
                .Open("b.cs", DockTarget.Split("a.cs", DockSide.Right))
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Row(Fluent.Dock(layout).FlexGrow(1).MinWidth(0)).Height(320)),
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
                Width = 700,
                Height = 320,
            }
        );
        _ = app.PumpAndSettle();
        Rect sentence = app.Tree.WindowBoxOf(text.Node);

        Assert.InRange(app.Tree.WindowBoxOf(column.Node).Width, 300, 350);
        Assert.InRange(sentence.Width, 1, 350);
        Assert.InRange(sentence.Height, 1.5f * app.Tree.WindowBoxOf(line.Node).Height, 320);
    }

    /// <summary>
    /// A group of tools has the buttons Auto Hide, More, and Close, in this order, without those the selected tool does not allow, and
    /// a group of documents has Maximize alone, which becomes Restore while the group has the whole dock.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The dock of the goldens, without a renderer. "Search" cannot be folded, and "Output" cannot be closed.
    ///
    /// Steps:
    /// - Read the buttons of each group; select "Search" and read its group's; press Maximize of the first group of documents, read the
    ///   dock's buttons, and press Restore.
    ///
    /// Expected:
    /// - "Explorer" has the three, Auto Hide not pressed; "Search" has More and Close; "Output" has Auto Hide and More.
    /// - Each group of documents has Maximize; while the first has the whole dock, Restore is the one button besides the tabs'; after
    ///   it, every group is back.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GroupButtons_AreThoseThePanelAllows()
    {
        await using Scene dock = await Scene.StartAsync(Light);

        string[] explorer = dock.ButtonsIn(0, 0, 300, 32);
        string[] output = dock.ButtonsIn(301, 360, 567, 32);
        string[] first = dock.ButtonsIn(530, 0, 54, 40);
        dock.Change(static l => l.Select("Search"));
        string[] search = dock.ButtonsIn(0, 0, 300, 32);
        dock.PressAt(567, 20);
        string[] zoomed = dock.ButtonsIn(0, 0, 900, 560);
        dock.Press(SemanticsRole.Button, "Restore");
        int restored = dock.App.FindByRole(SemanticsRole.Button, "Maximize").Count;

        Assert.Equal(["Auto Hide", "More", "Close"], explorer);
        Assert.Equal(["Auto Hide", "More"], output);
        Assert.Equal(["Maximize"], first);
        Assert.Equal(["More", "Close"], search);
        Assert.Contains("Restore", zoomed);
        Assert.DoesNotContain("Auto Hide", zoomed);
        Assert.DoesNotContain("Maximize", zoomed);
        Assert.Equal(2, restored);
    }

    /// <summary>
    /// A tool that slides out is a group named by its title, with a row of the title and the buttons Auto Hide, which is pressed, More,
    /// and Close over its content; the focus goes to the content, not to a button, and Auto Hide puts the tool back at its edge, open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The dock of the goldens, without a renderer.
    ///
    /// Steps:
    /// - Press the folded name of "Properties"; read its group, the buttons of its row, whether Auto Hide is pressed, and the focus;
    ///   press Auto Hide.
    /// - Slide "Outline" out and press Close.
    ///
    /// Expected:
    /// - A group "Properties"; the three buttons in the row of 32 at the top, as high as those of "Explorer"; Auto Hide is checked; the focus is in the content.
    /// - After Auto Hide, "Properties" is a tab at the right edge with its content shown, and "Outline" alone is folded.
    /// - After Close, nothing is folded, and "Outline" is hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SlidTool_HasATitleRow_WhoseButtonsActOnIt()
    {
        await using Scene dock = await Scene.StartAsync(Light);

        dock.Press(SemanticsRole.Button, "Properties");
        int groups = dock.App.FindByRole(SemanticsRole.Group, "Properties").Count;
        string[] buttons = dock.ButtonsIn(568, 0, 299, 32, "Properties");
        Element[] pins =
        [
            .. dock.App.FindByRole(SemanticsRole.Button, "Auto Hide").Where(e => dock.App.AccessibilityOf(e).Bounds is { X: > 567, Y: < 32 }),
        ];
        bool[] pressed = [.. pins.Select(e => (dock.App.AccessibilityOf(e).States & SemanticsStates.Checked) != 0)];
        bool focused = dock.IsFocused("Properties");
        float pin = dock.App.AccessibilityOf(pins[0]).Bounds.Y;
        float strips = dock
            .App.AccessibilityOf(dock.App.FindByRole(SemanticsRole.Button, "Auto Hide").MinBy(e => dock.App.AccessibilityOf(e).Bounds.X))
            .Bounds.Y;
        dock.App.Pointer.Click(pins[0]);
        _ = dock.App.PumpAndSettle();
        DockLayout pinned = dock.Layout.Get();
        bool shown = dock.IsShown("Properties");
        dock.Press(SemanticsRole.Button, "Outline");
        Element close = Assert.Single(dock.App.FindByRole(SemanticsRole.Button, "Close"), e =>
            dock.App.AccessibilityOf(e).Bounds is { X: > 800, Y: < 32 } && dock.IsUnder(e, "Outline")
        );
        dock.App.Pointer.Click(close);
        _ = dock.App.PumpAndSettle();
        DockLayout closed = dock.Layout.Get();

        Assert.Equal(1, groups);
        Assert.Equal(["Auto Hide", "More", "Close"], buttons);
        Assert.Equal([true], pressed);
        Assert.True(focused);
        Assert.Equal(strips, pin);
        Assert.Equal(["Properties"], Assert.IsType<DockGroup>(pinned.Right.Content).Panels);
        Assert.Equal(["Outline"], pinned.Right.AutoHidden);
        Assert.True(shown);
        Assert.Empty(closed.Right.AutoHidden);
        Assert.Contains(closed.Hidden, h => h.Id == "Outline");
    }

    /// <summary>
    /// The mark of the selected tab has the brand's color in the group the focus is in and is gray in the others, and in every group
    /// while the focus is outside the dock. A document's mark is a line of 2 at the top of its tab, between the round corners of 8.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The dock of the goldens, drawn by WARP, in the light theme and in high contrast, with a button under the dock.
    ///
    /// Steps:
    /// - Read the pixels of the marks of README.md, Theme.cs, and Explorer with the focus in README.md, then in Theme.cs, then in
    ///   Explorer, then on the button.
    /// - Read the pixels at the sides and below the line of README.md, whose tab starts 418 from the left and 8 from the top.
    ///
    /// Expected:
    /// - The mark of the focused group is compoundBrandStroke (#0F6CBD; Highlight in high contrast), and the others are
    ///   neutralStroke1 (#D1D1D1; the text's color in high contrast).
    /// - The line covers 8 to 10 from the top, from 426, and not 424 and not 11 from the top.
    /// </remarks>
    /// <param name="highContrast">Whether the OS is in high contrast.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Marks_ShowTheGroupTheFocusIsIn(bool highContrast)
    {
        SystemAppearance os = highContrast ? new SystemAppearance(ColorScheme.Dark, true, null, Black) : Light;
        await using Scene dock = await Scene.StartAsync(os, warp: true, below: true);
        Color on = highContrast ? Black.Highlight : Color.FromRgb(0x0F6CBD);
        Color off = highContrast ? Black.ButtonText : Color.FromRgb(0xD1D1D1);

        Color[] Marks()
        {
            Color[] pixels = dock.App.Capture(out int width, out _);
            return [pixels[(9 * width) + 470], pixels[(9 * width) + 640], pixels[(30 * width) + 40]];
        }

        Color[] inReadme = Marks();
        Color[] all = dock.App.Capture(out int across, out _);
        Color At(int x, int y) => all[(y * across) + x];
        dock.Focus("Theme.cs");
        Color[] inTheme = Marks();
        dock.Focus("Explorer");
        Color[] inExplorer = Marks();
        Assert.True(dock.App.Focus(dock.Below));
        _ = dock.App.PumpAndSettle();
        Color[] outside = Marks();

        Assert.Equal([on, off, off], inReadme);
        Assert.Equal([off, on, off], inTheme);
        Assert.Equal([off, off, on], inExplorer);
        Assert.Equal([off, off, off], outside);
        Assert.Equal([on, on], [At(428, 8), At(428, 9)]);
        Assert.NotEqual(on, At(428, 11));
        Assert.NotEqual(on, At(424, 9));
    }

    /// <summary>
    /// A tool slides in from its edge over 250 ms and back out, and comes and goes at once when the OS asks for less motion.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The dock of the goldens, drawn by WARP, with and without the OS's setting for less motion; the pointer over the folded name of
    ///   "Properties".
    ///
    /// Steps:
    /// - Press the name, pump 0 and 30 ms, and count the pixels of the row 300 that the tool changes; pump until 300 ms and count; press
    ///   Escape, pump 0 and 100 ms, and count; pump until 300 ms and count.
    ///
    /// Expected:
    /// - With motion, the tool covers less at 30 ms than at 300 ms, some of the row 100 ms after Escape, and nothing after 300 ms. With
    ///   less motion, it covers all of its place in the first frame and nothing in the first one after Escape.
    /// </remarks>
    /// <param name="less">Whether the OS asks for less motion.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SlidTool_MovesFromItsEdge(bool less)
    {
        await using Scene dock = await Scene.StartAsync(Light, warp: true, less: less);
        Color[] before = [];
        int width = 0;

        // How many pixels of a row through the content are not as before the tool came: the part of the tool that shows, and its shadow.
        int Covered()
        {
            Color[] now = dock.App.Capture(out _, out _);
            return Enumerable.Range(300 * width, width).Count(i => now[i] != before[i]);
        }

        (int x, int y) = dock.At(SemanticsRole.Button, "Properties");
        dock.App.Pointer.Move(x, y);
        _ = dock.App.PumpAndSettle();
        before = dock.App.Capture(out width, out _);
        dock.App.Pointer.Down();
        dock.App.Pointer.Up();
        dock.App.Pump(TimeSpan.Zero);
        dock.App.Pump(TimeSpan.FromMilliseconds(30));
        int during = Covered();
        dock.App.Pump(TimeSpan.FromMilliseconds(270));
        int after = Covered();
        _ = dock.App.Keyboard.Press(Key.Escape);
        dock.App.Pump(TimeSpan.Zero);
        dock.App.Pump(TimeSpan.FromMilliseconds(100));
        int leaving = Covered();
        dock.App.Pump(TimeSpan.FromMilliseconds(200));
        int left = Covered();

        Assert.True(during > 0 && after > 0, $"{during} {after}");
        Assert.Equal(!less, during < after);
        Assert.Equal(!less, leaving > 0);
        Assert.Equal(0, left);
    }

    /// <summary>
    /// A tool put back at its edge while it slides out or back in is shown there at once: its slide does not go on under or over it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The dock of the goldens, drawn by WARP; the same dock with "Properties" put back at its edge, which never slid.
    ///
    /// Steps:
    /// - Press the folded name of "Properties"; pump 0 and 100 ms; for the second case settle, press Escape, and pump 0 and 50 ms. Put
    ///   the tool back at its edge in the layout, move the focus and the pointer as in the other dock, and pump one frame.
    ///
    /// Expected:
    /// - Nothing is reported, such as a content in two places, and the frame is that of the dock that never slid.
    /// </remarks>
    /// <param name="leaving">Whether the tool is on its way back in.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ToolPutBackWhileItSlides_LeavesNoSlide(bool leaving)
    {
        async Task<Color[]> After(bool slides)
        {
            await using Scene dock = await Scene.StartAsync(Light, warp: true);
            if (slides)
            {
                (int x, int y) = dock.At(SemanticsRole.Button, "Properties");
                dock.App.Pointer.Move(x, y);
                dock.App.Pointer.Down();
                dock.App.Pointer.Up();
                dock.App.Pump(TimeSpan.Zero);
                dock.App.Pump(TimeSpan.FromMilliseconds(100));
                if (leaving)
                {
                    _ = dock.App.PumpAndSettle();
                    _ = dock.App.Keyboard.Press(Key.Escape);
                    dock.App.Pump(TimeSpan.Zero);
                    dock.App.Pump(TimeSpan.FromMilliseconds(50));
                }
            }

            dock.Layout.Set(dock.Layout.Get().AutoHide("Properties", false));
            dock.App.Pump(TimeSpan.Zero);
            dock.Focus("README.md", settle: false);
            dock.App.Pointer.Move(600, 200);
            dock.App.Pump(TimeSpan.Zero);
            Color[] frame = dock.App.Capture(out _, out _);
            _ = dock.App.PumpAndSettle();
            return frame;
        }

        Assert.Equal(await After(slides: false), await After(slides: true));
    }

    /// <summary>
    /// A folded name runs down at the left and the right edge, with its icon upright above it, and lies flat at the top and the bottom.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The dock of the goldens, without a renderer.
    ///
    /// Steps:
    /// - Read the boxes of the folded "Outline" and "Properties" at the right edge; fold "Explorer" to the left edge and "Output" to the
    ///   bottom one, and read theirs.
    ///
    /// Expected:
    /// - The names at the sides are 28 wide (a line of 20 and 4 on each side) and higher than wide; the one at the bottom is 28 high and
    ///   wider than high. "Outline", with an icon, is higher than its text and the padding by the icon and the gap.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FoldedNames_RunDownAtTheSides()
    {
        await using Scene dock = await Scene.StartAsync(Light);

        Rect Box(string id) => dock.App.Tree.WindowBoxOf(Assert.Single(dock.App.FindByRole(SemanticsRole.Button, id)).Node);
        Rect outline = Box("Outline");
        Rect properties = Box("Properties");
        dock.Change(static l => l.AutoHide("Explorer", true).AutoHide("Output", true));
        Rect explorer = Box("Explorer");
        Rect output = Box("Output");

        Assert.Equal([28f, 28f, 28f, 28f], [outline.Width, properties.Width, explorer.Width, output.Height]);
        Assert.All([outline, properties, explorer], r => Assert.True(r.Height > r.Width, $"{r}"));
        Assert.True(output.Width > output.Height, $"{output}");
        Assert.True(outline.Y + outline.Height <= properties.Y, $"{outline} {properties}");
    }

    /// <summary>
    /// A drag of a tab over the groups allocates nothing, the faces included.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The dock of the goldens, without a renderer.
    ///
    /// Steps:
    /// - Press the tab of "Output" and move the pointer among four places of the dock, 1,000 times, each with a settled frame.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DragOfATab_AllocatesNothing()
    {
        await using Scene dock = await Scene.StartAsync(Light);
        (int X, int Y)[] stops = [(600, 300), (800, 250), (400, 300), (20, 300)];

        (int x, int y) = dock.At(SemanticsRole.TabItem, "Output");
        dock.App.Pointer.Move(x, y);
        dock.App.Pointer.Down();
        dock.App.Pointer.Move(600, 300);
        _ = dock.App.PumpAndSettle();
        _ = PerformanceAssert.DoesNotAllocate(1_000, i =>
        {
            dock.App.Pointer.Move(stops[i & 3].X, stops[i & 3].Y);
            _ = dock.App.PumpAndSettle();
        });
    }

    // A dock in an app, and what its panels are.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _contents = [];

        public HeadlessApp App { get; private set; } = null!;

        public Signal<DockLayout> Layout { get; private set; } = null!;

        // A button under the dock, when one is asked for.
        public Element Below { get; private set; }

        public static async Task<Scene> StartAsync(SystemAppearance os, bool warp = false, bool below = false, bool less = false)
        {
            var scene = new Scene();
            scene.Layout = Signal.Create(
                DockLayout
                    .Create(scene.Define)
                    .Open("Program.cs")
                    .Open("README.md")
                    .Open("Theme.cs", DockTarget.Split("README.md", DockSide.Right))
                    .Show("Explorer")
                    .Show("Search")
                    .Show("Output")
                    .Show("Outline")
                    .Show("Properties")
                    .AutoHide("Outline", true)
                    .AutoHide("Properties", true)
                    .Select("Explorer")
                    .Select("README.md")
            );
            scene.App = await HeadlessApp.StartAsync(
                () =>
                {
                    Element dock = Row(Fluent.Dock(scene.Layout).FlexGrow(1).MinWidth(0)).Height(560).FlexShrink(0);
                    return below ? Column(dock, scene.Below = Box().Height(40).Focusable()) : Column(dock);
                },
                Options(os) with
                {
                    SupportedLocales = [CldrLocales.En],
                    Width = 900,
                    Height = below ? 600 : 560,
                    ReduceMotion = less,
                    Renderer = warp ? static () => new WarpRenderer() : null,
                }
            );
            _ = scene.App.PumpAndSettle();
            _ = scene.App.Focus(scene._contents["README.md"]);
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        // The middle of the part with a role and a name.
        public (int X, int Y) At(SemanticsRole role, string name)
        {
            Rect box = App.Tree.WindowBoxOf(Assert.Single(App.FindByRole(role, name)).Node);
            return ((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));
        }

        // The names of the buttons whose middle is in a part of the window, from the left, and in the group of a tool slid out when it is
        // named; a tab's close button is not one of them.
        public string[] ButtonsIn(float left, float top, float width, float height, string? of = null) =>
            [
                .. App.FindByRole(SemanticsRole.Button)
                    .Where(e => of is null || IsUnder(e, of))
                    .Select(App.AccessibilityOf)
                    .Where(b =>
                        b.Bounds.X + (b.Bounds.Width / 2) is float x
                        && b.Bounds.Y + (b.Bounds.Height / 2) is float y
                        && x >= left
                        && x < left + width
                        && y >= top
                        && y < top + height
                    )
                    .OrderBy(b => b.Bounds.X)
                    .Select(b => b.Name!),
            ];

        // Whether the content is in the window's tree, and not kept aside.
        public bool IsShown(string id) => App.Tree.IsInSubtree(_contents[id].Node, App.RootNode);

        public bool IsFocused(string id) => App.Tree.IsInSubtree(App.Tree.MainWindow.Focus.Focused, _contents[id].Node);

        // Whether a button is in the group of a tool slid out.
        public bool IsUnder(Element part, string id) =>
            App.FindByRole(SemanticsRole.Group, id).Any(group => App.Tree.IsInSubtree(part.Node, group.Node));

        public void Focus(string id, bool settle = true)
        {
            Assert.True(App.Focus(_contents[id]), id);
            if (settle)
            {
                _ = App.PumpAndSettle();
            }
        }

        public void Change(Func<DockLayout, DockLayout> change)
        {
            Layout.Set(change(Layout.Get()));
            _ = App.PumpAndSettle();
        }

        public void Press(SemanticsRole role, string name)
        {
            (int x, int y) = At(role, name);
            PressAt(x, y);
        }

        public void PressAt(int x, int y)
        {
            App.Pointer.Move(x, y);
            App.Pointer.Down();
            App.Pointer.Up();
            _ = App.PumpAndSettle();
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        private DockPanel? Define(string id) =>
            new(Signal.Create(id), () => _contents[id] = Box(Elements.Text($"The content of {id}")).Padding(12).Focusable())
            {
                Kind = id.Contains('.') ? DockPanelKind.Document : DockPanelKind.Tool,
                CanAutoHide = id != "Search",
                CanClose = id != "Output",
                Icon = id == "Explorer" || id == "Outline" ? () => Primitive.Icon(FluentIcons.Folder16Regular, 16) : null,
                DefaultPlace = id switch
                {
                    "Explorer" or "Search" => DockSide.Left,
                    "Output" => DockSide.Bottom,
                    _ => DockSide.Right,
                },
            };
    }
}
