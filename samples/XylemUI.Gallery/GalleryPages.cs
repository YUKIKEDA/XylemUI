using XylemUI;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery;

/// <summary>
/// The pages of the Gallery (design §13.3): the home page, a group's page, the page of every control, a control's page, the
/// settings page, and the search results page.
/// </summary>
internal static class GalleryPages
{
    /// <summary>
    /// Makes the content of a navigation item: its page.
    /// </summary>
    /// <param name="nav">Where the Gallery is.</param>
    /// <param name="key">The item's key.</param>
    /// <returns>The content.</returns>
    public static Element Content(GalleryNavigation nav, string key) => PageOf(nav, key).FlexGrow(1);

    /// <summary>
    /// Makes an element again each time the language changes: for a part that takes a fixed text, such as a button's label.
    /// </summary>
    /// <param name="make">Makes the element in the Gallery's words.</param>
    /// <returns>The box that holds it.</returns>
    public static Element Localized(Func<GalleryStrings, Element> make)
    {
        IReadOnlySignal<GalleryStrings> strings = GalleryStrings.Use();
        Computed<IReadOnlyList<GalleryStrings>> now = Computed.Create<IReadOnlyList<GalleryStrings>>(() => [strings.Get()]);
        return Box().For(now, static s => s, s => make(s.Get()));
    }

    private static Element PageOf(GalleryNavigation nav, string key)
    {
        if (key == GalleryApp.HomeKey)
        {
            return Home(nav);
        }

        if (key == GalleryApp.AllKey)
        {
            return Page(Heading(static s => s.NavAllControls), Tiles(nav, Signal.Create(GalleryCatalog.Parts)));
        }

        if (key == GalleryApp.SettingsKey)
        {
            return Settings(nav.Settings);
        }

        if (key.StartsWith(GalleryApp.PartPrefix, StringComparison.Ordinal))
        {
            return GalleryPartPage.Make(nav, GalleryCatalog.Find(key[GalleryApp.PartPrefix.Length..])!);
        }

        GalleryGroup group = GalleryCatalog.Groups.First(g => g.Key == key);
        return Page(Heading(group.Name), Tiles(nav, Signal.Create(group.Parts)));
    }

    // The tiles of the groups, then the controls visited last, hidden while there is none, then the favorites, which say how to
    // add one while there is none (design §13.3, "ホームのページ"; Issue #1795, the answers to questions 1 and 3).
    // 決定 (Issue #1795, question 3): the empty states as WG's. The owner's answer:
    // https://github.com/YUKIKEDA/XylemUI/pull/1921#issuecomment-8082164568.
    private static Element Home(GalleryNavigation nav)
    {
        GallerySettings settings = nav.Settings;
        Computed<IReadOnlyList<GalleryPart>> recent = Computed.Create<IReadOnlyList<GalleryPart>>(() =>
            [.. settings.Recent.Get().Select(GalleryCatalog.Find).OfType<GalleryPart>()]
        );
        Computed<IReadOnlyList<GalleryPart>> favorites = Computed.Create<IReadOnlyList<GalleryPart>>(() =>
            [.. settings.Favorites.Get().Select(GalleryCatalog.Find).OfType<GalleryPart>()]
        );
        Computed<bool> hasRecent = Computed.Create(() => recent.Get().Count > 0);
        Computed<bool> hasFavorites = Computed.Create(() => favorites.Get().Count > 0);
        return Page(
            Column(Styled(Text("XylemUI Gallery"), static t => t.Title3), Text(() => GalleryStrings.Use().Get().HomeIntro)).Gap(4),
            Section(static s => s.HomeGroups, GroupTiles(nav)),
            Show(hasRecent, () => Section(static s => s.HomeRecent, Tiles(nav, recent)).TestId("home-recent")),
            Section(
                static s => s.HomeFavorites,
                Show(hasFavorites, () => Tiles(nav, favorites), () => Text(() => GalleryStrings.Use().Get().HomeNoFavorites)).TestId("home-favorites")
            )
        );
    }

