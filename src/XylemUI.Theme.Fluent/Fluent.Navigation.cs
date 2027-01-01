using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent navigation view (design §13.1, "The navigation group", "Theme"; row B5's Q22 and the owner's answers on Issue #1258,
// comments 7947844816 and 7948040131). Fluent v9's react-nav at microsoft/fluentui f9720c35 gives the pane at the left: S is
// react-nav/library/src/components/sharedNavStyles.styles.ts. What Fluent v9 has not, the compact strip and the band at the top, is
// WinUI's at microsoft-ui-xaml 3f2cbed9: N is NavigationView_themeresources.xaml and NC is NavigationView.cpp.
public static partial class Fluent
{
    /// <summary>
    /// Makes a navigation view
    /// (<see cref="Primitive.NavigationView{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Func{T, IReadOnlySignal{IReadOnlyList{T}}}, Func{T, bool}, Signal{TKey?}, Func{NavigationItemLook{T}, Element}, Func{IReadOnlySignal{T}, Element}, NavigationViewOptions{T, TKey}?, StackOptions?)"/>)
    /// with keys of a value type, drawn as Fluent v9's navigation drawer (design §13.1, "The navigation group", "Theme"). An item of
    /// the pane is 40 high, or 28 in the small density, on colorNeutralBackground4 and its hovered and pressed shades, with an icon
    /// of 20 before its label. The selected item, and the closed item over it, has a mark of 4 by 20 in
    /// colorCompoundBrandForeground1 at its start, a strong label, and its filled icon; the mark and the icon fade in over 100 ms
    /// (durationFaster, curveLinear). An item with children has a chevron that turns over 150 ms (durationFast, curveEasyEase). In
    /// the compact strip an item keeps its height and shows its icon alone, and a heading keeps its height and shows nothing. In the
    /// band at the top the mark is a bar of 16 by 3 at the item's bottom, which stretches from the item selected before to the new
    /// one and shrinks there over 600 ms, as WinUI's does, unless the OS asks for less motion. The children in a flyout and the
    /// "More" menu lie on the surface of <see cref="MenuList"/>, in the colors of <see cref="MenuItem(Element, Action, bool)"/>.
    /// In high contrast the selected item is Highlight with HighlightText, with its mark inside it.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the items apart in the whole tree.</typeparam>
    /// <param name="roots">The items of the pane's main list, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="children">The function that gives an item's children; the view calls it once for an item.</param>
    /// <param name="hasChildren">Whether an item has children, read when its look is made.</param>
    /// <param name="selected">The key of the selected item, written both ways; <see langword="null"/> selects none.</param>
    /// <param name="label">Makes the label of an item or of a heading; it is not called for a line.</param>
    /// <param name="content">Makes the content of an item from its item's signal.</param>
    /// <param name="icons">Gives an item's icons, read when its look is made; <see langword="null"/>, or a result of
    /// <see langword="null"/>, for none.</param>
    /// <param name="options">The form, the items' kinds and states, and the pane's state and sizes; the defaults when
    /// <see langword="null"/>. The looks the app sets in it are kept, and <see cref="NavigationViewOptions{T, TKey}.Pane"/> takes the
    /// pane with Fluent's background.</param>
    /// <param name="density">How much room an item has above and below its label.</param>
    /// <param name="stack">The content's settings, its motion and its swipe; the defaults when <see langword="null"/>.</param>
    /// <returns>The view's root, which holds the pane and the content.</returns>
    /// <exception cref="ArgumentNullException">An argument but <paramref name="icons"/>, <paramref name="options"/>, and
    /// <paramref name="stack"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="density"/> is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element NavigationView<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<TKey?> selected,
        Func<NavigationItemLook<T>, Element> label,
        Func<IReadOnlySignal<T>, Element> content,
        Func<T, NavigationIcons?>? icons = null,
        NavigationViewOptions<T, TKey>? options = null,
        NavigationDensity density = NavigationDensity.Medium,
        StackOptions? stack = null
    )
        where TKey : struct
    {
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(hasChildren);
        NavigationDress dress = NavigationDress.Make(density);
        _ = Effect.Create(() => dress.Follow(selected.Get() is not null));
        return Primitive.NavigationView(
            roots,
            key,
            children,
            hasChildren,
            selected,
            look => dress.Item(look, label, icons, hasChildren),
            content,
            dress.Dressed(options),
            stack,
            dress.Parts
        );
    }

    /// <summary>
    /// Makes a navigation view with keys of a reference type, drawn as
    /// <see cref="NavigationView{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Func{T, IReadOnlySignal{IReadOnlyList{T}}}, Func{T, bool}, Signal{TKey?}, Func{NavigationItemLook{T}, Element}, Func{IReadOnlySignal{T}, Element}, Func{T, NavigationIcons?}?, NavigationViewOptions{T, TKey}?, NavigationDensity, StackOptions?)"/>
    /// draws one with keys of a value type.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the items apart in the whole tree.</typeparam>
    /// <param name="roots">The items of the pane's main list, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="children">The function that gives an item's children; the view calls it once for an item.</param>
    /// <param name="hasChildren">Whether an item has children, read when its look is made.</param>
    /// <param name="selected">The key of the selected item, written both ways; <see langword="null"/> selects none.</param>
    /// <param name="label">Makes the label of an item or of a heading; it is not called for a line.</param>
    /// <param name="content">Makes the content of an item from its item's signal.</param>
    /// <param name="icons">Gives an item's icons, read when its look is made; <see langword="null"/>, or a result of
    /// <see langword="null"/>, for none.</param>
    /// <param name="options">The form, the items' kinds and states, and the pane's state and sizes; the defaults when
    /// <see langword="null"/>. The looks the app sets in it are kept, and <see cref="NavigationViewOptions{T, TKey}.Pane"/> takes the
    /// pane with Fluent's background.</param>
    /// <param name="density">How much room an item has above and below its label.</param>
    /// <param name="stack">The content's settings, its motion and its swipe; the defaults when <see langword="null"/>.</param>
    /// <returns>The view's root, which holds the pane and the content.</returns>
    /// <exception cref="ArgumentNullException">An argument but <paramref name="icons"/>, <paramref name="options"/>, and
    /// <paramref name="stack"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="density"/> is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element NavigationView<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<TKey?> selected,
        Func<NavigationItemLook<T>, Element> label,
        Func<IReadOnlySignal<T>, Element> content,
        Func<T, NavigationIcons?>? icons = null,
        NavigationViewOptions<T, TKey>? options = null,
        NavigationDensity density = NavigationDensity.Medium,
        StackOptions? stack = null
    )
        where TKey : class
    {
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(hasChildren);
        NavigationDress dress = NavigationDress.Make(density);
        _ = Effect.Create(() => dress.Follow(selected.Get() is not null));
        return Primitive.NavigationView(
            roots,
            key,
            children,
            hasChildren,
            selected,
            look => dress.Item(look, label, icons, hasChildren),
            content,
            dress.Dressed(options),
            stack,
            dress.Parts
        );
    }

    /// <summary>
    /// The look of one navigation view: its density, the fade of the mark shown last, and the slide of the band's bar from the item
    /// selected before (the owner's answer to question 2, Issue #1258, comment 7947844816; NC lines 2410 to 2460).
    /// </summary>
    internal sealed class NavigationDress
    {
        // The box of the pane's button and of the "More" button, an icon's box in the strip of 48 (N lines 205 to 268).
        private const float ButtonBox = 40;
        private const float IconSize = 20;
        private const float BandHeight = 48;

        // An item of the band: 2 from the band's edges and 4 at its sides (N lines 723 to 740), which leaves 44 of the band's 48.
        private const float BandItemHeight = 44;

        // Fluent's step from an item's start to its child's, 46 less MNudge (react-nav's NavSubItem styles lines 21 to 30), which
        // each further level takes too (the owner's answer to question 12, Issue #1258, comment 7948040131).
        private const float Indent = 36;

        // WinUI's 600 ms, of which the first third stretches the bar (NC lines 2410 to 2460).
        private const float Stretch = 1 / 3f;
        private static readonly TimeSpan SlideDuration = TimeSpan.FromMilliseconds(600);

        private readonly IReadOnlySignal<FluentTheme> _theme;
        private readonly bool _small;
        private readonly Animation _fade = Animation.Create(FluentMotion.DurationFaster, FluentMotion.CurveLinear, 1);
        private readonly Animation _slide = Animation.Create(SlideDuration, FluentMotion.CurveLinear, 1);

        // The band's bar: the mark of the item selected, the mark it leaves, where its two ends left from, and how far the middle of
        // the item it leaves lies from the middle of the new one; each along the band, from the middle of the new item.
        private NavigationMark? _shown;
        private NavigationMark? _left;
        private float _fromStart;
        private float _fromEnd;
        private float _between;

        private NavigationDress(IReadOnlySignal<FluentTheme> theme, bool small)
        {
            (_theme, _small) = (theme, small);
            Parts = new NavigationViewDress(DressButton, DressButton);

            // A frame of the slide writes the transforms and the opacity of the two bars, and lays nothing out.
            _ = Effect.Create(() =>
            {
                float at = _slide.Value.Get();
                _shown?.Paint();
                NavigationMark? left = _left;
                if (at >= 1)
                {
                    _left = null;
                }

                left?.Paint();
            });
        }

        /// <summary>
        /// Gets what is laid on the nodes the view makes itself: the button of the pane and the "More" button.
        /// </summary>
        public NavigationViewDress Parts { get; }

        /// <summary>
        /// Gets the fade of the mark shown last, from 0 to 1.
        /// </summary>
        public Animation Fade => _fade;

        /// <summary>
        /// Gets the number of the last fade: the marks that hold it take <see cref="Fade"/>, and the others show at once.
        /// </summary>
        public int Fades { get; private set; }

        /// <summary>
        /// Makes the look of a view, after checking its density.
        /// </summary>
        /// <param name="density">The density.</param>
        /// <returns>The look.</returns>
        /// <exception cref="ArgumentOutOfRangeException">The density is not a value of its enum.</exception>
        /// <exception cref="InvalidOperationException">No theme is provided here; or there is no current scope.</exception>
        public static NavigationDress Make(NavigationDensity density) =>
            density <= NavigationDensity.Small
                ? new NavigationDress(FluentTheme.UseForControl(), density == NavigationDensity.Small)
                : throw new ArgumentOutOfRangeException(nameof(density), density, "The density is not a value of NavigationDensity.");

        /// <summary>
        /// Returns the view's options with Fluent's looks in the places the app left empty, and Fluent's background under the pane.
        /// </summary>
        /// <typeparam name="T">The type of an item.</typeparam>
        /// <typeparam name="TKey">The type of an item's key.</typeparam>
        /// <param name="options">The app's options.</param>
        /// <returns>The options the primitive takes.</returns>
        public NavigationViewOptions<T, TKey> Dressed<T, TKey>(NavigationViewOptions<T, TKey>? options)
            where TKey : notnull
        {
            NavigationViewOptions<T, TKey> given = options ?? new NavigationViewOptions<T, TKey>();
            IReadOnlySignal<FluentTheme> theme = _theme;
            return given with
            {
                PaneToggleIcon = given.PaneToggleIcon ?? (static () => Primitive.Icon(FluentIcons.Navigation20Regular, IconSize)),
                MoreIcon = given.MoreIcon ?? (static () => Primitive.Icon(FluentIcons.MoreHorizontal20Regular, IconSize)),
                FlyoutPanel = given.FlyoutPanel ?? (content => MenuSurface(theme, content, maxWidth: 300)),
                ScrollBars = given.ScrollBars ?? ScrollBarOptions(),
                FooterSeparator = given.FooterSeparator ?? (() => FooterLine(theme)),
                Splitter = given.Splitter ?? (look => SplitterLine(theme, look)),
                Pane = (mode, content) =>
                {
                    if (given.Mode == NavigationViewMode.Top)
                    {
                        _ = content.MinHeight(BandHeight).AlignItems(AlignItems.Center);
                    }

                    _ = Effect.Create(() =>
                    {
                        FluentColors c = theme.Get().Colors;
                        _ = content.Background(c.ColorNeutralBackground4).Foreground(c.ColorNeutralForeground1);
                    });
                    return given.Pane?.Invoke(mode, content) ?? content;
                },
            };
        }

        /// <summary>
        /// Makes the look of an item, a heading, or a line.
        /// </summary>
        /// <typeparam name="T">The type of an item.</typeparam>
        /// <param name="look">What the view tells of the item.</param>
        /// <param name="label">Makes the label.</param>
        /// <param name="icons">Gives the icons.</param>
        /// <param name="hasChildren">Whether an item has children.</param>
        /// <returns>The item's node.</returns>
        public Element Item<T>(
            NavigationItemLook<T> look,
            Func<NavigationItemLook<T>, Element> label,
            Func<T, NavigationIcons?>? icons,
            Func<T, bool> hasChildren
        ) =>
            look.Kind switch
            {
                NavigationItemKind.Header => Header(look.Placement, label(look)),
                NavigationItemKind.Separator => Line(look.Placement),
                _ => Choice(look, label(look), icons, hasChildren),
            };

        /// <summary>
        /// Learns whether an item is selected: with none, the next mark of the band leaves no item, and shows at rest.
        /// </summary>
        /// <param name="any">Whether an item is selected.</param>
        public void Follow(bool any)
        {
            if (!any)
            {
                _shown = null;
                _slide.Set(1);
            }
        }

        /// <summary>
        /// Learns that a mark of the pane shows now: it fades in, with the other marks that show in the same change.
        /// </summary>
        /// <returns>The number of the fade the mark takes.</returns>
        public int StartFade()
        {
            if (Fades == 0 || !_fade.IsAnimating || Primitive.Read(_fade.Value) > 0)
            {
                Fades++;
                _fade.Set(0);
                _fade.Forward();
            }

            return Fades;
        }

        /// <summary>
        /// Learns that a mark of the band shows now: its bar leaves the item selected before when both are laid out, from the place it
        /// is at when it is still sliding there, and rests at once otherwise.
        /// </summary>
        /// <param name="mark">The mark.</param>
        /// <param name="first">Whether the mark's item was made selected.</param>
        public void StartSlide(NavigationMark mark, bool first)
        {
            NavigationMark? before = _shown;
            if (before == mark)
            {
                return;
            }

            if (
                !first
                && before is not null
                && Primitive.TryBoxInWindow(before.Box, out Rect old)
                && Primitive.TryBoxInWindow(mark.Box, out Rect now)
            )
            {
                // The ends of the bar now, from the middle of the item it is on or slides to.
                (float start, float end) = EndsAt(Primitive.Read(_slide.Value));
                _between = old.X + (old.Width / 2) - (now.X + (now.Width / 2));
                (_fromStart, _fromEnd) = (_between + start, _between + end);
                (_left, NavigationMark? dropped) = (before, _left);
                _shown = mark;
                _slide.Set(0);
                _slide.Forward();
                dropped?.Paint();
                return;
            }

            (_left, NavigationMark? left) = (null, _left);
            _shown = mark;
            _slide.Set(1);
            left?.Paint();
        }

        /// <summary>
        /// Forgets a mark whose item goes.
        /// </summary>
        /// <param name="mark">The mark.</param>
        public void Drop(NavigationMark mark)
        {
            _shown = _shown == mark ? null : _shown;
            _left = _left == mark ? null : _left;
        }

        /// <summary>
        /// Gets where the band's bar is in a mark's item now.
        /// </summary>
        /// <param name="mark">The mark.</param>
        /// <param name="on">Whether the mark's item is selected.</param>
        /// <param name="offset">The distance of the bar's middle from its rest, along the band.</param>
        /// <param name="scale">The scale of the bar's length, 1 at rest.</param>
        /// <returns>The bar's opacity: 1 on the item selected; on the item left, 1 while the bar stretches and then to 0; 0 on the
        /// others.</returns>
        public float BarOf(NavigationMark mark, bool on, out float offset, out float scale)
        {
            (offset, scale) = (0, 1);
            if (mark != _shown && mark != _left)
            {
                return on ? 1 : 0;
            }

            float at = Primitive.Read(_slide.Value);
            if (at >= 1)
            {
                return mark == _shown && on ? 1 : 0;
            }

            (float start, float end) = EndsAt(at);
            offset = (start + end) / 2;
            scale = (end - start) / NavigationMark.BarLength;
            if (mark == _shown)
            {
                return on ? 1 : 0;
            }

            offset -= _between;
            return at <= Stretch ? 1 : 1 - FluentMotion.CurveDecelerateMax.Transform((at - Stretch) / (1 - Stretch));
        }

        // The two ends of the bar at a part of the slide, from the middle of the new item (NC lines 2410 to 2460): in the first
        // third the end ahead goes to the new item along (0.9, 0.1, 1, 0.2) while the one behind stays, and then the one behind
        // follows along (0.1, 0.9, 0.2, 1). They are Fluent 2's curveAccelerateMax and curveDecelerateMax.
        private (float Start, float End) EndsAt(float at)
        {
            const float Half = NavigationMark.BarLength / 2;
            if (at >= 1)
            {
                return (-Half, Half);
            }

            float ahead = at < Stretch ? FluentMotion.CurveAccelerateMax.Transform(at / Stretch) : 1;
            float behind = at < Stretch ? 0 : FluentMotion.CurveDecelerateMax.Transform((at - Stretch) / (1 - Stretch));
            bool forward = _fromStart + _fromEnd < 0;
            (float s, float e) = forward ? (behind, ahead) : (ahead, behind);
            return (_fromStart + ((-Half - _fromStart) * s), _fromEnd + ((Half - _fromEnd) * e));
        }

        // An item that can be chosen: the icon and the label, the chevron after them, and the mark over them.
        private Element Choice<T>(NavigationItemLook<T> look, Element label, Func<T, NavigationIcons?>? icons, Func<T, bool> hasChildren)
        {
            T item = Primitive.Read(look.Item);
            Element regular = default;
            Element filled = default;
            Element text = Elements.Box(label).MinWidth(0).Overflow(Overflow.Clip, Overflow.Clip);
            Element body;
            if (icons?.Invoke(item) is { } pair)
            {
                regular = Primitive.Icon(pair.Regular, IconSize);
                filled = Primitive.Icon(pair.Filled, IconSize).Absolute(left: 0, top: 0);
                body = Elements.Row(Elements.Row(regular, filled).Width(IconSize).MinWidth(IconSize).Height(IconSize), text);
            }
            else
            {
                body = Elements.Row(text);
            }

            _ = body.AlignItems(AlignItems.Center).MinWidth(0);
            Element bar = Elements.Box();
            Element holder = Elements.Row(bar).HitTestVisible(false);
            Element chevronBox = default;
            Element box;
            if (hasChildren(item))
            {
                // The chevron of the pane points to the end and turns down; the band's points down, where its flyout opens, and turns up.
                bool band = Primitive.Read(look.Placement) == NavigationItemPlacement.TopBand;
                Element chevron = band
                    ? Primitive.Icon(FluentIcons.ChevronDown12Regular, 12)
                    : Primitive.Icon(FluentIcons.ChevronRight20Regular, IconSize);
                Turn(chevron, look.IsExpanded, band ? MathF.PI : MathF.PI / 2);
                chevronBox = Elements
                    .Row(chevron)
                    .AlignItems(AlignItems.Center)
                    .JustifyContent(JustifyContent.Center)
                    .Overflow(Overflow.Clip, Overflow.Clip)
                    .HitTestVisible(false);
                box = Elements.Row(body, chevronBox, holder);
            }
            else
            {
                box = Elements.Row(body, holder);
            }

            _ = box.AlignItems(AlignItems.Center).JustifyContent(JustifyContent.SpaceBetween);
            var mark = new NavigationMark(this, box, holder, bar, filled);
            Scope.OnCleanup(() => Drop(mark));
            IReadOnlySignal<FluentTheme> theme = _theme;
            IReadOnlySignal<NavigationItemPlacement> placement = look.Placement;
            (IReadOnlySignal<bool> selected, IReadOnlySignal<bool> childSelected) = (look.IsSelected, look.IsChildSelected);
            int level = look.Level;
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                NavigationItemPlacement at = placement.Get();
                Lay(t, at, level, box, body, text, chevronBox, hasIcon: !filled.IsNone);
                mark.Lay(t, at);
            });
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                NavigationItemPlacement at = placement.Get();
                bool on = selected.Get() || childSelected.Get();
                Dress(t, at, on, box, text, regular, filled);
                mark.Show(on, at == NavigationItemPlacement.TopBand);
            });

            // An item with a mark alone reads the fade, so that a frame of the fade writes no other item.
            _ = Effect.Create(() =>
            {
                if (selected.Get() || childSelected.Get())
                {
                    _ = _fade.Value.Get();
                    mark.Paint();
                }
            });
            return box;
        }

        // The chevron's turn over durationFast along curveEasyEase (react-nav's useNavCategoryItem.tsx lines 19 to 20).
        private static void Turn(Element chevron, IReadOnlySignal<bool> isExpanded, float angle)
        {
            Animation turn = Animation.Create(FluentMotion.DurationFast, FluentMotion.CurveEasyEase, Primitive.Read(isExpanded) ? 1 : 0);
            _ = Effect.Create(() =>
            {
                if (isExpanded.Get())
                {
                    turn.Forward();
                }
                else
                {
                    turn.Reverse();
                }
            });
            _ = Effect.Create(() => chevron.Transform(Matrix3x2.CreateRotation(turn.Value.Get() * angle)));
        }

        // The sizes of an item where it lies (S lines 33 to 57 and 69 to 71): the pane's body leaves MNudge before its items, XS after
        // them, and XXS between them (react-nav's NavDrawerBody styles lines 17 to 22).
        private void Lay(
            FluentTheme t,
            NavigationItemPlacement at,
            int level,
            Element box,
            Element body,
            Element text,
            Element chevronBox,
            bool hasIcon
        )
        {
            FluentSpacing s = t.Spacing;
            FluentTextStyle style = t.Typography.Body1;
            float block = _small ? s.SpacingVerticalXS : s.SpacingVerticalMNudge;
            float start = s.SpacingHorizontalMNudge;
            bool strip = at == NavigationItemPlacement.CompactPane;
            bool band = at == NavigationItemPlacement.TopBand;
            _ = box.CornerRadius(t.Radii.BorderRadiusMedium).FontSize(style.FontSize).LineHeight(style.LineHeight);
            _ = body.Gap(band ? s.SpacingHorizontalS : s.SpacingHorizontalL);

            // The strip has no room for the label, which stays for assistive technology: one line of no width.
            _ = text.MaxHeight(strip ? style.LineHeight : float.MaxValue);
            switch (at)
            {
                case NavigationItemPlacement.OpenPane:
                    _ = box.Margin(start, 0, s.SpacingHorizontalXS, s.SpacingVerticalXXS)
                        .Padding(start + (Indent * (level - 1)), block, s.SpacingHorizontalS, block);
                    break;
                case NavigationItemPlacement.CompactPane:
                    _ = box.Margin(s.SpacingHorizontalXS, 0, s.SpacingHorizontalXS, s.SpacingVerticalXXS).Padding(start, block);
                    break;
                case NavigationItemPlacement.TopBand:
                    // N lines 723 to 740: 12 before the icon or the label and after the label.
                    _ = box.Margin(4, 2).Height(BandItemHeight).Padding(12, 0, chevronBox.IsNone ? 12 : 0, 0);
                    break;
                default:
                    // The first level of a flyout is the second of the view.
                    int depth = level - (at == NavigationItemPlacement.Flyout ? 2 : 1);
                    _ = box.Margin(0, 1).Padding(start + (Indent * depth), block, s.SpacingHorizontalS, block);
                    break;
            }

            if (chevronBox.IsNone)
            {
                return;
            }

            // The band's chevron lies in a column of 40 that starts 16 inside the label's margin of 12, or 12 with no icon (N lines
            // 893 to 894 and the margins of 723 to 740).
            float width =
                strip ? 0
                : band ? ButtonBox
                : IconSize;
            _ = chevronBox.Width(width).MinWidth(width).Height(IconSize).Margin(band && hasIcon ? -4 : 0, 0, 0, 0);
        }

        // The colors and the text of an item (S lines 9 to 26, 33 to 65, 79 to 80, and 118 to 161).
        private static void Dress(FluentTheme t, NavigationItemPlacement at, bool on, Element box, Element text, Element regular, Element filled)
        {
            NavigationLooks looks = NavigationLooks.Of(t, IsMenu(at), on);
            _ = box.Background(looks.Background)
                .Foreground(looks.Foreground)
                .Hovered(looks.Hovered)
                .Pressed(looks.Pressed)
                .Disabled(looks.Disabled)
                .FocusVisible(looks.Focus);

            // The band keeps the label's weight, so that a change of the selection moves no item beside it.
            bool strong = on && at != NavigationItemPlacement.TopBand;
            _ = text.FontWeight(strong ? t.Typography.Body1Strong.Weight : t.Typography.Body1.Weight);
            if (!filled.IsNone)
            {
                _ = regular.Opacity(on ? 0 : 1);
                _ = filled.Foreground(looks.SelectedIcon).Disabled(looks.DisabledIcon);
            }
        }

        private static bool IsMenu(NavigationItemPlacement at) => at is NavigationItemPlacement.Flyout or NavigationItemPlacement.MoreMenu;

        // A heading: caption1Strong, 10 from the start of the pane's body and 8 above and below (react-nav's NavSectionHeader styles
        // lines 16 to 19); in the band 12 at each side (the design's table). In the strip its text is hidden and its height stays,
        // so that no item moves when the pane opens and closes (the owner's answer to question 11, Issue #1258, comment 7948040131;
        // WinUI takes the height away, NavigationView.xaml lines 548 to 552).
        private Element Header(IReadOnlySignal<NavigationItemPlacement> placement, Element label)
        {
            Element text = Elements.Box(label).Overflow(Overflow.Clip, Overflow.Clip);
            Element box = Elements.Row(text).AlignItems(AlignItems.Center);
            IReadOnlySignal<FluentTheme> theme = _theme;
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                FluentSpacing s = t.Spacing;
                FluentTextStyle style = t.Typography.Caption1Strong;
                NavigationItemPlacement at = placement.Get();
                bool strip = at == NavigationItemPlacement.CompactPane;
                _ = box.Foreground(t.Colors.ColorNeutralForeground1).FontWeight(style.Weight).FontSize(style.FontSize).LineHeight(style.LineHeight);
                _ = text.MaxHeight(strip ? style.LineHeight : float.MaxValue).Opacity(strip ? 0 : 1);
                float block = s.SpacingVerticalS;
                _ = at switch
                {
                    NavigationItemPlacement.TopBand => box.Padding(12, 0),
                    NavigationItemPlacement.OpenPane or NavigationItemPlacement.CompactPane => box.Padding(
                        s.SpacingHorizontalMNudge * 2,
                        block,
                        s.SpacingHorizontalXS,
                        block + s.SpacingVerticalXXS
                    ),
                    _ => box.Padding(s.SpacingHorizontalMNudge, block, s.SpacingHorizontalS, block),
                };
            });
            return box;
        }

        // The line between the pane's two lists while they do not fit: the look of the divider among the items, over the pane's width.
        private static Element FooterLine(IReadOnlySignal<FluentTheme> theme)
        {
            Element line = Elements.Box().PixelThickness(LineAxis.Height);
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                _ = line.Height(t.Sizes.StrokeWidths.StrokeWidthThin).Background(DividerLine(t.Colors, DividerAppearance.Default));
            });
            return line;
        }

        // A line of strokeWidthThin in colorNeutralStroke2, 4 from what is above and below it (react-nav's NavDivider styles lines 14
        // to 17); in the band 24 high, with 3 before it and 4 after it (the design's table).
        private Element Line(IReadOnlySignal<NavigationItemPlacement> placement)
        {
            Element line = Elements.Box();
            Element box = Elements.Box(line);
            IReadOnlySignal<FluentTheme> theme = _theme;
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                FluentSpacing s = t.Spacing;
                float stroke = t.Sizes.StrokeWidths.StrokeWidthThin;
                float gap = s.SpacingVerticalXS;
                _ = line.Background(DividerLine(t.Colors, DividerAppearance.Default));
                switch (placement.Get())
                {
                    case NavigationItemPlacement.TopBand:
                        _ = line.Width(stroke).Height(24).PixelThickness(LineAxis.Width);
                        _ = box.Padding(3, (BandHeight - 24) / 2, 4, (BandHeight - 24) / 2);
                        break;
                    case NavigationItemPlacement.OpenPane:
                        _ = line.Height(stroke).PixelThickness(LineAxis.Height);
                        _ = box.Padding(s.SpacingHorizontalMNudge, gap, s.SpacingHorizontalXS, gap + s.SpacingVerticalXXS);
                        break;
                    case NavigationItemPlacement.CompactPane:
                        _ = line.Height(stroke).PixelThickness(LineAxis.Height);
                        _ = box.Padding(gap, gap, gap, gap + s.SpacingVerticalXXS);
                        break;
                    default:
                        _ = line.Height(stroke).PixelThickness(LineAxis.Height);
                        _ = box.Padding(0, gap);
                        break;
                }
            });
            return box;
        }

        // The pane's button and the "More" button: an icon in the middle of 40 by 40 on the items' grounds, with no border
        // (react-nav's Hamburger styles lines 19 to 27), 4 from what is around it.
        private void DressButton(Element button, Element icon)
        {
            _ = button.Width(ButtonBox).MinWidth(ButtonBox).Height(ButtonBox).MinHeight(ButtonBox).Padding((ButtonBox - IconSize) / 2);
            _ = icon.HitTestVisible(false);
            IReadOnlySignal<FluentTheme> theme = _theme;
            _ = Effect.Create(() =>
            {
                FluentTheme t = theme.Get();
                NavigationLooks looks = NavigationLooks.Of(t, menu: false, on: false);
                _ = button
                    .Margin(t.Spacing.SpacingHorizontalXS)
                    .CornerRadius(t.Radii.BorderRadiusMedium)
                    .Background(looks.Background)
                    .Foreground(looks.Foreground)
                    .Hovered(looks.Hovered)
                    .Pressed(looks.Pressed)
                    .Disabled(looks.Disabled)
                    .FocusVisible(looks.Focus);
            });
        }
    }

    /// <summary>
    /// The mark of one item of a navigation view that is selected, or holds the selected item while closed: a bar of 4 by 20 at the
    /// item's start in a pane (S lines 12 to 13 and 87 to 107), and one of 16 by 3 at its bottom in the band (N lines 903 to 905).
    /// </summary>
    /// <param name="dress">The view's look.</param>
    /// <param name="box">The item's node.</param>
    /// <param name="holder">The row that holds the bar over the item.</param>
    /// <param name="bar">The bar.</param>
    /// <param name="filled">The selected item's icon, which fades in with the bar; no node for an item with no icon.</param>
    internal sealed class NavigationMark(NavigationDress dress, Element box, Element holder, Element bar, Element filled)
    {
        /// <summary>
        /// The length of the band's bar.
        /// </summary>
        public const float BarLength = 16;

        private bool _on;
        private bool _band;
        private bool _made;
        private int _fade;

        /// <summary>
        /// Gets the item's node.
        /// </summary>
        public Element Box => box;

        /// <summary>
        /// Lays the bar out and colors it.
        /// </summary>
        /// <param name="t">The theme.</param>
        /// <param name="at">Where the item lies.</param>
        public void Lay(FluentTheme t, NavigationItemPlacement at)
        {
            bool hc = t.Variant == ThemeVariant.HighContrast;
            Color color = hc ? t.Colors.ColorNeutralForeground1Hover : t.Colors.ColorCompoundBrandForeground1;

            // A disabled selected item has no Highlight under it in high contrast, where HighlightText may not be seen: its mark is
            // GrayText (the owner's decision, Issue #1258, comment 7957332174; WinUI keeps HighlightText,
            // NavigationView_themeresources.xaml lines 152 and 180).
            _ = bar.Background(color).Disabled(new PaintStyle { Background = hc ? t.Colors.ColorNeutralForegroundDisabled : color });
            if (at == NavigationItemPlacement.TopBand)
            {
                _ = holder.Absolute(left: 0, right: 0, bottom: 4).JustifyContent(JustifyContent.Center);
                _ = bar.Width(BarLength).Height(3).PixelThickness(LineAxis.Height).CornerRadius(2);
                return;
            }

            // Fluent's bar lies 16 before the item's content, which is 6 out of the item's ground, over the pane. The strip and the
            // menus have no room there. In high contrast it lies on the ground, whose Highlight it needs (the owner's answer to
            // question 10, Issue #1258, comment 7948040131).
            float start = at == NavigationItemPlacement.OpenPane && !hc ? t.Spacing.SpacingHorizontalMNudge - 16 : 0;
            _ = holder.Absolute(left: start, top: 0, bottom: 0).AlignItems(AlignItems.Center);
            _ = bar.Width(4).Height(20).PixelThickness(LineAxis.None).CornerRadius(t.Radii.BorderRadiusCircular);
        }

        /// <summary>
        /// Shows or hides the mark: one that shows after its item was made fades in, or slides in the band.
        /// </summary>
        /// <param name="on">Whether the mark shows.</param>
        /// <param name="band">Whether the item lies in the band.</param>
        public void Show(bool on, bool band)
        {
            bool first = !_made;
            bool shows = on && !_on;
            (_on, _band, _made) = (on, band, true);
            if (shows && band)
            {
                dress.StartSlide(this, first);
            }

            if (shows && !first)
            {
                _fade = dress.StartFade();
            }

            Paint();
        }

        /// <summary>
        /// Writes the bar's opacity and transform and the filled icon's opacity.
        /// </summary>
        public void Paint()
        {
            float fade =
                !_on ? 0
                : _fade == 0 || _fade != dress.Fades ? 1
                : Primitive.Read(dress.Fade.Value);
            if (!filled.IsNone)
            {
                _ = filled.Opacity(fade);
            }

            if (!_band)
            {
                _ = bar.Opacity(fade).Transform(Matrix3x2.Identity);
                return;
            }

            float opacity = dress.BarOf(this, _on, out float offset, out float scale);
            _ = bar.Opacity(opacity).Transform(Matrix3x2.CreateScale(scale, 1) * Matrix3x2.CreateTranslation(offset, 0));
        }
    }

    /// <summary>
    /// The colors of a navigation view's item, made once for each theme so that a change of the selection or of the theme allocates
    /// nothing (S lines 9 to 26, 33 to 65, and 118 to 161): colorNeutralForeground2 on colorNeutralBackground4 and its hovered and
    /// pressed shades, or on colorNeutralBackground1 and its shades in a menu (the owner's answer to question 9, Issue #1258,
    /// comment 7948040131). In high contrast a selected item is Highlight with HighlightText (the owner's answer to question 7,
    /// comment 7947844816), and so is one hovered or pressed (the owner's decision, comment 7957332174; WinUI's
    /// NavigationView_themeresources.xaml lines 142 to 143): Highlight is colorBrandBackgroundHover and HighlightText
    /// colorNeutralForeground1Hover, as <see cref="ButtonLooks"/> reads them.
    /// </summary>
    internal sealed class NavigationLooks
    {
        private static readonly ConditionalWeakTable<FluentTheme, NavigationLooks[]> Made = new();

        private NavigationLooks(FluentTheme theme, bool menu, bool on)
        {
            FluentColors c = theme.Colors;
            bool hc = theme.Variant == ThemeVariant.HighContrast;
            Paint ground = menu ? c.ColorNeutralBackground1 : c.ColorNeutralBackground4;
            var highlight = new PaintStyle { Background = c.ColorBrandBackgroundHover, Foreground = c.ColorNeutralForeground1Hover };
            Background = hc && on ? c.ColorBrandBackgroundHover : ground;
            Foreground = hc && on ? c.ColorNeutralForeground1Hover : c.ColorNeutralForeground2;
            Hovered = hc ? highlight : new PaintStyle { Background = menu ? c.ColorNeutralBackground1Hover : c.ColorNeutralBackground4Hover };
            Pressed = hc ? highlight : new PaintStyle { Background = menu ? c.ColorNeutralBackground1Pressed : c.ColorNeutralBackground4Pressed };
            Disabled = new PaintStyle { Background = ground, Foreground = c.ColorNeutralForegroundDisabled };
            Focus = new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) };
            SelectedIcon = c.ColorNeutralForeground2BrandSelected;
            DisabledIcon = new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled };
        }

        /// <summary>Gets the background.</summary>
        public Paint Background { get; }

        /// <summary>Gets the color of the label and the icon.</summary>
        public Color Foreground { get; }

        /// <summary>Gets the hovered look.</summary>
        public PaintStyle Hovered { get; }

        /// <summary>Gets the pressed look.</summary>
        public PaintStyle Pressed { get; }

        /// <summary>Gets the disabled look.</summary>
        public PaintStyle Disabled { get; }

        /// <summary>Gets the focus-visible look.</summary>
        public PaintStyle Focus { get; }

        /// <summary>Gets the color of the selected item's icon.</summary>
        public Color SelectedIcon { get; }

        /// <summary>Gets the look of the selected item's icon while disabled.</summary>
        public PaintStyle DisabledIcon { get; }

        /// <summary>
        /// Returns the colors of an item, made once for each theme.
        /// </summary>
        /// <param name="theme">The theme.</param>
        /// <param name="menu">Whether the item lies in a flyout or in the "More" menu.</param>
        /// <param name="on">Whether the item has the mark.</param>
        /// <returns>The colors.</returns>
        public static NavigationLooks Of(FluentTheme theme, bool menu, bool on)
        {
            if (!Made.TryGetValue(theme, out NavigationLooks[]? made))
            {
                made = [new(theme, false, false), new(theme, false, true), new(theme, true, false), new(theme, true, true)];
                Made.AddOrUpdate(theme, made);
            }

            return made[(menu ? 2 : 0) | (on ? 1 : 0)];
        }
    }
}
