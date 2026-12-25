using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent cascader (row B2b, design §13.1, "多段の Select（Cascader）", "Fluent の見た目"): the select's box, the columns that fit
// their texts between 138 and 300 at a height of 180, the rows with their check mark, chevron, and the path's bar, the search's
// results, and the goldens. The roots are Kanto, Kansai, and Hokkaido; Kanto has Tokyo and Kanagawa, Tokyo has Chiyoda and Shibuya,
// and Kansai has Osaka and Kyoto. Each row's content is its text.
public sealed class FluentCascaderTests
{
    // A node of the second column and one of the third, whose columns have a line at their start.
    private static readonly string[] LaterColumns = ["Tokyo", "Chiyoda"];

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
    /// The box is the select's: at least 250 wide, with the chevron after the path's text, which the separator joins.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a cascader whose value is Kanto, Tokyo, Chiyoda.
    ///
    /// Steps:
    /// - Settle; read the box's width, its name, and its children.
    ///
    /// Expected:
    /// - 250 wide; "Kanto / Tokyo / Chiyoda"; the path's part and the chevron's button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Box_IsTheSelects()
    {
        await using Scene scene = await Scene.StartAsync(Light, ["Kanto", "Tokyo", "Chiyoda"]);

        Assert.Equal(250, BoxOf(scene.App, scene.Box.Node).Width);
        Assert.Equal("Kanto / Tokyo / Chiyoda", scene.App.AccessibilityOf(scene.Box).Name);
        Assert.Equal(2, Children(scene.App, scene.Box.Node).Count);
    }

    /// <summary>
    /// A path wider than the box ends with an ellipsis, and the box is named with the whole path.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 400 by 120 with WARP in light, of a cascader 250 wide (the app's width) whose value is the fourth root, 80
    ///   characters long.
    ///
    /// Steps:
    /// - Settle; read the box's text leaf, its width, and its name; compare the frame with the golden.
    ///
    /// Expected:
    /// - The text is trimmed; the box is 250 wide and named with the whole text; the frame matches the golden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Box_ALongPath_EndsWithAnEllipsis_AndIsReadWhole()
    {
        string wide = new('W', 80);
        await using Scene scene = await Scene.StartAsync(Light, [wide], longRoot: true, width: 400, height: 120, warp: true, boxWidth: 250);

        Assert.True(scene.App.Tree.Nodes.GetRef(scene.TextNode(wide)).Text!.IsTrimmed);
        Assert.Equal(250, BoxOf(scene.App, scene.Box.Node).Width);
        Assert.Equal(wide, scene.App.AccessibilityOf(scene.Box).Name);
        await scene.App.MatchesGoldenAsync("fluent-cascader-box-long-light.png");
    }

    /// <summary>
    /// A search result wider than the list ends with an ellipsis, and the reader reads it whole.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a cascader with the search whose fourth root is 80 characters long, opened by a click.
    ///
    /// Steps:
    /// - Type "WW"; read the one result's text leaf and its name.
    ///
    /// Expected:
    /// - One result, named with the whole text; its text is trimmed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_ALongResult_EndsWithAnEllipsis_AndIsReadWhole()
    {
        string wide = new('W', 80);
        await using Scene scene = await Scene.StartAsync(Light, [], search: true, longRoot: true);
        scene.Open();
        scene.App.Keyboard.Type("WW");
        _ = scene.App.PumpAndSettle();
        IReadOnlyList<Element> results = scene.App.FindByRole(SemanticsRole.ListItem);

        Assert.Equal([wide], results.Select(r => scene.App.AccessibilityOf(r).Name));
        Assert.True(scene.App.Tree.Nodes.GetRef(scene.TextIn(results[0])).Text!.IsTrimmed);
    }