    private static Element Settings(GallerySettings settings)
    {
        IReadOnlySignal<GalleryStrings> strings = GalleryStrings.Use();

        // 決定 (Issue #1795, question 9): the theme and the language in Selects, in WG's order and words, and nothing else.
        // https://github.com/YUKIKEDA/XylemUI/pull/1921#issuecomment-8094029643.
        return Page(
            Heading(static s => s.NavSettings),
            Column(
                    Fluent.SettingsCard(
                        Text(() => strings.Get().SettingsTheme),
                        () =>
                            Fluent
                                .Select(settings.Theme, [GalleryTheme.Light, GalleryTheme.Dark, GalleryTheme.System], t =>
                                    Text(() => ThemeLabel(t, strings.Get()))
                                )
                                .TestId("settings-theme"),
                        new SettingsCardOptions { Description = Text(() => strings.Get().SettingsThemeDescription) }
                    ),
                    Fluent.SettingsCard(
                        Text(() => strings.Get().SettingsLanguage),
                        () =>
                            Fluent
                                .Select(settings.Language, [GalleryLanguage.Japanese, GalleryLanguage.English, GalleryLanguage.System], l =>
                                    Text(() => LanguageLabel(l, strings.Get()))
                                )
                                .TestId("settings-language"),
                        new SettingsCardOptions { Description = Text(() => strings.Get().SettingsLanguageDescription) }
                    )
                )
                .Gap(4)
        );
    }

    /// <summary>
    /// Makes the results page of the search, which shows while no navigation item is selected: the heading of the text, then the
    /// tiles of the controls that match it, or a line that none does and a button to every control (WG's SearchResultsPage, without
    /// its band of the groups).
    /// </summary>
    /// <param name="nav">Where the Gallery is.</param>
    /// <returns>The page.</returns>
    // 決定 (Issue #1795, question 8): Enter with no candidate chosen opens the results page. The owner's answer:
    // https://github.com/YUKIKEDA/XylemUI/pull/1921#issuecomment-8082164568.
    public static Element Results(GalleryNavigation nav)
    {
        IReadOnlySignal<GalleryStrings> strings = GalleryStrings.Use();
        Computed<IReadOnlyList<GalleryPart>> parts = Computed.Create(() => GallerySearch.Parts(nav.Query.Get() ?? string.Empty, strings.Get()));
        Computed<bool> any = Computed.Create(() => parts.Get().Count > 0);
        return Page(
            Show(
                any,
                () =>
                    Column(Styled(Text(() => strings.Get().SearchResults(nav.Query.Get() ?? string.Empty)), static t => t.Title3), Tiles(nav, parts))
                        .Gap(16),
                () =>
                    Column(
                            Styled(Text(() => strings.Get().SearchNoResults(nav.Query.Get() ?? string.Empty)), static t => t.Title3),
                            Fluent.Button(Text(() => strings.Get().ViewAllControls), () => nav.Open(GalleryApp.AllKey))
                        )
                        .Gap(16)
                        .AlignItems(AlignItems.Start)
            )
        );
    }

    /// <summary>
    /// Makes a page: its parts in a column, 36 from the sides and 24 from the top, which scrolls.
    /// </summary>
    /// <param name="parts">The parts.</param>
    /// <returns>The page.</returns>
    public static Element Page(params ReadOnlySpan<Element> parts) =>
        ScrollView(Column(parts).Gap(24).Padding(36, 24, 36, 36).AlignItems(AlignItems.Stretch)).FlexGrow(1);

    /// <summary>
    /// Makes a page's heading in Title3.
    /// </summary>
    /// <param name="text">The heading in the Gallery's words.</param>
    /// <returns>The heading.</returns>
    public static Element Heading(Func<GalleryStrings, string> text)
    {
        IReadOnlySignal<GalleryStrings> strings = GalleryStrings.Use();
        return Styled(Text(() => text(strings.Get())), static t => t.Title3);
    }

