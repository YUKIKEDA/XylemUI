using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The pips pager (design §13.1, "The navigation group", "PipsPager").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a pips pager (design §13.1, "The navigation group", "PipsPager"; WinUI's PipsPager): a row of a pip for each page, and a
    /// button before and after it that goes to the page before and after when the options ask for them. A press, Enter, and Space on
    /// a pip select its page. Tab stops once in the row: coming from outside it, at the selected pip; the arrows along the row (left
    /// and right, or up and down in a vertical pager) move only the focus to the pip before or after, and stop at the ends, where the
    /// key goes on to the ancestors (<see cref="PagerActions"/>, <see cref="PrimitiveKeyBindings.PipsPagerContext"/>). With more
    /// pages than <see cref="PipsPagerOptions.MaxVisiblePips"/>, the row shows that many pips, those around the selected pip with the
    /// selected one in their middle, and those around the focused pip while the focus is on one outside them. A selected page past
    /// the last is set back to the last page, and one below 0 to 0, as WinUI's PipsPager does (PipsPager.cpp lines 418 to 430).
    /// Assistive technology reads the row as a list named "Pager" in the window's language, with the number of pages and its
    /// direction, each pip as a list item named "Page" and its number that can be selected, and the buttons as buttons named
    /// "Previous page" and "Next page". It has no look: <paramref name="pip"/> makes each pip's look, which is the pip's node, and
    /// <paramref name="options"/> the buttons' content.
    /// </summary>
    /// <param name="count">The number of pages; a number below 0 counts as 0.</param>
    /// <param name="selected">The selected page, from 0, written both ways.</param>
    /// <param name="pip">Makes the look of a pip: a node of the current tree with no parent, which the pager makes a list item that
    /// takes the focus.</param>
    /// <param name="options">The settings; the defaults when <see langword="null"/>.</param>
    /// <returns>The pager.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A button's visibility in <paramref name="options"/> is not a value of
    /// <see cref="PagerButtonVisibility"/>.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element PipsPager(IReadOnlySignal<int> count, Signal<int> selected, Func<PipLook, Element> pip, PipsPagerOptions? options = null) =>
        PipsPager(count, selected, pip, options, button: null);

    /// <summary>
    /// Makes a pips pager whose own buttons <paramref name="button"/> lays a look on.
    /// </summary>
    /// <param name="count">The number of pages.</param>
    /// <param name="selected">The selected page.</param>
    /// <param name="pip">Makes the look of a pip.</param>
    /// <param name="options">The settings; the defaults when <see langword="null"/>.</param>
    /// <param name="button">Takes the node of the button before or after the row, and its content; <see langword="null"/> for no
    /// look.</param>
    /// <returns>The pager.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A value of <paramref name="options"/> is not one of its type's.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    internal static Element PipsPager(
        IReadOnlySignal<int> count,
        Signal<int> selected,
        Func<PipLook, Element> pip,
        PipsPagerOptions? options,
        Action<Element, Element>? button
    )
    {
        ArgumentNullException.ThrowIfNull(count);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(pip);
        options ??= new PipsPagerOptions();
        CheckButton(options.PreviousButton, nameof(options));
        CheckButton(options.NextButton, nameof(options));
        RequireScope(nameof(PipsPager));
        UiTree tree = UiWindow.Current?.Tree
            ?? throw new InvalidOperationException("PipsPager is made while a window's root function runs; no window is current.");
        return new PipsPagerState(tree, count, selected, pip, options, button).Build();
    }

    private static void CheckButton(PagerButtonVisibility visibility, string name)
    {
        if (visibility is not (PagerButtonVisibility.Collapsed or PagerButtonVisibility.Visible or PagerButtonVisibility.VisibleOnPointerOver))
        {
            throw new ArgumentOutOfRangeException(name, visibility, "A pager's button is Collapsed, Visible, or VisibleOnPointerOver.");
        }
    }

    // The pages from 0 to the count, as the items of a row keyed by their places.
    private static int[] PageIndices(int count)
    {
        var pages = new int[count];
        for (int i = 0; i < count; i++)
        {
            pages[i] = i;
        }

        return pages;
    }

    /// <summary>
    /// One pips pager: its row, the nodes of its pips by their pages and their sizes, the pip the focus is on while it is in the row,
    /// and whether the pointer is over the pager or the keyboard took the focus into it.
    /// </summary>
    /// <param name="tree">The tree the pager is made in.</param>
    /// <param name="count">The number of pages.</param>
    /// <param name="selected">The selected page.</param>
    /// <param name="look">Makes the look of a pip.</param>
    /// <param name="options">The settings.</param>
    /// <param name="dress">Lays a look on a button before or after the row, around its content.</param>
    private sealed class PipsPagerState(
        UiTree tree,
        IReadOnlySignal<int> count,
        Signal<int> selected,
        Func<PipLook, Element> look,
        PipsPagerOptions options,
        Action<Element, Element>? dress
    )
    {
        private readonly bool _vertical = options.Orientation == SemanticsOrientation.Vertical;
        private readonly List<LayoutSizeState> _sizes = [];
        private readonly IReadOnlySignal<PrimitiveStrings> _strings = PrimitiveStrings.Use();
        private readonly Signal<bool> _hovered = Signal.Create(false);
        private readonly Signal<bool> _keyboardIn = Signal.Create(false);
        private PagerRow _row = null!;
        private Computed<int> _pages = null!;
        private NodeHandle _root;
        private NodeHandle _band;
        private NodeHandle _clip;

        // The pips' values, by their pages and whether they are selected, for the strings and the number of pages they were made for.
        private AccessibilityInfo?[] _infoOn = [];
        private AccessibilityInfo?[] _infoOff = [];
        private PrimitiveStrings? _infoStrings;
        private AccessibilityInfo? _bandInfo;
        private int _bandInfoCount = -1;
        private PrimitiveStrings? _bandInfoStrings;

        public Element Build()
        {
            _row = new PagerRow(tree, SelectedPip);
            _pages = Computed.Create(() => Math.Max(0, count.Get()));
            Computed<int> pages = _pages;
            Computed<IReadOnlyList<int>> entries = Computed.Create<IReadOnlyList<int>>(() => PageIndices(pages.Get()));
            Element band = (_vertical ? Column() : Row()).For(entries, static i => i, Pip);
            _band = band.Node;
            tree.SetStyle(_band, tree.WrittenStyleOf(_band) with { FlexShrink = 0 });
            band = _row.Attach(band, _vertical ? PrimitiveKeyBindings.PipsPagerVerticalContext : PrimitiveKeyBindings.PipsPagerContext);
            _ = Effect.Create(() => tree.SetPartAccessibility(_band, BandInfo(pages.Get(), _strings.Get())));

            // The pips beyond the ones shown lie outside a box that clips them: the band moves in it by its margin.
            Element clip = (_vertical ? Column(band) : Row(band)).Overflow(Overflow.Hidden, Overflow.Hidden);
            _clip = clip.Node;

            Element? previous = options.PreviousButton == PagerButtonVisibility.Collapsed ? null : StepButton(forward: false);
            Element? next = options.NextButton == PagerButtonVisibility.Collapsed ? null : StepButton(forward: true);
            Element[] parts = (previous, next) switch
            {
                ({ } p, { } n) => [p, clip, n],
                ({ } p, null) => [p, clip],
                (null, { } n) => [clip, n],
                _ => [clip],
            };
            Element root = (_vertical ? Column(parts) : Row(parts))
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut)
                .On(PointerEventKind.Enter, EventPhase.Bubble, (in PointerEvent _) => _hovered.Set(true))
                .On(PointerEventKind.Leave, EventPhase.Bubble, (in PointerEvent _) => _hovered.Set(false));
            _root = root.Node;
            _ = Effect.Create(KeepInRange);
            _ = Effect.Create(ShowStops);
            _ = Effect.Create(Scroll);
            return root;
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

        // A pip: the look made a list item that takes the focus, a press, Enter, and Space, which select its page.
        private Element Pip(IReadOnlySignal<int> entry)
        {
            int index = Untracked(entry);
            Signal<int> chosen = selected;
            Computed<bool> isSelected = Computed.Create(() => chosen.Get() == index);
            Element element = look(new PipLook(index, isSelected));
            NodeHandle node = element.Node;
            var size = new LayoutSizeState();
            element = element.Focusable().OnClick(() => Select(index)).LayoutSize(size);
            RegisterHost(tree, node, ButtonHost.Instance);
            element = WithButtonKeys(element, acceptsEnter: true);
            Keep(index, node, size);
            UiTree at = tree;
            _ = Effect.Create(() =>
            {
                bool on = isSelected.Get();
                at.SetPseudoState(node, PseudoState.Selected, on);
                at.SetPartAccessibility(node, PipInfo(index, on, _pages.Get(), _strings.Get()));
            });
            return element;
        }

        // The button before or after the row: it takes the focus, and a press, Enter, and Space go to the page before or after, round
        // past the ends with Wrap (WinUI's OnPreviousButtonClicked and OnNextButtonClicked, PipsPager.cpp lines 522 to 565).
        private Element StepButton(bool forward)
        {
            Func<Element>? icon = forward ? options.NextIcon : options.PreviousIcon;
            string glyph = (forward, _vertical) switch
            {
                (false, false) => "‹",
                (true, false) => "›",
                (false, true) => "˄",
                (true, true) => "˅",
            };
            Element content = icon?.Invoke() ?? Elements.Text(glyph);
            Element button = Box(content);
            dress?.Invoke(button, content);
            NodeHandle node = button.Node;
            IReadOnlySignal<PrimitiveStrings> strings = _strings;
            Computed<string> name = Computed.Create(() => forward ? strings.Get().NextPageTooltip : strings.Get().PreviousPageTooltip);
            Computed<bool> reachable = Computed.Create(() => CanStep(forward));
            PagerButtonVisibility visibility = forward ? options.NextButton : options.PreviousButton;
            button = button.Focusable().OnClick(() => Step(forward)).Disabled(Computed.Create(() => !reachable.Get()));
            RegisterHost(tree, node, ButtonHost.Instance);
            button = WithButtonKeys(button, acceptsEnter: true).Tooltip(() => Elements.Text(() => name.Get()));
            UiTree at = tree;
            _ = Effect.Create(() => at.SetPartAccessibility(node, Roles.Button with { Name = name.Get() }));

            // A button that cannot go on, or one that shows on the pointer while neither the pointer nor the keyboard's focus is in the
            // pager, keeps its place with no opacity (WinUI's Hidden states set the Opacity to 0, PipsPager.xaml lines 19 to 47; the
            // states are chosen in UpdateIndividualNavigationButtonVisualState, PipsPager.cpp lines 192 to 220).
            _ = Effect.Create(() =>
            {
                bool shows = reachable.Get() && (visibility == PagerButtonVisibility.Visible || _hovered.Get() || _keyboardIn.Get());
                at.SetOpacity(node, shows ? 1 : 0);
            });
            return button;
        }

        // Whether the button before or after can go on: there is a page that way, or Wrap goes round with two pages or more.
        private bool CanStep(bool forward)
        {
            int pages = _pages.Get();
            int at = selected.Get();
            bool edge = forward ? at >= pages - 1 : at <= 0;
            return pages > 0 && (!edge || (options.Wrap && pages > 1));
        }

        private void Step(bool forward)
        {
            int pages = Untracked(_pages);
            if (pages <= 1)
            {
                return;
            }

            int at = selected.Peek();
            int to = forward ? at + 1 : at - 1;
            if (to < 0 || to >= pages)
            {
                if (!options.Wrap)
                {
                    return;
                }

                to = forward ? 0 : pages - 1;
            }

            selected.Set(to);
        }

        private void Select(int index)
        {
            if (selected.Peek() != index)
            {
                selected.Set(index);
            }
        }

        // A selected page past the last goes back to the last, and one below 0 to 0 (WinUI's OnSelectedPageIndexChanged and
        // OnNumberOfPagesChanged, PipsPager.cpp lines 400 to 430).
        private void KeepInRange()
        {
            int pages = _pages.Get();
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

        // Keeps the node and the size of the pip of a page, until its row goes.
        private void Keep(int index, NodeHandle node, LayoutSizeState size)
        {
            while (_row.Items.Count <= index)
            {
                _row.Items.Add(default);
                _sizes.Add(null!);
            }

            _row.Items[index] = node;
            _sizes[index] = size;
            _row.ItemsChanged();
            Scope.OnCleanup(() =>
            {
                if (index < _row.Items.Count && _row.Items[index] == node)
                {
                    _row.Items[index] = default;
                    _sizes[index] = null!;
                    while (_row.Items.Count > 0 && _row.Items[^1].IsNone)
                    {
                        _row.Items.RemoveAt(_row.Items.Count - 1);
                        _sizes.RemoveAt(_sizes.Count - 1);
                    }

                    _row.ItemsChanged();
                }
            });
        }

        // The row shows MaxVisiblePips pips: those whose middle one is the selected pip, at the ends those of the end, and moved to
        // take in the focused pip while it lies outside them. WinUI brings the selected pip to the middle of its viewport
        // (ScrollToCenterOfViewport, PipsPager.cpp lines 237 to 252), and Avalonia 12.1.4 scrolls by whole pips to the selected one
        // less half the pips shown (ScrollToSelectedPip, PipsPager.cs lines 507 to 539). The box clips the row to the pips shown and
        // moves the row by its margin; it runs again when a pip's size changes after a layout, so it reads the places of that layout.
        private void Scroll()
        {
            int pages = _pages.Get();
            int at = selected.Get();
            int focused = _row.FocusedIndex.Get();
            int shown = options.MaxVisiblePips;
            for (int i = 0; i < _sizes.Count; i++)
            {
                _ = _sizes[i]?.Size.Get();
            }

            if (pages <= shown || _row.Items.Count < pages)
            {
                Place(-1, 0);
                return;
            }

            int start = Math.Clamp(at - (shown / 2), 0, pages - shown);
            if (focused >= 0 && focused < pages)
            {
                if (focused < start)
                {
                    start = focused;
                }
                else if (focused >= start + shown)
                {
                    start = focused - shown + 1;
                }
            }

            NodeHandle first = _row.Items[start];
            NodeHandle last = _row.Items[start + shown - 1];
            if (first.IsNone || last.IsNone)
            {
                return;
            }

            Rect from = tree.GetRect(first);
            Rect to = tree.GetRect(last);
            float begin = _vertical ? from.Y : from.X;
            float end = _vertical ? to.Y + to.Height : to.X + to.Width;
            Place(end - begin, begin);
        }

        // Clips the box to a length along the row, or none when it is below 0, and moves the row back by an offset.
        private void Place(float length, float offset)
        {
            LayoutStyle clip = tree.WrittenStyleOf(_clip);
            Length along = length < 0 ? Length.Auto : Length.Px(length);
            LayoutStyle clipped = _vertical ? clip with { Height = along } : clip with { Width = along };
            if (clipped != clip)
            {
                tree.SetStyle(_clip, clipped);
            }

            LayoutStyle band = tree.WrittenStyleOf(_band);
            EdgeInsets<LengthPercentageAuto> margin = _vertical ? EdgeInsets.Margin(0, -offset, 0, 0) : EdgeInsets.Margin(-offset, 0, 0, 0);
            if (band.Margin != margin)
            {
                tree.SetStyle(_band, band with { Margin = margin });
            }
        }

        // The values of the row: a list of the pages, named in the window's language, with its direction.
        private AccessibilityInfo BandInfo(int pages, PrimitiveStrings strings)
        {
            if (_bandInfo is null || _bandInfoCount != pages || !ReferenceEquals(_bandInfoStrings, strings))
            {
                (_bandInfoCount, _bandInfoStrings) = (pages, strings);
                _bandInfo = new AccessibilityInfo
                {
                    Role = SemanticsRole.List,
                    Name = strings.PagerLabel,
                    SizeOfSet = pages,
                    Orientation = options.Orientation,
                };
            }

            return _bandInfo;
        }

        // The values of a pip, made once for each page and state while the strings and the number of pages stay: a list item that can
        // be selected, at its place, named "Page" and its number (WinUI's OnElementPrepared, PipsPager.cpp lines 348 to 357).
        private AccessibilityInfo PipInfo(int index, bool on, int pages, PrimitiveStrings strings)
        {
            if (_infoOn.Length != pages || !ReferenceEquals(_infoStrings, strings))
            {
                (_infoStrings, _infoOn, _infoOff) = (strings, new AccessibilityInfo?[pages], new AccessibilityInfo?[pages]);
            }

            if ((uint)index >= (uint)pages)
            {
                return Roles.ListItem;
            }

            AccessibilityInfo?[] infos = on ? _infoOn : _infoOff;
            return infos[index] ??= new AccessibilityInfo
            {
                Role = SemanticsRole.ListItem,
                States = on ? SemanticsStates.Selectable | SemanticsStates.Selected : SemanticsStates.Selectable,
                PositionInSet = index + 1,
                Name = strings.PagerPipLabel(index + 1),
            };
        }

        // Sets the pip Tab stops at (PagerRow) again when the selection or the pips change.
        private void ShowStops()
        {
            _row.TrackItems();
            _ = selected.Get();
            _ = _pages.Get();
            _row.SetStops();
        }

        // The pip of the selected page, or none.
        private NodeHandle SelectedPip()
        {
            int at = Untracked(selected);
            return (uint)at < (uint)_row.Items.Count ? _row.Items[at] : default;
        }

        // The focus came into the pager: from the keyboard, the buttons that show on the pointer show (WinUI's OnGotFocus,
        // PipsPager.cpp lines 566 to 587). The window becoming active again does not come into it: the key that switched the windows
        // (Alt+Tab) would make a pager focused by a press look entered from the keyboard.
        private void FocusIn(in FocusEvent e)
        {
            if (tree.WindowOfPart(_root).Focus.LastInputWasKeyboard && !e.IsWindowReturn)
            {
                _keyboardIn.Set(true);
            }
        }

        // The focus left the pager: the buttons that show on the pointer hide while the pointer is not over it.
        private void FocusOut(in FocusEvent e)
        {
            NodeHandle now = tree.WindowOfPart(_root).Focus.Focused;
            if (!tree.Nodes.IsAlive(now) || !IsWithin(tree, now, _root))
            {
                _keyboardIn.Set(false);
            }
        }
    }
}