    /// <summary>
    /// A column is as wide as its widest text with the row's marks, 138 at least and 300 at most, and has no grip; the width stays
    /// while the keys move in the column; the columns are 180 high.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As above, with a fourth root whose text is 80 characters long, and Kansai's children "Osaka" and "Kyoto".
    ///
    /// Steps:
    /// - Open the list by a click; read the first two columns' widths and the view's height; press Down twice, settle, and read the
    ///   first column's width again.
    ///
    /// Expected:
    /// - The first column 300 (its long text passes the most); the second the widest of "Tokyo" and "Kanagawa" measured under the view
    ///   with the marks (2 × 8 + 2 × 4 + 16 + 20 + 1), but 138 at least; each column holds one child, its list; the view 180 high; the
    ///   first column's width the same after the keys.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_FitTheirTexts_Between138And300()
    {
        await using Scene scene = await Scene.StartAsync(Light, ["Kanto", "Tokyo", "Chiyoda"], longRoot: true);
        scene.Open();
        NodeHandle view = scene.View();
        NodeHandle[] columns = [scene.ColumnOf("Kanto"), scene.ColumnOf("Tokyo")];
        TextLanguage language = TextLanguage.FromTag("en");
        float widest = Math.Max(scene.App.Tree.TextWidth(view, "Tokyo", language), scene.App.Tree.TextWidth(view, "Kanagawa", language));
        float around = (2 * 8) + (2 * 4) + 16 + 20 + 1;

        Assert.Equal(300, BoxOf(scene.App, columns[0]).Width);
        Assert.Equal(Math.Max(138, widest + around), BoxOf(scene.App, columns[1]).Width, 3);
        Assert.All(columns, c => Assert.Single(Children(scene.App, c)));
        Assert.Equal(180, BoxOf(scene.App, view).Height);

        scene.Press(Key.Down);
        scene.Press(Key.Down);
        Assert.Equal(300, BoxOf(scene.App, scene.ColumnOf("Kanto")).Width);
    }

    /// <summary>
    /// In a window lower than the columns, the columns take the select's limit: four fifths of the window less the surface's room.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, 150 high, of the cascader at its top.
    ///
    /// Steps:
    /// - Open the list by a click; read the view's height.
    ///
    /// Expected:
    /// - 150 × 0.8 − (2 × 4 − 2) = 114, the select's limit with spacingHorizontalXS of 4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_InALowWindow_TakeTheSelectsLimit()
    {
        await using Scene scene = await Scene.StartAsync(Light, ["Kanto", "Tokyo", "Chiyoda"], height: 150);
        scene.Open();

        Assert.Equal(114, BoxOf(scene.App, scene.View()).Height, 3);
    }

    /// <summary>
    /// A node of the path shown has the tree's selected ground and its bar; the value's last node alone has the check mark; a node
    /// with children shows the chevron; each column after the first has a line of colorNeutralStroke2 at its start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the box, open.
    ///
    /// Steps:
    /// - Read Kanto's, Kansai's, Tokyo's, and Chiyoda's rows: the option's ground, the bar's opacity, the check mark's opacity, and
    ///   the chevron's opacity; and the columns' borders.
    ///
    /// Expected:
    /// - Kanto, Tokyo, and Chiyoda: the tree's selected ground and the bar at 1; Kansai: no ground of its own and the bar at 0; the
    ///   check mark at 1 on Chiyoda alone; the chevron at 1 on Kanto, Kansai, and Tokyo, 0 on Chiyoda; the second and third columns
    ///   with a start line of 1 in colorNeutralStroke2, the first with none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rows_ShowThePath_TheValue_AndTheChevrons()
    {
        await using Scene scene = await Scene.StartAsync(Light, ["Kanto", "Tokyo", "Chiyoda"]);
        scene.Open();
        FluentTheme theme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        TreeLooks looks = TreeLooks.Of(theme);
        string[] names = ["Kanto", "Kansai", "Tokyo", "Chiyoda"];
        RowParts[] rows = [.. names.Select(scene.PartsOf)];

        Assert.Equal(
            [looks.Selected.Ground, null, looks.Selected.Ground, looks.Selected.Ground],
            rows.Select(r => (Color?)Visual(scene.App, r.Option).Background?.Color)
        );
        Assert.Equal([1f, 0f, 1f, 1f], rows.Select(r => Visual(scene.App, r.Bar).Opacity));
        Assert.Equal([0f, 0f, 0f, 1f], rows.Select(r => Visual(scene.App, r.Mark).Opacity));
        Assert.Equal([1f, 1f, 1f, 0f], rows.Select(r => Visual(scene.App, r.Chevron).Opacity));
        Assert.Null(scene.App.Tree.Nodes.GetRef(scene.ColumnOf("Kanto")).Visual?.BorderPaint);
        Assert.Equal(
            [theme.Colors.ColorNeutralStroke2, theme.Colors.ColorNeutralStroke2],
            LaterColumns.Select(n => Visual(scene.App, scene.ColumnOf(n)).BorderPaint!.Value.Color)
        );
    }