    /// <summary>
    /// Gives a text a style of the theme's typography.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="style">Picks the style.</param>
    /// <returns>The text.</returns>
    public static Element Styled(Element text, Func<FluentTypography, FluentTextStyle> style)
    {
        FluentTextStyle s = style(FluentTheme.Current.Use().Get().Typography);
        return text.FontSize(s.FontSize).LineHeight(s.LineHeight).FontWeight(s.Weight);
    }

    private static Element Section(Func<GalleryStrings, string> heading, Element content)
    {
        IReadOnlySignal<GalleryStrings> strings = GalleryStrings.Use();
        return Column(Styled(Text(() => heading(strings.Get())), static t => t.Subtitle2), content).Gap(12);
    }

    // 決定 (Issue #1795, question 2): a tile is the name and a second line, with no picture. The owner's answer:
    // https://github.com/YUKIKEDA/XylemUI/pull/1921#issuecomment-8082164568.
    private static Element GroupTiles(GalleryNavigation nav)
    {
        Element grid = Grid([Track.Repeat(Repeat.AutoFill, Track.MinMax(Track.Px(240), Track.Fr(1)))], []).Gap(8);
        return grid.For(
            Signal.Create(GalleryCatalog.Groups),
            static g => g.Key,
            g =>
            {
                GalleryGroup group = g.Get();
                return Localized(s =>
                    Fluent.CompoundButton(Text(group.Name(s)), s.PartCount(group.Parts.Count), () => nav.Open(group.Key), icon: group.Icons().Regular)
                );
            }
        );
    }

    /// <summary>
    /// Makes the tiles of controls, each of which opens the control's page.
    /// </summary>
    /// <param name="nav">Where the Gallery is.</param>
    /// <param name="parts">The controls.</param>
    /// <returns>The grid of the tiles.</returns>
    public static Element Tiles(GalleryNavigation nav, IReadOnlySignal<IReadOnlyList<GalleryPart>> parts)
    {
        Element grid = Grid([Track.Repeat(Repeat.AutoFill, Track.MinMax(Track.Px(240), Track.Fr(1)))], []).Gap(8);
        return grid.For(
            parts,
            static p => p.Name,
            p =>
            {
                GalleryPart part = p.Get();
                return Localized(s => Tile(part.Name, part.Description(s), () => nav.Open(GalleryApp.KeyOf(part))));
            }
        );
    }

    // A control's tile: its name in Body1Strong over its description in Caption1 (12/16) of colorNeutralForeground2, as WG's
    // ControlItemTemplate puts BodyStrong over Caption (ItemTemplates.xaml lines 38 to 55). The tile fills its cell, so the tiles of a
    // row are as high as the highest, their text at the top (WG's tiles are all 96 high, line 11). A compound button is not used:
    // Fluent gives its second line a line height of its size (useCompoundButtonStyles.styles.ts), meant for one line, and a
    // description wraps.
    private static Element Tile(string name, string description, Action open)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.Current.Use();
        Element text = Column(
                Styled(Text(name), static t => t.Body1Strong),
                Styled(Text(description), static t => t.Caption1).Foreground(Computed.Create(() => theme.Get().Colors.ColorNeutralForeground2))
            )
            .Gap(2)
            .Padding(0, 6)
            .AlignItems(AlignItems.Start)
            .JustifyContent(JustifyContent.Start)
            .WidthFraction(1)
            .HeightFraction(1);
        return Fluent.Button(text, open).HeightFraction(1);
    }

    private static string ThemeLabel(GalleryTheme theme, GalleryStrings strings) =>
        theme switch
        {
            GalleryTheme.Light => strings.ThemeLight,
            GalleryTheme.Dark => strings.ThemeDark,
            _ => strings.UseSystemSetting,
        };

    // A language is named in itself, as WinUI's and Windows' lists of languages name them.
    private static string LanguageLabel(GalleryLanguage language, GalleryStrings strings) =>
        language switch
        {
            GalleryLanguage.Japanese => "日本語",
            GalleryLanguage.English => "English",
            _ => strings.UseSystemSetting,
        };
}
