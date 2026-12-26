using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The look of a Fluent candidate list (design §13.1, "文字の入力の組", "テーマ", and the decisions of Issue #1524, A and B). The values
// are Fluent v9's at microsoft/fluentui f9720c35: L is react-combobox's Listbox/useListboxStyles.styles.ts, O its
// Option/useOptionStyles.styles.ts, and C its Combobox/useComboboxStyles.styles.ts.
//
// Fluent's option shows its ring while it is the active descendant and the user navigates with the keyboard (O lines 46 to 61;
// react-aria's useActiveDescendant.ts lines 52 to 65 and 97 to 99), so a row's selected look follows whether the field's focus shows
// its ring. That changes with the last input, which the field's key and pointer presses report, before the field handles them, and so
// do the actions of the keys that move the selection, which the keymap takes before the key handlers: the rows' selected looks are
// set again then, and only when the ring comes or goes. Fluent's option takes no check mark here, as its tag
// picker's option has none (react-tag-picker's TagPickerOption/useTagPickerOptionStyles.styles.ts lines 53 to 58).

/// <summary>
/// The look of a Fluent candidate list: its surface and its rows.
/// </summary>
internal sealed class CandidateLook
{
    private readonly IReadOnlySignal<FluentTheme> _theme;

    // The rows alive, whose selected looks follow the ring.
    private readonly List<Element> _rows = [];
    private Element _field;
    private FluentTheme? _drawn;
    private bool _ring;

    /// <summary>
    /// Initializes a new instance of the <see cref="CandidateLook"/> class.
    /// </summary>
    /// <param name="theme">The theme.</param>
    public CandidateLook(IReadOnlySignal<FluentTheme> theme) => _theme = theme;

    /// <summary>
    /// Gets the panel of the list: the surface of L and of C's listbox around it.
    /// </summary>
    public Func<Element, Element> Panel => list => Surface(_theme, list);

    /// <summary>
    /// Follows the presses of the field the list is attached to: the ring of the selected row shows while the field's focus shows
    /// its ring.
    /// </summary>
    /// <param name="field">The field, or the row that holds it.</param>
    public void Attach(Element field)
    {
        _field = field;
        _ = field
            .On(KeyEventKind.Down, EventPhase.Capture, KeyPressed)
            .On(PointerEventKind.Down, EventPhase.Capture, PointerPressed)
            .OnActionsOf<MenuAction>(MenuAsked, static _ => false, EventPhase.Capture)
            .OnActionsOf<SelectAction>(SelectAsked, static _ => false, EventPhase.Capture);
    }

    /// <summary>
    /// Returns a dress of a text field that runs the given one and attaches the list to the field's box.
    /// </summary>
    /// <param name="dress">The box's own dress.</param>
    /// <returns>The dress.</returns>
    public TextFieldDress Dressing(TextFieldDress dress) =>
        (frame, input, placeholder) =>
        {
            dress(frame, input, placeholder);
            Attach(frame);
        };

    /// <summary>
    /// Returns what makes a row from the content the app's function makes.
    /// </summary>
    /// <typeparam name="T">The type of a candidate.</typeparam>
    /// <param name="item">The app's function.</param>
    /// <returns>What makes a row.</returns>
    public Func<IReadOnlySignal<T>, Element> Rows<T>(Func<IReadOnlySignal<T>, Element> item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return value => Row(item(value));
    }

    /// <summary>
    /// Wraps a list in the listbox's surface with its shadows, which the theme's select draws its list with too
    /// (Fluent.Select.cs).
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <param name="list">The list.</param>
    /// <returns>The surface.</returns>
    internal static Element Surface(IReadOnlySignal<FluentTheme> theme, Element list)
    {
        // L's root and C's listbox (L lines 15 to 27, C lines 86 to 90): colorNeutralBackground1, at least 160 wide, a padding of
        // spacingHorizontalXS, an outline of colorTransparentStroke, the corners borderRadiusMedium, and shadow16. The outline is a
        // border of 1 here, which the padding gives back. The rows lie 2 apart, L's row gap of spacingHorizontalXXS, as a border of 1
        // above and below each, so the padding above and below gives back 1 more.
        // Fluent's two shadows: a box of the surface's size casts the ambient one, and the surface the key one, as the menu's surface.
        Element surface = Elements.Box(list).MinWidth(160).Border(1, default(Color));
        Element wrap = Elements.Box(surface);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            float radius = t.Radii.BorderRadiusMedium;
            float side = t.Spacing.SpacingHorizontalXS;
            _ = wrap.CornerRadius(radius).Shadow(t.Shadows.Shadow16.Ambient);
            _ = surface
                .Padding(side - 1, side - 2, side - 1, side - 2)
                .Background(c.ColorNeutralBackground1)
                .BorderPaint(c.ColorTransparentStroke)
                .CornerRadius(radius)
                .Shadow(t.Shadows.Shadow16.Key);
        });
        return wrap;
    }

    /// <summary>
    /// Makes the box around an option, which keeps the rows' gap and holds the option's ring.
    /// </summary>
    /// <param name="option">The option.</param>
    /// <returns>The row.</returns>
    internal static Element RowOf(Element option)
    {
        // The box around an option: a border of 1 above and below, which makes the rows' gap of 2, L's row gap. O has no
        // border, so this one has no color: colorTransparentStroke shows in high contrast (Issue #1598). A ring of the row lies
        // inside the border, so it goes around the option and over its hovered background, as O's ::after lies over the option (O line
        // 51).
        return Elements.Box(option).Border(new BorderWidths(0, 1, 0, 1), default(Color));
    }

    /// <summary>
    /// Gives an option and its row the theme's look.
    /// </summary>
    /// <param name="t">The theme.</param>
    /// <param name="row">The row <see cref="RowOf"/> made.</param>
    /// <param name="option">The option.</param>
    /// <param name="enabled">Whether the option can be chosen.</param>
    internal static void DressOption(FluentTheme t, Element row, Element option, bool enabled)
    {
        // An option's look (O lines 17 to 44 and 63 to 70): the corners borderRadiusMedium, colorNeutralForeground1 in Body1, a padding of
        // spacingVerticalSNudge and spacingHorizontalS, its content spacingHorizontalXS apart, and colorNeutralBackground1Hover and
        // Pressed with their foregrounds; one that cannot be chosen has colorNeutralForegroundDisabled and neither background. The row's
        // corners are the option's and the border's, so that the ring inside the border has the option's corners.
        FluentColors c = t.Colors;
        FluentSpacing s = t.Spacing;
        FluentTextStyle body = t.Typography.Body1;
        float radius = t.Radii.BorderRadiusMedium;
        _ = option
            .Padding(s.SpacingHorizontalS, s.SpacingVerticalSNudge, s.SpacingHorizontalS, s.SpacingVerticalSNudge)
            .Gap(s.SpacingHorizontalXS)
            .CornerRadius(radius)
            .FontSize(body.FontSize)
            .LineHeight(body.LineHeight)
            .FontWeight(body.Weight)
            .Foreground(enabled ? c.ColorNeutralForeground1 : c.ColorNeutralForegroundDisabled);
        if (enabled)
        {
            _ = option
                .Hovered(new PaintStyle { Background = c.ColorNeutralBackground1Hover, Foreground = c.ColorNeutralForeground1Hover })
                .Pressed(new PaintStyle { Background = c.ColorNeutralBackground1Pressed, Foreground = c.ColorNeutralForeground1Pressed });
        }

        _ = row.CornerRadius(radius + 1);
    }

    /// <summary>
    /// Makes the row that shows in place of the candidates, "No results found" or the loading row (design §13.1, "文字の入力の組", "2 つの
    /// 行の見た目"): an option that cannot be chosen, of the candidates' shape, in colorNeutralForeground3.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <param name="text">The row's text.</param>
    /// <returns>The row.</returns>
    internal static Element Status(IReadOnlySignal<FluentTheme> theme, Element text)
    {
        // O's option that cannot be chosen (O lines 26 to 28 and 63 to 64): the shape of the others, with neither the hover nor the
        // pressed background, and no hand. Its text is a notice to read rather than a candidate to pass, so it takes the secondary
        // text's colorNeutralForeground3 (6.19:1 against colorNeutralBackground1 in light, 6.48:1 in dark; WindowText in high
        // contrast, as the candidates' text) for O's colorNeutralForegroundDisabled (1.88:1 and 2.18:1).
        Element option = Elements.Row(text).AlignItems(AlignItems.Center);
        Element row = RowOf(option);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            DressOption(t, row, option, enabled: false);
            _ = option.Foreground(t.Colors.ColorNeutralForeground3);
        });
        return row;
    }

    /// <summary>
    /// Makes a row around its content.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <param name="group">The state group the option is marked with, for parts of the content that follow its hover and its press;
    /// <see langword="null"/> for none.</param>
    /// <returns>The row.</returns>
    // A row (O lines 17 to 61), with the hand over it, whose ring is its selected look.
    public Element Row(Element content, StateGroup? group = null)
    {
        Element option = Elements.Row(content).AlignItems(AlignItems.Center).Cursor(CursorKind.Hand);
        if (group is not null)
        {
            _ = option.StateGroup(group);
        }

        Element row = RowOf(option);
        _rows.Add(row);
        Scope.OnCleanup(() => _rows.Remove(row));
        _ring = !_field.IsNone && Primitive.FocusShowsRing(_field);
        _ = Effect.Create(() =>
        {
            FluentTheme t = _theme.Get();
            DressOption(t, row, option, enabled: true);
            _drawn = t;
            Select(row, t);
        });
        return row;
    }

    // The selected look: O's ring of 2 in colorStrokeFocus2 while the field's focus shows its ring, else none (a look that is
    // there, so that the row is drawn again when it is selected).
    private void Select(Element row, FluentTheme theme) =>
        _ = row.Selected(_ring ? new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) } : default);

    private void KeyPressed(in KeyEvent e) => Follow();

    // These only watch: they answer that they can take no action, so that no menu item is enabled by them.
    private void MenuAsked(in ActionEvent<MenuAction> e) => Follow();

    private void SelectAsked(in ActionEvent<SelectAction> e) => Follow();

    private void PointerPressed(in PointerEvent e) => Follow();

    // Sets the rows' selected looks again when the ring comes or goes.
    private void Follow()
    {
        bool ring = Primitive.FocusShowsRing(_field);
        if (ring == _ring)
        {
            return;
        }

        _ring = ring;
        if (_drawn is not { } theme)
        {
            return;
        }

        for (int i = 0; i < _rows.Count; i++)
        {
            Select(_rows[i], theme);
        }
    }
}
