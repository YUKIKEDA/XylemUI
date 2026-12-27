using System.Numerics;
using XylemUI.RecordTextSwitches.Primitives;
using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <summary>
/// How wide a column view's columns are, and what shows after a node with no children (design §13.1, "The list and data group",
/// "Column view").
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
public sealed record ColumnViewOptions<T>
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ColumnViewOptions";
        }

        var text = RecordText.Begin("ColumnViewOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the width of each column, in logical pixels; <see langword="null"/>, the default, for a theme's, or 220 without one. A
    /// width the app sets wins over a theme's (design §13.1, "列で階層を見せる一覧の値").
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not <see langword="null"/> or a finite number above 0.</exception>
    public float? ColumnWidth
    {
        get;
        init =>
            field =
                value is null || (float.IsFinite(value.Value) && value.Value > 0)
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(ColumnWidth), value, "A column's width is a finite number above 0.");
    }

    /// <summary>
    /// Gets what makes the column a node with no children shows after it while it ends the path (design §13.1, "Column view"; the
    /// answer to question 45 asked on Issue #1323), as Qt's preview widget does, from the node's item; <see langword="null"/>, the
    /// default, shows no column there. It is called when such a node comes to the end of the path, and the signal takes the item's new
    /// value while the node stays there. The column is as wide as the others, and assistive technology reads its content after the
    /// path's nodes.
    /// </summary>
    public Func<IReadOnlySignal<T>, Element>? Preview { get; init; }

    /// <summary>
    /// Gets when the view's scroll bars show, how thick they are, and what draws them (design §13.1, "The parts that take scroll
    /// bars"); <see langword="null"/> for the defaults, which follow the OS and draw nothing. The view puts a horizontal bar over its
    /// box that scrolls across, and passes the same options to each column's list box for its vertical bar; a theme passes its own,
    /// such as Fluent's.
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }

    /// <summary>
    /// Gets whether a node can be chosen, for a cascader (design §13.1, "多段の Select（Cascader）"); <see langword="null"/> lets every
    /// node be chosen. A row that cannot is disabled, and the keys pass over it.
    /// </summary>
    internal Func<T, bool>? IsEnabled { get; init; }

    /// <summary>
    /// Gets what Enter, a double click, and assistive technology's click on a row do in a cascader, from the depth of the row's
    /// column, once the path ends at the row's node; <see langword="null"/> for nothing, when Enter goes on to the view's ancestors.
    /// </summary>
    internal Action<int>? OnInvoke { get; init; }

    /// <summary>
    /// Gets what gives the children of the path's node at a depth, in place of the view's function, for a cascader that reads them
    /// by the path to the node (design §13.1, "多段の Select（Cascader）"); <see langword="null"/> for the view's function.
    /// </summary>
    internal Func<int, T, IReadOnlySignal<IReadOnlyList<T>>>? ChildrenAt { get; init; }

    /// <summary>
    /// Gets what gives a column its width from its items and the view's box, whose text style the rows take, in place of
    /// <see cref="ColumnWidth"/>, for a cascader whose columns fit their texts (design §13.1, "多段の Select（Cascader）"); it runs when
    /// the column is made and again when what it reads changes, never as the column scrolls or takes the focus. A column whose width
    /// it gives has no grip. <see langword="null"/> for the widths of <see cref="ColumnWidth"/> and the grips.
    /// </summary>
    internal Func<Handle<UiNode>, IReadOnlyList<T>, float>? FitWidth { get; init; }

    /// <summary>
    /// Gets what a theme does to each column it shows, a preview's included, from its element and its depth, once when the column is
    /// made: Fluent's column view draws the line at its right edge (design §13.1, "列で階層を見せる一覧の値"), and Fluent's cascader the
    /// line before each column but the first; <see langword="null"/> for nothing.
    /// </summary>
    internal Action<Element, int>? DressColumn { get; init; }
}

