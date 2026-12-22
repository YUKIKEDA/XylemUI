using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent emoji picker (row B8, design §13.1, "絵文字の選択", "Theme"). Neither Fluent v9 nor WinUI has one, so its parts take the
// values of the nearest parts of Fluent v9 (f9720c35): a cell is a large subtle button with an icon alone
// (useButtonStyles.styles.ts lines 105 to 114, 190 to 211, 516 to 520, and 536 to 537), a heading the menu's group heading
// (useMenuGroupHeaderStyles.styles.ts lines 13 to 22), and the skin tones lie on the menu's surface (useMenuPopoverStyles.styles.ts
// lines 13 to 26). The buttons of the groups are subtle toggles of the medium size with an icon alone, the filled one while the group
// is the current one, as a checked button of Fluent v9 has.
public static partial class Fluent
{
    /// <summary>
    /// Makes an emoji picker (<see cref="Primitive.EmojiPicker"/>) drawn with Fluent v9's values: the search field of
    /// <see cref="SearchField"/>; each emoji 24 high in a cell of 40 with the look of a large subtle button; headings 32 high of
    /// Caption1Strong text in colorNeutralForeground3 on colorNeutralBackground1; Fluent's scroll bars; the skin tones on the menu's
    /// surface; and under the grid a subtle button of 32 with an icon and a tooltip for each group. It has no surface of its own: put it on a page or in a <see cref="Flyout"/>.
    /// </summary>
    /// <param name="onPick">What runs with the emoji picked. The picker stays: a popup around it is the app's to close.</param>
    /// <param name="options">The emoji picked before and the looks; the defaults when <see langword="null"/>. A panel the options give
    /// takes the place of the menu's surface.</param>
    /// <returns>The picker; the grid takes the height the picker has left.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="onPick"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element EmojiPicker(Action<string> onPick, EmojiPickerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(onPick);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        EmojiPickerOptions given = options ?? new EmojiPickerOptions();
        return Primitive
            .EmojiPicker(
                onPick,
                given with
                {
                    // The five tones of 40 are wider than the menu's least width and narrower than its greatest.
                    Panel = given.Panel ?? (list => MenuSurface(theme, list, maxWidth: 300)),
                    Dress = new EmojiPickerDress
                    {
                        Search = static (text, field) => SearchField(text, field),
                        Header = text => EmojiHeading(theme, text),
                        Cell = cell => DressEmojiCell(theme, cell),
                        Empty = text => DressEmojiEmpty(theme, text),
                        GroupIcon = GroupIcon,
                        GroupButton = (button, name) => DressGroupButton(theme, button, name),
                        ScrollBars = ScrollBarOptions(),
                    },
                }
            )
            .Gap(8);
    }

    // The heading lies over the cells while its group scrolls under it, so it has a background of its own.
    private static Element EmojiHeading(IReadOnlySignal<FluentTheme> theme, Element text)
    {
        Element heading = Elements.Row(text).Height(32).Padding(8, 0).AlignItems(AlignItems.Center);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentTextStyle look = t.Typography.Caption1Strong;
            _ = heading
                .Background(t.Colors.ColorNeutralBackground1)
                .Foreground(t.Colors.ColorNeutralForeground3)
                .FontWeight(look.Weight)
                .FontSize(look.FontSize)
                .LineHeight(look.LineHeight);
        });
        return heading;
    }

    // The icon of a group's button: the filled one while the group is the current one, else the regular one.
    private static Element GroupIcon(int group, IReadOnlySignal<bool> current)
    {
        (IconGlyph regular, IconGlyph filled) = group switch
        {
            0 => (FluentIcons.Emoji20Regular, FluentIcons.Emoji20Filled),
            1 => (FluentIcons.AnimalPawPrint20Regular, FluentIcons.AnimalPawPrint20Filled),
            2 => (FluentIcons.Food20Regular, FluentIcons.Food20Filled),
            3 => (FluentIcons.VehicleCar20Regular, FluentIcons.VehicleCar20Filled),
            4 => (FluentIcons.SportSoccer20Regular, FluentIcons.SportSoccer20Filled),
            5 => (FluentIcons.Lightbulb20Regular, FluentIcons.Lightbulb20Filled),
            6 => (FluentIcons.Symbols20Regular, FluentIcons.Symbols20Filled),
            7 => (FluentIcons.Flag20Regular, FluentIcons.Flag20Filled),
            _ => (FluentIcons.History20Regular, FluentIcons.History20Filled),
        };
        Element plain = Primitive.Icon(regular, 20);
        Element chosen = Primitive.Icon(filled, 20);
        _ = Effect.Create(() =>
        {
            ThemeLayout.Show(plain, !current.Get());
            ThemeLayout.Show(chosen, current.Get());
        });
        return Elements.Row(plain, chosen);
    }

    private static Element DressGroupButton(IReadOnlySignal<FluentTheme> theme, Element button, Func<string> name)
    {
        _ = button.Width(32).Height(32).Border(1, default(Color));
        DressSubtle(theme, button);
        _ = Effect.Create(() =>
        {
            ButtonLooks look = ButtonLooks.Of(theme.Get(), ButtonAppearance.Subtle);
            _ = button.Checked(look.Checked).Disabled(look.Disabled);
        });
        return Tooltip(button, () => Elements.Text(name));
    }

    private static void DressEmojiCell(IReadOnlySignal<FluentTheme> theme, Element cell)
    {
        _ = cell.FontSize(24).LineHeight(32).Border(1, default(Color));
        DressSubtle(theme, cell);
    }

    // The looks a cell and a group's button share. A cell is never checked or disabled, and a node keeps more for those looks, which a
    // scroll would make for each cell.
    private static void DressSubtle(IReadOnlySignal<FluentTheme> theme, Element button) =>
        _ = Effect.Create(() =>
        {
            ButtonLooks look = ButtonLooks.Of(theme.Get(), ButtonAppearance.Subtle);
            _ = button
                .Background(look.Background)
                .BorderPaint(look.Border)
                .Foreground(look.Foreground)
                .CornerRadius(look.Radius)
                .Hovered(look.Hovered)
                .Pressed(look.Pressed)
                .FocusVisible(look.FocusVisible);
        });

    private static void DressEmojiEmpty(IReadOnlySignal<FluentTheme> theme, Element text) =>
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentTextStyle look = t.Typography.Body1;
            _ = text.Margin(8, 0)
                .Foreground(t.Colors.ColorNeutralForeground3)
                .FontWeight(look.Weight)
                .FontSize(look.FontSize)
                .LineHeight(look.LineHeight);
        });
}
