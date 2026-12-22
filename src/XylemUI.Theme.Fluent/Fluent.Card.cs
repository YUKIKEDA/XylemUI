using System.Runtime.CompilerServices;
using XylemUI.Primitives;
using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

// The Fluent card and its header, preview, and footer (design §13.1, "Card").
public static partial class Fluent
{
    // The room between a header's image or action and its text (useCardHeaderStyles.styles.ts line 27), and between a footer's
    // children (useCardFooterStyles.styles.ts line 19).
    private const float CardInnerGap = 12;

    // The header, previews, and footers of each tree, which a card lays out as Fluent's selectors do (useCardStyles.styles.ts lines
    // 66 to 69 and 105 to 157).
    private static readonly ConditionalWeakTable<object, CardParts> _cardParts = [];

    private enum CardPart
    {
        Other,
        Header,
        Preview,
        Footer,
    }

    /// <summary>
    /// Makes a card with the default settings, as <see cref="Card(CardOptions, ReadOnlySpan{Element})"/> does.
    /// </summary>
    /// <param name="children">The children, such as <see cref="CardHeader"/>, <see cref="CardPreview"/>, and
    /// <see cref="CardFooter"/>, each with no parent.</param>
    /// <returns>The card.</returns>
    /// <exception cref="ArgumentException">A child is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Card(params ReadOnlySpan<Element> children) => Card(new CardOptions(), children);

