using XylemUI.Primitives;
using XylemUI.RecordTextSwitches.ThemeFluent;
using static XylemUI.Elements;

namespace XylemUI.Theme.Fluent;

// The Fluent document tabs.
public static partial class Fluent
{
    /// <summary>
    /// Makes a strip of document tabs (<see cref="Primitive.TabStrip{T, TKey}"/>) drawn as WinUI's <c>TabView</c> with Fluent 2's
    /// colors (design §13.1, "テーマ", questions 1 and 10): tabs at least 32 high under a room of 8, their top corners rounded by
    /// 8, a line of 1 between them, and a line along the strip's bottom that the selected tab breaks, joining what lies below with
    /// two outward curves. The tabs' text is 12, SemiBold on the selected tab. When the options give no close button or scroll
    /// buttons, the theme gives them: <see cref="FluentIcons.Dismiss12Regular"/> at 12 in a button of 32 by 24, and
    /// <see cref="FluentIcons.CaretLeft16Filled"/> and <see cref="FluentIcons.CaretRight16Filled"/> at 16 in buttons of 32 by 24. A
    /// tab has a close button only with <see cref="TabStripOptions{T}.IsClosable"/> and <see cref="TabStripOptions{T}.CloseRequested"/>.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the tabs apart.</typeparam>
    /// <param name="items">The items, one tab for each, in their order.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selected">The key of the selected tab, written both ways.</param>
    /// <param name="label">Makes the content of a tab, its text and its icon: a node of the current tree with no parent.</param>
    /// <param name="options">Which tabs can be chosen and closed, what lies around the tabs, and the close and scroll buttons; the
    /// defaults when <see langword="null"/>. The strip runs horizontally.</param>
    /// <param name="widthMode">How wide the tabs are.</param>
    /// <returns>The strip.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="widthMode"/> is not one of <see cref="TabWidthMode"/>, or the
    /// options run vertically.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DocumentTabStrip<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> selected,
        Func<TabLook<T>, Element> label,
        TabStripOptions<T>? options = null,
        TabWidthMode widthMode = TabWidthMode.Equal
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(label);
        var dress = new DocumentTabDress<T, TKey>(items, key, selected, label, options, widthMode);
        return DocumentTabDress<T, TKey>.Clip(Primitive.TabStrip(items, key, selected, dress.Tab, dress.Options));
    }

    /// <summary>
    /// Makes a set of document tabs (<see cref="Primitive.Tabs{T, TKey}"/>): a strip drawn as
    /// <see cref="DocumentTabStrip{T, TKey}"/> over the content of the selected tab, which the selected tab joins.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the tabs apart.</typeparam>
    /// <param name="items">The items, one tab and one content for each, in their order.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selected">The key of the selected tab, written both ways.</param>
    /// <param name="label">Makes the content of a tab, its text and its icon: a node of the current tree with no parent.</param>
    /// <param name="content">Makes the content of a tab from its item's signal: a node of the current tree with no parent.</param>
    /// <param name="strip">The strip's settings, as <see cref="DocumentTabStrip{T, TKey}"/> takes them; the defaults when
    /// <see langword="null"/>.</param>
    /// <param name="stack">The content's settings; the defaults when <see langword="null"/>.</param>
    /// <param name="widthMode">How wide the tabs are.</param>
    /// <returns>The set's root, which holds the strip and the content.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="strip"/> and <paramref name="stack"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="widthMode"/> is not one of <see cref="TabWidthMode"/>, or the
    /// strip's options run vertically.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DocumentTabs<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> selected,
        Func<TabLook<T>, Element> label,
        Func<IReadOnlySignal<T>, Element> content,
        TabStripOptions<T>? strip = null,
        StackOptions? stack = null,
        TabWidthMode widthMode = TabWidthMode.Equal
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(content);
        var dress = new DocumentTabDress<T, TKey>(items, key, selected, label, strip, widthMode);
        return DocumentTabDress<T, TKey>.Clip(Primitive.Tabs(items, key, selected, dress.Tab, content, dress.Options, stack));
    }

    // The looks of one strip of document tabs, from WinUI's TabView (TX is controls/dev/TabView/TabView.xaml and TR
    // TabView_themeresources.xaml at microsoft-ui-xaml 3f2cbed; design §13.1, "値の表"). A theme reaches no node of the strip but
    // those it makes, so the strip's background and bottom line lie in a backdrop that the leading part holds and that reaches past
    // the strip's end, under every later part; the root clips it along the strip. Each tab writes its look when the theme, its
    // selection, or its neighbors' selection change; its places, which walk its icons, only when the selection, the neighbors, or
    // the close button differ from those written last; the pointer changes only the separators' visibility.
    private sealed class DocumentTabDress<T, TKey>
        where TKey : notnull
    {
        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        private readonly IReadOnlySignal<IReadOnlyList<T>> _items;
        private readonly Func<T, TKey> _key;
        private readonly Signal<TKey> _selected;
        private readonly Func<TabLook<T>, Element> _label;
        private readonly TabWidthMode _widthMode;
        private readonly IReadOnlySignal<FluentTheme> _theme;

        // Whether the strip is the one in use among several (a dock's groups), which the line at the selected tab's top shows; null
        // for a strip of its own, which has no such line.
        private readonly IReadOnlySignal<bool>? _isActive;

        // The key of the tab under the pointer, which hides the separators on its two sides (TabViewItem.cpp lines 503 to 573).
        private readonly Signal<(bool Has, TKey Key)> _hovered = Signal.Create<(bool, TKey)>((false, default!));

        // The icons found under a label, kept to be used again.
        private readonly List<Element> _icons = [];

        public DocumentTabDress(
            IReadOnlySignal<IReadOnlyList<T>> items,
            Func<T, TKey> key,
            Signal<TKey> selected,
            Func<TabLook<T>, Element> label,
            TabStripOptions<T>? options,
            TabWidthMode widthMode,
            IReadOnlySignal<bool>? isActive = null
        )
        {
            if (widthMode is not (TabWidthMode.Equal or TabWidthMode.SizeToContent or TabWidthMode.Compact))
            {
                throw new ArgumentOutOfRangeException(nameof(widthMode), widthMode, "A tab's width mode is Equal, SizeToContent, or Compact.");
            }

            TabStripOptions<T> given = options ?? new TabStripOptions<T>();
            if (given.Orientation != SemanticsOrientation.Horizontal)
            {
                throw new ArgumentOutOfRangeException(nameof(options), given.Orientation, "A strip of document tabs runs horizontally.");
            }

            (_items, _key, _selected, _label, _widthMode) = (items, key, selected, label, widthMode);
            _isActive = isActive;
            _theme = FluentTheme.UseForControl();
            Func<Element>? leading = given.Leading;
            Options = given with
            {
                CloseButton = () => CloseFace(given.CloseButton),
                ScrollButton = given.ScrollButton ?? ScrollContent,
                ShrinkTabs = widthMode == TabWidthMode.Equal,
                Leading = () => Leading(leading),
            };
        }

        public TabStripOptions<T> Options { get; }

        // The root clips the backdrop along the strip. It clips and does not scroll (Overflow.Clip), so that it is no scroll viewer in
        // the accessibility tree; its least width of 0 is the one a box that scrolls would have.
        public static Element Clip(Element root) => root.Overflow(Overflow.Clip, Overflow.Visible).MinWidth(0);

        // A tab: the label beside its close button, over the selected tab's outline and curves, its piece of the strip's line, and
        // its separator.
        public Element Tab(TabLook<T> look)
        {
            TKey k = _key(look.Item.Get());
            Element label = _label(look);

            // The label's box clips and does not scroll, so that it is no scroll viewer and the tab takes its name from the label.
            // The label's text is cut with an ellipsis at its end where the tab is too narrow for it (design §13.1, "文書のタブの名前を
            // 切ること", decided in Issue #1105): the text inherits it from the box, so the label's own TextTrimming wins. The label
            // may shrink below its content to make room for it; its icons and the close button keep their widths.
            _ = label.MinWidth(0);
            Element content = Row(label)
                .AlignItems(AlignItems.Center)
                .Overflow(Overflow.Clip, Overflow.Visible)
                .MinWidth(0)
                .TextTrimming(TextTrimming.End);
            if (!Primitive.HasTooltipUnder(label))
            {
                // While the name is trimmed, a tooltip over the label shows it whole; WinUI's TabViewItem shows the header always
                // (TabViewItem.cpp lines 348 to 380). A label with a tooltip of the app's own keeps that one alone. The tooltip's
                // content is made only when it shows.
                var trimmed = new TextTrimmedState();
                _ = content.TextTrimmed(trimmed);
                _ = Primitive.TooltipFrame.Provide(TooltipFrame, () =>
                    Primitive.Tooltip(content, () => Elements.Text(Primitive.TextUnder(label)), null, trimmed.IsTrimmed)
                );
            }

            Element outline = (_isActive is null ? Box() : Box(Mark(_isActive))).Absolute(0, 0, 0, DocumentTabSizes.Foot + 1).HitTestVisible(false);
            DocumentTabFoot start = FootPart(true);
            DocumentTabFoot end = FootPart(false);
            Element line = Box().Height(1).PixelThickness(LineAxis.Height).HitTestVisible(false);
            Element separator = Box()
                .Width(1)
                .PixelThickness(LineAxis.Width)
                .Absolute(null, DocumentTabSizes.SeparatorInset, 0, DocumentTabSizes.SeparatorInset)
                .HitTestVisible(false);
            Element tab = look.CloseButton is { } close
                ? Row(
                    outline,
                    start.Foot,
                    end.Foot,
                    line,
                    separator,
                    content,
                    close.Width(DocumentTabSizes.ButtonWidth).Height(DocumentTabSizes.ButtonHeight).Margin(DocumentTabSizes.CloseGap, 0, 0, 0)
                )
                : Row(outline, start.Foot, end.Foot, line, separator, content);
            _ = tab.AlignItems(AlignItems.Center)
                .JustifyContent(JustifyContent.SpaceBetween)
                .MinHeight(DocumentTabSizes.TabMinHeight)
                .CornerRadius(new CornerRadii(DocumentTabSizes.TabRadius, DocumentTabSizes.TabRadius, 0, 0))
                .On(PointerEventKind.Enter, EventPhase.Bubble, (in PointerEvent _) => _hovered.Set((true, k)))
                .On(PointerEventKind.Leave, EventPhase.Bubble, (in PointerEvent _) => Leave(k));
            _ = outline.CornerRadius(new CornerRadii(DocumentTabSizes.TabRadius, DocumentTabSizes.TabRadius, 0, 0));
            if (_widthMode == TabWidthMode.Equal)
            {
                // Every tab starts at the most width and shrinks alike toward the least, as WinUI shares the room among the tabs
                // (TabView.cpp lines 1180 to 1230).
                _ = tab.Width(DocumentTabSizes.EqualMaxWidth).MinWidth(DocumentTabSizes.EqualMinWidth);
            }

            _ = separator.Visibility(Computed.Create(() => Separates(k) ? Visibility.Visible : Visibility.Hidden));
            Computed<DocumentTabPlaces> places = Computed.Create(() => PlacesOf(k));
            var group = new StateGroup();
            _ = tab.StateGroup(group);
            var parts = new DocumentTabParts(tab, group, label, outline, start, end, line, separator, look.CloseButton, _icons);
            _ = Effect.Create(() => parts.Apply(_theme.Get(), look.IsSelected.Get(), places.Get(), look.IsClosable.Get(), _widthMode));
            return tab;
        }

        // The line at the top of the selected tab of a dock's documents, between the tab's round corners (the owner's answer, Issue
        // #2181). It is in the outline, which shows on the selected tab alone, over the outline's border of 1.
        private Element Mark(IReadOnlySignal<bool> active)
        {
            const float Side = DocumentTabSizes.TabRadius - 1;
            Element mark = Box().Absolute(Side, -1, Side);
            _ = Effect.Create(() =>
            {
                FluentTheme theme = _theme.Get();
                Color color = GroupMark(theme, active.Get());
                _ = mark.Height(theme.Sizes.StrokeWidths.StrokeWidthThick).Background(color);
            });
            return mark;
        }

        // The selected tab's curve at one bottom corner (TX 547 to 551): a box of 5 by 5 past the tab's side, clipped, that holds a
        // ring of the line's color, whose inside edge curves from the tab's side 5 above its bottom to the strip's line 4 past the
        // side, and around it a ring of the tab's fill.
        private static DocumentTabFoot FootPart(bool start)
        {
            const float Size = DocumentTabSizes.Foot + 1;
            const float Fill = 2;
            float center = start ? 0 : Size;
            Element fill = Box()
                .Absolute(center - Size - Fill, -Size - Fill)
                .Width(2 * (Size + Fill))
                .Height(2 * (Size + Fill))
                .CornerRadius(Size + Fill);
            Element stroke = Box().Absolute(center - Size, -Size).Width(2 * Size).Height(2 * Size).CornerRadius(Size);
            _ = fill.Border(Fill, default(Color));
            _ = stroke.Border(1, default(Color));
            Element foot = Row(fill, stroke).Width(Size).Height(Size).Overflow(Overflow.Clip, Overflow.Clip).HitTestVisible(false);
            _ = start ? foot.Absolute(-DocumentTabSizes.Foot, null, null, 0) : foot.Absolute(null, null, -DocumentTabSizes.Foot, 0);
            return new DocumentTabFoot(foot, fill, stroke);
        }

        private void Leave(TKey k)
        {
            if (_hovered.Get() is (true, var at) && Keys.Equals(at, k))
            {
                _hovered.Set((false, default!));
            }
        }

        // The places that change a tab's look: whether it is first or last, and whether the tab after or before it is selected.
        private DocumentTabPlaces PlacesOf(TKey k)
        {
            IReadOnlyList<T> list = _items.Get();
            TKey selected = _selected.Get();
            int at = IndexOf(list, k);
            return at < 0
                ? default
                : new DocumentTabPlaces(
                    at == 0,
                    at == list.Count - 1,
                    at + 1 < list.Count && Keys.Equals(_key(list[at + 1]), selected),
                    at > 0 && Keys.Equals(_key(list[at - 1]), selected)
                );
        }

        // Whether a tab's separator shows: not while the tab or the one after it is selected or under the pointer (TabView.cpp lines
        // 199 to 230; TX 313 to 334).
        private bool Separates(TKey k)
        {
            IReadOnlyList<T> list = _items.Get();
            TKey selected = _selected.Get();
            (bool hasHovered, TKey hovered) = _hovered.Get();
            int at = IndexOf(list, k);
            if (at < 0 || Keys.Equals(k, selected) || (hasHovered && Keys.Equals(k, hovered)))
            {
                return false;
            }

            if (at + 1 == list.Count)
            {
                return true;
            }

            TKey next = _key(list[at + 1]);
            return !Keys.Equals(next, selected) && !(hasHovered && Keys.Equals(next, hovered));
        }

        private int IndexOf(IReadOnlyList<T> list, TKey k)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (Keys.Equals(_key(list[i]), k))
                {
                    return i;
                }
            }

            return -1;
        }

        // The leading part: the app's, over the strip's backdrop of its background with its line along the bottom (TX 30 to 37).
        private Element Leading(Func<Element>? app)
        {
            Element backdrop = Box().Absolute(0, 0, null, 0).Width(DocumentTabSizes.BackdropReach).HitTestVisible(false);
            _ = backdrop.Border(new BorderWidths(0, 0, 0, 1), default(Color));
            _ = Effect.Create(() =>
            {
                DocumentTabLooks looks = DocumentTabLooks.Of(_theme.Get());
                _ = backdrop.Background(looks.StripBackground).BorderPaint(looks.Stroke);
            });
            return app is null ? Row(backdrop) : Row(backdrop, app());
        }

        // The close button's content, the app's or the theme's, centered in the button (TX 175 and 176): the theme's is
        // Dismiss12Regular at 12, for WinUI's E711 at 12 (TX 576, TR 251).
        private static Element CloseFace(Func<Element>? app) =>
            Row(app is null ? Primitive.Icon(FluentIcons.Dismiss12Regular, DocumentTabSizes.CloseGlyph) : app())
                .Width(DocumentTabSizes.ButtonWidth)
                .Height(DocumentTabSizes.ButtonHeight)
                .AlignItems(AlignItems.Center)
                .JustifyContent(JustifyContent.Center);

        // The theme's scroll button content (TX 150 to 165, 580 to 640): CaretLeft16Filled and CaretRight16Filled at 16, as large as WinUI's
        // EDD9 and EDDA at 8, in a face of 32 by 24, at the bottom of a box padded 8, 0, 3, 3 before the tabs and 3, 0, 8, 3 after.
        private Element ScrollContent(ScrollButtonLook look)
        {
            bool back = look.Direction == ScrollDirection.Backward;
            Element face = Row(Primitive.Icon(back ? FluentIcons.CaretLeft16Filled : FluentIcons.CaretRight16Filled, DocumentTabSizes.ScrollGlyph))
                .Width(DocumentTabSizes.ButtonWidth)
                .Height(DocumentTabSizes.ButtonHeight)
                .AlignItems(AlignItems.Center)
                .JustifyContent(JustifyContent.Center)
                .CornerRadius(DocumentTabSizes.ButtonRadius);
            Element place = Column(face)
                .HeightFraction(1)
                .JustifyContent(JustifyContent.FlexEnd)
                .Padding(
                    back ? DocumentTabSizes.ScrollNear : DocumentTabSizes.ScrollFar,
                    0,
                    back ? DocumentTabSizes.ScrollFar : DocumentTabSizes.ScrollNear,
                    DocumentTabSizes.ScrollFar
                );
            _ = Effect.Create(() =>
            {
                DocumentTabLooks looks = DocumentTabLooks.Of(_theme.Get());
                DocumentScrollLook state = look.IsEnabled.Get() ? looks.Scroll : looks.ScrollDisabled;
                _ = face.Background(state.Background)
                    .Foreground(state.Foreground)
                    .Hovered(state.Hovered)
                    .Pressed(state.Pressed)
                    .Border(looks.ButtonBorder, state.Border);
            });
            return place;
        }
    }

    // The box of a foot of the selected tab, and its two rings.
    private readonly record struct DocumentTabFoot(Element Foot, Element Fill, Element Stroke)
    {
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "DocumentTabFoot";
            }

            var text = RecordText.Begin("DocumentTabFoot");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    // The sizes of the document tabs, from WinUI's TabView (TX is controls/dev/TabView/TabView.xaml and TR
    // TabView_themeresources.xaml at microsoft-ui-xaml 3f2cbed; design §13.1, "値の表").
    private static class DocumentTabSizes
    {
        // TR 239: the room above the tabs.
        public const float HeaderTop = 8;

        // TR 242 to 244: the least height of a tab, and the least and most widths of an Equal tab.
        public const float TabMinHeight = 32;
        public const float EqualMinWidth = 100;
        public const float EqualMaxWidth = 240;

        // TR 253 and 254: the padding with a close button (8, 3, 4, 3) and without (8, 3, 8, 3), inside the tab's transparent border
        // of 1 (TR 267, TX 297), which is kept here as padding.
        public const float PadStart = 9;
        public const float PadY = 4;
        public const float PadEndClose = 5;
        public const float PadEnd = 9;

        // TR 246 and 247: the icon, and the room between it and the text.
        public const float IconSize = 16;
        public const float IconGap = 10;

        // TX 297 and 562: the top corners, OverlayCornerRadius.
        public const float TabRadius = 8;

        // TX 553 and TR 266: the separator, 1 wide with 8 above and below.
        public const float SeparatorInset = 8;

        // TR 248 to 252 and TX 174 to 227: the close button, 32 by 24 with 4 before it, its glyph 12, its corners
        // ControlCornerRadius. The scroll buttons are as large with corners as round (TR 255 to 257, TX 580 to 586).
        public const float ButtonWidth = 32;
        public const float ButtonHeight = 24;
        public const float CloseGap = 4;
        public const float CloseGlyph = 12;
        public const float ButtonRadius = 4;

        // TR 258 to 260 and TX 157 to 165: the scroll buttons' glyph, as large as WinUI's 8 of Segoe, and the padding around them,
        // near the strip's end and far. Segoe's caret at 8 is 8 across and 6 deep; Fluent's Caret Filled 16 at 16 is the same caret, while its Filled 12 at 8 was half as large.
        public const float ScrollGlyph = 16;
        public const float ScrollNear = 8;
        public const float ScrollFar = 3;

        // TX 547 to 551 and TabViewItem.cpp 98 to 123: the outward curves at the selected tab's bottom corners, of radius 4, and
        // the room the ends of the tabs keep for them (TX 108 to 115, the header and the footer of the items, 4 wide).
        public const float Foot = 4;

        // How far the backdrop reaches past the leading part: past any window's width; the strip's root clips it.
        public const float BackdropReach = 1 << 16;
    }

    // Whether a tab is first or last, and whether the tab after it (BeforeSelected) or before it (AfterSelected) is selected.
    private readonly record struct DocumentTabPlaces(bool First, bool Last, bool BeforeSelected, bool AfterSelected)
    {
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "DocumentTabPlaces";
            }

            var text = RecordText.Begin("DocumentTabPlaces");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    // The nodes of one document tab, and the layout values written last.
    private sealed class DocumentTabParts(
        Element tab,
        StateGroup group,
        Element label,
        Element outline,
        DocumentTabFoot startFoot,
        DocumentTabFoot endFoot,
        Element line,
        Element separator,
        Element? close,
        List<Element> icons
    )
    {
        private bool _laid;
        private bool _laidSelected;
        private DocumentTabPlaces _laidPlaces;
        private bool _laidClosable;

        public void Apply(FluentTheme theme, bool selected, DocumentTabPlaces places, bool closable, TabWidthMode widthMode)
        {
            DocumentTabLooks looks = DocumentTabLooks.Of(theme);
            _ = tab.Background(selected ? looks.SelectedBackground : looks.Background)
                .Foreground(selected ? looks.SelectedForeground : looks.Foreground)
                .Hovered(selected ? looks.Selected : looks.Hovered)
                .Pressed(selected ? looks.Selected : looks.Pressed)
                .Disabled(looks.Disabled)
                .FocusVisible(looks.Focus);
            _ = line.Background(looks.Stroke);
            _ = separator.Background(looks.Separator);
            _ = outline.BorderPaint(looks.Stroke);
            Paint fill = looks.SelectedBackground;
            PaintFoot(startFoot, fill, looks.Stroke);
            PaintFoot(endFoot, fill, looks.Stroke);
            if (close is { } button)
            {
                _ = button
                    .Background(selected ? looks.SelectedCloseBackground : looks.CloseBackground)
                    .Foreground(selected ? looks.SelectedCloseForeground : looks.CloseForeground)
                    .Hovered(looks.CloseHovered)
                    .Pressed(looks.ClosePressed)
                    .Disabled(looks.CloseDisabled)
                    .CornerRadius(DocumentTabSizes.ButtonRadius);

                // The close button follows the hover and the press of a tab that is not selected (design §2.13, "親の状態に従う子の見た目").
                PaintStyle? inHovered = selected ? null : looks.CloseInHoveredTab;
                Primitive.GroupHoveredAndPressed(button, group, inHovered, inHovered);
                _ = button.Border(looks.ButtonBorder, looks.CloseBorder);
            }

            FluentTextStyle text = selected ? theme.Typography.Caption1Strong : theme.Typography.Caption1;
            _ = tab.FontSize(text.FontSize).LineHeight(text.LineHeight).FontWeight(text.Weight);
            if (!_laid || _laidSelected != selected || _laidPlaces != places || _laidClosable != closable)
            {
                Lay(selected, places, closable, widthMode, looks.Stroke);
            }

            (_laid, _laidSelected, _laidPlaces, _laidClosable) = (true, selected, places, closable);
        }

        // The fill ring and the stroke ring of a foot (FootPart): the tab's fill outside, the line's color inside.
        private static void PaintFoot(DocumentTabFoot foot, Paint fill, Paint stroke)
        {
            _ = foot.Fill.BorderPaint(fill);
            _ = foot.Stroke.BorderPaint(stroke);
        }

        private void Lay(bool selected, DocumentTabPlaces places, bool closable, TabWidthMode widthMode, Paint outlinePaint)
        {
            float start = places.First ? DocumentTabSizes.Foot : 0;
            float end = places.Last ? DocumentTabSizes.Foot : 0;
            _ = tab.Margin(start, DocumentTabSizes.HeaderTop, end, 0)
                .Padding(
                    DocumentTabSizes.PadStart,
                    DocumentTabSizes.PadY,
                    closable ? DocumentTabSizes.PadEndClose : DocumentTabSizes.PadEnd,
                    DocumentTabSizes.PadY
                );
            Visibility shown = selected ? Visibility.Visible : Visibility.Hidden;
            _ = outline.Border(selected ? new BorderWidths(1, 1, 1, 0) : default, outlinePaint).Visibility(shown);
            _ = startFoot.Foot.Visibility(shown);
            _ = endFoot.Foot.Visibility(shown);

            // The strip's line under the tab, across the room the ends of the tabs keep, short of the selected tab's curves (TX 498
            // to 512), and none under the selected tab (TX 336).
            _ = line.Absolute(
                    places.AfterSelected ? DocumentTabSizes.Foot - start : -start,
                    null,
                    places.BeforeSelected ? DocumentTabSizes.Foot - end : -end,
                    0
                )
                .Visibility(selected ? Visibility.Hidden : Visibility.Visible);
            bool compact = widthMode == TabWidthMode.Compact && !selected;
            DressIcons(label, compact, icons);
        }

        // The label's icons (Primitive.Icon), 16 with 10 between them and the text; in Compact, a tab that is not
        // selected collapses all but its icons, with no room after them (TX 484 to 490, TabViewItem.cpp lines 284 to 295).
        private static void DressIcons(Element label, bool compact, List<Element> icons)
        {
            icons.Clear();
            Primitive.IconsUnder(label, icons);
            foreach (Element icon in icons)
            {
                _ = icon.FontSize(DocumentTabSizes.IconSize);
            }

            Primitive.GapIcons(label, compact ? 0 : DocumentTabSizes.IconGap);
            Primitive.CollapseAllButIcons(label, compact);
        }
    }
}