    /// <summary>
    /// A node of the path, a hovered node, and the node with the keyboard's focus can be told apart in each variant: the path has the
    /// bar, which stands out on its ground, and a hovered node has none; the focus has a ring; every text stands out on its ground.
    /// The path's ground is the tree's selected one, which in light is the hover's, as WinUI's tree's is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the rows, in light, dark, and the black high-contrast theme.
    ///
    /// Steps:
    /// - Read Kanto's (the path) and Kansai's (not the path) option grounds at rest and the hover the rows' group lays over Kansai;
    ///   Kanto's bar; the ring of the focus; and the contrast of the texts.
    ///
    /// Expected:
    /// - Kanto's bar shows and Kansai's does not; the bar reaches 3 against Kanto's ground; a focus ring; the texts reach 4.5.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task PathHoverAndFocus_EachVariant_StandApart(ThemeVariant variant)
    {
        await using Scene scene = await Scene.StartAsync(Appearance(variant), ["Kanto", "Tokyo", "Chiyoda"]);
        scene.Open();
        Color window = RootBoxVisual(scene.App).Background!.Value.Color;
        RowParts path = scene.PartsOf("Kanto");
        RowParts other = scene.PartsOf("Kansai");
        NodeVisual pathOption = Visual(scene.App, path.Option);
        NodeVisual otherOption = Visual(scene.App, other.Option);
        Color pathGround = Over(pathOption.Background!.Value.Color, window);
        Color hover = Over(otherOption.States!.Hovered!.Value.Background!.Value.Color, window);
        PaintStyle ring = Visual(scene.App, path.Row).States!.Group!.Focus!.FocusVisible!.Value;

        Assert.Equal(1, Visual(scene.App, path.Bar).Opacity);
        Assert.Equal(0, Visual(scene.App, other.Bar).Opacity);
        Assert.True(FluentButtonContrastTests.Contrast(Visual(scene.App, path.Bar).Background!.Value.Color, pathGround) >= 3);
        Assert.NotNull(ring.InnerRing);
        Assert.True(FluentButtonContrastTests.Contrast(pathOption.Foreground!.Value, pathGround) >= 4.5);
        Assert.True(FluentButtonContrastTests.Contrast(otherOption.States!.Hovered!.Value.Foreground!.Value, hover) >= 4.5);
    }

    /// <summary>
    /// A result of the search shows the joined path with the text it matched in each node in semibold, and a search that finds
    /// nothing shows its text in colorNeutralForeground3.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a cascader with the search, opened by a click.
    ///
    /// Steps:
    /// - Type "to"; read the results' texts and the weights of the first's ranges; type "zz" more; read the text that tells nothing was found.
    ///
    /// Expected:
    /// - Four results, "Kanto / Tokyo / Chiyoda", "Kanto / Tokyo / Shibuya", "Kanto / Kanagawa", and "Kansai / Kyoto", the first with
    ///   "to" of "Kanto" and "To" of "Tokyo" at 600; then "No results" in colorNeutralForeground3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Search_TheMatchesAreSemibold_AndNothingFoundIsDim()
    {
        await using Scene scene = await Scene.StartAsync(Light, [], search: true);
        scene.Open();
        scene.App.Keyboard.Type("to");
        _ = scene.App.PumpAndSettle();
        IReadOnlyList<Element> results = scene.App.FindByRole(SemanticsRole.ListItem);

        Assert.Equal(
            ["Kanto / Tokyo / Chiyoda", "Kanto / Tokyo / Shibuya", "Kanto / Kanagawa", "Kansai / Kyoto"],
            results.Select(r => scene.App.AccessibilityOf(r).Name)
        );
        Assert.Equal([(3, 2, 600), (8, 2, 600)], scene.WeightsIn(results[0]));

        scene.App.Keyboard.Type("zz");
        _ = scene.App.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        NodeHandle none = scene.TextNode("No results");
        Assert.Equal(c.ColorNeutralForeground3, Visual(scene.App, Parent(scene.App, none)).Foreground);
    }