    /// <summary>
    /// Makes a card drawn as Fluent v9's (design §13.1, "Card"): a box of the size's padding and corners that lays out its children
    /// with a gap of the padding, from top to bottom or, horizontal, from side to side centered across with the last header or footer
    /// taking the room left. A preview (<see cref="CardPreview"/>) reaches the card's border across the card, and along it when it is
    /// the first or the last child. The card clips its children to its corners. A card is a container: Tab stops at the focusable
    /// nodes inside it in turn (design §13.1, "中にフォーカスできるものがある時"). With <see cref="CardOptions.Selected"/> it is a
    /// check box (<see cref="Primitive.Checkbox(Element, Signal{bool})"/>) that a press on it, Space, and Enter while it has the focus
    /// itself turn, with Fluent's interactive looks, its selected look while selected, and the focus ring inside its border, and no
    /// box of a check box drawn (design §13.1, "選べるカード"). A press on a focusable node inside it, such as a button, or on a node
    /// inside one does not turn it, as in Fluent.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <param name="children">The children, such as <see cref="CardHeader"/>, <see cref="CardPreview"/>, and
    /// <see cref="CardFooter"/>, each with no parent.</param>
    /// <returns>The card.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's value of the options is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">A child is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Card(CardOptions options, params ReadOnlySpan<Element> children)
    {
        ArgumentNullException.ThrowIfNull(options);
        CheckCard(options);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        CardAppearance appearance = options.Appearance;
        bool horizontal = options.Orientation == CardOrientation.Horizontal;
        float pad = options.Size switch
        {
            CardSize.Small => 8,
            CardSize.Large => 16,
            _ => 12,
        };

        var parts = new CardPart[children.Length];
        Element[] nodes = children.ToArray();
        for (int i = 0; i < children.Length; i++)
        {
            parts[i] = PartOf(children[i]);
        }

        // A horizontal card's last header or footer grows (useCardStyles.styles.ts lines 127 to 130): a grid whose tracks are the
        // children's own sizes, the last one the room left. No public method makes a flex item grow, so the grid's layout code is
        // kept in every app that makes a card, a vertical one too. Row L18 adds that method and makes this card a row.
        Element inner;
        if (horizontal)
        {
            var tracks = new GridTrack[children.Length];
            for (int i = 0; i < tracks.Length; i++)
            {
                bool grows = i == tracks.Length - 1 && parts[i] is CardPart.Header or CardPart.Footer;
                tracks[i] = grows ? Track.Fr(1) : Track.Auto;
            }

            inner = Elements.Grid(tracks, [Track.Auto], children).AlignItems(AlignItems.Center).JustifyContent(JustifyContent.Start);
        }
        else
        {
            inner = Elements.Column(children);
        }

        Signal<bool>? selected = options.Selected;
        Element surface = selected is { } value ? Primitive.CheckboxOverFocusables(inner, value) : Elements.Box(inner);
        Element root = Elements.Box(surface);
        bool shadowed = appearance is CardAppearance.Filled or CardAppearance.FilledAlternative;

        // A card that can be selected lifts on the hover to shadow8 (useCardStyles.styles.ts lines 195 to 199 and 234 to 238). A
        // shadow is no part of a pseudo-state's look, so the hover is followed by the pointer's enter and leave, which a disabled
        // card does not get.
        Signal<bool> hovered = Signal.Create(false);
        if (selected is not null && shadowed)
        {
            _ = surface
                .On(PointerEventKind.Enter, EventPhase.Bubble, (in PointerEvent _) => hovered.Set(true))
                .On(PointerEventKind.Leave, EventPhase.Bubble, (in PointerEvent _) => hovered.Set(false));
        }

        // Fluent turns a card that can be selected at Enter too (useCardSelectable.ts lines 82 to 90). The check box lets Enter go on
        // to its ancestors, so the card turns it while it has the focus itself, not while a node inside it has.
        if (selected is { } toggled)
        {
            IReadOnlySignal<bool> focused = surface.IsFocused();
            _ = surface.On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) =>
            {
                if (e.Key == Key.Enter && e.Modifiers == KeyModifiers.None && !e.IsRepeat && focused.Get())
                {
                    e.StopPropagation();
                    toggled.Set(!toggled.Get());
                }
            });
        }

        _ = Effect.Create(() =>
        {
            FluentTheme current = theme.Get();
            float stroke = current.Sizes.StrokeWidths.StrokeWidthThin;

            // The border is drawn over the content in Fluent (an ::after, lines 51 to 64) and takes no room; here it takes the
            // border's width from the padding, and a preview reaches the border's inside.
            float inside = pad - stroke;
            float radius = options.Size switch
            {
                CardSize.Small => current.Radii.BorderRadiusSmall,
                CardSize.Large => current.Radii.BorderRadiusLarge,
                _ => current.Radii.BorderRadiusMedium,
            };
            CardLooks looks = CardLooks.Of(current, appearance, selected is not null, selected?.Get() ?? false);
            _ = inner.Gap(pad);
            _ = surface
                .Padding(inside)
                .Border(stroke, looks.Border)
                .CornerRadius(radius)
                .Overflow(Overflow.Clip, Overflow.Clip)
                .Background(looks.Background)
                .Foreground(looks.Foreground)
                .Disabled(looks.Disabled);
            if (looks.Hovered is { } hover)
            {
                _ = surface
                    .Hovered(hover)
                    .Pressed(looks.Pressed!.Value)
                    .FocusVisible(new PaintStyle { InnerRing = ButtonLooks.FocusRing(current, current.Sizes.StrokeWidths.StrokeWidthThick) });
            }

            if (shadowed)
            {
                _ = root.CornerRadius(radius);
            }

            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] != CardPart.Preview)
                {
                    continue;
                }

                float start = i == 0 ? -inside : 0;
                float end = i == parts.Length - 1 ? -inside : 0;
                Element preview = nodes[i];
                _ = horizontal ? preview.Margin(start, -inside, end, -inside) : preview.Margin(-inside, start, -inside, end);
            }
        });

        // The shadow is written by an effect of its own, so that a hover runs no more than it: the effect above makes the looks again.
        if (shadowed)
        {
            _ = Effect.Create(() =>
            {
                FluentShadows shadows = theme.Get().Shadows;
                FluentShadow shadow = hovered.Get() ? shadows.Shadow8 : shadows.Shadow4;
                _ = root.Shadow(shadow.Ambient);
                _ = surface.Shadow(shadow.Key);
            });
        }

        return root;
    }

    /// <summary>
    /// Makes the header of a card, laid out as Fluent v9's <c>CardHeader</c> (design §13.1, "Card"): the image, then the header with
    /// the description under it taking the room left, then the action, centered across, with 12 between the image and the text and
    /// between the text and the action.
    /// </summary>
    /// <param name="header">The header's text: a node of the current tree with no parent.</param>
    /// <param name="description">The description under the header; <see langword="null"/> for none.</param>
    /// <param name="image">The image or avatar before the text; <see langword="null"/> for none.</param>
    /// <param name="action">The action after the text, such as a button; <see langword="null"/> for none.</param>
    /// <returns>The header.</returns>
    /// <exception cref="ArgumentException">A node is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element CardHeader(Element header, Element? description = null, Element? image = null, Element? action = null)
    {
        // Fluent's header is a grid of min-content, 1fr, and min-content columns, the image and the action spanning the two rows
        // (useCardHeaderStyles.styles.ts lines 55 to 80); without a description, a row whose header grows (lines 82 to 94). Here it
        // is a row of flex layout, so that a card needs no grid's layout code: the image and the text, and the action at the far end
        // of the room (space-between), each centered across. The text keeps the width of its content, which the grid's 1fr column
        // stretched; its text is drawn from its start in both, so the two look the same.
        Element text = description is { } under ? Elements.Column(header, under) : Elements.Column(header);
        Element lead = image is { } picture
            ? Elements.Row(Elements.Box(picture).Margin(0, 0, CardInnerGap, 0), text).AlignItems(AlignItems.Center)
            : text;
        Element root = (action is { } button ? Elements.Row(lead, Elements.Box(button).Margin(CardInnerGap, 0, 0, 0)) : Elements.Row(lead))
            .JustifyContent(JustifyContent.SpaceBetween)
            .AlignItems(AlignItems.Center);
        Register(root, CardPart.Header);
        return root;
    }

    /// <summary>
    /// Makes the preview of a card, laid out as Fluent v9's <c>CardPreview</c> (design §13.1, "Card"): the content as wide as the
    /// preview, which reaches the card's border (<see cref="Card(CardOptions, ReadOnlySpan{Element})"/>), and a logo of 32 over its
    /// bottom left corner, 12 in from it.
    /// </summary>
    /// <param name="content">The content, such as an image: a node of the current tree with no parent.</param>
    /// <param name="logo">The logo; <see langword="null"/> for none.</param>
    /// <returns>The preview.</returns>
    /// <exception cref="ArgumentException">A node is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element CardPreview(Element content, Element? logo = null)
    {
        // The logo's place (useCardPreviewStyles.styles.ts lines 26 to 32).
        Element root = logo is { } mark
            ? Elements.Column(content, Elements.Box(mark).Absolute(left: 12, bottom: 12).Width(32).Height(32))
            : Elements.Column(content);
        Register(root, CardPart.Preview);
        return root;
    }

    /// <summary>
    /// Makes the footer of a card, laid out as Fluent v9's <c>CardFooter</c> (design §13.1, "Card"): the content, and the action at
    /// the far end, 12 from it at least.
    /// </summary>
    /// <param name="content">The content, such as a row of buttons: a node of the current tree with no parent.</param>
    /// <param name="action">The action at the far end; <see langword="null"/> for none.</param>
    /// <returns>The footer.</returns>
    /// <exception cref="ArgumentException">A node is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element CardFooter(Element content, Element? action = null)
    {
        // The action's left margin is auto in Fluent (useCardFooterStyles.styles.ts line 22): the room left goes between the
        // content and the action.
        Element root = action is { } end
            ? Elements.Row(content, end).Gap(CardInnerGap).JustifyContent(JustifyContent.SpaceBetween)
            : Elements.Row(content).Gap(CardInnerGap);
        Register(root, CardPart.Footer);
        return root;
    }

    private static void CheckCard(CardOptions options)
    {
        if (options.Appearance is < CardAppearance.Filled or > CardAppearance.Subtle)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Appearance, "The appearance is not a value of CardAppearance.");
        }

        if (options.Orientation is < CardOrientation.Vertical or > CardOrientation.Horizontal)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Orientation, "The orientation is not a value of CardOrientation.");
        }

        if (options.Size is < CardSize.Medium or > CardSize.Large)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Size, "The size is not a value of CardSize.");
        }
    }

    private static void Register(Element part, CardPart kind)
    {
        Dictionary<Element, CardPart> table = _cardParts.GetValue(Primitive.TreeKey(part), static _ => new CardParts()).Parts;
        table[part] = kind;
        Scope.OnCleanup(() => table.Remove(part));
    }

    private static CardPart PartOf(Element child) =>
        !child.IsNone && _cardParts.TryGetValue(Primitive.TreeKey(child), out CardParts? parts) && parts.Parts.TryGetValue(child, out CardPart kind)
            ? kind
            : CardPart.Other;

    // The parts of one tree. A value of a ConditionalWeakTable is a class of our own whose constructor is not public, as
    // ButtonDress's (.cursor/rules/aot.mdc).
    private sealed class CardParts
    {
        internal CardParts() { }

        internal Dictionary<Element, CardPart> Parts { get; } = [];
    }

    // The colors of a card for its appearance, whether it can be selected, and whether it is (useCardStyles.styles.ts lines 72 to
    // 408). A card that cannot be selected has no hovered or pressed look. In high contrast, a selected card and a hovered or
    // pressed one that can be selected take Highlight under HighlightText with a border of Highlight, and one that can be selected
    // has a border of Highlight (lines 354 to 386), read from the high-contrast tokens that hold them (ButtonLooks).
    private sealed record CardLooks(Color Background, Color Border, Color Foreground, PaintStyle Disabled, PaintStyle? Hovered, PaintStyle? Pressed)
    {
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "CardLooks";
            }

            var text = RecordText.Begin("CardLooks");
            return RecordText.End(text, PrintMembers(text));
        }

        // The looks made for each theme, 4 appearances by whether the card can be selected and whether it is, so that a change of
        // the theme allocates nothing once each theme's looks are made (design §13.2, the setter; Issue #1559).
        private static readonly ConditionalWeakTable<FluentTheme, Made> _made = [];

        public static CardLooks Of(FluentTheme theme, CardAppearance appearance, bool selectable, bool selected)
        {
            if (!_made.TryGetValue(theme, out Made? made))
            {
                made = new Made();
                _made.AddOrUpdate(theme, made);
            }

            int at = ((int)appearance * 4) + (selectable ? 2 : 0) + (selected ? 1 : 0);
            return made.Looks[at] ??= Make(theme, appearance, selectable, selected);
        }

        private static CardLooks Make(FluentTheme theme, CardAppearance appearance, bool selectable, bool selected)
        {
            FluentColors c = theme.Colors;
            (Color background, Color hover, Color press, Color chosen) = appearance switch
            {
                CardAppearance.FilledAlternative => (
                    c.ColorNeutralBackground2,
                    c.ColorNeutralBackground2Hover,
                    c.ColorNeutralBackground2Pressed,
                    c.ColorNeutralBackground2Selected
                ),
                CardAppearance.Outline => (
                    c.ColorTransparentBackground,
                    c.ColorTransparentBackgroundHover,
                    c.ColorTransparentBackgroundPressed,
                    c.ColorTransparentBackgroundSelected
                ),
                CardAppearance.Subtle => (
                    c.ColorSubtleBackground,
                    c.ColorSubtleBackgroundHover,
                    c.ColorSubtleBackgroundPressed,
                    c.ColorSubtleBackgroundSelected
                ),
                _ => (c.ColorNeutralBackground1, c.ColorNeutralBackground1Hover, c.ColorNeutralBackground1Pressed, c.ColorNeutralBackground1Selected),
            };
            bool alternative = appearance == CardAppearance.FilledAlternative;
            bool outline = appearance == CardAppearance.Outline;
            Color border = outline ? c.ColorNeutralStroke1 : c.ColorTransparentStroke;
            var disabled = new PaintStyle
            {
                Background = outline ? c.ColorTransparentBackground : c.ColorNeutralBackgroundDisabled,
                BorderPaint = c.ColorNeutralStrokeDisabled,
                Foreground = c.ColorNeutralForegroundDisabled,
            };
            Color foreground = c.ColorNeutralForeground1;
            if (!selectable)
            {
                return new(background, border, foreground, disabled, null, null);
            }

            if (theme.Variant == ThemeVariant.HighContrast)
            {
                Color highlight = c.ColorBrandBackgroundHover;
                Color highlightText = c.ColorNeutralForeground1Hover;
                var lit = new PaintStyle
                {
                    Background = highlight,
                    BorderPaint = highlight,
                    Foreground = highlightText,
                };
                return selected
                    ? new(highlight, highlight, highlightText, disabled, lit, lit)
                    : new(background, highlight, foreground, disabled, lit, lit);
            }

            // Selected: the selected background and colorNeutralStroke1Selected, the hover keeping the background with the selected
            // text (lines 204 to 215, 243 to 254, 289 to 300, 341 to 352). The pressed background and the outline's hovered and
            // pressed borders stay, as their selectors win over the selected ones.
            Color hoverText = selected
                ? alternative
                    ? c.ColorNeutralForeground2Selected
                    : c.ColorNeutralForeground1Selected
                : alternative
                    ? c.ColorNeutralForeground2Hover
                    : c.ColorNeutralForeground1Hover;
            var hovered = new PaintStyle
            {
                Background = selected ? chosen : hover,
                BorderPaint = outline ? c.ColorNeutralStroke1Hover : null,
                Foreground = hoverText,
            };
            var pressed = new PaintStyle { Background = press, BorderPaint = outline ? c.ColorNeutralStroke1Pressed : null };
            return selected
                ? new(chosen, c.ColorNeutralStroke1Selected, foreground, disabled, hovered, pressed)
                : new(background, border, foreground, disabled, hovered, pressed);
        }

        // One theme's looks. A value of a ConditionalWeakTable is a class of our own whose constructor is not public, as CardParts.
        private sealed class Made
        {
            internal Made() { }

            internal CardLooks?[] Looks { get; } = new CardLooks?[16];
        }
    }
}
