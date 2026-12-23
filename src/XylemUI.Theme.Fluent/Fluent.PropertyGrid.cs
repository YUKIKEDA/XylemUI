using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent property grid of row B4's 13f (design §13.1, "PropertyGrid の値", and the owner's decision in Issue #1095's comment
// 7983177074 and the later decisions there): each item's row is a settings row (SettingsCard), the categories' headers are the
// section headers of the Windows Community Toolkit's settings page, and the rows are 4 apart, as that page sets
// SettingsCardSpacing (CommunityToolkit/Windows 73f08346, components/SettingsControls/samples/SettingsPageExample.xaml lines 14
// to 24).
public static partial class Fluent
{
    /// <summary>
    /// Makes a property grid (<see cref="Primitive.PropertyGrid{TKey}(IReadOnlySignal{IReadOnlyList{PropertyItem}}, Func{PropertyItem, TKey}, PropertyGridOptions?)"/>)
    /// in Fluent's looks: each item's row is a settings row (<see cref="SettingsCard"/>) that is not a button, 4 above the next, with
    /// the "Reset to default" button 4 after the name, a subtle small button of <see cref="FluentIcons.ArrowReset20Regular"/>;
    /// each category's header is a settings page's section header, <see cref="FluentTypography.Body1Strong"/> 30 below what is
    /// above it and 6 above its first row, the 30 and the 6 on the list's ground, also while it stays at the list's start; the
    /// search field is <see cref="SearchField"/>, 12 above the list; the text shown while nothing matches is
    /// <see cref="FluentTypography.Body1"/> in <see cref="FluentColors.ColorNeutralForeground3"/>
    /// with the padding <see cref="FluentSpacing.SpacingVerticalM"/> and <see cref="FluentSpacing.SpacingHorizontalM"/>; the list
    /// takes Fluent's scroll bars. The options' own values win.
    /// </summary>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, in the order of the grid; the items of a category are next to each other.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="options">The grid's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, there is no
    /// current scope, or the calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element PropertyGrid<TKey>(
        IReadOnlySignal<IReadOnlyList<PropertyItem>> items,
        Func<PropertyItem, TKey> key,
        PropertyGridOptions? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        return Primitive.PropertyGrid(items, key, new GridLook<TKey>(FluentTheme.UseForControl()).Options(options));
    }

    /// <summary>
    /// Makes a property grid of the items of a list signal drawn as
    /// <see cref="PropertyGrid{TKey}(IReadOnlySignal{IReadOnlyList{PropertyItem}}, Func{PropertyItem, TKey}, PropertyGridOptions?)"/>
    /// draws one.
    /// </summary>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, in the order of the grid; the items of a category are next to each other.</param>
    /// <param name="options">The grid's options; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, there is no
    /// current scope, or the calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element PropertyGrid<TKey>(ListSignal<PropertyItem, TKey> items, PropertyGridOptions? options = null)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        return Primitive.PropertyGrid(items, new GridLook<TKey>(FluentTheme.UseForControl()).Options(options));
    }

    // The Fluent look of one property grid: the options' looks the app left.
    private sealed class GridLook<TKey>(IReadOnlySignal<FluentTheme> theme)
        where TKey : notnull
    {
        // SettingsPageExample.xaml lines 14 and 15: SettingsCardSpacing, the room between the cards.
        private const float RowSpacing = 4;

        // SettingsPageExample.xaml lines 17 to 24: the section header's margin, 1,30,0,6.
        private const float HeaderStart = 1;
        private const float HeaderAbove = 30;
        private const float HeaderBelow = 6;

        public PropertyGridOptions Options(PropertyGridOptions? options)
        {
            PropertyGridOptions given = options ?? new PropertyGridOptions();
            return given with
            {
                Row = given.Row ?? Row,
                ResetButton = given.ResetButton ?? Reset,
                CategoryHeader = given.CategoryHeader ?? Header,
                SearchField = given.SearchField ?? Search,
                NoResults = given.NoResults ?? NoResults,
                ScrollBars = given.ScrollBars ?? ScrollBarOptions(),
            };
        }

        // An item's row: a settings row's body in a settings row's frame, not a button, 4 above the next row.
        private Element Row(PropertyRowLook parts)
        {
            var dress = new SettingsDress(theme, nested: false);
            Element row = Elements.Box(dress.PropertyRow(parts));
            dress.Frame(row, clickable: false, item: false);
            return row.Margin(0, 0, 0, RowSpacing);
        }

        // A category's header: the settings page's section header (SettingsPageExample.xaml lines 17 to 24), BodyStrong, with no
        // line. The 30 above and the 6 under the text are in the header's box, on the list's ground, so that the rows going under a
        // header that stays at the list's start do not show through: the list keeps a row's margin when it holds the row there, and a
        // margin of 30 would leave a band the rows show through above the text. The first category's header is 30 below the search
        // field's 12, and a header that stays shows the 30 above its text too. The 4 of the stack's spacing is under it, as under
        // each row.
        private Element Header(string category)
        {
            Element header = Elements.Column(Elements.Text(category)).Padding(HeaderStart, HeaderAbove, 0, HeaderBelow).Margin(0, 0, 0, RowSpacing);
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                ListLooks looks = ListLooks.Of(t);
                FluentTextStyle text = t.Typography.Body1Strong;
                _ = header
                    .Background(looks.HeaderGround)
                    .Foreground(looks.HeaderText)
                    .FontSize(text.FontSize)
                    .LineHeight(text.LineHeight)
                    .FontWeight(text.Weight);
            });
            return header;
        }

        // The reset button: a subtle small button of the reset arrow alone, in the grid's button, whose empty box holds the icon.
        private Element Reset(Element button)
        {
            Element icon = Centered(Primitive.Icon(FluentIcons.ArrowReset20Regular, IconSizeOf(ButtonSize.Small)));
            _ = ThemeLayout.CloseFace(button, icon);
            ButtonDress.Dress(theme, button, default, ButtonAppearance.Subtle, null, ButtonSize.Small, ButtonShape.Rounded, ButtonKind.IconOnly);
            return button;
        }

        // The search field, 12 above the list (spacingVerticalM).
        private Element Search(Signal<string> text, SearchFieldOptions options)
        {
            Element field = SearchField(text, options);
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                _ = field.Margin(0, 0, 0, t.Spacing.SpacingVerticalM);
            });
            return field;
        }

        // The text shown while nothing matches: body1 in colorNeutralForeground3, with the padding M on every side.
        private Element NoResults(Element text)
        {
            Element box = Elements.Box(text);
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                FluentTextStyle body = t.Typography.Body1;
                _ = box.Padding(t.Spacing.SpacingHorizontalM, t.Spacing.SpacingVerticalM)
                    .FontSize(body.FontSize)
                    .LineHeight(body.LineHeight)
                    .FontWeight(body.Weight)
                    .Foreground(t.Colors.ColorNeutralForeground3);
            });
            return box;
        }
    }
}