    /// <summary>
    /// A row's text wider than its column of 300 ends with an ellipsis, the reader reads it whole, and a short text is not cut; the
    /// open columns match their golden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 800 by 300 with WARP in light, of the cascader of the value Kanto, Tokyo, Chiyoda, whose fourth root is 80
    ///   characters long.
    ///
    /// Steps:
    /// - Tab to the box and press Down, which opens the columns; settle; read the long root's and Kanto's text leaves and the names
    ///   of the tree items; compare the frame with the golden.
    ///
    /// Expected:
    /// - The long root's text is trimmed, Kanto's is not; a tree item is named with the long root's whole text; the frame matches
    ///   the golden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LongText_EndsWithAnEllipsis_AndIsReadWhole()
    {
        string wide = new('W', 80);
        await using Scene scene = await Scene.StartAsync(Light, ["Kanto", "Tokyo", "Chiyoda"], longRoot: true, height: 300, warp: true);
        scene.Press(Key.Tab);
        scene.Press(Key.Down);
        bool trimmed = scene.App.Tree.Nodes.GetRef(scene.Item(wide).Node).Text!.IsTrimmed;
        bool kanto = scene.App.Tree.Nodes.GetRef(scene.Item("Kanto").Node).Text!.IsTrimmed;
        string?[] names = [.. scene.App.FindByRole(SemanticsRole.TreeItem).Select(i => scene.App.AccessibilityOf(i).Name)];

        Assert.True(trimmed);
        Assert.False(kanto);
        Assert.Contains(wide, names);
        await scene.App.MatchesGoldenAsync("fluent-cascader-long-light.png");
    }

    /// <summary>
    /// The open cascader in each variant matches its golden: the path Kanto, Tokyo, Chiyoda shown with the bar, Kansai under the
    /// pointer, and the focus on Chiyoda after the keys.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 640 by 300 with WARP in light, dark, and the black high-contrast theme, of the cascader of the value
    ///   Kanto, Tokyo, Chiyoda.
    ///
    /// Steps:
    /// - Tab to the box and press Down, which opens the columns with the focus on Chiyoda; move the pointer over Kansai; settle; compare
    ///   the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches the golden.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-cascader-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-cascader-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-cascader-high-contrast.png")]
    public async Task Open_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        await using Scene scene = await Scene.StartAsync(Appearance(variant), ["Kanto", "Tokyo", "Chiyoda"], width: 640, height: 300, warp: true);
        scene.Press(Key.Tab);
        scene.Press(Key.Down);
        Rect kansai = BoxOf(scene.App, scene.Item("Kansai").Node);
        scene.App.Pointer.Move((int)(kansai.X + (kansai.Width / 2)), (int)(kansai.Y + (kansai.Height / 2)));
        _ = scene.App.PumpAndSettle();