/// <content>
/// The column view (design §13.1, "The list and data group", "Column view").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// The width of a column view's grip, inside each column at its right edge, after the column's list: a theme that insets a
    /// column's rows alike on both sides takes it off the inset at the end (design §13.1, "列で階層を見せる一覧の値").
    /// </summary>
    internal const float ColumnViewGripWidth = 6;

    /// <summary>
    /// Makes a column view, the Miller columns of Qt's <c>QColumnView</c> (design §13.1, "The list and data group", "Column view"): the
    /// roots in the first column, and after each node of the path the node's children in a column of their own, side by side in a box
    /// that scrolls across and shows a column as it comes. Each column is a list box of <see cref="SelectionMode.Single"/>
    /// (<see cref="ListBox{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, ListBoxOptions{T, TKey}?)"/>)
    /// whose selected row is the path's node: moving in a column selects the node reached and shows its children after it, the left
    /// arrow moves to the parent in the column before and the right arrow to the first child in the column after
    /// (<see cref="ColumnViewActions"/>). The box that scrolls across has a horizontal scroll bar, and each column a vertical one, as
    /// <see cref="ColumnViewOptions{T}.ScrollBars"/> says. Typing finds a node in the focused column. Tab stops once in the view, in
    /// the column focused last, or, with none, in the column of the path's last node. Assistive technology reads a tree whose items
    /// have their level, their place and count among their siblings, and whether they are open: each column's items are the children
    /// of the node chosen in the column before (<see cref="ElementExtensions.AccessibleOwner"/>), whose row stays made outside its
    /// column's range. The view has no look of its own.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key; the keys of a node's children differ.</typeparam>
    /// <param name="roots">The nodes of the first column, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="children">The function that gives a node's children; the view calls it once for a node while the node is on the
    /// path, and follows the list it returns.</param>
    /// <param name="hasChildren">Whether a node has children, so that a column shows after it when it is on the path.</param>
    /// <param name="path">The keys of the nodes chosen, from a root down, which the app keeps; the view writes a new list when the user
    /// chooses a node, and writes it shorter when a key is not a child of the node before it (one gone included).</param>
    /// <param name="textOf">The text of an item, which typing finds it by; it returns a text the item keeps.</param>
    /// <param name="row">Makes the look of a row: its level is its column's number from 1, and it is open while its node is on the
    /// path and has children. The row is the node it returns, which the view makes take the focus.</param>
    /// <param name="options">The width of the columns, the preview, and the scroll bars; the defaults when <see langword="null"/>.</param>
    /// <returns>The view's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element ColumnView<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<IReadOnlyList<TKey>> path,
        Func<T, string> textOf,
        Func<TreeRowLook<T>, Element> row,
        ColumnViewOptions<T>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(hasChildren);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(textOf);
        ArgumentNullException.ThrowIfNull(row);
        RequireScope(nameof(ColumnView));
        return new ColumnViewState<T, TKey>(roots, key, children, hasChildren, path, textOf, row, options ?? new ColumnViewOptions<T>()).Build();
    }

    // One column view: the columns the path shows, by depth, and the column Tab stops in.
    private sealed class ColumnViewState<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<IReadOnlyList<TKey>> path,
        Func<T, string> textOf,
        Func<TreeRowLook<T>, Element> look,
        ColumnViewOptions<T> options
    )
        where TKey : notnull
    {
        // The width a drag leaves a column at least (Qt's QColumnView::initializeColumn, qcolumnview.cpp line 770).
        private const float MinimumWidth = 100;

        // The width of a column when neither the app nor a theme gives one.
        private const float DefaultWidth = 220;

        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        // The column itself is no node of the accessibility tree: its rows are the tree's items.
        private static readonly AccessibilityInfo NoNode = new() { Role = SemanticsRole.None };

        private readonly Func<T, TKey> _key = key;
        private readonly Func<T, bool> _hasChildren = hasChildren;
        private readonly Func<T, string> _textOf = textOf;
        private readonly Func<TreeRowLook<T>, Element> _look = look;
        private readonly Signal<IReadOnlyList<Column>> _columns = Signal.Create<IReadOnlyList<Column>>(Array.Empty<Column>());
        private readonly List<ColumnState?> _made = [];
        private readonly List<Column> _next = [];
        private readonly ScrollState _scroll = new();

        // The width of the column at each depth, which a drag of the column's grip sets (the answer to question 48 asked on Issue #1323).
        private readonly List<float> _widths = [];

        // The row of the path's node at each depth, which owns the next column's items in the accessibility tree (design §13.1,
        // "列をまたぐ a11y の入れ子", question 46); default while the row is not made.
        private readonly List<Signal<Element>> _pathRows = [];

        // The view's box, whose text style a column that fits its texts measures them in.
        private Handle<UiNode> _box;

        // The number of the roots the tree's node holds as its count.
        private int _rootCount = -1;

        // The grip being dragged: the column's depth and node, where the drag started, and the width it started at.
        private int _dragDepth = -1;
        private Handle<UiNode> _dragColumn;
        private float _dragFrom;
        private float _dragWidth;

        // The keys of the path's nodes that have children and the children's lists, depth by depth, which the view follows while
        // the path keeps the keys up to the node: a key is unique only among its siblings, so a node's list is read again when a key
        // before it changed (Issue #1595). The ones of the path before.
        private List<(TKey Key, IReadOnlySignal<IReadOnlyList<T>> List)> _childrenOf = [];
        private List<(TKey Key, IReadOnlySignal<IReadOnlyList<T>> List)> _childrenBefore = [];

        // The number of the last column made, which tells a column from one made later at the same depth after the same key.
        private int _serial;

        // The path's length that its keys reach, and the column Tab stops in.
        private int _valid;
        private int _tab = -1;

        // The column focused last, which Tab stops in; -1 while none was focused, when Tab stops in the path's last node's column.
        private int _focusedColumn = -1;
        private bool _reveal;

        // The scroll bars of the view's box and of each column; the columns read them here, as a primary constructor's parameter is
        // not a member of the view.
        private ScrollBarOptions? Bars => options.ScrollBars;

        // The options, which the columns read here for the same reason.
        private ColumnViewOptions<T> Settings => options;

        // The path, which a row reads to know whether its node ends it.
        private Signal<IReadOnlyList<TKey>> Path => path;

        public Element Build()
        {
            _ = Effect.Create(Follow);
            Element box = Row();
            _box = box.Node;
            box = box.Overflow(Overflow.Scroll, Overflow.Visible)
                .MinHeight(0)
                .ScrollState(_scroll)
                .For(_columns, static c => c.Id, MakeColumn)
                .ScrollBars(Bars)
                .OnActionsOf<ColumnViewAction>(Act);
            UiTree tree = box.Tree!;
            Handle<UiNode> node = box.Node;
            _ = Effect.Create(() => CountRoots(tree, node));
            _ = Effect.Create(Reveal);
            return box;
        }

        // The tree's node holds the count of the roots, the first column's items: the column itself is no node (design §4.4.1, "The
        // count on the container"). The other columns' counts are on their owners' nodes.
        private void CountRoots(UiTree tree, Handle<UiNode> node)
        {
            int count = roots.Get().Count;
            if (count != _rootCount)
            {
                _rootCount = count;
                tree.SetPartAccessibility(node, count > 0 ? new AccessibilityInfo { Role = SemanticsRole.Tree, SizeOfSet = count } : Roles.Tree);
            }
        }

        // The signal of the row of the path's node at a depth.
        private Signal<Element> PathRowAt(int depth)
        {
            while (_pathRows.Count <= depth)
            {
                _pathRows.Add(Signal.Create<Element>(default));
            }

            return _pathRows[depth];
        }

        // The index of the path's node in the column at a depth, whose row the column keeps made; -1 for none.
        private int KeptIndexAt(int depth)
        {
            IReadOnlyList<TKey> keys = path.Peek();
            return depth < Math.Min(_valid, keys.Count) && depth < _made.Count && _made[depth] is { } column ? column.IndexOfKey(keys[depth]) : -1;
        }

        // Reads the path from the roots down: the columns it shows, its length that its keys reach (written back when shorter), and
        // the selected row of each column.
        private void Follow()
        {
            IReadOnlyList<TKey> keys = path.Get();
            IReadOnlySignal<IReadOnlyList<T>> source = roots;
            IReadOnlyList<T> items = roots.Get();
            (_childrenOf, _childrenBefore) = (_childrenBefore, _childrenOf);
            _childrenOf.Clear();
            _next.Clear();
            _next.Add(ColumnOf(0, default!, source, kept: true));
            int valid = 0;
            bool kept = true;
            for (int depth = 0; depth < keys.Count; depth++)
            {
                int at = Find(items, keys[depth]);
                if (at < 0)
                {
                    break;
                }

                valid = depth + 1;
                T item = items[at];
                if (!_hasChildren(item))
                {
                    if (options.Preview is not null)
                    {
                        _next.Add(PreviewOf(depth + 1, keys[depth], item, kept));
                    }

                    break;
                }

                kept = kept && depth < _childrenBefore.Count && Keys.Equals(_childrenBefore[depth].Key, keys[depth]);
                IReadOnlySignal<IReadOnlyList<T>> list =
                    kept ? _childrenBefore[depth].List
                    : options.ChildrenAt is { } childrenAt ? childrenAt(depth, item)
                    : children(item);
                _childrenOf.Add((keys[depth], list));
                source = list;
                items = list.Get();
                _next.Add(ColumnOf(depth + 1, keys[depth], source, kept));
            }

            _childrenBefore.Clear();
            _valid = valid;
            if (!SameColumns())
            {
                _columns.Set(_next.ToArray());
                _reveal = true;
            }

            // The column focused last, or, with none, the column of the path's last node (design §13.1; question 49).
            int tab = _focusedColumn >= 0 ? Math.Min(_focusedColumn, _next.Count - 1) : Math.Max(0, Math.Min(valid, _next.Count) - 1);
            SetTab(tab);
            for (int depth = 0; depth < _made.Count; depth++)
            {
                _made[depth]?.Show(depth < valid ? keys[depth] : default!, depth < valid);
            }

            if (valid < keys.Count)
            {
                path.Set(Prefix(keys, valid));
            }
        }

        // The column of a depth and a parent, the one shown when it is the same.
        private Column ColumnOf(int depth, TKey parent, IReadOnlySignal<IReadOnlyList<T>> source, bool kept)
        {
            IReadOnlyList<Column> shown = _columns.Peek();
            return kept && depth < shown.Count && shown[depth].Id.Matches(depth, parent, preview: false)
                ? shown[depth]
                : new Column(new ColumnId(depth, parent, preview: false, ++_serial), source, null);
        }

        // The preview column after a node with no children, the one shown when it is the same, with the node's item.
        private Column PreviewOf(int depth, TKey parent, T item, bool kept)
        {
            IReadOnlyList<Column> shown = _columns.Peek();
            if (kept && depth < shown.Count && shown[depth].Id.Matches(depth, parent, preview: true))
            {
                shown[depth].Item!.Set(item);
                return shown[depth];
            }

            return new Column(new ColumnId(depth, parent, preview: true, ++_serial), roots, Signal.Create(item));
        }

        // The width of the column at a depth.
        private float WidthAt(int depth)
        {
            while (_widths.Count <= depth)
            {
                _widths.Add(options.ColumnWidth ?? DefaultWidth);
            }

            return _widths[depth];
        }

        private bool SameColumns()
        {
            IReadOnlyList<Column> shown = _columns.Peek();
            if (shown.Count != _next.Count)
            {
                return false;
            }

            for (int i = 0; i < shown.Count; i++)
            {
                if (shown[i] != _next[i])
                {
                    return false;
                }
            }

            return true;
        }

        private int Find(IReadOnlyList<T> items, TKey k)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (Keys.Equals(_key(items[i]), k))
                {
                    return i;
                }
            }

            return -1;
        }

        private static TKey[] Prefix(IReadOnlyList<TKey> keys, int count)
        {
            var prefix = new TKey[count];
            for (int i = 0; i < count; i++)
            {
                prefix[i] = keys[i];
            }

            return prefix;
        }

        private Element Dressed(Element column, int depth)
        {
            options.DressColumn?.Invoke(column, depth);
            return column;
        }

        private Element MakeColumn(IReadOnlySignal<Column> spec)
        {
            Column column = spec.Get();
            int depth = column.Id.Depth;
            float width = WidthAt(depth);
            if (column.Item is { } preview)
            {
                return Dressed(Row(options.Preview!(preview)).Width(width).MinWidth(width), depth);
            }

            var state = new ColumnState(this, depth, column.Items);
            Element list = state.Build();
            if (depth > 0)
            {
                _ = list.AccessibleOwner(PathRowAt(depth - 1));
            }

            UiTree tree = list.Tree!;
            tree.SetStyle(
                list.Node,
                tree.WrittenStyleOf(list.Node) with
                {
                    FlexGrow = 1,
                    FlexShrink = 1,
                    FlexBasis = Length.Px(0),
                    MinWidth = Length.Px(0),
                }
            );

            Element element = Row(list)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) =>
                {
                    _focusedColumn = depth;
                    SetTab(depth);
                });
            _ = Dressed(element, depth);
            if (options.FitWidth is { } fit)
            {
                FitColumn(element, column.Items, fit);
            }
            else
            {
                _ = element.Width(width).MinWidth(width);
                AddGrip(tree, element, depth);
            }

            while (_made.Count <= depth)
            {
                _made.Add(null);
            }

            _made[depth] = state;
            Scope.OnCleanup(() =>
            {
                if (depth < _made.Count && _made[depth] == state)
                {
                    _made[depth] = null;
                }
            });
            IReadOnlyList<TKey> keys = path.Peek();
            bool chosen = depth < Math.Min(_valid, keys.Count);
            state.Show(chosen ? keys[depth] : default!, chosen);
            state.Watch();
            return element;
        }

        // The grip at a column's right edge, whose drag sets the column's width: no look of its own, and no node of the
        // accessibility tree.
        private void AddGrip(UiTree tree, Element element, int depth)
        {
            Element grip = Box().Width(ColumnViewGripWidth).Cursor(CursorKind.ResizeEW);
            tree.SetPartAccessibility(grip.Node, Roles.Excluded);
            tree.AppendChild(element.Node, grip.Node);
            Handle<UiNode> gripNode = grip.Node;
            Handle<UiNode> columnNode = element.Node;
            _ = grip.On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) =>
                {
                    if (e.Button == PointerButton.Left)
                    {
                        e.StopPropagation();
                        e.Capture(new Element(tree, gripNode));
                        (_dragDepth, _dragColumn, _dragFrom, _dragWidth) = (depth, columnNode, e.Position.X, WidthAt(depth));
                    }
                })
                .On(PointerEventKind.Move, EventPhase.Bubble, DragGrip)
                .On(PointerEventKind.Up, EventPhase.Bubble, (in PointerEvent _) => _dragDepth = -1)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, (in PointerEvent _) => _dragDepth = -1);
        }

        // A column's width from its texts, written when it changes: the function reads the items and what else it follows, and
        // nothing the column's scrolling or focus writes.
        private void FitColumn(Element element, IReadOnlySignal<IReadOnlyList<T>> items, Func<Handle<UiNode>, IReadOnlyList<T>, float> fit)
        {
            float wrote = -1;
            _ = Effect.Create(() =>
            {
                float width = fit(_box, items.Get());
                if (width != wrote)
                {
                    wrote = width;
                    _ = element.Width(width).MinWidth(width);
                }
            });
        }

        // A drag of a grip sets its column's width, 100 at least.
        private void DragGrip(in PointerEvent e)
        {
            if (_dragDepth < 0)
            {
                return;
            }

            e.StopPropagation();
            float width = Math.Max(MinimumWidth, _dragWidth + e.Position.X - _dragFrom);
            _widths[_dragDepth] = width;
            UiTree tree = e.Target.Tree!;
            if (tree.Nodes.IsAlive(_dragColumn))
            {
                LayoutStyle style = tree.WrittenStyleOf(_dragColumn);
                tree.SetStyle(_dragColumn, style with { Width = Length.Px(width), MinWidth = Length.Px(width) });
            }
        }

        // The column Tab stops in; the others are no stop.
        private void SetTab(int depth)
        {
            if (depth == _tab)
            {
                return;
            }

            int before = _tab;
            _tab = depth;
            if (before >= 0 && before < _made.Count)
            {
                _made[before]?.ShowTab();
            }

            if (depth < _made.Count)
            {
                _made[depth]?.ShowTab();
            }
        }

        // A column chose a node, or let its node go: the path to the column, and the node.
        private void Chose(int depth, TKey k, bool has)
        {
            IReadOnlyList<TKey> keys = path.Peek();
            if (has ? depth < keys.Count && Keys.Equals(keys[depth], k) && depth < _valid : depth >= keys.Count)
            {
                return;
            }

            int count = Math.Min(depth, keys.Count);
            var next = new TKey[count + (has ? 1 : 0)];
            for (int i = 0; i < count; i++)
            {
                next[i] = keys[i];
            }

            if (has)
            {
                next[count] = k;
            }

            path.Set(next);
        }

        // A row was invoked: the path ends at its node, and the view's owner is told the depth.
        private void Invoked(int depth, TKey k)
        {
            Chose(depth, k, has: true);
            Cut(depth + 1);
            options.OnInvoke!(depth);
        }

        // Cuts the path before a depth.
        private void Cut(int depth)
        {
            IReadOnlyList<TKey> keys = path.Peek();
            if (keys.Count > depth)
            {
                path.Set(Prefix(keys, depth));
            }
        }

        // The left and the right arrows (design §13.1, "Keys"; the answer to question 44 asked on Issue #1323).
        private void Act(in ActionEvent<ColumnViewAction> e)
        {
            for (int depth = 0; depth < _made.Count; depth++)
            {
                if (_made[depth] is not { } column || !column.HasFocus(e.TargetNode))
                {
                    continue;
                }

                if (e.Action.ToChild)
                {
                    if (depth + 1 < _made.Count && _made[depth + 1] is { } next && depth < _valid)
                    {
                        next.FocusFirst();
                    }
                }
                else if (depth > 0 && _made[depth - 1] is { } previous && depth - 1 < _valid)
                {
                    // The parent is the column's selected row already: the path is cut after it.
                    previous.FocusKey(path.Peek()[depth - 1]);
                    Cut(depth);
                }

                return;
            }

            e.Propagate();
        }

        // Scrolls across to the last column after the columns changed, once the box's range holds it. The box's viewport is read too,
        // so that a change made before the first layout is settled by it, and a later change of the range (a grip's drag) does not
        // scroll.
        private void Reveal()
        {
            Vector2 max = _scroll.MaxOffset.Get();
            float viewport = _scroll.Viewport.Get().Width;
            int count = _columns.Get().Count;
            if (!_reveal)
            {
                return;
            }

            float total = 0;
            for (int depth = 0; depth < count; depth++)
            {
                total += WidthAt(depth);
            }

            float end = total - viewport;
            if (max.X + 0.5f >= end)
            {
                _reveal = false;
                _scroll.ScrollTo(new Vector2(end, _scroll.OffsetValue.Y));
            }
        }

        // The place of a column: its depth, and the key of the node it shows the children of (none for the roots).
        private readonly struct ColumnId(int depth, TKey parent, bool preview, int serial) : IEquatable<ColumnId>
        {
            public int Depth { get; } = depth;

            public TKey Parent { get; } = parent;

            public bool Preview { get; } = preview;

            // The column's number among the columns made, which keeps two columns after nodes of the same key apart.
            public int Serial { get; } = serial;

            // Whether the column is at a depth after a node of a key, a preview or not.
            public bool Matches(int depth, TKey parent, bool preview) =>
                Depth == depth && Preview == preview && (depth == 0 || Keys.Equals(Parent, parent));

            public bool Equals(ColumnId other) => Serial == other.Serial;

            public override bool Equals(object? obj) => obj is ColumnId other && Equals(other);

            public override int GetHashCode() => Serial;
        }

        // A column the path shows.
        private sealed class Column(ColumnId id, IReadOnlySignal<IReadOnlyList<T>> items, Signal<T>? item)
        {
            public ColumnId Id { get; } = id;

            public IReadOnlySignal<IReadOnlyList<T>> Items { get; } = items;

            // The item a preview column shows; null for a column of nodes.
            public Signal<T>? Item { get; } = item;
        }

        // A column: a list box of one selected row, the path's node at its depth.
        private sealed class ColumnState : ListBoxState<T, TKey>
        {
            private readonly ColumnViewState<T, TKey> _view;
            private readonly int _depth;
            private readonly AccessibilityInfo?[] _infos = new AccessibilityInfo?[4];

            public ColumnState(ColumnViewState<T, TKey> view, int depth, IReadOnlySignal<IReadOnlyList<T>> items)
                : base(
                    items,
                    view._key,
                    new SelectionModel<TKey>(SelectionMode.Single),
                    static _ => default,
                    new ListBoxOptions<T, TKey>
                    {
                        TextOf = view._textOf,
                        IsEnabled = view.Settings.IsEnabled,
                        OnInvoke = view.Settings.OnInvoke is null ? null : k => view.Invoked(depth, k),
                        RubberBand = false,
                        ScrollBars = view.Bars,
                        Virtual = new VirtualOptions { KeptIndex = () => view.KeptIndexAt(depth) },
                    }
                )
            {
                _view = view;
                _depth = depth;
            }

            protected override string KeyContext => PrimitiveKeyBindings.ListBoxContext + " " + PrimitiveKeyBindings.ColumnViewContext;

            protected override bool CanMove => false;

            protected override bool TakesTab => _view._tab == _depth;

            protected override AccessibilityInfo ListInfo() => NoNode;

            protected override Element MakeLook(IReadOnlySignal<T> item, TKey k, IReadOnlySignal<bool> isSelected)
            {
                Func<T, bool> has = _view._hasChildren;
                Computed<bool> open = Computed.Create(() => isSelected.Get() && has(item.Get()));
                Signal<IReadOnlyList<TKey>> path = _view.Path;
                int depth = _depth;
                Computed<bool> end = Computed.Create(() => isSelected.Get() && path.Get().Count == depth + 1);

                // Assistive technology's expand chooses the node, and its collapse cuts the path before it.
                return _view
                    ._look(new TreeRowLook<T>(item, _depth + 1, isSelected, open, null) { IsPathEnd = end })
                    .OnExpand(() => _view.Chose(_depth, k, has: true))
                    .OnCollapse(() => _view.Cut(_depth));
            }

            // The selected row is the path's node, which owns the next column's items; a row deselected or gone owns them no more.
            protected override void RowSelectionChanged(Handle<UiNode> node, bool selected)
            {
                Signal<Element> pathRow = _view.PathRowAt(_depth);
                var row = new Element(Tree, node);
                if (selected)
                {
                    pathRow.Set(row);
                }
                else if (pathRow.Peek().Equals(row))
                {
                    pathRow.Set(default);
                }
            }

            // A row's information: a tree's item with its level, whether it is on the path, and whether it opens and is open.
            protected override AccessibilityInfo RowInfo(TKey k, bool selected)
            {
                int at = IndexOf(k);
                IReadOnlyList<T> items = ItemsRead;
                bool expandable = at >= 0 && at < items.Count && _view._hasChildren(items[at]);
                int index = (selected ? 1 : 0) + (expandable ? 2 : 0);
                return _infos[index] ??= new AccessibilityInfo
                {
                    Role = SemanticsRole.TreeItem,
                    Level = _depth + 1,
                    States =
                        SemanticsStates.Selectable
                        | (selected ? SemanticsStates.Selected : SemanticsStates.None)
                        | (expandable ? SemanticsStates.Expandable : SemanticsStates.None)
                        | (expandable && selected ? SemanticsStates.Expanded : SemanticsStates.None),
                };
            }

            public void Show(TKey k, bool has)
            {
                if (has)
                {
                    if (!Selection.PeekSelected(k))
                    {
                        // The row the column keeps made is another one: the next frame's materialization makes it.
                        Selection.Select(k);
                        Tree.WindowOfPart(_view._box).NoteWork();
                    }
                }
                else if (Selection.PeekCount > 0)
                {
                    Selection.Clear();
                }
            }

            public void ShowTab() => ShowStops();

            // From now on the path follows the column's selected row.
            public void Watch() => _ = Effect.Create(Chosen);

            public bool HasFocus(Handle<UiNode> node) => TryRowKey(node, out _);

            public int IndexOfKey(TKey k) => IndexOf(k);

            public void FocusFirst()
            {
                if (ItemsRead.Count > 0)
                {
                    MoveTo(0, 0, extend: false, keep: false);
                }
            }

            public void FocusKey(TKey k)
            {
                int at = IndexOf(k);
                if (at >= 0)
                {
                    MoveTo(at, at, extend: false, keep: false);
                }
            }

            // The column's selected row changed: the path follows it.
            private void Chosen()
            {
                _ = Selection.Count;
                bool has = false;
                TKey chosen = default!;
                foreach (TKey k in Selection.HeldKeys)
                {
                    (chosen, has) = (k, true);
                }

                _view.Chose(_depth, chosen, has);
            }
        }
    }
}
