using System.Numerics;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent select (design §13.1, "Fluent の Select"). The values are Fluent v9's at microsoft/fluentui f9720c35: D is react-combobox's
// Dropdown/useDropdownStyles.styles.ts, L its Listbox/useListboxStyles.styles.ts, and O its Option/useOptionStyles.styles.ts. The box is
// the text field's (InputDress), and the list's surface and options are the candidate list's (CandidateLook).
public static partial class Fluent
{
    // D's least width (line 26).
    private const float SelectWidth = 250;

    // The most height of a select's popup, its surface included, as a part of the window's height: D's 80vh (line 87).
    private const float SelectListPart = 0.8f;

    // The popup 2 below the box, or above it when it flips (useComboboxPositioning.ts line 23).
    private static readonly PopupPlacement SelectPlacement = PopupPlacement.Below with { Offset = new Vector2(0, 2) };

    /// <summary>
    /// Makes a select (<see cref="Primitive.Select{T}(Signal{T}, IReadOnlyList{T}, Func{T, Element}, SelectOptions{T}?)"/>) drawn as
    /// Fluent v9's Dropdown: the box of <see cref="TextField(Signal{string}, TextFieldOptions?, InputAppearance, InputSize?)"/>, at
    /// least 250 wide unless a <c>MinWidth</c> of its own follows, with <see cref="FluentIcons.ChevronDown20Regular"/> (16 or 24 for
    /// the small and large sizes) after the value in <see cref="FluentColors.ColorNeutralStrokeAccessible"/>, and the line of the
    /// focus also while the list is open. The list, 2 from the box, is the surface and the options of
    /// <see cref="CandidateList{T}"/>, as wide as the box at least and at most four fifths of the window high, with a checkmark before
    /// the value's option and the ring of the focus on the focused one after a key.
    /// </summary>
    /// <typeparam name="T">The type of an option.</typeparam>
    /// <param name="value">The value chosen, written both ways.</param>
    /// <param name="options">The options, in the order of the list.</param>
    /// <param name="item">Makes the content of an option: in the box for the value, and in each row of the list.</param>
    /// <param name="selectOptions">The placeholder, which options can be chosen, how they are found by typing, and the list's height
    /// and look; the defaults when <see langword="null"/>. A panel, a height, and scroll bars the app gives take the place of the
    /// theme's.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size; <see langword="null"/> for the size of the Fluent field around it, else
    /// <see cref="InputSize.Medium"/>.</param>
    /// <returns>The box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Select<T>(
        Signal<T> value,
        IReadOnlyList<T> options,
        Func<T, Element> item,
        SelectOptions<T>? selectOptions = null,
        InputAppearance appearance = InputAppearance.Outline,
        InputSize? size = null
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(item);
        return Primitive.Select(value, options, item, SelectLook(selectOptions, appearance, size));
    }

    /// <summary>
    /// Makes a select whose options change while it is shown
    /// (<see cref="Primitive.Select{T}(Signal{T}, IReadOnlySignal{IReadOnlyList{T}}, Func{T, Element}, SelectOptions{T}?)"/>), drawn as
    /// <see cref="Select{T}(Signal{T}, IReadOnlyList{T}, Func{T, Element}, SelectOptions{T}?, InputAppearance, InputSize?)"/>.
    /// </summary>
    /// <typeparam name="T">The type of an option.</typeparam>
    /// <param name="value">The value chosen, written both ways.</param>
    /// <param name="options">The options, in the order of the list, as a signal.</param>
    /// <param name="item">Makes the content of an option, as the other overload's.</param>
    /// <param name="selectOptions">The placeholder, which options can be chosen, how they are found by typing, and the list's height
    /// and look; the defaults when <see langword="null"/>.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size; <see langword="null"/> for the size of the Fluent field around it, else
    /// <see cref="InputSize.Medium"/>.</param>
    /// <returns>The box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Select<T>(
        Signal<T> value,
        IReadOnlySignal<IReadOnlyList<T>> options,
        Func<T, Element> item,
        SelectOptions<T>? selectOptions = null,
        InputAppearance appearance = InputAppearance.Outline,
        InputSize? size = null
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(item);
        return Primitive.Select(value, options, item, SelectLook(selectOptions, appearance, size));
    }

    // The options of a select the theme dresses: its box, its chevron, its rows, and its list.
    private static SelectOptions<T> SelectLook<T>(SelectOptions<T>? options, InputAppearance appearance, InputSize? size)
    {
        InputSize at = InputSizeOf(appearance, size);
        SelectOptions<T> given = options ?? new SelectOptions<T>();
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
        float? height = given.HasMaxDropDownHeight ? given.MaxDropDownHeight : null;
        IReadOnlySignal<Size>? window = FluentRoot.WindowSize();
        Element box = default;
        return given with
        {
            Trailing = () => OpenChevron(theme, at),
            Dress = (frame, content, placeholder, open) =>
            {
                box = frame;

                // D lines 26 and 107.
                _ = frame.MinWidth(SelectWidth).Cursor(CursorKind.Hand);
                dress.Dress(frame, content, placeholder);
                dress.FocusedWhile(open);
            },
            Row = (content, chosen, enabled) => SelectRow(theme, content, chosen, enabled),
            Placement = SelectPlacement,
            Panel = list => SelectPanel(theme, window, box, list, height, given.IsVirtual, given.Panel),
            ScrollBars = given.ScrollBars ?? ScrollBarOptions(),
        };
    }

    // The list in L's surface, whose border and padding are inside the box's width, as D's popup takes the box's width
    // (useComboboxPositioning.ts line 25), and inside its most height; or in the app's panel, whose own room is not known. A height
    // the app gives stays inside the window, as D's popup does (line 26). The height follows the window's while the list is open, in the
    // frame that lays the new size out, as v9 places its popup again at each resize (createPositionManager.ts line 199); outside a
    // wrapped root, which has no size to follow, it is the one at the opening.
    private static Element SelectPanel(
        IReadOnlySignal<FluentTheme> theme,
        IReadOnlySignal<Size>? windowSize,
        Element box,
        Element list,
        float? height,
        bool matchBox,
        Func<Element, Element>? panel
    )
    {
        FollowListRoom(theme, windowSize, box, list, height, panel is not null, matchBox);
        return panel?.Invoke(list) ?? CandidateLook.Surface(theme, list);
    }

    // Gives a list its least width, the box's, and its most height, which follows the window's (SelectPanel); in L's surface unless
    // the app gives the panel. A list that matches the box is as wide as the box, and not wider.
    private static void FollowListRoom(
        IReadOnlySignal<FluentTheme> theme,
        IReadOnlySignal<Size>? windowSize,
        Element box,
        Element list,
        float? height,
        bool appPanel,
        bool matchBox
    )
    {
        float width = Primitive.WidthOf(box);
        float opened = Primitive.WindowHeightOf(box);
        var wrote = new Size(-1, -1);
        _ = Effect.Create(() =>
        {
            // Above and below, the rows' borders give back 1 of the surface's padding on each side (CandidateLook.Surface).
            float across = appPanel ? 0 : 2 * theme.Get().Spacing.SpacingHorizontalXS;
            float down = Math.Max(0, across - 2);
            float window = windowSize?.Get().Height ?? opened;
            float most = height is { } given ? Math.Min(given, window - down) : (window * SelectListPart) - down;
            Size now = new(Math.Max(0, width - across), Math.Max(0, most));

            // Written when they change, so a value the app's panel chained on the list stays at a light and dark switch.
            if (now.Width != wrote.Width)
            {
                _ = matchBox ? list.MinWidth(now.Width).Width(now.Width) : list.MinWidth(now.Width);
            }

            if (now.Height != wrote.Height)
            {
                _ = list.MaxHeight(now.Height);
            }

            wrote = now;
        });
    }

    // A row of a select's list: O's option with its checkmark before the content (O lines 74 to 90), CheckmarkFilled of fontSizeBase400
    // (16), spacingHorizontalXXS nearer the option's edge and as much farther from the content, which keeps its place while the option
    // is not the value; and O's ring of the option the keys are on (lines 46 to 61), which is the row's own focus here.
    private static Element SelectRow(IReadOnlySignal<FluentTheme> theme, Element content, bool chosen, bool enabled)
    {
        Element mark = Checkmark().Opacity(chosen ? 1 : 0);
        Element option = Elements.Row(mark, content).AlignItems(AlignItems.Center).Cursor(enabled ? CursorKind.Hand : CursorKind.Arrow);
        Element row = CandidateLook.RowOf(option);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            float xxs = t.Spacing.SpacingHorizontalXXS;
            _ = mark.Margin(-xxs, 0, xxs, 0);
            CandidateLook.DressOption(t, row, option, enabled);
            _ = row.FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(t, t.Sizes.StrokeWidths.StrokeWidthThick) });
        });
        return row;
    }
}
