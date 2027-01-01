using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent transfer of row B2b (design §13.1, "選ぶ組の残り", "Transfer の見た目", and the owner's decisions in Issue #1595's
// comment 7976315851). Fluent v9 and WinUI have no transfer, so its shape is Ant Design 5.29.3's (components/transfer: S is
// style/index.ts, L list.tsx, O operation.tsx, I ListItem.tsx), drawn in Fluent v9's parts and tokens at microsoft/fluentui
// f9720c35 (C is react-card's Card/useCardStyles.styles.ts, B react-button's Button/useButtonStyles.styles.ts, D react-divider's
// Divider/useDividerStyles.styles.ts).
public static partial class Fluent
{
    /// <summary>
    /// Makes a transfer (<see cref="Primitive.Transfer{T, TKey}"/>) drawn from Ant Design's in Fluent v9's tokens: each list in a
    /// frame of 1 in <see cref="FluentColors.ColorNeutralStroke1"/> with the corners 4 over
    /// <see cref="FluentColors.ColorNeutralBackground1"/>; a header 40 high with the "all" check box, the count ("3/10 items", or
    /// "10 items" while none is checked), and the title at its end, over a line of <see cref="FluentColors.ColorNeutralStroke2"/>;
    /// Fluent's search field; the rows of <see cref="ListBox{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, ListBoxOptions{T, TKey}?)"/>
    /// with their check boxes, or, in a one-way target list, with a transparent delete button of 24 at the end; "No items" in
    /// <see cref="FluentColors.ColorNeutralForeground3"/> in a list that shows none; and between the lists two primary buttons of 24
    /// with only an arrow, 4 apart and 8 from the lists, centered. The lists share the width in halves. The options' own values win.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, in their order; both lists show them in it.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="target">The keys of the items in the target list, which the transfer writes.</param>
    /// <param name="textOf">The text of an item, which the search and the type-ahead match.</param>
    /// <param name="row">Makes the content of a row, which the theme's row holds.</param>
    /// <param name="options">The transfer's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The transfer.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Transfer<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<IReadOnlySet<TKey>> target,
        Func<T, string> textOf,
        Func<ListRowLook<T>, Element> row,
        TransferOptions<T>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(row);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        TransferOptions<T> given = options ?? new TransferOptions<T>();
        var enabled = new ListBoxOptions<T, TKey> { IsEnabled = given.IsEnabled };
        var checks = new ListLook<T, TKey>(theme, SelectionMode.Multiple, enabled);

        // A one-way target row has no check and shows no selection: the look of a single list's row, given a row never selected.
        var plain = new ListLook<T, TKey>(theme, SelectionMode.Single, enabled);
        IReadOnlySignal<bool> unselected = Signal.Create(false);
        Func<ListRowLook<T>, Element> checkRows = checks.Rows(row);
        bool oneWay = given.OneWay;
        TransferOptions<T> made = given with
        {
            SearchField = given.SearchField ?? (query => SearchField(query)),
            ScrollBars = given.ScrollBars ?? ScrollBarOptions(),
            RubberBandLook = given.RubberBandLook ?? checks.Options(enabled).RubberBandLook,
            Header = given.Header ?? ((look, value) => TransferHeader(strings, look, value)),
            Panel = given.Panel ?? (look => TransferPanel(theme, strings, look, oneWay && look.Side == TransferSide.Target)),
            Buttons = given.Buttons ?? TransferButtons,
            RemovableRow = given.RemovableRow
                ?? (
                    (look, button) =>
                        plain.Rows(l => Elements.Row(row(l).FlexGrow(1).MinWidth(0), button).AlignItems(AlignItems.Center).Gap(8).FlexGrow(1))(
                            new ListRowLook<T>(look.Item, unselected, look.IsMoving)
                        )
                ),
        };
        return Primitive.Transfer(items, key, target, textOf, checkRows, (look, press) => TransferButton(theme, look, press), made);
    }

    // A button of the transfer: Fluent's small button with only an icon, 24 by 24 (B lines 502 to 507); the two that move are primary
    // as Ant's (O lines 38 to 56) with the 20 px chevrons, and a one-way row's is transparent with the delete icon (I lines 51 to 62).
    private static Element TransferButton(IReadOnlySignal<FluentTheme> theme, TransferButtonLook look, Action press)
    {
        IconGlyph icon = look.Move switch
        {
            TransferMove.ToTarget => FluentIcons.ChevronRight20Regular,
            TransferMove.ToSource => FluentIcons.ChevronLeft20Regular,
            _ => FluentIcons.Delete20Regular,
        };
        Element button = Primitive.Button(Centered(Primitive.Icon(icon, IconSizeOf(ButtonSize.Small))), press);
        ButtonAppearance appearance = look.Move == TransferMove.Remove ? ButtonAppearance.Transparent : ButtonAppearance.Primary;
        ButtonDress.Dress(theme, button, default, appearance, null, ButtonSize.Small, ButtonShape.Rounded, ButtonKind.IconOnly);
        return button;
    }

    // The "all" check box with the count as its label: "3/10 items" while some are checked, "10 items" while none is (L lines 285 to
    // 290).
    private static Element TransferHeader(IReadOnlySignal<PrimitiveStrings> strings, TransferHeaderLook look, Signal<bool?> value) =>
        Checkbox(Elements.Text(() => TransferCount(strings.Get(), look.CheckedCount.Get(), look.Count.Get())), value);

    private static string TransferCount(PrimitiveStrings strings, int checkedCount, int count) =>
        checkedCount > 0 ? strings.TransferCheckedCountLabel(checkedCount, count) : strings.TransferCountLabel(count);

    // The buttons in a column between the lists: 4 apart and 8 from each list, centered (S lines 341 to 348).
    private static Element TransferButtons(TransferButtonsLook look) =>
        (look.ToSource.IsNone ? Elements.Column(look.ToTarget) : Elements.Column(look.ToTarget, look.ToSource))
            .JustifyContent(JustifyContent.Center)
            .Gap(4)
            .Padding(8, 0, 8, 0);

    // A list's frame: 1 in colorNeutralStroke1 with the corners 4 over colorNeutralBackground1 (C lines 165 and 256 to 262; Ant's
    // frame, S lines 149 and 150); the header 40 high, 12 in from the ends, over a line of colorNeutralStroke2 (D lines 92 to 100; S
    // lines 163 to 189), the title at its end; the search field 12 in (S lines 212 to 215); the list; and the text of an empty list
    // in its middle (S lines 295 to 301). A one-way target list, which has no check box, shows its count before its title. The header
    // and the search field keep their heights while the list holds more rows than fit: the list's rows scroll instead.
    private static Element TransferPanel(
        IReadOnlySignal<FluentTheme> theme,
        IReadOnlySignal<PrimitiveStrings> strings,
        TransferPanelLook look,
        bool countOnly
    )
    {
        Element count = default;
        Element header = default;
        if (countOnly)
        {
            IReadOnlySignal<int> shown = look.Count;
            count = Elements.Text(() => strings.Get().TransferCountLabel(shown.Get())).Padding(8, 0, 0, 0);
            header = look.Header.IsNone ? Elements.Row(count) : Elements.Row(count, look.Header);
        }
        else if (!look.Header.IsNone)
        {
            header = Elements.Row(look.Header.FlexGrow(1).MinWidth(0).JustifyContent(JustifyContent.SpaceBetween));
        }

        if (!header.IsNone)
        {
            _ = header
                .AlignItems(AlignItems.Center)
                .JustifyContent(JustifyContent.SpaceBetween)
                .Height(40)
                .FlexShrink(0)
                .Padding(4, 0, 12, 0)
                .Border(new BorderWidths(0, 0, 0, 1), default(Color));
        }

        Element search = look.Search.IsNone ? default : Elements.Box(look.Search).Padding(12).FlexShrink(0);
        IReadOnlySignal<int> number = look.Count;
        Element empty = Elements
            .Column(Elements.Show(Computed.Create(() => number.Get() == 0), () => Elements.Text(() => strings.Get().TransferEmptyLabel)))
            .Absolute(0, 0, 0, 0)
            .JustifyContent(JustifyContent.Center)
            .AlignItems(AlignItems.Center)
            .HitTestVisible(false);
        Element body = Elements.Column(look.List.FlexGrow(1).MinHeight(0), empty).FlexGrow(1).MinHeight(0);
        Element frame = (header.IsNone, search.IsNone) switch
        {
            (true, true) => Elements.Column(body),
            (true, false) => Elements.Column(search, body),
            (false, true) => Elements.Column(header, body),
            _ => Elements.Column(header, search, body),
        };

        // The lists share the width in halves, whatever their contents (decided): the transfer lets each grow from its content. The
        // frame clips what does not fit; the ellipsis comes with row T17's text trimming.
        _ = frame.Border(1, default(Color)).CornerRadius(4).FlexBasis(0).Overflow(Overflow.Clip, Overflow.Clip);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            FluentTextStyle text = t.Typography.Body1;
            _ = frame
                .Background(c.ColorNeutralBackground1)
                .BorderPaint(c.ColorNeutralStroke1)
                .Foreground(c.ColorNeutralForeground1)
                .FontSize(text.FontSize)
                .LineHeight(text.LineHeight)
                .FontWeight(text.Weight);
            _ = empty.Foreground(c.ColorNeutralForeground3);
            if (!header.IsNone)
            {
                _ = header.BorderPaint(c.ColorNeutralStroke2);
            }
        });
        return frame;
    }
}
