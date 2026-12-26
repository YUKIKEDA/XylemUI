using XylemUI.Primitives;
using XylemUI.Text;

namespace XylemUI.Theme.Fluent;

// The Fluent cascader (design §13.1, "多段の Select（Cascader）", "Fluent の見た目"). Fluent v9 and WinUI have no cascader; its open
// columns take v9's menu that opens step by step at microsoft/fluentui f9720c35: M is react-menu's
// MenuItem/useMenuItemStyles.styles.ts, MI its MenuItem/useMenuItem.tsx, P its MenuPopover/useMenuPopoverStyles.styles.ts, and DV
// react-divider's Divider/useDividerStyles.styles.ts. The box, the surface, and the options are the select's (Fluent.Select.cs), the
// search field is SearchField's, and the path's rows take the selected look of the tree's rows (Fluent.Tree.cs).
public static partial class Fluent
{
    // P's least and most width (lines 18 and 19), which a column fits its texts between.
    private const float CascaderLeastWidth = 138;
    private const float CascaderMostWidth = 300;

    // The columns' height: Ant Design's dropdownHeight (v5.29.3 cascader/style/columns.ts line 56), which the owner chose on Issue
    // #1595; Fluent has none. A lower window takes the select's limit of four fifths of its height.
    private const float CascaderColumnsHeight = 180;

    // The chevron of a node with children: MI's ChevronRight, or ChevronLeft right to left (lines 16, 17, and 28), 20 by 20 (M lines
    // 121 to 129).
    private const float CascaderChevron = 20;

    // The check mark's place before an option's content, as the select's (SelectRow).
    private const float CascaderCheck = 16;

