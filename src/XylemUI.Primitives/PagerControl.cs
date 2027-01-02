using System.Globalization;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// What a theme lays on the parts a pager control makes itself (design §13.1, "The navigation group", "PagerControl").
/// </summary>
internal sealed class PagerControlDress
{
    /// <summary>Gets what takes a button that goes to an end or a page next to the selected one, and its content.</summary>
    public required Action<Element, Element> Edge { get; init; }

    /// <summary>Gets what makes the number box of the page, in place of the primitive's.</summary>
    public required Func<Signal<double?>, NumberBoxOptions, Element> NumberBox { get; init; }

    /// <summary>Gets what makes the select of the page from its value, its pages, and what draws a page, in place of the primitive's.</summary>
    public required Func<Signal<int>, IReadOnlySignal<IReadOnlyList<int>>, Func<int, Element>, Element> Select { get; init; }

    /// <summary>Gets what takes the text "Page [field] of N".</summary>
    public required Action<Element> Text { get; init; }

    /// <summary>Gets what takes the row of page buttons.</summary>
    public required Action<Element> Panel { get; init; }
}

/// <content>
/// The pager control (design §13.1, "The navigation group", "PagerControl").
/// </content>
public static partial class Primitive
{
    // The number of pages from which Auto shows a number box in place of a select (WinUI's c_AutoDisplayModeNumberOfPagesThreshold,
    // PagerControl.cpp line 57).
    private const int PagerAutoThreshold = 10;

    // The pages a select offers while the number of pages is not known, and how many it adds when the selected page reaches the
    // last of them (WinUI's c_infiniteModeComboBoxItemsIncrement, PagerControl.cpp line 58, which WinUI fills to once and does not
    // add to, lines 405 to 411).
    private const int PagerUnknownSelectPages = 100;

    // The key of the part between a pager control's buttons for each display mode, made once, so that a new number of pages that
    // keeps the mode allocates no key.
    private static readonly IReadOnlyList<PagerDisplayMode>[] PagerModeKeys =
    [
        [PagerDisplayMode.Auto],
        [PagerDisplayMode.Select],
        [PagerDisplayMode.NumberBox],
        [PagerDisplayMode.ButtonPanel],
    ];

    /// <summary>
    /// Makes a pager control (design §13.1, "The navigation group", "PagerControl"; WinUI's PagerControl): the buttons that go to
    /// the first page and the page before, the page, and the buttons that go to the page after and the last page. The page shows by
    /// <see cref="PagerControlOptions.DisplayMode"/>: a select or a number box of the page in the text "Page [field] of N" of the
    /// window's language, the field placed where the language's text puts it (the text "Page [field]" while the number of pages is
    /// not known), or a row of a button for each page, which leaves out the pages far from the selected one from 8 pages on ("1 2 3
    /// 4 5 … 10"). A button at the end it goes to is disabled; <see cref="PagerEdgeButton.HiddenOnEdge"/> also takes its opacity,
    /// and <see cref="PagerEdgeButton.Hidden"/> makes no button. In the row of page buttons, a press, Enter, and Space select a
    /// page; Tab stops once in the row, coming from outside it at the selected page's button, and the left and the right arrows
    /// move only the focus and stop at the ends, where the key goes on to the ancestors (<see cref="PagerActions"/>,
    /// <see cref="PrimitiveKeyBindings.PagerControlContext"/>). A selected page past the last is set back to the last page, and one
    /// below 0 to 0, as WinUI's PagerControl does (PagerControl.cpp lines 281 to 288 and 313 to 325). Assistive technology reads
    /// the four buttons as buttons named "First page", "Previous page", "Next page", and "Last page", the field by its own role
    /// named "Page" with the page as its value, and the row of page buttons as a list named "Pager" whose page buttons are list
    /// items that can be selected, at their pages' places; the places pages are left out at are not read. It has no look of its
    /// own: the select and the number box keep theirs, and <paramref name="options"/> gives the page buttons' and the buttons'
    /// content.
    /// </summary>
    /// <param name="pageCount">The number of pages; -1 when it is not known, when the next button never stops.</param>
    /// <param name="selected">The selected page, from 0, written both ways.</param>
    /// <param name="options">The settings; the defaults when <see langword="null"/>.</param>
    /// <returns>The pager.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A value of <paramref name="options"/> is not one of its type's.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element PagerControl(IReadOnlySignal<int> pageCount, Signal<int> selected, PagerControlOptions? options = null) =>
        PagerControl(pageCount, selected, options, dress: null);

