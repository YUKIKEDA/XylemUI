using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent transfer of row B2b (design §13.1, "選ぶ組の残り", "Transfer の見た目", and the owner's decisions in Issue #1595's comment
// 7976315851): the frames, the headers, the buttons, the one-way rows, the empty lists, the contrast of the texts, and the goldens.
// The texts in English and Japanese are tested in XylemUI.Desktop.Tests' FluentTransferTextTests, whose app has Japanese. A
// transfer of 520 by 240 is at the window's top left; its items are "Apple", "Banana", "Cherry", and "Date", and "Cherry" cannot be
// chosen.
public sealed class FluentTransferTests
{
    private static readonly string[] Fruits = ["Apple", "Banana", "Cherry", "Date"];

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
    /// Each list is a frame of 1 in colorNeutralStroke1 with the corners 4 over colorNeutralBackground1; its header is 40 high with a
    /// line of 1 in colorNeutralStroke2 under it, the check box's box 12 inside the frame, and the title at its end; the search field
    /// has 12 around it; the lists share the width in halves; the two move buttons are 24 by 24, 4 apart, 8 from the lists, centered
    /// on them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped light app of a transfer of two ways with the search, the titles "Available" and "Chosen", and Date chosen.
    ///
    /// Steps:
    /// - Settle; read the frames', the headers', the check boxes', the search fields', the titles', and the buttons' boxes and looks.
    ///
    /// Expected:
    /// - The values above; each title's right edge 12 inside its frame; the left box 12 inside; the left search field 12 inside its
    ///   frame and 12 under the header; the buttons' middle at the lists' middle, and the lists equally wide.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frames_Headers_AndButtons_AreTheDesigns()
    {
        Element source = default;
        Element target = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Make(
                    ["Date"],
                    new TransferOptions<string>
                    {
                        Search = true,
                        SourceTitle = source = Elements.Text("Available"),
                        TargetTitle = target = Elements.Text("Chosen"),
                    }
                ),
            Options(Light) with
            {
                Width = 600,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        (NodeHandle Frame, NodeHandle Header) left = FrameOf(app, 0);
        (NodeHandle Frame, NodeHandle Header) right = FrameOf(app, 1);
        NodeVisual frame = VisualOf(app, left.Frame);
        NodeVisual header = VisualOf(app, left.Header);
        Rect l = Box(app, left.Frame);
        Rect r = Box(app, right.Frame);
        Rect h = Box(app, left.Header);
        Element[] buttons = Buttons(app);
        Rect toRight = Box(app, buttons[0].Node);
        Rect toLeft = Box(app, buttons[1].Node);
        Rect box = Box(app, Descendants(app, left.Header).First(n => Box(app, n) is { Width: 16, Height: 16 }));
        Rect search = Box(app, app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(left.Header).NextSibling).FirstChild);

        Assert.Equal(((1f, 1f, 1f, 1f), (Paint?)c.ColorNeutralStroke1), (Four(app, left.Frame), frame.BorderPaint));
        Assert.Equal(((Paint?)c.ColorNeutralBackground1, new CornerRadii(4)), (frame.Background, frame.Radii));
        Assert.Equal((40f, (0f, 0f, 0f, 1f), (Paint?)c.ColorNeutralStroke2), (h.Height, Four(app, left.Header), header.BorderPaint));
        Assert.Equal((Right(l) - 1 - 12, Right(r) - 1 - 12), (Right(Box(app, source.Node)), Right(Box(app, target.Node))));
        Assert.Equal(l.Width, r.Width);
        Assert.Equal(l.X + 1 + 12, box.X);
        Assert.Equal((l.X + 1 + 12, Bottom(h) + 12, l.Width - 2 - 24), (search.X, search.Y, search.Width));
        Assert.Equal((24f, 24f, 24f, 24f), (toRight.Width, toRight.Height, toLeft.Width, toLeft.Height));
        Assert.Equal(4f, toLeft.Y - Bottom(toRight));
        Assert.Equal((8f, 8f), (toRight.X - Right(l), r.X - Right(toRight)));
        Assert.Equal(l.Y + (l.Height / 2), toRight.Y + ((Bottom(toLeft) - toRight.Y) / 2), 0.5f);
    }

    /// <summary>
    /// A list's header stays 40 high and its search field keeps its height while the list holds more rows than fit: neither shrinks
    /// to make room for the rows, which scroll instead.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped light app of a transfer of two ways with the search and the titles "Available" and "Chosen", of 100 items, one
    ///   of them chosen: the left list holds 99 rows, more than fit in 240, and the right list one.
    ///
    /// Steps:
    /// - Settle; read both headers' and both search fields' boxes.
    ///
    /// Expected:
    /// - Both headers 40 high; the two search fields equally high, each 12 under its header.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ManyRows_HeaderAndSearch_KeepTheirHeights()
    {
        string[] items = [.. Enumerable.Range(0, 100).Select(static i => "Item " + i)];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent
                    .Transfer(
                        Signal.Create<IReadOnlyList<string>>(items),
                        s => s,
                        Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Item 0" }),
                        s => s,
                        look => Elements.Text(() => look.Item.Get()),
                        new TransferOptions<string>
                        {
                            Search = true,
                            SourceTitle = Elements.Text("Available"),
                            TargetTitle = Elements.Text("Chosen"),
                        }
                    )
                    .Width(520)
                    .Height(240),
            Options(Light) with
            {
                Width = 600,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        (NodeHandle Frame, NodeHandle Header) left = FrameOf(app, 0);
        (NodeHandle Frame, NodeHandle Header) right = FrameOf(app, 1);
        Rect leftHeader = Box(app, left.Header);
        Rect rightHeader = Box(app, right.Header);
        Rect leftSearch = Box(app, app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(left.Header).NextSibling).FirstChild);
        Rect rightSearch = Box(app, app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(right.Header).NextSibling).FirstChild);

        Assert.Equal((40f, 40f), (leftHeader.Height, rightHeader.Height));
        Assert.Equal(rightSearch.Height, leftSearch.Height);
        Assert.Equal((Bottom(leftHeader) + 12, Bottom(rightHeader) + 12), (leftSearch.Y, rightSearch.Y));
    }

    /// <summary>
    /// A list that shows no item shows "No items" in colorNeutralForeground3 in its middle, and not while it shows one; a search
    /// that matches none empties the list. The Japanese text is tested in XylemUI.Desktop.Tests, whose app has Japanese.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped light app of a transfer of two ways with the search and nothing chosen.
    ///
    /// Steps:
    /// - Read the texts of the empty-list places of both lists; type "zz" into the left search field; read the left one again.
    ///
    /// Expected:
    /// - Left none, right the text; then the left the text too, in colorNeutralForeground3, its middle at the list's middle.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EmptyList_ShowsItsText_AlsoAfterASearchThatMatchesNone()
    {
        const string text = "No items";
        await using HeadlessApp app = await StartAsync(Light, [], new TransferOptions<string> { Search = true });
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        string before = EmptyText(app, 0).Text;
        string right = EmptyText(app, 1).Text;
        Element field = app.FindByRole(SemanticsRole.SearchBox)[0];
        _ = app.Focus(field);
        app.Keyboard.Type("zz");
        _ = app.PumpAndSettle();
        (string after, NodeHandle node) = EmptyText(app, 0);
        Rect list = Box(app, app.FindByRole(SemanticsRole.ListBox)[0].Node);
        Rect place = Box(app, node);

        Assert.Equal((string.Empty, text, text), (before, right, after));
        Assert.Equal(c.ColorNeutralForeground3, Foreground(app, node));
        Assert.Equal(list.Y + (list.Height / 2), place.Y + (place.Height / 2), 1f);
    }

    /// <summary>
    /// A one-way target list has no check box: its header shows the count and the title, and each row its content and a transparent
    /// remove button of 24 at its end, with no selected look after a click.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped light app of a one-way transfer with the target title "Chosen" and Banana and Date chosen.
    ///
    /// Steps:
    /// - Settle; read the right header's texts, the check boxes, and the remove buttons; click Banana's row and settle.
    ///
    /// Expected:
    /// - "2 items" then "Chosen"; one check box (the left one); two remove buttons, 24 by 24, at the rows' end, the ground of their
    ///   rows still transparent after the click; 8 between a row's content and its button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OneWayTarget_ShowsTheCount_AndRowsWithARemoveButton()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Make(["Banana", "Date"], new TransferOptions<string> { OneWay = true, TargetTitle = Elements.Text("Chosen") }),
            Options(Light) with
            {
                Width = 600,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        string[] header = Texts(app, FrameOf(app, 1).Header);
        int boxes = app.FindByRole(SemanticsRole.CheckBox).Count;
        Element[] removes = Buttons(app)[1..];
        Rect list = Box(app, app.FindByRole(SemanticsRole.ListBox)[1].Node);
        Rect first = Box(app, removes[0].Node);
        Rect content = Box(app, app.Tree.Nodes.GetRef(Parent(app, removes[0].Node)).FirstChild);
        app.Pointer.Click(new Element(app.Tree, TextNode(app, "Banana")));
        _ = app.PumpAndSettle();
        NodeHandle ground = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(TextNode(app, "Banana")).Parent).Parent;

        Assert.Equal(["2 items", "Chosen"], header);
        Assert.Equal(1, boxes);
        Assert.Equal(2, removes.Length);
        Assert.Equal((24f, 24f), (first.Width, first.Height));
        Assert.InRange(Right(list) - Right(first), 4f, 32f);
        Assert.Equal(8f, first.X - Right(content), 0.01f);
        Assert.Null(VisualOf(app, ground).Background);
    }

    /// <summary>
    /// The texts of the transfer keep a contrast of at least 4.5 against their frame in light, dark, and the black high-contrast
    /// theme: the count and the empty list's text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in the variant of a transfer of two ways with nothing chosen.
    ///
    /// Steps:
    /// - Settle; read the frame's background and the foregrounds of the count and the empty list's text.
    ///
    /// Expected:
    /// - Each contrast at least 4.5.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Texts_KeepTheirContrast_InEachVariant(ThemeVariant variant)
    {
        await using HeadlessApp app = await StartAsync(Appearance(variant), []);
        NodeVisual frame = VisualOf(app, FrameOf(app, 0).Frame);
        Color ground = Assert.IsType<Color>(frame.Background!.Value.Color);
        Color count = Foreground(app, TextNode(app, "4 items"));
        Color empty = Foreground(app, EmptyText(app, 1).Node);

        Assert.True(FluentButtonContrastTests.Contrast(count, ground) >= 4.5, $"count {count} on {ground}");
        Assert.True(FluentButtonContrastTests.Contrast(empty, ground) >= 4.5, $"empty {empty} on {ground}");
    }

    /// <summary>
    /// In the black high-contrast theme, the frame takes the system's text color and the window's color, as the theme's
    /// colorNeutralStroke1 and colorNeutralBackground1 are there; a move button that cannot be pressed is disabled.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped high-contrast app of a transfer of two ways with nothing chosen.
    ///
    /// Steps:
    /// - Settle; read the frame's paints and the buttons' states.
    ///
    /// Expected:
    /// - The frame's border and background are the theme's colorNeutralStroke1 and colorNeutralBackground1 there; both buttons
    ///   disabled; after checking Apple, the button that moves right is enabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HighContrast_FrameTakesTheSystemColors_ButtonsFollowTheChecks()
    {
        await using HeadlessApp app = await StartAsync(Appearance(ThemeVariant.HighContrast), []);
        FluentColors c = FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, Black).Colors;
        NodeVisual frame = VisualOf(app, FrameOf(app, 0).Frame);
        Element[] buttons = Buttons(app);
        bool[] before = [.. buttons.Select(b => app.AccessibilityOf(b).IsDisabled)];
        Check(app, "Apple");
        bool[] after = [.. buttons.Select(b => app.AccessibilityOf(b).IsDisabled)];

        Assert.Equal(((Paint?)c.ColorNeutralStroke1, (Paint?)c.ColorNeutralBackground1), (frame.BorderPaint, frame.Background));
        Assert.Equal([true, true], before);
        Assert.Equal([false, true], after);
    }

    /// <summary>
    /// In a narrow place the lists stay side by side and share the width in halves, whatever their contents; each frame clips what
    /// does not fit (the ellipsis comes with row T17's text trimming).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped light app of a transfer of 240 by 240 of two ways with the titles "Fruits that can be chosen" and "Chosen" and
    ///   Date chosen.
    ///
    /// Steps:
    /// - Settle; read the frames' boxes and overflows and the buttons' boxes.
    ///
    /// Expected:
    /// - Both frames equally wide, side by side, the right one ending at 240; both clip on both axes.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Narrow_ListsKeepTheirHalves_AndClipWhatDoesNotFit()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Make(
                        ["Date"],
                        new TransferOptions<string>
                        {
                            SourceTitle = Elements.Text("Fruits that can be chosen"),
                            TargetTitle = Elements.Text("Chosen"),
                        }
                    )
                    .Width(240),
            Options(Light) with
            {
                Width = 600,
                Height = 300,
            }
        );
        _ = app.PumpAndSettle();
        NodeHandle left = FrameOf(app, 0).Frame;
        NodeHandle right = FrameOf(app, 1).Frame;
        Rect l = Box(app, left);
        Rect r = Box(app, right);
        Rect button = Box(app, Buttons(app)[0].Node);
        LayoutStyle style = app.Tree.Nodes.GetRef(left).Layout.Style;
        LayoutStyle other = app.Tree.Nodes.GetRef(right).Layout.Style;

        Assert.Equal(l.Width, r.Width, 0.01f);
        Assert.True(Right(l) <= button.X && Right(button) <= r.X, $"{l} {button} {r}");
        Assert.Equal(240f, Right(r), 0.01f);
        Assert.Equal(
            (Overflow.Clip, Overflow.Clip, Overflow.Clip, Overflow.Clip),
            (style.OverflowX, style.OverflowY, other.OverflowX, other.OverflowY)
        );
    }

    /// <summary>
    /// The count is the label of the check box of all, so that a click on it checks every item that can be chosen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped light app of a transfer of two ways with nothing chosen.
    ///
    /// Steps:
    /// - Click the text "4 items"; settle; read the left header's texts.
    ///
    /// Expected:
    /// - "3/4 items": Apple, Banana, and Date checked, Cherry not, as it cannot be chosen.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClickOnTheCount_ChecksAll()
    {
        await using HeadlessApp app = await StartAsync(Light, []);
        app.Pointer.Click(new Element(app.Tree, TextNode(app, "4 items")));
        _ = app.PumpAndSettle();

        Assert.Equal(["3/4 items"], Texts(app, FrameOf(app, 0).Header));
    }

    /// <summary>
    /// A panel and buttons the app passes are used instead of the theme's: the panel has no frame and no room around the search
    /// field, and the buttons are in the app's row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped light app of a transfer of two ways with the search, a Panel of the header, the search field, and the list in a
    ///   column, and Buttons of the two buttons in a row.
    ///
    /// Steps:
    /// - Settle; read the list's panel's border, the left search field's box, and the buttons' boxes.
    ///
    /// Expected:
    /// - No border; the search field at the panel's left edge; the button that moves right on the left of the other, at the same
    ///   height.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HooksTheAppPasses_AreUsedInsteadOfTheThemes()
    {
        await using HeadlessApp app = await StartAsync(
            Light,
            [],
            new TransferOptions<string>
            {
                Search = true,
                Panel = look => Column(look.Header, look.Search, look.List.FlexGrow(1)).FlexGrow(1),
                Buttons = look => Row(look.ToTarget, look.ToSource),
            }
        );
        NodeHandle panel = Parent(app, app.FindByRole(SemanticsRole.ListBox)[0].Node);
        Rect search = Box(app, app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(panel).FirstChild).NextSibling);
        Element[] buttons = Buttons(app);
        Rect toRight = Box(app, buttons.Single(b => app.AccessibilityOf(b).Name == "Move selected right").Node);
        Rect toLeft = Box(app, buttons.Single(b => app.AccessibilityOf(b).Name == "Move selected left").Node);

        Assert.Equal((0f, 0f, 0f, 0f), Four(app, panel));
        Assert.Equal(Box(app, panel).X, search.X);
        Assert.True(Right(toRight) <= toLeft.X, $"{toRight} {toLeft}");
        Assert.Equal(toRight.Y, toLeft.Y);
    }

    /// <summary>
    /// The transfers in each variant match their goldens: one of two ways with the titles, the search, Apple checked, Cherry
    /// disabled, and Banana and Date chosen; and a one-way one with Banana and Date chosen, whose list of the source shows the empty
    /// list after a search for "zz". No count is 1: this app has no locale, so its plural is the root's "other".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 560 by 520 with WARP in light, dark, and the black high-contrast theme.
    ///
    /// Steps:
    /// - Check Apple; type "zz" into the second transfer's search field; settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches the golden.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-transfer-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-transfer-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-transfer-high-contrast.png")]
    public async Task Transfers_EachVariant_MatchTheirGoldens(ThemeVariant variant, string golden)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Make(
                            ["Banana", "Date"],
                            new TransferOptions<string>
                            {
                                Search = true,
                                SourceTitle = Elements.Text("Available"),
                                TargetTitle = Elements.Text("Chosen"),
                            }
                        ),
                        Make(
                            ["Banana", "Date"],
                            new TransferOptions<string>
                            {
                                OneWay = true,
                                Search = true,
                                TargetTitle = Elements.Text("Chosen"),
                            }
                        )
                    )
                    .Gap(8)
                    .Padding(4),
            Options(Appearance(variant)) with
            {
                Width = 560,
                Height = 520,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Check(app, "Apple");
        Element field = app.FindByRole(SemanticsRole.SearchBox)[2];
        _ = app.Focus(field);
        app.Keyboard.Type("zz");
        _ = app.Focus(new Element(app.Tree, TextNode(app, "Apple")));
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static Element Make(string[] chosen, TransferOptions<string>? options = null) =>
        Fluent
            .Transfer(
                Signal.Create<IReadOnlyList<string>>(Fruits),
                s => s,
                Signal.Create<IReadOnlySet<string>>(new HashSet<string>(chosen)),
                s => s,
                look => Elements.Text(() => look.Item.Get()),
                (options ?? new TransferOptions<string>()) with
                {
                    IsEnabled = s => s != "Cherry",
                }
            )
            .Width(520)
            .Height(240);

    // A transfer of Make, settled.
    private static async Task<HeadlessApp> StartAsync(SystemAppearance appearance, string[] chosen, TransferOptions<string>? options = null)
    {
        HeadlessApp app = await HeadlessApp.StartAsync(() => Make(chosen, options), Options(appearance) with { Width = 600, Height = 300 });
        _ = app.PumpAndSettle();
        return app;
    }

    private static SystemAppearance Appearance(ThemeVariant variant) =>
        variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };

    // Checks a row of the left list: a click on its text, then a settle.
    private static void Check(HeadlessApp app, string item)
    {
        app.Pointer.Click(new Element(app.Tree, TextNode(app, item)));
        _ = app.PumpAndSettle();
    }

    // The buttons in the order of the tree: the move buttons, then the remove buttons of a one-way target list.
    private static Element[] Buttons(HeadlessApp app) =>
        [.. app.FindByRole(SemanticsRole.Button).Where(b => MathF.Abs(Box(app, b.Node).Width - 24) < 0.01f)];

    // The frame of a list and its header: the list's body is its parent, the frame the body's parent, the header the frame's first.
    private static (NodeHandle Frame, NodeHandle Header) FrameOf(HeadlessApp app, int index)
    {
        NodeHandle body = Parent(app, app.FindByRole(SemanticsRole.ListBox)[index].Node);
        NodeHandle frame = Parent(app, body);
        return (frame, app.Tree.Nodes.GetRef(frame).FirstChild);
    }

    // The text of a list's empty place, the second child of its body, and the node of the text; "" while it shows none.
    private static (string Text, NodeHandle Node) EmptyText(HeadlessApp app, int index)
    {
        NodeHandle body = Parent(app, app.FindByRole(SemanticsRole.ListBox)[index].Node);
        NodeHandle place = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(body).FirstChild).NextSibling;
        NodeHandle node = Descendants(app, place).FirstOrDefault(n => app.Tree.Nodes.GetRef(n).Text is not null);
        return node.IsNone ? (string.Empty, node) : (app.Tree.Nodes.GetRef(node).Text!.Text.ToString(), node);
    }

    private static string[] Texts(HeadlessApp app, NodeHandle node) =>
        [.. Descendants(app, node).Where(n => app.Tree.Nodes.GetRef(n).Text is not null).Select(n => app.Tree.Nodes.GetRef(n).Text!.Text.ToString())];

    // The text node of the transfer with the text.
    private static NodeHandle TextNode(HeadlessApp app, string text) =>
        Descendants(app, app.RootNode).First(n => app.Tree.Nodes.GetRef(n).Text is { } t && t.Text.ToString() == text);

    private static IEnumerable<NodeHandle> Descendants(HeadlessApp app, NodeHandle node)
    {
        for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            yield return child;
            foreach (NodeHandle below in Descendants(app, child))
            {
                yield return below;
            }
        }
    }

    // The color a text node is drawn in: its own foreground, or its nearest ancestor's.
    private static Color Foreground(HeadlessApp app, NodeHandle node)
    {
        for (NodeHandle at = node; !at.IsNone; at = Parent(app, at))
        {
            if (app.Tree.Nodes.GetRef(at).Visual?.Foreground is { } color)
            {
                return color;
            }
        }

        throw new InvalidOperationException("No foreground.");
    }

    private static NodeHandle Parent(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Parent;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    private static (float Left, float Top, float Right, float Bottom) Four(HeadlessApp app, NodeHandle node)
    {
        Edges edges = app.Tree.Nodes.GetRef(node).Layout.Border;
        return (edges.Left, edges.Top, edges.Right, edges.Bottom);
    }

    private static float Right(Rect rect) => rect.X + rect.Width;

    private static float Bottom(Rect rect) => rect.Y + rect.Height;

    private static Rect Box(HeadlessApp app, NodeHandle node) => app.Frames.WindowBox(node);
}
