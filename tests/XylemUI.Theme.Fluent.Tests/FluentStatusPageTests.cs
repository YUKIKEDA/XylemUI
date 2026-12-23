using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The last five theme-only parts of row B6's seventh implementation PR in the Fluent theme (design §13.1, "残りの 5 つのテーマだけの
// 部品", the decisions of PR #1525's questions 1 to 19 and its details D1 to D8): the empty state, the result screen, the statistic,
// the timeline, and the description list's stacked form, with their goldens. Fluent v9 has none of them; the values are its tokens,
// laid out as the upstream the design names for each part.
public sealed class FluentStatusPageTests
{
    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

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

    private static readonly FluentTheme LightTheme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);

    private static readonly FluentColors LightColors = LightTheme.Colors;

    /// <summary>
    /// The empty state is WinUI's sample: a column at most 320 wide in the middle of its parent, of a circle 64 across on
    /// colorSubtleBackgroundHover with a border of 1 in colorNeutralStroke3 and an icon of 32 in colorNeutralForeground3 (D1), a
    /// title in Subtitle1 and colorNeutralForeground1, a description in Body1 and colorNeutralForeground2, and a row of the actions
    /// 8 apart (D3), 12 apart from each other (question 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a column 600 × 400 that holds an empty state titled "No results", described by a text long enough
    ///   to wrap at 320, with the search icon and two actions, boxes of 80 × 32.
    ///
    /// Steps:
    /// - Settle; read the boxes, the circle's paints, border, and corners, and the texts' styles and colors.
    ///
    /// Expected:
    /// - The root fills the 600 × 400; the column is at most 320 wide, its middle at (300, 200).
    /// - The circle is 64 × 64 with corners of 32, the values of D1; the icon is the glyph at 32 in colorNeutralForeground3.
    /// - The title, the description, and the action row each begin 12 below the end of the child before; the actions are 8 apart.
    /// - The title is 20 at 600 with a line of 28 in colorNeutralForeground1; the description is 14 at 400 with a line of 20 in
    ///   colorNeutralForeground2, wrapped in more than one line.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EmptyState_InItsParent_IsTheSamplesCenteredColumn()
    {
        Element state = default;
        Element first = default;
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        state = Fluent.EmptyState(
                            new EmptyStateOptions("No results")
                            {
                                Description = "Try a shorter search, or look in another folder for the files you want.",
                                Icon = FluentIcons.Search24Regular,
                            },
                            first = Box().Width(80).Height(32),
                            second = Box().Width(80).Height(32)
                        )
                    )
                    .Width(600)
                    .Height(400),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle column = Child(app, state.Node, 0);
        NodeHandle circle = Child(app, column, 0);
        NodeHandle icon = Child(app, circle, 0);
        NodeHandle title = Child(app, column, 1);
        NodeHandle description = Child(app, column, 2);
        NodeHandle actions = Child(app, column, 3);
        Rect root = app.Tree.GetRect(state.Node);
        Rect box = Absolute(app, column);
        Assert.Equal((600f, 400f), (root.Width, root.Height));
        Assert.True(box.Width <= 320, $"The column is {box.Width} wide.");
        Assert.Equal((300f, 200f), (box.X + (box.Width / 2), box.Y + (box.Height / 2)));

        Rect circleBox = app.Tree.GetRect(circle);
        NodeVisual circleLook = VisualOf(app, circle)!;
        Assert.Equal((64f, 64f), (circleBox.Width, circleBox.Height));
        Assert.Equal(
            ((Paint?)LightColors.ColorSubtleBackgroundHover, (Paint?)LightColors.ColorNeutralStroke3, new CornerRadii(32), 1f),
            (circleLook.Background, circleLook.BorderPaint, circleLook.Radii, app.Tree.Nodes.GetRef(circle).Layout.Style.Border.Left.ResolveOrZero(0))
        );
        Assert.Equal(char.ConvertFromUtf32(FluentIcons.Search24Regular.CodePoint), TextOf(app, icon));
        Assert.Equal(32f, app.Tree.Nodes.GetRef(icon).Text!.Style.Size);
        Assert.Equal((Color?)LightColors.ColorNeutralForeground3, Ink(app, icon));

        Assert.Equal(Bottom(app, circle) + 12, app.Tree.GetRect(title).Y);
        Assert.Equal(Bottom(app, title) + 12, app.Tree.GetRect(description).Y);
        Assert.Equal(Bottom(app, description) + 12, app.Tree.GetRect(actions).Y);
        Assert.Equal(app.Tree.GetRect(first.Node).X + 80 + 8, app.Tree.GetRect(second.Node).X);

        Assert.Equal((600, 20f, 28f), Typography(app, title));
        Assert.Equal((400, 14f, 20f), Typography(app, description));
        Assert.Equal((Color?)LightColors.ColorNeutralForeground1, Ink(app, title));
        Assert.Equal((Color?)LightColors.ColorNeutralForeground2, Ink(app, description));
        Assert.True(app.Tree.GetRect(description).Height > 20, "The description does not wrap.");
    }

    /// <summary>
    /// The title and the description of the empty state and of the result screen are centered line by line where they wrap
    /// (question 7): every line has as much room on its left as on its right in the text's box. A text among the actions keeps
    /// the start alignment.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a column 600 wide of an empty state with an icon and a result screen, each 320 high, whose titles and
    ///   descriptions are long enough to wrap at 320 in lines of different widths; the empty state's action is a column 200 wide
    ///   of a text that wraps.
    ///
    /// Steps:
    /// - Settle; for each title and description, and for the action's text, read every line's left edge and its right edge (the
    ///   carets at the line's first position and its last, trailing spaces left out) and the text's box.
    ///
    /// Expected:
    /// - Each title and description has more than one line, and of different widths; on every line, the room on the left equals
    ///   the room on the right, within 0.5.
    /// - Every line of the action's text starts at 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StatusPages_WrappedTitleAndDescription_CenterEveryLine()
    {
        const string Title = "Nothing matched the words you searched for in this folder";
        const string Description = "Try a shorter search, check the spelling of the words, or look in another folder for the files you want.";
        Element empty = default;
        Element result = default;
        Element action = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                action = Elements.Text("An action whose text is long enough to wrap in its box");
                empty = Fluent.EmptyState(
                    new EmptyStateOptions(Title) { Description = Description, Icon = FluentIcons.Search24Regular },
                    Column(action).Width(200)
                );
                result = Fluent.Result(new ResultOptions(Title) { Description = Description, Severity = InfoSeverity.Error });
                return Column(Column(empty).Height(320), Column(result).Height(320)).Width(600);
            },
            Options(Light) with
            {
                Height = 700,
            }
        );
        _ = app.PumpAndSettle();

        foreach (Element page in (Element[])[empty, result])
        {
            NodeHandle column = Child(app, page.Node, 0);
            foreach (int index in (int[])[1, 2])
            {
                NodeHandle text = Child(app, column, index);
                float width = app.Tree.GetRect(text).Width;
                List<(float Left, float Right)> lines = Lines(app, text);
                Assert.True(lines.Count > 1, $"The text {index} has {lines.Count} line.");
                Assert.True(lines.Select(l => MathF.Round(l.Right - l.Left)).Distinct().Count() > 1, "The lines are all of one width.");
                Assert.All(lines, l => Assert.Equal(l.Left, width - l.Right, 0.5f));
            }
        }

        List<(float Left, float Right)> actionLines = Lines(app, action.Node);
        Assert.True(actionLines.Count > 1);
        Assert.All(actionLines, l => Assert.Equal(0f, l.Left, 0.5f));
    }

    /// <summary>
    /// The empty state and the result screen are groups named by their title and described by their description, with the picture
    /// out of the accessibility tree, as libadwaita's AdwStatusPage (question 5); with no description, the group has none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an empty state "No files" described as "Drop files here." whose image is a box with the role Image
    ///   and the name "Folder", with a button "Upload"; and a result screen "Saved" of success with no description.
    ///
    /// Steps:
    /// - Settle; read what assistive technology reads of each root and of the button; find the nodes of the role Image.
    ///
    /// Expected:
    /// - The empty state is a group "No files" described as "Drop files here.", labelled by its title and described by its
    ///   description; the result screen is a group "Saved" with no description.
    /// - The button is in the tree, as "Upload"; no node has the role Image.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StatusPages_ReadAsAGroupOfTitleAndDescription_WithThePictureLeftOut()
    {
        Element empty = default;
        Element result = default;
        Element upload = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Column(
                                empty = Fluent.EmptyState(
                                    new EmptyStateOptions("No files")
                                    {
                                        Description = "Drop files here.",
                                        Image = () =>
                                            Box()
                                                .Width(40)
                                                .Height(40)
                                                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Image, Name = "Folder" }),
                                    },
                                    upload = Fluent.Button(Elements.Text("Upload"), static () => { })
                                )
                            )
                            .Height(200),
                        Column(result = Fluent.Result(new ResultOptions("Saved") { Severity = InfoSeverity.Success })).Height(200)
                    )
                    .Width(400),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo group = app.AccessibilityOf(empty);
        NodeHandle column = Child(app, empty.Node, 0);
        Assert.Equal((SemanticsRole.Group, "No files", "Drop files here."), (group.Role, group.Name, group.Description));
        Assert.Equal([Child(app, column, 1)], group.LabelledBy.Select(e => e.Node));
        Assert.Equal([Child(app, column, 2)], group.DescribedBy.Select(e => e.Node));
        AccessibilityNodeInfo saved = app.AccessibilityOf(result);
        Assert.Equal((SemanticsRole.Group, "Saved", (string?)null), (saved.Role, saved.Name, saved.Description));
        Assert.Equal((SemanticsRole.Button, "Upload"), (app.AccessibilityOf(upload).Role, app.AccessibilityOf(upload).Name));
        Assert.Empty(app.FindByRole(SemanticsRole.Image));
    }

    /// <summary>
    /// The result screen draws the filled icon of its severity at 48, alone, in the info bar's color of the severity: Info in
    /// colorNeutralForeground3, CheckmarkCircle in colorStatusSuccessForeground1, Warning in colorStatusWarningForeground3, and
    /// DiamondDismiss in colorStatusDangerForeground1 (questions 8 and 9, D2); an icon the app gives takes the place of the glyph in
    /// the same color, and an image takes the place of the icon.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of six result screens 120 high: one of each severity, one of error with the flag icon, and one with
    ///   an image, a box of 30 × 30.
    ///
    /// Steps:
    /// - Settle; read each picture's glyph, size, and color; read the image's box.
    ///
    /// Expected:
    /// - The glyphs are Info48Filled, CheckmarkCircle48Filled, Warning48Filled, DiamondDismiss48Filled, and Flag16Filled, each at 48
    ///   in its severity's color, with no circle around it; the last picture is the 30 × 30 box.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Result_EachSeverity_DrawsItsFilledIconInItsColor()
    {
        var results = new Element[6];
        Element image = default;
        InfoSeverity[] severities = [InfoSeverity.Informational, InfoSeverity.Success, InfoSeverity.Warning, InfoSeverity.Error];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var rows = new Element[6];
                for (int i = 0; i < 4; i++)
                {
                    rows[i] = Column(results[i] = Fluent.Result(new ResultOptions("T") { Severity = severities[i] })).Height(120);
                }

                rows[4] = Column(
                        results[4] = Fluent.Result(new ResultOptions("T") { Severity = InfoSeverity.Error, Icon = FluentIcons.Flag16Filled })
                    )
                    .Height(120);
                rows[5] = Column(results[5] = Fluent.Result(new ResultOptions("T") { Image = () => image = Box().Width(30).Height(30) })).Height(120);
                return Column(rows).Width(300);
            },
            Options(Light) with
            {
                Height = 800,
            }
        );
        _ = app.PumpAndSettle();

        FluentColors c = LightColors;
        (IconGlyph Glyph, Color Color)[] expected =
        [
            (FluentIcons.Info48Filled, c.ColorNeutralForeground3),
            (FluentIcons.CheckmarkCircle48Filled, c.ColorStatusSuccessForeground1),
            (FluentIcons.Warning48Filled, c.ColorStatusWarningForeground3),
            (FluentIcons.DiamondDismiss48Filled, c.ColorStatusDangerForeground1),
            (FluentIcons.Flag16Filled, c.ColorStatusDangerForeground1),
        ];
        for (int i = 0; i < 5; i++)
        {
            NodeHandle picture = Child(app, Child(app, results[i].Node, 0), 0);
            Assert.NotNull(app.Tree.Nodes.GetRef(picture).Text);
            Assert.Equal(
                (char.ConvertFromUtf32(expected[i].Glyph.CodePoint), 48f, (Color?)expected[i].Color, (Paint?)null),
                (TextOf(app, picture), app.Tree.Nodes.GetRef(picture).Text!.Style.Size, Ink(app, picture), VisualOf(app, picture)?.Background)
            );
        }

        Assert.Equal(image.Node, Child(app, Child(app, results[5].Node, 0), 0));
        Assert.Equal((30f, 30f), Size(app, image.Node));
    }

    /// <summary>
    /// The parts refuse an empty title, key, or label, a severity, a time's position, or a list's layout out of their enums, a largest
    /// width of the keys that is negative or not a number, and a value signal or format that is null.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app, light.
    ///
    /// Steps:
    /// - Make each part with the wrong argument, on the UI thread.
    ///
    /// Expected:
    /// - An empty title, key, or label throws ArgumentException whose message names it ("The title is empty.", "The label is
    ///   empty.", "The key is empty."); a value out of an enum or a wrong width ArgumentOutOfRangeException; a null signal or format
    ///   ArgumentNullException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Parts_WrongArguments_Throw()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Assert.StartsWith(
                    "The title is empty.",
                    Assert.Throws<ArgumentException>(() => Fluent.EmptyState(new EmptyStateOptions(string.Empty))).Message
                );
                Assert.StartsWith(
                    "The title is empty.",
                    Assert.Throws<ArgumentException>(() => Fluent.Result(new ResultOptions(string.Empty))).Message
                );
                _ = Assert.Throws<ArgumentOutOfRangeException>(() => Fluent.Result(new ResultOptions("T") { Severity = (InfoSeverity)9 }));
                Assert.StartsWith(
                    "The label is empty.",
                    Assert.Throws<ArgumentException>(() => Fluent.Statistic(string.Empty, Signal.Create("1"))).Message
                );
                _ = Assert.Throws<ArgumentNullException>(() => Fluent.Statistic("L", (IReadOnlySignal<string>)null!));
                _ = Assert.Throws<ArgumentNullException>(() => Fluent.Statistic("L", Signal.Create(1m), null!));
                Assert.StartsWith(
                    "The title is empty.",
                    Assert.Throws<ArgumentException>(() => Fluent.TimelineItem(new TimelineItemOptions(string.Empty))).Message
                );
                _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
                    Fluent.TimelineItem(new TimelineItemOptions("T") { Severity = (InfoSeverity)9 })
                );
                _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
                    Fluent.TimelineItem(new TimelineItemOptions("T") { TimePosition = (TimelineTimePosition)2 })
                );
                Assert.StartsWith("The key is empty.", Assert.Throws<ArgumentException>(() => Fluent.DescriptionItem(string.Empty, "V")).Message);
                _ = Assert.Throws<ArgumentNullException>(() => Fluent.DescriptionItem("K", (string)null!));
                _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
                    Fluent.DescriptionList(new DescriptionListOptions { Layout = (DescriptionListLayout)2 })
                );
                _ = Assert.Throws<ArgumentOutOfRangeException>(() => Fluent.DescriptionList(new DescriptionListOptions { MaxKeyWidth = -1 }));
                _ = Assert.Throws<ArgumentOutOfRangeException>(() => Fluent.DescriptionList(new DescriptionListOptions { MaxKeyWidth = float.NaN }));
                return Column();
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The statistic is a label in Body1 and colorNeutralForeground2 over the value in Title3 and colorNeutralForeground1, 4 apart
    /// (D4); the prefix, the value, and the suffix are one text leaf whose value's range has the OpenType feature tnum; the
    /// statistic adds no role (question 12); a value of a number is written with the format and follows its signal.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a statistic "Revenue" of a decimal signal at 1234.5 written with en's decimal format, the prefix
    ///   "$", and the suffix " USD"; and a statistic "Status" of the text "OK".
    ///
    /// Steps:
    /// - Settle; read the texts, their boxes, styles, and colors, the value leaf's layout runs, and whether either is in the
    ///   accessibility tree; set the signal to 99 and settle; read the value and its runs again.
    ///
    /// Expected:
    /// - The label is 14 at 400 in colorNeutralForeground2, and the value 24 at 600 with a line of 32 in colorNeutralForeground1,
    ///   4 below the label.
    /// - The value leaf is "$1,234.5 USD" with one layout run with features, of 1 and 7, that has tnum alone; then "$99 USD",
    ///   with the run of 1 and 2. "Status" is "OK" with the run of 0 and 2.
    /// - Neither statistic is in the accessibility tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Statistic_LabelAndValue_HaveTheirStylesAndTabularFigures()
    {
        Signal<decimal> amount = Signal.Create(1234.5m);
        Element revenue = default;
        Element status = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        revenue = Fluent.Statistic(
                            "Revenue",
                            amount,
                            NumberFormatter.Decimal(CldrLocales.En),
                            new StatisticOptions { Prefix = "$", Suffix = " USD" }
                        ),
                        status = Fluent.Statistic("Status", Signal.Create("OK"))
                    )
                    .Width(300),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle label = Child(app, revenue.Node, 0);
        NodeHandle value = Child(app, revenue.Node, 1);
        Assert.Equal(("Revenue", "$1,234.5 USD"), (TextOf(app, label), TextOf(app, value)));
        Assert.Equal((400, 14f, 20f), Typography(app, label));
        Assert.Equal((600, 24f, 32f), Typography(app, value));
        Assert.Equal((Color?)LightColors.ColorNeutralForeground2, Ink(app, label));
        Assert.Equal((Color?)LightColors.ColorNeutralForeground1, Ink(app, value));
        Assert.Equal(Bottom(app, label) + 4, app.Tree.GetRect(value).Y);
        Assert.Equal([(1, 7, "tnum")], Runs(app, value));
        Assert.Equal([(0, 2, "tnum")], Runs(app, Child(app, status.Node, 1)));
        _ = Assert.Throws<InvalidOperationException>(() => app.AccessibilityOf(revenue));
        _ = Assert.Throws<InvalidOperationException>(() => app.AccessibilityOf(status));

        amount.Set(99m);
        _ = app.PumpAndSettle();

        Assert.Equal("$99 USD", TextOf(app, value));
        Assert.Equal([(1, 2, "tnum")], Runs(app, value));
    }

    /// <summary>
    /// The timeline is a list of items 20 apart (D5); each item is a list item of a gutter 16 wide, then 12 away, the time in
    /// Caption1 and colorNeutralForeground2 above the title in Body1Strong and the content in Body1. The marker is a dot of 10 in
    /// colorBrandBackground, or the severity's color, or an icon of 16, centered on the first line; the rail of 2 in
    /// colorNeutralStroke2 runs from the marker up across the gap to the item before and down to the item's end, so that the first
    /// item has no rail above it and the last none below.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a timeline 300 wide of three items: "Created" at "09:00"; "Reviewed" at "10:30" of error with a
    ///   content, a box of 100 × 40; and "Merged" with the checkmark icon and no time.
    ///
    /// Steps:
    /// - Settle; read the roles, the boxes, the styles and colors, the markers, and what each gutter draws.
    ///
    /// Expected:
    /// - The timeline is a list and the items list items; the items are 20 apart; the body begins 28 from the item's start.
    /// - The time is 12 at 400 in colorNeutralForeground2 above the title, 14 at 600 in colorNeutralForeground1.
    /// - The markers are a dot of 10 in colorBrandBackground and one in colorStatusDangerForeground1, 3 below the item's top (the
    ///   time's line of 16), and the icon of 16 in colorBrandBackground, 2 below (the title's line of 20).
    /// - The first gutter draws only the rail below its dot, (7, 13) down to its end; the second the rail above, (7, -20) to its
    ///   dot's top, and below; the third only the one above, down to its icon's top at 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Timeline_Items_DrawTheirMarkersAndTheRailBetween()
    {
        Element timeline = default;
        var items = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                items[0] = Fluent.TimelineItem(new TimelineItemOptions("Created") { Time = "09:00" });
                items[1] = Fluent.TimelineItem(
                    new TimelineItemOptions("Reviewed")
                    {
                        Time = "10:30",
                        Severity = InfoSeverity.Error,
                        Content = () => Box().Width(100).Height(40),
                    }
                );
                items[2] = Fluent.TimelineItem(new TimelineItemOptions("Merged") { Icon = FluentIcons.Checkmark16Filled });
                return Column(timeline = Fluent.Timeline(items)).Width(300);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal(SemanticsRole.List, app.AccessibilityOf(timeline).Role);
        Assert.All(items, item => Assert.Equal(SemanticsRole.ListItem, app.AccessibilityOf(item).Role));
        Assert.Equal(Bottom(app, items[0].Node) + 20, app.Tree.GetRect(items[1].Node).Y);
        Assert.Equal(Bottom(app, items[1].Node) + 20, app.Tree.GetRect(items[2].Node).Y);

        NodeHandle body = Child(app, items[1].Node, 1);
        NodeHandle time = Child(app, body, 0);
        NodeHandle title = Child(app, body, 1);
        Assert.Equal(28f, app.Tree.GetRect(body).X);
        Assert.Equal(("10:30", "Reviewed"), (TextOf(app, time), TextOf(app, title)));
        Assert.Equal((400, 12f, 16f), Typography(app, time));
        Assert.Equal((600, 14f, 20f), Typography(app, title));
        Assert.Equal((Color?)LightColors.ColorNeutralForeground2, Ink(app, time));
        Assert.Equal((Color?)LightColors.ColorNeutralForeground1, Ink(app, title));
        Assert.Equal(Bottom(app, time), app.Tree.GetRect(title).Y);

        (NodeHandle Gutter, NodeHandle Marker)[] parts = Array.ConvertAll(items, i => (Child(app, i.Node, 0), Child(app, Child(app, i.Node, 0), 0)));
        Assert.Equal(
            [
                (3f, 10f, 10f, (Paint?)LightColors.ColorBrandBackground, (Color?)null),
                (3f, 10f, 10f, (Paint?)LightColors.ColorStatusDangerForeground1, (Color?)null),
                (2f, 16f, 16f, (Paint?)null, (Color?)LightColors.ColorBrandBackground),
            ],
            Array.ConvertAll(parts, p =>
                (
                    app.Tree.GetRect(p.Marker).Y,
                    app.Tree.GetRect(p.Marker).Width,
                    app.Tree.GetRect(p.Marker).Height,
                    VisualOf(app, p.Marker)?.Background,
                    app.Tree.Nodes.GetRef(p.Marker).Text is null ? null : Ink(app, p.Marker)
                )
            )
        );

        Color rail = LightColors.ColorNeutralStroke2;
        float[] heights = Array.ConvertAll(parts, p => app.Tree.GetRect(p.Gutter).Height);
        Assert.Equal([new Drawn(7, 13, 2, heights[0] - 13, rail)], Draw(app, parts[0].Gutter));
        Assert.Equal([new Drawn(7, -20, 2, 23, rail), new Drawn(7, 13, 2, heights[1] - 13, rail)], Draw(app, parts[1].Gutter));
        Assert.Equal([new Drawn(7, -20, 2, 22, rail)], Draw(app, parts[2].Gutter));
    }

    /// <summary>
    /// A timeline filled with <c>For</c> keeps its roles and its rail when items come and go: the frame after each change is the one
    /// of a timeline made with those items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of 200 × 200 with WARP and a timeline filled with <c>For</c> from "Created" and "Merged"; and for each
    ///   set of titles, an app of the same options whose timeline is given the items.
    ///
    /// Steps:
    /// - Settle; capture the frame. Add "Released" and capture; remove "Created" and capture; compare each with the given one's.
    ///   Read the roles.
    ///
    /// Expected:
    /// - The three frames are the same as the given ones', pixel by pixel; the timeline is a list and its two items list items.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Timeline_ItemsOfFor_KeepTheRailAsTheyComeAndGo()
    {
        HeadlessOptions options = Options(Light) with { Width = 200, Height = 200, Renderer = () => new WarpRenderer() };
        string[][] steps =
        [
            ["Created", "Merged"],
            ["Created", "Merged", "Released"],
            ["Merged", "Released"],
        ];
        ListSignal<string, string> titles = Signal.CreateList<string, string>(steps[0], static title => title);
        Element timeline = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(timeline = Fluent.Timeline().For(titles, static title => Fluent.TimelineItem(new TimelineItemOptions(title.Get())))),
            options
        );

        foreach (string[] step in steps)
        {
            titles.Set(step);
            _ = app.PumpAndSettle();
            Color[] frame = app.Capture(out _, out _);
            await using HeadlessApp given = await HeadlessApp.StartAsync(
                () => Column(Fluent.Timeline(Array.ConvertAll(step, static title => Fluent.TimelineItem(new TimelineItemOptions(title))))),
                options
            );
            _ = given.PumpAndSettle();
            Assert.Equal(given.Capture(out _, out _), frame);
        }

        Assert.Equal(SemanticsRole.List, app.AccessibilityOf(timeline).Role);
        Assert.Equal(2, app.FindByRole(SemanticsRole.ListItem).Count);
    }

    /// <summary>
    /// An item whose time is on the other side (D8) is three columns, the time's and the body's of the same width and the gutter of
    /// 16 between them, 12 apart; the time is at the end of its column, centered on the title's line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a timeline 400 wide of an item "Created" at "09:00" whose time is on the other side, and an item
    ///   "Merged" on the same side.
    ///
    /// Steps:
    /// - Settle; read the first item's columns, the time's box, and the title's.
    ///
    /// Expected:
    /// - The time's column is (0, 180), the gutter (192, 16), and the body (220, 180); the time ends at 180 and is 2 below the item's
    ///   top ((20 - 16) / 2); the title is at the body's top; the dot is 5 below the top.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TimelineItem_TimeOpposite_SitsAcrossTheRail()
    {
        Element item = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.Timeline(
                            item = Fluent.TimelineItem(
                                new TimelineItemOptions("Created") { Time = "09:00", TimePosition = TimelineTimePosition.Opposite }
                            ),
                            Fluent.TimelineItem(new TimelineItemOptions("Merged"))
                        )
                    )
                    .Width(400),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle aside = Child(app, item.Node, 0);
        NodeHandle gutter = Child(app, item.Node, 1);
        NodeHandle body = Child(app, item.Node, 2);
        NodeHandle time = Child(app, aside, 0);
        Assert.Equal(
            [(0f, 180f), (192f, 16f), (220f, 180f)],
            Array.ConvertAll([aside, gutter, body], n => (app.Tree.GetRect(n).X, app.Tree.GetRect(n).Width))
        );
        Rect timeBox = Absolute(app, time);
        Rect itemBox = Absolute(app, item.Node);
        Assert.Equal(("09:00", 180f, 2f), (TextOf(app, time), timeBox.X + timeBox.Width - itemBox.X, timeBox.Y - itemBox.Y));
        Assert.Equal(("Created", 0f), (TextOf(app, Child(app, body, 0)), app.Tree.GetRect(Child(app, body, 0)).Y));
        Assert.Equal(5f, app.Tree.GetRect(Child(app, gutter, 0)).Y);
    }

    /// <summary>
    /// The description list's stacked form is a list of items 16 apart (D6); each item is a list item of the key in Caption1 and
    /// colorNeutralForeground2 over the value, 2 below, which takes the item's Body1 and colorNeutralForeground1, a text or any
    /// element (question 17).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a stacked description list of "Owner" with the text "Ada", and "Size" with an element, a text
    ///   "12 MB" in a row.
    ///
    /// Steps:
    /// - Settle; read the roles, the boxes, the styles, and the colors.
    ///
    /// Expected:
    /// - The list is a list and the items list items; the items are 16 apart; each value is 2 below its key.
    /// - The key is 12 at 400 with a line of 16 in colorNeutralForeground2; both values are 14 at 400 with a line of 20; the items
    ///   are colorNeutralForeground1, and the values have no color of their own, so that they take the item's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DescriptionList_Stacked_PutsEachKeyAboveItsValue()
    {
        Element list = default;
        Element owner = default;
        Element size = default;
        Element sizeText = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        list = Fluent.DescriptionList(
                            new DescriptionListOptions { Layout = DescriptionListLayout.Stacked },
                            owner = Fluent.DescriptionItem("Owner", "Ada"),
                            size = Fluent.DescriptionItem("Size", Row(sizeText = Elements.Text("12 MB")))
                        )
                    )
                    .Width(300),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal(SemanticsRole.List, app.AccessibilityOf(list).Role);
        Assert.Equal((SemanticsRole.ListItem, SemanticsRole.ListItem), (app.AccessibilityOf(owner).Role, app.AccessibilityOf(size).Role));
        Assert.Equal(Bottom(app, owner.Node) + 16, app.Tree.GetRect(size.Node).Y);
        NodeHandle key = Child(app, owner.Node, 0);
        NodeHandle value = Child(app, Child(app, owner.Node, 1), 0);
        Assert.Equal(("Owner", "Ada"), (TextOf(app, key), TextOf(app, value)));
        Assert.Equal(Bottom(app, key) + 2, app.Tree.GetRect(Child(app, owner.Node, 1)).Y);
        Assert.Equal(Bottom(app, Child(app, size.Node, 0)) + 2, app.Tree.GetRect(Child(app, size.Node, 1)).Y);
        Assert.Equal((400, 12f, 16f), Typography(app, key));
        Assert.Equal((400, 14f, 20f), Typography(app, value));
        Assert.Equal((400, 14f, 20f), Typography(app, sizeText.Node));
        Assert.Equal((Color?)LightColors.ColorNeutralForeground2, Ink(app, key));
        Assert.Equal(
            ((Color?)LightColors.ColorNeutralForeground1, (Color?)LightColors.ColorNeutralForeground1, (Color?)null, (Color?)null),
            (VisualOf(app, owner.Node)!.Foreground, VisualOf(app, size.Node)!.Foreground, Ink(app, value), Ink(app, sizeText.Node))
        );
    }

    /// <summary>
    /// In high contrast, as forced colors do to a fill, the empty state's circle is on colorNeutralBackground1 (Canvas) and every
    /// timeline marker, of any severity, is colorNeutralForeground1 (CanvasText).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in Windows' high-contrast theme of an empty state with an icon, in a column 300 high, and a timeline of a dot,
    ///   a dot of error, and an icon.
    ///
    /// Steps:
    /// - Settle; read the circle's background and each marker's paint.
    ///
    /// Expected:
    /// - The circle is colorNeutralBackground1; the dots are filled and the icon drawn in colorNeutralForeground1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HighContrast_CircleAndMarkers_TakeTheForcedColors()
    {
        Element state = default;
        var items = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                items[0] = Fluent.TimelineItem(new TimelineItemOptions("A"));
                items[1] = Fluent.TimelineItem(new TimelineItemOptions("B") { Severity = InfoSeverity.Error });
                items[2] = Fluent.TimelineItem(new TimelineItemOptions("C") { Icon = FluentIcons.Checkmark16Filled });
                state = Fluent.EmptyState(new EmptyStateOptions("T") { Icon = FluentIcons.Search24Regular });
                return Column(Column(state).Height(300), Fluent.Timeline(items)).Width(300);
            },
            Options(HighContrast)
        );
        _ = app.PumpAndSettle();

        FluentColors c = FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, DarkContrast).Colors;
        NodeHandle circle = Child(app, Child(app, state.Node, 0), 0);
        Assert.Equal((Paint?)c.ColorNeutralBackground1, VisualOf(app, circle)!.Background);
        NodeHandle[] markers = Array.ConvertAll(items, i => Child(app, Child(app, i.Node, 0), 0));
        Assert.Equal(
            ((Paint?)c.ColorNeutralForeground1, (Paint?)c.ColorNeutralForeground1, (Color?)c.ColorNeutralForeground1),
            (VisualOf(app, markers[0])!.Background, VisualOf(app, markers[1])!.Background, Ink(app, markers[2]))
        );
    }

    /// <summary>
    /// The parts take the dark theme's colors when the theme changes, and a steady frame and a switch of the theme allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app whose window's theme is a signal, at first light, of the scene of the goldens; the light and the dark theme
    ///   made before; 200 frames of 16 ms of warm-up.
    ///
    /// Steps:
    /// - Set the dark theme and settle; read the statistic's value color; set the light one and settle. Then, under
    ///   <c>PerformanceAssert.DoesNotAllocate</c>, 1,000 runs of a frame of 16 ms, and 100 runs that set the dark theme on an even
    ///   index and the light one on an odd index, each with a frame of 16 ms.
    ///
    /// Expected:
    /// - The value is in the dark theme's colorNeutralForeground1; no allocation in either run.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_FramesAndThemeSwitch_AllocateNothing()
    {
        FluentTheme dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null);
        Signal<FluentTheme> window = Signal.Create(LightTheme);
        Element statistic = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(window);
                return Scene(out statistic);
            },
            Options(Light) with
            {
                Width = 800,
                Height = 600,
                ReduceMotion = true,
            }
        );
        _ = app.PumpAndSettle();

        window.Set(dark);
        _ = app.PumpAndSettle();
        Assert.Equal((Color?)dark.Colors.ColorNeutralForeground1, Ink(app, Child(app, statistic.Node, 1)));
        window.Set(LightTheme);
        _ = app.PumpAndSettle();
        for (int i = 0; i < 200; i++)
        {
            app.Pump(16 * Ms);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, _ => app.Pump(16 * Ms));
        _ = PerformanceAssert.DoesNotAllocate(100, index =>
        {
            window.Set((index & 1) == 0 ? dark : LightTheme);
            app.Pump(16 * Ms);
        });
    }

    /// <summary>
    /// The five parts in each variant match their goldens: an empty state with an icon and an action and a result screen of success,
    /// each with a description that wraps in centered lines (question 7),
    /// two statistics, a timeline of two items with the time on the other side, a timeline of a dot, an error, and an icon, and a
    /// stacked description list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 800 × 600 with WARP that asks for less motion: the parts above. The OS's appearance is light, dark, or
    ///   Windows' black high-contrast theme, with no accent color.
    ///
    /// Steps:
    /// - Settle; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-status-page-light.png, fluent-status-page-dark.png, or fluent-status-page-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-status-page-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-status-page-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-status-page-high-contrast.png")]
    public async Task StatusPages_EachVariant_MatchTheirGolden(ThemeVariant variant, string golden)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Scene(out _),
            Options(
                variant switch
                {
                    ThemeVariant.Light => Light,
                    ThemeVariant.Dark => Dark,
                    _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
                }
            ) with
            {
                Width = 800,
                Height = 600,
                ReduceMotion = true,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    // The scene of the goldens and of the allocation test, in two columns.
    private static Element Scene(out Element statistic)
    {
        Element pages = Column(
                Column(
                        Fluent.EmptyState(
                            new EmptyStateOptions("No results")
                            {
                                Description = "Try a shorter search, or look in another folder for the files you want.",
                                Icon = FluentIcons.Search24Regular,
                            },
                            Fluent.Button(Elements.Text("Clear search"), static () => { })
                        )
                    )
                    .Height(280),
                Column(
                        Fluent.Result(
                            new ResultOptions("Saved")
                            {
                                Description = "All files are on the disk. Open the folder to see them, or copy its path.",
                                Severity = InfoSeverity.Success,
                            },
                            Fluent.Button(Elements.Text("Open folder"), static () => { })
                        )
                    )
                    .Height(260)
            )
            .Width(380)
            .Gap(20);
        Element details = Column(
                Row(
                        statistic = Fluent.Statistic(
                            "Revenue",
                            Signal.Create(1234.5m),
                            NumberFormatter.Decimal(CldrLocales.En),
                            new StatisticOptions { Prefix = "$" }
                        ),
                        Fluent.Statistic("Uptime", Signal.Create("99.9"), new StatisticOptions { Suffix = "%" })
                    )
                    .Gap(32),
                Fluent.Timeline(
                    Fluent.TimelineItem(new TimelineItemOptions("Built") { Time = "08:00", TimePosition = TimelineTimePosition.Opposite }),
                    Fluent.TimelineItem(new TimelineItemOptions("Released") { Time = "17:00", TimePosition = TimelineTimePosition.Opposite })
                ),
                Fluent.Timeline(
                    Fluent.TimelineItem(new TimelineItemOptions("Created") { Time = "09:00" }),
                    Fluent.TimelineItem(
                        new TimelineItemOptions("Checks failed")
                        {
                            Time = "10:30",
                            Severity = InfoSeverity.Error,
                            Content = () => Elements.Text("2 of 14 tests failed."),
                        }
                    ),
                    Fluent.TimelineItem(new TimelineItemOptions("Merged") { Icon = FluentIcons.Checkmark16Filled })
                ),
                Fluent.DescriptionList(
                    new DescriptionListOptions { Layout = DescriptionListLayout.Stacked },
                    Fluent.DescriptionItem("Owner", "Ada Lovelace"),
                    Fluent.DescriptionItem("Size", "12 MB"),
                    Fluent.DescriptionItem("Created", "2026-12-21")
                )
            )
            .Width(340)
            .Gap(24)
            .AlignItems(AlignItems.FlexStart);
        return Row(pages, details).Padding(20).Gap(20);
    }

    // The index-th child of a node.
    private static NodeHandle Child(HeadlessApp app, NodeHandle node, int index)
    {
        NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild;
        for (int i = 0; i < index; i++)
        {
            child = app.Tree.Nodes.GetRef(child).NextSibling;
        }

        return child;
    }

    // A node's box in the window.
    private static Rect Absolute(HeadlessApp app, NodeHandle node)
    {
        Rect box = app.Tree.GetRect(node);
        for (NodeHandle parent = app.Tree.Nodes.GetRef(node).Parent; !parent.IsNone; parent = app.Tree.Nodes.GetRef(parent).Parent)
        {
            Rect outer = app.Tree.GetRect(parent);
            box = new Rect(box.X + outer.X, box.Y + outer.Y, box.Width, box.Height);
        }

        return box;
    }

    private static float Bottom(HeadlessApp app, NodeHandle node) => app.Tree.GetRect(node).Y + app.Tree.GetRect(node).Height;

    private static (float Width, float Height) Size(HeadlessApp app, NodeHandle node) =>
        (app.Tree.GetRect(node).Width, app.Tree.GetRect(node).Height);

    private static NodeVisual? VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual;

    // The color a text leaf draws in.
    private static Color? Ink(HeadlessApp app, NodeHandle text) => app.Tree.TextStyleOf(text).Color;

    // The weight, size, and line height in logical pixels of a text's style.
    private static (int Weight, float Size, float LineHeight) Typography(HeadlessApp app, NodeHandle text)
    {
        TextStyleKey style = app.Tree.Nodes.GetRef(text).Text!.Style;
        return (style.Font.Weight.Value, style.Size, MathF.Round(style.LineHeight * style.Size, 3));
    }

    // The layout runs of a text leaf that have OpenType features: their start, length, and the features' tags.
    private static List<(int Start, int Length, string Features)> Runs(HeadlessApp app, NodeHandle text)
    {
        var runs = new List<(int, int, string)>();
        foreach (LayoutRun run in app.Tree.Nodes.GetRef(text).Text!.Ranges!.Layout)
        {
            string tags = string.Empty;
            if (run.Features is { } features)
            {
                foreach (FontFeature feature in features.Features)
                {
                    tags += Tag(feature.Tag);
                }
            }

            if (tags.Length > 0)
            {
                runs.Add((run.Start, run.Length, tags));
            }
        }

        return runs;

        static string Tag(uint tag) => new([(char)(tag >> 24), (char)((tag >> 16) & 0xFF), (char)((tag >> 8) & 0xFF), (char)(tag & 0xFF)]);
    }

    // The left and right edges of each line of a text leaf, from its content box: the carets at the line's first position and at
    // its last, trailing white space left out.
    private static List<(float Left, float Right)> Lines(HeadlessApp app, NodeHandle text)
    {
        TextLeaf leaf = app.Tree.Nodes.GetRef(text).Text!;
        ReadOnlySpan<char> chars = leaf.Text;
        var lines = new List<(float Top, float Left, float Right)>();
        for (int offset = 0; offset <= chars.Length; offset++)
        {
            foreach (Affinity affinity in (Affinity[])[Affinity.Downstream, Affinity.Upstream])
            {
                Rect caret = TextCaret.CaretGeometry(leaf, offset, affinity).Rect;
                bool trailing = offset > 0 && char.IsWhiteSpace(chars[offset - 1]);
                int line = lines.FindIndex(l => l.Top == caret.Y);
                if (line < 0)
                {
                    lines.Add((caret.Y, caret.X, caret.X));
                    line = lines.Count - 1;
                }

                (float top, float left, float right) = lines[line];
                lines[line] = (top, MathF.Min(left, caret.X), trailing ? right : MathF.Max(right, caret.X));
            }
        }

        return [.. lines.OrderBy(l => l.Top).Select(l => (l.Left, l.Right))];
    }

    // The text under a node, depth first.
    private static string TextOf(HeadlessApp app, NodeHandle node)
    {
        if (app.Tree.Nodes.GetRef(node).Text is { } text)
        {
            return text.Text.ToString();
        }

        for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            if (TextOf(app, child) is { Length: > 0 } found)
            {
                return found;
            }
        }

        return string.Empty;
    }

    // The rectangles a node's draw function fills, in its own box.
    private static List<Drawn> Draw(HeadlessApp app, NodeHandle node)
    {
        Rect box = app.Tree.GetRect(node);
        var list = new DisplayList();
        list.Reset(1);
        VisualOf(app, node)!.Draw!(new DrawingContext(list, node), new Rect(0, 0, box.Width, box.Height));
        var drawn = new List<Drawn>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            if (tag != CommandTag.FillRect)
            {
                throw new InvalidOperationException($"The test reads no {tag}.");
            }

            FillRectCommand rect = reader.ReadFillRect();
            drawn.Add(new Drawn(rect.X, rect.Y, rect.Width, rect.Height, rect.Color));
        }

        return drawn;
    }

    // A rectangle a draw function filled.
    private readonly record struct Drawn(float X, float Y, float Width, float Height, Color Color);
}
