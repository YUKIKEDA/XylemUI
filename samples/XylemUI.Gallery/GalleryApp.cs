using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery;

/// <summary>
/// The window of the Gallery (design §13.3, "画面の構成"): the title bar with the search field, the navigation at the left, and the
/// page at the right, in the language and the theme of the settings.
/// </summary>
internal static class GalleryApp
{
    /// <summary>
    /// The key of the home page's navigation item.
    /// </summary>
    public const string HomeKey = "home";

    /// <summary>
    /// The key of the navigation item of the page of every control.
    /// </summary>
    public const string AllKey = "all";

    /// <summary>
    /// The key of the settings page's navigation item, at the pane's foot.
    /// </summary>
    public const string SettingsKey = "settings";

    /// <summary>
    /// The start of the key of a control's navigation item, before the control's name.
    /// </summary>
    public const string PartPrefix = "part:";

    /// <summary>
    /// Gets the window's options: a window of 1,200 by 800, wide enough for the navigation's left form (from 1,008), with the custom
    /// title bar that holds the search field, in English or Japanese.
    /// </summary>
    // 決定 (Issue #1795, question 12): the first size, 1,200 by 800.
    // https://github.com/YUKIKEDA/XylemUI/pull/1921#issuecomment-8114125483.
    public static WindowOptions Window { get; } =
        new("XylemUI Gallery", 1200, 800) { TitleBar = TitleBarKind.Custom, SupportedLocales = [CldrLocales.En, CldrLocales.Ja] };

    /// <summary>
    /// Makes the window's root: the Gallery in the language of the settings, or the window's own when they follow the OS, which is
    /// English unless the OS's language is Japanese (design §13.3, "言語").
    /// </summary>
    /// <param name="settings">The settings, which the pages read and write.</param>
    /// <returns>The root.</returns>
    public static Element Root(GallerySettings settings) => Root(new GalleryNavigation(settings));

    /// <summary>
    /// Makes the window's root from where the Gallery is, which the caller made in the root function and may move, as the
    /// end-to-end tests do.
    /// </summary>
    /// <param name="nav">Where the Gallery is.</param>
    /// <returns>The root.</returns>
    public static Element Root(GalleryNavigation nav)
    {
        GallerySettings settings = nav.Settings;
        IReadOnlySignal<LocaleData> window = Localization.Data.Use();
        Computed<LocaleData> data = Computed.Create(() =>
            settings.Language.Get() switch
            {
                GalleryLanguage.Japanese => CldrLocales.Ja,
                GalleryLanguage.English => CldrLocales.En,
                _ => window.Get(),
            }
        );
        return Localization.Provide(data, () => Shell(nav));
    }

    /// <summary>
    /// Returns the key of a control's navigation item.
    /// </summary>
    /// <param name="part">The control.</param>
    /// <returns>The key.</returns>
    public static string KeyOf(GalleryPart part) => PartPrefix + part.Name;

    private static Element Shell(GalleryNavigation nav)
    {
        GallerySettings settings = nav.Settings;
        AppTheme(settings);

        // A change of the theme or the language is written at once (design §13.3, "設定の保存"); the first run reads them only.
        bool first = true;
        _ = Effect.Create(() =>
        {
            _ = settings.Theme.Get();
            _ = settings.Language.Get();
            if (!first)
            {
                settings.Save();
            }

            first = false;
        });

        var search = new GallerySearchField(nav);
        Element bar = TitleBar(search);
        Element view = Navigation(nav).FlexGrow(1).MinHeight(0);

        // Ctrl+F enters the search field from anywhere in the window (design §13.3, "検索"; WG's MainWindow.xaml).
        return Column(bar, view)
            .WidthFraction(1)
            .HeightFraction(1)
            .On(KeyEventKind.Down, EventPhase.Capture, (in KeyEvent e) =>
            {
                if (e.Key == Key.F && e.Modifiers == KeyModifiers.Control && search.Focus())
                {
                    e.StopPropagation();
                }
            });
    }

    // The theme of the window: light or dark as the settings say, or the OS's, which is also the one while the OS is in high
    // contrast (design §13.3, "ダークとライト"; Issue #1795, proposal 4).
    private static void AppTheme(GallerySettings settings)
    {
        IReadOnlySignal<SystemAppearance> os = SystemAppearance.Current.Use();
        _ = Effect.Create(() =>
        {
            GalleryTheme theme = settings.Theme.Get();
            SystemAppearance appearance = os.Get();
            if (theme == GalleryTheme.System || appearance.HighContrast)
            {
                FluentTheme.RequestForWindow(null);
                return;
            }

            ThemeVariant variant = theme == GalleryTheme.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
            FluentTheme.RequestForWindow(Signal.Create(FluentTheme.Create(variant, Density.Standard, appearance.Accent)));
        });
    }

