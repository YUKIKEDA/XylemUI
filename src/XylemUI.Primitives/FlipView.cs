using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

public static partial class Primitive
{
    /// <summary>
    /// Makes a flip view (design §13.1, "FlipView"): one page for each item, each as long as the box along its orientation, of
    /// which one is shown at a time. A swipe, a drag, or a wheel shows the page before or after; the keys and the buttons show
    /// one without an animation. The shown page is the current item: the flip view writes its key when a page comes to rest, and
    /// shows the page of a key the app writes; when the key is no item's, the page at the box's position is shown and its key
    /// written. The buttons, when the options make them, show while a mouse or a pen is over the flip view or the keyboard's focus
    /// is in it; they take no Tab stop. Assistive technology reads a list box whose current page is its selected item. The flip view
    /// takes its size from the app; the pages are made as they come near the viewport.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the pages apart.</typeparam>
    /// <param name="items">The items, in the order of the pages.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="current">The key of the page shown.</param>
    /// <param name="page">Makes a page; the page is the node it returns, which the flip view makes take the focus.</param>
    /// <param name="options">Which way the pages run, what the buttons look like, and how a page is found by typing; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The flip view's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element FlipView<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> current,
        Func<IReadOnlySignal<T>, Element> page,
        FlipViewOptions<T>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(page);
        RequireScope(nameof(FlipView));
        return new FlipViewState<T, TKey>(items, null, key, current, page, options ?? new FlipViewOptions<T>()).Build();
    }

    /// <summary>
    /// Makes a flip view of the items of a list signal, as
    /// <see cref="FlipView{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Signal{TKey}, Func{IReadOnlySignal{T}, Element}, FlipViewOptions{T}?)"/>
    /// does, with the list's keys. A splice of the list costs in proportion to the pages it changes (design §3.4, "並びの一部の差し替え").
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, in the order of the pages.</param>
    /// <param name="current">The key of the page shown.</param>
    /// <param name="page">Makes a page; the page is the node it returns, which the flip view makes take the focus.</param>
    /// <param name="options">Which way the pages run, what the buttons look like, and how a page is found by typing; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The flip view's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element FlipView<T, TKey>(
        ListSignal<T, TKey> items,
        Signal<TKey> current,
        Func<IReadOnlySignal<T>, Element> page,
        FlipViewOptions<T>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(page);
        RequireScope(nameof(FlipView));
        return new FlipViewState<T, TKey>(items, items, items.Key, current, page, options ?? new FlipViewOptions<T>()).Build();
    }

    // One flip view: its pages by key, the page shown, and whether its buttons show. The box is a virtualized list whose rows fill
    // the viewport and which snaps to them (design §3.4.1, "スナップ"); the buttons are pinned in it, over the pages.
    private sealed class FlipViewState<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        ListSignal<T, TKey>? spliced,
        Func<T, TKey> key,
        Signal<TKey> current,
        Func<IReadOnlySignal<T>, Element> page,
        FlipViewOptions<T> settings
    ) : IListSpliceListener
        where TKey : notnull
    {
        // A position within half a logical pixel of a page's start is at that page: the springs and the moves by a step stop on the
        // border itself (design §3.4.1, "スナップ").
        private const float AtPage = 0.5f;

        private static readonly TimeSpan TypeAhead = TimeSpan.FromSeconds(1);
        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;
        private static readonly VirtualOptions Pages = new() { FillsViewport = true };
        private static readonly AccessibilityInfo HorizontalList = new()
        {
            Role = SemanticsRole.ListBox,
            Orientation = SemanticsOrientation.Horizontal,
        };

        private static readonly AccessibilityInfo VerticalList = new() { Role = SemanticsRole.ListBox, Orientation = SemanticsOrientation.Vertical };

        private readonly VirtualListState _list = new();
        private readonly Dictionary<TKey, NodeHandle> _pages = [];
        private readonly Dictionary<TKey, int> _indexOf = [];
        private readonly bool _horizontal = settings.Orientation == SemanticsOrientation.Horizontal;
        private readonly char[] _typed = new char[64];

        // While a change of a list signal is taken: the keys that the removals took after the current page, in their order, which
        // come before _next.
        private readonly List<TKey> _after = [];

        // The index of the page shown, and the number of the items, which the buttons read; -1 while there is no item.
        private readonly Signal<int> _shown = Signal.Create(-1);
        private readonly Signal<int> _count = Signal.Create(0);

        // Whether a mouse or a pen is over the flip view, and whether the keyboard's focus is in it: the buttons show while either is.
        private readonly Signal<bool> _hovered = Signal.Create(false);
        private readonly Signal<bool> _keyboardFocus = Signal.Create(false);
        private UiTree _tree = null!;
        private NodeHandle _box;
        private IReadOnlyList<T> _read = [];

        // The page marked as the current one: selected, and the stop of Tab.
        private TKey _marked = default!;
        private bool _hasMarked;
        private int _typedLength;
        private long _typedAt;

        // While a change of a list signal is taken: the key whose survival decides the page after the change (the current page's,
        // then the key after each removal that takes it), and whether there is one.
        private TKey _next = default!;
        private bool _hasNext;
        private bool _walking;

        public Element Build()
        {
            Element box = _horizontal ? Box().Overflow(Overflow.Scroll, Overflow.Visible) : Box().Overflow(Overflow.Visible, Overflow.Scroll);
            (_tree, _box) = (box.Tree!, box.Node);
            _ = spliced is { } list ? box.VirtualFor(list, MakePage, _list, Pages) : box.VirtualFor(items, key, MakePage, _list, Pages);
            _ = box.ScrollSnap();
            if (_horizontal)
            {
                // A vertical wheel turns the page too, as WinUI's FlipView does whatever its orientation (FlipView_Partial.cpp lines 651
                // to 750; question 66).
                _tree.SetSnapWheelAcross(_box);
            }

            _tree.SetPartAccessibility(_box, _horizontal ? HorizontalList : VerticalList);
            if (spliced is { } signal)
            {
                signal.AddListener(this);
                Scope.OnCleanup(() => signal.RemoveListener(this));
            }

            _ = Effect.Create(Sync);
            ScrollState scroll = _list.Scroll;
            scroll.Scrolled += Scrolled;
            Scope.OnCleanup(() => scroll.Scrolled -= Scrolled);
            if (settings.Button is { } look)
            {
                MakeButtons(look);
            }

            return box.Focusable()
                .KeepsFocusOnPress()
                .PartKeyContext(PrimitiveKeyBindings.FlipViewContext)
                .OnActionsOf<FlipViewAction>(Act)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut)
                .OnPassive(PointerEventKind.Enter, EventPhase.Bubble, Enter)
                .OnPassive(PointerEventKind.Leave, EventPhase.Bubble, Leave)
                .OnTextInput(EventPhase.Bubble, Typed);
        }

        private Element MakePage(IReadOnlySignal<T> item)
        {
            TKey k = key(item.Get());
            Element element = page(item).Focusable();
            NodeHandle node = element.Node;
            _pages[k] = node;
            bool marked = _hasMarked && Keys.Equals(_marked, k);
            Mark(node, marked);
            ShowContainerStop();
            Scope.OnCleanup(() =>
            {
                if (_pages.TryGetValue(k, out NodeHandle kept) && kept == node)
                {
                    _ = _pages.Remove(k);
                }

                ShowContainerStop();
            });
            return element;
        }

        // The items or the key changed: the page of the key is shown. A key that is no item's gives way to the page shown, or to
        // the item after it when it is gone, whose key is written (design §13.1, "FlipView").
        private void Sync()
        {
            IReadOnlyList<T> list = items.Get();
            TKey want = current.Get();
            IReadOnlyList<T> previous = _read;
            if (spliced is null && !ReferenceEquals(list, _read))
            {
                _indexOf.Clear();
                for (int i = 0; i < list.Count; i++)
                {
                    _indexOf[key(list[i])] = i;
                }
            }

            _read = list;
            _count.Set(list.Count);
            int after = Survivor(previous);
            if (list.Count == 0)
            {
                _shown.Set(-1);
                MarkCurrent(default!, has: false);
                return;
            }

            int index = IndexOf(want);
            if (index < 0)
            {
                index = after >= 0 ? after : Math.Clamp(_shown.Peek(), 0, list.Count - 1);
                Show(index, KeyAt(index));
                return;
            }

            MarkCurrent(want, has: true);
            if (index != _shown.Peek())
            {
                _shown.Set(index);
                Reveal(index);
            }
        }

        // The box moved: a position at a page's start makes that page the current one, as WinUI's FlipView takes its selection from
        // the position once a scroll comes to rest (FlipView_Partial.cpp lines 441 to 537 at 3f2cbed9). A focus in the flip view goes
        // on to the page.
        private void Scrolled(ScrollSource source)
        {
            int count = _read.Count;
            if (count == 0 || !_tree.Nodes.IsAlive(_box))
            {
                return;
            }

            Vector2 at = _list.Scroll.OffsetValue;
            float offset = _horizontal ? at.X : at.Y;
            int index = _list.IndexAt(offset + AtPage);
            if (MathF.Abs(_list.PositionOf(index) - offset) > AtPage || index == _shown.Peek())
            {
                return;
            }

            bool focused = FocusInside();
            Show(index, KeyAt(index), reveal: false);
            if (focused)
            {
                _ = _list.FocusIndex(index, ScrollAlign.Top);
            }
        }

        // Shows a page by the keys, the buttons, or typing: its key becomes the current one, and the box moves to it without an
        // animation, with the focus when the focus is in the flip view.
        private void Show(int index, TKey k, bool reveal = true)
        {
            _shown.Set(index);
            MarkCurrent(k, has: true);
            current.Set(k);
            if (reveal)
            {
                Reveal(index);
            }
        }

        private void Reveal(int index)
        {
            if (FocusInside())
            {
                _ = _list.FocusIndex(index, ScrollAlign.Top);
            }
            else
            {
                _list.ScrollToIndex(index, ScrollAlign.Top);
            }
        }

        private void Act(in ActionEvent<FlipViewAction> e)
        {
            int count = _read.Count;
            if (count == 0)
            {
                e.Propagate();
                return;
            }

            int at = _shown.Peek();
            int to = e.Action.Step switch
            {
                FlipViewStep.Previous => at - 1,
                FlipViewStep.Next => at + 1,
                FlipViewStep.First => 0,
                _ => count - 1,
            };
            MoveTo(to);
        }

        // Shows the page at an index, kept in the items; at an end nothing moves.
        private void MoveTo(int index)
        {
            int count = _read.Count;
            if (count == 0)
            {
                return;
            }

            index = Math.Clamp(index, 0, count - 1);
            if (index != _shown.Peek())
            {
                Show(index, KeyAt(index));
            }
        }

        // Marks the current page: selected to assistive technology, with the pseudo-state Selected, and the stop of Tab.
        private void MarkCurrent(TKey k, bool has)
        {
            if (has == _hasMarked && (!has || Keys.Equals(k, _marked)))
            {
                return;
            }

            if (_hasMarked && _pages.TryGetValue(_marked, out NodeHandle old))
            {
                Mark(old, false);
            }

            (_marked, _hasMarked) = (k, has);
            if (has && _pages.TryGetValue(k, out NodeHandle node))
            {
                Mark(node, true);
            }

            ShowContainerStop();
        }

        private void Mark(NodeHandle node, bool on)
        {
            _tree.SetPseudoState(node, PseudoState.Selected, on);
            _tree.SetPartAccessibility(node, on ? Roles.SelectedListBoxItem : Roles.ListBoxItem);
            _tree.SetTabStop(node, on);
        }

        // The box is the stop of Tab while the current page is not made: the focus it takes goes on to that page.
        private void ShowContainerStop()
        {
            if (_tree.Nodes.IsAlive(_box))
            {
                _tree.SetTabStop(_box, !(_hasMarked && _pages.ContainsKey(_marked)));
            }
        }

        private void FocusIn(in FocusEvent e)
        {
            // The window becoming active again is not the keyboard's focus coming: the last key may be the one that switched the windows.
            if (_tree.WindowOfPart(_box).Focus.LastInputWasKeyboard && !e.IsWindowReturn)
            {
                _keyboardFocus.Set(true);
            }

            if (e.TargetNode == _box && _shown.Peek() is int index and >= 0)
            {
                _ = _list.FocusIndex(index, ScrollAlign.Top);
            }
        }

        // At a focus-out the focused node is the one the focus goes to.
        private void FocusOut(in FocusEvent e)
        {
            if (!FocusInside())
            {
                _keyboardFocus.Set(false);
            }
        }

        // A mouse or a pen over the flip view shows the buttons; a touch does not, as WinUI's FlipView hides them for a touch
        // (FlipView_Partial.cpp lines 752 to 778).
        private void Enter(in PointerEvent e)
        {
            if (e.PointerType != PointerType.Touch)
            {
                _hovered.Set(true);
            }
        }

        private void Leave(in PointerEvent e)
        {
            if (e.PointerType != PointerType.Touch)
            {
                _hovered.Set(false);
            }
        }

        // Typing on the box or on a page shows the next page whose text starts with what was typed in the last second, as a select
        // finds an option (design §13.1, round 3's question 15); a space that starts what is typed is not looked for.
        private void Typed(in TextInputEvent e)
        {
            if (
                settings.TextOf is not { } textOf
                || string.IsNullOrEmpty(e.Text)
                || _read.Count == 0
                || (e.TargetNode != _box && _tree.Nodes.GetRef(e.TargetNode).Parent != _box)
            )
            {
                return;
            }

            long now = _tree.WindowOfPart(_box).Time.GetTimestamp();
            if (_typedLength > 0 && _tree.WindowOfPart(_box).Time.GetElapsedTime(_typedAt, now) > TypeAhead)
            {
                _typedLength = 0;
            }

            if (_typedLength == 0 && string.IsNullOrWhiteSpace(e.Text))
            {
                return;
            }

            e.StopPropagation();
            _typedAt = now;
            foreach (char c in e.Text)
            {
                if (_typedLength < _typed.Length)
                {
                    _typed[_typedLength++] = c;
                }
            }

            int from = _shown.Peek();
            int count = _read.Count;
            int start = _typedLength > 1 && from >= 0 ? from : from + 1;
            ReadOnlySpan<char> typed = _typed.AsSpan(0, _typedLength);
            for (int i = 0; i < count; i++)
            {
                int index = (((start + i) % count) + count) % count;
                if (textOf(_read[index]).AsSpan().StartsWith(typed, StringComparison.OrdinalIgnoreCase))
                {
                    MoveTo(index);
                    return;
                }
            }
        }

        // The buttons, pinned over the pages at the two ends of the orientation and centered across it, as WinUI's template places
        // them (FlipView_themeresources.xaml lines 300 to 303); a hidden button keeps its place, so that the other stays at its end.
        private void MakeButtons(Func<FlipButtonLook, Element> look)
        {
            Computed<bool> shown = Computed.Create(() => _hovered.Get() || _keyboardFocus.Get());
            Element previous = MakeButton(look, ScrollDirection.Backward, shown);
            Element next = MakeButton(look, ScrollDirection.Forward, shown);
            Element layer = (_horizontal ? Row(previous, next) : Column(previous, next))
                .JustifyContent(JustifyContent.SpaceBetween)
                .AlignItems(AlignItems.Center)
                .Pinned(0, 0, 0, 0);
            _tree.AppendChild(_box, layer.Node);
        }

        // A button that shows the page before or after: no Tab stop, the focus kept where it is on a press (WinUI's template sets
        // IsTabStop to False, FlipView_themeresources.xaml lines 300 to 303), disabled at its end as Fluent's carousel buttons are
        // (useCarouselButton.tsx lines 114 to 116 at 1f59fc2), and left out of the drawing, the pointer, and the accessibility tree
        // while the buttons do not show.
        private Element MakeButton(Func<FlipButtonLook, Element> look, ScrollDirection direction, Computed<bool> shown)
        {
            bool back = direction == ScrollDirection.Backward;
            Computed<bool> enabled = Computed.Create(() => back ? _shown.Get() > 0 : _shown.Get() >= 0 && _shown.Get() < _count.Get() - 1);
            IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
            Element button = Button(look(new FlipButtonLook(direction, enabled)), () => MoveTo(_shown.Peek() + (back ? -1 : 1)))
                .TabStop(false)
                .KeepsFocusOnPress()
                .Disabled(Computed.Create(() => !enabled.Get()))
                .Tooltip(() => Elements.Text(() => back ? strings.Get().PreviousPageTooltip : strings.Get().NextPageTooltip));
            NodeHandle node = button.Node;
            _ = Effect.Create(() =>
            {
                PrimitiveStrings words = strings.Get();
                _tree.SetPartAccessibility(
                    node,
                    new AccessibilityInfo { Role = SemanticsRole.Button, Name = back ? words.PreviousPageTooltip : words.NextPageTooltip }
                );
            });
            _ = Effect.Create(() => _tree.SetVisibility(node, shown.Get() ? Visibility.Visible : Visibility.Hidden));
            return button;
        }

        private int IndexOf(TKey k) => spliced is { } list ? list.IndexOf(k) : _indexOf.GetValueOrDefault(k, -1);

        // The index in the new items of the first item of the old ones, from the page shown on, that the new items still hold: the
        // page shown when it stays, and else the item after it (design §13.1, "FlipView", question 62); -1 when none stays. The old
        // items of a list signal are its items before the change, which the removals noted.
        private int Survivor(IReadOnlyList<T> previous)
        {
            if (spliced is null)
            {
                for (int i = Math.Max(_shown.Peek(), 0); i < previous.Count; i++)
                {
                    int at = IndexOf(key(previous[i]));
                    if (at >= 0)
                    {
                        return at;
                    }
                }

                return -1;
            }

            int found = -1;
            for (int i = 0; i < _after.Count && found < 0; i++)
            {
                found = IndexOf(_after[i]);
            }

            if (found < 0 && (_walking ? _hasNext : _hasMarked))
            {
                found = IndexOf(_walking ? _next : _marked);
            }

            _after.Clear();
            (_next, _hasNext, _walking) = (default!, false, false);
            return found;
        }

        /// <inheritdoc/>
        void IListSpliceListener.Removing(int start, int count)
        {
            if (!_walking)
            {
                (_next, _hasNext) = (_marked, _hasMarked);
            }

            if (!_hasNext)
            {
                return;
            }

            // The removal costs in proportion to the items it takes: the keys it removes are read, not looked up, since the key table
            // may already be without them.
            ListSignal<T, TKey> list = spliced!;
            ListSignal<T, TKey>.Reader keys = list.From(start);
            int i = 0;
            while (i < count && !Keys.Equals(keys.Next(out _), _next))
            {
                i++;
            }

            if (i == count)
            {
                return;
            }

            _walking = true;
            for (i++; i < count; i++)
            {
                _after.Add(keys.Next(out _));
            }

            _hasNext = start + count < list.Count;
            _next = _hasNext ? keys.Next(out _) : default!;
        }

        /// <inheritdoc/>
        void IListSpliceListener.Inserted(int start, int count) { }

        private TKey KeyAt(int index) => key(_read[index]);

        // Whether the focused node is the box or below it.
        private bool FocusInside()
        {
            for (NodeHandle n = _tree.WindowOfPart(_box).Focus.Focused; !n.IsNone && _tree.Nodes.IsAlive(n); n = _tree.Nodes.GetRef(n).Parent)
            {
                if (n == _box)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
