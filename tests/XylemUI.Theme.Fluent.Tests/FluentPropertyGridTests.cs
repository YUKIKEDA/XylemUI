using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent property grid of row B4's 13f (design §13.1, "PropertyGrid の値", and the owner's decision in Issue #1095's comment
// 7983177074): each item's row a settings row, the categories' headers the list's, the reset button, the search field, the text
// shown while nothing matches, the high-contrast system colors, and the goldens. A grid of 480 by 560 is at the window's top left,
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
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Grid(), Options(Light) with { Width = 520, Height = 600 });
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
        TextStyle name = app.Tree.TextStyleOf(Text(app, "Title"));
        TextStyle description = app.Tree.TextStyleOf(Text(app, "The text in the window's title bar"));
        Assert.Equal((14f, c.ColorNeutralForeground1), (name.Size, name.Color));
        Assert.Equal((12f, c.ColorNeutralForeground2), (description.Size, description.Color));
    }

    /// <summary>
    /// The reset button is a subtle, small button of the icon alone right after the name: 24 square, ArrowReset20Regular at 20 in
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
    /// - The button 24 by 24 at the name's end, centered on the name's line; the icon ArrowReset20Regular at 20; the button's
    ///   ground colorSubtleBackground, a focus-visible inner ring; its name "Reset to default".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ResetButton_IsASubtleSmallIconButton_AfterTheName()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Grid(), Options(Light) with { Width = 520, Height = 600 });
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element button = Assert.Single(app.FindByRole(SemanticsRole.Button, "Reset to default"));
        Rect box = BoxOf(app, button.Node);
        Rect name = BoxOf(app, Text(app, "Title"));
        NodeHandle icon = Icon(app, button.Node);
        NodeVisual visual = Visual(app, button.Node);

        Assert.Equal((24f, 24f), (box.Width, box.Height));
        Assert.Equal(name.X + name.Width, box.X, 0.5f);
        Assert.Equal(name.Y + (name.Height / 2), box.Y + (box.Height / 2), 0.5f);
        Assert.Equal(char.ConvertFromUtf32(FluentIcons.ArrowReset20Regular.CodePoint), app.Tree.Nodes.GetRef(icon).Text!.Text.ToString());
        Assert.Equal(20f, app.Tree.TextStyleOf(icon).Size);
        Assert.Equal((Paint?)c.ColorSubtleBackground, visual.Background);
        Assert.NotNull(visual.States!.Focus!.FocusVisible!.Value.InnerRing);
    }

    /// <summary>
    /// A category's header is the list's group header, at least 44 high in Subtitle2; the search field is 12 above the list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test of the rows.
    ///
    /// Steps:
    /// - Settle; read the header "Appearance" and the search box.
    ///
    /// Expected:
    /// - The header's box at least 44 high, its text 16 in the theme's Subtitle2; the header's top 12 below the search box's bottom.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Headers_AreTheListsAndTheSearchFieldIs12Above()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Grid(), Options(Light) with { Width = 520, Height = 600 });
        _ = app.PumpAndSettle();
        FluentTheme theme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        NodeHandle text = Text(app, "Appearance");
        NodeHandle header = app.Tree.Nodes.GetRef(text).Parent;
        Rect search = BoxOf(app, Assert.Single(app.FindByRole(SemanticsRole.SearchBox)).Node);

        Assert.True(BoxOf(app, header).Height >= 44);
        Assert.Equal(theme.Typography.Subtitle2.FontSize, app.Tree.TextStyleOf(text).Size);
        Assert.Equal(search.Y + search.Height + 12, BoxOf(app, header).Y, 0.5f);
    }

    /// <summary>
    /// The text shown while nothing matches is Body1 in colorNeutralForeground3 with a padding of 12; in high contrast, WindowText.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid whose query is "zzz", light and then in the black high-contrast theme.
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
        var options = new PropertyGridOptions { Query = Signal.Create("zzz") };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Grid(options), Options(Light) with { Width = 520, Height = 600 });
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        NodeHandle text = Text(app, "No results found");
        NodeHandle box = app.Tree.Nodes.GetRef(text).Parent;
        Rect inner = BoxOf(app, text);
        Rect outer = BoxOf(app, box);

        Assert.Equal((outer.X + 12, outer.Y + 12), (inner.X, inner.Y));
        Assert.Equal((14f, c.ColorNeutralForeground3), (app.Tree.TextStyleOf(text).Size, app.Tree.TextStyleOf(text).Color));
        app.SetSystemAppearance(new SystemAppearance(ColorScheme.Dark, true, null, Black));
        _ = app.PumpAndSettle();
        Assert.Equal(Black.WindowText, app.Tree.TextStyleOf(text).Color);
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
    /// - The row on ButtonFace with a border of ButtonText; the name ButtonText.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HighContrast_RowsTakeTheSettingsRowsColors()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Grid(),
            Options(new SystemAppearance(ColorScheme.Dark, true, null, Black)) with
            {
                Width = 520,
                Height = 600,
            }
        );
        _ = app.PumpAndSettle();
        NodeVisual row = Visual(app, RowOf(app, "Title", Black.ButtonFace));

        Assert.Equal((Paint?)Black.ButtonText, row.BorderPaint);
        Assert.Equal(Black.ButtonText, app.Tree.TextStyleOf(Text(app, "Title")).Color);
    }

    /// <summary>
    /// The app's own looks win over the theme's: a row, a reset button, a header, and scroll bars the options give.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, light, whose options give a row, a reset button, a header, and scroll bars always shown with a thumb, each
    ///   noting it was called.
    ///
    /// Steps:
    /// - Settle.
    ///
    /// Expected:
    /// - Each of the four was called.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_TheAppsLooksWin()
    {
        var called = new HashSet<string>();
        var options = new PropertyGridOptions
        {
            Row = parts =>
            {
                _ = called.Add("row");
                return Column(Row(parts.Name, parts.Reset), parts.Description, parts.Editor);
            },
            ResetButton = button =>
            {
                _ = called.Add("reset");
                return button;
            },
            CategoryHeader = category =>
            {
                _ = called.Add("header");
                return Elements.Text(category);
            },
            ScrollBars = new ScrollBarOptions
            {
                Visibility = ScrollBarVisibility.Always,
                Thumb = _ =>
                {
                    _ = called.Add("thumb");
                    return Box();
                },
            },
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Grid(options), Options(Light) with { Width = 520, Height = 600 });
        _ = app.PumpAndSettle();

        Assert.Equal(["header", "reset", "row", "thumb"], called.Order());
    }

    /// <summary>
    /// The grids in each variant match their goldens, the keyboard's focus on "Title"'s reset button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 520 by 600 with WARP in light, dark, and the black high-contrast theme.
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
                Width = 520,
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

    private static Element Grid(PropertyGridOptions? options = null)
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
        return Fluent.PropertyGrid(Signal.Create<IReadOnlyList<PropertyItem>>(items), item => item.Name, options).Width(480).Height(560);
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
        NodeHandle found = NodeHandle.None;
        Walk(app.Tree.Root);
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

    private static NodeVisual Visual(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    private static Rect BoxOf(HeadlessApp app, NodeHandle node) => app.Frames.WindowBox(node);
}
