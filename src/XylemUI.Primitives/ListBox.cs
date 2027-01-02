using XylemUI.RecordTextSwitches.Primitives;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// What the function that makes a list box's row sees of it (design §13.1, "The list and data group", "The looks"): the item,
/// whether it is selected, and whether a drag moves it. A selected row also has the pseudo-state <c>Selected</c>, which a look shows
/// with <see cref="ElementExtensions.Selected"/>; the signal is for the values that change the row's structure.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <param name="Item">The item, written again when the item of the row's key changes.</param>
/// <param name="IsSelected">Whether the row's item is selected.</param>
/// <param name="IsMoving">Whether a drag of <see cref="ListBoxOptions{T, TKey}.OnMove"/> moves the row (design §13.1, "Reordering",
/// and the owner's decision 8 in Issue #1095's comment 7947790230): true from the drag's start to its end, dropped or cancelled, for
/// each row that moves, a row made while the drag goes on included, and always for the preview made from the look. A drag ends the
/// row's pressed state, so a theme shows the row that moves with this signal. Alt and an arrow move rows without it.</param>
public readonly record struct ListRowLook<T>(IReadOnlySignal<T> Item, IReadOnlySignal<bool> IsSelected, IReadOnlySignal<bool> IsMoving)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ListRowLook";
        }

        var text = RecordText.Begin("ListRowLook");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// Which way a list box runs, which of its items can be chosen, how they are found by typing, and what invokes them (design §13.1,
/// "The list and data group").
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <typeparam name="TKey">The type of an item's key.</typeparam>
public sealed record ListBoxOptions<T, TKey>
    where TKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ListBoxOptions";
        }

        var text = RecordText.Begin("ListBoxOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets which way the rows run: <see cref="SemanticsOrientation.Vertical"/>, the default, scrolls down and moves with the up and
    /// the down arrows; <see cref="SemanticsOrientation.Horizontal"/> scrolls across and moves with the left and the right arrows.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is <see cref="SemanticsOrientation.None"/> or no orientation.</exception>
    public SemanticsOrientation Orientation
    {
        get;
        init =>
            field = value is SemanticsOrientation.Vertical or SemanticsOrientation.Horizontal
                ? value
                : throw new ArgumentOutOfRangeException(nameof(Orientation), value, "A list box runs vertically or horizontally.");
    } = SemanticsOrientation.Vertical;

    /// <summary>
    /// Gets a value indicating whether a list of <see cref="SelectionMode.Single"/> always has an item selected while it has items
    /// (design §13.1, round 1's question 5): Control does not take the selected row out, the first item that can be chosen is
    /// selected when none is. The list does not tell assistive technology that a selection is required: AccessKit would also make
    /// it a field that a form requires (design §13.1, Issue #1447). <see langword="false"/> by default.
    /// </summary>
    public bool SelectionRequired { get; init; }

    /// <summary>
    /// Gets whether an item can be chosen; <see langword="null"/>, the default, lets every item be chosen. A row that cannot is
    /// disabled, and the keys pass over it.
    /// </summary>
    public Func<T, bool>? IsEnabled { get; init; }

    /// <summary>
    /// Gets the text an item is found by when the user types its first letters, as a select finds an option; <see langword="null"/>,
    /// the default, finds none. It is called for the items in turn at each letter, so it returns a text the item keeps.
    /// </summary>
    public Func<T, string>? TextOf { get; init; }

    /// <summary>
    /// Gets what invokes an item (design §13.1, "Invoking"): Enter, a double click, and assistive technology's click on a row of a list
    /// that selects, and a click, Enter, and Space on a row of a list of <see cref="SelectionMode.None"/>; <see langword="null"/>,
    /// the default, for nothing, when Enter goes on to the list's ancestors.
    /// </summary>
    public Action<TKey>? OnInvoke { get; init; }

    /// <summary>
    /// Gets what is asked to move rows (design §13.1, "Reordering"); <see langword="null"/>, the default, for a list whose rows do not
    /// move. The list moves none itself: it gives the keys of the rows to move, in the order of the items, and where they go, and the
    /// app writes the items again. The rows that move are the selected rows when the row moved is selected, and else that row alone.
    /// A row dragged with the left button, or held and dragged by a touch or a pen, moves them to where it is released in the list:
    /// meanwhile the rows between move aside by the dragged row's length and the dragged row shows at the place, by a transform the
    /// list writes on the rows (a look's own transform on a row is replaced while it moves); released outside the list, nothing
    /// moves. Alt and the up or the down arrow (the left or the right arrow in a horizontal list) move them one place past the row
    /// before or after them; a move that would leave the order as it is asks nothing. After a move by the keys, the focused row is
    /// brought into view only when the app writes the items inside the call; items written later (after a confirmation, or from a
    /// task) move the rows without bringing the focused one into view. The list of keys is the list's own, read during the call:
    /// copy it to keep it. A list made with groups does not move its rows.
    /// </summary>
    public Action<IReadOnlyList<TKey>, MoveTarget<TKey>>? OnMove { get; init; }

    /// <summary>
    /// Gets what makes the preview that follows the pointer while rows are dragged to move them, from the keys of the rows that move
    /// (the list's own list, read during the call), as WinUI's shows their count; <see langword="null"/>, the default, makes the look
    /// of the row dragged again for its item. It is called when a drag starts.
    /// </summary>
    public Func<IReadOnlyList<TKey>, Element>? MovePreview { get; init; }

    /// <summary>
    /// Gets how the rows slide to the shifts a drag of <see cref="OnMove"/> writes on them (design §13.1, "Reordering", and the
    /// owner's decision 12 in Issue #1095); <see langword="null"/>, the default, moves them at once. From a drag's start the rows
    /// follow their shifts over the duration: those that make room and the dragged row going to the place, along a list or across the
    /// tiles of a grid view. After a drop the app answers by writing the moved items, and the rows take their new places at once, so
    /// that a row does not slide again from its shift; when the items are not written in the call (the app refused the move, or
    /// writes it later), and after a drag that drops nothing (Escape, or a release outside the list), the rows slide back, and items
    /// written while they slide put them at their places at once. The OS's setting of reduced motion moves them at once. A list made
    /// with groups moves no rows and reads none.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The duration is not more than 0.</exception>
    public MoveTransition? MoveTransition
    {
        get;
        init =>
            field =
                value is not { } motion || motion.Duration > TimeSpan.Zero
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(MoveTransition), value, "A slide lasts more than 0.");
    }

    /// <summary>
    /// Gets a value indicating whether a drag from the list's empty room selects the rows of the rectangle it spans (design §13.1,
    /// "Rubber band selection"), in a list of <see cref="SelectionMode.Multiple"/> or <see cref="SelectionMode.Extended"/>;
    /// <see langword="true"/> by default. The selection follows each move: in an extended list the rows replace it, with Control
    /// they are added, with Shift taken out, and with both toggled; in a multiple list they are added. At an edge the list scrolls by
    /// itself, and rows not made yet are taken by their positions.
    /// </summary>
    public bool RubberBand { get; init; } = true;

    /// <summary>
    /// Gets what makes the rectangle a rubber band draws, over the rows, as long as the rectangle; <see langword="null"/>, the
    /// default, draws none, and the rows are selected all the same. It is called once, when the list is made.
    /// </summary>
    public Func<Element>? RubberBandLook { get; init; }

    /// <summary>
    /// Gets a value indicating whether a group's header stays at the start of the viewport while the rows of its group scroll under
    /// it, until the next header pushes it out (design §13.1, "Group headers"); <see langword="true"/> by default. Only a list made
    /// with groups reads it.
    /// </summary>
    public bool StickyGroupHeaders { get; init; } = true;

    /// <summary>
    /// Gets how the list makes its rows; <see langword="null"/> for the defaults. A list made with groups sets the options'
    /// <see cref="VirtualOptions.StickyParent"/>, <see cref="VirtualOptions.AccessibleParent"/>,
    /// <see cref="VirtualOptions.AccessibleItem"/>, <see cref="VirtualOptions.AccessiblePlace"/>, and
    /// <see cref="VirtualOptions.AccessibleCount"/> itself, in place of these.
    /// </summary>
    public VirtualOptions? Virtual { get; init; }

    /// <summary>
    /// Gets when the list's scroll bars show, how thick they are, and what draws them (design §13.1, "The parts that take scroll
    /// bars"); <see langword="null"/> for the defaults, which follow the OS and draw nothing. The list puts them over its box with
    /// <see cref="Primitive.ScrollBars"/>; a theme passes its own, such as Fluent's.
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }
}

