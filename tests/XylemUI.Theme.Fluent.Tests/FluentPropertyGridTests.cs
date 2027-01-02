using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent property grid of row B4's 13f (design §13.1, "PropertyGrid の値", and the owner's decision in Issue #1095's comment
// 7983177074): each item's row a settings row, the categories' headers the list's, the reset button, the search field, the text
// shown while nothing matches, the high-contrast system colors, and the goldens. A grid of 640 by 560 is at the window's top left,
// of the items "Title" and "Font size" in "Appearance" and "Encoding" in "Files", each a text field with the test ID of its name;
// "Title" has a reset and is not at its default, so its reset button shows.
public sealed class FluentPropertyGridTests
{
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
    /// An item's row is a settings row that is not a button: a padding of 16, at least 68 high, a border of 1, the corners 4, the
    /// card's fill and border, the name in Body1 and colorNeutralForeground1, the description in Caption1 and
    /// colorNeutralForeground2; the rows are 4 apart.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of the grid.
    ///
    /// Steps:
    /// - Settle; read the rows of "Title" and "Font size", and "Title"'s name and description.
    ///
    /// Expected:
    /// - Each row at least 68 high, with the corners 4, a border of 1 in colorNeutralStroke2 on colorNeutralCardBackground, no
    ///   hover or press of its own; the editor's end 17 in from the row's; "Font size"'s row 4 below "Title"'s; the name 14 in
    ///   colorNeutralForeground1, the description 12 in colorNeutralForeground2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_IsASettingsRow_FourApart()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Grid(), Options(Light) with { Width = 680, Height = 600 });
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        NodeHandle title = RowOf(app, "Title", c.ColorNeutralCardBackground);
        NodeHandle size = RowOf(app, "Font size", c.ColorNeutralCardBackground);
        Rect titleBox = BoxOf(app, title);
        Rect editor = BoxOf(app, app.Find("Title").Node);

        foreach (NodeHandle row in new[] { title, size })
        {
            NodeVisual visual = Visual(app, row);
            Assert.True(BoxOf(app, row).Height >= 68);
            Assert.Equal(new CornerRadii(4), visual.Radii);
            Assert.Equal(((Paint?)c.ColorNeutralCardBackground, (Paint?)c.ColorNeutralStroke2), (visual.Background, visual.BorderPaint));
            Assert.Equal(1f, app.Tree.Nodes.GetRef(row).Layout.Border.Left);
            Assert.Null(visual.States?.Hovered);
            Assert.Null(visual.States?.Pressed);
        }

        Assert.Equal(titleBox.X + titleBox.Width - 17, editor.X + editor.Width, 0.5f);
        Assert.Equal(titleBox.Y + titleBox.Height + 4, BoxOf(app, size).Y, 0.5f);