        await scene.App.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The box draws its chevron in colorNeutralStrokeAccessible while it is enabled, and its path and its chevron in
    /// colorNeutralForegroundDisabled while it is disabled, by its own mark or by an ancestor's, as the select's does (Issue #1658).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the variant, of three cascaders whose value is Kanto, Tokyo: one enabled, one disabled, and one in a
    ///   disabled column; the WARP renderer.
    ///
    /// Steps:
    /// - Settle; read the color of the glyphs the frame drew in each box's path and chevron.
    ///
    /// Expected:
    /// - The enabled chevron in colorNeutralStrokeAccessible and its path in colorNeutralForeground1; both others' path and chevron
    ///   in colorNeutralForegroundDisabled, in light, dark, and high contrast.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Disabled_ThePathAndTheChevron_DrawInTheDisabledColor(ThemeVariant variant)
    {
        FluentColors c = FluentTheme.Create(variant, Density.Standard, null, variant == ThemeVariant.HighContrast ? Black : null).Colors;
        Element enabled = default;
        Element own = default;
        Element below = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(enabled = Box(), own = Box().Disabled(true), Column(below = Box()).Disabled(true))
                    .Gap(8)
                    .Padding(4)
                    .AlignItems(AlignItems.Start),
            Options(Appearance(variant)) with
            {
                SupportedLocales = [CldrLocales.En],
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        Assert.Equal(
            (c.ColorNeutralForeground1, c.ColorNeutralStrokeAccessible),
            (FluentStateGroupTests.GlyphIn(app, Child(enabled, first: true)), FluentStateGroupTests.GlyphIn(app, Child(enabled, first: false)))
        );
        Assert.All([own, below], box =>
            Assert.Equal(
                (c.ColorNeutralForegroundDisabled, c.ColorNeutralForegroundDisabled),
                (FluentStateGroupTests.GlyphIn(app, Child(box, first: true)), FluentStateGroupTests.GlyphIn(app, Child(box, first: false)))
            )
        );

        NodeHandle Child(Element box, bool first) => first ? app.Tree.Nodes.GetRef(box.Node).FirstChild : app.Tree.Nodes.GetRef(box.Node).LastChild;

        static Element Box() =>
            Fluent.Cascader(
                Signal.Create<IReadOnlyList<string>>(["Kanto"]),
                s => s,
                s => Signal.Create<IReadOnlyList<string>>(s == "Kanto" ? ["Tokyo"] : []),
                s => s == "Kanto",
                Signal.Create<IReadOnlyList<string>>(["Kanto", "Tokyo"]),
                s => s,
                look => Elements.Text(() => look.Item.Get())
            );
    }

    private static SystemAppearance Appearance(ThemeVariant variant) =>
        variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };

    private static Color Over(Color color, Color ground)
    {
        float a = color.A / 255f;
        return new Color(
            (byte)MathF.Round((color.R * a) + (ground.R * (1 - a))),
            (byte)MathF.Round((color.G * a) + (ground.G * (1 - a))),
            (byte)MathF.Round((color.B * a) + (ground.B * (1 - a)))
        );
    }

    private static List<NodeHandle> Children(HeadlessApp app, NodeHandle node)
    {
        var children = new List<NodeHandle>();
        for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            children.Add(child);
        }

