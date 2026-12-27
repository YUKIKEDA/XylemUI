using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery;

/// <summary>
/// A control's page (design §13.3, "部品のページ"): the header, then a card for each sample, each with the sample live and its code
/// folded under it.
/// </summary>
internal static class GalleryPartPage
{
    /// <summary>
    /// Makes the page. The header's button changes the theme of the page's samples alone (<see cref="GalleryNavigation.SamplesVariant"/>),
    /// which goes back when the page is left (Issue #1795, proposal 4).
    /// </summary>
    /// <param name="nav">Where the Gallery is.</param>
    /// <param name="part">The control.</param>
    /// <returns>The page.</returns>
    public static Element Make(GalleryNavigation nav, GalleryPart part)
    {
        Signal<ThemeVariant?> variant = nav.SamplesVariant;
        IReadOnlySignal<FluentTheme> around = FluentTheme.Current.Use();
        Computed<FluentTheme> samples = Computed.Create(() =>
        {
            FluentTheme theme = around.Get();
            return variant.Get() is { } v && theme.Variant != ThemeVariant.HighContrast && theme.Variant != v
                ? FluentTheme.Create(v, theme.Density, theme.Accent)
                : theme;
        });
        void Toggle() => variant.Set(samples.Get().Variant == ThemeVariant.Dark ? ThemeVariant.Light : ThemeVariant.Dark);

        var cards = new Element[part.Samples.Count + 1];
        cards[0] = Header(nav.Settings, part, Toggle);
        for (int i = 0; i < part.Samples.Count; i++)
        {
            cards[i + 1] = Card(part.Samples[i], samples);
        }

        return GalleryPages.Page(cards);
    }

    // The name in Title3, the line of description, then a row of the API's name, the links to the code on GitHub, the button
    // of the samples' theme, and the favorite star (WG's PageHeader).
    private static Element Header(GallerySettings settings, GalleryPart part, Action toggle)
    {
        IReadOnlySignal<GalleryStrings> strings = GalleryStrings.Use();
        IReadOnlySignal<FluentTheme> theme = FluentTheme.Current.Use();
        var favorite = Signal.Create(settings.Favorites.Get().Contains(part.Name));
        _ = Effect.Create(() => settings.SetFavorite(part.Name, favorite.Get()));

        // The star is as narrow as its icon, as WG's favorite toggle (PageHeader.xaml lines 263 to 275): Fluent's toggle button has
        // no icon-only form, and its least width of 96 is for a label.
        Element star = Fluent.Tooltip(
            Fluent
                .ToggleButton(
                    GalleryPages.Localized(s =>
                        Show(
                            favorite,
                            () => Primitive.Icon(FluentIcons.Star20Filled, label: s.RemoveFavorite),
                            () => Primitive.Icon(FluentIcons.Star20Regular, label: s.AddFavorite)
                        )
                    ),
                    favorite
                )
                .MinWidth(32)
                .TestId("part-favorite"),
            () => Text(() => favorite.Get() ? strings.Get().RemoveFavorite : strings.Get().AddFavorite)
        );

        // The links open both the control's own code and the page's samples, as WG's Source menu links "Control source code" and
        // the sample page (Issue #1795, the answer to question 5 on PR #1921).
        // 決定 (the owner's answer on the source links): two links side by side, not WG's drop-down menu.
        // https://github.com/YUKIKEDA/XylemUI/pull/1921#issuecomment-8094029643.
        return Column(
                GalleryPages.Styled(Text(part.Name), static t => t.Title3),
                Text(() => part.Description(strings.Get())),
                Row(
                        GalleryPages
                            .Styled(Text(part.Api), static t => t.Caption1)
                            .Foreground(Computed.Create(() => theme.Get().Colors.ColorNeutralForeground2)),
                        Fluent.HyperlinkButton(Text(() => strings.Get().ControlSource), part.ControlUri),
                        Fluent.HyperlinkButton(Text(() => strings.Get().SampleSource), part.SourceUri),
                        Box().FlexGrow(1),
                        GalleryPages.Localized(s => Fluent.IconButton(FluentIcons.DarkTheme20Regular, s.ToggleTheme, toggle).TestId("part-theme")),
                        star
                    )
                    .Gap(8)
                    .AlignItems(AlignItems.Center)
            )
            .Gap(8);
    }

    // The title in Body1Strong over a box of radius 8 and a stroke of colorNeutralStroke2: the sample on its theme's background,
    // 16 inside, then the folded code (WG's ControlExample).
    // 決定 (Issue #1795, question 12, the padding): the sample, "Source code", and the code start on one left edge, 16 inside.
    // https://github.com/YUKIKEDA/XylemUI/pull/1921#issuecomment-8094029643.
    // 決定 (Issue #1795, question 12): the title in Body1Strong, the corner of 8, colorNeutralStroke2, the code in Consolas, and
    // one frame with one line between the sample and the code.
    // https://github.com/YUKIKEDA/XylemUI/pull/1921#issuecomment-8114125483.
    private static Element Card(GallerySample sample, IReadOnlySignal<FluentTheme> samples)
    {
        IReadOnlySignal<GalleryStrings> strings = GalleryStrings.Use();
        IReadOnlySignal<FluentTheme> theme = FluentTheme.Current.Use();
        FluentTheme now = theme.Get();

        // The header's padding of 16 counts from the expander's outer edge, which lies on the frame's border, and the content's
        // from inside that border: 1 more before the header's text puts it on the sample's and the code's edge.
        // One frame around both: the expander's own border lies on the frame's sides and bottom, 1 outside its box, and its top is
        // the line between the sample and the code; the frame's round corners clip it (WG's ControlExample draws the sample's border
        // without its bottom over the expander's, ControlExample.xaml lines 142 to 150 and 190 to 196).
        Element frame = Column(
                FluentTheme.Current.Provide(samples, () => Sample(sample)),
                Fluent
                    .Expander(Signal.Create(false), Text(() => strings.Get().SourceCode).Margin(1, 0, 0, 0), () => Code(sample))
                    .Margin(-1, 0, -1, -1)
            )
            .CornerRadius(now.Radii.BorderRadiusXLarge)
            .Border(1, now.Colors.ColorNeutralStroke2)
            .Overflow(Overflow.Hidden, Overflow.Hidden);
        _ = Effect.Create(() => frame.BorderPaint(theme.Get().Colors.ColorNeutralStroke2));
        return Column(GalleryPages.Styled(Text(() => sample.Title(strings.Get())), static t => t.Body1Strong), frame).Gap(8);
    }

    // The sample in the theme provided around it, on that theme's background and in its color of text.
    private static Element Sample(GallerySample sample)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.Current.Use();
        float radius = theme.Get().Radii.BorderRadiusXLarge;
        return Column(sample.Make())
            .Padding(16)
            .CornerRadius(new CornerRadii(radius, radius, 0, 0))
            .Background(Computed.Create<Paint>(() => theme.Get().Colors.ColorNeutralBackground1))
            .Foreground(Computed.Create(() => theme.Get().Colors.ColorNeutralForeground1))
            .AlignItems(AlignItems.Start);
    }

    // The code in the expander's content, whose padding of 16 puts it on the sample's left edge.
    private static Element Code(GallerySample sample) =>
        Text(SampleSource.Of(sample)).FontFamily("Consolas").FontSize(13).LineHeight(20).TestId("sample-code");
}
