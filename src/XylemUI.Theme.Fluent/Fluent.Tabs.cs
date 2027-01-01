using System.Runtime.CompilerServices;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent underline tab strip and set of tabs (design §13.1, "テーマ", the table of the underline tab strip; row B3's Q1 and Q2).
// The values are Fluent v9's react-tabs at microsoft/fluentui f9720c35: T is react-tabs/library/src/components/Tab/
// useTabStyles.styles.ts, TL is TabList/useTabListStyles.styles.ts, and A is Tab/useTabAnimatedIndicator.styles.ts.
public static partial class Fluent
{
    /// <summary>
    /// Makes a tab strip (<see cref="Primitive.TabStrip{T, TKey}"/>) drawn as Fluent v9's <c>TabList</c> (design §13.1, "テーマ";
    /// row B3's Q1): each tab is <paramref name="label"/>'s content in a box with Fluent's padding, text, and colors for the
    /// appearance and the size. The selected tab's text is strong, and each tab keeps the width of its strong text, so that a change
    /// of the selection moves no tab (react-tabs' <c>reserveSelectedTabSpace</c>). An icon in the content made by
    /// <see cref="Primitive.Icon"/> with no color of its own takes the brand's color on the selected tab, and its hovered and pressed
    /// shades while the tab is hovered and pressed. Outside the circular appearances the selected tab has an indicator along its bottom edge (along its start edge in a vertical strip), which slides
    /// from the tab selected before over 300 ms (durationSlow, curveDecelerateMax) unless the OS asks for less motion or the tab
    /// is disabled; a hovered or pressed tab that can be chosen shows a gray indicator in its place. A close button the strip
    /// makes (<see cref="TabStripOptions{T}.CloseButton"/>) goes after the content. The density changes none of the sizes.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the tabs apart.</typeparam>
    /// <param name="items">The items, one tab for each, in their order.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selected">The key of the selected tab, written both ways.</param>
    /// <param name="label">Makes the content of a tab (its text and icon). It is called twice for each tab: the second content
    /// is laid out in the strong text, never drawn, left out of the accessibility tree, and takes no pointer.</param>
    /// <param name="options">Which way the strip runs, which tabs can be chosen, what lies around the tabs, and the scroll buttons;
    /// the defaults when <see langword="null"/>.</param>
    /// <param name="appearance">The look among Fluent's tab strips.</param>
    /// <param name="size">The size of the tabs.</param>
    /// <returns>The strip.</returns>
    /// <exception cref="ArgumentNullException">An argument but <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="appearance"/> or <paramref name="size"/> is not a value of its
    /// enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element TabStrip<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> selected,
        Func<TabLook<T>, Element> label,
        TabStripOptions<T>? options = null,
        TabListAppearance appearance = TabListAppearance.Transparent,
        TabSize size = TabSize.Medium
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(label);
        TabStripOptions<T> settings = options ?? new TabStripOptions<T>();
        TabStripDress strip = TabStripDress.Make(appearance, size, settings.Orientation == SemanticsOrientation.Vertical);
        return Primitive.TabStrip(items, key, selected, look => strip.Tab(look, label), strip.Spaced(settings));
    }

    /// <summary>
    /// Makes a set of tabs (<see cref="Primitive.Tabs{T, TKey}"/>) whose strip is drawn as Fluent v9's <c>TabList</c>, as
    /// <see cref="TabStrip{T, TKey}"/> draws it (design §13.1, "テーマ"; row B3's Q1). The content has no look of its own.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the tabs apart.</typeparam>
    /// <param name="items">The items, one tab and one content for each, in their order.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selected">The key of the selected tab, written both ways.</param>
    /// <param name="label">Makes the content of a tab (its text and icon), called twice for each tab as
    /// <see cref="TabStrip{T, TKey}"/> calls it.</param>
    /// <param name="content">Makes the content of a tab from its item's signal: a node of the current tree with no parent.</param>
    /// <param name="strip">The strip's settings; the defaults when <see langword="null"/>.</param>
    /// <param name="stack">The content's settings; the defaults when <see langword="null"/>.</param>
    /// <param name="appearance">The look among Fluent's tab strips.</param>
    /// <param name="size">The size of the tabs.</param>
    /// <returns>The set's root, which holds the strip and the content.</returns>
    /// <exception cref="ArgumentNullException">An argument but <paramref name="strip"/> and <paramref name="stack"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="appearance"/> or <paramref name="size"/> is not a value of its
    /// enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Tabs<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> selected,
        Func<TabLook<T>, Element> label,
        Func<IReadOnlySignal<T>, Element> content,
        TabStripOptions<T>? strip = null,
        StackOptions? stack = null,
        TabListAppearance appearance = TabListAppearance.Transparent,
        TabSize size = TabSize.Medium
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(label);
        TabStripOptions<T> settings = strip ?? new TabStripOptions<T>();
        TabStripDress dress = TabStripDress.Make(appearance, size, settings.Orientation == SemanticsOrientation.Vertical);
        return Primitive.Tabs(items, key, selected, look => dress.Tab(look, label), content, dress.Spaced(settings), stack);
    }

    // The mark of the selected tab of a strip that is one of several groups, as a dock's are (design §13.1, "ドッキング"): the brand's
    // color in the group the focus is in, and a quiet one in the others. colorNeutralStroke1 is the text's color in high contrast, far
    // from Highlight. It is here and not in DockLooks, so that an app with tabs and no dock keeps none of the dock.
    private static Color GroupMark(FluentTheme theme, bool active) =>
        active ? theme.Colors.ColorCompoundBrandStroke : theme.Colors.ColorNeutralStroke1;

    /// <summary>
    /// The look of one underline tab strip: its appearance, size, and orientation, the selected tab, and the slide of the selected
    /// indicator from the tab selected before (row B3's Q2; A lines 78 to 145). The slide moves the indicator's start by the
    /// distance between the two tabs' starts and its length by the ratio of their lengths, both back to nothing along the curve, as
    /// A's translate and scale do; its round ends keep their radius, where the web's scale stretches them.
    /// </summary>
    internal sealed class TabStripDress
    {
        private readonly IReadOnlySignal<FluentTheme> _theme;
        private readonly Dictionary<object, TabDress> _tabs = new(ReferenceEqualityComparer.Instance);

        // The selected indicator's place: 1 where it rests on the selected tab, 0 at the start of a slide. None in the circular
        // appearances, which have no indicator (T line 630).
        private readonly Animation? _slide;
        private TabDress? _selected;
        private float _offset;
        private float _scale = 1;

        private TabStripDress(IReadOnlySignal<FluentTheme> theme, TabListAppearance appearance, TabSize size, bool vertical)
        {
            (_theme, Appearance, Size, Vertical) = (theme, appearance, size, vertical);
            if (!Circular)
            {
                Animation slide = _slide = Animation.Create(FluentMotion.DurationSlow, FluentMotion.CurveDecelerateMax, 1);
                _ = Effect.Create(() =>
                {
                    _ = slide.Value.Get();
                    _selected?.Redraw();
                });
            }
        }

        /// <summary>
        /// Gets the appearance.
        /// </summary>
        public TabListAppearance Appearance { get; }

        /// <summary>
        /// Gets the size.
        /// </summary>
        public TabSize Size { get; }

        /// <summary>
        /// Gets a value indicating whether the strip runs vertically.
        /// </summary>
        public bool Vertical { get; }

        /// <summary>
        /// Gets a value indicating whether the appearance is a circular one.
        /// </summary>
        public bool Circular => Appearance is TabListAppearance.SubtleCircular or TabListAppearance.FilledCircular;

        /// <summary>
        /// Gets whether the set of tabs is the one in use among several (a dock's groups), whose indicator alone has the brand's color;
        /// <see langword="null"/> for a set of its own, whose indicator always has it.
        /// </summary>
        public IReadOnlySignal<bool>? IsActive { get; private set; }

        /// <summary>
        /// Makes the indicator follow whether the set is the one in use.
        /// </summary>
        /// <param name="isActive">Whether it is.</param>
        /// <returns>This strip.</returns>
        public TabStripDress Following(IReadOnlySignal<bool> isActive)
        {
            IsActive = isActive;
            _ = Effect.Create(() =>
            {
                _ = isActive.Get();
                _selected?.Redraw();
            });
            return this;
        }

        /// <summary>
        /// Makes the look of a strip, after checking its appearance and its size.
        /// </summary>
        /// <param name="appearance">The appearance.</param>
        /// <param name="size">The size.</param>
        /// <param name="vertical">Whether the strip runs vertically.</param>
        /// <returns>The look.</returns>
        /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
        /// <exception cref="InvalidOperationException">No theme is provided here; or there is no current scope.</exception>
        public static TabStripDress Make(TabListAppearance appearance, TabSize size, bool vertical)
        {
            if (appearance > TabListAppearance.FilledCircular)
            {
                throw new ArgumentOutOfRangeException(nameof(appearance), appearance, "The appearance is not a value of TabListAppearance.");
            }

            if (size > TabSize.Large)
            {
                throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of TabSize.");
            }

            return new TabStripDress(FluentTheme.UseForControl(), appearance, size, vertical);
        }

        /// <summary>
        /// Returns the strip's options with the gap between the circular tabs: spacingHorizontalSNudge when small, else
        /// spacingHorizontalS (TL lines 31 to 54); none for the others.
        /// </summary>
        /// <typeparam name="T">The type of an item.</typeparam>
        /// <param name="options">The app's options.</param>
        /// <returns>The options the primitive takes.</returns>
        public TabStripOptions<T> Spaced<T>(TabStripOptions<T> options)
        {
            if (!Circular)
            {
                return options;
            }

            IReadOnlySignal<FluentTheme> theme = _theme;
            bool small = Size == TabSize.Small;
            return options with
            {
                Gap = Computed.Create(() =>
                {
                    FluentSpacing spacing = theme.Get().Spacing;
                    return small ? spacing.SpacingHorizontalSNudge : spacing.SpacingHorizontalS;
                }),
            };
        }

        /// <summary>
        /// Makes the look of a tab around the app's content.
        /// </summary>
        /// <typeparam name="T">The type of an item.</typeparam>
        /// <param name="look">What the strip tells of the tab.</param>
        /// <param name="label">Makes the tab's content.</param>
        /// <returns>The tab's node.</returns>
        public Element Tab<T>(TabLook<T> look, Func<TabLook<T>, Element> label)
        {
            // The content twice in one column: the one shown, and one laid out in the strong text with no height, so that the column
            // is as wide as the wider of the two (T lines 754 to 769, the reserved space).
            Element shown = label(look);
            Element reserved = label(look);
            Element shownBox = Elements.Box(shown);
            Element reservedBox = Elements
                .Box(reserved)
                .Height(0)
                .Overflow(Overflow.Clip, Overflow.Clip)
                .HitTestVisible(false)
                .Accessible(Roles.Excluded);
            Element column = Elements.Column(shownBox, reservedBox);
            Element box = look.CloseButton is { } close ? Elements.Row(column, close) : Elements.Row(column);
            _ = box.AlignItems(AlignItems.Center).JustifyContent(Vertical ? JustifyContent.FlexStart : JustifyContent.Center);
            var dress = new TabDress(this, box, column, shownBox, reservedBox, shown, reserved);

            // The tab's own look is the first made for its selected signal; the strip makes another for a drag's preview, which
            // takes no part in the slide.
            IReadOnlySignal<bool> isSelected = look.IsSelected;
            if (_tabs.TryAdd(isSelected, dress))
            {
                dress.IsMain = true;
                Scope.OnCleanup(() =>
                {
                    if (_tabs.TryGetValue(isSelected, out TabDress? kept) && kept == dress)
                    {
                        _ = _tabs.Remove(isSelected);
                    }

                    if (_selected == dress)
                    {
                        _selected = null;
                    }
                });
            }

            IReadOnlySignal<FluentTheme> theme = _theme;
            _ = Effect.Create(() => dress.Apply(theme.Get(), isSelected.Get(), Primitive.IconsMade(box)));
            return box;
        }

        /// <summary>
        /// Gets where the indicator of a tab is in its slide: the offset of its start and the scale of its length.
        /// </summary>
        /// <param name="tab">The tab.</param>
        /// <param name="offset">The distance of the indicator's start from its rest, along the strip.</param>
        /// <returns>The scale of the indicator's length, 1 at rest.</returns>
        public float SlideOf(TabDress tab, out float offset)
        {
            if (_slide is not { } slide || tab != _selected)
            {
                offset = 0;
                return 1;
            }

            float done = slide.Value.Get();
            offset = _offset * (1 - done);
            return _scale + ((1 - _scale) * done);
        }

        /// <summary>
        /// Learns that a tab is selected: its indicator slides from the tab selected before when both are laid out and the tab is
        /// not disabled, and rests at once otherwise (A lines 88 to 124).
        /// </summary>
        /// <param name="tab">The tab.</param>
        public void Select(TabDress tab)
        {
            TabDress? before = _selected;
            _selected = tab;
            if (_slide is not { } slide || before == tab)
            {
                return;
            }

            if (
                before is not null
                && (Primitive.StatesOf(tab.Box) & PartStates.Disabled) == 0
                && Primitive.TryLaidOutBox(before.Box, out Rect from)
                && Primitive.TryLaidOutBox(tab.Box, out Rect to)
            )
            {
                _offset = Vertical ? from.Y - to.Y : from.X - to.X;
                _scale = Vertical ? from.Height / to.Height : from.Width / to.Width;
                slide.Set(0);
                slide.Forward();
                return;
            }

            slide.Set(1);
        }
    }

    /// <summary>
    /// The look of one tab: its box's colors, padding, and text for the theme and whether it is selected, the strong text of the
    /// content laid out under it, the icons' color, and the indicators its draw function paints.
    /// </summary>
    internal sealed class TabDress
    {
        private readonly TabStripDress _strip;
        private readonly Element _column;
        private readonly Element _shownBox;
        private readonly Element _reservedBox;
        private readonly Element _shown;
        private readonly Element _reserved;
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;

        // The key of the tab's box, whose hover and press the selected tab's icons follow (design §2.13, "親の状態に従う子の見た目").
        private readonly StateGroup _group = new();
        private FluentTheme? _theme;
        private bool _on;
        private bool _flip;

        // The icons' gap and count sized last: the walk over the content's icons runs again only when they change. A layout value
        // is written at each run, as one equal to the one there changes nothing (design §2.13).
        private bool _laid;
        private float _laidGap;
        private int _laidIcons;

        /// <summary>
        /// Initializes a new instance of the <see cref="TabDress"/> class.
        /// </summary>
        /// <param name="strip">The strip's look.</param>
        /// <param name="box">The tab's node.</param>
        /// <param name="column">The column of the two contents.</param>
        /// <param name="shownBox">The box of the content shown.</param>
        /// <param name="reservedBox">The box of the content laid out in the strong text.</param>
        /// <param name="shown">The content shown.</param>
        /// <param name="reserved">The content laid out in the strong text.</param>
        public TabDress(TabStripDress strip, Element box, Element column, Element shownBox, Element reservedBox, Element shown, Element reserved)
        {
            (_strip, Box, _column, _shownBox, _reservedBox, _shown, _reserved) = (strip, box, column, shownBox, reservedBox, shown, reserved);
            _one = Draw;
            _other = DrawAgain;
            _ = box.StateGroup(_group);
            if (!strip.Circular)
            {
                _ = box.Draw(_one);
            }
        }

        /// <summary>
        /// Gets the tab's node.
        /// </summary>
        public Element Box { get; }

        /// <summary>
        /// Gets or sets a value indicating whether this is the tab's own look, not a drag's preview.
        /// </summary>
        public bool IsMain { get; set; }

        /// <summary>
        /// Writes the tab's look for a theme and whether it is selected (T lines 30 to 304 and 523 to 595).
        /// </summary>
        /// <param name="theme">The theme.</param>
        /// <param name="on">Whether the tab is selected.</param>
        /// <param name="icons">The count that goes up when icons are made under the tab (<see cref="Primitive.IconsMade"/>): the icons
        /// are dressed again when it changes, so that one the content makes later takes its size, gap, and color at once.</param>
        public void Apply(FluentTheme theme, bool on, int icons)
        {
            TabListAppearance appearance = _strip.Appearance;
            TabLooks looks = TabLooks.Of(theme, appearance, on);
            FluentRadii radii = theme.Radii;
            _ = Box.Background(looks.Background)
                .Foreground(looks.Foreground)
                .Hovered(looks.Hovered)
                .Pressed(looks.Pressed)
                .Disabled(looks.Disabled)
                .FocusVisible(looks.Focus)
                .CornerRadius(_strip.Circular ? radii.BorderRadiusCircular : radii.BorderRadiusMedium);

            // The text: body1 and body1Strong, or body2 and subtitle2 when large (T lines 568 to 583); the reserved content is always
            // in the strong one.
            FluentTypography type = theme.Typography;
            bool large = _strip.Size == TabSize.Large;
            FluentTextStyle text = large ? type.Body2 : type.Body1;
            FluentTextStyle strong = large ? type.Subtitle2 : type.Body1Strong;
            _ = Box.FontSize(text.FontSize).LineHeight(text.LineHeight);
            _ = _reservedBox.FontWeight(strong.Weight);
            _ = _shownBox.FontWeight(on ? strong.Weight : text.Weight);

            FluentSpacing spacing = theme.Spacing;
            float stroke = theme.Sizes.StrokeWidths.StrokeWidthThin;
            (float x, float y) = Padding(spacing, stroke);
            float gap = _strip.Size == TabSize.Small ? spacing.SpacingHorizontalXXS : spacing.SpacingHorizontalSNudge;
            float inner = spacing.SpacingHorizontalXXS;
            _ = Box.Padding(x, y).Gap(gap);

            // The content's padding of spacingHorizontalXXS on each side (T lines 568 to 574).
            _ = _column.Padding(inner, 0);
            if (_strip.Circular)
            {
                _ = Box.Border(stroke, looks.Border);
            }

            if (!_laid || _laidGap != gap || _laidIcons != icons)
            {
                // The icon 20 wide, or 24 when large (T lines 540 to 554; the owner's D4 on Issue #1089), and the gap between it and the
                // text (T lines 64 to 90), on the row that holds the icon in the content; and the gap between the content and a close
                // button. The size is not a token: Fluent writes the numbers.
                float iconSize = large ? 24 : 20;
                Primitive.SizeIcons(_shown, iconSize);
                Primitive.SizeIcons(_reserved, iconSize);
                Primitive.GapIcons(_shown, gap);
                Primitive.GapIcons(_reserved, gap);
            }

            (_laid, _laidGap, _laidIcons) = (true, gap, icons);

            // The selected tab's icon is colorCompoundBrandForeground1, and its Hover and Pressed while the tab is hovered and pressed
            // (T lines 158 to 167); the circular tabs' icon takes the text's color (T lines 184 to 189), as the others' does while not
            // selected. In high contrast the hovered and pressed tab is Highlight (colorTransparentBackgroundHover and
            // colorSubtleBackgroundHover, tokens' alias/highContrastColor.ts lines 111 to 112 and 122 to 123), and so is the icon's
            // Hover and Pressed (line 52 to 53), which would hide it: the icon takes HighlightText (colorNeutralForeground1Hover and
            // Pressed, as the text does), the color Fluent gives the icons on its tabs that are Highlight while hovered (T lines 255 to
            // 268). At rest it keeps colorCompoundBrandForeground1 (the owner's decision A on Issue #1540).
            FluentColors c = theme.Colors;
            bool brand = on && !_strip.Circular;
            bool hc = theme.Variant == ThemeVariant.HighContrast;
            Primitive.ColorIcons(_shown, brand ? c.ColorCompoundBrandForeground1 : null, c.ColorNeutralForegroundDisabled);
            Primitive.GroupColorIcons(
                _shown,
                _group,
                brand ? (hc ? c.ColorNeutralForeground1Hover : c.ColorCompoundBrandForeground1Hover) : null,
                brand ? (hc ? c.ColorNeutralForeground1Pressed : c.ColorCompoundBrandForeground1Pressed) : null
            );

            bool selectedNow = on && !_on;
            (_theme, _on) = (theme, on);
            if (selectedNow && IsMain)
            {
                _strip.Select(this);
            }

            Redraw();
        }

        /// <summary>
        /// Draws the indicators again, by giving the node its other draw function.
        /// </summary>
        public void Redraw()
        {
            if (_strip.Circular)
            {
                return;
            }

            _flip = !_flip;
            _ = Box.Draw(_flip ? _other : _one);
        }

        // The padding for the size and the orientation (T lines 64 to 90); a circular tab's top and bottom less its border (T lines
        // 191 to 199).
        private (float X, float Y) Padding(FluentSpacing s, float stroke)
        {
            TabSize size = _strip.Size;
            float x = size == TabSize.Small ? s.SpacingHorizontalSNudge : s.SpacingHorizontalMNudge;
            if (_strip.Circular)
            {
                float block = size switch
                {
                    TabSize.Small => s.SpacingVerticalXXS,
                    TabSize.Medium => s.SpacingVerticalSNudge,
                    _ => s.SpacingVerticalS,
                };
                return (x, block - stroke);
            }

            float y = (size, _strip.Vertical) switch
            {
                (TabSize.Small, false) => s.SpacingVerticalSNudge,
                (TabSize.Medium, false) => s.SpacingVerticalM,
                (TabSize.Large, false) => s.SpacingVerticalL,
                (TabSize.Small, true) => s.SpacingVerticalXXS,
                (TabSize.Medium, true) => s.SpacingVerticalSNudge,
                _ => s.SpacingVerticalS,
            };
            return (x, y);
        }

        private void Draw(DrawingContext context, Rect box) => Indicators(context, box);

        private void DrawAgain(DrawingContext context, Rect box) => Indicators(context, box);

        // The gray indicator of a hovered or pressed tab that can be chosen (T lines 344 to 432), then the selected one (T lines 434 to
        // 518), in the tab's box: along the bottom of a horizontal tab, inset at both ends; along the start of a vertical one.
        private void Indicators(DrawingContext context, Rect box)
        {
            if (_theme is not { } theme)
            {
                return;
            }

            PartStates states = Primitive.StatesOf(Box);
            bool disabled = (states & PartStates.Disabled) != 0;
            TabLooks looks = TabLooks.Of(theme, _strip.Appearance, _on);
            (float thickness, float inset) = Indicator(theme);
            var round = new CornerRadii(thickness / 2);
            if (!disabled && (states & (PartStates.Hovered | PartStates.Pressed)) != 0)
            {
                Color pending = (states & PartStates.Pressed) != 0 ? looks.PendingPressed : looks.PendingHovered;
                Fill(context, box, thickness, inset, 0, 1, pending, round);
            }

            if (!_on)
            {
                return;
            }

            Color selected =
                disabled ? looks.IndicatorDisabled
                : _strip.IsActive is { } active ? GroupMark(theme, active.Get())
                : (states & PartStates.Pressed) != 0 ? looks.IndicatorPressed
                : (states & PartStates.Hovered) != 0 ? looks.IndicatorHovered
                : looks.Indicator;
            float scale = _strip.SlideOf(this, out float offset);
            Fill(context, box, thickness, inset, offset, scale, selected, round);
        }

        private void Fill(DrawingContext context, Rect box, float thickness, float inset, float offset, float scale, Color color, CornerRadii round)
        {
            if (_strip.Vertical)
            {
                float length = (box.Height - (2 * inset)) * scale;
                context.FillLine(box.X, box.Y + inset + offset, thickness, length, LineAxis.Width, color, round);
            }
            else
            {
                float length = (box.Width - (2 * inset)) * scale;
                context.FillLine(
                    box.X + inset + offset,
                    box.Y + box.Height - thickness,
                    length,
                    thickness,
                    LineAxis.Height,
                    color,
                    round,
                    fromEnd: true
                );
            }
        }

        // The indicator's thickness and its inset at each end (T lines 470 to 517): strokeWidthThick and spacingHorizontalSNudge for
        // a small horizontal strip, else strokeWidthThicker and spacingHorizontalM; a vertical strip's are strokeWidthThicker and
        // spacingVerticalXS, S, or MNudge.
        private (float Thickness, float Inset) Indicator(FluentTheme theme)
        {
            FluentStrokeWidths widths = theme.Sizes.StrokeWidths;
            FluentSpacing s = theme.Spacing;
            return (_strip.Size, _strip.Vertical) switch
            {
                (TabSize.Small, false) => (widths.StrokeWidthThick, s.SpacingHorizontalSNudge),
                (_, false) => (widths.StrokeWidthThicker, s.SpacingHorizontalM),
                (TabSize.Small, true) => (widths.StrokeWidthThicker, s.SpacingVerticalXS),
                (TabSize.Medium, true) => (widths.StrokeWidthThicker, s.SpacingVerticalS),
                _ => (widths.StrokeWidthThicker, s.SpacingVerticalMNudge),
            };
        }
    }

    /// <summary>
    /// The colors of a tab for its appearance and whether it is selected (T lines 91 to 304 and 344 to 468), made once for each
    /// theme so that a change of the selection or of the theme allocates nothing. In high contrast (forced colors) the selected
    /// indicator is ButtonText and the gray one Highlight (T lines 359 to 382 and 453 to 463); a subtle circular tab's border is
    /// Canvas, Highlight while selected (T lines 213 to 233); a filled circular tab is Highlight with HighlightText while hovered or
    /// pressed, and ButtonText with ButtonFace while selected (T lines 255 to 293). The OS's colors are read from the high-contrast
    /// tokens that hold them, as <see cref="ButtonLooks"/> reads them: Highlight is colorBrandBackgroundHover, HighlightText
    /// colorNeutralForeground1Hover, ButtonFace colorBrandBackground, ButtonText colorNeutralForegroundOnBrand, and Canvas
    /// colorNeutralBackground1.
    /// </summary>
    internal sealed class TabLooks
    {
        private static readonly ConditionalWeakTable<FluentTheme, TabLooks[]> Made = new();

        private TabLooks() { }

        /// <summary>Gets the background.</summary>
        public Paint Background { get; private init; }

        /// <summary>Gets the border's paint of a circular tab.</summary>
        public Paint Border { get; private init; }

        /// <summary>Gets the color of the text.</summary>
        public Color Foreground { get; private init; }

        /// <summary>Gets the hovered look.</summary>
        public PaintStyle Hovered { get; private init; }

        /// <summary>Gets the pressed look.</summary>
        public PaintStyle Pressed { get; private init; }

        /// <summary>Gets the disabled look.</summary>
        public PaintStyle Disabled { get; private init; }

        /// <summary>Gets the focus-visible look.</summary>
        public PaintStyle Focus { get; private init; }

        /// <summary>Gets the selected indicator's color.</summary>
        public Color Indicator { get; private init; }

        /// <summary>Gets the selected indicator's color while hovered.</summary>
        public Color IndicatorHovered { get; private init; }

        /// <summary>Gets the selected indicator's color while pressed.</summary>
        public Color IndicatorPressed { get; private init; }

        /// <summary>Gets the selected indicator's color while disabled.</summary>
        public Color IndicatorDisabled { get; private init; }

        /// <summary>Gets the gray indicator's color while hovered.</summary>
        public Color PendingHovered { get; private init; }

        /// <summary>Gets the gray indicator's color while pressed.</summary>
        public Color PendingPressed { get; private init; }

        /// <summary>
        /// Returns the colors of a tab, made once for each theme.
        /// </summary>
        /// <param name="theme">The theme.</param>
        /// <param name="appearance">The appearance.</param>
        /// <param name="on">Whether the tab is selected.</param>
        /// <returns>The colors.</returns>
        public static TabLooks Of(FluentTheme theme, TabListAppearance appearance, bool on)
        {
            if (!Made.TryGetValue(theme, out TabLooks[]? made))
            {
                made = new TabLooks[8];
                for (int i = 0; i < made.Length; i++)
                {
                    made[i] = Make(theme, (TabListAppearance)(i >> 1), (i & 1) != 0);
                }

                Made.AddOrUpdate(theme, made);
            }

            return made[((int)appearance << 1) | (on ? 1 : 0)];
        }

        private static TabLooks Make(FluentTheme theme, TabListAppearance appearance, bool on)
        {
            FluentColors c = theme.Colors;
            bool hc = theme.Variant == ThemeVariant.HighContrast;
            Color highlight = c.ColorBrandBackgroundHover;
            Color highlightText = c.ColorNeutralForeground1Hover;
            Color buttonFace = c.ColorBrandBackground;
            Color buttonText = c.ColorNeutralForegroundOnBrand;
            Color canvas = c.ColorNeutralBackground1;
            float thick = theme.Sizes.StrokeWidths.StrokeWidthThick;

            // The focus ring of strokeWidthThick in colorStrokeFocus2 (T lines 309 to 326); the circular tabs' has a ring of
            // colorNeutralStrokeOnBrand of strokeWidthThin inside it (T lines 327 to 341; the owner's D2 on Issue #1089). High contrast
            // takes the theme's ring of two colors.
            InnerRing ring =
                hc || appearance is TabListAppearance.Transparent or TabListAppearance.Subtle
                    ? ButtonLooks.FocusRing(theme, thick)
                    : new InnerRing(c.ColorStrokeFocus2, thick, c.ColorNeutralStrokeOnBrand, theme.Sizes.StrokeWidths.StrokeWidthThin);
            var focus = new PaintStyle { InnerRing = ring };
            Color indicator = hc ? buttonText : c.ColorCompoundBrandStroke;
            Color indicatorHovered = hc ? buttonText : c.ColorCompoundBrandStrokeHover;
            Color indicatorPressed = hc ? buttonText : c.ColorCompoundBrandStrokePressed;
            Color disabledText = c.ColorNeutralForegroundDisabled;
            switch (appearance)
            {
                case TabListAppearance.Transparent or TabListAppearance.Subtle:
                {
                    bool subtle = appearance == TabListAppearance.Subtle;
                    return new TabLooks
                    {
                        Background = subtle ? c.ColorSubtleBackground : c.ColorTransparentBackground,
                        Foreground = on ? c.ColorNeutralForeground1 : c.ColorNeutralForeground2,
                        Hovered = new PaintStyle
                        {
                            Background = subtle ? c.ColorSubtleBackgroundHover : c.ColorTransparentBackgroundHover,
                            Foreground = on ? c.ColorNeutralForeground1Hover : c.ColorNeutralForeground2Hover,
                        },
                        Pressed = new PaintStyle
                        {
                            Background = subtle ? c.ColorSubtleBackgroundPressed : c.ColorTransparentBackgroundPressed,
                            Foreground = on ? c.ColorNeutralForeground1Pressed : c.ColorNeutralForeground2Pressed,
                        },
                        Disabled = new PaintStyle { Background = c.ColorTransparentBackground, Foreground = disabledText },
                        Focus = focus,
                        Indicator = indicator,
                        IndicatorHovered = indicatorHovered,
                        IndicatorPressed = indicatorPressed,
                        IndicatorDisabled = disabledText,
                        PendingHovered = c.ColorNeutralStroke1Hover,
                        PendingPressed = c.ColorNeutralStroke1Pressed,
                    };
                }

                case TabListAppearance.SubtleCircular when on:
                {
                    // A selected disabled tab keeps the selected tab's Highlight border in high contrast: the forced-colors rule of
                    // subtleSelected is the only one that sets it there (T lines 231 to 243).
                    Color border = hc ? highlight : c.ColorCompoundBrandStroke;
                    return new TabLooks
                    {
                        Background = c.ColorBrandBackground2,
                        Border = border,
                        Foreground = c.ColorBrandForeground2,
                        Hovered = new PaintStyle
                        {
                            Background = c.ColorBrandBackground2Hover,
                            BorderPaint = c.ColorCompoundBrandStrokeHover,
                            Foreground = c.ColorBrandForeground2Hover,
                        },
                        Pressed = new PaintStyle
                        {
                            Background = c.ColorBrandBackground2Pressed,
                            BorderPaint = c.ColorCompoundBrandStrokePressed,
                            Foreground = c.ColorBrandForeground2Pressed,
                        },
                        Disabled = new PaintStyle
                        {
                            Background = c.ColorNeutralBackgroundDisabled,
                            BorderPaint = hc ? highlight : c.ColorNeutralStrokeDisabled,
                            Foreground = disabledText,
                        },
                        Focus = focus,
                    };
                }

                case TabListAppearance.SubtleCircular:
                {
                    Color border = hc ? canvas : c.ColorTransparentStroke;
                    return new TabLooks
                    {
                        Background = c.ColorSubtleBackground,
                        Border = border,
                        Foreground = c.ColorNeutralForeground2,
                        Hovered = new PaintStyle
                        {
                            Background = c.ColorSubtleBackgroundHover,
                            BorderPaint = c.ColorNeutralStroke1Hover,
                            Foreground = c.ColorNeutralForeground2Hover,
                        },
                        Pressed = new PaintStyle
                        {
                            Background = c.ColorSubtleBackgroundPressed,
                            BorderPaint = c.ColorNeutralStroke1Pressed,
                            Foreground = c.ColorNeutralForeground2Pressed,
                        },
                        Disabled = new PaintStyle
                        {
                            Background = c.ColorSubtleBackground,
                            BorderPaint = border,
                            Foreground = disabledText,
                        },
                        Focus = focus,
                    };
                }

                case TabListAppearance.FilledCircular when on:
                {
                    var hoveredHc = new PaintStyle { Background = highlight, Foreground = highlightText };
                    return new TabLooks
                    {
                        Background = hc ? buttonText : c.ColorBrandBackground,
                        Border = c.ColorTransparentStroke,
                        Foreground = hc ? buttonFace : c.ColorNeutralForegroundOnBrand,
                        Hovered = hc
                            ? hoveredHc
                            : new PaintStyle { Background = c.ColorBrandBackgroundHover, Foreground = c.ColorNeutralForegroundOnBrand },
                        Pressed = hc
                            ? hoveredHc
                            : new PaintStyle { Background = c.ColorBrandBackgroundPressed, Foreground = c.ColorNeutralForegroundOnBrand },
                        Disabled = new PaintStyle
                        {
                            Background = c.ColorNeutralBackgroundDisabled,
                            BorderPaint = c.ColorNeutralStrokeDisabled,
                            Foreground = disabledText,
                        },
                        Focus = focus,
                    };
                }

                default:
                {
                    var hoveredHc = new PaintStyle { Background = highlight, Foreground = highlightText };
                    return new TabLooks
                    {
                        Background = c.ColorNeutralBackground3,
                        Border = c.ColorTransparentStroke,
                        Foreground = c.ColorNeutralForeground2,
                        Hovered = hc
                            ? hoveredHc
                            : new PaintStyle { Background = c.ColorNeutralBackground3Hover, Foreground = c.ColorNeutralForeground2Hover },
                        Pressed = hc
                            ? hoveredHc
                            : new PaintStyle { Background = c.ColorNeutralBackground3Pressed, Foreground = c.ColorNeutralForeground2Pressed },
                        Disabled = new PaintStyle
                        {
                            Background = c.ColorNeutralBackgroundDisabled,
                            BorderPaint = c.ColorTransparentStroke,
                            Foreground = disabledText,
                        },
                        Focus = focus,
                    };
                }
            }
        }
    }
}