    /// <summary>
    /// Makes a pager control whose own parts <paramref name="dress"/> lays a look on.
    /// </summary>
    /// <param name="pageCount">The number of pages; -1 when it is not known.</param>
    /// <param name="selected">The selected page.</param>
    /// <param name="options">The settings; the defaults when <see langword="null"/>.</param>
    /// <param name="dress">What a theme lays on the pager's own parts; <see langword="null"/> for none.</param>
    /// <returns>The pager.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A value of <paramref name="options"/> is not one of its type's.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    internal static Element PagerControl(IReadOnlySignal<int> pageCount, Signal<int> selected, PagerControlOptions? options, PagerControlDress? dress)
    {
        ArgumentNullException.ThrowIfNull(pageCount);
        ArgumentNullException.ThrowIfNull(selected);
        options ??= new PagerControlOptions();
        if (
            options.DisplayMode
            is not (PagerDisplayMode.Auto or PagerDisplayMode.Select or PagerDisplayMode.NumberBox or PagerDisplayMode.ButtonPanel)
        )
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.DisplayMode, "The display mode is not a value of PagerDisplayMode.");
        }

        ReadOnlySpan<PagerEdgeButton> edges = [options.FirstButton, options.PreviousButton, options.NextButton, options.LastButton];
        foreach (PagerEdgeButton button in edges)
        {
            if (button is not (PagerEdgeButton.Visible or PagerEdgeButton.HiddenOnEdge or PagerEdgeButton.Hidden))
            {
                throw new ArgumentOutOfRangeException(nameof(options), button, "A pager control's button is Visible, HiddenOnEdge, or Hidden.");
            }
        }

        RequireScope(nameof(PagerControl));
        UiTree tree = UiWindow.Current?.Tree
            ?? throw new InvalidOperationException("PagerControl is made while a window's root function runs; no window is current.");
        return new PagerControlState(tree, pageCount, selected, options, dress).Build();
    }

    /// <summary>
    /// The pages a pager control's row of page buttons shows, and the places it leaves pages out at (<see cref="Gap"/>), for the
    /// number of pages and the selected page (WinUI's UpdateNumberPanel, PagerControl.cpp lines 524 to 680, with
    /// ButtonPanelAlwaysShowFirstLastPageIndex at its default, true).
    /// </summary>
    internal static class PagerPanel
    {
        /// <summary>
        /// The entry of the first place pages are left out at; the second is one less.
        /// </summary>
        public const int Gap = -1;

        /// <summary>
        /// Gets the entries of the row: the pages, from 0, and the places pages are left out at.
        /// </summary>
        /// <param name="pages">The number of pages, or -1 when it is not known.</param>
        /// <param name="selected">The selected page.</param>
        /// <returns>The entries, in their order.</returns>
        public static int[] Entries(int pages, int selected)
        {
            if (pages < 0)
            {
                // 1 2 3 4 5, or 1 … x-1 x x+1 (UpdateNumberOfPanelCollectionInfiniteItems, lines 560 to 581).
                return selected < 3 ? [0, 1, 2, 3, 4] : [0, Gap, selected - 1, selected, selected + 1];
            }

            if (pages < 8)
            {
                int[] all = new int[pages];
                for (int i = 0; i < pages; i++)
                {
                    all[i] = i;
                }

                return all;
            }

            if (selected < 4)
            {
                // 1 2 3 4 5 … n (UpdateNumberPanelCollectionStartWithEllipsis).
                return [0, 1, 2, 3, 4, Gap, pages - 1];
            }

            if (selected >= pages - 4)
            {
                // 1 … n-4 n-3 n-2 n-1 n (UpdateNumberPanelCollectionEndWithEllipsis).
                return [0, Gap, pages - 5, pages - 4, pages - 3, pages - 2, pages - 1];
            }

            // 1 … x-1 x x+1 … n (UpdateNumberPanelCollectionCenterWithEllipsis).
            return [0, Gap, selected - 1, selected, selected + 1, Gap - 1, pages - 1];
        }

        /// <summary>
        /// Gets the key of the shape of the entries: two selections with the same key have the same entries.
        /// </summary>
        /// <param name="pages">The number of pages, or -1.</param>
        /// <param name="selected">The selected page.</param>
        /// <returns>The key.</returns>
        public static int Shape(int pages, int selected)
        {
            if (pages < 0)
            {
                return selected < 3 ? -1 : selected;
            }

            if (pages < 8 || selected < 4)
            {
                return -1;
            }

            return selected >= pages - 4 ? -2 : selected;
        }
    }

    /// <summary>
    /// One pager control: its buttons, the field or the row of page buttons, and the entries of the row by their shapes.
    /// </summary>
    /// <param name="tree">The tree the pager is made in.</param>
    /// <param name="pageCount">The number of pages, or -1.</param>
    /// <param name="selected">The selected page.</param>
    /// <param name="options">The settings.</param>
    /// <param name="dress">What a theme lays on the pager's own parts.</param>
    private sealed class PagerControlState(
        UiTree tree,
        IReadOnlySignal<int> pageCount,
        Signal<int> selected,
        PagerControlOptions options,
        PagerControlDress? dress
    )
    {
        private readonly IReadOnlySignal<PrimitiveStrings> _strings = PrimitiveStrings.Use();

        // The entries of the row of page buttons by their shapes, for the number of pages they were made for: the row is given the same
        // array again while the shape stays, so that a selection within it allocates nothing.
        private readonly Dictionary<int, int[]> _entries = [];
        private readonly Dictionary<int, NodeHandle> _buttons = [];

        // The page buttons' values, by their pages and whether they are selected.
        private readonly Dictionary<int, AccessibilityInfo> _infoOn = [];
        private readonly Dictionary<int, AccessibilityInfo> _infoOff = [];
        private int _entriesPages = int.MinValue;
        private PagerRow _row = null!;
        private Computed<int[]> _panel = null!;
        private AccessibilityInfo? _listInfo;
        private int _listInfoPages = int.MinValue;
        private PrimitiveStrings? _listInfoStrings;

        private enum Edge : byte
        {
            First,
            Previous,
            Next,
            Last,
        }

        public Element Build()
        {
            _ = Effect.Create(KeepInRange);
            var parts = new List<Element>(5);
            AddEdge(parts, Edge.First, options.FirstButton);
            AddEdge(parts, Edge.Previous, options.PreviousButton);
            parts.Add(Middle());
            AddEdge(parts, Edge.Next, options.NextButton);
            AddEdge(parts, Edge.Last, options.LastButton);
            return Row(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(parts));
        }

        // Reads a signal without making the running computation depend on it.
        private static TValue Untracked<TValue>(IReadOnlySignal<TValue> signal)
        {
            Computation? running = ReactiveRuntime.Current;
            ReactiveRuntime.Current = null;
            try
            {
                return signal.Get();
            }
            finally
            {
                ReactiveRuntime.Current = running;
            }
        }

        // A selected page past the last goes back to the last, and one below 0 to 0 (WinUI's OnNumberOfPagesChanged and
        // OnSelectedPageIndexChange, PagerControl.cpp lines 281 to 288 and 313 to 325).
        private void KeepInRange()
        {
            int pages = pageCount.Get();
            int at = selected.Get();
            if (pages > 0 && at > pages - 1)
            {
                selected.Set(pages - 1);
            }
            else if (at < 0)
            {
                selected.Set(0);
            }
        }

        // How the page shows now: Auto is a select below 10 pages, else a number box.
        private PagerDisplayMode ModeOf(int pages) =>
            options.DisplayMode != PagerDisplayMode.Auto ? options.DisplayMode
            : pages >= 0 && pages < PagerAutoThreshold ? PagerDisplayMode.Select
            : PagerDisplayMode.NumberBox;

        // The part between the buttons: made again only when the mode changes. A field is kept when the number of pages changes, and
        // its range, its options, and the text around it follow, so that what is typed in it and its focus stay (WinUI's
        // OnNumberOfPagesChanged, PagerControl.cpp lines 281 to 311, and design §13.1, "PagerControl", question 20 of PR #1504).
        private Element Middle()
        {
            if (options.DisplayMode == PagerDisplayMode.ButtonPanel)
            {
                return Panel();
            }

            Computed<IReadOnlyList<PagerDisplayMode>> key = Computed.Create(() => PagerModeKeys[(int)ModeOf(pageCount.Get())]);
            return Row().For(key, static k => k, Field);
        }

        // The text "Page [field] of N" with the field placed where the window's language puts it, "Page [field]" while the number of
        // pages is not known (design §13.1, "PagerControl", Q24, and question 9 of PR #1352).
        private Element Field(IReadOnlySignal<PagerDisplayMode> key)
        {
            Element field = Untracked(key) == PagerDisplayMode.Select ? SelectField() : NumberField();
            IReadOnlySignal<PrimitiveStrings> strings = _strings;
            IReadOnlySignal<int> total = pageCount;

            // The name goes on the node that takes the focus: the select's box, the number box's text field inside its root.
            _ = new Element(tree, FirstFocusable(tree, field.Node)).Accessible(
                Computed.Create(() => new AccessibilityInfo { Name = strings.Get().PagerPageLabel })
            );
            Element sentence = Elements.Text(
                (ref NodeTextWriter text) =>
                {
                    PrimitiveStrings now = strings.Get();
                    int pages = total.Get();
                    if (pages >= 0)
                    {
                        now.PagerPageOf(ref text, field, pages);
                    }
                    else
                    {
                        now.PagerPage(ref text, field);
                    }
                }
            );
            dress?.Text(sentence);
            return sentence;
        }

        // A select of the pages, from 1, which follows the number of pages (WinUI's UpdateTemplateSettingElementLists and
        // FillComboBoxCollectionToSize, PagerControl.cpp lines 371 to 394 and 419 to 440). While the number is not known, it offers
        // 100 pages, and 100 more each time the selected page reaches the last of them, so that every page can be chosen; WinUI stops
        // at 100 (design §13.1, "PagerControl", question 21 of PR #1504).
        private Element SelectField()
        {
            IReadOnlySignal<int> total = pageCount;
            Signal<int> chosen = selected;
            Signal<int> grown = Signal.Create(PagerUnknownSelectPages);
            _ = Effect.Create(() =>
            {
                int page = chosen.Get() + 1;
                if (total.Get() < 0 && page >= grown.Peek())
                {
                    grown.Set(((page / PagerUnknownSelectPages) + 1) * PagerUnknownSelectPages);
                }
            });
            Computed<IReadOnlyList<int>> numbers = Computed.Create<IReadOnlyList<int>>(() =>
            {
                int pages = total.Get();
                return new PageNumbers(pages >= 0 ? pages : grown.Get());
            });
            Signal<int> page = Signal.Create(Untracked(selected) + 1);
            Bind(page);
            return dress?.Select(page, numbers, Number) ?? Select(page, numbers, Number);

            static Element Number(int page) => Elements.Text(page.ToString(CultureInfo.InvariantCulture));
        }

        // A number box of the page, from 1 to the number of pages, or with no top while it is not known, whose top follows the number
        // (WinUI's NumberBoxDisplay, PagerControl.xaml line 152, whose Minimum is 1, SmallChange 1, and LargeChange 5, and whose
        // Maximum OnNumberOfPagesChanged sets, PagerControl.cpp lines 299 and 307).
        private Element NumberField()
        {
            IReadOnlySignal<int> total = pageCount;
            Signal<double?> page = Signal.Create<double?>(Untracked(selected) + 1);
            Bind(page);
            var settings = new NumberBoxOptions
            {
                Range = Computed.Create(() =>
                    total.Get() is var pages and >= 0 ? new NumberBoxRange(1, Math.Max(1, pages)) : new NumberBoxRange(1, null)
                ),
                Step = 1,
                LargeStep = 5,
            };
            return dress?.NumberBox(page, settings) ?? NumberBox(page, settings);
        }

        // Writes the selected page into a select's value, from 1, and the value back into the selected page.
        private void Bind(Signal<int> field)
        {
            Signal<int> chosen = selected;
            _ = Effect.Create(() =>
            {
                int page = chosen.Get() + 1;
                if (field.Peek() != page)
                {
                    field.Set(page);
                }
            });
            _ = Effect.Create(() =>
            {
                int page = field.Get();
                if (page >= 1 && page - 1 != chosen.Peek())
                {
                    chosen.Set(page - 1);
                }
            });
        }

        // Writes the selected page into a number box's value, from 1, and the value back into the selected page; no value, or one
        // that is no page, is left as it is (WinUI's NumberBoxValueChanged, PagerControl.cpp lines 760 to 763, takes the value's
        // integer part).
        private void Bind(Signal<double?> field)
        {
            Signal<int> chosen = selected;
            _ = Effect.Create(() =>
            {
                int page = chosen.Get() + 1;
                if (field.Peek() != page)
                {
                    field.Set(page);
                }
            });
            _ = Effect.Create(() =>
            {
                if (field.Get() is { } value && value >= 1 && value <= int.MaxValue && (int)value - 1 != chosen.Peek())
                {
                    chosen.Set((int)value - 1);
                }
            });
        }

        // The row of page buttons: a list named "Pager", each button a list item that can be selected, and the places pages are left
        // out at, which take no focus and are not read.
        private Element Panel()
        {
            _row = new PagerRow(tree, SelectedButton);
            _panel = Computed.Create(() => EntriesFor(pageCount.Get(), selected.Get()));
            Computed<int[]> panel = _panel;
            Element list = Row().For(panel, static e => e, PanelEntry);
            dress?.Panel(list);
            NodeHandle node = list.Node;
            _ = Effect.Create(() => tree.SetPartAccessibility(node, ListInfo(pageCount.Get(), _strings.Get())));
            _ = Effect.Create(ShowStops);
            return _row.Attach(list, PrimitiveKeyBindings.PagerControlContext);
        }

        // The entries for the number of pages and the selected page, the same array while their shape stays.
        private int[] EntriesFor(int pages, int at)
        {
            if (pages != _entriesPages)
            {
                _entries.Clear();
                _entriesPages = pages;
            }

            int shape = PagerPanel.Shape(pages, at);
            if (!_entries.TryGetValue(shape, out int[]? entries))
            {
                entries = PagerPanel.Entries(pages, at);
                _entries[shape] = entries;
            }

            return entries;
        }

        private Element PanelEntry(IReadOnlySignal<int> entry)
        {
            int page = Untracked(entry);
            if (page < 0)
            {
                Element gap = options.EllipsisLook?.Invoke() ?? Elements.Text("…");
                tree.SetPartAccessibility(gap.Node, Roles.Excluded);
                return gap;
            }

            Signal<int> chosen = selected;
            Computed<bool> isSelected = Computed.Create(() => chosen.Get() == page);
            Element button = options.PageButton is { } make
                ? make(new PageButtonLook(page, isSelected))
                : Box(Elements.Text((page + 1).ToString(CultureInfo.InvariantCulture)));
            NodeHandle node = button.Node;
            button = button.Focusable().OnClick(() => Choose(page));
            RegisterHost(tree, node, ButtonHost.Instance);
            button = WithButtonKeys(button, acceptsEnter: true);
            _buttons[page] = node;
            _row.ItemsChanged();
            Scope.OnCleanup(() =>
            {
                if (_buttons.TryGetValue(page, out NodeHandle kept) && kept == node)
                {
                    _ = _buttons.Remove(page);
                    _row.ItemsChanged();
                }
            });
            UiTree at = tree;
            _ = Effect.Create(() =>
            {
                bool on = isSelected.Get();
                at.SetPseudoState(node, PseudoState.Selected, on);
                at.SetPartAccessibility(node, PageInfo(page, on));
            });
            return button;
        }

        // The items of the row in their order, its buttons for the entries it shows, and the button Tab stops at, set again when the
        // entries, the selection, or the nodes that can take the focus change.
        private void ShowStops()
        {
            _row.TrackItems();
            int[] entries = _panel.Get();
            _ = selected.Get();
            _row.Items.Clear();
            foreach (int entry in entries)
            {
                if (entry >= 0 && _buttons.TryGetValue(entry, out NodeHandle node))
                {
                    _row.Items.Add(node);
                }
            }

            _row.SetStops();
        }

        private NodeHandle SelectedButton() => _buttons.TryGetValue(Untracked(selected), out NodeHandle node) ? node : default;

        private void Choose(int page)
        {
            if (selected.Peek() != page)
            {
                selected.Set(page);
            }
        }

        // The values of the row: a list named "Pager", with the number of pages while it is known.
        private AccessibilityInfo ListInfo(int pages, PrimitiveStrings strings)
        {
            if (_listInfo is null || _listInfoPages != pages || !ReferenceEquals(_listInfoStrings, strings))
            {
                (_listInfoPages, _listInfoStrings) = (pages, strings);
                _listInfo = new AccessibilityInfo
                {
                    Role = SemanticsRole.List,
                    Name = strings.PagerLabel,
                    SizeOfSet = Math.Max(0, pages),
                    Orientation = SemanticsOrientation.Horizontal,
                };
            }

            return _listInfo;
        }

        // The values of a page button, made once for each page and state: a list item that can be selected, at its page's place
        // (WinUI's AppendButtonToNumberPanelList, PagerControl.cpp lines 714 to 731, gives it the page's PositionInSet); its name is its
        // content's (design §13.1, "文言": no text is added to the page buttons).
        private AccessibilityInfo PageInfo(int page, bool on)
        {
            Dictionary<int, AccessibilityInfo> infos = on ? _infoOn : _infoOff;
            if (!infos.TryGetValue(page, out AccessibilityInfo? info))
            {
                info = new AccessibilityInfo
                {
                    Role = SemanticsRole.ListItem,
                    States = on ? SemanticsStates.Selectable | SemanticsStates.Selected : SemanticsStates.Selectable,
                    PositionInSet = page + 1,
                };
                infos[page] = info;
            }

            return info;
        }

        // A button that goes to an end or a page next to the selected one, named in the window's language; at the end it goes to it is
        // disabled, and HiddenOnEdge takes its opacity there too (WinUI's UpdateOnEdgeButtonVisualStates, PagerControl.cpp lines 434 to
        // 522, and the Hidden states, PagerControl.xaml lines 29 to 33, which set the Opacity to 0 and IsEnabled to False). While the
        // number of pages is not known, the next button never stops, and there is no last button (WinUI's InfiniteItems state,
        // PagerControl.xaml lines 136 to 140).
        private void AddEdge(List<Element> parts, Edge edge, PagerEdgeButton visibility)
        {
            if (visibility == PagerEdgeButton.Hidden)
            {
                return;
            }

            (Func<Element>? icon, string glyph) = edge switch
            {
                Edge.First => (options.FirstIcon, "«"),
                Edge.Previous => (options.PreviousIcon, "‹"),
                Edge.Next => (options.NextIcon, "›"),
                _ => (options.LastIcon, "»"),
            };
            Element content = icon?.Invoke() ?? Elements.Text(glyph);
            Element button = Box(content);
            dress?.Edge(button, content);
            NodeHandle node = button.Node;
            IReadOnlySignal<PrimitiveStrings> strings = _strings;
            Computed<string> name = Computed.Create(() =>
                edge switch
                {
                    Edge.First => strings.Get().FirstPageTooltip,
                    Edge.Previous => strings.Get().PreviousPageTooltip,
                    Edge.Next => strings.Get().NextPageTooltip,
                    _ => strings.Get().LastPageTooltip,
                }
            );
            Computed<bool> atEdge = Computed.Create(() => AtEdge(edge));
            button = button.Focusable().OnClick(() => Go(edge)).Disabled(atEdge);
            RegisterHost(tree, node, ButtonHost.Instance);
            button = WithButtonKeys(button, acceptsEnter: true).Tooltip(() => Elements.Text(() => name.Get()));
            UiTree at = tree;
            _ = Effect.Create(() => at.SetPartAccessibility(node, Roles.Button with { Name = name.Get() }));
            if (visibility == PagerEdgeButton.HiddenOnEdge)
            {
                _ = Effect.Create(() => at.SetOpacity(node, atEdge.Get() ? 0 : 1));
            }

            if (edge == Edge.Last)
            {
                IReadOnlySignal<int> pages = pageCount;
                _ = Effect.Create(() => SetHidden(at, node, pages.Get() < 0));
            }

            parts.Add(button);
        }

        // Whether a button stands at the end it goes to: the first page for the first and the previous button, the last for the next
        // and the last button.
        private bool AtEdge(Edge edge)
        {
            int pages = pageCount.Get();
            int at = selected.Get();
            return edge switch
            {
                Edge.First or Edge.Previous => at <= 0,
                _ => pages >= 0 && at >= pages - 1,
            };
        }

        private void Go(Edge edge)
        {
            int pages = Untracked(pageCount);
            int at = selected.Peek();
            int to = edge switch
            {
                Edge.First => 0,
                Edge.Previous => at - 1,
                Edge.Next => at + 1,
                _ => pages - 1,
            };
            if (to >= 0 && (pages < 0 || to < pages) && to != at)
            {
                selected.Set(to);
            }
        }
    }

    // The pages 1 to a number, as a select's options, made without an array.
    private sealed class PageNumbers(int count) : IReadOnlyList<int>
    {
        public int Count => count;

        public int this[int index] => (uint)index < (uint)count ? index + 1 : throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<int> GetEnumerator()
        {
            for (int i = 0; i < count; i++)
            {
                yield return i + 1;
            }
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