    /// <summary>
    /// Makes a cascader (<see cref="Primitive.Cascader{T, TKey}"/>) drawn in Fluent's tokens: the box of
    /// <see cref="Select{T}(Signal{T}, IReadOnlyList{T}, Func{T, Element}, SelectOptions{T}?, InputAppearance, InputSize?)"/>, at least
    /// 250 wide, with its chevron and the line of the focus while the list is open; the list 2 below it in the select's surface, at
    /// least as wide as the box. Its columns are 180 high, or four fifths of a lower window, each as wide as its widest text with the
    /// row's marks, between 138 and 300, with no grip, and a line of <see cref="FluentColors.ColorNeutralStroke2"/> before each but the
    /// first. A row is the select's option, with a check mark before the value's last node and
    /// <see cref="FluentIcons.ChevronRight20Regular"/> after a node with children; a node of the path the columns show takes the tree's
    /// selected ground and its bar of 3 by 16 in the brand's color. The search field is <see cref="SearchField"/>, and a result shows
    /// the text the search matched in each node in semibold. The texts of the box, the rows, and the results are cut at their room;
    /// assistive technology reads them whole.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key; the keys of a node's children differ.</typeparam>
    /// <param name="roots">The nodes of the first column, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="children">The function that gives a node's children; the cascader calls it once for a node.</param>
    /// <param name="hasChildren">Whether a node has children before they are read.</param>
    /// <param name="path">The keys of the path chosen, from a root down, written both ways.</param>
    /// <param name="textOf">The text of an item, which the box shows, the search finds, typing finds, and the columns fit.</param>
    /// <param name="row">Makes the content of a row, which the theme's row holds.</param>
    /// <param name="options">The cascader's options; the defaults when <see langword="null"/>. A panel and a result's look the app
    /// gives take the place of the theme's.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size; <see langword="null"/> for the size of the Fluent field around it, else
    /// <see cref="InputSize.Medium"/>.</param>
    /// <returns>The box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Cascader<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<IReadOnlyList<TKey>> path,
        Func<T, string> textOf,
        Func<TreeRowLook<T>, Element> row,
        CascaderOptions<T>? options = null,
        InputAppearance appearance = InputAppearance.Outline,
        InputSize? size = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(hasChildren);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(textOf);
        ArgumentNullException.ThrowIfNull(row);
        var look = new CascaderLook<T, TKey>(FluentTheme.UseForControl(), key, hasChildren, path, textOf, options ?? new CascaderOptions<T>());
        return Primitive.Cascader(roots, key, children, hasChildren, path, textOf, look.Rows(row), look.Options(appearance, size));
    }

    private sealed class CascaderLook<T, TKey>(
        IReadOnlySignal<FluentTheme> theme,
        Func<T, TKey> key,
        Func<T, bool> hasChildren,
        Signal<IReadOnlyList<TKey>> path,
        Func<T, string> textOf,
        CascaderOptions<T> given
    )
        where TKey : notnull
    {
        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        // The mark the rows read their hover, press, and focus from.
        private static readonly StateGroup RowGroup = new();

        private readonly IReadOnlySignal<Locale>? _locale = Localization.Locale.TryUse(out IReadOnlySignal<Locale>? found) ? found : null;

        // The search's text, which the search field's function is given, for the results' matches.
        private Signal<string>? _search;

        public CascaderOptions<T> Options(InputAppearance appearance, InputSize? size)
        {
            InputSize at = InputSizeOf(appearance, size);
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
            IReadOnlySignal<Size>? window = FluentRoot.WindowSize();
            Element box = default;
            return given with
            {
                Trailing = () => OpenChevron(theme, at),
                Dress = (frame, content, _, open) =>
                {
                    box = frame;

                    // The select's least width and hand (Fluent.Select.cs), and the path's text cut at its room with an ellipsis
                    // at its end, as the rows' are (the select's box only clips).
                    _ = frame.MinWidth(SelectWidth).Cursor(CursorKind.Hand);
                    _ = content.Overflow(Overflow.Clip, Overflow.Visible).TextTrimming(TextTrimming.End);
                    dress.Dress(frame, content, default);
                    dress.FocusedWhile(open);
                },
                Placement = SelectPlacement,
                Panel = given.Panel ?? (list => CandidateLook.Surface(theme, list)),
                ScrollBars = ScrollBarOptions(),
                DressColumns = view => DressColumns(view, window, box),
                DressColumn = DressColumn,
                FitColumns = new CascaderColumnFit(CascaderLeastWidth, CascaderMostWidth, Around),
                SearchField = text =>
                {
                    _search = text;
                    return SearchField(text);
                },
                NotFound = NotFound,
                ResultRow = given.ResultRow ?? Result,
            };
        }

        public Func<TreeRowLook<T>, Element> Rows(Func<TreeRowLook<T>, Element> row) => look => Row(look, row(look));

        // The columns' text style, which the columns measure their texts in, and their height: 180, or the select's four fifths of a
        // lower window less the surface's padding, followed while the list is open.
        private void DressColumns(Element view, IReadOnlySignal<Size>? windowSize, Element box)
        {
            float opened = box.IsNone ? 0 : Primitive.WindowHeightOf(box);
            float wrote = -1;
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                FluentTextStyle body = t.Typography.Body1;
                _ = view.FontSize(body.FontSize).LineHeight(body.LineHeight).FontWeight(body.Weight);
                float window = windowSize?.Get().Height ?? opened;
                float down = Math.Max(0, (2 * t.Spacing.SpacingHorizontalXS) - 2);
                float most = window > 0 ? (window * SelectListPart) - down : CascaderColumnsHeight;
                float height = Math.Max(0, Math.Min(CascaderColumnsHeight, most));
                if (height != wrote)
                {
                    wrote = height;
                    _ = view.Height(height);
                }
            });
        }

        // DV's line before each column but the first: strokeWidthThin in colorNeutralStroke2 (lines 96 and 198).
        private void DressColumn(Element column, int depth)
        {
            if (depth == 0)
            {
                return;
            }

            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                _ = column.Border(new BorderWidths(t.Sizes.StrokeWidths.StrokeWidthThin, 0, 0, 0), t.Colors.ColorNeutralStroke2);
            });
        }

        // What a row adds to its text: the option's paddings, its two gaps, the check mark, the chevron, the row's border on the
        // sides, and the column's line.
        private float Around()
        {
            FluentTheme t = theme.Get();
            FluentSpacing s = t.Spacing;
            return (2 * s.SpacingHorizontalS) + (2 * s.SpacingHorizontalXS) + CascaderCheck + CascaderChevron + t.Sizes.StrokeWidths.StrokeWidthThin;
        }

        // A row: the select's option (SelectRow) with the check mark before the value's last node, the content cut at its room, its
        // texts with an ellipsis at their end (the reader still reads them whole, design §4.13), and the chevron after a node with
        // children; a node of the path shown takes the tree's selected ground and bar (Fluent.Tree.cs).
        private Element Row(TreeRowLook<T> look, Element content)
        {
            int depth = look.Level - 1;
            Element mark = Checkmark();
            Element body = Elements
                .Row(content)
                .AlignItems(AlignItems.Center)
                .FlexGrow(1)
                .MinWidth(0)
                .Overflow(Overflow.Clip, Overflow.Visible)
                .TextTrimming(TextTrimming.End);
            Element next = Primitive.Icon(FluentIcons.ChevronRight20Regular, CascaderChevron);
            Element back = Primitive.Icon(FluentIcons.ChevronLeft20Regular, CascaderChevron);
            Element chevron = Elements.Row(next, back).Width(CascaderChevron).Height(CascaderChevron).AlignItems(AlignItems.Center);
            Element bar = Elements.Box().Width(3).PixelThickness(LineAxis.Width).Height(16).CornerRadius(2).Opacity(0);
            Element place = Elements.Column(bar).Absolute(0, 0, null, 0).JustifyContent(JustifyContent.Center).HitTestVisible(false);
            Element option = Elements.Row(mark, body, chevron, place).AlignItems(AlignItems.Center).Cursor(CursorKind.Hand);
            Element row = CandidateLook.RowOf(option).StateGroup(RowGroup);
            Computed<bool> chosen = Computed.Create(() =>
            {
                IReadOnlyList<TKey> keys = path.Get();
                return keys.Count == depth + 1 && Keys.Equals(keys[depth], key(look.Item.Get()));
            });
            Computed<bool> enabled = Computed.Create(() => given.IsEnabled?.Invoke(look.Item.Get()) ?? true);
            _ = Effect.Create(() =>
            {
                bool rtl = _locale is not null && Localization.DirectionOf(_locale.Get()) == Direction.Rtl;
                bool opens = hasChildren(look.Item.Get());
                _ = ThemeLayout.Show(next, !rtl);
                _ = ThemeLayout.Show(back, rtl);
                _ = chevron.Opacity(opens ? 1 : 0);
            });
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                TreeLooks looks = TreeLooks.Of(t);
                bool on = look.IsSelected.Get();
                bool can = enabled.Get();
                float xxs = t.Spacing.SpacingHorizontalXXS;
                _ = mark.Margin(-xxs, 0, xxs, 0).Opacity(chosen.Get() ? 1 : 0);
                CandidateLook.DressOption(t, row, option, can);
                if (on)
                {
                    _ = option
                        .Background(looks.Selected.Ground)
                        .Hovered(can ? looks.SelectedHovered : default)
                        .Pressed(can ? looks.SelectedPressed : default);
                }

                _ = bar.Background(can ? looks.Bar : looks.DisabledBar).Opacity(on ? 1 : 0);
                _ = row.GroupFocusVisible(RowGroup, new PaintStyle { InnerRing = ButtonLooks.FocusRing(t, t.Sizes.StrokeWidths.StrokeWidthThick) });
            });
            return row;
        }

        // A result: the select's option with the joined texts, the part of each node's text the search matched in semibold (the
        // command palette's matches), cut at its room with an ellipsis at its end.
        private Element Result(CascaderResultLook<T> look)
        {
            Element text = Elements.Text((ref NodeTextWriter writer) => WriteResult(ref writer, look));
            Element body = Elements.Row(text).FlexGrow(1).MinWidth(0).Overflow(Overflow.Clip, Overflow.Visible).TextTrimming(TextTrimming.End);
            Element option = Elements.Row(body).AlignItems(AlignItems.Center).Cursor(look.IsEnabled ? CursorKind.Hand : CursorKind.Arrow);
            Element row = CandidateLook.RowOf(option).StateGroup(RowGroup);
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                CandidateLook.DressOption(t, row, option, look.IsEnabled);
                _ = row.GroupFocusVisible(RowGroup, new PaintStyle { InnerRing = ButtonLooks.FocusRing(t, t.Sizes.StrokeWidths.StrokeWidthThick) });
            });
            return row;
        }

        private void WriteResult(ref NodeTextWriter writer, CascaderResultLook<T> look)
        {
            string search = _search?.Get() ?? string.Empty;

            // The weight of the text matched: body1Strong's, fontWeightSemibold.
            var match = new SpanStyle(Font: FontRequest.Default with { Weight = theme.Get().Typography.Body1Strong.Weight });
            for (int i = 0; i < look.Path.Count; i++)
            {
                if (i > 0)
                {
                    writer.Write(given.Separator.AsSpan());
                }

                string node = textOf(look.Path[i]);
                int from = 0;
                while (search.Length > 0 && node.IndexOf(search, from, StringComparison.OrdinalIgnoreCase) is int at and >= 0)
                {
                    writer.Write(node.AsSpan(from, at - from));
                    using (writer.Style(in match))
                    {
                        writer.Write(node.AsSpan(at, search.Length));
                    }

                    from = at + search.Length;
                }

                writer.Write(node.AsSpan(from));
            }
        }

        // The text that tells the search found nothing: an option's padding, in colorNeutralForeground3.
        private Element NotFound(Element text)
        {
            Element box = Elements.Row(text);
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                FluentSpacing s = t.Spacing;
                FluentTextStyle body = t.Typography.Body1;
                _ = box.Padding(s.SpacingHorizontalS, s.SpacingVerticalSNudge, s.SpacingHorizontalS, s.SpacingVerticalSNudge)
                    .FontSize(body.FontSize)
                    .LineHeight(body.LineHeight)
                    .Foreground(t.Colors.ColorNeutralForeground3);
            });
            return box;
        }
    }
}
