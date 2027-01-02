using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent document tabs of row B3 (design §13.1, "テーマ", "値の表", questions 1 and 10): WinUI's TabView sizes at
// microsoft-ui-xaml 3f2cbed (TabView_themeresources.xaml and TabView.xaml), the widths of the three width modes, the values that
// stay in Compact density, the colors put into Fluent 2's tokens and the high-contrast system colors, the separators, and the
// goldens.
public sealed class FluentDocumentTabsTests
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
    /// The tabs of an Equal strip share the room alike, from 100 to 240 wide.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 700 wide, light, of a strip of document tabs in Equal width with 2, 3, or 12 tabs of short labels, the
    ///   first selected.
    ///
    /// Steps:
    /// - Pump; read the width of each tab.
    ///
    /// Expected:
    /// - Every tab is 240 wide with 2 tabs (the most), 230.67 with 3 (the 700 less the 4 that each end of the tabs keeps, shared
    ///   by 3), and 100 with 12 (the least; the tabs overflow): WinUI's clamp of the room shared by the tabs between 100 and 240
    ///   (TabView.cpp lines 1180 to 1230).
    /// </remarks>
    /// <param name="count">The number of tabs.</param>
    /// <param name="width">The width each tab takes.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(2, 240f)]
    [InlineData(3, 692f / 3)]
    [InlineData(12, 100f)]
    public async Task DocumentTabStrip_Equal_SharesTheRoomFrom100To240(int count, float width)
    {
        string[] names = [.. Enumerable.Range(1, count).Select(i => $"T{i}")];
        var labels = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.DocumentTabStrip(
                    Items(names),
                    s => s,
                    Signal.Create(names[0]),
                    look => labels[look.Item.Get()] = Elements.Text(() => look.Item.Get())
                ),
            Options(Light) with
            {
                Width = 700,
                Height = 100,
            }
        );
        _ = app.PumpAndSettle();

        foreach (string name in names)
        {
            Assert.Equal(width, app.Tree.GetRect(TabOf(app, labels[name])).Width, 0.01f);
        }
    }

    /// <summary>
    /// A tab takes WinUI's room above it, its least height, its paddings with and without a close button, its close button, and
    /// its text of 12 that the selected tab makes SemiBold; Compact density changes none of them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in Standard or Compact density, of a strip in SizeToContent width of the tabs "A", "B", and "C",
    ///   "B" selected, of which "A" and "B" can be closed.
    ///
    /// Steps:
    /// - Pump; read each tab's rectangle and padding, the close buttons' rectangles, and the labels' text styles.
    ///
    /// Expected:
    /// - Each tab is 8 below the strip's top and 32 high; "A" and "B" have the padding 9, 4, 5, 4 (WinUI's 8, 3, 4, 3 inside the
    ///   border of 1) and "C" 9, 4, 9, 4; each close button is 32 by 24, 4 after the label and 5 from the tab's end; "C" is its
    ///   label and 18 wide; the labels are 12 with a line of 16, of weight 600 on "B" and 400 on the others.
    /// </remarks>
    /// <param name="density">The density.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Density.Standard)]
    [InlineData(Density.Compact)]
    public async Task DocumentTabStrip_Tab_TakesWinUIsSizes(Density density)
    {
        string[] names = ["A", "B", "C"];
        var labels = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(Signal.Create(FluentTheme.Create(ThemeVariant.Light, density, null)));
                return Fluent.DocumentTabStrip(
                    Items(names),
                    s => s,
                    Signal.Create("B"),
                    look => labels[look.Item.Get()] = Elements.Text(() => look.Item.Get()),
                    new TabStripOptions<string> { IsClosable = s => s != "C", CloseRequested = _ => { } },
                    TabWidthMode.SizeToContent
                );
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        foreach (string name in names)
        {
            Rect tab = app.Tree.GetRect(TabOf(app, labels[name]));
            Assert.Equal((8f, 32f), (tab.Y, tab.Height));
            Assert.Equal(
                name == "C" ? (9f, 4f, 9f, 4f) : (9f, 4f, 5f, 4f),
                Four(app.Tree.Nodes.GetRef(TabOf(app, labels[name])).Layout.Style.Padding)
            );
            Assert.Equal(name == "B" ? (600, 12f, 16f / 12) : (400, 12f, 16f / 12), Typography(app, labels[name]));
        }

        foreach (string name in names[..2])
        {
            NodeHandle content = app.Tree.Nodes.GetRef(labels[name].Node).Parent;
            NodeHandle close = app.Tree.Nodes.GetRef(content).NextSibling;
            Rect tab = app.Tree.GetRect(TabOf(app, labels[name]));
            Rect button = app.Tree.GetRect(close);
            Rect label = app.Tree.GetRect(content);
            Assert.Equal((32f, 24f), (button.Width, button.Height));
            Assert.Equal(label.X + label.Width + 4, button.X, 0.01f);
            Assert.Equal(tab.Width - 5, button.X + button.Width, 0.01f);
        }

        Rect c = app.Tree.GetRect(TabOf(app, labels["C"]));
        Assert.Equal(app.Tree.GetRect(labels["C"].Node).Width + 18, c.Width, 0.01f);
    }

    /// <summary>
    /// In Compact width, a tab that is not selected shows only its icon of 16, and the selected tab its whole label.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a strip in Compact width of the tabs "Alpha" and "Beta", each labelled by a Document16Regular icon
    ///   and its name, "Beta" selected; then "Alpha" selected.
    ///
    /// Steps:
    /// - Pump; read the width of each tab and of the room its label takes; select "Alpha"; pump and read them again.
    ///
    /// Expected:
    /// - The tab not selected is 34 wide (16 with 9 on each side) with a room of 16; the selected tab's room is its label, wider
    ///   than 16. After the change, the two have swapped.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DocumentTabStrip_Compact_ShowsOnlyTheIconOfTabsNotSelected()
    {
        string[] names = ["Alpha", "Beta"];
        var labels = new Dictionary<string, Element>();
        Signal<string> selected = Signal.Create("Beta");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.DocumentTabStrip(
                    Items(names),
                    s => s,
                    selected,
                    look => labels[look.Item.Get()] = Row(Primitive.Icon(FluentIcons.Document16Regular), Elements.Text(() => look.Item.Get())),
                    null,
                    TabWidthMode.Compact
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        (float Tab, float Room)[] before = [.. names.Select(n => Widths(app, labels[n]))];

        selected.Set("Alpha");
        _ = app.PumpAndSettle();
        (float Tab, float Room)[] after = [.. names.Select(n => Widths(app, labels[n]))];

        Assert.Equal((34f, 16f), before[0]);
        Assert.True(before[1].Room > 16);
        Assert.Equal((34f, 16f), after[1]);
        Assert.True(after[0].Room > 16);
    }

    /// <summary>
    /// A tab takes the colors of WinUI's TabView put into Fluent 2's tokens, and in high contrast its system colors, for each
    /// state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light or high contrast (eight distinct colors), of a strip of the tabs "A", "B", and "C", "B" selected and
    ///   "C" disabled.
    ///
    /// Steps:
    /// - Pump; read the background, the text color, and the hovered, pressed, and disabled looks of "A" and "B"; the colors of the
    ///   line under "A", of its separator, and of the outline of "B".
    ///
    /// Expected:
    /// - Light: "A" is colorTransparentBackground under colorNeutralForeground2, colorSubtleBackgroundHover hovered and
    ///   colorSubtleBackgroundPressed under colorNeutralForeground3 pressed, colorNeutralForegroundDisabled disabled; "B" is
    ///   colorNeutralBackground1 under colorNeutralForeground1, hovered and pressed alike; the line, the separator, and the
    ///   outline are colorNeutralStroke2.
    /// - High contrast: "A" is ButtonFace under WindowText, Highlight under HighlightText hovered and pressed, Window under
    ///   GrayText disabled; "B" is Window under Highlight; the line and the outline are Highlight and the separator WindowText.
    /// </remarks>
    /// <param name="variant">The variant.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task DocumentTabStrip_EachVariant_TakesItsColors(ThemeVariant variant)
    {
        string[] names = ["A", "B", "C"];
        var labels = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.DocumentTabStrip(
                    Items(names),
                    s => s,
                    Signal.Create("B"),
                    look => labels[look.Item.Get()] = Elements.Text(() => look.Item.Get()),
                    new TabStripOptions<string> { IsEnabled = s => s != "C" }
                ),
            Options(variant == ThemeVariant.Light ? Light : HighContrast)
        );
        _ = app.PumpAndSettle();
        NodeVisual a = app.Tree.Nodes.GetRef(TabOf(app, labels["A"])).Visual!;
        NodeVisual b = app.Tree.Nodes.GetRef(TabOf(app, labels["B"])).Visual!;
        NodeHandle[] partsOfA = Children(app, TabOf(app, labels["A"]));
        NodeHandle[] partsOfB = Children(app, TabOf(app, labels["B"]));
        Paint? line = app.Tree.Nodes.GetRef(partsOfA[3]).Visual!.Background;
        Paint? separator = app.Tree.Nodes.GetRef(partsOfA[4]).Visual!.Background;
        Paint? outline = app.Tree.Nodes.GetRef(partsOfB[0]).Visual!.BorderPaint;

        if (variant == ThemeVariant.Light)
        {
            FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
            Assert.Equal((Paint?)c.ColorTransparentBackground, a.Background);
            Assert.Equal(c.ColorNeutralForeground2, a.Foreground);
            Assert.Equal((Paint?)c.ColorSubtleBackgroundHover, a.States!.Hovered!.Value.Background);
            Assert.Equal((Paint?)c.ColorSubtleBackgroundPressed, a.States.Pressed!.Value.Background);
            Assert.Equal(c.ColorNeutralForeground3, a.States.Pressed.Value.Foreground);
            Assert.Equal(c.ColorNeutralForegroundDisabled, a.States.Disabled!.Value.Foreground);
            Assert.Equal((Paint?)c.ColorNeutralBackground1, b.Background);
            Assert.Equal(c.ColorNeutralForeground1, b.Foreground);
            Assert.Equal((Paint?)c.ColorNeutralBackground1, b.States!.Hovered!.Value.Background);
            Assert.Equal((Paint?)c.ColorNeutralBackground1, b.States.Pressed!.Value.Background);
            Assert.Equal([(Paint?)c.ColorNeutralStroke2, c.ColorNeutralStroke2, c.ColorNeutralStroke2], [line, separator, outline]);
            return;
        }

        HighContrastColors os = DarkContrast;
        Assert.Equal((Paint?)os.ButtonFace, a.Background);
        Assert.Equal(os.WindowText, a.Foreground);
        Assert.Equal((Paint?)os.Highlight, a.States!.Hovered!.Value.Background);
        Assert.Equal(os.HighlightText, a.States.Hovered.Value.Foreground);
        Assert.Equal((Paint?)os.Highlight, a.States.Pressed!.Value.Background);
        Assert.Equal(os.HighlightText, a.States.Pressed.Value.Foreground);
        Assert.Equal((Paint?)os.Window, a.States.Disabled!.Value.Background);
        Assert.Equal(os.GrayText, a.States.Disabled.Value.Foreground);
        Assert.Equal((Paint?)os.Window, b.Background);
        Assert.Equal(os.Highlight, b.Foreground);
        Assert.Equal([(Paint?)os.Highlight, os.WindowText, os.Highlight], [line, separator, outline]);
    }

    /// <summary>
    /// A separator hides while its tab or the tab after it is selected or under the pointer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 700 wide, light, of a strip in Equal width of the tabs "A" to "D", "B" selected: each tab 173 wide, the
    ///   first 4 from the strip's start.
    ///
    /// Steps:
    /// - Pump; read whether each tab's separator is hidden; move the pointer over "C" and read them; move it below the strip and
    ///   read them.
    ///
    /// Expected:
    /// - At first the separators of "A" and "B" are hidden, those of "C" and "D" shown; over "C", those of "A", "B", and "C" are
    ///   hidden and that of "D" shown; once the pointer leaves, they are as at first.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DocumentTabStrip_Separators_HideBesideTheSelectedAndTheHoveredTab()
    {
        string[] names = ["A", "B", "C", "D"];
        var labels = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Fluent.DocumentTabStrip(
                        Items(names),
                        s => s,
                        Signal.Create("B"),
                        look => labels[look.Item.Get()] = Elements.Text(() => look.Item.Get())
                    ),
                    Box().Height(100)
                ),
            Options(Light) with
            {
                Width = 700,
                Height = 200,
            }
        );
        _ = app.PumpAndSettle();
        bool[] first = Hidden(app, labels, names);

        app.Pointer.Move(4 + (2 * 173) + 86, 24);
        _ = app.PumpAndSettle();
        bool[] over = Hidden(app, labels, names);
        app.Pointer.Move(350, 150);
        _ = app.PumpAndSettle();
        bool[] left = Hidden(app, labels, names);

        Assert.Equal([true, true, false, false], first);
        Assert.Equal([true, true, true, false], over);
        Assert.Equal(first, left);
    }

    /// <summary>
    /// The document tabs match their goldens in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 720 x 300 with WARP: a set of document tabs in Equal width of "Home", "Report", "Notes", and "Off", with
    ///   "Report" selected over a content of 40, the first three closable and "Off" disabled; a strip in Equal width of 12 tabs,
    ///   the fifth selected, that overflow with the scroll buttons; a strip in SizeToContent width of three tabs; and a strip in
    ///   Compact width of three tabs labelled with an icon, the second selected. The OS's appearance is light, dark, or Windows'
    ///   black high-contrast theme, with no accent color.
    ///
    /// Steps:
    /// - Pump; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-document-tabs-light.png, fluent-document-tabs-dark.png, or
    ///   fluent-document-tabs-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-document-tabs-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-document-tabs-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-document-tabs-high-contrast.png")]
    public async Task DocumentTabs_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        string[] many = [.. Enumerable.Range(1, 12).Select(i => $"Tab {i}")];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.DocumentTabs(
                            Items(["Home", "Report", "Notes", "Off"]),
                            s => s,
                            Signal.Create("Report"),
                            look => Elements.Text(() => look.Item.Get()),
                            item => Box().Height(40),
                            new TabStripOptions<string>
                            {
                                IsEnabled = s => s != "Off",
                                IsClosable = _ => true,
                                CloseRequested = _ => { },
                            }
                        ),
                        Fluent.DocumentTabStrip(Items(many), s => s, Signal.Create("Tab 5"), look => Elements.Text(() => look.Item.Get())),
                        Fluent.DocumentTabStrip(
                            Items(["Short", "A longer name", "Mid"]),
                            s => s,
                            Signal.Create("Mid"),
                            look => Elements.Text(() => look.Item.Get()),
                            null,
                            TabWidthMode.SizeToContent
                        ),
                        Fluent.DocumentTabStrip(
                            Items(["Mail", "Calendar", "People"]),
                            s => s,
                            Signal.Create("Calendar"),
                            look => Row(Primitive.Icon(FluentIcons.Document16Regular), Elements.Text(() => look.Item.Get())),
                            null,
                            TabWidthMode.Compact
                        )
                    )
                    .Gap(8),
            Options(os) with
            {
                Width = 720,
                Height = 300,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The close button of a tab that cannot be chosen stays, in the disabled colors; pressed, it asks for no close and takes no
    /// focus (design §13.1, the author's call on a disabled tab's close button).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a strip of the tabs "A", "B", and "C", each closable, "B" selected and "C" disabled; the requests to
    ///   close are recorded.
    ///
    /// Steps:
    /// - Pump; read whether "C"'s close button is hidden, whether it is disabled, and its disabled look. Read the focus; click the
    ///   button and move the pointer off it; read the requests and the focus. Try to focus the button.
    ///
    /// Expected:
    /// - The button is shown and disabled, its disabled look colorNeutralForegroundDisabled on colorSubtleBackground: WinUI keeps
    ///   the close button of a disabled tab and grays its glyph (TabView.xaml lines 401 to 403).
    /// - The click asks for no close and leaves the focus where it was; the button cannot take the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DocumentTabStrip_DisabledTab_ShowsAGrayCloseButtonThatDoesNothing()
    {
        string[] names = ["A", "B", "C"];
        var closes = new Dictionary<string, Element?>();
        var requests = new List<string>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.DocumentTabStrip(
                    Items(names),
                    s => s,
                    Signal.Create("B"),
                    look =>
                    {
                        closes[look.Item.Get()] = look.CloseButton;
                        return Elements.Text(() => look.Item.Get());
                    },
                    new TabStripOptions<string>
                    {
                        IsEnabled = s => s != "C",
                        IsClosable = _ => true,
                        CloseRequested = requests.Add,
                    }
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Element close = closes["C"]!.Value;
        ref UiNode node = ref app.Tree.Nodes.GetRef(close.Node);
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        bool hidden = node.Layout.Style.Hidden;
        bool disabled = (node.Pseudo & PseudoState.Disabled) != 0;
        PaintStyle? look = node.Visual!.States!.Disabled;
        NodeHandle focusBefore = app.Tree.MainWindow.Focus.Focused;

        app.Pointer.Click(close);
        app.Pointer.Move(1, 1);
        _ = app.PumpAndSettle();
        NodeHandle focusAfter = app.Tree.MainWindow.Focus.Focused;
        bool focused = app.Focus(close);

        Assert.False(hidden);
        Assert.True(disabled);
        Assert.Equal((Paint?)c.ColorSubtleBackground, look!.Value.Background);
        Assert.Equal(c.ColorNeutralForegroundDisabled, look.Value.Foreground);
        Assert.Empty(requests);
        Assert.Equal(focusBefore, focusAfter);
        Assert.False(focused);
        Assert.NotEqual(close.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A tab too narrow for its name cuts it with an ellipsis at its end; the label shrinks below its content, and its icon and the
    /// close button keep their widths (design §13.1, "文書のタブの名前を切ること").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app 700 wide, light, of a strip in Equal width of 12 closable tabs, each labelled with the 16 px Document icon and
    ///   the name "Quarterly report N", which the tabs' least width of 100 leaves no room for.
    ///
    /// Steps:
    /// - Pump; read the first tab's label, its icon, its text, and its close button.
    ///
    /// Expected:
    /// - The tab is 100 wide and its label takes the 50 left beside the close button; the icon is 16 wide and not trimmed; the text
    ///   is trimmed at End and no wider than the 24 left after the icon and its gap of 10; the close button is 32 wide.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DocumentTabStrip_NarrowTab_CutsTheNameAndKeepsTheIconAndTheCloseButton()
    {
        string[] names = [.. Enumerable.Range(1, 12).Select(i => $"Quarterly report {i}")];
        var labels = new Dictionary<string, (Element Label, Element Icon, Element Text, Element? Close)>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.DocumentTabStrip(
                    Items(names),
                    s => s,
                    Signal.Create(names[0]),
                    look =>
                    {
                        Element icon = Primitive.Icon(FluentIcons.Document16Regular);
                        Element text = Elements.Text(() => look.Item.Get());
                        Element label = Row(icon, text);
                        labels[look.Item.Get()] = (label, icon, text, look.CloseButton);
                        return label;
                    },
                    new TabStripOptions<string> { IsClosable = _ => true, CloseRequested = _ => { } }
                ),
            Options(Light) with
            {
                Width = 700,
                Height = 100,
            }
        );
        _ = app.PumpAndSettle();
        (Element label, Element icon, Element text, Element? close) = labels[names[0]];
        TextLeaf leaf = app.Tree.Nodes.GetRef(text.Node).Text!;

        Assert.Equal(100f, app.Tree.GetRect(TabOf(app, label)).Width, 0.01f);
        Assert.Equal(50f, app.Tree.GetRect(label.Node).Width, 0.01f);
        Assert.Equal(16f, app.Tree.GetRect(icon.Node).Width, 0.01f);
        Assert.False(app.Tree.Nodes.GetRef(icon.Node).Text!.IsTrimmed);
        Assert.Equal((TextTrimming.End, true), (leaf.Trimming, leaf.IsTrimmed));
        Assert.InRange(app.Tree.GetRect(text.Node).Width, 0, 24.01f);
        Assert.Equal(32f, app.Tree.GetRect(close!.Value.Node).Width, 0.01f);
    }

    /// <summary>
    /// A tab shows its whole name in a tooltip over the label only while the name is trimmed, and builds no tooltip content
    /// otherwise; the tooltip hides when the name fits again (design §13.1, "文書のタブの名前を切ること").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app 700 wide, light, of a strip in Equal width of the names "Quarterly report 1" to "3", the first selected.
    ///
    /// Steps:
    /// - Rest the pointer on the first tab's label (16 ms, then 400 ms); read the popups. Give the strip 12 such names; rest the
    ///   pointer again; read the popups and the text of the one shown. Give the strip the first 3 names again; pump; read the
    ///   popups.
    ///
    /// Expected:
    /// - With 3 names (230 wide each, the names fit): no popup. With 12 (100 wide, trimmed): one popup, a tooltip whose text is
    ///   "Quarterly report 1". With 3 again: no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DocumentTabStrip_Tooltip_ShowsTheWholeName_OnlyWhileItIsTrimmed()
    {
        string[] many = [.. Enumerable.Range(1, 12).Select(i => $"Quarterly report {i}")];
        Signal<IReadOnlyList<string>> items = Items(many[..3]);
        var labels = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.DocumentTabStrip(
                    items,
                    s => s,
                    Signal.Create(many[0]),
                    look => labels[look.Item.Get()] = Elements.Text(() => look.Item.Get())
                ),
            Options(Light) with
            {
                Width = 700,
                Height = 100,
            }
        );
        _ = app.PumpAndSettle();
        RestOn(app, labels[many[0]]);
        int fits = app.Popups.Count;

        items.Set(many);
        _ = app.PumpAndSettle();
        RestOn(app, labels[many[0]]);
        int trimmed = app.Popups.Count;
        string? shown = trimmed == 1 ? TextOf(app, app.Popups[0].Node) : null;

        items.Set(many[..3]);
        _ = app.PumpAndSettle();
        int fitsAgain = app.Popups.Count;

        Assert.Equal((0, 1, 0), (fits, trimmed, fitsAgain));
        Assert.Equal("Quarterly report 1", shown);
    }

    /// <summary>
    /// A name that becomes trimmed while the pointer rests on its tab shows its tooltip after the wait, with no move of the
    /// pointer, and hides it when it fits again (design §13.1, "文書のタブの名前を切ること").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app 700 wide, light, of a strip in Equal width of 3 tabs, the first selected; the first tab's label shows a
    ///   signal's text, "Report"; the others are "Quarterly report 2" and "3".
    ///
    /// Steps:
    /// - Rest the pointer on the first tab's label (16 ms, then 400 ms); read the popups. Without moving the pointer, set the
    ///   text to a name too long for the tab; pump 16 ms, then 400 ms; read the popups and the text of the one shown. Set the
    ///   text to "Report" again; pump; read the popups.
    ///
    /// Expected:
    /// - While "Report" fits: no popup. Trimmed: one popup, whose text is the long name. Fitting again: no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DocumentTabStrip_Tooltip_Shows_WhenTheNameBecomesTrimmedUnderAStillPointer()
    {
        const string Long = "Quarterly report of the northern sales region for the year";
        string[] names = ["Quarterly report 1", "Quarterly report 2", "Quarterly report 3"];
        Signal<string> first = Signal.Create("Report");
        Element label = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.DocumentTabStrip(
                    Items(names),
                    s => s,
                    Signal.Create(names[0]),
                    look =>
                    {
                        if (look.Item.Get() != names[0])
                        {
                            return Elements.Text(() => look.Item.Get());
                        }

                        return label = Elements.Text(() => first.Get());
                    }
                ),
            Options(Light) with
            {
                Width = 700,
                Height = 100,
            }
        );
        _ = app.PumpAndSettle();
        _ = RestOn(app, label);
        int fits = app.Popups.Count;

        first.Set(Long);
        app.Pump(TimeSpan.FromMilliseconds(16));
        app.Pump(TimeSpan.FromMilliseconds(400));
        _ = app.PumpAndSettle();
        int trimmed = app.Popups.Count;
        string? shown = trimmed == 1 ? TextOf(app, app.Popups[0].Node) : null;

        first.Set("Report");
        _ = app.PumpAndSettle();
        int fitsAgain = app.Popups.Count;

        Assert.Equal((0, 1, 0), (fits, trimmed, fitsAgain));
        Assert.Equal(Long, shown);
    }

    /// <summary>
    /// A label that has a tooltip of the app's own keeps it alone: the theme gives the tab none, even while the name is trimmed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app 700 wide, light, of a strip in Equal width of 12 tabs "Quarterly report N", whose labels have Fluent's
    ///   tooltip "Mine".
    ///
    /// Steps:
    /// - Rest the pointer on the first tab's label; read the popups and the text shown.
    ///
    /// Expected:
    /// - One popup, whose text is "Mine".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DocumentTabStrip_AppsTooltip_WinsOverTheWholeName()
    {
        string[] names = [.. Enumerable.Range(1, 12).Select(i => $"Quarterly report {i}")];
        var labels = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.DocumentTabStrip(
                    Items(names),
                    s => s,
                    Signal.Create(names[0]),
                    look => labels[look.Item.Get()] = Fluent.Tooltip(Elements.Text(() => look.Item.Get()), "Mine")
                ),
            Options(Light) with
            {
                Width = 700,
                Height = 100,
            }
        );
        _ = app.PumpAndSettle();
        RestOn(app, labels[names[0]]);

        Element popup = Assert.Single(app.Popups);
        Assert.Equal("Mine", TextOf(app, popup.Node));
    }

    /// <summary>
    /// A steady frame over a trimmed tab whose tooltip shows allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app 700 wide, light, of a strip in Equal width of 12 tabs "Quarterly report N"; the pointer rested on the first
    ///   tab's label, so that its tooltip shows; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: move the pointer 1 px left or right within
    ///   the label by the iteration's parity, and settle.
    ///
    /// Expected:
    /// - No allocation, and the tooltip still shows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DocumentTabStrip_TrimmedTabWithItsTooltip_AllocatesNothingInASteadyFrame()
    {
        string[] names = [.. Enumerable.Range(1, 12).Select(i => $"Quarterly report {i}")];
        var labels = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.DocumentTabStrip(
                    Items(names),
                    s => s,
                    Signal.Create(names[0]),
                    look => labels[look.Item.Get()] = Elements.Text(() => look.Item.Get())
                ),
            Options(Light) with
            {
                Width = 700,
                Height = 100,
            }
        );
        _ = app.PumpAndSettle();
        (int x, int y) = RestOn(app, labels[names[0]]);

        void Step(int i)
        {
            app.Pointer.Move(x + (i & 1), y);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
        _ = Assert.Single(app.Popups);
    }

    /// <summary>
    /// Trimmed document tabs match their golden (WARP): the names cut with an ellipsis beside the icons and the close buttons.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 480 x 60 with WARP, light: a strip in Equal width of 6 closable tabs labelled with the 16 px Document icon
    ///   and "Quarterly report N", the second selected.
    ///
    /// Steps:
    /// - Pump; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-document-tabs-trimmed-light.png.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DocumentTabStrip_Trimmed_MatchesItsGolden()
    {
        string[] names = [.. Enumerable.Range(1, 6).Select(i => $"Quarterly report {i}")];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.DocumentTabStrip(
                    Items(names),
                    s => s,
                    Signal.Create(names[1]),
                    look => Row(Primitive.Icon(FluentIcons.Document16Regular), Elements.Text(() => look.Item.Get())),
                    new TabStripOptions<string> { IsClosable = _ => true, CloseRequested = _ => { } }
                ),
            Options(Light) with
            {
                Width = 480,
                Height = 60,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync("fluent-document-tabs-trimmed-light.png");
    }

    // The text of a subtree's text nodes, joined.
    private static string TextOf(HeadlessApp app, NodeHandle node)
    {
        string own = app.Tree.Nodes.GetRef(node).Text is { } leaf ? leaf.Text.ToString() : string.Empty;
        for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            own += TextOf(app, child);
        }

        return own;
    }

    // Rests the pointer on the middle of a node until a tooltip would show (16 ms, then 400 ms), and returns where it rests.
    private static (int X, int Y) RestOn(HeadlessApp app, Element node)
    {
        Rect box = app.Frames.WindowBox(node.Node);
        (int x, int y) = ((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));
        app.Pointer.Move(x, y);
        app.Pump(TimeSpan.FromMilliseconds(16));
        app.Pump(TimeSpan.FromMilliseconds(400));
        _ = app.PumpAndSettle();
        return (x, y);
    }

    private static Signal<IReadOnlyList<string>> Items(string[] names) => Signal.Create<IReadOnlyList<string>>(names);

    // The tab of a label: the label lies in the tab's room for it.
    private static NodeHandle TabOf(HeadlessApp app, Element label) => app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(label.Node).Parent).Parent;

    // A tab's width and the width of the room its label takes.
    private static (float Tab, float Room) Widths(HeadlessApp app, Element label) =>
        (app.Tree.GetRect(TabOf(app, label)).Width, app.Tree.GetRect(app.Tree.Nodes.GetRef(label.Node).Parent).Width);

    // A tab's parts in order: the outline, the two curves, the line, the separator, the room of the label, and the close button.
    private static NodeHandle[] Children(HeadlessApp app, NodeHandle node)
    {
        var children = new List<NodeHandle>();
        for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            children.Add(child);
        }

        return [.. children];
    }

    // Whether each tab's separator is hidden.
    private static bool[] Hidden(HeadlessApp app, Dictionary<string, Element> labels, string[] names) =>
        [.. names.Select(n => app.Tree.Nodes.GetRef(Children(app, TabOf(app, labels[n]))[4]).Input?.Invisible ?? false)];

    private static (float Left, float Top, float Right, float Bottom) Four(EdgeInsets<LengthPercentage> edges) =>
        (edges.Left.ResolveOrZero(0), edges.Top.ResolveOrZero(0), edges.Right.ResolveOrZero(0), edges.Bottom.ResolveOrZero(0));

    // The weight, size, and line height (a multiple of the size) of a text's style.
    private static (int Weight, float Size, float LineHeight) Typography(HeadlessApp app, Element text)
    {
        TextStyleKey style = app.Tree.Nodes.GetRef(text.Node).Text!.Style;
        return (style.Font.Weight.Value, style.Size, style.LineHeight);
    }
}
