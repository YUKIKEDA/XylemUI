using XylemUI.Primitives;
using static XylemUI.Elements;

namespace XylemUI.Theme.Fluent;

// The Fluent tab overview (design §13.1, "タブの一覧"): libadwaita's overview, whose cards are Fluent v9's card.
public static partial class Fluent
{
    /// <summary>
    /// Makes a tab overview (<see cref="Primitive.TabOverview{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Signal{TKey}, Signal{bool}, Func{T, string}, Func{TabCardLook{T}, Element}, Element, TabOverviewOptions{T})"/>)
    /// drawn with Fluent v9's parts (design §13.1, "タブの一覧"): over <see cref="FluentColors.ColorNeutralBackground3"/>, a search
    /// field, one card for each tab, and, with <see cref="TabOverviewOptions{T}.CreateTab"/>, a primary button of
    /// <see cref="FluentIcons.Add20Regular"/> and the text "New tab". A card is Fluent's filled card: the label and the close button
    /// on top, and the picture of the tab's content under them, which reaches the card's border. The selected tab's card takes the
    /// selected look of a card and a border of 2 in <see cref="FluentColors.ColorBrandStroke1"/>.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the tabs apart.</typeparam>
    /// <param name="items">The items, one card for each: the ones of the tabs in <paramref name="child"/>.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selected">The key of the selected tab, written when a card is chosen.</param>
    /// <param name="isOpen">Whether the overview is open, written both ways.</param>
    /// <param name="searchText">The function that gives the text the search looks in, such as the tab's title.</param>
    /// <param name="label">Makes the content of a card's top, its icon and its title, from what
    /// <see cref="DocumentTabStrip{T, TKey}"/> also gives the content of a tab: a node of the current tree with no parent. The theme
    /// places the picture and the close button of the look itself.</param>
    /// <param name="child">The content the overview covers: a node of the current tree with no parent.</param>
    /// <param name="options">The button that makes a tab, and how tabs are closed; neither when <see langword="null"/>. With
    /// <see cref="TabOverviewOptions{T}.IsClosable"/> and <see cref="TabOverviewOptions{T}.CloseRequested"/> a card has a close
    /// button of <see cref="FluentIcons.Dismiss16Regular"/>, unless <see cref="TabOverviewOptions{T}.CloseButton"/> gives another
    /// content; <see cref="TabOverviewOptions{T}.CreateTabIcon"/> takes the place of the new-tab button's icon.</param>
    /// <returns>The box that holds the content and the overview.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="child"/> is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element TabOverview<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> selected,
        Signal<bool> isOpen,
        Func<T, string> searchText,
        Func<TabCardLook<T>, Element> label,
        Element child,
        TabOverviewOptions<T>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(label);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        TabOverviewOptions<T> given = options ?? new TabOverviewOptions<T>();
        Func<Element> closeIcon = given.CloseButton ?? (static () => Primitive.Icon(FluentIcons.Dismiss16Regular));
        Func<Element> createIcon = given.CreateTabIcon ?? (static () => Primitive.Icon(FluentIcons.Add20Regular));
        var dress = new TabOverviewDress(
            static (text, settings) => Column(SearchField(text, settings).WidthFraction(1)).AlignItems(AlignItems.Center),
            click => NewTabButton(theme, createIcon(), click),
            overview => DressOverview(theme, overview),
            (title, hint) => DressEmpty(theme, title, hint),
            static () => ScrollBarOptions()
        );
        return Primitive.DressedTabOverview(
            items,
            key,
            selected,
            isOpen,
            searchText,
            look => TabCard(theme, look, label),
            child,
            given with
            {
                // As high as the icon of a small button, 20, so that the button is 24 square with the smaller cross in it.
                CloseButton = () => Centered(closeIcon()).MinHeight(20),
            },
            dress
        );
    }

    private static void DressOverview(IReadOnlySignal<FluentTheme> theme, Element overview) =>
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            _ = overview
                .Background(t.Colors.ColorNeutralBackground3)
                .Foreground(t.Colors.ColorNeutralForeground1)
                .Padding(t.Spacing.SpacingHorizontalL)
                .Gap(t.Spacing.SpacingVerticalM);
        });

    // The title and the hint, as a status page's title and description.
    private static void DressEmpty(IReadOnlySignal<FluentTheme> theme, Element title, Element hint) =>
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentTextStyle large = t.Typography.Subtitle1;
            FluentTextStyle body = t.Typography.Body1;
            _ = title.FontSize(large.FontSize).LineHeight(large.LineHeight).FontWeight(large.Weight).Foreground(t.Colors.ColorNeutralForeground1);
            _ = hint.FontSize(body.FontSize).LineHeight(body.LineHeight).FontWeight(body.Weight).Foreground(t.Colors.ColorNeutralForeground2);
        });

    private static Element NewTabButton(IReadOnlySignal<FluentTheme> theme, Element icon, Action click)
    {
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        Element row = Centered(icon, Elements.Text(() => strings.Get().NewTabButtonLabel));
        Element button = Primitive.Button(row, click);
        ButtonDress.Dress(
            theme,
            button,
            row,
            ButtonAppearance.Primary,
            null,
            ButtonSize.Medium,
            ButtonShape.Rounded,
            ButtonKind.ContentWithIcon,
            joinable: false
        );
        return button;
    }

    // One card. The root takes the focus, the press, and the states of the overview; the surface, which clips the picture to its
    // corners, follows them; the frame, the selected card's border, lies over the picture, whose look cannot tell where it ends.
    private static Element TabCard<T>(IReadOnlySignal<FluentTheme> theme, TabCardLook<T> look, Func<TabCardLook<T>, Element> label)
    {
        const float Pad = 12;

        // The label's box clips and does not scroll, so that it is no scroll viewer and the card takes its name from the label.
        Element title = Row(label(look)).AlignItems(AlignItems.Center).FlexGrow(1).FlexBasis(0).MinWidth(0).Overflow(Overflow.Clip, Overflow.Visible);
        Element top = look.CloseButton is { } close ? Row(title, close) : Row(title);
        _ = top.AlignItems(AlignItems.Center).MinHeight(24);
        if (look.CloseButton is { } button)
        {
            ButtonDress.Dress(
                theme,
                button,
                default,
                ButtonAppearance.Subtle,
                null,
                ButtonSize.Small,
                ButtonShape.Rounded,
                ButtonKind.IconOnly,
                joinable: false,
                rest: t => look.IsSelected.Get() ? CloseOnHighlight(t) : null
            );
        }

        Element surface = Column(top, look.Thumbnail);
        Element frame = Box().Absolute(0, 0, 0, 0).HitTestVisible(false);
        Element root = Column(surface, frame);
        var group = new StateGroup();
        _ = root.StateGroup(group);
        _ = frame.Visibility(Computed.Create(() => look.IsSelected.Get() ? Visibility.Visible : Visibility.Hidden));

        // A shadow is no part of a pseudo-state's look, so the hover is followed by the pointer's enter and leave, as a card's.
        Signal<bool> hovered = Signal.Create(false);
        _ = root.On(PointerEventKind.Enter, EventPhase.Bubble, (in PointerEvent _) => hovered.Set(true))
            .On(PointerEventKind.Leave, EventPhase.Bubble, (in PointerEvent _) => hovered.Set(false));

        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentTextStyle text = t.Typography.Body1Strong;
            float stroke = t.Sizes.StrokeWidths.StrokeWidthThin;
            float thick = t.Sizes.StrokeWidths.StrokeWidthThick;
            float radius = t.Radii.BorderRadiusMedium;

            // The border takes its width from the padding, and the picture reaches the border's inside (Fluent.Card).
            float inside = Pad - stroke;
            CardLooks looks = CardLooks.Of(t, CardAppearance.Filled, selectable: true, look.IsSelected.Get());
            _ = title.FontSize(text.FontSize).LineHeight(text.LineHeight).FontWeight(text.Weight);
            _ = top.Gap(t.Spacing.SpacingHorizontalS);
            _ = look.Thumbnail.Margin(-inside, 0, -inside, -inside);
            _ = surface
                .Gap(Pad)
                .Padding(inside)
                .Border(stroke, looks.Border)
                .CornerRadius(radius)
                .Overflow(Overflow.Clip, Overflow.Clip)
                .Background(looks.Background)
                .Foreground(looks.Foreground)
                .GroupHovered(group, looks.Hovered!.Value)
                .GroupPressed(group, looks.Pressed!.Value);
            if (look.CloseButton is { } closing)
            {
                PaintStyle? lit = CloseOnHighlight(t);
                Primitive.GroupHoveredAndPressed(closing, group, lit, lit);
            }

            _ = frame.Border(thick, t.Colors.ColorBrandStroke1).CornerRadius(radius);
            _ = root.CornerRadius(radius).FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(t, thick) });
        });
        _ = Effect.Create(() =>
        {
            FluentShadows shadows = theme.Get().Shadows;
            FluentShadow shadow = hovered.Get() ? shadows.Shadow8 : shadows.Shadow4;
            _ = root.Shadow(shadow.Ambient);
            _ = surface.Shadow(shadow.Key);
        });
        return root;
    }

    // The close button's colors on a card that is Highlight, as the selected one and a hovered or pressed one are in high contrast;
    // null in the other variants. The button's ButtonText could not be read there, so the cross and the frame take HighlightText over
    // no fill, as a document tab's close button does in a hovered tab (DocumentTabLooks.CloseInHoveredTab). The button's own hover and
    // press, Highlight on HighlightText, lie over these. ButtonLooks tells which token holds HighlightText.
    private static PaintStyle? CloseOnHighlight(FluentTheme theme) =>
        theme.Variant == ThemeVariant.HighContrast
            ? new PaintStyle
            {
                Background = theme.Colors.ColorTransparentBackground,
                BorderPaint = theme.Colors.ColorNeutralForeground1Hover,
                Foreground = theme.Colors.ColorNeutralForeground1Hover,
            }
            : null;
}
