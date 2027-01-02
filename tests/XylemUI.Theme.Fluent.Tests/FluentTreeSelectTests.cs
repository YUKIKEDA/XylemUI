using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent tree selects (Issue #1595, design §13.1, "Fluent のツリーから選ぶ Select"): the select's box and surface, the tree's rows,
// the token field's chips with the button that unchecks a node, the count of the rest, the list's height, and the text of no result.
public sealed class FluentTreeSelectTests
{
    private static readonly Node[] Data = [N("a", N("a1"), N("a2")), N("b", N("b1"))];

    private static readonly string[] Keys = ["a", "a1", "a2", "b", "b1"];

    // Windows' black high-contrast theme, for the golden images, as the select's goldens take it.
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

    private static readonly string[] OpenRows = ["a", "a1", "a2"];

    /// <summary>
    /// The box is the Fluent select's, at least 250 wide with its chevron; the open tree is in the select's surface 2 below it, as
    /// wide as the box, and its rows are the Fluent tree's, the value's with the selected ground and the bar.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent tree select of one whose value is "a1".
    ///
    /// Steps:
    /// - Read the box's size and its last part's width; focus it and press F4; read the surface's background, corners, width, and
    ///   top; read the rows of a, a1, and a2: their grounds' backgrounds and their bars' opacities.
    ///
    /// Expected:
    /// - 250 by 32, the chevron 20 wide. colorNeutralBackground1, corners 4, 250 wide, 34 down. a opened; a and a2 the tree's rest
    ///   ground with no bar, a1 its selected ground with the bar.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task One_TakesTheSelectsBox_AndTheTreesRows()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        TreeLooks looks = TreeLooks.Of(light);
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Left(box = One(Signal.Create("a1"))), Options(Light));
        _ = app.PumpAndSettle();
        Rect rect = app.Tree.GetRect(box.Node);
        float chevron = app.Tree.GetRect(app.Tree.Nodes.GetRef(box.Node).LastChild).Width;
        _ = app.Focus(box);
        _ = app.Keyboard.Press(Key.F4);
        _ = app.PumpAndSettle();
        NodeHandle surface = Surface(app);
        NodeVisual look = VisualOf(app, surface);
        NodeHandle[] grounds = [.. OpenRows.Select(k => Ground(app, k))];

        Assert.Equal((250f, 32f, 20f), (rect.Width, rect.Height, chevron));
        Assert.Equal(((Paint?)light.Colors.ColorNeutralBackground1, new CornerRadii(4)), (look.Background, look.Radii));
        Assert.Equal((250f, rect.Y + rect.Height + 2), (app.Tree.GetRect(surface).Width, app.Tree.GetRect(First(app, app.Popups[^1].Node)).Y));
        Assert.Equal([(Paint?)looks.Rest.Ground, looks.Selected.Ground, looks.Rest.Ground], grounds.Select(g => VisualOf(app, g).Background));
        Assert.Equal([0f, 1f, 0f], grounds.Select(g => VisualOf(app, Bar(app, g)).Opacity));
    }

    /// <summary>
    /// The open tree takes the select's height: four fifths of the window, or the app's most height.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 400 by 300, light, of a Fluent tree select of 40 nodes; and one of the same whose options give the most
    ///   height 100.
    ///
    /// Steps:
    /// - Open each with F4 on the focused box; read the surface's height in the first, and the tree's most height in the second.
    ///
    /// Expected:
    /// - 240; 100, as the select's list.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task List_TakesTheSelectsHeight_OrTheApps()
    {
        Node[] many = [.. Enumerable.Range(0, 40).Select(static i => N($"n{i}"))];
        HeadlessOptions small = Options(Light) with { Width = 400, Height = 300 };
        await using (HeadlessApp app = await HeadlessApp.StartAsync(() => Left(One(Signal.Create("n0"), many)), small))
        {
            Open(app);
            Assert.Equal(240f, app.Tree.GetRect(Surface(app)).Height, 0.01f);
        }

        await using HeadlessApp own = await HeadlessApp.StartAsync(
            () => Left(One(Signal.Create("n0"), many, new TreeSelectOptions<Node, string> { MaxDropDownHeight = 100 })),
            small
        );
        Open(own);
        Assert.Equal(Length.Px(100), own.Tree.Nodes.GetRef(own.FindByRole(SemanticsRole.Tree)[0].Node).Layout.Style.MaxHeight);
    }

    /// <summary>
    /// A select of many shows its tags as the token field's chips, each with a button that unchecks its node, unless the node cannot be
    /// chosen. A press on the button unchecks the node, leaves the tree closed and the focus where it was, and the box shows the tags
    /// left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent tree select of many with a1, a2, and b1 checked, a2 not enabled, and a button before it,
    ///   focused.
    ///
    /// Steps:
    /// - Read each chip's height, background, and whether it has the button; press a1's button; read the checked keys, the trees,
    ///   the focus, and the tags.
    ///
    /// Expected:
    /// - Chips 20 high in colorNeutralBackground3; a1 and b1 with the button, a2 without. Then a2 and b1; no tree; the focus on the
    ///   button; the tags a2 and b1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Many_TagsAreChips_WhoseButtonUnchecksTheirNode()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var checks = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a1", "a2", "b1" });
        Element before = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Left(
                    before = Primitive.Button(Elements.Text("B"), static () => { }),
                    Many(checks, new TreeSelectOptions<Node, string> { IsEnabled = static n => n.Key != "a2" })
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(before);
        _ = app.PumpAndSettle();
        string[] keys = ["a1", "a2", "b1"];
        NodeHandle[] chips = [.. keys.Select(k => Chip(app, k))];
        bool[] buttons = [.. chips.Select(chip => HasIcon(app, app.Tree.Nodes.GetRef(chip).LastChild))];
        Rect[] rects = [.. chips.Select(app.Tree.GetRect)];
        Paint?[] grounds = [.. chips.Select(chip => VisualOf(app, chip).Background)];

        app.Pointer.Click(new Element(app.Tree, app.Tree.Nodes.GetRef(chips[0]).LastChild));
        _ = app.PumpAndSettle();

        Assert.All(rects, r => Assert.Equal(20f, r.Height));
        Assert.All(grounds, ground => Assert.Equal((Paint?)c.ColorNeutralBackground3, ground));
        Assert.Equal([true, false, true], buttons);
        Assert.Equal(["a2", "b1"], checks.Peek().Order());
        Assert.Equal((0, true), (app.FindByRole(SemanticsRole.Tree).Count, app.Tree.MainWindow.Focus.Focused == before.Node));
        Assert.Equal(["a2", "b1"], Tags(app));
    }

    /// <summary>
    /// The button of a parent's tag, whose children link to it and one of which cannot be chosen, unchecks what Enter on the parent's
    /// row in the open tree unchecks: the parent and the child that can be chosen, and the child that cannot keeps its check and shows
    /// its tag, with no button (design §13.1, "選べない節のチェック").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two wrapped apps, light, of a Fluent tree select of many that shows the parents' tags, with a, a1, and a2 checked and a2 not
    ///   enabled.
    ///
    /// Steps:
    /// - In the first, press the button of a's tag; read the checked keys, the tags, and whether a2's chip has the button. In the
    ///   second, focus the field, press Down (the active row a) and Enter; read the checked keys.
    ///
    /// Expected:
    /// - a2 alone in both; the tag a2, with no button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Many_TheButtonOfAParentsTag_UnchecksAsItsRowDoes()
    {
        var options = new TreeSelectOptions<Node, string> { Shown = TreeSelectShown.Parents, IsEnabled = static n => n.Key != "a2" };
        var pressed = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a", "a1", "a2" });
        await using (HeadlessApp app = await HeadlessApp.StartAsync(() => Left(Many(pressed, options)), Options(Light)))
        {
            _ = app.PumpAndSettle();
            app.Pointer.Click(new Element(app.Tree, app.Tree.Nodes.GetRef(Chip(app, "a")).LastChild));
            _ = app.PumpAndSettle();
            Assert.Equal(["a2"], Tags(app));
            Assert.False(HasIcon(app, app.Tree.Nodes.GetRef(Chip(app, "a2")).LastChild));
        }

        var toggled = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a", "a1", "a2" });
        await using HeadlessApp keys = await HeadlessApp.StartAsync(() => Left(Many(toggled, options)), Options(Light));
        _ = keys.PumpAndSettle();
        _ = keys.Focus(keys.FindByRole(SemanticsRole.ComboBox)[0]);
        _ = keys.Keyboard.Press(Key.Down);
        _ = keys.PumpAndSettle();
        _ = keys.Keyboard.Press(Key.Enter);
        _ = keys.PumpAndSettle();

        Assert.Equal(["a2"], pressed.Peek());
        Assert.Equal(["a2"], toggled.Peek());
    }

    /// <summary>
    /// The count of the tags past the most is a chip of the same look with no button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent tree select of many with a1, a2, and b1 checked and the most tags 1.
    ///
    /// Steps:
    /// - Read the tags, and the chip of the text "+2": its background, height, and whether it has the button.
    ///
    /// Expected:
    /// - The tag a1; colorNeutralBackground3, 20 high, no button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Many_TheCountOfTheRest_IsAChipWithNoButton()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var checks = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "a1", "a2", "b1" });
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Left(Many(checks, new TreeSelectOptions<Node, string> { MaxTags = 1 })),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        NodeHandle chip = Parent(app, Parent(app, app.Find("+2").Node));

        Assert.Equal(["a1"], Tags(app));
        Assert.Equal(((Paint?)c.ColorNeutralBackground3, 20f), (VisualOf(app, chip).Background, app.Tree.GetRect(chip).Height));
        Assert.False(HasIcon(app, app.Tree.Nodes.GetRef(chip).LastChild));
    }

    /// <summary>
    /// The text a search finds nothing with is Body1 in colorNeutralForeground3, WindowText in high contrast.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the variant, of a Fluent tree select of one with a search.
    ///
    /// Steps:
    /// - Focus the field, type "zzz", and read the text's size, height, and color.
    ///
    /// Expected:
    /// - 14 on 20, colorNeutralForeground3.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Search_TheTextOfNoResult_IsBody1InForeground3(ThemeVariant variant)
    {
        SystemAppearance os = variant == ThemeVariant.Light ? Light : new SystemAppearance(ColorScheme.Dark, true, null, Black);
        FluentColors c = FluentTheme.Create(variant, Density.Standard, null, variant == ThemeVariant.HighContrast ? Black : null).Colors;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Left(One(Signal.Create("a1"), Data, new TreeSelectOptions<Node, string> { Search = true })),
            Options(os)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.ComboBox)[0]);
        _ = app.Keyboard.Type("zzz");
        _ = app.PumpAndSettle();
        NodeHandle text = app.Tree.Nodes.GetRef(app.FindByRole(SemanticsRole.Tree)[0].Node).NextSibling;
        TextStyle style = app.Tree.TextStyleOf(text);

        Assert.Equal(
            (14f, 20f, c.ColorNeutralForeground3),
            (style.Size, app.Tree.GetRect(text).Height - 12, app.Tree.Nodes.GetRef(text).Text!.Color)
        );
    }

    /// <summary>
    /// The frame draws the chevron of a Fluent tree select in colorNeutralStrokeAccessible while the box is enabled, and the value and
    /// the chevron in colorNeutralForegroundDisabled while the box is disabled, by its own mark or by an ancestor's, as the select's
    /// (Issue #1658; Fluent's expand icon, useDropdownStyles.styles.ts lines 228 to 262).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the variant, of three tree selects of one whose value is "a1": one enabled, one disabled, and one in a
    ///   disabled column.
    ///
    /// Steps:
    /// - Settle; read the color of the glyphs the frame drew in each box's value and chevron.
    ///
    /// Expected:
    /// - The enabled chevron in colorNeutralStrokeAccessible and its value in colorNeutralForeground1; both others' value and chevron
    ///   in colorNeutralForegroundDisabled, in light, dark, and high contrast.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Disabled_TheValueAndTheChevron_DrawInTheDisabledColor(ThemeVariant variant)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        FluentColors c = FluentTheme.Create(variant, Density.Standard, null, variant == ThemeVariant.HighContrast ? Black : null).Colors;
        Element enabled = default;
        Element own = default;
        Element below = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Left(
                        enabled = One(Signal.Create("a1")),
                        own = One(Signal.Create("a1")).Disabled(true),
                        Column(below = One(Signal.Create("a1"))).Disabled(true)
                    )
                    .Gap(8),
            Options(os) with
            {
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        Assert.Equal(
            (c.ColorNeutralForeground1, c.ColorNeutralStrokeAccessible),
            (FluentStateGroupTests.GlyphIn(app, First(app, enabled.Node)), FluentStateGroupTests.GlyphIn(app, Last(app, enabled.Node)))
        );
        Assert.All([own, below], box =>
            Assert.Equal(
                (c.ColorNeutralForegroundDisabled, c.ColorNeutralForegroundDisabled),
                (FluentStateGroupTests.GlyphIn(app, First(app, box.Node)), FluentStateGroupTests.GlyphIn(app, Last(app, box.Node)))
            )
        );
    }

    /// <summary>
    /// Moving in the open tree of a Fluent tree select allocates nothing in the steady state, while no assistive technology reads the
    /// window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent tree select of one whose value is "a1", open, after warming up the moves.
    ///
    /// Steps:
    /// - Under <c>PerformanceAssert.DoesNotAllocate</c>, 100 runs that press Down or Up in turn and pump 16 ms.
    ///
    /// Expected:
    /// - The runs allocate nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_MovesInTheOpenTree_AllocateNothing()
    {
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Left(box = One(Signal.Create("a1"))), Options(Light));
        _ = app.PumpAndSettle();
        _ = app.Focus(new Element(app.Tree, box.Node));
        _ = app.Keyboard.Press(Key.F4);
        _ = app.PumpAndSettle();
        for (int i = 0; i < 4; i++)
        {
            _ = app.Keyboard.Press(i % 2 == 0 ? Key.Down : Key.Up);
            app.Pump(TimeSpan.FromMilliseconds(16));
        }

        _ = PerformanceAssert.DoesNotAllocate(
            100,
            static _ => { },
            i =>
            {
                _ = app.Keyboard.Press(i % 2 == 0 ? Key.Down : Key.Up);
                app.Pump(TimeSpan.FromMilliseconds(16));
            }
        );
    }

    /// <summary>
    /// The tree selects, closed and open, in the light, dark, and high-contrast themes, match their goldens: the boxes empty, with a
    /// value, with tags and "+N", and disabled, with the open tree of a select of one that has a node that cannot be chosen; the open
    /// tree of a select of many with its checks; and the search that finds nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 560 by 360 drawn by WARP, in the variant's appearance, of the scene: "one", on the left a select of one with
    ///   no value, one of many with 2026, Letters, and Pictures checked and at most 2 tags, and a disabled one, and on the right one of
    ///   "Reports" with Archive not enabled; "many", a select of many with 2026 checked and Archive not enabled; "none", a select of
    ///   one with a search.
    ///
    /// Steps:
    /// - "one": focus the right select and press F4. "many": focus the select's field, press Down, and press Right to open
    ///   Documents. "none": focus the field and type "zzz". Settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-tree-select-{scene}-{variant}.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="scene">The scene.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "one")]
    [InlineData(ThemeVariant.Dark, "one")]
    [InlineData(ThemeVariant.HighContrast, "one")]
    [InlineData(ThemeVariant.Light, "many")]
    [InlineData(ThemeVariant.Dark, "many")]
    [InlineData(ThemeVariant.HighContrast, "many")]
    [InlineData(ThemeVariant.Light, "none")]
    [InlineData(ThemeVariant.Dark, "none")]
    [InlineData(ThemeVariant.HighContrast, "none")]
    public async Task TreeSelects_EachVariant_MatchTheirGoldens(ThemeVariant variant, string scene)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        Node[] folders = [N("Documents", N("Reports", N("2026")), N("Letters")), N("Archive", N("Old")), N("Pictures")];
        var noArchive = new TreeSelectOptions<Node, string> { IsEnabled = static n => n.Key != "Archive" };
        Element target = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                scene switch
                {
                    "one" => Row(
                            Column(
                                    One(Signal.Create(string.Empty), folders),
                                    Many(
                                        Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "2026", "Letters", "Pictures" }),
                                        folders,
                                        new TreeSelectOptions<Node, string> { MaxTags = 2 }
                                    ),
                                    One(Signal.Create("Letters"), folders).Disabled(true)
                                )
                                .Gap(12),
                            target = One(Signal.Create("Reports"), folders, noArchive)
                        )
                        .Gap(16)
                        .Padding(16)
                        .AlignItems(AlignItems.FlexStart),
                    "many" => Left(target = Many(Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "2026" }), folders, noArchive))
                        .Padding(16),
                    _ => Left(target = One(Signal.Create("Reports"), folders, new TreeSelectOptions<Node, string> { Search = true })).Padding(16),
                },
            Options(os) with
            {
                SupportedLocales = [CldrLocales.En],
                Width = 560,
                Height = 360,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        if (scene == "one")
        {
            _ = app.Focus(new Element(app.Tree, target.Node));
            _ = app.Keyboard.Press(Key.F4);
        }
        else
        {
            _ = app.Focus(app.FindByRole(SemanticsRole.ComboBox)[^1]);
            if (scene == "many")
            {
                _ = app.Keyboard.Press(Key.Down);
                _ = app.PumpAndSettle();
                _ = app.Keyboard.Press(Key.Right);
            }
            else
            {
                _ = app.Keyboard.Type("zzz");
            }
        }

        _ = app.PumpAndSettle();

        string name = variant switch
        {
            ThemeVariant.Light => "light",
            ThemeVariant.Dark => "dark",
            _ => "high-contrast",
        };
        await app.MatchesGoldenAsync($"fluent-tree-select-{scene}-{name}.png");
    }

    private static Node N(string key, params Node[] kids) => new(key, kids);

    private static Element One(Signal<string> value, Node[]? roots = null, TreeSelectOptions<Node, string>? options = null) =>
        Fluent.TreeSelect(
            Signal.Create<IReadOnlyList<Node>>(roots ?? Data),
            static n => n.Key,
            static n => Signal.Create<IReadOnlyList<Node>>(n.Kids),
            static n => n.Kids.Length > 0,
            value,
            static n => n.Key,
            static look => Keyed(look.Item),
            options
        );

    private static Element Many(Signal<IReadOnlySet<string>> checks, TreeSelectOptions<Node, string>? options = null) => Many(checks, Data, options);

    private static Element Many(Signal<IReadOnlySet<string>> checks, Node[] roots, TreeSelectOptions<Node, string>? options) =>
        Fluent.TreeMultiSelect(
            Signal.Create<IReadOnlyList<Node>>(roots),
            static n => n.Key,
            static n => Signal.Create<IReadOnlyList<Node>>(n.Kids),
            static n => n.Kids.Length > 0,
            checks,
            static n => n.Key,
            static look => Keyed(look.Item),
            static n => Elements.Text(n.Key).TestId("tag-" + n.Key),
            options
        );

    // A row's content, keyed by its node's key.
    private static Element Keyed(IReadOnlySignal<Node> item) => Elements.Text(() => item.Get().Key).TestId("row-" + item.Get().Key);

    // A column whose children keep their own widths.
    private static Element Left(params Element[] children) => Column(children).AlignItems(AlignItems.FlexStart);

    private static void Open(HeadlessApp app)
    {
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.ComboBox)[0]);
        _ = app.Keyboard.Press(Key.F4);
        _ = app.PumpAndSettle();
    }

    // The surface of the open popup's list: the box inside the box that casts the ambient shadow.
    private static NodeHandle Surface(HeadlessApp app) => First(app, First(app, First(app, app.Popups[^1].Node)));

    // A row's ground from its content: the content's body, the line, and the ground (FluentTreeTests' RowOf).
    private static NodeHandle Ground(HeadlessApp app, string key) => Parent(app, Parent(app, Parent(app, app.Find("row-" + key).Node)));

    // The bar in its place after the ground's line.
    private static NodeHandle Bar(HeadlessApp app, NodeHandle ground) => First(app, app.Tree.Nodes.GetRef(First(app, ground)).NextSibling);

    // A tag's chip from its content: the chip's primary box and the chip.
    private static NodeHandle Chip(HeadlessApp app, string key) => Parent(app, Parent(app, app.Find("tag-" + key).Node));

    private static string[] Tags(HeadlessApp app) => [.. Keys.Where(k => app.FindAll("tag-" + k).Count > 0)];

    // Whether a node holds an icon: a text drawn in Fluent's icon font.
    private static bool HasIcon(HeadlessApp app, NodeHandle node) => !First(app, node).IsNone;

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeHandle Last(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).LastChild;

    private static NodeHandle Parent(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Parent;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    private sealed record Node(string Key, Node[] Kids);
}
