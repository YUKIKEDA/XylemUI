using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static Gallery.Samples.SampleNames;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the navigation group's pages but the title bar's (design §13.1, "ナビゲーションの組"; §13.3, "ナビゲーションの組（行
/// B5）のページ").
/// </summary>
internal static class NavigationSamples
{
    private static readonly string[] Places = ["Home", "Mail", "Calendar", "People"];

    private static readonly Dictionary<string, string[]> Sections = new()
    {
        ["Documents"] = ["Reports", "Letters"],
        ["Pictures"] = ["Holidays", "Family"],
        ["Music"] = [],
    };

    private static readonly string[] Folders = ["Home", "Documents", "Design", "Northwind", "Images", "Folder1", "Folder2"];

    private static readonly string[] Slides = ["Blue", "Green", "Red", "Purple", "Orange"];

    private static readonly PagerDisplayMode[] PagerModeList =
    [
        PagerDisplayMode.Auto,
        PagerDisplayMode.ButtonPanel,
        PagerDisplayMode.Select,
        PagerDisplayMode.NumberBox,
    ];

    private static readonly bool[] Both = [false, true];

    private static readonly PagerButtonVisibility[] ButtonModes =
    [
        PagerButtonVisibility.Visible,
        PagerButtonVisibility.VisibleOnPointerOver,
        PagerButtonVisibility.Collapsed,
    ];

    /// <summary>
    /// Makes a navigation view whose pane lies at the left and pushes the content.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Left()
    {
        return PlacesView(NavigationViewMode.Left).Width(720).Height(320);
    }

    /// <summary>
    /// Makes a navigation view whose items lie in a band across the top.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Top()
    {
        return PlacesView(NavigationViewMode.Top).Width(720).Height(320);
    }

    /// <summary>
    /// Makes a navigation view whose pane follows its width, which a slider changes: the open pane from 1,008, the strip from 641,
    /// and the button under that.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Adaptive()
    {
        var width = Signal.Create(720d);
        Element view = PlacesView(NavigationViewMode.Auto).Height(320);
        _ = Effect.Create(() => view.Width((float)width.Get()));
        return Column(
                Row(
                        Words(static s => s.NameWidth),
                        Fluent.Slider(width, new SliderOptions { Minimum = 400, Maximum = 1100 }).Width(240).Named(static s => s.NameWidth)
                    )
                    .AlignItems(AlignItems.Center)
                    .Gap(12),
                view
            )
            .Gap(12);
    }

    /// <summary>
    /// Makes a navigation view with an item at the pane's foot, under the main list.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Footer()
    {
        return Fluent
            .NavigationView(
                Signal.Create<IReadOnlyList<string>>(Places),
                static p => p,
                static _ => Signal.Create<IReadOnlyList<string>>([]),
                static _ => false,
                Signal.Create<string?>("Home"),
                static look => Text(() => look.Item.Get()),
                static item => Page(item),
                IconsOf,
                new NavigationViewOptions<string, string>
                {
                    Mode = NavigationViewMode.Left,
                    FooterItems = Signal.Create<IReadOnlyList<string>>(["Settings"]),
                }
            )
            .Width(720)
            .Height(360);
    }

    /// <summary>
    /// Makes a navigation view whose items hold items, opened in the pane; "Documents" is open.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Nested()
    {
        return Fluent
            .NavigationView(
                Signal.Create<IReadOnlyList<string>>([.. Sections.Keys]),
                static s => s,
                static s => Signal.Create<IReadOnlyList<string>>(Sections.TryGetValue(s, out string[]? items) ? items : []),
                static s => Sections.TryGetValue(s, out string[]? items) && items.Length > 0,
                Signal.Create<string?>("Reports"),
                static look => Text(() => look.Item.Get()),
                static item => Page(item),
                IconsOf,
                new NavigationViewOptions<string, string>
                {
                    Mode = NavigationViewMode.Left,
                    Expanded = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Documents" }),
                }
            )
            .Width(720)
            .Height(360);
    }

    /// <summary>
    /// Makes a path of folders; choosing a folder goes back to it, and a button puts the whole path back.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Path()
    {
        var path = Signal.Create<IReadOnlyList<string>>(Folders);
        return Column(
                Fluent.BreadcrumbBar(path, static look => Text(() => look.Item.Get()), (_, at) => path.Set([.. path.Get().Take(at + 1)])),
                Fluent.Button(Text("Reset the path"), () => path.Set(Folders))
            )
            .Gap(12)
            .AlignItems(AlignItems.FlexStart);
    }

    /// <summary>
    /// Makes the same path in a narrow bar: the folders that do not fit gather under the ellipsis at its start.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Narrow()
    {
        var path = Signal.Create<IReadOnlyList<string>>(Folders);
        return Fluent.BreadcrumbBar(path, static look => Text(() => look.Item.Get()), (_, at) => path.Set([.. path.Get().Take(at + 1)])).Width(320);
    }

    /// <summary>
    /// Makes a tab strip whose headers switch the content, as WinUI's pivot does.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Pivot()
    {
        var pages = Signal.Create<IReadOnlyList<string>>(["All", "Unread", "Flagged", "Urgent"]);
        var page = Signal.Create("All");
        return Column(
                Fluent.TabStrip(pages, static p => p, page, static look => Text(() => look.Item.Get())),
                Primitive.Stack(pages, static p => p, page, static item => Text(() => "The " + item.Get().ToLowerInvariant() + " mail.")).Padding(12)
            )
            .Gap(8);
    }

    /// <summary>
    /// Makes a tab strip whose headers have an icon and a text, as WinUI's selector bar has.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Selector()
    {
        var pages = Signal.Create<IReadOnlyList<string>>(["Recent", "Shared", "Favorites"]);
        var page = Signal.Create("Recent");
        return Column(
                Fluent.TabStrip(
                    pages,
                    static p => p,
                    page,
                    static look =>
                        Row(
                                Primitive.Icon(
                                    look.Item.Get() switch
                                    {
                                        "Recent" => FluentIcons.History20Regular,
                                        "Shared" => FluentIcons.People20Regular,
                                        _ => FluentIcons.Star20Regular,
                                    }
                                ),
                                Text(() => look.Item.Get())
                            )
                            .AlignItems(AlignItems.Center)
                            .Gap(8)
                ),
                Primitive.Stack(pages, static p => p, page, static item => Text(() => "The " + item.Get().ToLowerInvariant() + " files.")).Padding(12)
            )
            .Gap(8);
    }

    /// <summary>
    /// Makes a flip view of five slides with a pips pager under it; each follows the other.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Flip()
    {
        var slide = Signal.Create(Slides[0]);
        var pip = Signal.Create(0);
        _ = Effect.Create(() => slide.Set(Slides[pip.Get()]));
        _ = Effect.Create(() => pip.Set(Array.IndexOf(Slides, slide.Get())));
        return Column(
                Fluent
                    .FlipView(Signal.Create<IReadOnlyList<string>>(Slides), static s => s, slide, static page => Slide(page))
                    .Width(400)
                    .Height(240),
                Fluent.PipsPager(Signal.Create(Slides.Length), pip)
            )
            .Gap(8)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a pips pager of eight pages whose direction, buttons, and wrap three controls change.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Pips()
    {
        var vertical = Signal.Create(false);
        var buttons = Signal.Create(PagerButtonVisibility.Visible);
        var wrap = Signal.Create(false);
        var pip = Signal.Create(0);
        (bool, PagerButtonVisibility, bool)[] forms = [.. Both.SelectMany(v => ButtonModes.SelectMany(b => Both.Select(w => (v, b, w))))];
        return Column(
                Row(
                        Fluent.Checkbox(Text("Vertical"), vertical),
                        Fluent.Select(buttons, ButtonModes, static b => Text(b.ToString())),
                        Fluent.Checkbox(Text("Wrap"), wrap)
                    )
                    .AlignItems(AlignItems.Center)
                    .Gap(16),
                Primitive.Stack(
                    Signal.Create<IReadOnlyList<(bool, PagerButtonVisibility, bool)>>(forms),
                    static f => f,
                    Computed.Create(() => (vertical.Get(), buttons.Get(), wrap.Get())),
                    f =>
                        Fluent.PipsPager(
                            Signal.Create(8),
                            pip,
                            new PipsPagerOptions
                            {
                                Orientation = f.Get().Item1 ? SemanticsOrientation.Vertical : SemanticsOrientation.Horizontal,
                                PreviousButton = f.Get().Item2,
                                NextButton = f.Get().Item2,
                                Wrap = f.Get().Item3,
                            }
                        )
                )
            )
            .Gap(16);
    }

    /// <summary>
    /// Makes a pager of twenty pages and the page it shows.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Pager()
    {
        var page = Signal.Create(0);
        return Column(Fluent.PagerControl(Signal.Create(20), page), Text(() => "Page " + (page.Get() + 1) + " of 20")).Gap(12);
    }

    /// <summary>
    /// Makes a pager whose way of choosing a page a select changes: by the buttons, a select, or a number box.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element PagerModes()
    {
        var mode = Signal.Create(PagerDisplayMode.Auto);
        var page = Signal.Create(0);
        return Column(
                Fluent.Select(mode, PagerModeList, static m => Text(m.ToString())),
                Primitive.Stack(
                    Signal.Create<IReadOnlyList<PagerDisplayMode>>(PagerModeList),
                    static m => m,
                    mode,
                    m => Fluent.PagerControl(Signal.Create(20), page, new PagerControlOptions { DisplayMode = m.Get() })
                )
            )
            .Gap(16);
    }

    /// <summary>
    /// Makes a window's status bar under a text area: the line and the column of the caret, the encoding, and the count of words.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Status()
    {
        var text = Signal.Create("A status bar shows what the window is doing.");
        return Column(
                Fluent.TextField(text, new TextFieldOptions { Multiline = true }).FlexGrow(1),
                Fluent.StatusBar(
                    Row(
                            Text("Ln 1, Col 1"),
                            Text("UTF-8"),
                            Text(() => text.Get().Split(' ', StringSplitOptions.RemoveEmptyEntries).Length + " words")
                        )
                        .Gap(24)
                )
            )
            .Gap(8)
            .Width(560)
            .Height(200);
    }

    /// <summary>
    /// Makes document tabs and a button that shows them all as cards: choosing a card selects its tab, and a card's button closes
    /// it.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Overview()
    {
        var tabs = Signal.Create<IReadOnlyList<string>>(["Report", "Budget", "Notes", "Plan"]);
        var selected = Signal.Create("Report");
        var open = Signal.Create(false);
        var close = new TabOverviewOptions<string>
        {
            IsClosable = static _ => true,
            CloseRequested = t => tabs.Set([.. tabs.Get().Where(x => x != t)]),
        };
        return Column(
                Fluent.Button(Text("Show all tabs"), () => open.Set(true)),
                Fluent
                    .TabOverview(
                        tabs,
                        static t => t,
                        selected,
                        open,
                        static t => t,
                        static look => Text(() => look.Item.Get()),
                        Fluent.DocumentTabs(
                            tabs,
                            static t => t,
                            selected,
                            static look => Text(() => look.Item.Get()),
                            static item => Text(() => "The document " + item.Get() + ".").Padding(12)
                        ),
                        close
                    )
                    .Width(640)
                    .Height(320)
            )
            .Gap(12)
            .AlignItems(AlignItems.FlexStart);
    }

    // A navigation view of the four places, in the given form.
    private static Element PlacesView(NavigationViewMode mode) =>
        Fluent.NavigationView(
            Signal.Create<IReadOnlyList<string>>(Places),
            static p => p,
            static _ => Signal.Create<IReadOnlyList<string>>([]),
            static _ => false,
            Signal.Create<string?>("Home"),
            static look => Text(() => look.Item.Get()),
            static item => Page(item),
            IconsOf,
            new NavigationViewOptions<string, string> { Mode = mode }
        );

    // The page of an item: its name, large, and a line under it.
    private static Element Page(IReadOnlySignal<string> item) =>
        Column(Text(() => item.Get()).FontSize(28), Text(() => "The page of " + item.Get().ToLowerInvariant() + ".")).Gap(8).Padding(24);

    // A slide of the flip view, in its color.
    private static Element Slide(IReadOnlySignal<string> page) =>
        Column(Text(() => page.Get()).FontSize(28).Foreground(Color.FromRgb(0xFFFFFF)))
            .AlignItems(AlignItems.Center)
            .JustifyContent(JustifyContent.Center)
            .Background(Computed.Create<Paint>(() => ColorOf(page.Get())));

    private static Color ColorOf(string name) =>
        name switch
        {
            "Blue" => Color.FromRgb(0x0078D4),
            "Green" => Color.FromRgb(0x107C10),
            "Red" => Color.FromRgb(0xD13438),
            "Purple" => Color.FromRgb(0x8764B8),
            _ => Color.FromRgb(0xCA5010),
        };

    private static NavigationIcons? IconsOf(string item) =>
        item switch
        {
            "Home" => new NavigationIcons(FluentIcons.Home20Regular, FluentIcons.Home20Filled),
            "Mail" => new NavigationIcons(FluentIcons.Mail20Regular, FluentIcons.Mail20Filled),
            "Calendar" => new NavigationIcons(FluentIcons.Calendar20Regular, FluentIcons.Calendar20Filled),
            "People" => new NavigationIcons(FluentIcons.People20Regular, FluentIcons.People20Filled),
            "Settings" => new NavigationIcons(FluentIcons.Settings20Regular, FluentIcons.Settings20Filled),
            "Documents" => new NavigationIcons(FluentIcons.Document20Regular, FluentIcons.Document20Filled),
            "Pictures" => new NavigationIcons(FluentIcons.Image20Regular, FluentIcons.Image20Filled),
            "Music" => new NavigationIcons(FluentIcons.MusicNote220Regular, FluentIcons.MusicNote220Filled),
            _ => null,
        };
}
