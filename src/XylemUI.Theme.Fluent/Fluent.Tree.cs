using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent tree of row B4's 13b (design §13.1, "ツリーの値", and the owner's decisions in Issue #1095's comments 7973535635 and
// 7973611554). The rows are WinUI's TreeViewItem at microsoft/microsoft-ui-xaml 3f2cbed9, in Fluent 2's tokens through the table of
// row B3's question 10: TR is controls/dev/TreeView/TreeView_themeresources.xaml, TX the same folder's TreeViewItem.xaml, TC its
// TreeViewItem.cpp, and TI its TreeView.idl.
public static partial class Fluent
{
    /// <summary>
    /// Makes a tree (<see cref="Primitive.Tree{T, TKey}"/>) whose rows are drawn as WinUI's TreeView's in Fluent's tokens: each at
    /// least 28 high, its ground 4 in from the sides and 2 from the top and the bottom with the corners 4, subtle while hovered,
    /// pressed, and selected; each level indented by 16; a chevron of 8 that opens and closes a node with children; a bar of 3 by 16
    /// in the brand's color at the ground's start on a selected row, shown and hidden at once. A check box of 16 shows the node's
    /// check in a tree with checks (<see cref="TreeOptions{T, TKey}.Checked"/>), and otherwise whether the row is selected in a
    /// multiple tree, which then shows no bar. A disabled row takes the disabled color of its text, its chevron, and its bar, and is
    /// not dimmed. The tree takes Fluent's scroll bars; the options' own value wins.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the nodes apart in the whole tree.</typeparam>
    /// <param name="roots">The nodes at the top, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="children">The function that gives a node's children, which the tree calls once for a node.</param>
    /// <param name="hasChildren">Whether a node has children before they are read; a node without shows no chevron and keeps its
    /// place.</param>
    /// <param name="expanded">The keys of the open nodes, which the app keeps.</param>
    /// <param name="selection">The selection, whose mode the tree follows.</param>
    /// <param name="textOf">The text of an item, which typing finds it by.</param>
    /// <param name="row">Makes the content of a row, which the theme's row holds.</param>
    /// <param name="options">The tree's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The tree's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Tree<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<IReadOnlySet<TKey>> expanded,
        SelectionModel<TKey> selection,
        Func<T, string> textOf,
        Func<TreeRowLook<T>, Element> row,
        TreeOptions<T, TKey>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(hasChildren);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(row);
        var look = new TreeLook<T, TKey>(FluentTheme.UseForControl(), selection.Mode, hasChildren, options);
        return Primitive.Tree(roots, key, children, hasChildren, expanded, selection, textOf, look.Rows(row), TreeLook<T, TKey>.Options(options));
    }

    private sealed class TreeLook<T, TKey>(
        IReadOnlySignal<FluentTheme> theme,
        SelectionMode mode,
        Func<T, bool> hasChildren,
        TreeOptions<T, TKey>? app
    )
        where TKey : notnull
    {
        // The mark the rows read their hover, press, and focus from.
        private static readonly StateGroup RowGroup = new();

        private readonly Func<T, bool>? _isEnabled = app?.IsEnabled;

        // The box shows the check of a tree with checks, and else the selection of a multiple tree, which then shows no bar (the
        // owner's decision in comment 7973611554).
        private readonly bool _checks = app?.Checked is not null;

        private bool SelectionBox => !_checks && mode == SelectionMode.Multiple;

        public static TreeOptions<T, TKey> Options(TreeOptions<T, TKey>? options)
        {
            TreeOptions<T, TKey> given = options ?? new TreeOptions<T, TKey>();
            return given with { ScrollBars = given.ScrollBars ?? ScrollBarOptions() };
        }

        public Func<TreeRowLook<T>, Element> Rows(Func<TreeRowLook<T>, Element> row) => look => Row(look, row(look));

        // A row (TR and TX): at least 28 high (TR line 41); its ground 4 in from the sides and 2 from the top and the bottom (TR line
        // 38) with the corners 4 (ControlCornerRadius, TX line 10), 3 above and 5 below the content inside it (TR line 39), the
        // content at least 20 high (TR line 43); each level indented by 16 (TC lines 534 to 544), the check box and the chevron
        // included (TX line 131); the chevron of 8 in a box of 12, 14 on each side of it (TI lines 201 to 206, TX lines 143 to 145),
        // its place kept on a node with no children (TC lines 342 to 344); with a check box, Fluent's 16 centered where WinUI's 20 is
        // (32 wide, 10 from the start, TX line 138), and 14 no longer before the chevron, and no padding on the ground, whose height the
        // box's 28 gives (TX lines 103 to 118, TR line 42); the bar of 3 by 16 at the ground's start, centered (TX line 130).
        private Element Row(TreeRowLook<T> look, Element content)
        {
            RowCheck? check = _checks || SelectionBox ? new RowCheck(RowGroup) : null;
            Element closed = Primitive.Icon(FluentIcons.ChevronRight12Regular, 8);
            Element open = Primitive.Icon(FluentIcons.ChevronDown12Regular, 8);
            Element glyphs = Elements.Row(closed, open).Width(12).Height(12).JustifyContent(JustifyContent.Center).AlignItems(AlignItems.Center);
            Element disclosure = Elements
                .Row(glyphs)
                .AlignItems(AlignItems.Center)
                .Padding(check is null ? 14 : 0, 0, 14, 0)
                .Background(new Paint(default(Color)))
                .TreeDisclosure();
            _ = disclosure.AlignSelf(AlignItems.Stretch);
            Element body = Elements.Row(content).AlignItems(AlignItems.Center).MinHeight(20);
            _ = ThemeLayout.Grow(body);
            if (check is { } c)
            {
                if (_checks)
                {
                    _ = c.Box.TreeCheck();
                }

                _ = c.Box.Margin(12, 0, 14, 0);
            }

            Element lineUp = check is { } box ? Elements.Row(box.Box, disclosure, body) : Elements.Row(disclosure, body);
            _ = lineUp.AlignItems(AlignItems.Center).Padding((look.Level - 1) * 16, 0, 0, 0);
            _ = ThemeLayout.Grow(lineUp);
            Element bar = Elements.Box().Width(3).Height(16).CornerRadius(2).Opacity(0);
            Element place = Elements.Column(bar).Absolute(0, 0, null, 0).JustifyContent(JustifyContent.Center).HitTestVisible(false);

            // With a check box the ground has no padding, and the box's height of 28 sets the row's (TX lines 107 and 116, TR line 42).
            Element ground = Elements.Row(lineUp, place).AlignItems(AlignItems.Stretch).CornerRadius(4);
            _ = check is null ? ground.Padding(0, 3, 0, 5) : ground.Padding(0);
            if (check is not null)
            {
                _ = lineUp.MinHeight(28);
            }

            _ = ThemeLayout.Grow(ground);

            // The focus ring lies 1 in from the row's edges, outside the ground, as the list's row (Issue #1800), so that it leaves the
            // bar seen; WinUI's TreeViewItem draws it on the row's edges and 1 beyond them above and below (TX line 11), which the
            // list's clip would cut on its first and last rows.
            Element ring = Elements.Box().Absolute(1, 1, 1, 1).CornerRadius(3).HitTestVisible(false);
            Element root = Elements.Row(ground, ring).MinHeight(28).Padding(4, 2, 4, 2).StateGroup(RowGroup);
            Computed<bool>? disabled = _isEnabled is { } isEnabled ? Computed.Create(() => !isEnabled(look.Item.Get())) : null;
            bool hasBar = !SelectionBox;
            _ = Effect.Create(() =>
            {
                bool opens = hasChildren(look.Item.Get());
                bool expanded = look.IsExpanded.Get();
                _ = ThemeLayout.Show(closed, opens && !expanded);
                _ = ThemeLayout.Show(open, opens && expanded);
            });
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                TreeLooks looks = TreeLooks.Of(t);
                bool selected = look.IsSelected.Get();
                bool off = disabled?.Get() ?? false;
                FluentTextStyle text = t.Typography.Body1;
                _ = root.FontSize(text.FontSize).LineHeight(text.LineHeight).FontWeight(text.Weight);

                // A disabled row keeps its colors under the pointer (TX's Disabled and SelectedDisabled states win).
                TreeLooks.RowColors colors =
                    off ? (selected ? looks.SelectedDisabled : looks.Disabled)
                    : selected ? looks.Selected
                    : looks.Rest;
                PaintStyle still = default;
                PaintStyle hovered =
                    off ? still
                    : selected ? looks.SelectedHovered
                    : looks.Hovered;
                PaintStyle pressed =
                    off ? still
                    : selected ? looks.SelectedPressed
                    : looks.Pressed;
                _ = ground
                    .Background(colors.Ground)
                    .Foreground(colors.Text)
                    .Border(looks.Line, colors.Line)
                    .GroupHovered(RowGroup, hovered)
                    .GroupPressed(RowGroup, pressed);
                _ = ring.GroupFocusVisible(RowGroup, looks.Focus);

                // The bar shows on a selected row at once and does not shrink when pressed (the owner's decision in comment
                // 7973535635; TX lines 19 to 94 set it with no animation).
                _ = bar.Background(off ? looks.DisabledBar : looks.Bar)
                    .Opacity(hasBar && selected ? 1 : 0)
                    .GroupHovered(RowGroup, off ? still : looks.BarHovered)
                    .GroupPressed(RowGroup, off ? still : looks.BarPressed);
                if (check is { } c)
                {
                    bool? value = _checks ? ToValue(look.Check!.Get()) : selected;
                    c.Apply(t, value, off, clear: null, contrast: null, dim: false);
                }
            });
            return root;
        }

        private static bool? ToValue(CheckState state) =>
            state switch
            {
                CheckState.Checked => true,
                CheckState.Unchecked => false,
                _ => null,
            };
    }
}
