using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent tree selects (design §13.1, "Fluent のツリーから選ぶ Select"). Fluent v9 has no tree select: the box is the select's
// (Fluent.Select.cs, Fluent v9's Dropdown), the open list the select's surface and height with the rows of the Fluent tree
// (Fluent.Tree.cs), and the tags the token field's chips (Fluent.Candidates.cs, Fluent v9's TagPicker), as Ant Design's tree select
// takes its select's box and tags (rc-select v14.16.8's MultipleSelector.tsx).
public static partial class Fluent
{
    /// <summary>
    /// Makes a tree select that chooses one node
    /// (<see cref="Primitive.TreeSelect{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Func{T, IReadOnlySignal{IReadOnlyList{T}}}, Func{T, bool}, Signal{TKey}, Func{T, string}, Func{TreeRowLook{T}, Element}, TreeSelectOptions{T, TKey}?)"/>)
    /// drawn as <see cref="Select{T}(Signal{T}, IReadOnlyList{T}, Func{T, Element}, SelectOptions{T}?, InputAppearance, InputSize?)"/>:
    /// the select's box and chevron, and its list's surface, 2 below the box, as wide as the box at least and at most four fifths of
    /// the window high, or the app's <see cref="TreeSelectOptions{T, TKey}.MaxDropDownHeight"/>; the rows are
    /// <see cref="Tree{T, TKey}"/>'s, the value's or the active one with the bar. The text a search finds nothing with is Body1 in
    /// <see cref="FluentColors.ColorNeutralForeground2"/>.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the nodes apart in the whole tree.</typeparam>
    /// <param name="roots">The nodes at the top, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="children">The function that gives a node's children; the select calls it once for a node.</param>
    /// <param name="hasChildren">Whether a node has children before they are read.</param>
    /// <param name="value">The key of the node chosen, written both ways.</param>
    /// <param name="textOf">The text of an item, which the box shows, the search finds, and typing finds.</param>
    /// <param name="row">Makes the content of a row, which the theme's row holds.</param>
    /// <param name="options">Whether the select searches, which nodes can be chosen, and the list's look and height; the defaults when
    /// <see langword="null"/>. A panel and a height the app gives take the place of the theme's.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size; <see langword="null"/> for the size of the Fluent field around it, else
    /// <see cref="InputSize.Medium"/>.</param>
    /// <returns>The box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element TreeSelect<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<TKey> value,
        Func<T, string> textOf,
        Func<TreeRowLook<T>, Element> row,
        TreeSelectOptions<T, TKey>? options = null,
        InputAppearance appearance = InputAppearance.Outline,
        InputSize? size = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(hasChildren);
        ArgumentNullException.ThrowIfNull(row);
        var look = new TreeSelectLook<T, TKey>(options, appearance, size, hasChildren, many: false);
        return Primitive.TreeSelect(roots, key, children, hasChildren, value, textOf, look.Rows(row), look.Options);
    }

    /// <summary>
    /// Makes a tree select that checks many nodes
    /// (<see cref="Primitive.TreeMultiSelect{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Func{T, IReadOnlySignal{IReadOnlyList{T}}}, Func{T, bool}, Signal{IReadOnlySet{TKey}}, Func{T, string}, Func{TreeRowLook{T}, Element}, Func{T, Element}, TreeSelectOptions{T, TKey}?)"/>)
    /// drawn as <see cref="TreeSelect{T, TKey}"/>, with the tree's check boxes, and its tags as
    /// <see cref="TokenField{T}"/>'s chips, filled, or outline in a box of <see cref="InputAppearance.FilledDarker"/>, 4 apart: each
    /// with <see cref="FluentIcons.Dismiss12Regular"/>, which unchecks its node, unless the node cannot be chosen. The count of the rest
    /// is in a chip of its own with no button.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="roots">The nodes at the top, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="children">The function that gives a node's children; the select calls it once for a node.</param>
    /// <param name="hasChildren">Whether a node has children before they are read.</param>
    /// <param name="checkedKeys">The keys of the checked nodes, written both ways.</param>
    /// <param name="textOf">The text of an item, which the search finds and typing finds.</param>
    /// <param name="row">Makes the content of a row, which the theme's row holds.</param>
    /// <param name="tag">Makes the content of a checked node's tag, which the theme's chip holds.</param>
    /// <param name="options">Which checked nodes show, whether the select searches, which nodes can be chosen, and the list's look and
    /// height; the defaults when <see langword="null"/>. A panel and a height the app gives take the place of the theme's.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size; <see langword="null"/> for the size of the Fluent field around it, else
    /// <see cref="InputSize.Medium"/>.</param>
    /// <returns>The box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum, or the most tags is less than
    /// 0.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element TreeMultiSelect<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<IReadOnlySet<TKey>> checkedKeys,
        Func<T, string> textOf,
        Func<TreeRowLook<T>, Element> row,
        Func<T, Element> tag,
        TreeSelectOptions<T, TKey>? options = null,
        InputAppearance appearance = InputAppearance.Outline,
        InputSize? size = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(hasChildren);
        ArgumentNullException.ThrowIfNull(checkedKeys);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(tag);
        var look = new TreeSelectLook<T, TKey>(options, appearance, size, hasChildren, many: true);
        return Primitive.TreeMultiSelect(roots, key, children, hasChildren, checkedKeys, textOf, look.Rows(row), tag, look.Options);
    }

    // The options of a tree select the theme dresses: the select's box and chevron, the select's surface and height around the tree,
    // the tree's rows, and the token field's chips.
    private sealed class TreeSelectLook<T, TKey>
        where TKey : notnull
    {
        private readonly TreeLook<T, TKey> _rows;

        public TreeSelectLook(TreeSelectOptions<T, TKey>? options, InputAppearance appearance, InputSize? size, Func<T, bool> hasChildren, bool many)
        {
            InputSize at = InputSizeOf(appearance, size);
            TreeSelectOptions<T, TKey> given = options ?? new TreeSelectOptions<T, TKey>();
            IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
            var dress = new InputDress(
                theme,
                appearance,
                InputDress.Shape.Select,
                at,
                leading: false,
                trailing: true,
                FieldContext.Current.Use(),
                invalid: null
            );

            // The tree's rows: the check boxes of a tree with checks in a select of many, which the rows read from their look, and the
            // bar on the value's or the active row. The set only tells the rows' look that the tree has checks.
            _rows = new TreeLook<T, TKey>(
                theme,
                SelectionMode.Single,
                hasChildren,
                new TreeOptions<T, TKey>
                {
                    Checked = many ? Signal.Create<IReadOnlySet<TKey>>(new HashSet<TKey>()) : null,
                    IsEnabled = given.IsEnabled,
                }
            );
            float? height = given.HasMaxDropDownHeight ? given.MaxDropDownHeight : null;
            IReadOnlySignal<Size>? window = FluentRoot.WindowSize();
            bool outline = appearance == InputAppearance.FilledDarker;
            Element box = default;
            Options = given with
            {
                Trailing = () => OpenButton(theme, Primitive.Icon(ChevronGlyph(at)), at),
                Dress = (frame, content, placeholder, open) =>
                {
                    box = frame;
                    _ = frame.MinWidth(SelectWidth).Cursor(CursorKind.Hand);
                    dress.Dress(frame, content, placeholder);
                    dress.FocusedWhile(open);
                },
                Placement = SelectPlacement,
                TreeDress = tree => FollowListRoom(theme, window, box, tree, height, given.Panel is not null, matchBox: true),
                Panel = given.Panel ?? (list => CandidateLook.Surface(theme, list)),
                ScrollBars = ScrollBarOptions(),
                ChipsDress = row => TreeSelectChips(theme, row),
                RemoveContent = () => Primitive.Icon(FluentIcons.Dismiss12Regular),
                Chip = (_, content, remove) =>
                    TokenChip(
                        theme,
                        content,
                        remove.IsNone ? Elements.Box().Width(5) : TokenRemove(theme, remove, large: false),
                        large: false,
                        outline
                    ),
                Rest = text => TokenChip(theme, text, Elements.Box().Width(5), large: false, outline),
                EmptyDress = text => TreeSelectEmpty(theme, text),
            };
        }

        public TreeSelectOptions<T, TKey> Options { get; }

        public Func<TreeRowLook<T>, Element> Rows(Func<TreeRowLook<T>, Element> row) => _rows.Rows(row);
    }

    // The rows of a tree select of many's box: the chips spacingHorizontalXS apart, as the token field's (TokenChips), with no room
    // above and below them, which the select's box gives.
    private static void TreeSelectChips(IReadOnlySignal<FluentTheme> theme, Element row) =>
        _ = Effect.Create(() => _ = row.Gap(theme.Get().Spacing.SpacingHorizontalXS).AlignItems(AlignItems.Center));

    // The text a search finds nothing with: Body1 in colorNeutralForeground2, as the tab overview's hint, with 16 at the sides, where a
    // row's text at the top level starts without a check box, and 6 above and below.
    private static void TreeSelectEmpty(IReadOnlySignal<FluentTheme> theme, Element text) =>
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentTextStyle body = t.Typography.Body1;
            _ = text.FontSize(body.FontSize)
                .LineHeight(body.LineHeight)
                .FontWeight(body.Weight)
                .Foreground(t.Colors.ColorNeutralForeground2)
                .Padding(16, 6, 16, 6);
        });
}