        // The colors are on the boxes, which pass them to the text: the name takes the row's, the description its box's.
        NodeHandle descriptionText = Text(app, "The text in the window's title bar");
        Assert.Equal(14f, app.Tree.TextStyleOf(Text(app, "Title")).Size);
        Assert.Equal((Color?)c.ColorNeutralForeground1, Visual(app, title).Foreground);
        Assert.Equal(12f, app.Tree.TextStyleOf(descriptionText).Size);
        Assert.Equal((Color?)c.ColorNeutralForeground2, Visual(app, app.Tree.Nodes.GetRef(descriptionText).Parent).Foreground);
    }

    /// <summary>
    /// The reset button is a subtle, small button of the icon alone 4 after the name: 24 square, ArrowReset20Regular at 20 in
    /// its middle, on colorSubtleBackground, with Fluent's focus ring, named "Reset to default".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the rows.
    ///
    /// Steps:
    /// - Settle; read "Title"'s name and reset button and the icon in the button.
    ///
    /// Expected:
    /// - The button 24 by 24 4 after the name's end, centered on the name's line; the icon ArrowReset20Regular at 20; the button's
    ///   ground colorSubtleBackground, a focus-visible inner ring; its name "Reset to default".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ResetButton_IsASubtleSmallIconButton_AfterTheName()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Grid(), Options(Light) with { Width = 680, Height = 600 });
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element button = Assert.Single(app.FindByRole(SemanticsRole.Button, "Reset to default"));
        Rect box = BoxOf(app, button.Node);
        Rect name = BoxOf(app, Text(app, "Title"));
        NodeHandle icon = Icon(app, button.Node);
        NodeVisual visual = Visual(app, button.Node);

        Assert.Equal((24f, 24f), (box.Width, box.Height));
        Assert.Equal(name.X + name.Width + 4, box.X, 0.5f);
        Assert.Equal(name.Y + (name.Height / 2), box.Y + (box.Height / 2), 0.5f);
        Assert.Equal(char.ConvertFromUtf32(FluentIcons.ArrowReset20Regular.CodePoint), app.Tree.Nodes.GetRef(icon).Text!.Text.ToString());
        Assert.Equal(20f, app.Tree.TextStyleOf(icon).Size);
        Assert.Equal((Paint?)c.ColorSubtleBackground, visual.Background);
        Assert.NotNull(visual.States!.Focus!.FocusVisible!.Value.InnerRing);
    }

    /// <summary>
    /// A name too long for its row wraps, as a settings row's header does, and covers neither the reset button nor the editor: the
    /// button stays whole, 4 after the name's text box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid with one item, whose long name is many words and which has a Reset and a text field.
    ///
    /// Steps:
    /// - Settle; read the name's text box, the reset button's box, and the editor's box.
    ///
    /// Expected:
    /// - The name on more than one line (over 30 high, Body1's line being 20); the button 24 by 24, 4 after the name's text box,
    ///   ending before the editor starts.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LongName_Wraps_BeforeTheResetButtonAndTheEditor()
    {
        const string Long = "The name of a setting that is far too long to fit on one line before the button and the editor";
        Signal<string> value = Signal.Create("Draft");
        PropertyItem[] items = [new(Long, "Appearance", () => Fluent.TextField(value).TestId("Editor")) { Reset = () => value.Set("Untitled") }];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.PropertyGrid(Signal.Create<IReadOnlyList<PropertyItem>>(items), item => item.Name).Width(640).Height(560),
            Options(Light) with
            {
                Width = 680,
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        NodeHandle text = Text(app, Long);
        Rect name = BoxOf(app, text);
        Rect button = BoxOf(app, Assert.Single(app.FindByRole(SemanticsRole.Button, "Reset to default")).Node);
        Rect editor = BoxOf(app, app.Find("Editor").Node);

        // Body1's line is 20 high: two lines or more are over 30.
        Assert.True(name.Height > 30, $"{name}");
        Assert.Equal((24f, 24f), (button.Width, button.Height));
        Assert.Equal(name.X + name.Width + 4, button.X, 0.5f);
        Assert.True(button.X + button.Width <= editor.X, $"{button} {editor}");
    }

    /// <summary>
    /// A number box, whose field has a message for the numbers it cannot read, keeps no line for it while it shows none: its row is
    /// as tall as a text field's, and its name and reset button are on the editor's middle (Issue #2410). Both editors take the
    /// row's least content width of 120, wider than their texts (Issue #2414).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of "Width", a number box with a Reset, and "Name", a text field with a Reset, in one category.
    ///
    /// Steps:
    /// - Settle; read both rows, Width's name, and both editors.
    ///
    /// Expected:
    /// - The rows equally tall; the name's middle at the number box's middle; both editors 120 wide.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NumberBox_NoMessageShown_RowAsTallAsATextFields_Both120Wide()
    {
        Signal<double?> width = Signal.Create<double?>(120);
        Signal<string> name = Signal.Create("Rectangle 1");
        PropertyItem[] items =
        [
            new("Width", "Layout", () => Fluent.NumberBox(width).TestId("Width")) { Reset = () => width.Set(100) },
            new("Name", "Layout", () => Fluent.TextField(name).TestId("Name")) { Reset = () => name.Set("Rectangle") },
        ];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.PropertyGrid(Signal.Create<IReadOnlyList<PropertyItem>>(items), item => item.Name).Width(640).Height(560),
            Options(Light) with
            {
                Width = 680,
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Rect numbers = BoxOf(app, RowOf(app, "Width", c.ColorNeutralCardBackground));
        Rect text = BoxOf(app, RowOf(app, "Name", c.ColorNeutralCardBackground));
        Rect label = BoxOf(app, Text(app, "Width"));
        Rect editor = BoxOf(app, app.Find("Width").Node);

        Rect field = BoxOf(app, app.Find("Name").Node);

        Assert.Equal(text.Height, numbers.Height, 0.5f);
        Assert.Equal(editor.Y + (editor.Height / 2), label.Y + (label.Height / 2), 0.5f);
        Assert.Equal((120f, 120f), (editor.Width, field.Width));
    }

    /// <summary>
    /// A row narrower than 476 wraps its editor below its name and description, as a settings row does: 8 below the text, at the
    /// row's content start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of the rows' test, 440 wide.
    ///
    /// Steps:
    /// - Settle; read the row "Title", its description, and its editor.
    ///
    /// Expected:
    /// - The editor 17 from the row's start (the padding 16 and the border 1), its top 8 below the description's bottom.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NarrowRow_WrapsTheEditorBelowTheText()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Grid(width: 440), Options(Light) with { Width = 680, Height = 600 });
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Rect row = BoxOf(app, RowOf(app, "Title", c.ColorNeutralCardBackground));
        Rect description = BoxOf(app, Text(app, "The text in the window's title bar"));
        Rect editor = BoxOf(app, app.Find("Title").Node);

        Assert.Equal(row.X + 17, editor.X, 0.5f);
        Assert.Equal(description.Y + description.Height + 8, editor.Y, 0.5f);
    }

    /// <summary>
    /// By default the list takes Fluent's scroll bars: the track and the thumb of its vertical bar are drawn by the theme.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid of the rows' test, 200 high, so that its list scrolls; no options.
    ///
    /// Steps:
    /// - Settle; read the nodes under the list's vertical scroll bar.
    ///
    /// Expected:
    /// - At least two of them (the track and the thumb) have a draw function, which the Primitives' plain boxes do not have.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrollBars_ByDefault_AreFluents()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Grid(height: 200), Options(Light) with { Width = 680, Height = 600 });
        _ = app.PumpAndSettle();
        NodeHandle bar = app.FindByRole(SemanticsRole.ScrollBar)
            .Single(e => app.Frames.WindowBox(e.Node).Height > app.Frames.WindowBox(e.Node).Width)
            .Node;
        int drawn = 0;
        Count(app.Tree.Nodes.GetRef(bar).FirstChild);

        Assert.True(drawn >= 2, $"{drawn}");

        void Count(NodeHandle node)
        {
            for (NodeHandle at = node; !at.IsNone; at = app.Tree.Nodes.GetRef(at).NextSibling)
            {
                if (app.Tree.Nodes.GetRef(at).Visual?.Draw is not null)
                {
                    drawn++;
                }

                Count(app.Tree.Nodes.GetRef(at).FirstChild);
            }
        }
    }

    /// <summary>
    /// A category's header is the settings page's section header: Body1Strong with no line or ground, 1 in from the start, 30 above
    /// and 6 under the text, then the 4 between rows; the first one's text is 30 under the search field's 12. The headers scroll
    /// away with their rows and do not stay at the list's start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the rows; then the grid 200 high.
    ///
    /// Steps:
    /// - Settle; read the header "Appearance", the search box, and the row "Title". In the short grid, scroll the list to 100;
    ///   read the header's box and the list's viewport.
    ///
    /// Expected:
    /// - The header is the text alone, 14 in the theme's Body1Strong in colorNeutralForeground1 with no ground; its start 1 after
    ///   the row's, its top 42 below the search box's bottom; the row's top 10 below the text's bottom. In the short grid, the
    ///   header is gone or wholly above the viewport's top.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Headers_AreTheSettingsPagesSectionHeaders_30AboveAndScrollingAway()
    {
        FluentTheme theme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        Rect text;
        Rect title;
        Rect search;
        Paint? ground;
        Color? color;
        bool alone;
        float size;
        await using (HeadlessApp app = await HeadlessApp.StartAsync(() => Grid(), Options(Light) with { Width = 680, Height = 600 }))
        {
            _ = app.PumpAndSettle();
            NodeHandle header = Text(app, "Appearance");
            (text, title, search) = (
                BoxOf(app, header),
                BoxOf(app, RowOf(app, "Title", theme.Colors.ColorNeutralCardBackground)),
                BoxOf(app, SearchField(app))
            );
            (ground, color, size) = (
                app.Tree.Nodes.GetRef(header).Visual?.Background,
                app.Tree.TextStyleOf(header).Color,
                app.Tree.TextStyleOf(header).Size
            );
            alone = app.Tree.Nodes.GetRef(header).FirstChild.IsNone;
            Assert.Equal(theme.Typography.Body1Strong.Weight, app.Tree.TextStyleOf(header).Font.Weight);
        }

        await using HeadlessApp low = await HeadlessApp.StartAsync(() => Grid(height: 200), Options(Light) with { Width = 680, Height = 600 });
        _ = low.PumpAndSettle();
        NodeHandle scrolled = Text(low, "Appearance");
        NodeHandle list = ScrollBoxOf(low, scrolled);
        low.Tree.ScrollStateOf(list)!.ScrollTo(new Vector2(0, 100));
        _ = low.PumpAndSettle();

        Assert.Equal(theme.Typography.Body1Strong.FontSize, size);
        Assert.Null(ground);
        Assert.Equal((Color?)theme.Colors.ColorNeutralForeground1, color);
        Assert.True(alone);
        Assert.Equal(title.X + 1, text.X, 0.5f);
        Assert.Equal(search.Y + search.Height + 12 + 30, text.Y, 0.5f);
        Assert.Equal(text.Y + text.Height + 6 + 4, title.Y, 0.5f);
        Assert.True(!low.Tree.Nodes.IsAlive(scrolled) || BoxOf(low, scrolled).Y + BoxOf(low, scrolled).Height <= BoxOf(low, list).Y + 0.5f);
    }

    /// <summary>
    /// The text shown while nothing matches is Body1 in colorNeutralForeground3 with a padding of 12; in high contrast, WindowText.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, light and then in the black high-contrast theme, with "zzz" typed into its search field.
    ///
    /// Steps:
    /// - Settle; read the text's box and style.
    ///
    /// Expected:
    /// - The text 12 in from its box on each side, 14 in colorNeutralForeground3; in high contrast WindowText.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoResults_IsBody1InForeground3()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Grid(), Options(Light) with { Width = 680, Height = 600 });
        _ = app.PumpAndSettle();
        _ = app.Focus(Assert.Single(app.FindByRole(SemanticsRole.SearchBox)));
        _ = app.Keyboard.Type("zzz");
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        NodeHandle text = Text(app, "No results found");
        NodeHandle box = app.Tree.Nodes.GetRef(text).Parent;
        Rect inner = BoxOf(app, text);
        Rect outer = BoxOf(app, box);

        Assert.Equal((outer.X + 12, outer.Y + 12), (inner.X, inner.Y));
        Assert.Equal((14f, (Color?)c.ColorNeutralForeground3), (app.Tree.TextStyleOf(text).Size, Visual(app, box).Foreground));
        app.SetSystemAppearance(new SystemAppearance(ColorScheme.Dark, true, null, Black));
        _ = app.PumpAndSettle();
        Assert.Equal((Color?)Black.WindowText, Visual(app, box).Foreground);
    }

    /// <summary>
    /// In high contrast a row takes the settings row's system colors: ButtonFace under ButtonText with a border of ButtonText.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid in the black high-contrast theme.
    ///
    /// Steps:
    /// - Settle; read "Title"'s row and name.
    ///
    /// Expected:
    /// - The row on ButtonFace with a border of ButtonText; the row's text ButtonText.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HighContrast_RowsTakeTheSettingsRowsColors()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Grid(),
            Options(new SystemAppearance(ColorScheme.Dark, true, null, Black)) with
            {
                Width = 680,
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        NodeVisual row = Visual(app, RowOf(app, "Title", Black.ButtonFace));

        Assert.Equal((Paint?)Black.ButtonText, row.BorderPaint);
        Assert.Equal((Color?)Black.ButtonText, row.Foreground);
    }

    /// <summary>
    /// The app's own looks win over the theme's: a row, a reset button, a header, a search field, a text for no match, and scroll
    /// bars the options give.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, light, whose options give a row, a reset button, a header, a search field, a text for no match, and scroll bars
    ///   always shown with a thumb, each noting it was called.
    ///
    /// Steps:
    /// - Settle.
    ///
    /// Expected:
    /// - Each of the six was called.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_TheAppsLooksWin()
    {
        var called = new List<string>();
        var options = new PropertyGridOptions
        {
            Row = parts =>
            {
                called.Add("row");
                return Column(Row(parts.Name, parts.Reset), parts.Description, parts.Editor);
            },
            ResetButton = button =>
            {
                called.Add("reset");
                return button;
            },
            CategoryHeader = category =>
            {
                called.Add("header");
                return Elements.Text(category);
            },
            SearchField = (text, named) =>
            {
                called.Add("search");
                return Primitive.SearchField(text, named);
            },
            NoResults = text =>
            {
                called.Add("notice");
                return Box(text);
            },
            ScrollBars = new ScrollBarOptions
            {
                Visibility = ScrollBarVisibility.Always,
                Thumb = _ =>
                {
                    called.Add("thumb");
                    return Box();
                },
            },
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Grid(options), Options(Light) with { Width = 680, Height = 600 });
        _ = app.PumpAndSettle();

        Assert.Equal(["header", "notice", "reset", "row", "search", "thumb"], called.Distinct().Order());
    }

    /// <summary>
    /// The grids in each variant match their goldens, the keyboard's focus on "Title"'s reset button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 680 by 600 with WARP in light, dark, and the black high-contrast theme.
    ///
    /// Steps:
    /// - Tab twice, past the search field to the reset button; settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches the golden.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-propertygrid-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-propertygrid-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-propertygrid-high-contrast.png")]
    public async Task PropertyGrids_EachVariant_MatchTheirGoldens(ThemeVariant variant, string golden)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Grid(),
            Options(Appearance(variant)) with
            {
                Width = 680,
                Height = 600,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static Element Grid(PropertyGridOptions? options = null, float height = 560, float width = 640)
    {
        Signal<string> title = Signal.Create("Draft");
        PropertyItem[] items =
        [
            new("Title", "Appearance", () => Fluent.TextField(title).TestId("Title"))
            {
                Description = "The text in the window's title bar",
                Reset = () => title.Set("Untitled"),
                IsDefault = Computed.Create(() => title.Get() == "Untitled"),
            },
            new("Font size", "Appearance", () => Fluent.TextField(Signal.Create("14")).TestId("Font size"))
            {
                Description = "The size of the text, in points",
            },
            new("Encoding", "Files", () => Fluent.TextField(Signal.Create("UTF-8")).TestId("Encoding")),
        ];
        return Fluent.PropertyGrid(Signal.Create<IReadOnlyList<PropertyItem>>(items), item => item.Name, options).Width(width).Height(height);
    }

    private static SystemAppearance Appearance(ThemeVariant variant) =>
        variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };

    // The row of an item: the nearest ancestor of its editor on the settings row's fill.
    private static NodeHandle RowOf(HeadlessApp app, string name, Color fill)
    {
        for (NodeHandle at = app.Find(name).Node; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            if (app.Tree.Nodes.GetRef(at).Visual?.Background == (Paint?)fill)
            {
                return at;
            }
        }

        throw new InvalidOperationException(name);
    }

    // The text leaf of the given text, in the tree's order.
    private static NodeHandle Text(HeadlessApp app, string text)
    {
        NodeHandle found = default;
        Walk(app.Tree.MainWindow.Root);
        return found.IsNone ? throw new InvalidOperationException(text) : found;

        void Walk(NodeHandle node)
        {
            for (NodeHandle at = node; !at.IsNone && found.IsNone; at = app.Tree.Nodes.GetRef(at).NextSibling)
            {
                if (app.Tree.Nodes.GetRef(at).Text is { } leaf && leaf.Text.ToString() == text)
                {
                    found = at;
                    return;
                }

                Walk(app.Tree.Nodes.GetRef(at).FirstChild);
            }
        }
    }

    // The icon in a button: its first text leaf.
    private static NodeHandle Icon(HeadlessApp app, NodeHandle button)
    {
        NodeHandle at = button;
        while (app.Tree.Nodes.GetRef(at).Text is null)
        {
            at = app.Tree.Nodes.GetRef(at).FirstChild;
        }

        return at;
    }

    // The search field the theme made: the grid's first child, the ancestor of the search box that is a child of the grid.
    private static NodeHandle SearchField(HeadlessApp app)
    {
        NodeHandle at = Assert.Single(app.FindByRole(SemanticsRole.SearchBox)).Node;
        NodeHandle list = app.Tree.Nodes.GetRef(Text(app, "Appearance")).Parent;
        while (!IsAncestorOf(app, app.Tree.Nodes.GetRef(at).Parent, list))
        {
            at = app.Tree.Nodes.GetRef(at).Parent;
        }

        return at;
    }

    // The nearest ancestor of a node that scrolls: the list's box.
    private static NodeHandle ScrollBoxOf(HeadlessApp app, NodeHandle node)
    {
        NodeHandle at = node;
        while (app.Tree.ScrollStateOf(at) is null)
        {
            at = app.Tree.Nodes.GetRef(at).Parent;
        }

        return at;
    }

    private static bool IsAncestorOf(HeadlessApp app, NodeHandle node, NodeHandle of)
    {
        for (NodeHandle at = of; !at.IsNone; at = app.Tree.Nodes.GetRef(at).Parent)
        {
            if (at == node)
            {
                return true;
            }
        }

        return false;
    }

    private static NodeVisual Visual(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    private static Rect BoxOf(HeadlessApp app, NodeHandle node) => app.Frames.WindowBox(node);
}
