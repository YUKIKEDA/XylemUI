using System.Globalization;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The transfer (design §13.1, "選ぶ組の残り", "Transfer").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a transfer (design §13.1, "選ぶ組の残り", "Transfer"; Ant Design's Transfer): two lists, the items not chosen on the left
    /// and the chosen ones on the right, and the buttons between them that move the checked items of one list to the other. Each list
    /// is a list box of <see cref="SelectionMode.Multiple"/>
    /// (<see cref="ListBox{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, ListBoxOptions{T, TKey}?)"/>)
    /// whose selection is its checks: the arrows, Home, End, and typing move in it, Space and a press check and uncheck a row, and
    /// Control+A checks all its items that can be chosen. Its header has an "all" check box of three states, which checks all those
    /// items of the list, or unchecks them when all are checked. Tab goes from the source list to the buttons and on to the target
    /// list. A move empties the checks of the list it moved from, and when the focus was on the button, gives the focus to that list,
    /// or to the other when that one is empty. The items of each list keep the order of <paramref name="items"/>. Assistive technology
    /// reads the lists as list boxes that select many items, named by their titles, the buttons by the window's language ("Move
    /// selected right", "Move selected left", "Remove"), and the "all" check box as "Select all". It has no look of its own: the
    /// functions make the rows' looks and the buttons, and the options the check boxes and the search fields.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the items apart.</typeparam>
    /// <param name="items">All the items, in the order the lists show them.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="target">The keys of the chosen items, written both ways: a move writes a new set. A key of no item is kept and
    /// shows nowhere.</param>
    /// <param name="textOf">The text of an item, which typing finds a row by and the search matches.</param>
    /// <param name="row">Makes the look of a row, as a list box's; a checked row has the pseudo-state <c>Selected</c>.</param>
    /// <param name="button">Makes a button from what it looks like and what a press runs. The first node of the element made that
    /// takes the focus is the button's node, which the transfer disables while it cannot be pressed, names, and gives the focus back
    /// from: return a <see cref="Button(Element, Action)"/>, or an element that only wraps one. A one-way row's remove button is
    /// taken out of the order of Tab.</param>
    /// <param name="options">The settings; the defaults when <see langword="null"/>.</param>
    /// <returns>The transfer.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Transfer<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<IReadOnlySet<TKey>> target,
        Func<T, string> textOf,
        Func<ListRowLook<T>, Element> row,
        Func<TransferButtonLook, Action, Element> button,
        TransferOptions<T>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(textOf);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(button);
        RequireScope(nameof(Transfer));
        UiTree tree = UiWindow.Current?.Tree
            ?? throw new InvalidOperationException("Transfer is made while a window's root function runs; no window is current.");
        return new TransferState<T, TKey>(tree, items, key, target, textOf, row, button, options ?? new TransferOptions<T>()).Build();
    }

    /// <summary>
    /// One transfer: its two lists and the buttons between them.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    private sealed class TransferState<T, TKey>(
        UiTree tree,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<IReadOnlySet<TKey>> target,
        Func<T, string> textOf,
        Func<ListRowLook<T>, Element> row,
        Func<TransferButtonLook, Action, Element> button,
        TransferOptions<T> options
    ) : INodeWatcher
        where TKey : notnull
    {
        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        private readonly IReadOnlySignal<PrimitiveStrings> _strings = PrimitiveStrings.Use();
        private Side _source = null!;
        private Side _target = null!;

        // The list that takes the focus after the next layout, or null: a move or a removal takes away the row the list would give
        // the focus to now, and the list's rows are made again in that layout.
        private Side? _refocus;

        public Element Build()
        {
            _source = MakeSide(TransferSide.Source);
            _target = MakeSide(TransferSide.Target);
            Element toTarget = MoveButton(_source, TransferMove.ToTarget);
            Element toSource = options.OneWay ? default : MoveButton(_target, TransferMove.ToSource);
            Element buttons;
            if (options.Buttons is { } arrange)
            {
                buttons = arrange(new TransferButtonsLook(toTarget, toSource));
                RequirePlaced(buttons, nameof(TransferOptions<T>.Buttons), toTarget, toSource);
            }
            else
            {
                buttons = options.OneWay ? Column(toTarget) : Column(toTarget, toSource);
            }

            Element transfer = Row(_source.Panel, buttons, _target.Panel).MinHeight(0);
            tree.SetNodeWatcher(transfer.Node, this);
            return transfer;
        }

        // The focus that a move or a removal took goes to the list chosen then, once its rows are made again.
        void INodeWatcher.AfterLayout()
        {
            if (_refocus is not { } side)
            {
                return;
            }

            _refocus = null;
            _ = tree.WindowOfPart(side.List).Focus.Focus(side.List);
        }

        void INodeWatcher.DisabledChanged() { }

        // A theme's function placed each part it was given in what it returned, in the order given, which is the order of Tab and of
        // assistive technology: a part left out would leave a list without its header's name or a button nowhere.
        private void RequirePlaced(Element made, string function, params ReadOnlySpan<Element> parts)
        {
            int last = -1;
            foreach (Element part in parts)
            {
                if (part.IsNone)
                {
                    continue;
                }

                int at = PlaceIn(made.Node, part.Node);
                if (at <= last)
                {
                    throw new InvalidOperationException(
                        at < 0
                            ? $"The transfer's {function} function left out a part it was given; it places each one in what it returns."
                            : $"The transfer's {function} function placed its parts out of the order given, which is the order of Tab."
                    );
                }

                last = at;
            }
        }

        // The place of a node in the preorder of a subtree, or -1 when it is not in it.
        private int PlaceIn(NodeHandle top, NodeHandle node)
        {
            int at = 0;
            NodeHandle current = top;
            while (!current.IsNone)
            {
                if (current == node)
                {
                    return at;
                }

                at++;
                ref UiNode n = ref tree.Nodes.GetRef(current);
                if (!n.FirstChild.IsNone)
                {
                    current = n.FirstChild;
                    continue;
                }

                while (!current.IsNone && current != top && tree.Nodes.GetRef(current).NextSibling.IsNone)
                {
                    current = tree.Nodes.GetRef(current).Parent;
                }

                current = current.IsNone || current == top ? default : tree.Nodes.GetRef(current).NextSibling;
            }

            return -1;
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

        private bool Enabled(T item) => options.IsEnabled?.Invoke(item) ?? true;

        // One list: the items it shows, its checks, its search, and its panel (the header, the search field, and the list box).
        private Side MakeSide(TransferSide which)
        {
            bool checks = which == TransferSide.Source || !options.OneWay;
            Signal<string>? query = options.Search ? Signal.Create(string.Empty) : null;
            Computed<IReadOnlyList<T>> shown = Computed.Create<IReadOnlyList<T>>(() => Shown(which, query));
            var side = new Side(which, shown, new SelectionModel<TKey>(checks ? SelectionMode.Multiple : SelectionMode.Single));
            side.CheckedCount = Computed.Create(() => CountChecked(side));
            side.ShownCount = Computed.Create(() => side.Shown.Get().Count);
            side.All = Computed.Create(() => AllOf(side));
            if (checks)
            {
                _ = Effect.Create(() => KeepExplicit(side));
            }

            Element title = which == TransferSide.Source ? options.SourceTitle : options.TargetTitle;
            Element header =
                checks ? Header(side, title)
                : title.IsNone ? default
                : title;
            Element search =
                query is null ? default
                : options.SearchField is { } field ? field(query)
                : SearchField(query);

            Element list = ListBox(
                    shown,
                    key,
                    side.Checks,
                    checks ? row : look => RemovableRow(look),
                    new ListBoxOptions<T, TKey>
                    {
                        IsEnabled = options.IsEnabled,
                        TextOf = textOf,
                        OnInvoke = checks ? null : Remove,
                        ScrollBars = options.ScrollBars,
                        RubberBandLook = options.RubberBandLook,
                    }
                )
                .FlexGrow(1)
                .MinHeight(0);
            if (!title.IsNone)
            {
                _ = list.LabelledBy(title);
            }

            side.List = list.Node;
            Element panel;
            if (options.Panel is { } arrange)
            {
                panel = arrange(new TransferPanelLook(which, header, search, list, side.ShownCount));
                RequirePlaced(panel, nameof(TransferOptions<T>.Panel), header, search, list);
            }
            else
            {
                var parts = new List<Element>(3);
                foreach (Element part in (ReadOnlySpan<Element>)[header, search, list])
                {
                    if (!part.IsNone)
                    {
                        parts.Add(part);
                    }
                }

                panel = Column(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(parts));
            }

            side.Panel = panel.FlexGrow(1).MinWidth(0);
            return side;
        }

        // The items a list shows: those of its side, and of them, while a search has text, those whose text contains it in either
        // case, in the order of the items.
        private List<T> Shown(TransferSide which, Signal<string>? query)
        {
            IReadOnlyList<T> all = items.Get();
            IReadOnlySet<TKey> chosen = target.Get();
            string text = query?.Get() ?? string.Empty;
            CompareInfo compare = CultureInfo.CurrentCulture.CompareInfo;
            var shown = new List<T>(all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                T item = all[i];
                if (chosen.Contains(key(item)) != (which == TransferSide.Target))
                {
                    continue;
                }

                if (text.Length > 0 && compare.IndexOf(textOf(item), text, CompareOptions.IgnoreCase) < 0)
                {
                    continue;
                }

                shown.Add(item);
            }

            return shown;
        }

        private int CountChecked(Side side)
        {
            IReadOnlyList<T> shown = side.Shown.Get();
            int count = 0;
            for (int i = 0; i < shown.Count; i++)
            {
                if (side.Checks.IsSelected(key(shown[i])) && Enabled(shown[i]))
                {
                    count++;
                }
            }

            return count;
        }

        private int EnabledCount(Side side)
        {
            IReadOnlyList<T> shown = side.Shown.Get();
            int enabled = 0;
            for (int i = 0; i < shown.Count; i++)
            {
                if (Enabled(shown[i]))
                {
                    enabled++;
                }
            }

            return enabled;
        }

        private bool? AllOf(Side side)
        {
            int enabled = EnabledCount(side);
            int count = side.CheckedCount.Get();
            return count == 0 ? false
                : count == enabled ? true
                : null;
        }

        // Control+A selects all of a list box's items as the keys left out of all, which would also check the items that cannot be
        // chosen and those that come into the list later: the checks are written again as the keys of the items that can be chosen.
        private void KeepExplicit(Side side)
        {
            _ = side.Checks.Count;
            if (side.Checks.HoldsLeftOut)
            {
                CheckAll(side, Untracked(side.Shown));
            }
        }

        private void CheckAll(Side side, IReadOnlyList<T> shown)
        {
            ReactiveRuntime.Batch(() =>
            {
                bool[] keep = new bool[shown.Count];
                for (int i = 0; i < shown.Count; i++)
                {
                    keep[i] = Enabled(shown[i]);
                }

                side.Checks.Clear();
                for (int i = 0; i < shown.Count; i++)
                {
                    if (keep[i])
                    {
                        side.Checks.Select(key(shown[i]));
                    }
                }
            });
        }

        // The header of a list that checks: the "all" check box, whose value follows the checks and whose press checks all the
        // items that can be chosen, or unchecks them when all are, and the title after it.
        private Element Header(Side side, Element title)
        {
            Signal<bool?> box = Signal.Create(Untracked(side.All));
            _ = Effect.Create(() => box.Set(side.All.Get()));
            _ = Effect.Create(() =>
            {
                bool? pressed = box.Get();
                bool? now = Untracked(side.All);
                if (pressed == now)
                {
                    return;
                }

                if (pressed == true)
                {
                    CheckAll(side, Untracked(side.Shown));
                }
                else if (pressed == false)
                {
                    side.Checks.Clear();
                }

                // A write of null, or one that changed no check (a list whose items are all disabled), shows the checks again.
                box.Set(Untracked(side.All));
            });
            var look = new TransferHeaderLook(side.Which, side.All, side.CheckedCount, side.ShownCount);
            IReadOnlySignal<PrimitiveStrings> strings = _strings;

            // A list with no item that can be chosen has its check box disabled, as Ant Design's (list.tsx line 265).
            Element made = options.Header is { } header ? header(look, box) : Checkbox(Box(), box);
            var check = new Element(tree, FirstFocusable(tree, made.Node));
            _ = check
                .Disabled(Computed.Create(() => EnabledCount(side) == 0))
                .Accessible(Computed.Create(() => new AccessibilityInfo { Name = strings.Get().TransferSelectAllLabel }));
            return (title.IsNone ? Row(made) : Row(made, title)).AlignItems(AlignItems.Center);
        }

        // A button that moves the checked items of a list to the other.
        private Element MoveButton(Side from, TransferMove move)
        {
            Computed<bool> enabled = Computed.Create(() => from.CheckedCount.Get() > 0);
            Element made = button(new TransferButtonLook(move, enabled), () => Move(from, move));
            var element = new Element(tree, FirstFocusable(tree, made.Node));
            from.Button = element.Node;
            IReadOnlySignal<PrimitiveStrings> strings = _strings;
            _ = element
                .Disabled(Computed.Create(() => !enabled.Get()))
                .Accessible(
                    Computed.Create(() =>
                        new AccessibilityInfo
                        {
                            Name = move == TransferMove.ToTarget ? strings.Get().TransferMoveRightLabel : strings.Get().TransferMoveLeftLabel,
                        }
                    )
                );
            return made;
        }

        // Moves the checked items of a list that can be chosen to the other list, empties the list's checks, and gives the focus
        // that was on the button to the list moved from, or to the other when it is empty.
        private void Move(Side from, TransferMove move)
        {
            IReadOnlyList<T> shown = Untracked(from.Shown);
            var moved = new List<TKey>();
            for (int i = 0; i < shown.Count; i++)
            {
                TKey k = key(shown[i]);
                if (from.Checks.PeekSelected(k) && Enabled(shown[i]))
                {
                    moved.Add(k);
                }
            }

            if (moved.Count == 0)
            {
                return;
            }

            var next = new HashSet<TKey>(target.Peek());
            foreach (TKey k in moved)
            {
                _ = move == TransferMove.ToTarget ? next.Add(k) : next.Remove(k);
            }

            bool focused = tree.WindowOfPart(from.Button).Focus.Focused == from.Button;
            ReactiveRuntime.Batch(() =>
            {
                from.Checks.Clear();
                target.Set(next);
            });
            if (focused)
            {
                Side other = from == _source ? _target : _source;
                _refocus = Untracked(from.Shown).Count > 0 ? from : other;
            }
        }

        // A row of the target list of a one-way transfer: the row's look, and the button that takes its item out.
        private Element RemovableRow(ListRowLook<T> look)
        {
            IReadOnlySignal<T> item = look.Item;
            Computed<bool> enabled = Computed.Create(() => Enabled(item.Get()));
            Element made = button(new TransferButtonLook(TransferMove.Remove, enabled), () => Remove(key(Untracked(item))));

            // The row takes the focus and Enter, so the button is no stop of Tab, whatever the function made: a press still presses
            // it, and assistive technology still reads it as a named button.
            var remove = new Element(tree, FirstFocusable(tree, made.Node));
            IReadOnlySignal<PrimitiveStrings> strings = _strings;
            _ = remove
                .Focusable(false)
                .Disabled(Computed.Create(() => !enabled.Get()))
                .Accessible(Computed.Create(() => new AccessibilityInfo { Name = strings.Get().TransferRemoveLabel }));
            if (options.RemovableRow is { } arrange)
            {
                Element arranged = arrange(look, made);
                RequirePlaced(arranged, nameof(TransferOptions<T>.RemovableRow), made);
                return arranged;
            }

            return Row(row(look).FlexGrow(1), made);
        }

        // Takes an item out of the target list, when it can be chosen.
        private void Remove(TKey k)
        {
            IReadOnlyList<T> all = Untracked(items);
            for (int i = 0; i < all.Count; i++)
            {
                if (Keys.Equals(key(all[i]), k) && !Enabled(all[i]))
                {
                    return;
                }
            }

            var next = new HashSet<TKey>(target.Peek());
            if (!next.Remove(k))
            {
                return;
            }

            // Enter on a row removes it from under the focus, which goes to the row's list, or to the source list when the target
            // list is empty (decision (16) of Issue #1595, as after a move).
            bool focused = InList(_target);
            ReactiveRuntime.Batch(() => target.Set(next));
            if (focused)
            {
                _refocus = Untracked(_target.Shown).Count > 0 ? _target : _source;
            }
        }

        // Whether the focus is on a node of a list: a row, or a node inside one.
        private bool InList(Side side)
        {
            for (NodeHandle at = tree.WindowOfPart(side.List).Focus.Focused; !at.IsNone; at = tree.Nodes.GetRef(at).Parent)
            {
                if (at == side.List)
                {
                    return true;
                }
            }

            return false;
        }

        // One of the two lists.
        private sealed class Side(TransferSide which, Computed<IReadOnlyList<T>> shown, SelectionModel<TKey> checks)
        {
            public TransferSide Which => which;

            public Computed<IReadOnlyList<T>> Shown => shown;

            public SelectionModel<TKey> Checks => checks;

            public Computed<int> CheckedCount { get; set; } = null!;

            public Computed<int> ShownCount { get; set; } = null!;

            public Computed<bool?> All { get; set; } = null!;

            public Element Panel { get; set; }

            public NodeHandle List { get; set; }

            public NodeHandle Button { get; set; }
        }
    }
}
