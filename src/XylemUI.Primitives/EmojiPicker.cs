using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The emoji picker (design §13.1, "絵文字の選択").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes an emoji picker (design §13.1, "絵文字の選択"): a search field over a grid of Unicode's emoji in its groups, with the ones
    /// picked before first. The search looks in the names and the search words of the window's language and of English. A click,
    /// Enter, or Space on an emoji picks it. One that has skin tones shows them in a small list at a press of the right button, at
    /// a long press of a touch or a pen, and at the application key or Shift+F10. A row of buttons under the grid goes to the groups; Tab stops in it once, and the
    /// arrows, Home, and End walk it. An emoji the fonts do not draw is not listed. The names are in the app's binary for the
    /// locales the app declares, and an app with no picker has none of them.
    /// </summary>
    /// <param name="onPick">What runs with the emoji picked. The picker stays: a popup around it is the app's to close.</param>
    /// <param name="options">The emoji picked before and the looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The column of the field, the grid, and the row of groups; the grid takes the height the column has left.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element EmojiPicker(Action<string> onPick, EmojiPickerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(onPick);
        RequireScope(nameof(EmojiPicker));
        return new EmojiPickerState(onPick, options ?? new EmojiPickerOptions()).Build();
    }

    // One picker: the query, the items shown, and the emoji picked before. An item is a number: an emoji's index in EmojiTable, or,
    // for one picked before, FirstRecent and the index and the skin tone, so that an emoji in both places is two items.
    private sealed partial class EmojiPickerState(Action<string> onPick, EmojiPickerOptions options)
    {
        private const float CellSize = 40;
        private const int FirstRecent = EmojiTable.Count;
        private const int RecentGroup = -1;

        // The emoji checked in each turn after the first frame, which checks the ones that show (ListWhatShows).
        private const int CheckedAtOnce = 160;
        private const int Tones = EmojiTable.ToneCount + 1;

        private readonly Signal<string> _query = Signal.Create(string.Empty);
        private readonly Signal<bool> _noMatch = Signal.Create(false);
        private readonly Signal<IReadOnlyList<int>> _shown = Signal.Create<IReadOnlyList<int>>([]);

        // The number of emoji the list is made of: those that show in the first frame, then all of them.
        private readonly Signal<int> _listed = Signal.Create(0);
        private readonly EmojiPickerDress? _dress = options.Dress;
        private readonly EmojiSearch _search = new();
        private readonly bool[] _matches = new bool[EmojiTable.Count];
        private readonly List<int> _items = new(EmojiTable.Count);
        private readonly List<int> _recent = [];

        // The one flyout of the skin tones, open against the cell that asked for it.
        private readonly Signal<bool> _tonesOpen = Signal.Create(false);
        private PopupBlock _tones = null!;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private UiTree _tree = null!;
        private TextLanguage _language;

        public Element Build()
        {
            _strings = PrimitiveStrings.Use();
            var field = new SearchFieldOptions { Placeholder = _strings.Get().EmojiPickerSearchHint, FieldMade = NameSearch };
            Element search = _dress?.Search?.Invoke(_query, field) ?? SearchField(_query, field);
            _tree = search.Tree!;
            _language = _tree.Text is null ? default : _tree.DefaultTextLanguage(out _, out _);
            TakeRecent();
            _ = Effect.Create(Filter);
            CheckTheRest();
            _tones = SharedFlyout(_tree, _tonesOpen, () => _grid.TryRowAt(_tones.Anchor, out int item, out _) ? ToneList(IndexOf(item)) : Box());
            _grid = new GroupedListBoxState<int, int, int>(
                _shown,
                static item => item,
                new SelectionModel<int>(SelectionMode.None),
                Cell,
                GroupOfItem,
                GroupHeader,
                new ListBoxOptions<int, int> { OnInvoke = Invoke, ScrollBars = _dress?.ScrollBars }
            );
            Element grid = WithTones(_grid.Tiled(new TileLayout { MinTileExtent = CellSize, TileExtent = CellSize }).Build());
            _tree.SetStyle(grid.Node, _tree.Nodes.GetRef(grid.Node).Layout.Style with { FlexGrow = 1, MinHeight = Length.Px(0) });

            ListWhatShows(_tree.ScrollStateOf(grid.Node) ?? throw new InvalidOperationException("The grid does not scroll."));

            // The text shown while nothing matches, which assistive technology reads politely as it appears, as a property grid's.
            Element empty = Elements.Text(() => _noMatch.Get() ? _strings.Get().NoResultsFound : string.Empty);
            _dress?.Empty?.Invoke(empty);
            _tree.SetPartAccessibility(empty.Node, new AccessibilityInfo { Live = SemanticsLive.Polite });
            _ = Effect.Create(() => ThemeLayout.Show(empty, _noMatch.Get()));
            return Column(search, empty, grid, GroupRow());
        }

        private static int RecentItem(int index, int tone) => FirstRecent + (index * Tones) + tone;

        private static int IndexOf(int item) => item >= FirstRecent ? (item - FirstRecent) / Tones : item;

        private static int GroupOfItem(int item) => item >= FirstRecent ? RecentGroup : EmojiTable.GroupOf(item);

        private static int ToneOf(int item) => item >= FirstRecent ? (item - FirstRecent) % Tones : 0;

        // The app's saved emoji: one saved elsewhere may be of a newer Unicode, or one these fonts do not draw.
        private void TakeRecent()
        {
            foreach (string emoji in options.Recent)
            {
                if (_recent.Count == options.MaxRecent)
                {
                    return;
                }

                if (
                    EmojiTable.TryFind(emoji, out int index, out int tone)
                    && EmojiFonts.IsDrawn(_tree.Text, emoji, _language)
                    && !_recent.Contains(RecentItem(index, tone))
                )
                {
                    _recent.Add(RecentItem(index, tone));
                }
            }
        }

        private void NameSearch(Element field)
        {
            UiTree tree = field.Tree!;
            NodeHandle node = field.Node;
            _ = Effect.Create(() =>
            {
                string name = _strings.Get().EmojiPickerSearchHint;
                AccessibilityInfo own = tree.PartAccessibilityOf(node) ?? Roles.Edit;
                tree.SetPartAccessibility(node, own with { Name = name });
            });
        }

        // The emoji that match the query, in the list's order. The ones picked before come first while nothing is typed: a search
        // shows each emoji once. One picked now joins them when the query changes next, so that no cell moves under the pointer.
        private void Filter()
        {
            bool searching = _search.Find(_query.Get(), _strings.Get().EmojiNames, _matches);
            ReadOnlySpan<bool> drawn = EmojiFonts.Drawn(_tree.Text, _language, _listed.Get());
            _items.Clear();
            if (!searching)
            {
                _items.AddRange(_recent);
            }

            for (int i = 0; i < drawn.Length; i++)
            {
                if (_matches[i] && drawn[i])
                {
                    _items.Add(i);
                }
            }

            _noMatch.Set(searching && _items.Count == 0);
            int present = searching || drawn.Length == EmojiTable.Count ? 0 : AllGroups;
            foreach (int item in _items)
            {
                present |= 1 << (GroupOfItem(item) + 1);
            }

            _present.Set(present);
            if (!_shown.Peek().SequenceEqual(_items))
            {
                // The cell the skin tones are open against may leave with the items.
                _tonesOpen.Set(false);
                _shown.Set(_items.ToArray());
            }
        }

        // Lists the emoji that show, and at most a row more, as soon as the layout of the first frame gives the grid's size: an effect
        // on the viewport that changes the tree has the frame lay out again before it draws (design §3.4.1). A heading takes the place
        // of a part of a row, so the rows the grid's height has room for are one more than show. The rows a list keeps past its window
        // come with the rest.
        private void ListWhatShows(ScrollState scroll) =>
            _ = Effect.Create(() =>
            {
                Size viewport = scroll.Viewport.Get();
                if (_listed.Peek() == EmojiTable.Count || viewport.Width <= 0 || viewport.Height <= 0)
                {
                    return;
                }

                int columns = Math.Max(1, (int)(viewport.Width / CellSize));
                int cells = columns * (int)MathF.Ceiling(viewport.Height / CellSize);
                int missing = cells - ((_recent.Count + columns - 1) / columns * columns);
                int listed = 0;
                while (missing > 0 && listed < EmojiTable.Count)
                {
                    ReadOnlySpan<bool> drawn = EmojiFonts.Drawn(_tree.Text, _language, Math.Min(listed + missing, EmojiTable.Count));
                    int end = Math.Min(listed + missing, EmojiTable.Count);
                    missing -= drawn[listed..end].Count(true);
                    listed = end;
                }

                _listed.Set(Math.Max(_listed.Peek(), listed));
            });

        // Checks the fonts of the emoji after the first ones, a part in each turn of the UI thread, and then lists them, once.
        private void CheckTheRest()
        {
            if (EmojiFonts.Drawn(_tree.Text, _language, 0).Length == EmojiTable.Count || SynchronizationContext.Current is not { } ui)
            {
                _listed.Set(EmojiTable.Count);
                return;
            }

            bool closed = false;
            Scope.OnCleanup(() => closed = true);
            SendOrPostCallback check = null!;
            check = state =>
            {
                if (closed)
                {
                    return;
                }

                int known = EmojiFonts.Drawn(_tree.Text, _language, 0).Length;
                if (known < EmojiTable.Count)
                {
                    _ = EmojiFonts.Drawn(_tree.Text, _language, known + CheckedAtOnce);
                    ui.Post(check, null);
                }
                else if (_listed.Peek() < EmojiTable.Count)
                {
                    // A group's button pressed before its group was listed goes there in the turn after.
                    _listed.Set(EmojiTable.Count);
                    ui.Post(check, null);
                }
                else if (_waiting is { } group)
                {
                    GoTo(group);
                }
            };
            ui.Post(check, null);
        }

        private Element GroupHeader(int group)
        {
            Element text = Elements.Text(() => GroupName(group));
            return _dress?.Header?.Invoke(text) ?? text;
        }

        private Element Cell(ListRowLook<int> look)
        {
            int item = look.Item.Get();
            int index = IndexOf(item);
            Element cell = Look(index, ToneOf(item));
            if (EmojiTable.TonesOf(index) != EmojiTones.None)
            {
                _tones.AddAnchor(cell.Node);
            }

            return cell;
        }

        // A cell with an emoji in its middle, named in the window's language. What the cell shows is left out of the accessibility
        // tree, which would read the emoji's own name after it.
        private Element Look(int index, int tone)
        {
            string text = EmojiTable.TextOf(index, tone);
            Element content = options.Cell?.Invoke(text) ?? Elements.Text(text);
            _tree.SetPartAccessibility(content.Node, Roles.Excluded);
            Element cell = Row(content).AlignItems(AlignItems.Center).JustifyContent(JustifyContent.Center);
            NodeHandle node = cell.Node;
            _ = Effect.Create(() => _tree.SetAccessibility(node, new AccessibilityInfo { Name = _strings.Get().EmojiNames.NameOf(index, tone) }));
            _dress?.Cell?.Invoke(cell);
            return cell;
        }

        // The skin tones of an emoji open from its cell as a context menu does: at the up of the right button, the up of the
        // application key, and the action of Shift+F10; a touch or a pen opens them by a long press. Assistive technology sees a cell
        // that expands. The picker has one flyout and one set of handlers, on the grid, so that a cell made while the grid scrolls
        // makes none.
        private Element WithTones(Element grid)
        {
            _ = new LongPress(grid, node => OpenTones(node));
            return grid.On(PointerEventKind.Up, EventPhase.Bubble, (in PointerEvent e) =>
                {
                    if (e.Button == PointerButton.Right && OpenTones(e.TargetNode))
                    {
                        e.StopPropagation();
                    }
                })
                .OnAction<MenuActions.OpenContextMenu>(
                    (in ActionEvent<MenuActions.OpenContextMenu> e) =>
                    {
                        if (!OpenTones(e.TargetNode))
                        {
                            e.Propagate();
                        }
                    }
                )
                .On(KeyEventKind.Up, EventPhase.Bubble, (in KeyEvent e) =>
                {
                    if (IsMenuKeyUp(e) && OpenTones(e.TargetNode))
                    {
                        e.StopPropagation();
                    }
                });
        }

        // The release of a long press that opened the skin tones is a click on the cell under them, which picks nothing.
        private void Invoke(int item)
        {
            if (!_tonesOpen.Peek())
            {
                Pick(IndexOf(item), ToneOf(item));
            }
        }

        // Opens the skin tones of the cell a node is in, when it has them.
        private bool OpenTones(NodeHandle node)
        {
            if (!_grid.TryRowAt(node, out int item, out NodeHandle cell) || EmojiTable.TonesOf(IndexOf(item)) == EmojiTones.None)
            {
                return false;
            }

            _tones.OpenAt(cell);
            return true;
        }

        private Element ToneList(int index)
        {
            var tones = new List<int>(EmojiTable.ToneCount);
            for (int tone = 1; tone <= EmojiTable.ToneCount; tone++)
            {
                if (EmojiFonts.IsDrawn(_tree.Text, EmojiTable.TextOf(index, tone), _language))
                {
                    tones.Add(tone);
                }
            }

            Element list = GridView(
                    Signal.Create<IReadOnlyList<int>>(tones),
                    static tone => tone,
                    new SelectionModel<int>(SelectionMode.None),
                    look => Look(index, look.Item.Get()),
                    new TileLayout { Columns = EmojiTable.ToneCount, TileExtent = CellSize },
                    new ListBoxOptions<int, int>
                    {
                        OnInvoke = tone =>
                        {
                            _tonesOpen.Set(false);
                            Pick(index, tone);
                        },
                    }
                )
                .Width(CellSize * EmojiTable.ToneCount)
                .Height(CellSize);
            return options.Panel?.Invoke(list) ?? list;
        }

        private void Pick(int index, int tone)
        {
            int item = RecentItem(index, tone);
            _ = _recent.Remove(item);
            _recent.Insert(0, item);
            if (_recent.Count > options.MaxRecent)
            {
                _recent.RemoveAt(_recent.Count - 1);
            }

            string emoji = EmojiTable.TextOf(index, tone);
            onPick(emoji);
            options.OnUsed?.Invoke(emoji);
        }
    }
}
