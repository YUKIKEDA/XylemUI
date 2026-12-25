using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent column view of row B4's 13d (design §13.1, "列で階層を見せる一覧の値", and the owner's decision in Issue #1323's comment
// 7982251128): the Files app's column layout, built with WinUI, at files-community/Files 8042c6e6, whose rows are the list's of 13a.
// CS is src/Files.App/Views/Layouts/ColumnsLayoutPage.xaml, CL the same folder's ColumnLayoutPage.xaml, and CC its
// ColumnLayoutPage.xaml.cs.
public static partial class Fluent
{
    /// <summary>
    /// Makes a column view (<see cref="Primitive.ColumnView{T, TKey}"/>) drawn as the Files app's columns in Fluent's tokens: each
    /// column 200 wide with a line of 1 in <see cref="FluentColors.ColorNeutralStroke2"/> at its right edge, a preview's too; each
    /// row the list box's row of <see cref="ListBox{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, ListBoxOptions{T, TKey}?)"/>
    /// 8 further in from the column's sides and at least 32 high, as the Files app's rows, with <see cref="FluentIcons.ChevronRight12Regular"/> at 12 in
    /// <see cref="FluentColors.ColorNeutralForeground2"/> after the content of a node with children. The row the path ends at has
    /// the selected ground and the bar; a row of the path before it has the selected ground alone. In high contrast the line is
    /// WindowText and the chevron takes the row's text color. The columns take Fluent's scroll bars; the options' own values win.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="roots">The nodes of the first column, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="children">The function that gives a node's children.</param>
    /// <param name="hasChildren">Whether a node has children.</param>
    /// <param name="path">The keys of the nodes chosen, from a root down.</param>
    /// <param name="textOf">The text of an item, which typing finds it by.</param>
    /// <param name="row">Makes the content of a row, which the theme's row holds.</param>
    /// <param name="options">The view's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The view's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ColumnView<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<IReadOnlyList<TKey>> path,
        Func<T, string> textOf,
        Func<TreeRowLook<T>, Element> row,
        ColumnViewOptions<T>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(hasChildren);
        ArgumentNullException.ThrowIfNull(row);
        var look = new ColumnLook<T, TKey>(FluentTheme.UseForControl(), hasChildren);
        return Primitive.ColumnView(roots, key, children, hasChildren, path, textOf, look.Rows(row), look.Options(options));
    }

    // The Fluent look of one column view: the list's rows with the chevron, and the columns' line.
    private sealed class ColumnLook<T, TKey>(IReadOnlySignal<FluentTheme> theme, Func<T, bool> hasChildren)
        where TKey : notnull
    {
        // CS lines 17 to 23: the BladeItem's Width.
        private const float ColumnWidth = 200;

        // CL lines 350 to 358: the chevron's FontSize.
        private const float ChevronSize = 12;

        private static readonly IReadOnlySignal<bool> NotMoving = Signal.Create(false);

        private readonly ListLook<T, TKey> _rows = new(theme, SelectionMode.Single, null);

        public ColumnViewOptions<T> Options(ColumnViewOptions<T>? options)
        {
            ColumnViewOptions<T> given = options ?? new ColumnViewOptions<T>();
            return given with
            {
                ColumnWidth = given.ColumnWidth ?? ColumnWidth,
                ScrollBars = given.ScrollBars ?? ScrollBarOptions(),
                DressColumn = (column, _) => Dress(column),
            };
        }

        public Func<TreeRowLook<T>, Element> Rows(Func<TreeRowLook<T>, Element> row) =>
            look =>
            {
                Element content = row(look);
                Element chevron = Chevron();
                _ = Effect.Create(() => ThemeLayout.Show(chevron, hasChildren(look.Item.Get())));
                return _rows.ColumnRow(new ListRowLook<T>(look.Item, look.IsSelected, NotMoving), content, look.IsPathEnd!, chevron);
            };

        // A column's line at its right edge (CS lines 20 and 21: BorderThickness 0, 0, 1, 0 in DividerStrokeColorDefaultBrush), which
        // is colorNeutralStroke2; in high contrast WindowText, the brush's high-contrast value (Common_themeresources_any.xaml line 483;
        // the owner's decision in Issue #1095's comment 7998703825).
        private void Dress(Element column)
        {
            _ = column.Border(new BorderWidths(0, 0, 1, 0), default(Color));
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                FluentColors c = t.Colors;
                _ = column.BorderPaint(t.Variant == ThemeVariant.HighContrast ? c.ColorNeutralForeground1 : c.ColorNeutralStroke2);
            });
        }

        // The chevron, shown on a node with children alone and taking no room on the others (CL lines 350 to 358: U+E76C at 12 in
        // TextFillColorSecondaryBrush, loaded for a folder alone, CL line 355); in high contrast it takes the row's text, WindowText or HighlightText on Highlight.
        private Element Chevron()
        {
            Element chevron = Primitive.Icon(FluentIcons.ChevronRight12Regular, ChevronSize);
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                _ = ThemeLayout.Foreground(chevron, t.Variant == ThemeVariant.HighContrast ? null : t.Colors.ColorNeutralForeground2);
            });
            return chevron;
        }
    }
}
