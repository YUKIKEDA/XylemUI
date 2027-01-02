using System.Numerics;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent list box and grid view of row B4 (design §13.1, "一覧とデータの組", "テーマ", and the owner's decisions in Issue #1095's
// comments 7947455628, 7947480287, and 7947790230). The rows are WinUI's ListViewItem, the tiles its ItemContainer, and the group
// headers its ListViewHeaderItem, at microsoft/microsoft-ui-xaml 3f2cbed9, in Fluent 2's tokens through the table of row B3's
// question 10: LR is controls/dev/CommonStyles/ListViewItem_themeresources.xaml, LC dxaml/xcp/core/core/elements/
// ListViewBaseItemChrome.cpp, LP dxaml/xcp/dxaml/lib/ListViewBaseItemPresenter_Partial.cpp, IR controls/dev/ItemContainer/
// ItemContainer_themeresources.xaml, IX the same folder's ItemContainer.xaml, and G dxaml/xcp/dxaml/themes/generic.xaml.
public static partial class Fluent
{
    /// <summary>
    /// Makes a list box (<see cref="Primitive.ListBox{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, ListBoxOptions{T, TKey}?)"/>)
    /// whose rows are drawn as WinUI's ListView's in Fluent's tokens: each at least 40 high, its ground 4 in from the sides and 2 from
    /// the top and the bottom with the corners 4, subtle while hovered, pressed, and selected, and a bar of 3 by 16 in the brand's
    /// color at the ground's start on a selected row of a single or an extended list; a check box of 16 at the row's start in a
    /// multiple list. A dragged row takes the pressed ground, the others slide aside over <see cref="FluentMotion.DurationNormal"/>,
    /// a rubber band draws a frame of <see cref="FluentColors.ColorBrandStroke1"/> over a fill of the brand at 20 %, and the list
    /// takes Fluent's scroll bars. The options' own values win.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, in the order of the list.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="selection">The selection.</param>
    /// <param name="row">Makes the content of a row, which the theme's row holds.</param>
    /// <param name="options">The list's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The list's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ListBox<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        SelectionModel<TKey> selection,
        Func<ListRowLook<T>, Element> row,
        ListBoxOptions<T, TKey>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(row);
        var look = new ListLook<T, TKey>(FluentTheme.UseForControl(), selection.Mode, options);
        return Primitive.ListBox(items, key, selection, look.Rows(row), look.Options(options));
    }

    /// <summary>
    /// Makes a list box of the items of a list signal drawn as
    /// <see cref="ListBox{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, ListBoxOptions{T, TKey}?)"/>
    /// draws one.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, in the order of the list.</param>
    /// <param name="selection">The selection.</param>
    /// <param name="row">Makes the content of a row, which the theme's row holds.</param>
    /// <param name="options">The list's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The list's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ListBox<T, TKey>(
        ListSignal<T, TKey> items,
        SelectionModel<TKey> selection,
        Func<ListRowLook<T>, Element> row,
        ListBoxOptions<T, TKey>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(row);
        var look = new ListLook<T, TKey>(FluentTheme.UseForControl(), selection.Mode, options);
        return Primitive.ListBox(items, selection, look.Rows(row), look.Options(options));
    }

    /// <summary>
    /// Makes a list box whose items are in groups
    /// (<see cref="Primitive.ListBox{T, TKey, TGroupKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, Func{T, TGroupKey}, Func{TGroupKey, Element}, ListBoxOptions{T, TKey}?)"/>),
    /// its rows drawn as
    /// <see cref="ListBox{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, ListBoxOptions{T, TKey}?)"/>
    /// draws them and each header as WinUI's ListViewHeaderItem: at least 44 high, its content in
    /// <see cref="FluentTypography.Subtitle2"/> 12 in from the sides and 8 from the top, over a line of
    /// <see cref="FluentColors.ColorNeutralStroke2"/> 8 under it, 4 above the next row, on the list's ground
    /// (<see cref="FluentColors.ColorNeutralBackground1"/>), which hides the rows that scroll under a header that stays.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
    /// <param name="items">The items, in the order of the list; the items of a group are next to each other.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="selection">The selection.</param>
    /// <param name="row">Makes the content of a row, which the theme's row holds.</param>
    /// <param name="group">The function that gives the key of an item's group.</param>
    /// <param name="groupHeader">Makes the content of a group's header, which the theme's header holds.</param>
    /// <param name="options">The list's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The list's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ListBox<T, TKey, TGroupKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        SelectionModel<TKey> selection,
        Func<ListRowLook<T>, Element> row,
        Func<T, TGroupKey> group,
        Func<TGroupKey, Element> groupHeader,
        ListBoxOptions<T, TKey>? options = null
    )
        where TKey : notnull
        where TGroupKey : notnull
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(groupHeader);
        var look = new ListLook<T, TKey>(FluentTheme.UseForControl(), selection.Mode, options);
        return Primitive.ListBox(items, key, selection, look.Rows(row), group, look.Headers(groupHeader), look.Options(options));
    }

    /// <summary>
    /// Makes a list box with groups of the items of a list signal drawn as
    /// <see cref="ListBox{T, TKey, TGroupKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, Func{T, TGroupKey}, Func{TGroupKey, Element}, ListBoxOptions{T, TKey}?)"/>
    /// draws one.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
    /// <param name="items">The items, in the order of the list; the items of a group are next to each other.</param>
    /// <param name="selection">The selection.</param>
    /// <param name="row">Makes the content of a row, which the theme's row holds.</param>
    /// <param name="group">The function that gives the key of an item's group.</param>
    /// <param name="groupHeader">Makes the content of a group's header, which the theme's header holds.</param>
    /// <param name="options">The list's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The list's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ListBox<T, TKey, TGroupKey>(
        ListSignal<T, TKey> items,
        SelectionModel<TKey> selection,
        Func<ListRowLook<T>, Element> row,
        Func<T, TGroupKey> group,
        Func<TGroupKey, Element> groupHeader,
        ListBoxOptions<T, TKey>? options = null
    )
        where TKey : notnull
        where TGroupKey : notnull
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(groupHeader);
        var look = new ListLook<T, TKey>(FluentTheme.UseForControl(), selection.Mode, options);
        return Primitive.ListBox(items, selection, look.Rows(row), group, look.Headers(groupHeader), look.Options(options));
    }

    /// <summary>
    /// Makes a grid view (<see cref="Primitive.GridView{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, TileLayout, ListBoxOptions{T, TKey}?)"/>)
    /// whose tiles are drawn as WinUI's ItemContainer in Fluent's tokens: the corners 4, a subtle fill over the tile while hovered and
    /// pressed, a frame of 3 in the brand's color with a line of 1 of <see cref="FluentColors.ColorNeutralBackground1"/> inside it on
    /// a selected tile, and a check box of 16 at the top right in a multiple grid; the drags, the rubber band, and the scroll bars as
    /// <see cref="ListBox{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, ListBoxOptions{T, TKey}?)"/>
    /// draws them.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, in the order of the grid.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="selection">The selection.</param>
    /// <param name="tile">Makes the content of a tile, which the theme's tile holds.</param>
    /// <param name="tiles">How the tiles are laid out.</param>
    /// <param name="options">The grid's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The tiles' options are a combination a grid of tiles does not take.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element GridView<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        SelectionModel<TKey> selection,
        Func<ListRowLook<T>, Element> tile,
        TileLayout tiles,
        ListBoxOptions<T, TKey>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(tile);
        var look = new ListLook<T, TKey>(FluentTheme.UseForControl(), selection.Mode, options);
        return Primitive.GridView(items, key, selection, look.Tiles(tile), tiles, look.Options(options));
    }

    /// <summary>
    /// Makes a grid view of the items of a list signal drawn as
    /// <see cref="GridView{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, TileLayout, ListBoxOptions{T, TKey}?)"/>
    /// draws one.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, in the order of the grid.</param>
    /// <param name="selection">The selection.</param>
    /// <param name="tile">Makes the content of a tile, which the theme's tile holds.</param>
    /// <param name="tiles">How the tiles are laid out.</param>
    /// <param name="options">The grid's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The tiles' options are a combination a grid of tiles does not take.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element GridView<T, TKey>(
        ListSignal<T, TKey> items,
        SelectionModel<TKey> selection,
        Func<ListRowLook<T>, Element> tile,
        TileLayout tiles,
        ListBoxOptions<T, TKey>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(tile);
        var look = new ListLook<T, TKey>(FluentTheme.UseForControl(), selection.Mode, options);
        return Primitive.GridView(items, selection, look.Tiles(tile), tiles, look.Options(options));
    }

    /// <summary>
    /// Makes a grid view whose items are in groups
    /// (<see cref="Primitive.GridView{T, TKey, TGroupKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, Func{T, TGroupKey}, Func{TGroupKey, Element}, TileLayout, ListBoxOptions{T, TKey}?)"/>),
    /// its tiles drawn as
    /// <see cref="GridView{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, TileLayout, ListBoxOptions{T, TKey}?)"/>
    /// draws them and its headers as the list box's (WinUI's GridViewHeaderItem has the ListViewHeaderItem's sizes, G lines
    /// 103 to 106).
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
    /// <param name="items">The items, in the order of the grid; the items of a group are next to each other.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="selection">The selection.</param>
    /// <param name="tile">Makes the content of a tile, which the theme's tile holds.</param>
    /// <param name="group">The function that gives the key of an item's group.</param>
    /// <param name="groupHeader">Makes the content of a group's header, which the theme's header holds.</param>
    /// <param name="tiles">How the tiles are laid out.</param>
    /// <param name="options">The grid's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The tiles' options are a combination a grid of tiles does not take.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element GridView<T, TKey, TGroupKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        SelectionModel<TKey> selection,
        Func<ListRowLook<T>, Element> tile,
        Func<T, TGroupKey> group,
        Func<TGroupKey, Element> groupHeader,
        TileLayout tiles,
        ListBoxOptions<T, TKey>? options = null
    )
        where TKey : notnull
        where TGroupKey : notnull
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(tile);
        ArgumentNullException.ThrowIfNull(groupHeader);
        var look = new ListLook<T, TKey>(FluentTheme.UseForControl(), selection.Mode, options);
        return Primitive.GridView(items, key, selection, look.Tiles(tile), group, look.Headers(groupHeader), tiles, look.Options(options));
    }

    /// <summary>
    /// Makes a grid view with groups of the items of a list signal drawn as
    /// <see cref="GridView{T, TKey, TGroupKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, Func{T, TGroupKey}, Func{TGroupKey, Element}, TileLayout, ListBoxOptions{T, TKey}?)"/>
    /// draws one.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
    /// <param name="items">The items, in the order of the grid; the items of a group are next to each other.</param>
    /// <param name="selection">The selection.</param>
    /// <param name="tile">Makes the content of a tile, which the theme's tile holds.</param>
    /// <param name="group">The function that gives the key of an item's group.</param>
    /// <param name="groupHeader">Makes the content of a group's header, which the theme's header holds.</param>
    /// <param name="tiles">How the tiles are laid out.</param>
    /// <param name="options">The grid's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The tiles' options are a combination a grid of tiles does not take.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element GridView<T, TKey, TGroupKey>(
        ListSignal<T, TKey> items,
        SelectionModel<TKey> selection,
        Func<ListRowLook<T>, Element> tile,
        Func<T, TGroupKey> group,
        Func<TGroupKey, Element> groupHeader,
        TileLayout tiles,
        ListBoxOptions<T, TKey>? options = null
    )
        where TKey : notnull
        where TGroupKey : notnull
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(tile);
        ArgumentNullException.ThrowIfNull(groupHeader);
        var look = new ListLook<T, TKey>(FluentTheme.UseForControl(), selection.Mode, options);
        return Primitive.GridView(items, selection, look.Tiles(tile), group, look.Headers(groupHeader), tiles, look.Options(options));
    }

    // The Fluent look of one list box or grid view: it wraps the app's rows, tiles, and headers, and fills the options the app left.
    private sealed class ListLook<T, TKey>(IReadOnlySignal<FluentTheme> theme, SelectionMode mode, ListBoxOptions<T, TKey>? app)
        where TKey : notnull
    {
        // ColumnLayoutPage.xaml line 196 of the Files app: the column's ListView has the padding 8, 0, 8, 0. The column's grip lies
        // after the list, inside the 8 at the end, so that the rows end 8 before the column's line as they start 8 after its start.
        private const float ColumnPadding = 8;

        // The least height of a column view's row: the Files app's default (LayoutSizeKindHelper.cs lines 145 to 162).
        private const float ColumnRowHeight = 32;

        // The marks the rows and the tiles read their hover, press, and focus from: one for each kind of part.
        private static readonly StateGroup RowGroup = new();
        private static readonly StateGroup TileGroup = new();

        // A pressed pill is 6 shorter than its 16 (LC lines 2587 to 2604), about its center.
        private static readonly PaintStyle PillPressed = new() { Transform = Matrix3x2.CreateScale(1, 10f / 16) };

        // LP lines 958 to 975: the pill fades in over 83 ms, linear, and scales over 167 ms; one curve for both of its scales here,
        // WinUI's for a press, (0, 0, 0, 1).
        private static readonly TimeSpan PillFade = TimeSpan.FromMilliseconds(83);
        private static readonly TimeSpan PillScale = TimeSpan.FromMilliseconds(167);
        private static readonly Curve PillCurve = Curve.CubicBezier(0, 0, 0, 1);

        private readonly Func<T, bool>? _isEnabled = app?.IsEnabled;

        // The pill shows on a selected row of a single or an extended list, and a multiple list shows a check box instead (LC lines
        // 1617 to 1640).
        private bool HasPill => mode is SelectionMode.Single or SelectionMode.Extended;

        private bool HasCheck => mode == SelectionMode.Multiple;

        public ListBoxOptions<T, TKey> Options(ListBoxOptions<T, TKey>? options)
        {
            ListBoxOptions<T, TKey> given = options ?? new ListBoxOptions<T, TKey>();
            return given with
            {
                ScrollBars = given.ScrollBars ?? ScrollBarOptions(),
                MoveTransition = given.MoveTransition ?? new MoveTransition(FluentMotion.DurationNormal, FluentMotion.CurveEasyEase),
                RubberBandLook = given.RubberBandLook ?? Band,
            };
        }

        public Func<ListRowLook<T>, Element> Rows(Func<ListRowLook<T>, Element> row) => look => Row(look, row(look));

        // A column view's row (design §13.1, "列で階層を見せる一覧の値"): the list's row, the column's padding of 8 at the sides (CL line
        // 196 of the Files app's ColumnLayoutPage.xaml) added to the row's own, the chevron after the content, and the bar only while
        // the row's node ends the path; a row of the path before it keeps the selected ground alone. The row is at least 32 high, the
        // Files app's default row of the columns view (LayoutSizeKindHelper.cs lines 145 to 162, LayoutSettingsService.cs line 354;
        // the owner's decision on Issue #1095), not the list's 40.
        public Element ColumnRow(ListRowLook<T> look, Element content, IReadOnlySignal<bool> pathEnd, Element chevron) =>
            Row(look, content, pathEnd, chevron, ColumnPadding, ColumnPadding - Primitive.ColumnViewGripWidth, ColumnRowHeight);

        public Func<ListRowLook<T>, Element> Tiles(Func<ListRowLook<T>, Element> tile) => look => Tile(look, tile(look));

        public Func<TGroupKey, Element> Headers<TGroupKey>(Func<TGroupKey, Element> header) => k => Header(header(k));

        // The rubber band: a frame of 1 over a fill (decision 4).
        private Element Band()
        {
            Element band = Elements.Box().HitTestVisible(false).Border(1, default(Color));
            _ = Effect.Create(() =>
            {
                ListLooks looks = ListLooks.Of(theme.Get());
                _ = band.Background(looks.BandFill).BorderPaint(looks.BandFrame);
            });
            return band;
        }

        // A row (LR and LC): at least 40 high, or the height given; its ground 4 in from the sides and 2 from the top and the bottom (LC lines 79 and
        // 4002 to 4013) with the corners 4 (LR line 58); the content 16 from the row's start and 12 from its end (LR line 241), so
        // 12 and 8 inside the ground; the pill of 3 at the ground's start, max(16, H − 40) high and centered (LC lines 52 to 58,
        // 1749 to 1757, and 3937 to 3967), over the content (the Overlay mode, DependencyProperty.cpp line 578); the check box of
        // 16 at the row's start in a multiple list, 12 before the content (decision 7).
        private Element Row(
            ListRowLook<T> look,
            Element content,
            IReadOnlySignal<bool>? barShown = null,
            Element after = default,
            float inset = 0,
            float insetEnd = 0,
            float minHeight = 40
        )
        {
            RowCheck? check = HasCheck ? new RowCheck(RowGroup) : null;
            Element body = check is { } c ? Elements.Row(c.Box, content) : Elements.Row(content);
            _ = body.AlignItems(AlignItems.Center).Gap(12).FlexGrow(1).MinWidth(0);
            Element pill = Elements
                .Box()
                .Width(3)
                .PixelThickness(LineAxis.Width)
                .MinHeight(16)
                .CornerRadius(1.5f)
                .Opacity(0)
                .Transition(NodeProperties.Opacity, PillFade, Curve.Linear)
                .Transition(NodeProperties.Transform, PillScale, PillCurve)
                .GroupPressed(RowGroup, PillPressed);

            // The pill takes the ground's height less 18 above and below, and is centered where that is under its 16: the margins
            // are the pill's own, so that a ground under 52 centers the pill and its margins together, and the pill of 16 lies in
            // the ground's middle, 10 from the edges of a list's ground of 36 and 6 from those of a column view's of 28. Padding on
            // the place instead keeps the pill 18 under the ground's top less half its overflow, right for 36 alone.
            _ = pill.FlexGrow(1).MinWidth(0).Margin(0, 18, 0, 18);
            Element place = Elements.Column(pill).Absolute(0, 0, null, 0).JustifyContent(JustifyContent.Center).HitTestVisible(false);
            Element ground = (after.IsNone ? Elements.Row(body, place) : Elements.Row(body, after, place))
                .AlignItems(AlignItems.Center)
                .CornerRadius(4)
                .Padding(12, 0, 8, 0);
            _ = ground.FlexGrow(1).MinWidth(0);

            // The focus ring lies 1 in from the row's edges, outside the ground, so that it leaves the pill seen (Issue #1800: LR line
            // 248's FocusVisualMargin of 1; the ground is 4 in, LC line 79, and the pill at 4 to 7, LC line 58); its corners are the
            // item's 4 less half the margin's two sides (FocusRectManager.cpp lines 68 to 89 and 192 to 211), so 3.
            // The row draws it itself, as an inner ring at an inset of 1 in its corners of 4, which WinUI's FocusRectManager gives too;
            // the corners take 3.4 square pixels each from the row's hit area, where nothing is drawn. A column view's row moves the
            // ring in by its column's padding with the ground, so that the ring keeps 3 outside the ground: its ring has its own left
            // and right insets (ListLooks.ColumnRowFocus), and no row keeps a box for its ring.
            bool column = inset != 0 || insetEnd != 0;
            Element root = Elements.Row(ground).CornerRadius(4).MinHeight(minHeight).Padding(4 + inset, 2, 4 + insetEnd, 2).StateGroup(RowGroup);
            Computed<bool>? disabled = _isEnabled is { } isEnabled ? Computed.Create(() => !isEnabled(look.Item.Get())) : null;
            bool hasPill = HasPill;
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                ListLooks looks = ListLooks.Of(t);
                bool selected = look.IsSelected.Get();
                bool moving = look.IsMoving.Get();
                bool off = disabled?.Get() ?? false;
                FluentTextStyle text = t.Typography.Body1;
                _ = root.FontSize(text.FontSize).LineHeight(text.LineHeight).FontWeight(text.Weight);
                Paint plate =
                    moving ? looks.MovingGround
                    : selected ? looks.SelectedGround
                    : looks.Ground;
                PaintStyle hovered =
                    moving ? looks.Moving
                    : selected ? looks.SelectedHovered
                    : looks.Hovered;
                PaintStyle pressed =
                    moving ? looks.Moving
                    : selected ? looks.SelectedPressed
                    : looks.Pressed;
                _ = ground
                    .Background(plate)
                    .Foreground(selected || moving ? looks.SelectedText : looks.Text)
                    .GroupHovered(RowGroup, hovered)
                    .GroupPressed(RowGroup, pressed);
                _ = root.FocusVisible(column ? looks.ColumnRowFocus : looks.RowFocus);

                // A row that cannot be chosen dims its content to 0.3 (LR line 6) and its pill takes the disabled color; its ground
                // keeps its own, so that nothing is dimmed twice (ListViewBaseItemChrome.cpp lines 3308 to 3326 and 4841).
                _ = body.Opacity(off ? 0.3f : 1);
                _ = pill.Background(off ? looks.DisabledPill : looks.Pill).Opacity(hasPill && (barShown is null ? selected : barShown.Get()) ? 1 : 0);
                check?.Apply(t, selected, off, clear: null, looks.RowCheck);
            });
            return root;
        }

        // A tile (IX and IR): the app's content under a fill of the hover and the press, the corners 4; while selected, a frame of 3
        // and the fill's line of 1 2 in from the edge (IR lines 17 and 57 to 58, IX lines 34 to 75), which the frame of a disabled tile
        // hides, while the line stays (IX lines 103 to 110: DisabledStates collapses PART_SelectionVisual alone, and PART_CommonVisual
        // draws the line); a disabled tile at 0.3 (IR line 54); the check box of 16 4 from the right and the top in a
        // multiple grid (decision 9): WinUI's CheckBox sits 4 from the right and 2 above the top (IR lines 56 and 59 to 60), keeps the
        // MinHeight of 32 of its default style (CheckBox_themeresources.xaml lines 272 and 291), and centers its box of 20 in it, so
        // that the box is 4 from the top; the focus ring over all.
        private Element Tile(ListRowLook<T> look, Element content)
        {
            Element frame = Elements.Box().Absolute(0, 0, 0, 0).Border(3, default(Color)).CornerRadius(4).HitTestVisible(false);
            Element fill = Elements.Box().Absolute(0, 0, 0, 0).Border(1, default(Color)).CornerRadius(4).HitTestVisible(false);
            Element focus = Elements.Box().Absolute(0, 0, 0, 0).CornerRadius(4).HitTestVisible(false);
            RowCheck? check = HasCheck ? new RowCheck(TileGroup) : null;
            Element root = check is { } c
                ? Elements.Column(content, frame, fill, c.Box.Absolute(null, 4, 4, null), focus)
                : Elements.Column(content, frame, fill, focus);

            // WinUI clips the tile to its corners (IX line 11: PART_ContainerRoot has a CornerRadius, which gets a rounded clip,
            // HWCompNodeWinRT.cpp lines 3189 to 3250), so a square picture does not stick out of the frame; the focus ring is an
            // inner ring, and the frame, the fill, and the check box lie inside, so that the clip cuts none of them.
            _ = root.CornerRadius(4).Overflow(Overflow.Clip, Overflow.Clip).StateGroup(TileGroup).Disabled(new PaintStyle { Opacity = 0.3f });
            Computed<bool>? disabled = _isEnabled is { } isEnabled ? Computed.Create(() => !isEnabled(look.Item.Get())) : null;
            bool inset = false;
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                ListLooks looks = ListLooks.Of(t);
                bool selected = look.IsSelected.Get();
                bool moving = look.IsMoving.Get();
                bool off = disabled?.Get() ?? false;
                _ = frame.BorderPaint(looks.TileFrame).Visibility(selected && !off ? Visibility.Visible : Visibility.Hidden);
                PaintStyle tileHovered =
                    moving ? looks.TilePressed
                    : selected ? looks.TileSelectedHovered
                    : looks.TileHovered;
                PaintStyle tilePressed = selected ? looks.TileSelectedPressed : looks.TilePressed;
                _ = fill.Background(moving ? looks.TilePressed.Background ?? looks.TileFill : looks.TileFill)
                    .BorderPaint(
                        selected ? looks.TileInner
                        : moving ? looks.TilePressed.BorderPaint ?? looks.TileFill
                        : looks.TileFill
                    )
                    .GroupHovered(TileGroup, tileHovered)
                    .GroupPressed(TileGroup, tilePressed);
                if (selected != inset)
                {
                    float at = selected ? 2 : 0;
                    _ = fill.Absolute(at, at, at, at);
                    inset = selected;
                }

                _ = focus.GroupFocusVisible(TileGroup, looks.Focus);
                check?.Apply(t, selected, off, looks.CheckGround, looks.TileCheck);
            });
            return root;
        }

        // A group's header (G lines 9448 to 9474 and 103): at least 44 high, its content 12 in from the sides and 8 from the top in
        // subtitle2 (decision 5), over a divider of 1 8 under it, 4 above the next row, on the list's ground.
        private Element Header(Element content)
        {
            Element divider = Elements.Box().Height(1).PixelThickness(LineAxis.Height).Margin(0, 8, 0, 0);
            Element root = Elements.Column(content, divider).MinHeight(44).Padding(12, 8, 12, 0).Margin(0, 0, 0, 4);
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                ListLooks looks = ListLooks.Of(t);
                FluentTextStyle text = t.Typography.Subtitle2;
                _ = root.Background(looks.HeaderGround)
                    .Foreground(looks.HeaderText)
                    .FontSize(text.FontSize)
                    .LineHeight(text.LineHeight)
                    .FontWeight(text.Weight);
                _ = divider.Background(looks.Divider);
            });
            return root;
        }
    }

    // The check box of a row or a tile of a multiple list, which shows whether it is selected, or of a tree's row, which shows its
    // check: Fluent's box of 16 with its colors (CheckLooks), hovered and pressed with the row's mark; a tile's on a ground of its own
    // while not checked; mixed with Fluent's dash.
    private sealed class RowCheck
    {
        private readonly StateGroup _group;
        private readonly GlyphText _check = new(FluentIcons.Checkmark12Filled, 12);
        private readonly GlyphText _dash = new(FluentIcons.Square12Filled, 12);
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private FluentTheme? _theme;
        private bool? _value;
        private Color _mark;
        private bool _flip;
        private bool _drawn;

        public RowCheck(StateGroup group)
        {
            _group = group;
            _one = Mark;
            _other = MarkAgain;
            Box = Elements.Box().Width(16).Height(16).FlexShrink(0).Border(1, default(Color)).Draw(_one).HitTestVisible(false);
        }

        public Element Box { get; }

        // Paints the box for its value (null for mixed): Fluent's check box's colors, or in high contrast the colors given (WinUI's
        // own, which keep the box apart from the Highlight ground of its row). A box whose row is dimmed as a whole keeps its colors
        // while disabled; a tree's row, which is not dimmed, gives `dim` false, and its disabled box takes Fluent's disabled colors.
        public void Apply(FluentTheme theme, bool? value, bool off, Paint? clear, CheckColors? contrast, bool dim = true)
        {
            bool selected = value != false;
            Color mark;
            if (contrast is { } hc)
            {
                PaintStyle still = default;
                _ = Box.Background(
                        off ? (selected ? hc.DisabledCheckedGround : hc.DisabledGround)
                        : selected ? hc.CheckedGround
                        : hc.Ground
                    )
                    .BorderPaint(
                        off ? hc.DisabledBorder
                        : selected ? hc.CheckedBorder
                        : hc.Border
                    )
                    .CornerRadius(theme.Radii.BorderRadiusSmall)
                    .GroupHovered(_group, still)
                    .GroupPressed(_group, still);
                mark = off ? hc.DisabledMark : hc.Mark;
            }
            else
            {
                CheckLooks check = CheckLooks.Of(theme, radio: false, value);
                Paint ground = !selected && clear is { } own ? own : check.Background;
                if (off && !dim)
                {
                    PaintStyle still = default;
                    _ = Box.Background(check.Disabled.Background ?? ground)
                        .BorderPaint(check.Disabled.BorderPaint ?? check.Border)
                        .CornerRadius(theme.Radii.BorderRadiusSmall)
                        .GroupHovered(_group, still)
                        .GroupPressed(_group, still);
                    mark = check.DisabledMark;
                }
                else
                {
                    _ = Box.Background(ground)
                        .BorderPaint(check.Border)
                        .CornerRadius(theme.Radii.BorderRadiusSmall)
                        .GroupHovered(_group, check.Hovered with { Background = selected ? check.Hovered.Background : null })
                        .GroupPressed(_group, check.Pressed with { Background = selected ? check.Pressed.Background : null });
                    mark = check.Mark;
                }
            }

            if (!_drawn || !ReferenceEquals(theme, _theme) || value != _value || mark != _mark)
            {
                (_drawn, _theme, _value, _mark) = (true, theme, value, mark);
                _flip = !_flip;
                _ = Box.Draw(_flip ? _other : _one);
            }
        }

        private void Mark(DrawingContext context, Rect box) => Draw(context, box);

        private void MarkAgain(DrawingContext context, Rect box) => Draw(context, box);

        private void Draw(DrawingContext context, Rect box)
        {
            if (_theme is not null && _value != false)
            {
                (_value == true ? _check : _dash).Draw(context, box.X + 2, box.Y + 2, 12, 12, _mark);
            }
        }
    }
}
