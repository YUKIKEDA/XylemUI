using System.Numerics;
using XylemUI.RecordTextSwitches.Primitives;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// What a theme gives a tab overview beside the cards' look (design §13.1, "タブの一覧"): the parts that the overview makes itself.
/// </summary>
/// <param name="Search">Makes the search field from its text and its settings, which hold the overview's own hook.</param>
/// <param name="Create">Makes the button that makes a tab from what its click runs; the overview names it.</param>
/// <param name="Surface">Writes the look of the overview's box, which covers the content.</param>
/// <param name="Empty">Writes the looks of the title and the hint that show with no card.</param>
/// <param name="ScrollBars">Makes the settings of the scroll bar over the cards.</param>
internal sealed record TabOverviewDress(
    Func<Signal<string>, SearchFieldOptions, Element> Search,
    Func<Action, Element> Create,
    Action<Element> Surface,
    Action<Element, Element> Empty,
    Func<ScrollBarOptions> ScrollBars
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TabOverviewDress";
        }

        var text = RecordText.Begin("TabOverviewDress");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <content>
/// The tab overview (design §13.1, "タブの一覧").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a tab overview (design §13.1, "タブの一覧"): it holds a content with tabs and, while it is open, covers it with a grid of
    /// cards, one for each tab with a picture of the tab's content, a field that searches the tabs, and a button that makes a tab. A
    /// press of a card, or Enter on it, selects its tab and closes the overview; Esc closes it, and Control+F (Command+F on macOS)
    /// goes to the search field. The arrows move the focus among the cards. Opening moves the focus to the selected tab's card;
    /// closing gives it back to where it was, or, when another tab was selected meanwhile, to that tab's content. The overview has no
    /// look of its own.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The pictures are of the children of a stack (<see cref="Stack{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{TKey}, Func{IReadOnlySignal{T}, Element}, StackOptions?)"/>), a set of <see cref="Tabs"/> included, in
    /// <paramref name="child"/> that was given the same <paramref name="selected"/> signal. With more than one, they are of the first
    /// in the tree's order that is not hidden, chosen again on each opening: an app that shows a side panel for each tab puts it
    /// after the content, or the cards show the panel. With none, the cards have no picture, and all the rest works; one made while
    /// the overview is open gives them theirs.
    /// </para>
    /// <para>
    /// The pictures are drawn after the overview opens, a few in each frame, the cards in view first, and are let go when it closes. The
    /// selected tab's is drawn again in each frame that draws, so it moves as the content does; the others show their content as it
    /// was when their tab was last selected. A tab that was never selected has no content, and no picture.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the tabs apart.</typeparam>
    /// <param name="items">The items, one tab for each: the ones of the tabs in <paramref name="child"/>.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selected">The key of the selected tab, written when a card is chosen.</param>
    /// <param name="isOpen">Whether the overview is open, written both ways.</param>
    /// <param name="searchText">The function that gives the text the search looks in, such as the tab's title: a tab stays while it
    /// contains what was typed, whatever the case of the letters.</param>
    /// <param name="card">Makes the look of a card: a node of the current tree with no parent, which the overview makes focusable and
    /// takes the press of.</param>
    /// <param name="child">The content the overview covers: a node of the current tree with no parent.</param>
    /// <param name="options">The button that makes a tab, and how tabs are closed; neither when <see langword="null"/>.</param>
    /// <returns>The box that holds the content and the overview.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException"><paramref name="child"/> is no node, is of another window, or has a parent.</exception>
    public static Element TabOverview<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> selected,
        Signal<bool> isOpen,
        Func<T, string> searchText,
        Func<TabCardLook<T>, Element> card,
        Element child,
        TabOverviewOptions<T>? options = null
    )
        where TKey : notnull => DressedTabOverview(items, key, selected, isOpen, searchText, card, child, options, dress: null);

    /// <summary>
    /// Makes a tab overview as <see cref="TabOverview{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Signal{TKey}, Signal{bool}, Func{T, string}, Func{TabCardLook{T}, Element}, Element, TabOverviewOptions{T})"/>
    /// does, with a theme's looks of the parts the overview makes itself.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="selected">The key of the selected tab.</param>
    /// <param name="isOpen">Whether the overview is open.</param>
    /// <param name="searchText">The function that gives the text the search looks in.</param>
    /// <param name="card">Makes the look of a card.</param>
    /// <param name="child">The content the overview covers.</param>
    /// <param name="options">The settings.</param>
    /// <param name="dress">The theme's looks; none when <see langword="null"/>.</param>
    /// <returns>The box that holds the content and the overview.</returns>
    internal static Element DressedTabOverview<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> selected,
        Signal<bool> isOpen,
        Func<T, string> searchText,
        Func<TabCardLook<T>, Element> card,
        Element child,
        TabOverviewOptions<T>? options,
        TabOverviewDress? dress
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(searchText);
        ArgumentNullException.ThrowIfNull(card);
        RequireScope(nameof(TabOverview));
        return new TabOverviewState<T, TKey>(items, key, selected, isOpen, searchText, card, options ?? new TabOverviewOptions<T>(), dress).Build(
            child
        );
    }

    /// <summary>
    /// One tab overview: the box of its content, and what lasts from one opening to the closing.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    private sealed class TabOverviewState<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> selected,
        Signal<bool> isOpen,
        Func<T, string> searchText,
        Func<TabCardLook<T>, Element> look,
        TabOverviewOptions<T> options,
        TabOverviewDress? dress
    )
        where TKey : notnull
    {
        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        // The cards by key and by node, while the overview is open.
        private readonly Dictionary<TKey, Card> _cards = [];
        private readonly Dictionary<NodeHandle, Card> _cardAt = [];
        private readonly Dictionary<TKey, int> _placeOf = [];
        private UiTree _tree = null!;
        private NodeHandle _host;

        // What one opening made.
        private Signal<string> _query = null!;
        private Signal<IReadOnlyList<T>> _shown = null!;
        private Signal<float> _cardWidth = null!;
        private Signal<int> _count = null!;
        private List<T> _matches = [];
        private TabPictures<T, TKey>? _pictures;
        private NodeHandle _grid;
        private NodeHandle _field;
        private int _columns = 1;

        // The accessibility values of the cards by place, selected and not.
        private AccessibilityInfo?[] _infoOn = [];
        private AccessibilityInfo?[] _infoOff = [];

        // The node that had the focus and the key selected when the overview opened.
        private NodeHandle _before;
        private TKey _keyBefore = default!;
        private bool _wasOpen;

        // Whether the focus goes to a card once the overview is laid out: it opened before it was in the window.
        private bool _focusLater;

        // The tab asked to close while its card had the focus, until the items next change; then the selected tab's card takes it.
        private TKey _refocus = default!;
        private bool _hasRefocus;

        // The card that takes the Tab key, and the one the middle button went down on.
        private Card? _stop;
        private Card? _middle;

        private bool Closes => options.IsClosable is not null && options.CloseRequested is not null;

        public Element Build(Element child)
        {
            Element host = Column(child);
            _tree = host.Tree!;
            _host = host.Node;
            _tree.SetStyle(_host, _tree.WrittenStyleOf(_host) with { FlexGrow = 1, MinWidth = Length.Px(0), MinHeight = Length.Px(0) });
            Element root = Column(host, Elements.Show(isOpen, Open)).MinHeight(0);

            // After the effect of Show: the cards are made before the focus goes to one, and gone before it comes back.
            _ = Effect.Create(() =>
            {
                bool open = isOpen.Get();
                if (open != _wasOpen)
                {
                    _wasOpen = open;
                    if (open)
                    {
                        Opened();
                    }
                    else
                    {
                        Closed();
                    }
                }
            });
            return root;
        }

        // The content keeps its layout, which the pictures are drawn from, and is neither drawn nor hit, takes no focus, and is left out
        // of the accessibility tree (libadwaita's adw-tab-overview.c lines 984 to 1006).
        private void Opened()
        {
            (_before, _keyBefore) = (_tree.WindowOfPart(_host).Focus.Focused, selected.Peek());
            _tree.SetVisibility(_host, XylemUI.Visibility.Hidden);
            _focusLater = !FocusCard();
        }

        private void Closed()
        {
            _tree.SetVisibility(_host, XylemUI.Visibility.Visible);
            FocusManager focus = _tree.WindowOfPart(_host).Focus;
            if (_tree.Nodes.IsAlive(focus.Focused))
            {
                // It went elsewhere meanwhile.
                return;
            }

            if (Keys.Equals(selected.Peek(), _keyBefore) && _tree.Nodes.IsAlive(_before) && focus.CanFocus(_before) && focus.Focus(_before))
            {
                return;
            }

            StackPages.Find<TKey>(_tree, _host, selected)?.FocusShown();
        }

        // The overview's nodes, made at each opening in the scope of Show, which frees them at the closing.
        private Element Open()
        {
            IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
            _query = Signal.Create(string.Empty);
            _shown = Signal.Create<IReadOnlyList<T>>([]);
            _cardWidth = Signal.Create(0f);
            _count = Signal.Create(0);
            _pictures = new TabPictures<T, TKey>(_tree, _host, selected, this);
            TabPictures<T, TKey> pictures = _pictures;
            UiWindow window = _tree.WindowOfPart(_host);
            window.Pictures.Add(pictures);
            Scope.OnCleanup(() =>
            {
                _ = window.Pictures.Remove(pictures);
                pictures.Dispose();
                (_stop, _middle, _hasRefocus) = (null, null, false);
            });

            _ = Effect.Create(Filter);
            Element grid = ThemeLayout.WrapRow(Row()).Gap(TabOverviewLayout.Spacing);
            _grid = grid.Node;
            _ = grid.For(_shown, key, MakeCard)
                .PartKeyContext(PrimitiveKeyBindings.TabOverviewGridContext)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => UpdateStop());
            _ = Effect.Create(() =>
                _tree.SetPartAccessibility(_grid, new AccessibilityInfo { Role = SemanticsRole.List, SizeOfSet = _shown.Get().Count })
            );

            // The grid is as wide as its columns, in the middle of the scrolled box, so that each line holds as many cards.
            var size = new LayoutSizeState();
            var scroll = new ScrollState();
            Element viewport = ScrollView(Column(grid).AlignItems(AlignItems.Center).Padding(0, TabOverviewLayout.Spacing), scroll).LayoutSize(size);
            pictures.Viewport = viewport.Node;
            GrowDown(viewport);
            if (dress is not null)
            {
                _ = viewport.ScrollBars(dress.ScrollBars());
            }

            _ = Effect.Create(() => Arrange(size.Size.Get().Width, _count.Get()));
            _ = Effect.Create(() =>
            {
                // The selection moved: the card that takes the Tab key follows it.
                _ = selected.Get();
                _ = _shown.Get();
                UpdateStop();
                FocusAfterClose();
            });

            var searchOptions = new SearchFieldOptions
            {
                Placeholder = strings.Get().TabOverviewSearchLabel,
                FieldMade = field =>
                {
                    _field = field.Node;
                    _ = Effect.Create(() =>
                    {
                        string name = strings.Get().TabOverviewSearchLabel;
                        _tree.SetPartAccessibility(_field, (_tree.PartAccessibilityOf(_field) ?? Roles.Edit) with { Name = name });
                    });
                },
            };
            Element search = dress?.Search(_query, searchOptions) ?? SearchField(_query, searchOptions);

            // What shows in the grid's place with no card (libadwaita's adw-tab-overview.c lines 786 to 792): no tab at all, or none that
            // matches: a status, one node named by both texts, which assistive technology reads politely as it appears. A live setting on a
            // box with no role would reach no node of the accessibility tree.
            Computed<bool> none = Computed.Create(() => _count.Get() == 0);
            Computed<bool> noMatch = Computed.Create(() => _count.Get() > 0 && _shown.Get().Count == 0);
            Element title = Elements.Text(() =>
                none.Get() ? strings.Get().TabOverviewEmptyLabel
                : noMatch.Get() ? strings.Get().TabOverviewNotFoundLabel
                : string.Empty
            );
            Element hint = Elements.Text(() => noMatch.Get() ? strings.Get().TabOverviewNotFoundHint : string.Empty);
            Element empty = Column(title, hint);
            dress?.Empty(title, hint);
            _tree.SetPartAccessibility(empty.Node, Roles.Status);
            Element middle = empty.AlignItems(AlignItems.Center).JustifyContent(JustifyContent.Center);
            GrowDown(middle);
            _ = Effect.Create(() =>
            {
                bool cards = !none.Get() && !noMatch.Get();
                SetHidden(_tree, middle.Node, cards);
                SetHidden(_tree, viewport.Node, !cards);
            });

            Element overview = options.CreateTab is { } create
                ? Column(search, viewport, middle, CreateButton(create, strings))
                : Column(search, viewport, middle);
            dress?.Surface(overview);
            return overview.Absolute(0, 0, 0, 0).PartKeyContext(PrimitiveKeyBindings.TabOverviewContext).OnActionsOf<TabOverviewAction>(Act);
        }

        // The button that makes a tab: hidden while the field holds text (libadwaita's adw-tab-overview.c lines 817 to 820), and it closes
        // the overview once the app made and selected the tab.
        private Element CreateButton(Action create, IReadOnlySignal<PrimitiveStrings> strings)
        {
            Action click = () =>
            {
                create();
                isOpen.Set(false);
            };
            Element button = dress?.Create(click) ?? Button(options.CreateTabIcon?.Invoke() ?? Box(), click);
            NodeHandle node = button.Node;
            _tree.SetStyle(node, _tree.WrittenStyleOf(node) with { AlignSelf = new ItemAlignment(AlignItemsKeyword.Center) });
            _ = Effect.Create(() => _tree.SetPartAccessibility(node, Roles.Button with { Name = strings.Get().NewTabButtonLabel }));
            _ = Effect.Create(() => SetHidden(_tree, node, _query.Get().Length > 0));
            return button;
        }

        private void GrowDown(Element element) =>
            _tree.SetStyle(
                element.Node,
                _tree.WrittenStyleOf(element.Node) with
                {
                    FlexGrow = 1,
                    FlexBasis = Length.Px(0),
                    MinHeight = Length.Px(0),
                }
            );

        // The items or the text typed changed: the cards of the items whose text holds it, in the items' order. The same cards keep the
        // list as it is, and with no text the items' own list shows, so neither allocates.
        private void Filter()
        {
            IReadOnlyList<T> list = items.Get();
            string query = _query.Get();
            _placeOf.Clear();
            _pictures!.Take(list, key);
            _count.Set(list.Count);
            if (query.Length == 0)
            {
                Show(list);
                return;
            }

            _matches.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                if (searchText(list[i]).Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    _matches.Add(list[i]);
                }
            }

            IReadOnlyList<T> old = _shown.Peek();
            bool same = old.Count == _matches.Count;
            for (int i = 0; same && i < old.Count; i++)
            {
                same = EqualityComparer<T>.Default.Equals(old[i], _matches[i]);
            }

            if (same)
            {
                Show(old);
                return;
            }

            // The list given to the cards is theirs: the next search writes another.
            List<T> made = _matches;
            _matches = [];
            Show(made);
        }

        private void Show(IReadOnlyList<T> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                _placeOf[key(list[i])] = i;
            }

            _shown.Set(list);
        }

        // The columns and the width of the cards for the width of the scrolled box.
        private void Arrange(float width, int count)
        {
            if (width <= 0)
            {
                return;
            }

            _columns = TabOverviewLayout.Columns(width, count);
            float card = TabOverviewLayout.CardWidth(width, count);
            float all = (_columns * (card + TabOverviewLayout.Spacing)) - TabOverviewLayout.Spacing;
            SetWidth(_grid, all);
            _cardWidth.Set(card);
            if (_focusLater)
            {
                _focusLater = false;
                if (!_tree.Nodes.IsAlive(_tree.WindowOfPart(_host).Focus.Focused))
                {
                    _ = FocusCard();
                }
            }
        }

        private void SetWidth(NodeHandle node, float width) =>
            _tree.SetStyle(node, _tree.WrittenStyleOf(node) with { Width = Length.Px(width), FlexShrink = 0 });

        private Element MakeCard(IReadOnlySignal<T> item, IReadOnlySignal<int> place)
        {
            TKey k = key(item.Get());
            TabPicture picture = _pictures!.PictureOf(k);
            Computed<bool> isSelected = Computed.Create(() => Keys.Equals(selected.Get(), k));
            IReadOnlySignal<bool> closable = Closes ? Computed.Create(() => options.IsClosable!(item.Get())) : Signal.Create(false);
            Element? closeButton =
                Closes && options.CloseButton is { } icon ? TabCloseButton(icon(), () => _ = RequestClose(k), closable, showsKeys: null) : null;
            Element element = look(new TabCardLook<T>(item, isSelected, _pictures.Thumbnail(picture), picture.Has, closable, closeButton));
            NodeHandle node = element.Node;
            var card = new Card(k, node);
            _cards[k] = card;
            _cardAt[node] = card;
            _ = element
                .Focusable()
                .TabStop(false)
                .OnClick(() => Choose(k))
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) => SetStop(card));
            if (Closes)
            {
                // The middle button pressed and released on the card, or on its close button, asks for its close (libadwaita's
                // adw-tab-grid.c lines 2957 to 2959 and 2997 to 3005), as on a tab of a strip.
                _ = element
                    .On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) =>
                    {
                        if (e.Button == PointerButton.Middle)
                        {
                            _middle = card;
                        }
                    })
                    .On(PointerEventKind.Up, EventPhase.Bubble, (in PointerEvent e) => MiddleUp(card, e));
            }

            _ = Effect.Create(() => SetWidth(node, _cardWidth.Get()));
            _ = Effect.Create(() =>
            {
                bool on = isSelected.Get();
                _tree.SetPseudoState(node, PseudoState.Selected, on);
                _tree.SetPartAccessibility(node, InfoAt(place.Get(), on));
            });
            Scope.OnCleanup(() =>
            {
                if (_cards.TryGetValue(k, out Card? kept) && kept == card)
                {
                    _ = _cards.Remove(k);
                }

                _ = _cardAt.Remove(node);
                _stop = _stop == card ? null : _stop;
                _middle = _middle == card ? null : _middle;
            });
            return element;
        }

        // The accessibility value of a card at a place from 0, selected or not: made once for each.
        private AccessibilityInfo InfoAt(int place, bool on)
        {
            ref AccessibilityInfo?[] infos = ref on ? ref _infoOn : ref _infoOff;
            if (place >= infos.Length)
            {
                Array.Resize(ref infos, Math.Max(place + 1, infos.Length * 2));
            }

            return infos[place] ??= new AccessibilityInfo
            {
                Role = SemanticsRole.ListItem,
                States = on ? SemanticsStates.Selectable | SemanticsStates.Selected : SemanticsStates.Selectable,
                PositionInSet = place + 1,
            };
        }

        private void Choose(TKey k)
        {
            selected.Set(k);
            isOpen.Set(false);
        }

        private void MiddleUp(Card card, in PointerEvent e)
        {
            if (e.Button != PointerButton.Middle)
            {
                return;
            }

            bool same = _middle == card;
            _middle = null;
            Vector2 at = e.LocalPosition;
            Rect rect = _tree.Nodes.GetRef(card.Node).Layout.Rect;
            if (same && at.X >= 0 && at.Y >= 0 && at.X < rect.Width && at.Y < rect.Height)
            {
                _ = RequestClose(card.Key);
            }
        }

        // Asks to close a tab that can be. Its card, when it has the focus, gives it to the card of the tab selected once the items
        // changed without it.
        private bool RequestClose(TKey k)
        {
            if (!Closes || !_placeOf.TryGetValue(k, out int place))
            {
                return false;
            }

            T item = _shown.Peek()[place];
            if (!options.IsClosable!(item))
            {
                return false;
            }

            if (_cards.TryGetValue(k, out Card? card) && _tree.IsInSubtree(_tree.WindowOfPart(_host).Focus.Focused, card.Node))
            {
                (_refocus, _hasRefocus) = (k, true);
            }

            options.CloseRequested!(item);
            return true;
        }

        private void FocusAfterClose()
        {
            if (!_hasRefocus || _pictures!.Holds(_refocus))
            {
                return;
            }

            // The tabs select another in place of the one that left; until then, the key is of no item.
            TKey now = selected.Peek();
            if (_count.Peek() > 0 && !_pictures.Holds(now))
            {
                return;
            }

            _hasRefocus = false;
            if (!_tree.Nodes.IsAlive(_tree.WindowOfPart(_host).Focus.Focused) || _tree.IsInSubtree(_tree.WindowOfPart(_host).Focus.Focused, _grid))
            {
                _ = FocusCard();
            }
        }

        // The card of the selected tab takes the focus; when the search leaves it out, the first card, and with no card the search field,
        // so that the overview's keys still reach it.
        private bool FocusCard()
        {
            NodeHandle node =
                _cards.TryGetValue(selected.Peek(), out Card? card) ? card.Node
                : FirstCard() is { } first ? first.Node
                : _field;
            return _tree.WindowOfPart(_host).Focus.CanFocus(node) && _tree.WindowOfPart(_host).Focus.Focus(node);
        }

        private Card? FirstCard()
        {
            IReadOnlyList<T> list = _shown.Peek();
            return list.Count > 0 && _cards.TryGetValue(key(list[0]), out Card? card) ? card : null;
        }

        // The one card that takes the Tab key: the focused one, else the selected tab's (libadwaita's adw-tab-grid.c lines 3107 to 3115),
        // else the first.
        private void UpdateStop()
        {
            Card? card = _cardAt.TryGetValue(_tree.WindowOfPart(_host).Focus.Focused, out Card? focused) ? focused : null;
            if (card is null && !_cards.TryGetValue(selected.Peek(), out card))
            {
                card = FirstCard();
            }

            SetStop(card);
        }

        private void SetStop(Card? card)
        {
            if (_stop == card)
            {
                return;
            }

            if (_stop is { } old && _tree.Nodes.IsAlive(old.Node))
            {
                _tree.SetTabStop(old.Node, false);
            }

            _stop = card;
            if (card is not null)
            {
                _tree.SetTabStop(card.Node, true);
            }
        }

        private void Act(in ActionEvent<TabOverviewAction> e)
        {
            TabOverviewStep step = e.Action.Step;
            if (step == TabOverviewStep.Close)
            {
                isOpen.Set(false);
                return;
            }

            if (step == TabOverviewStep.Search)
            {
                _ = _tree.WindowOfPart(_host).Focus.Focus(_field);
                return;
            }

            if (!_cardAt.TryGetValue(e.TargetNode, out Card? from) || !_placeOf.TryGetValue(from.Key, out int at))
            {
                e.Propagate();
                return;
            }

            if (step == TabOverviewStep.Select)
            {
                Choose(from.Key);
                return;
            }

            if (step == TabOverviewStep.CloseTab)
            {
                if (!RequestClose(from.Key))
                {
                    e.Propagate();
                }

                return;
            }

            IReadOnlyList<T> list = _shown.Peek();
            int last = list.Count - 1;
            int to = step switch
            {
                TabOverviewStep.Previous => at - 1,
                TabOverviewStep.Next => at + 1,
                TabOverviewStep.Above => at - _columns,

                // A shorter last row takes the focus on its last card (adw-tab-grid.c lines 3137 to 3154).
                _ => at / _columns < last / _columns ? Math.Min(at + _columns, last) : -1,
            };
            if (to < 0 || to > last || !_cards.TryGetValue(key(list[to]), out Card? next) || !_tree.WindowOfPart(_host).Focus.Focus(next.Node))
            {
                e.Propagate();
            }
        }

        /// <summary>
        /// Returns whether the card of a key shows in the scrolled box.
        /// </summary>
        /// <param name="k">The key.</param>
        /// <param name="viewport">The scrolled box.</param>
        /// <returns>Whether it is in view.</returns>
        public bool IsInView(TKey k, NodeHandle viewport)
        {
            if (!_cards.TryGetValue(k, out Card? card) || _tree.Nodes.GetRef(viewport).Layout.Style.Hidden)
            {
                return false;
            }

            float top = -_tree.ScrollOffsetOf(viewport).Y;
            for (NodeHandle at = card.Node; !at.IsNone && at != viewport; at = _tree.Nodes.GetRef(at).Parent)
            {
                top += _tree.Nodes.GetRef(at).Layout.Rect.Y;
            }

            return top < _tree.ViewportOf(viewport).Height && top + _tree.Nodes.GetRef(card.Node).Layout.Rect.Height > 0;
        }

        // A card made: its key and its node.
        private sealed class Card(TKey key, NodeHandle node)
        {
            public TKey Key { get; } = key;

            public NodeHandle Node { get; } = node;
        }
    }

    /// <summary>
    /// The picture of a tab: its image, which the renderer draws the tab's content into, whether it is of the content's size and
    /// the window's scale now, and whether it was drawn.
    /// </summary>
    private sealed class TabPicture
    {
        public Signal<bool> Has { get; } = Signal.Create(false);

        public ImageHandle Image { get; set; }

        public int Width { get; set; }

        public int Height { get; set; }

        public bool Stale { get; set; } = true;

        // Whether the renderer dropped the last drawing of a stale picture (a GPU buffer over its limit, design §5.0.2): the cards
        // out of the selected tab wait for the next change of the pictures' size or the next opening, which makes the pictures anew,
        // since each try lays their tab out, which asks for the next frame, and would try again in every frame.
        public bool Dropped { get; set; }
    }

    /// <summary>
    /// The pictures of an open overview (design §13.1, "タブの一覧", Q29 to Q32): made when it opens, about 4 ms of them in a frame, and let
    /// go when it closes.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    private sealed class TabPictures<T, TKey>(UiTree tree, NodeHandle host, Signal<TKey> selected, TabOverviewState<T, TKey> overview)
        : ISubtreePictures
        where TKey : notnull
    {
        // The time a frame draws pictures for: it draws no more once they took it (question G).
        private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(4);

        private readonly Dictionary<TKey, TabPicture> _pictures = [];
        private readonly HashSet<TKey> _seen = [];
        private readonly List<TKey> _order = [];
        private readonly List<TKey> _gone = [];
        private readonly Signal<float> _ratio = Signal.Create(RatioOf(tree, host, selected));

        // Where the pictures' images are; the host may be freed before they are given back.
        private readonly TextureCache _images = tree.WindowOfPart(host).Images;
        private IStackPages<TKey>? _stack;

        // What the pictures were last drawn for, whose change makes them all stale.
        private Size _content;
        private float _windowScale;
        private Color _background;

        // The picture's size, and its scale: from the content's logical pixels to the image's.
        private int _width;
        private int _height;
        private float _scale;

        // Whether this frame drew the selected tab's picture with the due ones, and how long it last took.
        private bool _liveDrawn;
        private TimeSpan _liveTime;

        /// <summary>
        /// Gets or sets the box the cards scroll in.
        /// </summary>
        public NodeHandle Viewport { get; set; }

        /// <summary>
        /// Takes the items: a new one gets a picture to draw, and the picture of one that left is let go.
        /// </summary>
        /// <param name="list">The items.</param>
        /// <param name="key">The key of an item.</param>
        public void Take(IReadOnlyList<T> list, Func<T, TKey> key)
        {
            _order.Clear();
            _seen.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                TKey k = key(list[i]);
                _order.Add(k);
                _ = _seen.Add(k);
                if (!_pictures.ContainsKey(k))
                {
                    _pictures[k] = new TabPicture();
                }
            }

            foreach (KeyValuePair<TKey, TabPicture> pair in _pictures)
            {
                if (!_seen.Contains(pair.Key))
                {
                    _gone.Add(pair.Key);
                    Release(pair.Value);
                }
            }

            foreach (TKey k in _gone)
            {
                _ = _pictures.Remove(k);
            }

            _gone.Clear();
        }

        /// <summary>
        /// Returns whether an item has a key.
        /// </summary>
        /// <param name="k">The key.</param>
        /// <returns>Whether one has it.</returns>
        public bool Holds(TKey k) => _pictures.ContainsKey(k);

        /// <summary>
        /// Returns the picture of a tab.
        /// </summary>
        /// <param name="k">The key of an item.</param>
        /// <returns>The picture.</returns>
        public TabPicture PictureOf(TKey k) => _pictures[k];

        /// <summary>
        /// Makes the element that shows a picture: of the content's ratio, left out of the accessibility tree (question K).
        /// </summary>
        /// <param name="picture">The picture.</param>
        /// <returns>The element.</returns>
        public Element Thumbnail(TabPicture picture)
        {
            Element element = Box()
                .Draw(
                    (context, bounds) =>
                    {
                        if (picture.Image.IsNone || bounds.Width <= 0 || bounds.Height <= 0)
                        {
                            return;
                        }

                        // Over the whole box from its top left, the rest cut (question J; libadwaita's adw-tab-view.c lines 1001 to 1033).
                        float cover = Math.Max(bounds.Width / picture.Width, bounds.Height / picture.Height);
                        var part = new Vector4(0, 0, Math.Min(picture.Width, bounds.Width / cover), Math.Min(picture.Height, bounds.Height / cover));
                        context.DrawImage(bounds.X, bounds.Y, bounds.Width, bounds.Height, picture.Image, part);
                    }
                );
            NodeHandle node = element.Node;
            tree.SetPartAccessibility(node, Roles.Excluded);
            _ = Effect.Create(() =>
            {
                float ratio = _ratio.Get();
                tree.SetStyle(node, tree.WrittenStyleOf(node) with { AspectRatio = ratio });
            });
            return element;
        }

        /// <inheritdoc/>
        public void DrawDue(WindowFrames frames)
        {
            _liveDrawn = false;
            if (!Measure(frames) || _stack!.IsMoving)
            {
                return;
            }

            IStackPages<TKey> stack = _stack;
            long start = tree.WindowOfPart(host).Time.GetTimestamp();
            bool hasLive = stack.TryGetShown(out TKey live);
            bool left = false;
            bool shown = true;
            int drawn = 0;
            bool dropped = false;
            if (hasLive && _pictures.TryGetValue(live, out TabPicture? first) && first.Stale)
            {
                dropped = !Draw(frames, first);
                _liveDrawn = true;
                _liveTime = tree.WindowOfPart(host).Time.GetElapsedTime(start);
            }

            // The selected tab's, drawn at the end of a frame that did not draw it here, has its part of the frame's time.
            TimeSpan budget = _liveDrawn ? Budget : Budget - _liveTime;

            // The cards in view first, then the others, each in the items' order (question F).
            try
            {
                for (int pass = 0; pass < 2 && !left; pass++)
                {
                    foreach (TKey k in _order)
                    {
                        TabPicture picture = _pictures[k];
                        if (
                            !picture.Stale
                            || picture.Dropped
                            || (hasLive && EqualityComparer<TKey>.Default.Equals(k, live))
                            || !stack.HasPage(k)
                            || (pass == 0 && !overview.IsInView(k, Viewport))
                        )
                        {
                            continue;
                        }

                        if (drawn > 0 && tree.WindowOfPart(host).Time.GetElapsedTime(start) >= budget)
                        {
                            left = true;
                            break;
                        }

                        if (shown && hasLive)
                        {
                            stack.SetInLayout(live, inLayout: false);
                        }

                        shown = false;
                        stack.SetInLayout(k, inLayout: true);
                        try
                        {
                            frames.LayOutForPicture();
                            dropped |= !Draw(frames, picture);
                        }
                        finally
                        {
                            stack.SetInLayout(k, inLayout: false);
                        }

                        drawn++;
                    }
                }
            }
            finally
            {
                if (!shown && hasLive)
                {
                    stack.SetInLayout(live, inLayout: true);
                }
            }

            // With the content as it was: what the looks read may change the tree.
            if (drawn > 0 || _liveDrawn)
            {
                foreach (TKey k in _order)
                {
                    TabPicture picture = _pictures[k];
                    picture.Has.Set(!picture.Image.IsNone);
                }
            }

            // A picture the renderer dropped is not a reason to ask for a frame: one over a buffer's limit would ask for frames without
            // end.
            if (left && !dropped)
            {
                tree.WindowOfPart(host).NoteWork();
            }
        }

        /// <inheritdoc/>
        public void DrawLive(WindowFrames frames)
        {
            // A stale one waits for DrawDue, which draws it once the stack is still and tells its card.
            if (
                !_liveDrawn
                && _stack is { } stack
                && _width > 0
                && tree.Nodes.IsAlive(stack.Box)
                && stack.TryGetShown(out TKey live)
                && _pictures.TryGetValue(live, out TabPicture? picture)
                && !picture.Stale
            )
            {
                long start = tree.WindowOfPart(host).Time.GetTimestamp();
                _ = Draw(frames, picture);
                _liveTime = tree.WindowOfPart(host).Time.GetElapsedTime(start);
            }
        }

        /// <inheritdoc/>
        public void PicturesLost()
        {
            // Each card shows as before its first picture, with no image to draw, and is drawn again as at the opening, in the
            // frames' budget (design §5.0.2, "木の絵").
            foreach (TabPicture picture in _pictures.Values)
            {
                Release(picture);
                picture.Stale = true;
                picture.Has.Set(false);
            }

            tree.WindowOfPart(host).NoteWork();
        }

        /// <summary>
        /// Lets every picture go: the overview closed.
        /// </summary>
        public void Dispose()
        {
            foreach (TabPicture picture in _pictures.Values)
            {
                Release(picture);
            }

            _pictures.Clear();
        }

        // The ratio of the content before the overview's first frame, which the cards are first laid out with.
        private static float RatioOf(UiTree tree, NodeHandle host, Signal<TKey> selected)
        {
            NodeHandle box = StackPages.Find<TKey>(tree, host, selected)?.Box ?? host;
            Rect rect = tree.Nodes.GetRef(box).Layout.Rect;
            return rect.Width > 0 && rect.Height > 0 ? rect.Width / rect.Height : 16f / 9;
        }

        // Finds the stack, once for each opening, and the size and the scale of the pictures; returns whether there is something to draw.
        private bool Measure(WindowFrames frames)
        {
            if (_stack is null || !tree.Nodes.IsAlive(_stack.Box))
            {
                _stack = StackPages.Find<TKey>(tree, host, selected);
                _content = default;
            }

            if (_stack is null)
            {
                return false;
            }

            Rect rect = tree.Nodes.GetRef(_stack.Box).Layout.Rect;
            var content = new Size(rect.Width, rect.Height);
            if (content.Width <= 0 || content.Height <= 0)
            {
                _width = 0;
                return false;
            }

            if (content != _content || frames.Scale != _windowScale || frames.ClearColor != _background)
            {
                (_content, _windowScale, _background) = (content, frames.Scale, frames.ClearColor);
                Size size = TabOverviewLayout.PictureSize(content);

                // A content far from any ratio of a window would pass the longest side of a texture.
                float scale = Math.Min(_windowScale, TextureCache.MaxSide / Math.Max(size.Width, size.Height));
                _width = Math.Max(1, (int)MathF.Ceiling(size.Width * scale));
                _height = Math.Max(1, (int)MathF.Ceiling(size.Height * scale));
                _scale = scale * size.Width / content.Width;
                _ratio.Set(content.Width / content.Height);
                foreach (TabPicture picture in _pictures.Values)
                {
                    picture.Stale = true;
                    picture.Dropped = false;
                }
            }

            return true;
        }

        // Draws the stack's box, with the child laid out in it, into a picture. Another size takes another image, and the old one, shown
        // until now, is let go. A picture the renderer could not hold (a GPU buffer over its limit, design §5.0.2) keeps the one it
        // showed and stays stale, so a later frame draws it again. Returns whether it was drawn.
        private bool Draw(WindowFrames frames, TabPicture picture)
        {
            ImageHandle old = picture.Image;
            bool resized = old.IsNone || picture.Width != _width || picture.Height != _height;
            ImageHandle image = resized ? _images.Reserve(_width, _height) : old;
            bool drawn;
            try
            {
                drawn = frames.Capture(_stack!.Box, image, _scale);
            }
            catch when (resized)
            {
                _images.Release(image);
                throw;
            }

            if (!drawn)
            {
                if (resized)
                {
                    _images.Release(image);
                }

                picture.Stale = true;
                picture.Dropped = true;
                return false;
            }

            (picture.Image, picture.Width, picture.Height, picture.Stale, picture.Dropped) = (image, _width, _height, false, false);
            if (resized && !old.IsNone)
            {
                _images.Release(old);
            }

            return true;
        }

        private void Release(TabPicture picture)
        {
            if (!picture.Image.IsNone)
            {
                _images.Release(picture.Image);
                picture.Image = default;
            }
        }
    }
}
