using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent search field, auto-complete field, @ field, token field, and the candidate list they open (design §13.1, "文字の入力の組",
// "テーマ", questions 60, 65, 66, and 74, and the decisions of Issue #1524). The values are Fluent v9's at microsoft/fluentui
// f9720c35: B is react-search's SearchBox/useSearchBoxStyles.styles.ts, C is react-combobox's Combobox/useComboboxStyles.styles.ts,
// and R is react-tags' Tag/useTagStyles.styles.ts.
public static partial class Fluent
{
    // The most height of a candidate list (design §13.1, question 60): Avalonia's AutoCompleteListMaxHeight and WinUI's
    // AutoSuggestListMaxHeight.
    private const float CandidateListHeight = 374;

    /// <summary>
    /// Makes a search field (<see cref="Primitive.SearchField(Signal{string}, SearchFieldOptions?)"/>) drawn as Fluent v9's SearchBox:
    /// the box of <see cref="TextField(Signal{string}, TextFieldOptions?, InputAppearance, InputSize?)"/>, at most 468 wide, with
    /// <see cref="FluentIcons.Search20Regular"/> before the text and a button that clears it after, an icon with no background,
    /// both in <see cref="FluentColors.ColorNeutralForeground3"/>, of 16, 20, or 24 for the small, medium, and large sizes. The
    /// button clears with <see cref="FluentIcons.Dismiss20Regular"/>. The icons are 6, 8, or 10 from the border, the text 6 after the search icon and 12 before the dismiss.
    /// </summary>
    /// <param name="text">The text, written both ways.</param>
    /// <param name="options">The placeholder, the submit, the text being composed, and the button's look; the defaults when
    /// <see langword="null"/>. The button's look the app gives takes the button the theme dressed.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size; <see langword="null"/> for the size of the Fluent field around it, else
    /// <see cref="InputSize.Medium"/>.</param>
    /// <returns>The field's box.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element SearchField(
        Signal<string> text,
        SearchFieldOptions? options = null,
        InputAppearance appearance = InputAppearance.Outline,
        InputSize? size = null
    )
    {
        ArgumentNullException.ThrowIfNull(text);
        InputSize at = InputSizeOf(appearance, size);
        options ??= new SearchFieldOptions();
        var dress = new InputDress(
            FluentTheme.UseForControl(),
            appearance,
            InputDress.Shape.Line,
            at,
            leading: true,
            trailing: true,
            FieldContext.Current.Use(),
            invalid: null
        )
        {
            SearchBox = true,
        };
        Func<Element, Element>? app = options.ClearButton;

        // The search icon and the dismiss of B lines 86 to 110, and SearchRegular and DismissRegular of useSearchBox.tsx lines 36 to
        // 42; the room of B (InputDress.SearchBox); the box at most 468 wide (B lines 20 to
        // 41).
        Element field = Primitive.SearchField(
            text,
            options with
            {
                Dress = dress.Dress,
                Leading = () => Primitive.Icon(SearchGlyph(at)),
                ClearContent = () => Primitive.Icon(DismissGlyph(at)),
                ClearButton = button =>
                {
                    Element dressed = dress.IconButton(button);
                    return app?.Invoke(dressed) ?? dressed;
                },
            }
        );
        return SettingsField.Mark(field.MaxWidth(468));
    }

    /// <summary>
    /// Attaches a candidate list (<see cref="Primitive.CandidateList{T}(Element, IReadOnlySignal{IReadOnlyList{T}}, Func{IReadOnlySignal{T}, Element}, Action{T}, CandidateListOptions{T})"/>)
    /// drawn as Fluent v9's Combobox listbox, as the theme's auto-complete field, <c>@</c> field, and token field draw theirs: a
    /// surface of <see cref="FluentColors.ColorNeutralBackground1"/> with the corners <see cref="FluentRadii.BorderRadiusMedium"/>,
    /// shadow16, and a padding of 4, at least 160 wide, its rows 2 apart with a padding of 6 and 8, Body1 text, and Fluent's hovered
    /// and pressed backgrounds, and the selected row in a ring of 2 of <see cref="FluentColors.ColorStrokeFocus2"/> while the field's
    /// focus shows its ring. The list is at most 374 high and takes Fluent's scroll bars, unless the options give their own; a panel
    /// the options give takes the place of the surface. Pass a search field (<see cref="SearchField"/>) and its
    /// <see cref="SearchFieldOptions.Editing"/> to make it a combo box.
    /// </summary>
    /// <typeparam name="T">The type of a candidate.</typeparam>
    /// <param name="field">The field, which has the <see cref="TextEditing"/> of <paramref name="options"/>.</param>
    /// <param name="items">The candidates.</param>
    /// <param name="item">Makes the content of a row from the signal of its candidate.</param>
    /// <param name="onChoose">What runs with the candidate chosen, after the list closed.</param>
    /// <param name="options">The field's text, the filter, and how the list opens and is placed.</param>
    /// <returns>The field, for the next call of the chain.</returns>
    /// <exception cref="ArgumentNullException">An argument, or <see cref="CandidateListOptions{T}.Editing"/>, is
    /// <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element CandidateList<T>(
        Element field,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        Action<T> onChoose,
        CandidateListOptions<T> options
    )
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(options);
        var look = new CandidateLook(FluentTheme.UseForControl());
        look.Attach(field);
        return Primitive.CandidateList(
            field,
            items,
            look.Rows(item),
            onChoose,
            options with
            {
                MaxDropDownHeight = options.HasMaxDropDownHeight ? options.MaxDropDownHeight : CandidateListHeight,
                Panel = options.Panel ?? look.Panel,
                ScrollBars = options.ScrollBars ?? ScrollBarOptions(),
            }
        );
    }

    /// <summary>
    /// Makes an auto-complete field (<see cref="Primitive.AutoComplete{T}(Signal{string}, IReadOnlySignal{IReadOnlyList{T}}, Func{IReadOnlySignal{T}, Element}, Func{T, string}, AutoCompleteOptions{T}?)"/>)
    /// drawn as Fluent v9's Combobox: the box of <see cref="TextField(Signal{string}, TextFieldOptions?, InputAppearance, InputSize?)"/>
    /// and the list of <see cref="CandidateList{T}"/>. With <see cref="AutoCompleteOptions{T}.DropDownButton"/>, the open button is
    /// <see cref="FluentIcons.ChevronDown20Regular"/> (16 or 24 for the small and large sizes) in
    /// <see cref="FluentColors.ColorNeutralStrokeAccessible"/>.
    /// </summary>
    /// <typeparam name="T">The type of a candidate.</typeparam>
    /// <param name="text">The text, written both ways.</param>
    /// <param name="items">The candidates.</param>
    /// <param name="item">Makes the content of a row from the signal of its candidate.</param>
    /// <param name="textOf">The text a candidate puts in the field when it is chosen.</param>
    /// <param name="options">The placeholder, the filter, the open button, and the list's place and look; the defaults when
    /// <see langword="null"/>. The open button's look the app gives takes the button the theme dressed.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size; <see langword="null"/> for the size of the Fluent field around it, else
    /// <see cref="InputSize.Medium"/>.</param>
    /// <returns>The field's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element AutoComplete<T>(
        Signal<string> text,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        Func<T, string> textOf,
        AutoCompleteOptions<T>? options = null,
        InputAppearance appearance = InputAppearance.Outline,
        InputSize? size = null
    )
    {
        ArgumentNullException.ThrowIfNull(item);
        CandidateLook look = AutoCompleteLook(ref options, appearance, size);
        return Primitive.AutoComplete(text, items, look.Rows(item), textOf, options);
    }

    /// <summary>
    /// Makes an auto-complete field with its chosen candidate, of a value type
    /// (<see cref="Primitive.AutoComplete{T}(Signal{string}, Signal{T?}, IReadOnlySignal{IReadOnlyList{T}}, Func{IReadOnlySignal{T}, Element}, Func{T, string}, AutoCompleteOptions{T}?)"/>),
    /// drawn as <see cref="AutoComplete{T}(Signal{string}, IReadOnlySignal{IReadOnlyList{T}}, Func{IReadOnlySignal{T}, Element}, Func{T, string}, AutoCompleteOptions{T}?, InputAppearance, InputSize?)"/>.
    /// </summary>
    /// <typeparam name="T">The type of a candidate.</typeparam>
    /// <param name="text">The text, written both ways.</param>
    /// <param name="selected">The candidate the text names; the field writes it.</param>
    /// <param name="items">The candidates.</param>
    /// <param name="item">Makes the content of a row from the signal of its candidate.</param>
    /// <param name="textOf">The text of a candidate: what choosing it puts in the field, and what names it.</param>
    /// <param name="options">The placeholder, the filter, the open button, and the list's place and look; the defaults when
    /// <see langword="null"/>.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size; <see langword="null"/> for the size of the Fluent field around it, else
    /// <see cref="InputSize.Medium"/>.</param>
    /// <returns>The field's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element AutoComplete<T>(
        Signal<string> text,
        Signal<T?> selected,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        Func<T, string> textOf,
        AutoCompleteOptions<T>? options = null,
        InputAppearance appearance = InputAppearance.Outline,
        InputSize? size = null
    )
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(item);
        CandidateLook look = AutoCompleteLook(ref options, appearance, size);
        return Primitive.AutoComplete(text, selected, items, look.Rows(item), textOf, options);
    }

    /// <summary>
    /// Makes an auto-complete field with its chosen candidate, of a reference type
    /// (<see cref="Primitive.AutoComplete{T}(Signal{string}, Signal{T}, IReadOnlySignal{IReadOnlyList{T}}, Func{IReadOnlySignal{T}, Element}, Func{T, string}, AutoCompleteOptions{T}?)"/>),
    /// drawn as <see cref="AutoComplete{T}(Signal{string}, IReadOnlySignal{IReadOnlyList{T}}, Func{IReadOnlySignal{T}, Element}, Func{T, string}, AutoCompleteOptions{T}?, InputAppearance, InputSize?)"/>.
    /// </summary>
    /// <typeparam name="T">The type of a candidate.</typeparam>
    /// <param name="text">The text, written both ways.</param>
    /// <param name="selected">The candidate the text names; the field writes it.</param>
    /// <param name="items">The candidates.</param>
    /// <param name="item">Makes the content of a row from the signal of its candidate.</param>
    /// <param name="textOf">The text of a candidate: what choosing it puts in the field, and what names it.</param>
    /// <param name="options">The placeholder, the filter, the open button, and the list's place and look; the defaults when
    /// <see langword="null"/>.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size; <see langword="null"/> for the size of the Fluent field around it, else
    /// <see cref="InputSize.Medium"/>.</param>
    /// <returns>The field's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element AutoComplete<T>(
        Signal<string> text,
        Signal<T?> selected,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        Func<T, string> textOf,
        AutoCompleteOptions<T>? options = null,
        InputAppearance appearance = InputAppearance.Outline,
        InputSize? size = null
    )
        where T : class
    {
        ArgumentNullException.ThrowIfNull(item);
        CandidateLook look = AutoCompleteLook(ref options, appearance, size);
        return Primitive.AutoComplete(text, selected, items, look.Rows(item), textOf, options);
    }

    /// <summary>
    /// Makes a field that offers candidates after a trigger such as <c>@</c>
    /// (<see cref="Primitive.MentionField{T}(Signal{string}, IReadOnlySignal{IReadOnlyList{T}}, Func{IReadOnlySignal{T}, Element}, Func{T, string}, MentionFieldOptions{T}?)"/>)
    /// drawn as <see cref="TextField(Signal{string}, TextFieldOptions?, InputAppearance, InputSize?)"/>, of many lines with
    /// <see cref="MentionFieldOptions{T}.Multiline"/>, with the list of <see cref="CandidateList{T}"/>. Its mentions take the text
    /// color <see cref="FluentColors.ColorBrandForegroundLink"/> and no background, unless the options give their own
    /// <see cref="MentionFieldOptions{T}.Decorate"/>.
    /// </summary>
    /// <typeparam name="T">The type of a candidate.</typeparam>
    /// <param name="text">The text, written both ways.</param>
    /// <param name="items">The candidates.</param>
    /// <param name="item">Makes the content of a row from the signal of its candidate.</param>
    /// <param name="textOf">The text a chosen candidate puts in place of the word, such as <c>"@Yamada"</c>; not empty.</param>
    /// <param name="options">The triggers, the word rule, the tags, the filter, and the list's place and look; the defaults when
    /// <see langword="null"/>.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size; <see langword="null"/> for the size of the Fluent field around it, else
    /// <see cref="InputSize.Medium"/>.</param>
    /// <returns>The field's box.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element MentionField<T>(
        Signal<string> text,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        Func<T, string> textOf,
        MentionFieldOptions<T>? options = null,
        InputAppearance appearance = InputAppearance.Outline,
        InputSize? size = null
    )
    {
        ArgumentNullException.ThrowIfNull(item);
        InputSize at = InputSizeOf(appearance, size);
        options ??= new MentionFieldOptions<T>();
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        var dress = new InputDress(
            theme,
            appearance,
            options.Multiline ? InputDress.Shape.Area : InputDress.Shape.Line,
            at,
            leading: false,
            trailing: false,
            FieldContext.Current.Use(),
            invalid: null
        );
        var look = new CandidateLook(theme);
        return Primitive.MentionField(
            text,
            items,
            look.Rows(item),
            textOf,
            options with
            {
                Dress = look.Dressing(dress.Dress),
                Decorate = options.Decorate ?? MentionColor(theme),
                MaxDropDownHeight = options.HasMaxDropDownHeight ? options.MaxDropDownHeight : CandidateListHeight,
                Panel = options.Panel ?? look.Panel,
                ScrollBars = options.ScrollBars ?? ScrollBarOptions(),
            }
        );
    }

    /// <summary>
    /// Makes a token field (<see cref="Primitive.TokenField{T}(Signal{IReadOnlyList{T}}, IReadOnlySignal{IReadOnlyList{T}}, Func{IReadOnlySignal{T}, Element}, Func{T, string}, TokenFieldOptions{T})"/>)
    /// drawn as Fluent v9's TagPicker: a box of the appearance's background and border, at least 32 or 40 high, with the line of the
    /// focus of <see cref="TextField(Signal{string}, TextFieldOptions?, InputAppearance, InputSize?)"/>; its chips Fluent v9's
    /// tags one step smaller than the field (20 or 24 high), filled, or outline in a box of
    /// <see cref="InputAppearance.FilledDarker"/>, 4 apart (6 when large), each with <see cref="FluentIcons.Dismiss12Regular"/> (16
    /// when large) that removes it; and the list of <see cref="CandidateList{T}"/>.
    /// </summary>
    /// <typeparam name="T">The type of a value and a candidate.</typeparam>
    /// <param name="values">The values, written both ways.</param>
    /// <param name="items">The candidates.</param>
    /// <param name="item">Makes the content of a candidate's row, and of a chip's text, from its signal.</param>
    /// <param name="textOf">The text of a candidate.</param>
    /// <param name="options">The chips' names, the separators, the values made from text, and the list's filter, place, and look. A
    /// chip the options make takes the remove button the theme dressed.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size.</param>
    /// <returns>The field's box.</returns>
    /// <exception cref="ArgumentNullException">An argument, or <see cref="TokenFieldOptions{T}.NameOf"/>, is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element TokenField<T>(
        Signal<IReadOnlyList<T>> values,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        Func<T, string> textOf,
        TokenFieldOptions<T> options,
        InputAppearance appearance = InputAppearance.Outline,
        TokenFieldSize size = TokenFieldSize.Medium
    )
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(options);
        CheckAppearance(appearance);
        if (size > TokenFieldSize.Large)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of TokenFieldSize.");
        }

        bool large = size == TokenFieldSize.Large;
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        var dress = new InputDress(
            theme,
            appearance,
            InputDress.Shape.Tags,
            large ? InputSize.Large : InputSize.Medium,
            leading: true,
            trailing: false,
            FieldContext.Current.Use(),
            invalid: null
        );
        var look = new CandidateLook(theme);

        // The tag's size and appearance from the picker's (tagPicker2Tag.ts lines 5 to 16 and 31 to 38).
        bool outline = appearance == InputAppearance.FilledDarker;
        Func<IReadOnlySignal<T>, Element, Element>? app = options.Chip;
        return Primitive.TokenField(
            values,
            items,
            look.Rows(item),
            textOf,
            options with
            {
                Dress = look.Dressing(dress.Dress),
                ChipsDress = row => TokenChips(theme, row, large),
                RemoveContent = () => Primitive.Icon(large ? FluentIcons.Dismiss16Regular : FluentIcons.Dismiss12Regular),
                Chip = (value, remove) =>
                {
                    Element dressed = TokenRemove(theme, remove, large);
                    return app is not null ? app(value, dressed) : TokenChip(theme, item(value), dressed, large, outline);
                },
                MaxDropDownHeight = options.HasMaxDropDownHeight ? options.MaxDropDownHeight : CandidateListHeight,
                Panel = options.Panel ?? look.Panel,
                ScrollBars = options.ScrollBars ?? ScrollBarOptions(),
            }
        );
    }

    // The options of an auto-complete field the theme dresses: the box, the open button, and the list.
    private static CandidateLook AutoCompleteLook<T>(ref AutoCompleteOptions<T>? options, InputAppearance appearance, InputSize? size)
    {
        InputSize at = InputSizeOf(appearance, size);
        AutoCompleteOptions<T> given = options ?? new AutoCompleteOptions<T>();
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        var dress = new InputDress(
            theme,
            appearance,
            InputDress.Shape.Line,
            at,
            leading: false,
            trailing: given.DropDownButton,
            FieldContext.Current.Use(),
            invalid: null
        );
        var look = new CandidateLook(theme);
        Func<Element, Element>? app = given.DropDownButtonLook;
        options = given with
        {
            Dress = look.Dressing(dress.Dress),
            DropDownContent = () => Primitive.Icon(ChevronGlyph(at)),
            DropDownButtonLook = button =>
            {
                Element dressed = OpenButton(theme, button, at);
                return app?.Invoke(dressed) ?? dressed;
            },
            MaxDropDownHeight = given.HasMaxDropDownHeight ? given.MaxDropDownHeight : CandidateListHeight,
            Panel = given.Panel ?? look.Panel,
            ScrollBars = given.ScrollBars ?? ScrollBarOptions(),
            StatusLook = text => CandidateLook.Status(theme, text),
        };
        return look;
    }

    // A box's own chevron, dressed as the open button. The icon is a text leaf, whose own color wins over the color its states give
    // (design §5.0, "The color of text"), so it is put in a box that takes the colors and passes them down: the icon itself would keep
    // its rest color while disabled (Issue #1658).
    private static Element OpenChevron(IReadOnlySignal<FluentTheme> theme, InputSize size) =>
        OpenButton(theme, Elements.Box(Primitive.Icon(ChevronGlyph(size))), size);

    // C's expand icon (lines 228 to 262): colorNeutralStrokeAccessible, colorNeutralForegroundDisabled while disabled, with the hand
    // over it. The room before it is the box's gap and the text's room, spacingHorizontalXXS each, as C's column gap and margin are.
    // Compact's box leaves 22 inside its border, which the large size's icon of 24 passes by 1 on each side. The margin is written when
    // that changes, so one the app's look of the button chained stays at a light and dark switch.
    private static Element OpenButton(IReadOnlySignal<FluentTheme> theme, Element button, InputSize size)
    {
        _ = button.Cursor(CursorKind.Hand);
        bool over = false;
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            _ = button.Foreground(c.ColorNeutralStrokeAccessible).Disabled(new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled });
            bool now = size == InputSize.Large && t.Density == Density.Compact;
            if (now != over)
            {
                _ = button.Margin(0, now ? -1 : 0);
                over = now;
            }
        });
        return button;
    }

    // The mention's color (design §13.1, question 74): colorBrandForegroundLink on each atomic range, read at each decoration, so that
    // a change of the theme decorates the text again.
    private static TextDecorator MentionColor(IReadOnlySignal<FluentTheme> theme) =>
        (string text, IReadOnlyList<AtomicRange> ranges, ref TextDecorationWriter writer) =>
        {
            var style = new SpanStyle(Color: theme.Get().Colors.ColorBrandForegroundLink);
            for (int i = 0; i < ranges.Count; i++)
            {
                AtomicRange range = ranges[i];
                writer.Style(range.Start, range.Length, in style);
            }
        };

    // The row of a token field's chips, the tag picker's group (useTagPickerGroupStyles.styles.ts lines 24 to 35): spacingVerticalSNudge
    // above and below and a gap of spacingHorizontalXS between the chips across and down, or spacingVerticalS and
    // spacingHorizontalSNudge when large.
    private static void TokenChips(IReadOnlySignal<FluentTheme> theme, Element row, bool large) =>
        _ = Effect.Create(() =>
        {
            FluentSpacing s = theme.Get().Spacing;
            float across = large ? s.SpacingVerticalS : s.SpacingVerticalSNudge;
            _ = row.Padding(0, across, 0, across).Gap(large ? s.SpacingHorizontalSNudge : s.SpacingHorizontalXS);
        });

    // A token field's chip: R's tag of the extra-small or small size (lines 127 to 136), filled or outline (lines 102 to 111), with the
    // corners borderRadiusMedium and a border of the thin stroke (lines 46 to 52), the room 5 before the text (lines 181 to 191), the
    // text in Caption1 with spacingHorizontalXXS at its sides and below it (lines 320 to 345), and the focus's ring of the thick
    // stroke in colorStrokeFocus2 (lines 53 to 56); Fluent's disabled looks (lines 157 to 169).
    private static Element TokenChip(IReadOnlySignal<FluentTheme> theme, Element content, Element remove, bool large, bool outline)
    {
        Element primary = Elements.Box(content);
        Element chip = Elements.Row(primary, remove).AlignItems(AlignItems.Center).Height(large ? 24 : 20);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            FluentTextStyle caption = t.Typography.Caption1;
            float xxs = t.Spacing.SpacingHorizontalXXS;
            (Color background, Color border) = outline
                ? (c.ColorSubtleBackground, c.ColorNeutralStroke1)
                : (c.ColorNeutralBackground3, c.ColorTransparentStroke);
            PaintStyle disabled = outline
                ? new PaintStyle
                {
                    Background = c.ColorSubtleBackground,
                    Foreground = c.ColorNeutralForegroundDisabled,
                    BorderPaint = c.ColorNeutralStrokeDisabled,
                }
                : new PaintStyle
                {
                    Background = c.ColorNeutralBackgroundDisabled,
                    Foreground = c.ColorNeutralForegroundDisabled,
                    BorderPaint = c.ColorTransparentStrokeDisabled,
                };
            _ = chip.Background(background)
                .Foreground(c.ColorNeutralForeground2)
                .Border(t.Sizes.StrokeWidths.StrokeWidthThin, border)
                .CornerRadius(t.Radii.BorderRadiusMedium)
                .Padding(5, 0, 0, 0)
                .Disabled(disabled)
                .FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(t, t.Sizes.StrokeWidths.StrokeWidthThick) });
            _ = primary.Padding(xxs, 0, xxs, xxs).FontSize(caption.FontSize).LineHeight(caption.LineHeight).FontWeight(caption.Weight);
        });
        return chip;
    }

    // A chip's remove button: R's dismiss icon (lines 251 to 309), spacingHorizontalXXS before it and 5 after, of 12 or 16, in the
    // chip's color, colorCompoundBrandForeground1Hover under the pointer and its press while pressed, with the hand over it.
    private static Element TokenRemove(IReadOnlySignal<FluentTheme> theme, Element remove, bool large)
    {
        _ = remove.Cursor(CursorKind.Hand);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            _ = remove
                .Padding(t.Spacing.SpacingHorizontalXXS, 0, 5, 0)
                .Hovered(new PaintStyle { Foreground = c.ColorCompoundBrandForeground1Hover })
                .Pressed(new PaintStyle { Foreground = c.ColorCompoundBrandForeground1Pressed });
        });
        return remove;
    }

    private static IconGlyph SearchGlyph(InputSize size) =>
        size switch
        {
            InputSize.Small => FluentIcons.Search16Regular,
            InputSize.Large => FluentIcons.Search24Regular,
            _ => FluentIcons.Search20Regular,
        };

    private static IconGlyph DismissGlyph(InputSize size) =>
        size switch
        {
            InputSize.Small => FluentIcons.Dismiss16Regular,
            InputSize.Large => FluentIcons.Dismiss24Regular,
            _ => FluentIcons.Dismiss20Regular,
        };

    // C's icon sizes: 16, 20, and 24 (lines 263 to 285).
    private static IconGlyph ChevronGlyph(InputSize size) =>
        size switch
        {
            InputSize.Small => FluentIcons.ChevronDown16Regular,
            InputSize.Large => FluentIcons.ChevronDown24Regular,
            _ => FluentIcons.ChevronDown20Regular,
        };
}
