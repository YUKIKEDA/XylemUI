using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent table and tree table of row B4's 13c (design §13.1, "表と列のあるツリーの値", and the owner's decision in Issue #1095's
// comment 7977088267). The table is WinUI's TableView at microsoft/microsoft-ui-xaml 3f2cbed9, in Fluent 2's tokens through the table
// of row B3's question 10: BR is controls/dev/TableView/TableView_themeresources.xaml, BX the same folder's TableView.xaml, BW its
// TableViewRow.cpp, and GX and GR controls/dev/ResizeGripper/ResizeGripper.xaml and ResizeGripper_themeresources.xaml.
public static partial class Fluent
{
    /// <summary>
    /// Makes a table (<see cref="Primitive.Table{T, TKey, TColumnKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{IReadOnlyList{TableColumn{T, TColumnKey}}}, SelectionModel{TKey}, TableOptions{T, TKey, TColumnKey}?)"/>)
    /// drawn as WinUI's TableView in Fluent's tokens: a frame of 1 with the corners 4; a header of the secondary text with a line
    /// below and lines between the headers; rows at least 32 high (<see cref="TableStyle.Density"/>), whose cells are 12 in from the
    /// sides, with a line below each and between the cells (<see cref="TableStyle.GridLines"/>); each row's ground 3 in from the sides
    /// and 2 from the top and the bottom with the corners 4, subtle while hovered, pressed, and selected, and a selected row's thin
    /// frame in the brand's color, which shows over 83 ms. In high contrast a row paints no fill, and its frame shows while it is
    /// hovered, pressed, or selected. A header's grip shows a line while it is dragged. The table takes Fluent's scroll bars; the
    /// options' own values win.
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
    /// <param name="items">The items of the rows, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="columns">The columns, in their order across.</param>
    /// <param name="selection">The selection of the rows, whose mode the table follows.</param>
    /// <param name="options">The table's options; the defaults when <see langword="null"/>.</param>
    /// <param name="style">How the table looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The table's frame, which holds the table.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Table<T, TKey, TColumnKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        TableOptions<T, TKey, TColumnKey>? options = null,
        TableStyle? style = null
    )
        where TKey : notnull
        where TColumnKey : notnull
    {
        var look = new TableLook<T, TKey, TColumnKey>(FluentTheme.UseForControl(), style, hasChildren: null);
        return look.Frame(Primitive.Table(items, key, columns, selection, look.Options(options)));
    }

    /// <summary>
    /// Makes a table of the items of a list signal
    /// (<see cref="Primitive.Table{T, TKey, TColumnKey}(ListSignal{T, TKey}, IReadOnlySignal{IReadOnlyList{TableColumn{T, TColumnKey}}}, SelectionModel{TKey}, TableOptions{T, TKey, TColumnKey}?)"/>),
    /// drawn as the other overload's.
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
    /// <param name="items">The items of the rows, in their order.</param>
    /// <param name="columns">The columns, in their order across.</param>
    /// <param name="selection">The selection of the rows, whose mode the table follows.</param>
    /// <param name="options">The table's options; the defaults when <see langword="null"/>.</param>
    /// <param name="style">How the table looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The table's frame, which holds the table.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Table<T, TKey, TColumnKey>(
        ListSignal<T, TKey> items,
        IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        TableOptions<T, TKey, TColumnKey>? options = null,
        TableStyle? style = null
    )
        where TKey : notnull
        where TColumnKey : notnull
    {
        var look = new TableLook<T, TKey, TColumnKey>(FluentTheme.UseForControl(), style, hasChildren: null);
        return look.Frame(Primitive.Table(items, columns, selection, look.Options(options)));
    }

    /// <summary>
    /// Makes a tree with columns (<see cref="Primitive.TreeTable{T, TKey, TColumnKey}"/>) drawn as the Fluent table, whose expander
    /// column's cells start with the row's indent of 16 for each level below the first and a chevron of 12 in a gutter of 24, which a
    /// node without children keeps empty (WinUI's TableView's rows: BX lines 270 to 274 and 532 to 545). The options' own expander
    /// wins.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
    /// <param name="roots">The nodes at the top, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="children">The function that gives a node's children.</param>
    /// <param name="hasChildren">Whether a node has children before they are read; a node without shows no chevron.</param>
    /// <param name="expanded">The keys of the open nodes, which the app keeps.</param>
    /// <param name="columns">The columns, in their order across.</param>
    /// <param name="selection">The selection, whose mode the tree table follows.</param>
    /// <param name="textOf">The text of an item, which typing finds it by.</param>
    /// <param name="options">The tree table's options; the defaults when <see langword="null"/>.</param>
    /// <param name="style">How the tree table looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The tree table's frame, which holds the tree table.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options give <see cref="TableOptions{T, TKey, TColumnKey}.TextOf"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element TreeTable<T, TKey, TColumnKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<IReadOnlySet<TKey>> expanded,
        IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        Func<T, string> textOf,
        TableOptions<T, TKey, TColumnKey>? options = null,
        TableStyle? style = null
    )
        where TKey : notnull
        where TColumnKey : notnull
    {
        ArgumentNullException.ThrowIfNull(hasChildren);
        var look = new TableLook<T, TKey, TColumnKey>(FluentTheme.UseForControl(), style, hasChildren);
        return look.Frame(Primitive.TreeTable(roots, key, children, hasChildren, expanded, columns, selection, textOf, look.Options(options)));
    }

    private sealed partial class TableLook<T, TKey, TColumnKey>(IReadOnlySignal<FluentTheme> theme, TableStyle? style, Func<T, bool>? hasChildren)
        where TKey : notnull
        where TColumnKey : notnull
    {
        // BX line 8 and lines 502 to 508: a row's ground and the selection's frame, 3 in from the sides and 2 from the top and the
        // bottom; the frame shows over 83 ms, linear (BX lines 398 to 400).
        private const float GroundInsetX = 3;
        private const float GroundInsetY = 2;
        private static readonly TimeSpan IndicatorFade = TimeSpan.FromMilliseconds(83);

        // The marks the rows, the headers, and the grips read their hover, press, and focus from.
        private static readonly StateGroup RowGroup = new();
        private static readonly StateGroup HeaderGroup = new();
        private static readonly StateGroup GripGroup = new();

        private readonly TableStyle _style = style ?? new TableStyle();

        // The least height of a row and a header and the cells' padding above and below, by the density (BR lines 194 to 213). The
        // height holds the line below a row and below the header, as WinUI's MinHeight holds the row's border (BX lines 289 to 290):
        // the line's pixel comes out of the padding below, so that a text of body1's line height 20 makes a row of the height, 6 +
        // 20 + 5 + 1 = 32 (WinUI's text cell is 5 + 19 + 7 + 1 with its text padding, BR line 203, and a line of 19); without the
        // horizontal lines the padding below is the whole, so that the spacing does not change with the option.
        private (float Height, float Padding) Metrics =>
            _style.Density switch
            {
                TableDensity.Compact => (24, 2),
                TableDensity.Comfortable => (40, 10),
                _ => (32, 6),
            };

        private bool HorizontalLines => _style.GridLines is TableGridLines.All or TableGridLines.Horizontal;

        private bool VerticalLines => _style.GridLines is TableGridLines.All or TableGridLines.Vertical;

        public TableOptions<T, TKey, TColumnKey> Options(TableOptions<T, TKey, TColumnKey>? options)
        {
            TableOptions<T, TKey, TColumnKey> given = options ?? new TableOptions<T, TKey, TColumnKey>();
            return given with
            {
                Row = given.Row ?? Row,
                Cell = given.Cell ?? Cell,
                HeaderCell = given.HeaderCell ?? HeaderCell,
                HeaderRow = given.HeaderRow ?? HeaderRow,
                Expander = given.Expander ?? (hasChildren is null ? null : Expander),
                ScrollBars = given.ScrollBars ?? ScrollBarOptions(),
            };
        }

        // The table's frame (BX lines 24 to 28, BR line 62): a line of 1 with the corners 4 around the table, which it clips; none
        // with the borderless style (BR lines 244 to 246). The rows' and the headers' text is body1 (BR lines 178 and 180). The table
        // fills the frame and may be lower than its rows (min-height 0), so that its rows' box scrolls within the frame's height and
        // makes only the rows it shows; without it, the table grows to all its rows' height and the frame only clips them (Issue #1883).
        public Element Frame(Element table)
        {
            _ = ThemeLayout.ShrinkingColumn(table.FlexGrow(1).MinWidth(0));
            Element frame = Elements.Column(table).CornerRadius(4).Overflow(Overflow.Clip, Overflow.Clip);
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                TableLooks looks = TableLooks.Of(t);
                FluentTextStyle text = t.Typography.Body1;
                _ = frame.FontSize(text.FontSize).LineHeight(text.LineHeight).FontWeight(text.Weight).Background(looks.Ground);
                _ = frame.Border(_style.Borderless ? 0 : 1, looks.Frame);
            });
            return frame;
        }

        // A row (BX lines 276 to 571): at least the density's height, a line of 1 below it with the horizontal lines (BX line 290),
        // left out in a frame while the row's end meets the frame's bottom (BV lines 1804 to 1845 and 1847 to 2010; the owner's
        // decision in Issue #1095's comment 7994914944). A line left out keeps its pixel, so that the row's height and its content do not move;
        // its ground behind the cells and the selection's frame over them, both inset; every other row's ground the band's with the
        // banded style, from the second (BW line 2564).
        private Element Row(TableRowLook<T> look) => Row(look, focusRing: true);

        // A data grid's row has no focus ring of its own: its current cell draws the ring (GridCell).
        private Element Row(TableRowLook<T> look, bool focusRing)
        {
            // WinUI draws the line over the whole row (BX lines 549 to 554) and insets the ground and the frame from the row's edges;
            // here the line is the row's border, inside which the absolute children are placed, so its pixel comes out of the inset.
            bool lines = HorizontalLines;
            Element details = look.Details;

            // A row with details holds the line below them: the ground and the frame of the selection are the cells' (design §13.1,
            // "行の詳細"), and WCT's selection fills only the cells' band too (DataGrid.xaml line 658).
            float bottom = lines && details.IsNone ? GroundInsetY - 1 : GroundInsetY;
            Element ground = Elements.Box().Absolute(GroundInsetX, GroundInsetY, GroundInsetX, bottom).CornerRadius(4).HitTestVisible(false);
            Element indicator = Elements
                .Box()
                .Absolute(GroundInsetX, GroundInsetY, GroundInsetX, bottom)
                .CornerRadius(4)
                .HitTestVisible(false)
                .Opacity(0)
                .Transition(NodeProperties.Opacity, IndicatorFade, Curve.Linear);

            // The cells' band keeps the height of a row without details, whose line is in it.
            float least = lines && !details.IsNone ? Metrics.Height - 1 : Metrics.Height;
            Element cells = Elements.Column(ground, look.Cells, indicator).MinHeight(least);
            Element surface = details.IsNone ? default : Elements.Column(details);
            Element root = details.IsNone ? cells.StateGroup(RowGroup) : Elements.Column(cells, surface).StateGroup(RowGroup);
            IReadOnlySignal<int>? index = _style.Banded ? look.RowIndex() : null;
            IReadOnlySignal<bool>? meets = lines && !_style.Borderless ? look.MeetsBottom : null;
            _ = Effect.Create(() =>
            {
                TableLooks looks = TableLooks.Of(theme.Get());
                bool selected = look.IsSelected.Get();
                bool band = index is not null && index.Get() % 2 != 0;
                Color rest =
                    selected ? looks.Selected
                    : band ? looks.Band
                    : looks.Ground;
                Color line = meets is not null && meets.Get() ? default : looks.Line;
                _ = root.Foreground(looks.Text).Border(new BorderWidths(0, 0, 0, lines ? 1 : 0), line);
                if (!surface.IsNone)
                {
                    _ = surface.Background(looks.Details);
                }

                _ = ground
                    .Background(rest)
                    .GroupHovered(RowGroup, selected ? looks.SelectedHovered : looks.Hovered)
                    .GroupPressed(RowGroup, selected ? looks.SelectedPressed : looks.Pressed)
                    .GroupFocusVisible(RowGroup, focusRing ? looks.Focus : default);
                _ = indicator
                    .Border(1, looks.Indicator)
                    .Opacity(selected ? 1 : 0)
                    .GroupHovered(RowGroup, selected ? looks.SelectedIndicatorHovered : looks.IndicatorHovered)
                    .GroupPressed(RowGroup, selected ? looks.SelectedIndicatorPressed : looks.IndicatorPressed);
            });
            return root;
        }

        // A cell: its content 12 in from the sides and the density's padding above and below (BR lines 198 to 200), after the lead
        // of a tree table's expander column, which the padding follows (BW lines 1623 to 1636); a line of 1 at its end with the
        // vertical lines, but the last column's in a frame while its end meets the frame's end (BV lines 1742 to 1803; the owner's
        // decision in Issue #1095's comment 7994914944). A line left out keeps its pixel, so that the content does not move.
        private Element Cell(TableCellLook look)
        {
            float padding = Metrics.Padding;
            float below = HorizontalLines ? padding - 1 : padding;
            Element content = Elements.Row(look.Content).AlignItems(AlignItems.Center).Padding(12, padding, 12, below);
            Element cell = look.Lead is { } lead ? Elements.Row(lead, content).AlignItems(AlignItems.Stretch) : content;
            if (look.Lead is not null)
            {
                _ = content.FlexGrow(1).MinWidth(0);
            }

            if (!VerticalLines)
            {
                return cell;
            }

            IReadOnlySignal<bool> isLast = look.IsLast;
            IReadOnlySignal<bool> meets = look.MeetsEnd;
            bool borderless = _style.Borderless;
            _ = Effect.Create(() =>
            {
                TableLooks looks = TableLooks.Of(theme.Get());
                bool leftOut = !borderless && isLast.Get() && meets.Get();
                _ = cell.Border(new BorderWidths(0, 0, 1, 0), leftOut ? default : looks.Line);
            });
            return cell;
        }

        // A column's header (BX lines 97 to 268, BR lines 34 to 46 and 207 to 209): its content in the secondary text, 12 in from the
        // sides; a line of 1 at its end, but the last column's in a frame while its end meets the frame's end (TableView.cpp lines
        // 1625 to 1642 and 1742 to 1803; the owner's decision in Issue #1095's comment 7994914944); the focus ring with the
        // corners 4; the grip's line of 1 at the end while it is dragged (GX lines 29 to 56, GR line 9). A header that cannot sort does
        // not change while hovered or pressed (TableViewColumnHeader.cpp lines 301 to 315). A sorted column's arrow, Arrow Sort Up
        // Lines of 16 in the header's text color at the end, 4 after the content, and its mirror, Arrow Sort Down Lines, while the rows fall
        // (SortIndicator.xaml lines 21 to 60, TableView.xaml lines 244 to 251, TableViewFallbackMetrics.h line 12).
        private Element HeaderCell(TableHeaderLook look)
        {
            // The header row's line below is always drawn, and its pixel comes out of the header's height and padding below.
            float padding = Metrics.Padding;
            Element up = Primitive.Icon(FluentIcons.ArrowSortUpLines16Regular, 16).HitTestVisible(false);
            Element down = Primitive.Icon(FluentIcons.ArrowSortDownLines16Regular, 16).HitTestVisible(false);
            Element arrow = Elements.Row(up, down).Margin(4, 0, 0, 0);
            Element content = (
                look.Filter.IsNone
                    ? Elements.Row(look.Content, Elements.Box().FlexGrow(1), arrow)
                    : Elements.Row(look.Content, Elements.Box().FlexGrow(1), arrow, FilterButton(look.Filter, look.IsFiltered))
            )
                .AlignItems(AlignItems.Center)
                .Padding(12, padding, 12, padding - 1);
            _ = content.FlexGrow(1).MinWidth(0);
            Element separator = Elements.Box().Width(1).PixelThickness(LineAxis.Width).Absolute(null, 0, 0, 0).HitTestVisible(false);
            Element ring = Elements.Box().Absolute(0, 0, 0, 0).CornerRadius(4).HitTestVisible(false);
            Element line = Elements.Box().Width(1).PixelThickness(LineAxis.Width).Absolute(null, 0, 0, 0).HitTestVisible(false);
            _ = ThemeLayout.Append(look.Grip, line).StateGroup(GripGroup);
            Element root = Elements.Row(content, separator, ring, look.Grip).MinHeight(Metrics.Height - 1).StateGroup(HeaderGroup);
            IReadOnlySignal<SortDirection?> sort = look.Sort;
            _ = Effect.Create(() =>
            {
                SortDirection? direction = sort.Get();
                _ = ThemeLayout.Show(up, direction == SortDirection.Ascending);
                _ = ThemeLayout.Show(down, direction == SortDirection.Descending);
            });
            IReadOnlySignal<bool> isLast = look.IsLast;
            IReadOnlySignal<bool> meets = look.MeetsEnd;
            bool borderless = _style.Borderless;
            _ = Effect.Create(() =>
            {
                TableLooks looks = TableLooks.Of(theme.Get());
                _ = root.Foreground(looks.HeaderText);
                _ = ThemeLayout.Show(separator, borderless || !isLast.Get() || !meets.Get());
                _ = separator.Background(looks.Line);
                _ = ring.GroupFocusVisible(HeaderGroup, looks.Focus);
                _ = line.GroupPressed(GripGroup, looks.GripPressed);
            });
            return root;
        }

        // A data grid's filter button at the header's end (design §13.1, "絞り込みの形", the owner's decision on Issue #1822's comment
        // 8296634910): Fluent's subtle button of the small size, which holds the Filter icon of 16 (Fluent.DataGrid's
        // FilterButtonContent, filled while its column filters the rows), 4 after the arrow, as WinUI.TableView's options button
        // stands at the header's end (TableViewColumnHeader.xaml lines 120 to 126); in the brand's foreground while its column
        // filters the rows, where TableView turns its glyph into the funnel (lines 83 to 92).
        private Element FilterButton(Element button, IReadOnlySignal<bool> filtered)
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
                rest: t => filtered.Get() ? new PaintStyle { Foreground = t.Colors.ColorBrandForeground1 } : null
            );
            return button.Margin(4, 0, 0, 0);
        }

        // The header (BX lines 42 to 62, BR lines 34 and 36): the table's ground and a line of 1 below it.
        private Element HeaderRow(Element box)
        {
            Element header = Elements.Column(box);
            _ = Effect.Create(() =>
            {
                TableLooks looks = TableLooks.Of(theme.Get());
                _ = header.Background(looks.Ground).Border(new BorderWidths(0, 0, 0, 1), looks.Line);
            });
            return header;
        }

        // A tree table's expander part (BX lines 270 to 274 and 532 to 545, BW lines 1512 to 1527): the indent of 16 for each level
        // below the first, then a gutter of 24 with the chevron of 12 at its center, empty on a node with no children.
        private Element Expander(TreeRowLook<T> look)
        {
            Element closed = Primitive.Icon(FluentIcons.ChevronRight12Regular, 12);
            Element open = Primitive.Icon(FluentIcons.ChevronDown12Regular, 12);
            Element gutter = Elements
                .Row(closed, open)
                .Width(24)
                .JustifyContent(JustifyContent.Center)
                .AlignItems(AlignItems.Center)
                .Background(new Paint(default(Color)))
                .TreeDisclosure();
            Element part = Elements.Row(gutter).AlignItems(AlignItems.Stretch).Padding((look.Level - 1) * 16, 0, 0, 0);
            Func<T, bool> opens = hasChildren!;
            _ = Effect.Create(() =>
            {
                bool has = opens(look.Item.Get());
                bool expanded = look.IsExpanded.Get();
                _ = ThemeLayout.Show(closed, has && !expanded);
                _ = ThemeLayout.Show(open, has && expanded);
            });
            return part;
        }
    }
}