    // The bar of WinUI's expanded height, with the window's title at its start and the search field in its middle, at most 580 wide
    // (WG's MainWindow.xaml).
    private static Element TitleBar(GallerySearchField search)
    {
        WindowControls controls = WindowControls.Current.Use();
        return Fluent.TitleBar(
            Row(
                    Text(controls.Title).Padding(12, 0).FlexShrink(0),
                    Row(search.Build().FlexGrow(1).MaxWidth(580)).FlexGrow(1).JustifyContent(JustifyContent.Center)
                )
                .AlignItems(AlignItems.Center)
                .Gap(16)
                .MinWidth(0)
                .FlexGrow(1),
            new TitleBarStyle { Height = TitleBarHeight.Expanded }
        );
    }

    private static Element Navigation(GalleryNavigation nav)
    {
        IReadOnlySignal<GalleryStrings> strings = GalleryStrings.Use();
        var roots = new List<string> { HomeKey };
        roots.AddRange(GalleryCatalog.Groups.Select(static g => g.Key));
        roots.Add(AllKey);
        return Fluent.NavigationView(
            Signal.Create<IReadOnlyList<string>>(roots),
            static key => key,
            static key => Signal.Create<IReadOnlyList<string>>(GroupOf(key) is { } group ? [.. group.Parts.Select(KeyOf)] : []),
            static key => GroupOf(key) is not null,
            nav.Selected,
            look => Text(() => LabelOf(look.Item.Get(), strings.Get())),
            item => GalleryPages.Content(nav, item.Get()),
            IconsOf,
            new NavigationViewOptions<string, string>
            {
                FooterItems = Signal.Create<IReadOnlyList<string>>([SettingsKey]),
                NoSelectionContent = () => GalleryPages.Results(nav),
            }
        );
    }

    private static GalleryGroup? GroupOf(string key) => GalleryCatalog.Groups.FirstOrDefault(g => g.Key == key);

    private static string LabelOf(string key, GalleryStrings strings) =>
        key switch
        {
            HomeKey => strings.NavHome,
            AllKey => strings.NavAllControls,
            SettingsKey => strings.NavSettings,
            _ when key.StartsWith(PartPrefix, StringComparison.Ordinal) => key[PartPrefix.Length..],
            _ => GroupOf(key)?.Name(strings) ?? key,
        };

    private static NavigationIcons? IconsOf(string key) =>
        key switch
        {
            HomeKey => new NavigationIcons(FluentIcons.Home20Regular, FluentIcons.Home20Filled),
            AllKey => new NavigationIcons(FluentIcons.Apps20Regular, FluentIcons.Apps20Filled),
            SettingsKey => new NavigationIcons(FluentIcons.Settings20Regular, FluentIcons.Settings20Filled),
            _ => GroupOf(key) is { } group ? group.Icons() : null,
        };
}

/// <summary>
/// Where the Gallery is: the selected navigation item, or none while the results page of a search shows (design §13.3, "検索").
/// </summary>
internal sealed class GalleryNavigation
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GalleryNavigation"/> class, which starts at the home page and puts each control
    /// whose page is opened at the front of the recent list (design §13.3, "ホームのページ").
    /// </summary>
    /// <param name="settings">The settings.</param>
    public GalleryNavigation(GallerySettings settings)
    {
        Settings = settings;
        string? last = Selected.Get();
        _ = Effect.Create(() =>
        {
            string? key = Selected.Get();
            if (key != last)
            {
                // An item takes the page from the results, and the samples of the page left take the window's theme again
                // (Issue #1795, proposal 4).
                last = key;
                if (key is not null)
                {
                    Query.Set(null);
                }

                SamplesVariant.Set(null);
            }

            if (key is not null && key.StartsWith(GalleryApp.PartPrefix, StringComparison.Ordinal))
            {
                settings.Visit(key[GalleryApp.PartPrefix.Length..]);
            }
        });
    }

    /// <summary>
    /// Gets the settings.
    /// </summary>
    public GallerySettings Settings { get; }

    /// <summary>
    /// Gets the key of the selected navigation item.
    /// </summary>
    public Signal<string?> Selected { get; } = Signal.Create<string?>(GalleryApp.HomeKey);

    /// <summary>
    /// Gets the text whose results page shows; <see langword="null"/> while an item's page shows.
    /// </summary>
    public Signal<string?> Query { get; } = Signal.Create<string?>(null);

    /// <summary>
    /// Gets the variant the header's button gave the samples of the control's page that shows; <see langword="null"/> while they
    /// take the window's theme (design §13.3, "ダークとライト").
    /// </summary>
    public Signal<ThemeVariant?> SamplesVariant { get; } = Signal.Create<ThemeVariant?>(null);

    /// <summary>
    /// Opens the page of a navigation item.
    /// </summary>
    /// <param name="key">The item's key.</param>
    public void Open(string key)
    {
        Query.Set(null);
        Selected.Set(key);
    }

    /// <summary>
    /// Opens the results page of a text, with no navigation item selected.
    /// </summary>
    /// <param name="query">The text.</param>
    public void Search(string query)
    {
        Query.Set(query);
        Selected.Set(null);
    }
}
