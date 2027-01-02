using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// Makes the parts of the Fluent theme (design §13.2, "部品がテーマに付いていく形"): each makes a primitive of
/// <c>XylemUI.Primitives</c> and gives it the theme's look with one effect, which writes the look again when the theme changes.
/// Call them with the class's name, <c>Fluent.Button(...)</c>: with <c>using static</c>, C# picks the primitive of the same name.
/// </summary>
public static partial class Fluent
{
    /// <summary>
    /// Makes a button (<see cref="Primitive.Button(Element, Action)"/>) with the look of the theme provided here (design §13.1, "The
    /// button group"): its background, border, color of text, corners, padding, and hovered, pressed, focus-visible, and disabled
    /// looks follow the theme, and a value set in <paramref name="style"/> wins over the theme's. The button is at least 96 wide (64
    /// when small), as Fluent's, and holds the content, with the icon before or after it, in its middle. The text of the content
    /// takes the size's text (<see cref="FluentTypography.Body1Strong"/> when medium) where it sets none of its own. The size and the
    /// padding stay in <see cref="Density.Compact"/>.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="onClick">What a click runs, in the scope current now.</param>
    /// <param name="appearance">The look among Fluent's buttons.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <param name="size">The size.</param>
    /// <param name="shape">The shape of the corners.</param>
    /// <param name="icon">The icon beside the content, drawn at the size's icon size; <see langword="null"/> for none.</param>
    /// <param name="iconPosition">Where the icon goes.</param>
    /// <returns>The button.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="onClick"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here, which names the attribute and the option that provide
    /// one; or no window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element Button(
        Element content,
        Action onClick,
        ButtonAppearance appearance = ButtonAppearance.Standard,
        ButtonStyle? style = null,
        ButtonSize size = ButtonSize.Medium,
        ButtonShape shape = ButtonShape.Rounded,
        IconGlyph? icon = null,
        IconPosition iconPosition = IconPosition.Before
    )
    {
        ArgumentNullException.ThrowIfNull(onClick);
        Check(appearance, size, shape);
        if (iconPosition is not (IconPosition.Before or IconPosition.After))
        {
            throw new ArgumentOutOfRangeException(nameof(iconPosition), iconPosition, "The position is not a value of IconPosition.");
        }

        // The theme is looked for before the button is made, so that a missing theme leaves no node without a parent in the tree.
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element row = WithIcon(content, icon, iconPosition, size, style);
        Element button = Primitive.Button(row, onClick);
        ButtonKind kind = icon is null ? ButtonKind.Content : ButtonKind.ContentWithIcon;
        ButtonDress.Dress(theme, button, row, appearance, style, size, shape, kind);
        return button;
    }

    /// <summary>
    /// Makes a button that holds an icon alone (design §13.1, "中身"): a square of the size's side
    /// (<see cref="FluentSizes.IconButtonMedium"/> when medium) whose name for assistive technology and whose tooltip are
    /// <paramref name="label"/>, so that no such button is made without a name.
    /// </summary>
    /// <param name="icon">The icon, drawn at the size's icon size.</param>
    /// <param name="label">The button's name and its tooltip's text.</param>
    /// <param name="onClick">What a click runs, in the scope current now.</param>
    /// <param name="appearance">The look among Fluent's buttons.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <param name="size">The size.</param>
    /// <param name="shape">The shape of the corners.</param>
    /// <returns>The button.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> or <paramref name="onClick"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element IconButton(
        IconGlyph icon,
        string label,
        Action onClick,
        ButtonAppearance appearance = ButtonAppearance.Standard,
        ButtonStyle? style = null,
        ButtonSize size = ButtonSize.Medium,
        ButtonShape shape = ButtonShape.Rounded
    )
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(onClick);
        Check(appearance, size, shape);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element row = Centered(Primitive.Icon(icon, IconSizeOf(size), style?.IconColor));
        Element button = Primitive.Button(row, onClick).PartAccessible(new AccessibilityInfo { Name = label });
        ButtonDress.Dress(theme, button, default, appearance, style, size, shape, ButtonKind.IconOnly);
        return Tooltip(button, label);
    }

    /// <summary>
    /// Makes a button with a secondary text under its content (design §13.1, "部品": Fluent 2's compound button): the secondary text
    /// is the button's description for assistive technology and is left out of its name. Its padding, text, and icon of 40 are those
    /// of Fluent v9's compound button.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="secondary">The secondary text.</param>
    /// <param name="onClick">What a click runs, in the scope current now.</param>
    /// <param name="appearance">The look among Fluent's buttons.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <param name="size">The size.</param>
    /// <param name="icon">The icon before the content and the text, drawn at 40; <see langword="null"/> for none.</param>
    /// <returns>The button.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="secondary"/> or <paramref name="onClick"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element CompoundButton(
        Element content,
        string secondary,
        Action onClick,
        ButtonAppearance appearance = ButtonAppearance.Standard,
        ButtonStyle? style = null,
        ButtonSize size = ButtonSize.Medium,
        IconGlyph? icon = null
    )
    {
        ArgumentNullException.ThrowIfNull(secondary);
        ArgumentNullException.ThrowIfNull(onClick);
        Check(appearance, size, ButtonShape.Rounded);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();

        // The secondary text has the regular weight and a line as high as its size (useCompoundButtonStyles.styles.ts, the
        // secondary content). Its color, written on a box around it, follows the button's hover and press (ButtonDress, design §2.13,
        // "親の状態に従う子の見た目"): a text leaf's own color would win over the looks of its states.
        float secondarySize = size == ButtonSize.Large ? 14 : 12;
        Element second = Elements
            .Text(secondary)
            .FontSize(secondarySize)
            .LineHeight(secondarySize)
            .FontWeight(XylemUI.Text.FontWeight.Normal)
            .Accessible(new AccessibilityInfo { Excluded = true });
        Element secondBox = Elements.Box(second);
        Element column = Elements.Column(content, secondBox).AlignItems(AlignItems.FlexStart);
        Element row = icon is { } glyph ? Elements.Row(Primitive.Icon(glyph, 40, style?.IconColor), column) : Elements.Row(column);
        _ = row.AlignItems(AlignItems.Center).HeightFraction(1);
        Element button = Primitive.Button(row, onClick).PartAccessible(new AccessibilityInfo { Description = secondary });
        ButtonDress.Dress(theme, button, row, appearance, style, size, ButtonShape.Rounded, ButtonKind.Compound, secondary: secondBox);
        return button;
    }

    /// <summary>
    /// Puts Fluent buttons side by side as one (design §13.1, "部品": the button group, a look alone): the corners where two meet are
    /// square, and the border between them is one. Arrows do not move between them; a toolbar with arrows is row B8's command bar.
    /// </summary>
    /// <param name="buttons">The buttons, each made by <see cref="Button"/>, <see cref="IconButton"/>, <see cref="CompoundButton"/>,
    /// <see cref="ToggleButton"/>, <see cref="RepeatButton"/>, <see cref="HoldButton"/>, a hyperlink button
    /// (<see cref="HyperlinkButton(Element, Action, ButtonStyle?, ButtonSize)"/>), or <see cref="DropDownButton"/>, with no parent.</param>
    /// <returns>The group: a row of the buttons.</returns>
    /// <exception cref="ArgumentException">There is no button, or one is not a Fluent button a group can join, or has a parent.</exception>
    [UiThreadOnly]
    public static Element ButtonGroup(params ReadOnlySpan<Element> buttons)
    {
        if (buttons.Length == 0)
        {
            throw new ArgumentException("A button group has at least one button.", nameof(buttons));
        }

        for (int i = 0; i < buttons.Length; i++)
        {
            if (!ButtonDress.TryJoin(buttons[i], JoinOf(i, buttons.Length)))
            {
                throw new ArgumentException("A button group joins the buttons that Fluent's methods made, each with one box.", nameof(buttons));
            }
        }

        return Elements.Row(buttons);
    }

    /// <summary>
    /// Makes a toggle button (<see cref="Primitive.ToggleButton(Element, Signal{bool}, Action?)"/>) with the look of
    /// <see cref="Button"/> and, while it is on, the checked look of Fluent v9's toggle button.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="isChecked">Whether the button is on, which a press turns.</param>
    /// <param name="onClick">What a click runs after the value turns; <see langword="null"/> for nothing.</param>
    /// <param name="appearance">The look among Fluent's buttons.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <param name="size">The size.</param>
    /// <param name="shape">The shape of the corners.</param>
    /// <returns>The toggle button.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isChecked"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ToggleButton(
        Element content,
        Signal<bool> isChecked,
        Action? onClick = null,
        ButtonAppearance appearance = ButtonAppearance.Standard,
        ButtonStyle? style = null,
        ButtonSize size = ButtonSize.Medium,
        ButtonShape shape = ButtonShape.Rounded
    )
    {
        ArgumentNullException.ThrowIfNull(isChecked);
        Check(appearance, size, shape);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element row = Centered(content);
        Element button = Primitive.ToggleButton(row, isChecked, onClick);
        ButtonDress.Dress(theme, button, row, appearance, style, size, shape, ButtonKind.Content, checks: true);
        return button;
    }

    /// <summary>
    /// Makes a toggle button that holds an icon alone (design §13.1, "中身"): the square of <see cref="IconButton"/>, whose name for
    /// assistive technology and whose tooltip are <paramref name="label"/>, which a press turns on and off as
    /// <see cref="ToggleButton"/> does, with the checked look of Fluent v9's toggle button while it is on. Fluent v9's toggle button
    /// is a square of icon alone when it is given an icon and no content (<c>useButton.ts</c>, line 48).
    /// </summary>
    /// <param name="icon">The icon, drawn at the size's icon size; while the button is on, <paramref name="checkedIcon"/> if there
    /// is one.</param>
    /// <param name="label">The button's name and its tooltip's text.</param>
    /// <param name="isChecked">Whether the button is on, which a press turns.</param>
    /// <param name="onClick">What a click runs after the value turns; <see langword="null"/> for nothing.</param>
    /// <param name="appearance">The look among Fluent's buttons.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <param name="size">The size.</param>
    /// <param name="shape">The shape of the corners.</param>
    /// <param name="checkedIcon">The icon while the button is on, such as the filled form of <paramref name="icon"/>;
    /// <see langword="null"/> for <paramref name="icon"/> at all times.</param>
    /// <returns>The toggle button.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> or <paramref name="isChecked"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ToggleIconButton(
        IconGlyph icon,
        string label,
        Signal<bool> isChecked,
        Action? onClick = null,
        ButtonAppearance appearance = ButtonAppearance.Standard,
        ButtonStyle? style = null,
        ButtonSize size = ButtonSize.Medium,
        ButtonShape shape = ButtonShape.Rounded,
        IconGlyph? checkedIcon = null
    )
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(isChecked);
        Check(appearance, size, shape);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        float iconSize = IconSizeOf(size);
        Color? color = style?.IconColor;
        Element glyph = checkedIcon is { } on
            ? Elements.Show(isChecked, () => Primitive.Icon(on, iconSize, color), () => Primitive.Icon(icon, iconSize, color))
            : Primitive.Icon(icon, iconSize, color);
        Element button = Primitive.ToggleButton(Centered(glyph), isChecked, onClick).PartAccessible(new AccessibilityInfo { Name = label });
        ButtonDress.Dress(theme, button, default, appearance, style, size, shape, ButtonKind.IconOnly, checks: true);
        return Tooltip(button, label);
    }

    /// <summary>
    /// Makes a repeat button (<see cref="Primitive.RepeatButton(Element, Action, RepeatButtonOptions?)"/>) with the look of
    /// <see cref="Button"/>.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="onRepeat">What each repeat runs.</param>
    /// <param name="options">The delay and the interval; <see langword="null"/> for the defaults.</param>
    /// <param name="appearance">The look among Fluent's buttons.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <param name="size">The size.</param>
    /// <param name="shape">The shape of the corners.</param>
    /// <returns>The repeat button.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="onRepeat"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element RepeatButton(
        Element content,
        Action onRepeat,
        RepeatButtonOptions? options = null,
        ButtonAppearance appearance = ButtonAppearance.Standard,
        ButtonStyle? style = null,
        ButtonSize size = ButtonSize.Medium,
        ButtonShape shape = ButtonShape.Rounded
    )
    {
        ArgumentNullException.ThrowIfNull(onRepeat);
        Check(appearance, size, shape);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element row = Centered(content);
        Element button = Primitive.RepeatButton(row, onRepeat, options);
        ButtonDress.Dress(theme, button, row, appearance, style, size, shape, ButtonKind.Content);
        return button;
    }

    /// <summary>
    /// Makes a button that acts when held (<see cref="Primitive.HoldButton(Element, Action, Signal{double}?, HoldButtonOptions?)"/>)
    /// with the look of <see cref="Button"/> and the progress drawn as Fluent's progress bar, 2 high along the bottom inside its
    /// border, from the left in the brand's background, under no part of the content, by a draw function that changes no layout.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="onActivated">What the button runs once held long enough.</param>
    /// <param name="progress">The progress the button writes, from 0 to 1; <see langword="null"/> for one of its own.</param>
    /// <param name="options">The time to hold; <see langword="null"/> for the default.</param>
    /// <param name="appearance">The look among Fluent's buttons.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <param name="size">The size.</param>
    /// <param name="shape">The shape of the corners.</param>
    /// <returns>The button.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="onActivated"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element HoldButton(
        Element content,
        Action onActivated,
        Signal<double>? progress = null,
        HoldButtonOptions? options = null,
        ButtonAppearance appearance = ButtonAppearance.Standard,
        ButtonStyle? style = null,
        ButtonSize size = ButtonSize.Medium,
        ButtonShape shape = ButtonShape.Rounded
    )
    {
        ArgumentNullException.ThrowIfNull(onActivated);
        Check(appearance, size, shape);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Signal<double> held = progress ?? Signal.Create(0d);
        Element row = Centered(content);
        Element button = Primitive.HoldButton(row, onActivated, held, options);
        ButtonDress.Dress(theme, button, row, appearance, style, size, shape, ButtonKind.Content);

        // The bar reads the progress when the window draws. A node is drawn again when its draw function changes, so the effect
        // swaps between two functions made once: a frame of the hold allocates nothing.
        // It is drawn by a box that fills the space inside the border, whose edges are where the border's whole pixels end.
        var bar = new HoldBar(theme, held, appearance, style, shape);
        Element ground = Elements.Box().Absolute(0, 0, 0, 0).HitTestVisible(false);
        _ = ThemeLayout.Append(button, ground);
        DrawFunc one = bar.Draw;
        DrawFunc other = bar.DrawAgain;
        bool flip = false;
        _ = Effect.Create(() =>
        {
            _ = held.Get();
            flip = !flip;
            _ = ground.Draw(flip ? one : other);
        });
        return button;
    }

    /// <summary>
    /// Makes a hyperlink button (<see cref="Primitive.HyperlinkButton(Element, Action)"/>) in the shape of WinUI's and Avalonia's:
    /// the padding and the size of <see cref="Button"/>, a transparent background that the subtle hover fills, and the text in the
    /// link's colors, without an underline.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="onClick">What a click runs, in the scope current now.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <param name="size">The size.</param>
    /// <returns>The hyperlink button.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="onClick"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element HyperlinkButton(Element content, Action onClick, ButtonStyle? style = null, ButtonSize size = ButtonSize.Medium)
    {
        ArgumentNullException.ThrowIfNull(onClick);
        return DressHyperlink(content, row => Primitive.HyperlinkButton(row, onClick), style, size);
    }

    /// <summary>
    /// Makes a hyperlink button that opens <paramref name="navigateUri"/> in the OS's default app
    /// (<see cref="Primitive.HyperlinkButton(Element, Uri, Action?)"/>, design §13.1, "HyperlinkButton の URI"), with the look of
    /// <see cref="HyperlinkButton(Element, Action, ButtonStyle?, ButtonSize)"/>.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="navigateUri">The URI a click opens, after <paramref name="onClick"/>.</param>
    /// <param name="onClick">What a click runs before the URI opens, in the scope current now; <see langword="null"/> for nothing.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <param name="size">The size.</param>
    /// <returns>The hyperlink button.</returns>
    /// <remarks>
    /// An app that makes the URI from data it does not trust checks its scheme first (<see cref="ILauncher.LaunchUriAsync"/>).
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="navigateUri"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element HyperlinkButton(
        Element content,
        Uri navigateUri,
        Action? onClick = null,
        ButtonStyle? style = null,
        ButtonSize size = ButtonSize.Medium
    )
    {
        ArgumentNullException.ThrowIfNull(navigateUri);
        return DressHyperlink(content, row => Primitive.HyperlinkButton(row, navigateUri, onClick), style, size);
    }

    // The look of a hyperlink button, on the button that make builds around the centered content.
    private static Element DressHyperlink(Element content, Func<Element, Element> make, ButtonStyle? style, ButtonSize size)
    {
        Check(ButtonAppearance.Standard, size, ButtonShape.Rounded);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element row = Centered(content);
        Element button = make(row);
        ButtonDress.Dress(theme, button, row, null, style, size, ButtonShape.Rounded, ButtonKind.Content);
        return button;
    }

    /// <summary>
    /// Makes a drop-down button (<see cref="Primitive.DropDownButton(Element, Signal{bool}, Func{Element}, PopupOptions?)"/>) with
    /// the look of Fluent v9's menu button: the content and a chevron after it, and, while the popup is open, the expanded look.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="isOpen">Whether the popup is open.</param>
    /// <param name="popup">Makes the popup's content.</param>
    /// <param name="options">The popup's settings; <see langword="null"/> for the defaults.</param>
    /// <param name="appearance">The look among Fluent's buttons.</param>
    /// <param name="style">The values of the look the app sets; <see langword="null"/> for the theme's alone.</param>
    /// <param name="size">The size.</param>
    /// <param name="shape">The shape of the corners.</param>
    /// <returns>The drop-down button.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isOpen"/> or <paramref name="popup"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DropDownButton(
        Element content,
        Signal<bool> isOpen,
        Func<Element> popup,
        PopupOptions? options = null,
        ButtonAppearance appearance = ButtonAppearance.Standard,
        ButtonStyle? style = null,
        ButtonSize size = ButtonSize.Medium,
        ButtonShape shape = ButtonShape.Rounded
    )
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(popup);
        Check(appearance, size, shape);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element row = Centered(content, Chevron(size, style));
        Element button = Primitive.DropDownButton(row, isOpen, popup, options);
        ButtonDress.Dress(theme, button, row, appearance, style, size, shape, ButtonKind.Content, opens: true);
        return button;
    }

    /// <summary>
    /// Makes a split button with the look of Fluent v9's (see
    /// <see cref="Primitive.SplitButton(Element, Action, Signal{bool}, Func{Element}, PopupOptions?, Element?)"/>): the primary part
    /// and the part that opens are joined, the second holds a chevron, and the focus ring goes around both.
    /// </summary>
    /// <param name="content">The content of the primary part: a node of the current tree with no parent.</param>
    /// <param name="onClick">What the primary part runs.</param>
    /// <param name="isOpen">Whether the popup is open.</param>
    /// <param name="popup">Makes the popup's content.</param>
    /// <param name="options">The popup's settings; <see langword="null"/> for the defaults.</param>
    /// <param name="appearance">The look among Fluent's buttons.</param>
    /// <param name="style">The values of the look the app sets, for both parts; <see langword="null"/> for the theme's alone.</param>
    /// <param name="size">The size.</param>
    /// <param name="shape">The shape of the corners.</param>
    /// <returns>The split button.</returns>
    /// <exception cref="ArgumentNullException">A delegate or the signal is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element SplitButton(
        Element content,
        Action onClick,
        Signal<bool> isOpen,
        Func<Element> popup,
        PopupOptions? options = null,
        ButtonAppearance appearance = ButtonAppearance.Standard,
        ButtonStyle? style = null,
        ButtonSize size = ButtonSize.Medium,
        ButtonShape shape = ButtonShape.Rounded
    )
    {
        ArgumentNullException.ThrowIfNull(onClick);
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(popup);
        Check(appearance, size, shape);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element row = Centered(content);
        Element split = Primitive.SplitButton(row, onClick, isOpen, popup, options, Centered(Chevron(size, style)), (primary, opener) =>
            DressSplit(theme, primary, opener, row, appearance, style, size, shape, checks: false)
        );
        return FocusAround(theme, split, style, shape);
    }

    /// <summary>
    /// Makes a toggle split button with the look of <see cref="SplitButton"/> and, while it is on, the checked look of Fluent v9's
    /// toggle button on both parts (see
    /// <see cref="Primitive.ToggleSplitButton(Element, Signal{bool}, Signal{bool}, Func{Element}, PopupOptions?, Element?)"/>).
    /// </summary>
    /// <param name="content">The content of the primary part: a node of the current tree with no parent.</param>
    /// <param name="isChecked">Whether the button is on, which the primary part turns.</param>
    /// <param name="isOpen">Whether the popup is open.</param>
    /// <param name="popup">Makes the popup's content.</param>
    /// <param name="options">The popup's settings; <see langword="null"/> for the defaults.</param>
    /// <param name="appearance">The look among Fluent's buttons.</param>
    /// <param name="style">The values of the look the app sets, for both parts; <see langword="null"/> for the theme's alone.</param>
    /// <param name="size">The size.</param>
    /// <param name="shape">The shape of the corners.</param>
    /// <returns>The toggle split button.</returns>
    /// <exception cref="ArgumentNullException">A signal or the delegate is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ToggleSplitButton(
        Element content,
        Signal<bool> isChecked,
        Signal<bool> isOpen,
        Func<Element> popup,
        PopupOptions? options = null,
        ButtonAppearance appearance = ButtonAppearance.Standard,
        ButtonStyle? style = null,
        ButtonSize size = ButtonSize.Medium,
        ButtonShape shape = ButtonShape.Rounded
    )
    {
        ArgumentNullException.ThrowIfNull(isChecked);
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(popup);
        Check(appearance, size, shape);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element row = Centered(content);
        Element split = Primitive.ToggleSplitButton(row, isChecked, isOpen, popup, options, Centered(Chevron(size, style)), (primary, opener) =>
            DressSplit(theme, primary, opener, row, appearance, style, size, shape, checks: true)
        );
        return FocusAround(theme, split, style, shape);
    }

    /// <summary>
    /// Makes a segmented button (see
    /// <see cref="Primitive.SegmentedButton{T}(Signal{IReadOnlySet{T}}, IReadOnlyList{T}, Func{T, Element}, SegmentedButtonOptions{T}?)"/>)
    /// whose segments are joined as in <see cref="ButtonGroup"/>, with the chosen ones in the checked look of Fluent v9's toggle
    /// button and no check glyph.
    /// </summary>
    /// <typeparam name="T">The type of a segment's value.</typeparam>
    /// <param name="selected">The values chosen.</param>
    /// <param name="segments">The segments' values, in order.</param>
    /// <param name="segment">Makes a segment's content from its value.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="appearance">The look among Fluent's buttons.</param>
    /// <param name="style">The values of the look the app sets, for every segment; <see langword="null"/> for the theme's alone.</param>
    /// <param name="size">The size.</param>
    /// <param name="shape">The shape of the outer corners.</param>
    /// <returns>The segmented button.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">There is no segment, or two have the same value.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element SegmentedButton<T>(
        Signal<IReadOnlySet<T>> selected,
        IReadOnlyList<T> segments,
        Func<T, Element> segment,
        SegmentedButtonOptions<T>? options = null,
        ButtonAppearance appearance = ButtonAppearance.Standard,
        ButtonStyle? style = null,
        ButtonSize size = ButtonSize.Medium,
        ButtonShape shape = ButtonShape.Rounded
    )
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(segment);
        Check(appearance, size, shape);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        int count = segments.Count;

        // The segment's node holds the centered content, whose text takes the size's text from the node.
        return Primitive.SegmentedButton(
            selected,
            segments,
            value => Centered(segment(value)),
            options,
            (item, index) =>
                ButtonDress.Dress(
                    theme,
                    item,
                    item,
                    appearance,
                    style,
                    size,
                    shape,
                    ButtonKind.Content,
                    checks: true,
                    join: JoinOf(index, count),
                    joinable: false
                )
        );
    }

    /// <summary>
    /// Returns how a segment joins its neighbors.
    /// </summary>
    /// <param name="index">The segment's index.</param>
    /// <param name="count">The number of segments.</param>
    /// <returns>The join.</returns>
    internal static ButtonJoin JoinOf(int index, int count) =>
        count == 1 ? ButtonJoin.None
        : index == 0 ? ButtonJoin.First
        : index == count - 1 ? ButtonJoin.Last
        : ButtonJoin.Middle;

    // A split button's parts: the primary part first and the part that opens last, joined. A primary button's divider is drawn over
    // the primary part's right border, as Fluent colors that side alone (useSplitButtonStyles.styles.ts, the primary appearance).
    private static void DressSplit(
        IReadOnlySignal<FluentTheme> theme,
        Element primary,
        Element opener,
        Element row,
        ButtonAppearance appearance,
        ButtonStyle? style,
        ButtonSize size,
        ButtonShape shape,
        bool checks
    )
    {
        ButtonDress.Dress(theme, primary, row, appearance, style, size, shape, ButtonKind.Content, checks, join: ButtonJoin.First, joinable: false);
        ButtonDress.Dress(theme, opener, default, appearance, style, size, shape, ButtonKind.Opener, checks, join: ButtonJoin.Last, joinable: false);
        if (appearance == ButtonAppearance.Primary && style?.Border is null)
        {
            _ = primary.Draw(
                (context, box) =>
                {
                    FluentTheme current = theme.Get();
                    if (ButtonLooks.Of(current, appearance).Divider is { } divider)
                    {
                        float stroke = current.Sizes.StrokeWidths.StrokeWidthThin;
                        context.FillLine(box.X + box.Width - stroke, box.Y, stroke, box.Height, LineAxis.Width, divider, fromEnd: true);
                    }
                }
            );
        }
    }

    // The focus ring of a split button, whose row takes the focus and whose parts fill it: a ring as wide as a part's border and
    // its ring together, drawn over the parts (design §13.1, "focus-visible").
    private static Element FocusAround(IReadOnlySignal<FluentTheme> theme, Element split, ButtonStyle? style, ButtonShape shape)
    {
        _ = Effect.Create(() =>
        {
            FluentTheme current = theme.Get();
            float ring = current.Sizes.StrokeWidths.StrokeWidthThin * 2;
            _ = split
                .CornerRadius(style?.Radius ?? ButtonDress.RadiusOf(current, shape))
                .FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(current, ring) });
        });
        return split;
    }

    // The chevron of a menu button: ChevronDown, 12 when small or medium and 16 when large (useMenuButtonStyles.styles.ts).
    private static Element Chevron(ButtonSize size, ButtonStyle? style) =>
        size == ButtonSize.Large
            ? Primitive.Icon(FluentIcons.ChevronDown16Regular, 16, style?.IconColor)
            : Primitive.Icon(FluentIcons.ChevronDown12Regular, 12, style?.IconColor);

    private static float IconSizeOf(ButtonSize size) => size == ButtonSize.Large ? 24 : 20;

    // The content with its icon before or after it, in a row that centers them; the button's effect sets the gap between them.
    private static Element WithIcon(Element content, IconGlyph? icon, IconPosition position, ButtonSize size, ButtonStyle? style)
    {
        if (icon is not { } glyph)
        {
            return Centered(content);
        }

        Element image = Primitive.Icon(glyph, IconSizeOf(size), style?.IconColor);
        return position == IconPosition.After ? Centered(content, image) : Centered(image, content);
    }

    private static void Check(ButtonAppearance appearance, ButtonSize size, ButtonShape shape)
    {
        if (appearance is < ButtonAppearance.Standard or > ButtonAppearance.Transparent)
        {
            throw new ArgumentOutOfRangeException(nameof(appearance), appearance, "The appearance is not a value of ButtonAppearance.");
        }

        if (size is < ButtonSize.Small or > ButtonSize.Large)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of ButtonSize.");
        }

        if (shape is < ButtonShape.Rounded or > ButtonShape.Square)
        {
            throw new ArgumentOutOfRangeException(nameof(shape), shape, "The shape is not a value of ButtonShape.");
        }
    }

    /// <summary>
    /// Puts the content in the middle of the button, as Fluent's button centers it (design §13.2, "中身の位置"): a row that centers
    /// its children on both axes (row P02h1).
    /// </summary>
    /// <remarks>
    /// The row fills the button's content box: its width as a block child, its height as a fraction, which resolves only when the
    /// button's height is definite (a button a row stretches), and is the content's height otherwise. A row, not a grid, because the
    /// flex layout is in every app and the grid's added 114,936 bytes (Issue #952).
    /// </remarks>
    /// <param name="content">The content.</param>
    /// <returns>The row.</returns>
    internal static Element Centered(params ReadOnlySpan<Element> content) =>
        Elements.Row(content).JustifyContent(JustifyContent.Center).AlignItems(AlignItems.Center).HeightFraction(1);

    // The bar of a hold button's progress (PR #1072's review, B2): Fluent's progress bar of medium thickness, 2 high, along the
    // bottom inside the border, from the left, its ends round. Every size's padding below (3, 5, 8) is taller than it, so it lies
    // under no label or icon: a band over the whole face, as before, drew the label on the brand's color (2.6:1 in light, 1.3:1 in
    // high contrast). It keeps clear of the button's rounded corners. Two methods draw the same, so that the effect can swap the
    // node's draw function to draw it again.
    private sealed class HoldBar(
        IReadOnlySignal<FluentTheme> theme,
        Signal<double> held,
        ButtonAppearance appearance,
        ButtonStyle? style,
        ButtonShape shape
    )
    {
        // Fluent's progress bar's medium thickness (useProgressBarStyles.styles.ts, barThicknessValues.medium).
        private const float Thickness = 2;

        public void Draw(DrawingContext context, Rect box) => Fill(context, box);

        public void DrawAgain(DrawingContext context, Rect box) => Fill(context, box);

        private void Fill(DrawingContext context, Rect box)
        {
            double value = Math.Clamp(held.Get(), 0, 1);
            if (value <= 0)
            {
                return;
            }

            FluentTheme current = theme.Get();
            float stroke = current.Sizes.StrokeWidths.StrokeWidthThin;
            float radius = Math.Max(0, (style?.Radius ?? ButtonDress.RadiusOf(current, shape)) - stroke);
            float inset = Math.Min(radius, box.Height / 2);
            float track = Math.Max(0, box.Width - (2 * inset));
            float width = (float)(track * value);
            float top = box.Y + box.Height - Thickness;

            // In high contrast the brand's background is the OS's ButtonFace, the button's own face, so the bar takes Highlight
            // (colorBrandBackgroundHover there), as the bar of Fluent v9's progress bar does in forced colors
            // (useProgressBarStyles.styles.ts lines 55 and 56). On the primary button's face, which is the brand's background
            // (Highlight in high contrast), the bar takes the color of the text on it, colorNeutralForegroundOnBrand (HighlightText
            // in high contrast), as Fluent draws on the brand's color (question 7 of row B1's fifth PR).
            FluentColors c = current.Colors;
            bool highContrast = current.Variant == ThemeVariant.HighContrast;
            Color fill =
                appearance == ButtonAppearance.Primary
                    ? highContrast
                        ? c.ColorNeutralForeground1Hover
                        : c.ColorNeutralForegroundOnBrand
                    : highContrast
                        ? c.ColorBrandBackgroundHover
                        : c.ColorBrandBackground;
            context.FillLine(box.X + inset, top, width, Thickness, LineAxis.Height, fill, new CornerRadii(Thickness / 2), fromEnd: true);
        }
    }
}
