using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The description list's horizontal form in the Fluent theme (row B6, design §13.1, "残りの 5 つのテーマだけの部品", questions 3, 17, and
// 18 and details D6 and D7 of PR #1525): the keys in one column through row P02f2's subgrid. FluentStatusPageTests has the stacked form.
public sealed class FluentDescriptionListTests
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
    /// With no options, the keys are in one column as wide as the longest key and every value begins 8 after it (D6, D7); the items
    /// are 16 apart, list items of a list, each named by its key and its value; key and value are in Body1.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a list 400 wide of "Id" with "7", and "Last changed by" with "Ada".
    ///
    /// Steps:
    /// - Settle; read the roles, the names, the boxes, the styles, and the colors.
    ///
    /// Expected:
    /// - A list of two list items, named "Id 7" and "Last changed by Ada", both as wide as the list and 16 apart.
    /// - Both values begin at the right end of the longer key plus 8.
    /// - The keys and the values are 14 at 400 with a line of 20; the keys are colorNeutralForeground2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Horizontal_ByDefault_LinesTheValuesUpAfterTheLongestKey()
    {
        Element list = default;
        Element shorter = default;
        Element longer = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        list = Fluent.DescriptionList(
                            shorter = Fluent.DescriptionItem("Id", "7"),
                            longer = Fluent.DescriptionItem("Last changed by", "Ada")
                        )
                    )
                    .Width(400),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal(SemanticsRole.List, app.AccessibilityOf(list).Role);
        Assert.Equal((SemanticsRole.ListItem, "Id 7"), (app.AccessibilityOf(shorter).Role, app.AccessibilityOf(shorter).Name));
        Assert.Equal((SemanticsRole.ListItem, "Last changed by Ada"), (app.AccessibilityOf(longer).Role, app.AccessibilityOf(longer).Name));
        Assert.Equal((400f, 400f), (app.Tree.GetRect(shorter.Node).Width, app.Tree.GetRect(longer.Node).Width));
        Assert.Equal(app.Tree.GetRect(shorter.Node).Height + 16, app.Tree.GetRect(longer.Node).Y);
        float value = TextWidth(app, Key(app, longer)) + 8;
        Assert.True(TextWidth(app, Key(app, shorter)) < TextWidth(app, Key(app, longer)));
        Assert.Equal(value, Value(app, longer).X, 0.01f);
        Assert.Equal(value, Value(app, shorter).X, 0.01f);
        NodeHandle key = Key(app, shorter);
        NodeHandle text = Child(app, Child(app, shorter.Node, 1), 0);
        Assert.Equal((400, 14f, 20f), Typography(app, key));
        Assert.Equal((400, 14f, 20f), Typography(app, text));
        Assert.Equal(
            (Color?)FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors.ColorNeutralForeground2,
            app.Tree.TextStyleOf(key).Color
        );
    }

    /// <summary>
    /// A value wraps in its own column; a key longer than MaxKeyWidth wraps in its column, and without it the column is as wide as
    /// the key; the first lines of key and value stay level.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a list 300 wide of a key of five words with a value of many words, with no largest key width or
    ///   with 90.
    ///
    /// Steps:
    /// - Settle; read the boxes.
    ///
    /// Expected:
    /// - With none, the key is one line of 20 and the value begins 8 after its text. With 90, the key is of more lines and the value
    ///   begins at 98.
    /// - The value is of more than one line, ends within the 300, and its top is the key's.
    /// </remarks>
    /// <param name="limit">The largest width of the keys, or 0 for none.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0)]
    [InlineData(90)]
    public async Task Horizontal_LongTexts_WrapInTheirColumns(int limit)
    {
        const string Kept = "In the folder of the project, beside the files it was made from.";
        var options = new DescriptionListOptions { MaxKeyWidth = limit == 0 ? null : limit };
        Element item = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.DescriptionList(options, item = Fluent.DescriptionItem("Where the copy is kept", Kept))).Width(300),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Rect key = app.Tree.GetRect(Key(app, item));
        Rect value = Value(app, item);
        if (limit == 0)
        {
            Assert.Equal(20f, key.Height);
            Assert.Equal(TextWidth(app, Key(app, item)) + 8, value.X, 0.01f);
        }
        else
        {
            Assert.True(key.Height > 20);
            Assert.Equal(limit + 8, value.X);
        }

        Assert.True(value.Height > 20);
        Assert.True(value.X + value.Width <= 300);
        Assert.Equal(key.Y, value.Y);
    }

    /// <summary>
    /// A word of a key wider than MaxKeyWidth stays whole and widens the column, for every item (<c>fit-content()</c>'s rule, CSS Grid
    /// §7.2.4; a proposal of design §13.1, "DescriptionList", which the owner has not decided).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a list 300 wide with the largest key width 30, of "Id", and "Responsibilities".
    ///
    /// Steps:
    /// - Settle; read the boxes.
    ///
    /// Expected:
    /// - The long word is one line of 20, wider than 30, and both values begin 8 after it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Horizontal_WordWiderThanMaxKeyWidth_StaysWhole()
    {
        var options = new DescriptionListOptions { MaxKeyWidth = 30 };
        Element shorter = default;
        Element longer = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.DescriptionList(
                            options,
                            shorter = Fluent.DescriptionItem("Id", "7"),
                            longer = Fluent.DescriptionItem("Responsibilities", "Reports")
                        )
                    )
                    .Width(300),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        float word = TextWidth(app, Key(app, longer));
        Assert.True(word > 30);
        Assert.Equal(20f, app.Tree.GetRect(Key(app, longer)).Height);
        Assert.Equal(word + 8, Value(app, longer).X, 0.01f);
        Assert.Equal(word + 8, Value(app, shorter).X, 0.01f);
    }

    /// <summary>
    /// A value with no text, such as a picture, has its lower edge as its baseline: the key's text stands on it (the owner's
    /// decision of 2026-12-23).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a list of "Photo" with a box of 60 × 40.
    ///
    /// Steps:
    /// - Settle; read the boxes of the key and the value, and the key's first baseline.
    ///
    /// Expected:
    /// - The baseline of the key is 40 below the top of the value, whose box is 60 × 40.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Horizontal_ValueWithoutText_PutsTheKeyAtItsLowerEdge()
    {
        Element item = default;
        Element picture = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.DescriptionList(item = Fluent.DescriptionItem("Photo", picture = Row().Width(60).Height(40)))).Width(300),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle key = Key(app, item);
        float baseline = app.Tree.GetRect(key).Y + app.Tree.Nodes.GetRef(key).Layout.FirstBaseline;
        Rect box = app.Tree.GetRect(picture.Node);
        Assert.Equal((60f, 40f), (box.Width, box.Height));
        Assert.Equal(Value(app, item).Y + 40, baseline, 0.01f);
    }

    /// <summary>
    /// A key stands on the baseline of a value taller than a text: beside a button of 32, the text of the key is level with the
    /// button's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a list of "Report" with a button "Open".
    ///
    /// Steps:
    /// - Settle; read the boxes of the key and of the button's text in the window.
    ///
    /// Expected:
    /// - Both texts, in lines of 20, have the same top, below the top of the item.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Horizontal_TallValue_KeepsTheKeyOnItsBaseline()
    {
        Element item = default;
        Element text = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(Fluent.DescriptionList(item = Fluent.DescriptionItem("Report", Fluent.Button(text = Elements.Text("Open"), static () => { }))))
                    .Width(300),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.True(app.Tree.GetRect(Key(app, item)).Y > 0);
        Assert.Equal(Top(app, text.Node), Top(app, Key(app, item)), 0.01f);
    }

    /// <summary>
    /// Items that come with <c>For</c> take the list's form: a longer key that is added moves every value, and its removal moves
    /// them back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a list 400 wide filled with <c>For</c> from the keys "Id" and "Size".
    ///
    /// Steps:
    /// - Settle; read where the first value begins. Add "Last changed by"; settle; read. Remove it; settle; read.
    ///
    /// Expected:
    /// - The values begin 8 after the longest key each time: the second place is after the added key's text, the third the first.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Horizontal_ItemsOfFor_ShareTheKeysColumn()
    {
        Element list = default;
        ListSignal<string, string> keys = Signal.CreateList<string, string>(["Id", "Size"], static key => key);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(list = Fluent.DescriptionList().For(keys, static key => Fluent.DescriptionItem(key.Get(), "1"))).Width(400),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        NodeHandle first = Child(app, list.Node, 0);
        float before = app.Tree.GetRect(Child(app, first, 1)).X;

        keys.Set(["Id", "Size", "Last changed by"]);
        _ = app.PumpAndSettle();
        NodeHandle added = Child(app, list.Node, 2);
        float after = app.Tree.GetRect(Child(app, first, 1)).X;
        float longest = TextWidth(app, Child(app, added, 0)) + 8;
        keys.Set(["Id", "Size"]);
        _ = app.PumpAndSettle();

        Assert.True(after > before);
        Assert.Equal(longest, after, 0.01f);
        Assert.Equal(before, app.Tree.GetRect(Child(app, first, 1)).X);
    }

    /// <summary>
    /// The list in each variant matches its golden: the horizontal form with a value that wraps and a button, the same with a
    /// largest key width at which a key wraps, and the stacked form.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 420 × 440 with WARP. The OS's appearance is light, dark, or Windows' black high-contrast theme, with no
    ///   accent color.
    ///
    /// Steps:
    /// - Settle; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-description-list-light.png, -dark.png, or -high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-description-list-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-description-list-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-description-list-high-contrast.png")]
    public async Task EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            static () =>
                Column(
                        Fluent.DescriptionList(
                            Fluent.DescriptionItem("Owner", "Ada Lovelace"),
                            Fluent.DescriptionItem("Description", "The report of the last quarter, with the figures of every region."),
                            Fluent.DescriptionItem("File", Fluent.Button(Elements.Text("Open"), static () => { }))
                        ),
                        Fluent.DescriptionList(
                            new DescriptionListOptions { MaxKeyWidth = 100 },
                            Fluent.DescriptionItem("Size", "12 MB"),
                            Fluent.DescriptionItem("Last changed on this device", "2026-12-23")
                        ),
                        Fluent.DescriptionList(
                            new DescriptionListOptions { Layout = DescriptionListLayout.Stacked },
                            Fluent.DescriptionItem("Owner", "Ada Lovelace"),
                            Fluent.DescriptionItem("Size", "12 MB")
                        )
                    )
                    .Padding(20)
                    .Gap(28),
            Options(
                variant switch
                {
                    ThemeVariant.Light => Light,
                    ThemeVariant.Dark => Dark,
                    _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
                }
            ) with
            {
                Width = 420,
                Height = 440,
                ReduceMotion = true,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static NodeHandle Child(HeadlessApp app, NodeHandle node, int index)
    {
        NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild;
        for (int i = 0; i < index; i++)
        {
            child = app.Tree.Nodes.GetRef(child).NextSibling;
        }

        return child;
    }

    private static NodeHandle Key(HeadlessApp app, Element item) => Child(app, item.Node, 0);

    // The box around an item's value.
    private static Rect Value(HeadlessApp app, Element item) => app.Tree.GetRect(Child(app, item.Node, 1));

    // The width of a text in one line, which a text leaf stretched over its column does not have as its box.
    private static float TextWidth(HeadlessApp app, NodeHandle text) => app.Tree.Nodes.GetRef(text).Text!.Shaped!.MaxWidth;

    // The top of a node's box in the window.
    private static float Top(HeadlessApp app, NodeHandle node)
    {
        float top = 0;
        for (; !node.IsNone; node = app.Tree.Nodes.GetRef(node).Parent)
        {
            top += app.Tree.GetRect(node).Y;
        }

        return top;
    }

    // The weight, size, and line height in logical pixels of a text's style.
    private static (int Weight, float Size, float LineHeight) Typography(HeadlessApp app, NodeHandle text)
    {
        TextStyleKey style = app.Tree.Nodes.GetRef(text).Text!.Style;
        return (style.Font.Weight.Value, style.Size, MathF.Round(style.LineHeight * style.Size, 3));
    }
}