        return children;
    }

    private static NodeHandle Parent(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Parent;

    private static NodeVisual Visual(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    private static Rect BoxOf(HeadlessApp app, NodeHandle node) => app.Frames.WindowBox(node);

    // A row's parts from its content: the body around the content, the option around the body (the check mark, the body, the
    // chevron, and the bar's place), and the row around the option.
    private readonly record struct RowParts(NodeHandle Row, NodeHandle Option, NodeHandle Mark, NodeHandle Chevron, NodeHandle Bar);

    private sealed class Scene : IAsyncDisposable
    {
        private static readonly Dictionary<string, string[]> Nodes = new()
        {
            ["Kanto"] = ["Tokyo", "Kanagawa"],
            ["Tokyo"] = ["Chiyoda", "Shibuya"],
            ["Kansai"] = ["Osaka", "Kyoto"],
            ["Hokkaido"] = ["Sapporo"],
        };

        // Each row's contents made, in order: a list may make a row again, and the one in the tree is the one that counts.
        private readonly Dictionary<string, List<Element>> _rows = [];

        private Scene(HeadlessApp app, Element box) => (App, Box) = (app, box);

        public HeadlessApp App { get; private set; }

        public Element Box { get; private set; }

        public static async Task<Scene> StartAsync(
            SystemAppearance appearance,
            string[] value,
            bool longRoot = false,
            bool search = false,
            float width = 800,
            float height = 600,
            bool warp = false,
            float? boxWidth = null
        )
        {
            var holder = new Scene(null!, default);
            string[] roots = longRoot ? ["Kanto", "Kansai", "Hokkaido", new string('W', 80)] : ["Kanto", "Kansai", "Hokkaido"];
            Signal<IReadOnlyList<string>> path = Signal.Create<IReadOnlyList<string>>(value);
            Element box = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    box = Fluent.Cascader(
                        Signal.Create<IReadOnlyList<string>>(roots),
                        s => s,
                        s => Signal.Create<IReadOnlyList<string>>(Nodes.TryGetValue(s, out string[]? found) ? found : []),
                        Nodes.ContainsKey,
                        path,
                        s => s,
                        holder.Row,
                        new CascaderOptions<string> { Search = search }
                    );
                    if (boxWidth is { } given)
                    {
                        _ = box.Width(given);
                    }

                    return Column(box).Padding(4).AlignItems(AlignItems.Start);
                },
                Options(appearance) with
                {
                    SupportedLocales = [CldrLocales.En],
                    Width = (int)width,
                    Height = (int)height,
                    CaretBlink = false,
                    Renderer = warp ? () => new WarpRenderer() : null,
                }
            );
            _ = app.PumpAndSettle();
            holder.App = app;
            holder.Box = box;
            return holder;
        }

        public Element Row(TreeRowLook<string> look)
        {
            Element text = Elements.Text(() => look.Item.Get());
            string name = look.Item.Get();
            if (!_rows.TryGetValue(name, out List<Element>? made))
            {
                _rows[name] = made = [];
            }

            made.Add(text);
            return text;
        }

        // The content of a row in the open columns: the last one made that is there.
        public Element Item(string name)
        {
            for (int i = _rows[name].Count - 1; i >= 0; i--)
            {
                Element made = _rows[name][i];
                if (InTree(made.Node))
                {
                    return made;
                }
            }

            throw new InvalidOperationException($"No row \"{name}\" in the open columns.");
        }

        // Whether a node is in the open columns: alive, with the view among its ancestors.
        private bool InTree(NodeHandle node)
        {
            NodeHandle view = View();
            for (; !node.IsNone && App.Tree.Nodes.IsAlive(node); node = Parent(App, node))
            {
                if (node == view)
                {
                    return true;
                }
            }

            return false;
        }

        public void Open()
        {
            App.Pointer.Click(Box);
            _ = App.PumpAndSettle();
        }

        public void Press(Key key)
        {
            _ = App.Keyboard.Press(key);
            _ = App.PumpAndSettle();
        }

        // The column of a row: its ancestor that is a child of the view's box.
        public NodeHandle ColumnOf(string name)
        {
            NodeHandle view = View();
            NodeHandle node = Item(name).Node;
            while (Parent(App, node) != view)
            {
                node = Parent(App, node);
            }

            return node;
        }

        // The text leaf of a text, among the tree's nodes.
        public NodeHandle TextNode(string text)
        {
            for (int i = 0; i < App.Tree.Nodes.SlotCount; i++)
            {
                if (
                    App.Tree.Nodes.TryGetHandleAt(i, out NodeHandle node)
                    && App.Tree.Nodes.GetRef(node).Text is { } leaf
                    && leaf.Text.SequenceEqual(text)
                )
                {
                    return node;
                }
            }

            throw new InvalidOperationException($"No text \"{text}\".");
        }

        // The column view's box: the tree of the open list.
        public NodeHandle View() => App.FindByRole(SemanticsRole.Tree).Single().Node;

        public RowParts PartsOf(string name)
        {
            NodeHandle body = Parent(App, Item(name).Node);
            NodeHandle option = Parent(App, body);
            List<NodeHandle> parts = Children(App, option);
            return new RowParts(Parent(App, option), option, parts[0], parts[2], App.Tree.Nodes.GetRef(parts[3]).FirstChild);
        }

        // The text leaf of a result: its first descendant that holds text.
        public NodeHandle TextIn(Element result)
        {
            NodeHandle node = result.Node;
            while (App.Tree.Nodes.GetRef(node).Text is null)
            {
                node = App.Tree.Nodes.GetRef(node).FirstChild;
            }

            return node;
        }

        // The ranges of a result's text whose weight is its own: where each starts, its length, and its weight.
        public (int Start, int Length, int Weight)[] WeightsIn(Element result)
        {
            NodeHandle node = TextIn(result);

            TextRanges ranges = App.Tree.Nodes.GetRef(node).Text!.Ranges!;
            var weights = new List<(int, int, int)>();
            foreach (LayoutRun run in ranges.Layout)
            {
                if (run.Font is { } font)
                {
                    weights.Add((run.Start, run.Length, font.Weight.Value));
                }
            }

            return [.. weights];
        }

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