/// <content>
/// The list box (design §13.1, "The list and data group").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a list box (design §13.1, "The list and data group"): a box that scrolls along its orientation and makes a row for each
    /// item that shows (<see cref="ElementExtensions.VirtualFor{T, TKey}(Element, IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Func{IReadOnlySignal{T}, Element}, VirtualListState?, VirtualOptions?)"/>), with the selection the app keeps. Each row takes the focus, and
    /// Tab stops once in the list: at the row focused last, or, with none, at the first selected row, or at the first row. The keys
    /// and the presses follow the selection's mode (the table of design §13.1): the arrows, Home, End, PageUp, and PageDown move and
    /// select in a list of <see cref="SelectionMode.Single"/> and <see cref="SelectionMode.Extended"/>, and only move in one of
    /// <see cref="SelectionMode.Multiple"/>; with Control they only move, with Shift they select the range from the anchor. Space
    /// selects, Control+A selects all, and Enter invokes. A press selects at the down of a mouse and at the up of a touch or a pen; a
    /// press on a selected row of an extended list replaces the selection with it at the up, so that the selection stays while the
    /// row is dragged. A right press selects a row that is not selected. Keys of items that are gone from the list leave the
    /// selection. The list box has no look of its own.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the rows apart.</typeparam>
    /// <param name="items">The items, in the order of the list.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selection">The selection, whose mode the list follows.</param>
    /// <param name="row">Makes the look of a row; the row is the node it returns, which the list makes take the focus.</param>
    /// <param name="options">Which way the list runs, which items can be chosen, how they are found by typing, and what invokes them;
    /// the defaults when <see langword="null"/>.</param>
    /// <returns>The list's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element ListBox<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        SelectionModel<TKey> selection,
        Func<ListRowLook<T>, Element> row,
        ListBoxOptions<T, TKey>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(row);
        RequireScope(nameof(ListBox));
        return new ListBoxState<T, TKey>(items, key, selection, row, options ?? new ListBoxOptions<T, TKey>()).Build();
    }

    /// <summary>
    /// Makes a list box of the items of a list signal, as
    /// <see cref="ListBox{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, ListBoxOptions{T, TKey}?)"/>
    /// does, with the list's keys. A splice of the list costs in proportion to the rows it changes; the keys it removes leave the
    /// selection when the batch ends, unless the same batch puts them back (design §3.4, "並びの一部の差し替え").
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, in the order of the list.</param>
    /// <param name="selection">The selection, whose mode the list follows.</param>
    /// <param name="row">Makes the look of a row; the row is the node it returns, which the list makes take the focus.</param>
    /// <param name="options">Which way the list runs, which items can be chosen, how they are found by typing, and what invokes them;
    /// the defaults when <see langword="null"/>.</param>
    /// <returns>The list's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element ListBox<T, TKey>(
        ListSignal<T, TKey> items,
        SelectionModel<TKey> selection,
        Func<ListRowLook<T>, Element> row,
        ListBoxOptions<T, TKey>? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(row);
        RequireScope(nameof(ListBox));
        return new ListBoxState<T, TKey>(items, items.Key, selection, row, options ?? new ListBoxOptions<T, TKey>()).From(items).Build();
    }

    // One list box: its rows, the row Tab stops at, the row focused last, and what was typed. The indices it keeps are the items';
    // a list with groups (GroupedListBoxState) puts its headers between them, and maps the indices of its virtualized rows.
    private partial class ListBoxState<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        SelectionModel<TKey> selection,
        Func<ListRowLook<T>, Element> look,
        ListBoxOptions<T, TKey> settings
    ) : IListSpliceListener
        where TKey : notnull
    {
        private static readonly TimeSpan TypeAhead = TimeSpan.FromSeconds(1);
        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        private readonly VirtualListState _list = new();
        private readonly ListBoxOptions<T, TKey> _settings = settings;
        private readonly Dictionary<TKey, int> _indexOf = [];
        private readonly Dictionary<TKey, Row> _rowOf = [];
        private readonly Dictionary<NodeHandle, Row> _rowAt = [];
        private readonly List<TKey> _gone = [];

        // The keys of the selection that a list signal's splices removed in the batch and did not put back.
        private readonly HashSet<TKey> _removedKeys = [];
        private readonly char[] _typed = new char[64];
        private readonly SelectionMode _mode = selection.Mode;

        // How many times the list took new items, which the table reads to find the row at the box's end again after a reorder that
        // keeps the number of rows and their heights (TableGrid.TrackBottom).
        private readonly Signal<int> _taken = Signal.Create(0);
        private Func<TKey, bool>? _exists;
        private UiTree _tree = null!;
        private NodeHandle _box;
        private IReadOnlyList<T> _items = [];

        private int _takenCount;
        private ulong _seenVersion;
        private ulong _seenItemsVersion;
        private int _typedLength;
        private long _typedAt;

        // The row focused last, by its key (design §13.1, "Focus and Tab"), and the row Tab stops at.
        private TKey _current = default!;
        private bool _hasCurrent;
        private TKey _stop = default!;
        private bool _hasStop;

        // The selected row a press with no modifier went down on in an extended list, which the press's up selects alone.
        private Row? _pending;

        // A grid view's tiles (design §13.1, "GridView"), or null for a list of rows; and the place in the line the moves across the
        // lines remember (G5), with the key of the item they reached, -1 for none.
        private TileLayout? _tiles;
        private int _memory = -1;
        private TKey _memoryKey = default!;

        // Whether the last press of the left button was the second of a double click, whose click invokes nothing more.
        private bool _afterDouble;

        // The options and the function of a key, for a list with groups.
        protected ListBoxOptions<T, TKey> Settings => _settings;

        protected Func<T, TKey> KeyOf => key;

        protected SelectionModel<TKey> Selection => selection;

        protected SelectionMode Mode => _mode;

        // The tree and the rows' list state, which a table's columns read too (TableGrid).
        public UiTree Tree => _tree;

        public VirtualListState List => _list;

        // The items the list read last.
        protected IReadOnlyList<T> ItemsRead => _items;

        // Whether the list holds the stop of Tab; a column view's columns hold it one at a time.
        protected virtual bool TakesTab => true;

        // Whether the rows take the focus, and the list its keys; a property grid's rows do not, and Tab walks the editors in them
        // (design §13.1, "PropertyGrid").
        protected virtual bool RowsTakeFocus => true;

        // The context of the list's keys; a tree adds its own name, and a grid view has its own (design §13.1, "GridView", G7).
        protected virtual string KeyContext
        {
            get
            {
                string context = _tiles is null ? PrimitiveKeyBindings.ListBoxContext : PrimitiveKeyBindings.GridViewContext;
                return _settings.Orientation == SemanticsOrientation.Horizontal ? context + " " + PrimitiveKeyBindings.HorizontalContext : context;
            }
        }

        // A grid view's tiles, or null for a list of rows.
        protected TileLayout? Tiles => _tiles;

        // The lines of a grid view's tiles, from its rows' list; null for a list of rows.
        private TileLines? Lines => _tiles is null ? null : _tree.VirtualHostOf(_box)?.Tiles;

        // Lays the rows out as a grid of tiles: before Build.
        public ListBoxState<T, TKey> Tiled(TileLayout tiles)
        {
            _tiles = tiles;
            return this;
        }

        // The options of the virtualized rows: the app's, with a grid view's tiles.
        protected VirtualOptions? RowOptions =>
            _tiles is { } tiles ? (_settings.Virtual ?? new VirtualOptions()) with { Tiles = tiles } : _settings.Virtual;

        private bool Required => _mode == SelectionMode.Single && _settings.SelectionRequired;

        // The list signal the items come from, whose splices the list takes in place; null for a signal of a list.
        private ListSignal<T, TKey>? _spliced;

        // Takes the items from a list signal: before Build.
        public ListBoxState<T, TKey> From(ListSignal<T, TKey> spliced)
        {
            _spliced = spliced;
            spliced.AddListener(this);
            Scope.OnCleanup(() => spliced.RemoveListener(this));
            return this;
        }

        public Element Build()
        {
            Element box = MakeBox();
            (_tree, _box) = (box.Tree!, box.Node);
            _ = Effect.Create(ItemsChanged);
            Fill(box, _list);
            _ = box.ScrollBars(_settings.ScrollBars);
            _ = Effect.Create(RevealMoved);
            MakeBand();
            _ = Effect.Create(SelectionChanged);
            _tree.SetPartAccessibility(_box, ListInfo());
            if (CanMove)
            {
                AcceptMoves(box);
            }

            // A press on the box's own room keeps the focus where it is, in the list (ArmBand).
            if (RowsTakeFocus)
            {
                _ = box.Focusable().KeepsFocusOnPress();
            }

            return box.PartKeyContext(KeyContext)
                .OnActionsOf<ListAction>(Act)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut)
                .On(PointerEventKind.Down, EventPhase.Bubble, Down)
                .On(PointerEventKind.Move, EventPhase.Bubble, Moved)
                .On(PointerEventKind.Up, EventPhase.Bubble, Released)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, Released)
                .On(PointerEventKind.Click, EventPhase.Bubble, Click)
                .OnTextInput(EventPhase.Bubble, Typed);
        }

        // The box of the rows, which scrolls along the list; a table's scrolls across too.
        protected virtual Element MakeBox() =>
            _settings.Orientation == SemanticsOrientation.Horizontal
                ? Box().Overflow(Overflow.Scroll, Overflow.Visible)
                : Box().Overflow(Overflow.Visible, Overflow.Scroll);

        // The list's role: a list box that tells whether many items can be selected, or, for a list that selects nothing, a list
        // (design §13.1, the table of the roles). A list that needs a selection writes no Required: AccessKit would also tell it as
        // a field that a form requires (Issue #1447).
        protected virtual AccessibilityInfo ListInfo() =>
            new()
            {
                Role = _mode == SelectionMode.None ? SemanticsRole.List : SemanticsRole.ListBox,
                States = _mode is SelectionMode.Multiple or SelectionMode.Extended ? SemanticsStates.Multiselectable : SemanticsStates.None,
                Orientation = _settings.Orientation,
            };

        // Fills the box with the virtualized rows: from the list signal's splices, or from the whole list on each change.
        protected virtual void Fill(Element box, VirtualListState list)
        {
            if (_spliced is { } spliced && MeasureVariant.Value != 0)
            {
                FillVariant(box, list, spliced, MeasureVariant.Value);
                return;
            }

            _ = _spliced is { } s ? box.VirtualFor(s, MakeRow, list, RowOptions) : box.VirtualFor(items, key, MakeRow, list, RowOptions);
        }

        // Measuring only (DG1e, not for merge): the plain list with one part of the grouped grid's lines added at a time.
        private void FillVariant(Element box, VirtualListState list, ListSignal<T, TKey> spliced, int variant)
        {
            IReadOnlyList<T> all = spliced.Get();
            switch (variant)
            {
                case 1:
                    _ = box.VirtualFor(spliced, item => MakeRow(new Reader<T>(item)), list, RowOptions);
                    break;
                case 2:
                    _ = box.VirtualFor(
                        Signal.CreateList<T, DataGridLineKey<TKey, int>>([.. all], t => DataGridLineKey<TKey, int>.OfRow(key(t))),
                        MakeRow,
                        list,
                        RowOptions
                    );
                    break;
                case 3:
                    _ = box.VirtualFor(
                        Signal.CreateList<(T Item, DataGridLineKey<TKey, int> Line), TKey>(
                            [.. all.Select(t => (t, DataGridLineKey<TKey, int>.OfRow(key(t))))],
                            l => l.Line.Row
                        ),
                        line => MakeRow(new PairReader<T, DataGridLineKey<TKey, int>>(line)),
                        list,
                        RowOptions
                    );
                    break;
                default:
                    _ = box.VirtualFor(
                        Signal.CreateList<(T Item, DataGridLineKey<TKey, int> Line), DataGridLineKey<TKey, int>>(
                            [.. all.Select(t => (t, DataGridLineKey<TKey, int>.OfRow(key(t))))],
                            l => l.Line
                        ),
                        line => MakeRow(new PairReader<T, DataGridLineKey<TKey, int>>(line)),
                        list,
                        RowOptions
                    );
                    break;
            }
        }

        // Takes the items in, before the list reads them (a list with groups makes its headers' rows).
        protected virtual void TakeItems(IReadOnlyList<T> list) { }

        // The index of the virtualized row of an item.
        protected virtual int RowIndex(int item) => item;

        // The item of a virtualized row, or of the row after it in a direction when it is not an item's (a group's header); -1 for none.
        protected virtual int ItemIndex(int row, int step) => row;

        // A row's accessibility information, one of three the roles keep: the list writes the place and the count in the set, from the
        // rows' indices, and the list with groups those in the group, from its functions (VirtualOptions.AccessiblePlace).
        // A made row's selection changed, or the row went (not selected): a column view's selected row owns the next column's items.
        protected virtual void RowSelectionChanged(NodeHandle node, bool selected) { }

        protected virtual AccessibilityInfo RowInfo(TKey k, bool selected) =>
            _mode == SelectionMode.None ? Roles.ListItem
            : selected ? Roles.SelectedListBoxItem
            : Roles.ListBoxItem;

        protected Element MakeRow(IReadOnlySignal<T> item)
        {
            long measureStart = MeasureBytes.Start();
            Element measured = MakeRowMeasured(item);
            MeasureBytes.Stop(2, measureStart);
            return measured;
        }

        private Element MakeRowMeasured(IReadOnlySignal<T> item)
        {
            var row = new Row(key(item.Get()));
            Computed<bool> isSelected = Computed.Create(() => _mode != SelectionMode.None && selection.IsSelected(row.Key));

            // A list whose rows move gives each row its own signal of the drag; the others share one that stays false.
            if (CanMove)
            {
                row.Moving = Signal.Create(_dragging && MovesKey(row.Key));
                _makingMoving = row.Moving;
            }
            else
            {
                _makingMoving = _notMoving ??= Signal.Create(false);
            }

            // The row keeps the focus where it is on a press, and the press's handler focuses it after selecting: the range of Shift with
            // no anchor starts at the row focused before the press (Down).
            long lookStart = MeasureBytes.Start();
            Element element = MakeLook(item, row.Key, isSelected);
            MeasureBytes.Stop(3, lookStart);
            if (RowsTakeFocus)
            {
                _ = element.Focusable().KeepsFocusOnPress();
            }

            if (_settings.IsEnabled is { } isEnabled)
            {
                Computed<bool> disabled = Computed.Create(() => !isEnabled(item.Get()));
                _ = element.Disabled(disabled);

                // A row that cannot be chosen any more is no Tab stop: Tab would pass the list.
                bool made = false;
                _ = Effect.Create(() =>
                {
                    _ = disabled.Get();
                    if (made)
                    {
                        ChooseStop();
                    }

                    made = true;
                });
            }

            NodeHandle node = element.Node;
            row.Node = node;
            _rowOf[row.Key] = row;

            // A row of a list that slides follows its drawn shift from the start, so that a slide starts from where it is (a transition
            // set on a node already drawn would take its next value at once).
            if (CanMove)
            {
                Slide(node, _sliding);
            }

            _rowAt[node] = row;
            _ = Effect.Create(() =>
            {
                bool on = isSelected.Get();
                _tree.SetPseudoState(node, PseudoState.Selected, on);
                _tree.SetPartAccessibility(node, RowInfo(row.Key, on));
                RowSelectionChanged(node, on);
            });
            _tree.SetTabStop(node, TakesTab && _hasStop && Keys.Equals(_stop, row.Key));
            ShowContainerStop();
            if (CanMove)
            {
                MakeDraggable(element, row, item);
                PlaceRow(row);
            }

            Scope.OnCleanup(() =>
            {
                if (_rowOf.TryGetValue(row.Key, out Row? kept) && kept == row)
                {
                    _ = _rowOf.Remove(row.Key);
                }

                _ = _rowAt.Remove(node);
                RowSelectionChanged(node, selected: false);
                if (_pending == row)
                {
                    _pending = null;
                }

                ShowContainerStop();
            });
            return element;
        }

        // Makes the look of a row, before the list makes it take the focus.
        protected virtual Element MakeLook(IReadOnlySignal<T> item, TKey k, IReadOnlySignal<bool> isSelected) =>
            look(new ListRowLook<T>(item, isSelected, _makingMoving!));

        // The number of the items a selection of all counts from: the list's, or a tree's known nodes.
        protected virtual int ItemTotal(IReadOnlyList<T> list) => list.Count;

        // The items changed: their indices, the keys that are gone leave the selection, the row focused last and the anchor when
        // they are gone, and a list that requires a selection selects one.
        private void ItemsChanged()
        {
            // Items written while rows slide put them at their places at once (ListBoxOptions.MoveTransition).
            StopSliding();

            IReadOnlyList<T> list = items.Get();
            TakeItems(list);
            _items = list;
            _seenItemsVersion = ItemsVersion();
            _taken.Set(++_takenCount);
            if (!KeepsIndex)
            {
                // A list signal keeps the index of each key; the keys its splices removed in the batch, and did not put back, leave
                // the selection (design §3.4, "並びの一部の差し替え", question 4). A tree prunes the keys of the nodes it lets go.
                _seenVersion = _spliced?.Version ?? 0;
                selection.ItemCount = ItemTotal(list);
                selection.PruneKeys(_removedKeys);
                _removedKeys.Clear();
            }
            else
            {
                _indexOf.Clear();
                for (int i = 0; i < list.Count; i++)
                {
                    _indexOf[key(list[i])] = i;
                }

                selection.ItemCount = ItemTotal(list);
                selection.Prune(_exists ??= Exists, _gone);
            }

            if (_hasCurrent && !HasKey(_current))
            {
                (_current, _hasCurrent) = (default!, false);
                CurrentRowChanged();
            }

            KeepRequired();
            ChooseStop();
            NotePlaceAgain();
            TookItems();
        }

        // The list took new items, and its indices are theirs: a data grid moves its current row after a sort (DataGridState).
        protected virtual void TookItems() { }

        // The next change of the items keeps the list's place (VirtualListState.KeepPlace): a data grid's sort.
        protected void KeepPlace() => _list.KeepPlace();

        // The selection changed: with no row focused yet, Tab stops at the first selected row.
        private void SelectionChanged()
        {
            _ = selection.Count;
            KeepRequired();
            if (!_hasCurrent)
            {
                ChooseStop();
            }
        }

        // Whether a key is still an item's; a tree's keys are those of the nodes it has read.
        protected virtual bool Exists(TKey k) => HasKey(k);

        private void KeepRequired()
        {
            if (Required && selection.PeekCount == 0 && Next(-1, 1) is int first and >= 0)
            {
                selection.Select(KeyAt(first));
            }
        }

        // The row Tab stops at: the row focused last, else the first selected row, else the first row that can be chosen.
        private void ChooseStop()
        {
            bool has = _hasCurrent && CanChoose(_current);
            TKey stop = _current;
            if (!has && _mode != SelectionMode.None && selection.PeekCount > 0)
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    TKey k = KeyAt(i);
                    if (selection.PeekSelected(k) && Enabled(i))
                    {
                        (stop, has) = (k, true);
                        break;
                    }
                }
            }

            if (!has && Next(-1, 1) is int first and >= 0)
            {
                (stop, has) = (KeyAt(first), true);
            }

            if (has == _hasStop && (!has || Keys.Equals(stop, _stop)))
            {
                return;
            }

            if (_hasStop && _rowOf.TryGetValue(_stop, out Row? old))
            {
                _tree.SetTabStop(old.Node, false);
            }

            (_stop, _hasStop) = (stop, has);
            if (has && _rowOf.TryGetValue(stop, out Row? row))
            {
                _tree.SetTabStop(row.Node, TakesTab);
            }

            ShowContainerStop();
            StopChanged();
        }

        // The row Tab stops at changed: a tree select's tree whose rows take no focus shows it as the active row.
        protected virtual void StopChanged() { }

        // The key of the row Tab stops at, which a list whose rows take no focus acts on (ActOutside).
        public bool TryStop(out TKey k)
        {
            k = _stop;
            return _hasStop;
        }

        // Moves to a key's row with no selection made: a list whose rows take no focus makes it the row Tab stops at and scrolls to
        // it; false when no row has the key.
        public bool MoveToKey(TKey k)
        {
            if (!TryIndexOf(k, out int at))
            {
                return false;
            }

            MoveTo(at, at, extend: false, keep: true);
            return true;
        }

        // A key of a list whose rows take no focus, sent by the node that holds the focus (a tree select's search, design §13.1,
        // "ツリーから選ぶ Select"): it acts on the row Tab stops at, as the key would on that row focused, with no selection made. With
        // no such row, a move goes to the first row that can be chosen.
        public void ActOutside(ListAction action)
        {
            if (!_hasStop || !TryIndexOf(_stop, out int at))
            {
                if (action.Step is ListStep.Previous or ListStep.Next or ListStep.First or ListStep.Last && Next(-1, 1) is int first and >= 0)
                {
                    MoveTo(first, first, extend: false, keep: true);
                }

                return;
            }

            if (TakeAction(_stop, action))
            {
                return;
            }

            switch (action.Step)
            {
                case ListStep.Invoke or ListStep.SelectFocused when _settings.OnInvoke is not null:
                    Invoke(_stop);
                    break;
                case ListStep.Previous or ListStep.Next or ListStep.First or ListStep.Last or ListStep.PageUp or ListStep.PageDown:
                    int to = Target(action.Step, at);
                    if (to >= 0)
                    {
                        MoveTo(to, at, extend: false, keep: true);
                    }

                    break;
                default:
                    break;
            }
        }

        // Writes the stops of Tab again after TakesTab changed.
        protected void ShowStops()
        {
            if (_hasStop && _rowOf.TryGetValue(_stop, out Row? row))
            {
                _tree.SetTabStop(row.Node, TakesTab);
            }

            ShowContainerStop();
        }

        // The list's box is the stop of Tab while the row Tab stops at is not made: the focus it takes goes on to that row.
        private void ShowContainerStop()
        {
            if (_tree.Nodes.IsAlive(_box))
            {
                _tree.SetTabStop(_box, TakesTab && !(_hasStop && _rowOf.ContainsKey(_stop)));
            }
        }

        private void FocusIn(in FocusEvent e)
        {
            if (e.TargetNode == _box)
            {
                // Tab, or a press on the box past the rows: the focus goes on to the row Tab stops at.
                if (_hasStop && TryIndexOf(_stop, out int index))
                {
                    _ = _list.FocusIndex(RowIndex(index));
                }

                return;
            }

            if (RowOf(e.TargetNode) is { } row)
            {
                if (_memory >= 0 && !Keys.Equals(_memoryKey, row.Key))
                {
                    _memory = -1;
                }

                SetCurrent(row.Key);
            }
        }

        // The focus that leaves the list lets the place a grid view remembers go (design §13.1, "GridView"; detail 2 of the owner's
        // decision, Issue #1095's comment 7908694696): the place is used only while the focus stays on the item it was reached on.
        private void FocusOut(in FocusEvent e)
        {
            if (_memory >= 0 && _tree.WindowOfPart(_box).Focus.Focused is var focused && focused != _box && RowOf(focused) is null)
            {
                _memory = -1;
            }
        }

        protected void SetCurrent(TKey k)
        {
            bool changed = !_hasCurrent || !Keys.Equals(_current, k);
            (_current, _hasCurrent) = (k, true);
            ChooseStop();
            if (changed)
            {
                CurrentRowChanged();
            }
        }

        // The row focused last changed, or went with its item; a data grid's current cell follows it (DataGridState).
        protected virtual void CurrentRowChanged() { }

        // The row focused last, by its key; false before a row took the focus, and after its item went.
        protected bool TryCurrentRow(out TKey k)
        {
            k = _current;
            return _hasCurrent;
        }

        // Makes a key's row the row focused last, as the app asks: the row takes the focus when the list holds it, and is scrolled into
        // view otherwise, so that Tab comes back to it. False when no item has the key, or its item cannot be chosen.
        protected bool PlaceCurrent(TKey k)
        {
            if (!TryIndexOf(k, out int index) || !Enabled(index))
            {
                return false;
            }

            NodeHandle focused = _tree.WindowOfPart(_box).Focus.Focused;
            if (RowsTakeFocus && !focused.IsNone && (focused == _box || RowOf(focused) is not null))
            {
                _ = _list.FocusIndex(RowIndex(index));
            }
            else
            {
                _list.ScrollToIndex(RowIndex(index));
            }

            SetCurrent(k);
            return true;
        }

        // A press with the mouse selects at its down (design §13.1, round 1's question 8); a right press selects a row that is not
        // selected and keeps a selected one (question 9).
        private void Down(in PointerEvent e)
        {
            _pending = null;
            _memory = -1;
            _afterDouble = e.Button == PointerButton.Left && e.ClickCount >= 2;
            if (RowOf(e.TargetNode) is not { } row)
            {
                ArmBand(e);
                return;
            }

            // A handler inside the row took the item out of the list before the press came here: the row goes with the frame.
            if (!Holds(row.Key))
            {
                return;
            }

            if (PressPart(row.Key, e))
            {
                // A part of the row (a tree's disclosure or check box) took the press: the selection stays.
            }
            else if (_mode != SelectionMode.None)
            {
                SelectAtDown(row, e);
            }
            else if (e.Button == PointerButton.Left && e.ClickCount == 2)
            {
                DoubleClick(row.Key, invoked: _settings.OnInvoke is not null);
            }

            // The focus Core did not move, since the row keeps it on a press (MakeRow); a node inside the row that takes the focus
            // took it before the row.
            if (RowsTakeFocus && RowOf(_tree.WindowOfPart(_box).Focus.Focused) != row)
            {
                _ = _tree.WindowOfPart(_box).Focus.Focus(row.Node);
            }
        }

        private void SelectAtDown(Row row, in PointerEvent e)
        {
            if (e.Button == PointerButton.Right)
            {
                if (!selection.PeekSelected(row.Key))
                {
                    selection.ReplaceWith(row.Key);
                }

                return;
            }

            if (e.Button != PointerButton.Left)
            {
                return;
            }

            // The second press of a double click invokes, and keeps the selection the first made.
            if (e.ClickCount == 2)
            {
                DoubleClick(row.Key);
                return;
            }

            // A touch and a pen select at the up, so that a drag to scroll selects nothing. The range of Shift with no anchor starts at
            // the row focused before the press, which Down focuses after.
            if (e.PointerType is not (PointerType.Touch or PointerType.Pen) && e.ClickCount < 2)
            {
                Press(row, e.Modifiers, defer: true);
            }
        }

        private void Click(in PointerEvent e)
        {
            Row? pending = _pending;
            _pending = null;
            if (RowOf(e.TargetNode) is not { } row || !Holds(row.Key) || ClickPart(row.Key, e))
            {
                return;
            }

            // Assistive technology's click on the row itself: a list that selects selects the row, and one of None invokes it. A key's
            // click on a node inside the row (a button's Enter) is that node's.
            if (e.ClickCount == 0)
            {
                if (e.TargetNode != row.Node)
                {
                    return;
                }

                if (_mode == SelectionMode.None)
                {
                    Invoke(row.Key);
                }
                else
                {
                    Press(row, KeyModifiers.None, defer: false);
                }

                return;
            }

            // The second click of a double click: a list of None invoked at the first, and one that selects at the second's down.
            if (_afterDouble)
            {
                return;
            }

            if (_mode == SelectionMode.None)
            {
                Invoke(row.Key);
                return;
            }

            if (e.PointerType is PointerType.Touch or PointerType.Pen)
            {
                Press(row, e.Modifiers, defer: false);
                SetCurrent(row.Key);
            }
            else if (pending == row && e.Modifiers == KeyModifiers.None)
            {
                selection.ReplaceWith(row.Key);
            }
        }

        // A press on a row, by the modes (design §13.1, "The selection model").
        private void Press(Row row, KeyModifiers modifiers, bool defer)
        {
            bool control = (modifiers & KeyModifiers.Control) != 0;
            bool shift = (modifiers & KeyModifiers.Shift) != 0;
            TKey k = row.Key;
            switch (_mode)
            {
                case SelectionMode.Single:
                    if (control && selection.PeekSelected(k))
                    {
                        if (!Required)
                        {
                            selection.Deselect(k);
                        }
                    }
                    else
                    {
                        selection.Select(k);
                    }

                    break;
                case SelectionMode.Multiple when shift:
                    SelectRange(IndexOf(k), add: true);
                    break;
                case SelectionMode.Multiple:
                    selection.Toggle(k);
                    break;
                case SelectionMode.Extended when shift:
                    SelectRange(IndexOf(k), add: control);
                    break;
                case SelectionMode.Extended when control:
                    selection.Toggle(k);
                    break;
                case SelectionMode.Extended when defer && selection.PeekSelected(k) && selection.PeekCount > 1:
                    _pending = row;
                    selection.SetAnchor(k);
                    break;
                case SelectionMode.Extended:
                    selection.ReplaceWith(k);
                    break;
                default:
                    break;
            }
        }

        // The range from the anchor, or from the row focused last, to an index: added, or in place of the selection.
        private void SelectRange(int to, bool add)
        {
            int from =
                selection.TryGetAnchor(out TKey anchor) && TryIndexOf(anchor, out int a) ? a
                : _hasCurrent && TryIndexOf(_current, out int c) ? c
                : to;
            selection.SetAnchor(KeyAt(from));
            if (add)
            {
                selection.SelectRange(_items, key, from, to);
            }
            else
            {
                selection.ReplaceWithRange(_items, key, from, to);
            }
        }

        // The keys (design §13.1, the table of the keys), from the row that has the focus or holds it.
        private void Act(in ActionEvent<ListAction> e)
        {
            if (!RowsTakeFocus || PassesKeys(e.TargetNode) || RowOf(e.TargetNode) is not { } row || !TryIndexOf(row.Key, out int at))
            {
                e.Propagate();
                return;
            }

            ListAction action = e.Action;
            if (TakeAction(row.Key, action))
            {
                return;
            }

            // A grid view's moves across the lines and by pages keep the place in the line they remember while they go on from the item
            // they reached. The arrows along a line, Home, and End let it go, as a press does (design §13.1, "GridView", G5, and the
            // owner's decision on the five details, Issue #1095's comment 7908694696); the other keys keep it. The place is kept with the
            // key of the item it was reached on: the focus that comes to another item, or leaves the list, lets it go (FocusIn, FocusOut).
            int memory = _memory >= 0 && Keys.Equals(_memoryKey, row.Key) ? _memory : -1;
            if (action.Step is ListStep.Previous or ListStep.Next or ListStep.First or ListStep.Last)
            {
                _memory = -1;
            }

            bool extends = !action.Extend || _mode is SelectionMode.Multiple or SelectionMode.Extended;
            if (Lines is { } lines && _tree.VirtualHostOf(_box) is { } host)
            {
                switch (action.Step)
                {
                    case ListStep.Above or ListStep.Below or ListStep.PageUp or ListStep.PageDown when extends:
                        int column = memory >= 0 ? memory : ColumnAt(lines, at);
                        int step = action.Step is ListStep.Above or ListStep.PageUp ? -1 : 1;
                        int target = action.Step is ListStep.Above or ListStep.Below
                            ? Across(host, lines, at, step, column, enabledOnly: true)
                            : GridPage(host, lines, at, step, column);
                        if (target >= 0)
                        {
                            MoveTo(target, at, action.Extend, action.Keep);
                            (_memory, _memoryKey) = (column, KeyAt(target));
                        }
                        else
                        {
                            _memory = memory;
                        }

                        return;

                    // The item moves by as many places as the focus's move across would go from it, at the place it remembers
                    // (PR #1505's proposal 11 and the author's proposal 1, Issue #1095's comment 7906488679), counting the items
                    // that cannot be chosen; the place stays with the item, as the focus's does.
                    case ListStep.MoveAbove
                    or ListStep.MoveBelow when CanMove:
                        int place = memory >= 0 ? memory : ColumnAt(lines, at);
                        int to = Across(host, lines, at, action.Step == ListStep.MoveBelow ? 1 : -1, place, enabledOnly: false);
                        if (to >= 0)
                        {
                            (_memory, _memoryKey) = (place, row.Key);
                            MoveBy(row, to - at);
                        }

                        return;
                    default:
                        break;
                }
            }

            switch (action.Step)
            {
                case ListStep.SelectAll when _mode is SelectionMode.Multiple or SelectionMode.Extended:
                    SelectAll(selection);
                    break;
                case ListStep.Invoke when _settings.OnInvoke is not null:
                    Invoke(row.Key);
                    break;
                case ListStep.MovePrevious or ListStep.MoveNext when CanMove:
                    MoveBy(row, action.Step == ListStep.MoveNext ? 1 : -1);
                    break;
                case ListStep.SelectFocused when _mode == SelectionMode.None && _settings.OnInvoke is not null && !action.Extend && !action.Keep:
                    Invoke(row.Key);
                    break;
                case ListStep.SelectFocused when _mode != SelectionMode.None && !(action.Extend && _mode == SelectionMode.Single):
                    SelectFocused(row, at, action);
                    break;
                case ListStep.Previous
                or ListStep.Next
                or ListStep.First
                or ListStep.Last when HeadersTakeFocus && !action.Extend && HeaderOnTheWay(action.Step, at) is var header && header >= 0:
                    FocusHeader(header);
                    break;
                case ListStep.Previous or ListStep.Next or ListStep.First or ListStep.Last or ListStep.PageUp or ListStep.PageDown when extends:
                    int to = Target(action.Step, at);
                    if (to >= 0)
                    {
                        MoveTo(to, at, action.Extend, action.Keep);
                    }

                    break;
                default:
                    e.Propagate();
                    break;
            }
        }

        private void SelectFocused(Row row, int at, ListAction action)
        {
            TKey k = row.Key;
            if (action.Extend)
            {
                SelectRange(at, add: _mode == SelectionMode.Multiple || action.Keep);
            }
            else if (_mode == SelectionMode.Single)
            {
                if (action.Keep && selection.PeekSelected(k))
                {
                    if (!Required)
                    {
                        selection.Deselect(k);
                    }
                }
                else
                {
                    selection.Select(k);
                }
            }
            else if (_mode == SelectionMode.Multiple || action.Keep)
            {
                selection.Toggle(k);
            }
            else
            {
                selection.ReplaceWith(k);
            }
        }

        // Moves the focus to a row, making it if it is not made, and selects as the mode and the action say: a single and an extended
        // list select the row reached, a multiple one only moves; Control only moves; Shift selects the range from the anchor.
        protected void MoveTo(int to, int from, bool extend, bool keep)
        {
            TKey k = KeyAt(to);
            if (RowsTakeFocus)
            {
                _ = _list.FocusIndex(RowIndex(to));
            }
            else
            {
                _list.ScrollToIndex(RowIndex(to));
            }

            SetCurrent(k);
            if (extend)
            {
                if (!selection.TryGetAnchor(out TKey anchor) || !HasKey(anchor))
                {
                    selection.SetAnchor(KeyAt(from));
                }

                SelectRange(to, add: _mode == SelectionMode.Multiple || keep);
            }
            else if (!keep && _mode == SelectionMode.Single)
            {
                selection.Select(k);
            }
            else if (!keep && _mode == SelectionMode.Extended)
            {
                selection.ReplaceWith(k);
            }
        }

        // The row a move reaches from a row, past the rows that cannot be chosen; -1 when there is none, at an end.
        private int Target(ListStep step, int at) =>
            step switch
            {
                ListStep.Previous => Next(at, -1),
                ListStep.Next => Next(at, 1),
                ListStep.First => Next(-1, 1),
                ListStep.Last => Next(_items.Count, -1),
                ListStep.PageUp => Page(at, -1),
                _ => Page(at, 1),
            };

        // The row a viewport's length before or after a row, by the positions of the rows measured or estimated; the nearest that
        // can be chosen, toward the move and then back.
        private int Page(int at, int step)
        {
            Rect rect = _tree.Nodes.GetRef(_box).Layout.Rect;
            float viewport = _settings.Orientation == SemanticsOrientation.Horizontal ? rect.Width : rect.Height;
            float position = _list.PositionOf(RowIndex(at)) + (step * viewport);
            int reached = _list.IndexAt(position);

            // Above, the row at that position fits only when it starts there: one that starts before it is cut, so a page up goes to the
            // row after it, and moves by as many rows as a page down. Half a pixel is for positions that are sums of heights.
            if (step < 0 && _list.PositionOf(reached) + 0.5f < position)
            {
                reached++;
            }

            int target = ItemIndex(reached, step);
            if (target < 0)
            {
                target = ItemIndex(reached, -step);
            }

            if (target == at)
            {
                target = at + step;
            }

            target = Math.Clamp(target, 0, _items.Count - 1);
            if (Enabled(target))
            {
                return target == at ? -1 : target;
            }

            int toward = Next(target, step);
            int found = toward >= 0 ? toward : Next(target, -step);
            return found == at ? -1 : found;
        }

        // An item's place in its grid line, 0 for an item that takes a line.
        private int ColumnAt(TileLines lines, int item) => Math.Max(lines.ColumnOf(RowIndex(item)), 0);

        // The item a move across the lines reaches from an item (design §13.1, "GridView", G3, and the owner's answers to the GridView
        // questions 1 and 2, Issue #1095's comment 7906488679): in the next line in the move's direction, the item whose place in the
        // line is nearest the column, as WinUI's ItemsView finds it (ItemsViewInteractions.cpp lines 156 to 245); a short line's last
        // item when the line has none at the column. With enabledOnly, only items that can be chosen count, and a line with none is
        // passed for the line after it. A group's header is no line of items. -1 past the end.
        private int Across(IVirtualHost host, TileLines lines, int at, int step, int column, bool enabledOnly)
        {
            IndexRange line = lines.LineOf(RowIndex(at));
            return Nearest(host, lines, step > 0 ? line.End : line.Start - 1, step, column, enabledOnly);
        }

        // From the line of a row on in a direction, the first line's item nearest the column; -1 when no line has one. The items of a
        // line are read in the move's direction, so that of two at the same distance the first read is taken, as WinUI takes it.
        private int Nearest(IVirtualHost host, TileLines lines, int row, int step, int column, bool enabledOnly)
        {
            int rows = host.Count;
            while (row >= 0 && row < rows)
            {
                IndexRange line = lines.LineOf(row);
                int best = -1;
                int nearest = int.MaxValue;
                for (int k = 0; k < line.Count; k++)
                {
                    int r = step > 0 ? line.Start + k : line.End - 1 - k;
                    if (IsHeaderRow(r))
                    {
                        continue;
                    }

                    int item = ItemIndex(r, 1);
                    if (enabledOnly && !Enabled(item))
                    {
                        continue;
                    }

                    int place = lines.ColumnOf(r);
                    int distance = place < 0 ? 0 : Math.Abs(place - column);
                    if (distance < nearest)
                    {
                        (best, nearest) = (item, distance);
                    }
                }

                if (best >= 0)
                {
                    return best;
                }

                row = step > 0 ? line.End : line.Start - 1;
            }

            return -1;
        }

        // PageUp and PageDown in a grid view (design §13.1, "GridView", G6): the line a viewport's length before or after the item's,
        // at the column, as the moves across the lines find it; the next line when the page stays in the item's own; toward the move,
        // and then back.
        private int GridPage(IVirtualHost host, TileLines lines, int at, int step, int column)
        {
            Rect rect = _tree.Nodes.GetRef(_box).Layout.Rect;
            float viewport = host.Horizontal ? rect.Width : rect.Height;
            IndexRange own = lines.LineOf(RowIndex(at));
            float position = host.PositionOf(own.Start) + (step * viewport);
            int row = host.IndexAt(position);

            // Above, a line that is cut is not on the page, as in Page.
            if (step < 0 && host.PositionOf(row) + 0.5f < position)
            {
                row = lines.LineOf(row).End;
            }

            int target =
                lines.LineOf(row).Start == own.Start
                    ? Across(host, lines, at, step, column, enabledOnly: true)
                    : Nearest(host, lines, row, step, column, enabledOnly: true);
            if (target < 0)
            {
                target = Nearest(host, lines, row, -step, column, enabledOnly: true);
            }

            return target == at ? -1 : target;
        }

        // Whether a virtualized row is a group's header, which is no item.
        protected virtual bool IsHeaderRow(int row) => false;

        // Whether the headers take the focus, as a tree's nodes do (a data grid's groups, design §13.1, "行のグループの形"): the arrows
        // along the rows, Home, and End stop at a header on their way. A list's headers do not (design §13.1, "グループの見出し").
        protected virtual bool HeadersTakeFocus => false;

        // Gives the focus to a header's row, when the headers take it.
        protected virtual void FocusHeader(int row) { }

        // Selects all the items for Ctrl+A: by default the whole list, also the items that come later; a data grid with groups selects
        // the rows that show.
        protected virtual void SelectAll(SelectionModel<TKey> selection) => selection.SelectAll();

        // With headers that take the focus, the header a move reaches before an item: the row just before or just after the item's, or
        // the first or the last row; -1 when the move reaches an item.
        private int HeaderOnTheWay(ListStep step, int at)
        {
            if (_tree.VirtualHostOf(_box) is not { } host)
            {
                return -1;
            }

            int row = step switch
            {
                ListStep.Previous => RowIndex(at) - 1,
                ListStep.Next => RowIndex(at) + 1,
                ListStep.First => 0,
                _ => host.Count - 1,
            };
            return row >= 0 && row < host.Count && IsHeaderRow(row) ? row : -1;
        }

        // Typing finds the next row whose text starts with what was typed in the last second, as a select finds an option (design
        // §13.1, round 10): the letters join in a buffer of the list's, and a match is compared without a string.
        private void Typed(in TextInputEvent e)
        {
            if (_settings.TextOf is not { } textOf || string.IsNullOrEmpty(e.Text) || (e.TargetNode != _box && RowOf(e.TargetNode) is null))
            {
                return;
            }

            long now = _tree.WindowOfPart(_box).Time.GetTimestamp();
            if (_typedLength > 0 && _tree.WindowOfPart(_box).Time.GetElapsedTime(_typedAt, now) > TypeAhead)
            {
                _typedLength = 0;
            }

            // A space that starts what is typed is Space's, which selects.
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

            int from = _hasCurrent && TryIndexOf(_current, out int at) ? at : -1;
            int count = _items.Count;
            int start = _typedLength > 1 && from >= 0 ? from : from + 1;
            ReadOnlySpan<char> typed = _typed.AsSpan(0, _typedLength);
            for (int i = 0; i < count; i++)
            {
                int index = (((start + i) % count) + count) % count;
                if (Enabled(index) && textOf(_items[index]).AsSpan().StartsWith(typed, StringComparison.OrdinalIgnoreCase))
                {
                    if (index != from)
                    {
                        MoveTo(index, from < 0 ? index : from, extend: false, keep: false);
                    }

                    return;
                }
            }
        }

        // Invokes an item; a tree select's tree that chooses many toggles its check instead (TreeState).
        protected virtual void Invoke(TKey k) => _settings.OnInvoke?.Invoke(k);

        // The second press of a double click on a row: it invokes the row; a tree opens or closes a node when nothing invokes it. In a
        // list of None the first click invoked already.
        protected virtual void DoubleClick(TKey k, bool invoked = false)
        {
            if (!invoked)
            {
                Invoke(k);
            }
        }

        // Whether a part of a row took a press's down (a tree's disclosure or check box), which then neither selects nor invokes.
        protected virtual bool PressPart(TKey k, in PointerEvent e) => false;

        // Whether a part of a row took a click (a tree's disclosure, for a touch or a pen, and its check box), which then selects nothing.
        protected virtual bool ClickPart(TKey k, in PointerEvent e) => false;

        // Whether an action of the list is a tree's, which it took (Space toggles a tree's check).
        protected virtual bool TakeAction(TKey k, ListAction action) => false;

        // Whether the list's keys pass by a node in a row, to the node's own keys and its text input: a data grid's editor.
        protected virtual bool PassesKeys(NodeHandle target) => false;

        // The key and the node of the row a node is in, below the list's box: a part's handler on the whole list finds its row so.
        public bool TryRowAt(NodeHandle node, out TKey k, out NodeHandle rowNode)
        {
            Row? row = RowOf(node);
            (k, rowNode) = row is null ? (default!, default) : (row.Key, row.Node);
            return row is not null;
        }

        // The key of the row a node is in, below the list's box.
        protected bool TryRowKey(NodeHandle node, out TKey k)
        {
            Row? row = RowOf(node);
            k = row is null ? default! : row.Key;
            return row is not null;
        }

        // Whether a key's row has the focus, or holds the node that has it.
        protected bool TryFocusedKey(out TKey k) => TryRowKey(_tree.WindowOfPart(_box).Focus.Focused, out k);

        // The row a node is in: the node itself or its nearest ancestor that is a row, below the list's box.
        private Row? RowOf(NodeHandle node)
        {
            for (NodeHandle at = node; !at.IsNone && at != _box; at = _tree.Nodes.GetRef(at).Parent)
            {
                if (_rowAt.TryGetValue(at, out Row? row))
                {
                    return row;
                }
            }

            return null;
        }

        // The next row that can be chosen from an index in a direction, or -1 past the end.
        private int Next(int from, int step)
        {
            for (int i = from + step; i >= 0 && i < _items.Count; i += step)
            {
                if (Enabled(i))
                {
                    return i;
                }
            }

            return -1;
        }

        // Whether the item of a key can be chosen; a key that is gone from the items is left to the prune.
        private bool CanChoose(TKey k) => !TryIndexOf(k, out int index) || Enabled(index);

        private bool Enabled(int index) => _settings.IsEnabled?.Invoke(_items[index]) ?? true;

        // The key of the item at an index of the items.
        protected TKey KeyAt(int index) => key(_items[index]);

        // The key of the row at an index and the number of rows, read last, which the table reads to find the row at the box's end
        // (TableGrid.TrackEnd); neither reads a signal.
        public TKey KeyAtIndex(int index) => KeyAt(index);

        public int ItemCountRead => _items.Count;

        // Changes each time the list takes new items, after it has taken them.
        public IReadOnlySignal<int> ItemsTaken => _taken;

        protected int IndexOf(TKey k) => TryIndexOf(k, out int index) ? index : -1;

        // The items the list reads.
        protected IReadOnlySignal<IReadOnlyList<T>> Items => items;

        // The box of the rows, which holds the focus when it holds no row.
        protected NodeHandle BoxNode => _box;

        // Whether the list keeps an index of the items' keys of its own: not when the rows come from a list signal, or from a tree's.
        protected virtual bool KeepsIndex => _spliced is null;

        // The index of an item's key, from the list signal or from the index the list keeps.
        protected virtual bool TryIndexOf(TKey k, out int index)
        {
            if (_spliced is { } spliced)
            {
                index = spliced.IndexOf(k);
                return index >= 0;
            }

            return _indexOf.TryGetValue(k, out index);
        }

        private bool HasKey(TKey k) => TryIndexOf(k, out _);

        // Whether the items hold a key now. A handler runs in a batch, so the index the list keeps does not know yet what an earlier
        // handler of the same event wrote: a list the list box has not read is searched, in proportion to the items, at such a press
        // alone (Issue #1182).
        protected virtual bool Holds(TKey k)
        {
            if (_spliced is not null || ItemsUnchanged())
            {
                return HasKey(k);
            }

            return HoldsKey(items, k);
        }

        // Whether a signal's list holds the key now.
        protected bool HoldsKey(IReadOnlySignal<IReadOnlyList<T>> source, TKey k)
        {
            if (source is ListSignal<T, TKey> spliced)
            {
                return spliced.IndexOf(k) >= 0;
            }

            IReadOnlyList<T> list = source.Get();
            for (int i = 0; i < list.Count; i++)
            {
                if (Keys.Equals(key(list[i]), k))
                {
                    return true;
                }
            }

            return false;
        }

        // Whether the items are the ones the list read last: the version of a list signal, which stays the same object; else the same
        // list at the same version of the signal, since a signal with a comparer that lets it notify can be set again with the list it
        // holds, changed in place.
        private bool ItemsUnchanged() =>
            _spliced is { } spliced ? spliced.Version == _seenVersion : ReferenceEquals(items.Get(), _items) && ItemsVersion() == _seenItemsVersion;

        // The version of the items' signal (ReactiveNode.Version), or 0 for a signal of the app's own type, which only the list it
        // gives tells apart.
        private ulong ItemsVersion() => items is ReactiveNode node ? node.Version : 0;

        /// <inheritdoc/>
        void IListSpliceListener.Removing(int start, int count)
        {
            ListSignal<T, TKey>.Reader keys = _spliced!.From(start);
            for (int i = 0; i < count; i++)
            {
                // Only the keys the selection holds are noted: the set stays as small as the selection, however many rows go.
                TKey k = keys.Next(out _);
                if (selection.Holds(k))
                {
                    _ = _removedKeys.Add(k);
                }
            }
        }

        /// <inheritdoc/>
        void IListSpliceListener.Spliced(int start, int removed, int inserted) => OnSpliced(start, removed, inserted);

        // Takes a splice of the list signal once the list holds the new items (a list with groups maps it to its rows).
        protected virtual void OnSpliced(int start, int removed, int inserted) { }

        /// <inheritdoc/>
        void IListSpliceListener.Inserted(int start, int count)
        {
            if (_removedKeys.Count == 0)
            {
                return;
            }

            ListSignal<T, TKey>.Reader keys = _spliced!.From(start);
            for (int i = 0; i < count; i++)
            {
                _ = _removedKeys.Remove(keys.Next(out _));
            }
        }

        // A made row: its key and its node.
        private sealed class Row(TKey key)
        {
            public TKey Key { get; } = key;

            public NodeHandle Node { get; set; }

            // Whether a drag's gap moved the row from its place (ShowGap).
            public bool Shifted { get; set; }

            // Whether a drag moves the row, in a list whose rows move (ListRowLook.IsMoving).
            public Signal<bool>? Moving { get; set; }
        }
    }
}

// Measuring only (DG1e, not for merge).
internal static class MeasureVariant
{
    // 0 the plain list; 1 a thin reader; 2 the line key; 3 the line value with a reader; 4 all three.
    public static int Value { get; set; }
}

internal sealed class Reader<T>(IReadOnlySignal<T> item) : IReadOnlySignal<T>
{
    public T Get() => item.Get();
}

internal sealed class PairReader<T, TLine>(IReadOnlySignal<(T Item, TLine Line)> line) : IReadOnlySignal<T>
{
    public T Get() => line.Get().Item;
}
