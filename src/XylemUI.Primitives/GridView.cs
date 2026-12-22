namespace XylemUI.Primitives;

/// <content>
/// The grid view (design §13.1, "The list and data group", "GridView").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a grid view (design §13.1, "GridView"): a list box whose items are tiles of one size in lines across the axis that
    /// scrolls (<see cref="VirtualOptions.Tiles"/>, design §3.4, "タイルの格子"), made for the tiles that show. Everything a list box
    /// does it does the same (<see cref="ListBox{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, ListBoxOptions{T, TKey}?)"/>):
    /// the selection's modes, the presses, Tab, typing, invoking, the requests to move rows, and its role for assistive technology,
    /// with an item's place and count among the items. Its keys have a context of their own (<see cref="PrimitiveKeyBindings.GridViewContext"/>):
    /// the arrows along a line (left and right in a grid that scrolls down, up and down in one that scrolls across) move to the item
    /// before and after, on to the next line or back to the line before at its ends, and stop at the first and the last item; the
    /// arrows across the lines move to the item of the line before or after whose place in the line is nearest the place the moves
    /// across began at, which they remember until another move or a press, so that a short line's last item is reached and left for
    /// the same place again; a line with no item that can be chosen is passed. Home and End go to the first and the last item, and
    /// PageUp and PageDown a viewport's length of lines at the remembered place. Alt and the arrows along a line ask to move the rows
    /// a place, and across the lines as many places as the focus would move. A rubber band selects the tiles its rectangle meets,
    /// tiles not made included.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the tiles apart.</typeparam>
    /// <param name="items">The items, in the order of the grid.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selection">The selection, whose mode the grid follows.</param>
    /// <param name="tile">Makes the look of a tile; the tile is the node it returns, which the grid makes take the focus.</param>
    /// <param name="tiles">How the tiles are laid out: their number in a line, their lengths, and the spaces. It takes the place of
    /// the <see cref="VirtualOptions.Tiles"/> of <see cref="ListBoxOptions{T, TKey}.Virtual"/>.</param>
    /// <param name="options">Which way the grid scrolls (<see cref="ListBoxOptions{T, TKey}.Orientation"/>), which items can be
    /// chosen, how they are found by typing, what invokes and moves them; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The tiles' options, or the options of <see cref="ListBoxOptions{T, TKey}.Virtual"/> with
    /// them, are a combination a grid of tiles does not take (<see cref="TileLayout"/>).</exception>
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
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(tile);
        ArgumentNullException.ThrowIfNull(tiles);
        RequireScope(nameof(GridView));
        return new ListBoxState<T, TKey>(items, key, selection, tile, options ?? new ListBoxOptions<T, TKey>()).Tiled(tiles).Build();
    }

    /// <summary>
    /// Makes a grid view of the items of a list signal, as
    /// <see cref="GridView{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, TileLayout, ListBoxOptions{T, TKey}?)"/>
    /// does, with the list's keys. A splice of the list costs in proportion to the tiles it changes, as a list box's does.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, in the order of the grid.</param>
    /// <param name="selection">The selection, whose mode the grid follows.</param>
    /// <param name="tile">Makes the look of a tile; the tile is the node it returns, which the grid makes take the focus.</param>
    /// <param name="tiles">How the tiles are laid out.</param>
    /// <param name="options">The grid's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The tiles' options are a combination a grid of tiles does not take.</exception>
    public static Element GridView<T, TKey>(
        ListSignal<T, TKey> items,
        SelectionModel<TKey> selection,
        Func<ListRowLook<T>, Element> tile,
        TileLayout tiles,
        ListBoxOptions<T, TKey>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(tile);
        ArgumentNullException.ThrowIfNull(tiles);
        RequireScope(nameof(GridView));
        return new ListBoxState<T, TKey>(items, items.Key, selection, tile, options ?? new ListBoxOptions<T, TKey>())
            .From(items)
            .Tiled(tiles)
            .Build();
    }

    /// <summary>
    /// Makes a grid view whose items are in groups, each under a header that takes a line of its own (design §13.1, "GridView", G8;
    /// "Group headers"): a header takes no focus and cannot be selected, the keys pass over it, the line before it ends there, and
    /// it stays at the start of the viewport while <see cref="ListBoxOptions{T, TKey}.StickyGroupHeaders"/> is set. Assistive
    /// technology reads each group as a group named by its header, and an item's place and count within its group. The headers
    /// take the place of the tiles' <see cref="TileLayout.FullLine"/>. A grid in groups does not move its rows. Everything else is
    /// as in <see cref="GridView{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, TileLayout, ListBoxOptions{T, TKey}?)"/>.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the tiles apart.</typeparam>
    /// <typeparam name="TGroupKey">The type of a group's key, which tells the headers apart.</typeparam>
    /// <param name="items">The items, in the order of the grid; the items of a group are next to each other.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selection">The selection, whose mode the grid follows.</param>
    /// <param name="tile">Makes the look of a tile; the tile is the node it returns, which the grid makes take the focus.</param>
    /// <param name="group">The function that gives the key of an item's group.</param>
    /// <param name="groupHeader">Makes the look of a group's header from the group's key; its text names the group.</param>
    /// <param name="tiles">How the tiles are laid out.</param>
    /// <param name="options">The grid's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope. A change of the
    /// items that puts a group's items apart is reported to <see cref="ErrorReporting"/>, as a list box's is.</exception>
    /// <exception cref="ArgumentException">The tiles' options are a combination a grid of tiles does not take.</exception>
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
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(tile);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(groupHeader);
        ArgumentNullException.ThrowIfNull(tiles);
        RequireScope(nameof(GridView));
        return new GroupedListBoxState<T, TKey, TGroupKey>(items, key, selection, tile, group, groupHeader, options ?? new ListBoxOptions<T, TKey>())
            .Tiled(tiles)
            .Build();
    }

    /// <summary>
    /// Makes a grid view with groups of the items of a list signal, as
    /// <see cref="GridView{T, TKey, TGroupKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, Func{T, TGroupKey}, Func{TGroupKey, Element}, TileLayout, ListBoxOptions{T, TKey}?)"/>
    /// does, with the list's keys. A splice of the list costs in proportion to the tiles it changes, and decides again only the
    /// headers next to the changed items.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <typeparam name="TGroupKey">The type of a group's key, which tells the headers apart.</typeparam>
    /// <param name="items">The items, in the order of the grid; the items of a group are next to each other.</param>
    /// <param name="selection">The selection, whose mode the grid follows.</param>
    /// <param name="tile">Makes the look of a tile; the tile is the node it returns, which the grid makes take the focus.</param>
    /// <param name="group">The function that gives the key of an item's group.</param>
    /// <param name="groupHeader">Makes the look of a group's header from the group's key; its text names the group.</param>
    /// <param name="tiles">How the tiles are laid out.</param>
    /// <param name="options">The grid's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope. A splice that
    /// puts a group's items apart is reported to <see cref="ErrorReporting"/>.</exception>
    /// <exception cref="ArgumentException">The tiles' options are a combination a grid of tiles does not take.</exception>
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
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(tile);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(groupHeader);
        ArgumentNullException.ThrowIfNull(tiles);
        RequireScope(nameof(GridView));
        GroupedListBoxState<T, TKey, TGroupKey> state = new(
            items,
            items.Key,
            selection,
            tile,
            group,
            groupHeader,
            options ?? new ListBoxOptions<T, TKey>()
        );
        _ = state.FromSpliced(items).Tiled(tiles);
        return state.Build();
    }
}
