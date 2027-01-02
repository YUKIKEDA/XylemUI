using System.Numerics;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// How a virtualized list makes its rows (design §3.4, "The shape of P02e").
/// </summary>
public sealed record VirtualOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "VirtualOptions";
        }

        var text = RecordText.Begin("VirtualOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the length, in logical pixels, before and after the viewport whose rows are made and laid out but not drawn; 250 by
    /// default, as Flutter's viewport.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a finite number.</exception>
    public float CacheExtent
    {
        get;
        init => field = float.IsFinite(value) && value >= 0 ? value : throw OutOfRange(nameof(CacheExtent), value, "at or above 0");
    } = 250;

    /// <summary>
    /// Gets or initializes a value indicating whether the rows loop (design §3.4, "回る一覧"): the items repeat along the
    /// axis, so that the row after the last is the first again, and the list's indices are the positions along the axis, which hold
    /// item <c>index mod count</c>. The rows of one copy of the items, or as many copies as the viewport needs, are made once and
    /// moved as the list scrolls, are all laid out, and stay in the accessibility tree; a drag or a fling comes to rest with a row at
    /// the middle. The rows take one length: <see cref="FixedExtent"/>, or without it the length the first row laid out takes. A
    /// list that loops takes neither <see cref="StickyParent"/> nor <see cref="AccessibleParent"/>.
    /// </summary>
    public bool Loop { get; init; }

    /// <summary>
    /// Gets a value indicating whether the list keeps to the bottom of its box, as a chat does (design §3.4, "下にそろえる一覧"): rows
    /// shorter than the box take its bottom, with the space over them; the list shows its last row first; and Tab enters it at its
    /// last item, or, once a row had the focus, at that row while its item is in the list. The order of the rows, of Tab, and of
    /// the accessibility tree stays the items'. Only a list of rows that go down takes it, with neither <see cref="Loop"/> nor
    /// <see cref="Tiles"/>.
    /// </summary>
    public bool BottomAligned { get; init; }

    /// <summary>
    /// Gets a value indicating whether the list follows its end (design §3.4, "下にそろえる一覧"): while it is at the end, it stays there
    /// when an item comes, when the last row grows, and when the box changes its size. Assistive technology reads each item that comes
    /// after the last one, once: its row's name, or for an item with no row the name <see cref="AccessibleItem"/> gives. It does not
    /// read what comes while the window is hidden or minimized. The rows are
    /// then no live regions unless they say so (<see cref="AccessibilityInfo.Live"/>). The least scroll up stops it, and a scroll
    /// back to within 1 logical pixel of the end makes it follow again; so does <see cref="VirtualListState.ScrollToEnd"/>. While it
    /// is stopped, the rows that show stay where they are, whatever comes over or under them. Only a list of rows that go down takes
    /// it, with neither <see cref="Loop"/> nor <see cref="Tiles"/>.
    /// </summary>
    public bool FollowEnd { get; init; }

    /// <summary>
    /// Gets the function that tells whether an item is still being written, as an answer that streams in; with
    /// <see langword="null"/>, the default, none is. A list with <see cref="FollowEnd"/> has assistive technology read each item that
    /// comes after the last one, once (design §3.4, "下にそろえる一覧"); it reads an item this function returns <see langword="true"/>
    /// for when the function returns <see langword="false"/>, and the items after it do not wait for it. The function takes the item's
    /// index and is called for the items that wait only, in an effect: read a signal in it, so that the list learns of the change. Only
    /// a list of rows that go down takes it, with neither <see cref="Loop"/> nor <see cref="Tiles"/>.
    /// </summary>
    public Func<int, bool>? Growing { get; init; }

    /// <summary>
    /// Gets the axis the list virtualizes in a box that scrolls along both axes (design §3.4, "行 B4 で広げること"): the rows go along
    /// it, and the other axis scrolls without virtualization, each row as long across as the box's content box or as its content
    /// asks, whichever is longer. With <see langword="null"/>, the default, the list virtualizes the one axis its box scrolls along,
    /// and a box that scrolls along both throws.
    /// </summary>
    public ScrollAxis? Axis { get; init; }

    /// <summary>
    /// Gets how the items are laid out as a grid of tiles of one size (design §3.4, "タイルの格子"), or <see langword="null"/>, the
    /// default, for a list of rows. A grid takes neither <see cref="Loop"/> nor <see cref="FixedExtent"/>, its box no gap
    /// (<see cref="ElementExtensions.Gap"/>; <see cref="TileLayout"/> gives the spaces), and its rows no columns
    /// (<see cref="VirtualColumns"/>). The indices of the list's state stay the items'.
    /// </summary>
    public TileLayout? Tiles { get; init; }

    /// <summary>
    /// Gets or initializes the number of rows the box's length along the axis holds once the rows' length is known; 0, the default,
    /// leaves the box's length to its style. A list with it is made as one that loops is, with its rows made once and of one length,
    /// also when it does not loop: it then has half that many rows of room before its first row and after its last, so that either
    /// can come to the middle (design §3.4, "回る一覧"). A date or a time picker's columns show 7 (design §13.1, "DatePicker と
    /// TimePicker").
    /// </summary>
    internal int ViewportRows { get; init; }

    /// <summary>
    /// Gets or initializes what runs after the rows took their places, which makes a list with <see cref="ViewportRows"/> reuse its rows
    /// (design §3.4, "行を使い回す列"; row B14): it makes those that show and one on either side, and a row that leaves them takes the
    /// item at the other end through its signal. With <see langword="null"/>, the default, the list has a row for each item. A row's look
    /// then follows its signal and keeps nothing of an item. It runs in the stage that makes the rows, before the layout, when a row was
    /// made or moved. The columns of a date and a time picker reuse their rows.
    /// </summary>
    internal Action? RowsReused { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether every row takes the box's content box's length along the axis, as a page of
    /// a FlipView does (design §13.1, "FlipView"): the rows follow the box's length when it changes, are not measured, and until a
    /// layout gave the length the list makes the anchor's row alone. It takes the place of <see cref="FixedExtent"/>.
    /// </summary>
    internal bool FillsViewport { get; init; }

    /// <summary>
    /// Gets the function that gives the index of the item whose row the list makes and keeps even outside its range, -1 for none
    /// (design §13.1, "列をまたぐ a11y の入れ子", question 46): the row is neither laid out nor drawn there, and the accessibility tree
    /// holds it as it holds the rows in the range, so that the nodes it owns (<see cref="ElementExtensions.AccessibleOwner"/>) have
    /// a node to go under. A column view keeps the row of each column's node on the path. It is called in each materialization and
    /// when the accessibility tree reads a row, so it reads an index the part keeps; a change of the index asks for a frame.
    /// </summary>
    internal Func<int>? KeptIndex { get; init; }

    /// <summary>
    /// Gets the length of every row along the axis that scrolls, margins included, when the rows all have one: the rows are given
    /// it and are not measured, and a position is found by a division. With <see langword="null"/>, the default, each row takes its
    /// content's length, which is measured.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite length above 0.</exception>
    public float? FixedExtent
    {
        get;
        init => field = value is not { } v || (float.IsFinite(v) && v > 0) ? value : throw OutOfRange(nameof(FixedExtent), value, "above 0");
    }

    /// <summary>
    /// Gets the function that gives, for an item's index, the length of its row along the axis that scrolls, margins included, when
    /// the app knows each row's length before the row is made (design §3.4, "予定表のタイムラインが足す 2 つの口"): the per-row form
    /// of <see cref="FixedExtent"/>, as Flutter's <c>itemExtentBuilder</c>. The rows are given it and are not measured, so that the
    /// content's length and every position are exact from the first frame, and content longer than its row does not stretch the row.
    /// With <see langword="null"/>, the default, no row's length is given. The list keeps the lengths: it calls the function once for
    /// each item when the items change, for a <see cref="ListSignal{T, TKey}"/> only for the items put in, and never while it scrolls;
    /// <see cref="VirtualListState.InvalidateExtent"/> and <see cref="VirtualListState.InvalidateExtents"/> tell it that a length
    /// changed. A signal the function reads is not tracked. A length that is not a finite number above 0 throws
    /// <see cref="InvalidOperationException"/>. A list with it takes neither <see cref="FixedExtent"/>, <see cref="EstimatedExtent"/>,
    /// <see cref="Tiles"/>, nor <see cref="Loop"/>.
    /// </summary>
    public Func<int, float>? ExtentOf { get; init; }

    /// <summary>
    /// Gets the length taken for a row not measured yet; with <see langword="null"/>, the default, the mean of the rows measured.
    /// A list that is as long as its rows keeps that mean as it is while its start does not show.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite length above 0.</exception>
    public float? EstimatedExtent
    {
        get;
        init => field = value is not { } v || (float.IsFinite(v) && v > 0) ? value : throw OutOfRange(nameof(EstimatedExtent), value, "above 0");
    }

    /// <summary>
    /// Gets the function that names, for an item's index, the index of the item whose row stays at the viewport's start while the
    /// item's row is scrolled under it, or -1 for none (design §13.1, "The list and data group"): a group's header for the items of
    /// the group, a tree's parent for its children. The list makes such a row even outside its range and draws it over the others at
    /// the start, the rows of a chain in their order; the next row of the same depth pushes it out. With <see langword="null"/>, the
    /// default, no row stays. The function returns an index before the item's, and is called on the frame path.
    /// </summary>
    public Func<int, int>? StickyParent { get; init; }

    /// <summary>
    /// Gets the function that names, for an item's index, the index of the item under whose node the item's node goes in the
    /// accessibility tree, or -1 for the list's node (design §4.4.1, "A flattened tree"). With <see langword="null"/>, the default,
    /// the rows' nodes are the list's children, as before. With it, each row's node goes under its parent's: the parent row's node
    /// when the list lays that row out, and otherwise a node written from <see cref="AccessibleItem"/>. A row's own level comes from its
    /// <c>Accessible</c> information then, and its place and count from <see cref="AccessiblePlace"/> and <see cref="AccessibleCount"/>;
    /// the list writes no place and no count of its own. The function returns an index before the item's.
    /// </summary>
    public Func<int, int>? AccessibleParent { get; init; }

    /// <summary>
    /// Gets the function that gives, for an item's index, the item's place among the items under the same node in
    /// <see cref="AccessibleParent"/>'s outline, from 1; 0 for none (design §4.4.1, "The place and the count"). The list writes it on
    /// the item's node, its row's or the one written from <see cref="AccessibleItem"/>, unless that information gives a place. It is
    /// read only with <see cref="AccessibleParent"/>, and called in each frame whose accessibility tree writes the node again, so it
    /// reads a number the app keeps rather than counting. A value of 0 or below counts as none, and a place the node's information
    /// gives wins (the owner's decision, https://github.com/YUKIKEDA/XylemUI/pull/1238#issuecomment-7645138225).
    /// </summary>
    public Func<int, int>? AccessiblePlace { get; init; }

    /// <summary>
    /// Gets the function that gives, for an item's index, the number of the items under the item's node in
    /// <see cref="AccessibleParent"/>'s outline, or for -1 the number under the list's node; 0 for none (design §4.4.1, "The count on
    /// the container"). The list writes it on that node, which assistive technology reads as the count of each item below it, unless
    /// the node's information gives a count. It is read only with <see cref="AccessibleParent"/>, and called as
    /// <see cref="AccessiblePlace"/> is. A value of 0 or below counts as none, a count the node's information gives wins, and -1 names
    /// the list's node (the owner's decision, https://github.com/YUKIKEDA/XylemUI/pull/1238#issuecomment-7645138225).
    /// </summary>
    public Func<int, int>? AccessibleCount { get; init; }

    /// <summary>
    /// Gets the function that gives, for an item's index, the place in its table, from 1, of the item's row when the row's role is
    /// <see cref="SemanticsRole.Row"/>; 0 for the default, the index plus 1 (design §4.4.1, "The shape of AX4"). A table that does not
    /// count a row the list lays out (a header row it holds as an item) gives its own number. A row index the row's information gives
    /// wins. It is called in each frame whose accessibility tree writes the row's node again, so it reads a number the app keeps rather
    /// than counting; with it, a part gives the number without making information for each row.
    /// </summary>
    public Func<int, int>? AccessibleRowIndex { get; init; }

    /// <summary>
    /// Gets the function that gives the accessibility information of an item whose row the list does not lay out. It is read in two
    /// places. With <see cref="AccessibleParent"/>, when a row the list lays out is below the item in the outline, it writes the
    /// item's node: its role, name, states, and level, and a place and a count that win over <see cref="AccessiblePlace"/>'s and
    /// <see cref="AccessibleCount"/>'s; with <see langword="null"/> there, such an item's node is a group with no name. With
    /// <see cref="FollowEnd"/>, with or without <see cref="AccessibleParent"/>, its name is what assistive technology reads for an item
    /// that comes below the last one, or ends growing, while the list does not lay out its row (design §3.4, "下にそろえる一覧"). It is
    /// called in each frame whose accessibility tree writes such a node again (a scroll moves its box), so it returns information the
    /// app keeps rather than making it: a new <see cref="AccessibilityInfo"/> and name at each call allocate on the frame path.
    /// </summary>
    public Func<int, AccessibilityInfo>? AccessibleItem { get; init; }

    /// <summary>
    /// Gets the function that names, for an item's index and the direction of Tab (<see langword="true"/> for Shift+Tab), the index of
    /// the next item after it, or before it, whose row has a stop of Tab; -1 when none has (design §3.4.2, "作った行の先の止まり所").
    /// When a row the list has not made lies between the row that has the focus and the stop the walk of Tab found in the rows made,
    /// or the walk found none, the list asks it, and Tab goes to the nearer of the two: the row it names is made, scrolled to, and
    /// walked into, however far it is. The focused row stays made when it is scrolled away (§3.4.2, "フォーカスとの契約"), so the
    /// rows between are what tell whether a stop is passed. With <see langword="null"/>, the default, Tab makes up to one
    /// <see cref="CacheExtent"/> of rows past the focused one, and leaves the list when they have no stop. A document view gives it,
    /// so that Tab reaches a link far past a long run of text without one.
    /// </summary>
    public Func<int, bool, int>? NextTabStop { get; init; }

    private static ArgumentOutOfRangeException OutOfRange(string name, float? value, string bound) =>
        new(name, value, $"The {name} option is a finite length {bound}.");
}

/// <summary>
/// A range of the indices of a list's items: from <see cref="Start"/> up to, and not including, <see cref="End"/>.
/// </summary>
/// <param name="Start">The first index.</param>
/// <param name="End">The index after the last.</param>
public readonly record struct IndexRange(int Start, int End)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "IndexRange";
        }

        var text = RecordText.Begin("IndexRange");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the number of indices in the range.
    /// </summary>
    public int Count => End - Start;
}

/// <summary>
/// The state of a virtualized list that the app reads and moves (design §3.4, "The shape of P02e"): its box's scroll state and the
/// rows that show.
/// </summary>
public sealed class VirtualListState
{
    private readonly Signal<IndexRange> _visibleRange = Signal.Create(default(IndexRange));
    private readonly Signal<float> _cacheExtent = Signal.Create(250f);

    // Where the list is to its end; the signals are made when they are first read, as few lists follow their end.
    private Signal<bool>? _isFollowing;
    private Signal<int>? _addedBelow;
    private bool _following;
    private int _below;

    /// <summary>
    /// Initializes a new instance of the <see cref="VirtualListState"/> class, with a scroll state of its own.
    /// </summary>
    public VirtualListState()
        : this(new ScrollState()) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="VirtualListState"/> class with a scroll state the box has already.
    /// </summary>
    /// <param name="scroll">The scroll state.</param>
    internal VirtualListState(ScrollState scroll) => Scroll = scroll;

    /// <summary>
    /// Gets the scroll state of the list's box (design §3.4.1). Its position is found from the row the list keeps at the top of the
    /// viewport, and moves when the rows above that row are measured.
    /// </summary>
    public ScrollState Scroll { get; }

    /// <summary>
    /// Gets the indices of the rows that show in the viewport, written after the layout pass and when the position changes.
    /// </summary>
    public IReadOnlySignal<IndexRange> VisibleRange => _visibleRange;

    /// <summary>
    /// Gets whether the list follows its end now (<see cref="VirtualOptions.FollowEnd"/>); always <see langword="false"/> for a list
    /// without the option.
    /// </summary>
    public IReadOnlySignal<bool> IsFollowing => _isFollowing ??= Signal.Create(_following);

    /// <summary>
    /// Gets the number of the items that came below the last one while the list does not follow its end, and are still in it: the
    /// number of new messages a button of the app's shows (design §3.4, "下にそろえる一覧"). An item put in over one that was there
    /// already is not counted, and the number is 0 again when the list follows.
    /// </summary>
    public IReadOnlySignal<int> AddedBelow => _addedBelow ??= Signal.Create(_below);

    /// <summary>
    /// Scrolls the list to the end of its last row; a list with <see cref="VirtualOptions.FollowEnd"/> follows its end again. A
    /// position that changes drops a pending reveal of a focused node inside the list, as <see cref="ScrollToIndex"/> does.
    /// </summary>
    /// <exception cref="InvalidOperationException">The state is not the state of a list, or its list went away, or the list's rows
    /// loop (<see cref="VirtualOptions.Loop"/>), which have no end.</exception>
    [UiThreadOnly]
    public void ScrollToEnd()
    {
        Vector2 before = Scroll.OffsetValue;
        HostOrThrow().ScrollToEnd();
        if (Scroll.OffsetValue != before)
        {
            Scroll.YieldReveal();
        }
    }

    /// <summary>
    /// Scrolls the list so that the row of an item shows (design §3.4, "Moving by index"): its position is found from the lengths of
    /// the rows before it, measured or estimated, the rows around it are made in the next frame, and once the row is measured the
    /// position is set again with its length. The same four alignments as GPUI's <c>ScrollStrategy</c>. A position that changes
    /// drops a pending reveal of a focused node inside the list, as <see cref="ScrollState.ScrollTo"/> does (design §7, "Bring
    /// into view"; the owner's decision on PR #1222).
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <param name="align">Where the row goes in the viewport; <see cref="ScrollAlign.Nearest"/> moves the least, and not at all
    /// when the row shows whole.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an index of the items.</exception>
    /// <exception cref="InvalidOperationException">The state is not the state of a list, or its list went away.</exception>
    [UiThreadOnly]
    public void ScrollToIndex(int index, ScrollAlign align = ScrollAlign.Nearest)
    {
        Vector2 before = Scroll.OffsetValue;
        HostOrThrow().ScrollToIndex(index, align);
        if (Scroll.OffsetValue != before)
        {
            Scroll.YieldReveal();
        }
    }

    /// <summary>
    /// Makes the row of an item at once, if the list has not made it, scrolls to it as <see cref="ScrollToIndex"/> does, and gives
    /// the focus to the row's own node when it takes the focus, Tab stop or not (a list box's rows but one are none), and else to the
    /// first node of the row in the order of Tab (design §13.1, "Focus and Tab"), and else, when every part of the row is no stop of
    /// Tab, to the first part in the order of the tree that takes the focus: a key that moves to a row outside the range focuses it
    /// in the same frame. A row with no node that takes the focus is scrolled to all the same.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <param name="align">Where the row goes in the viewport.</param>
    /// <returns>Whether a node of the row took the focus.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an index of the items.</exception>
    /// <exception cref="InvalidOperationException">The state is not the state of a list, or its list went away.</exception>
    public bool FocusIndex(int index, ScrollAlign align = ScrollAlign.Nearest) => HostOrThrow().FocusIndex(index, align);

    /// <summary>
    /// Returns the position of an item's row along the axis that scrolls, in the coordinates of <see cref="Scroll"/>'s offset: the
    /// lengths of the rows before it, measured or estimated as the list estimates them, and the gaps between them, after the space
    /// that <see cref="VirtualOptions.BottomAligned"/> leaves over the first. A key that moves by a page (PageUp, PageDown) reads it
    /// for rows not made yet.
    /// </summary>
    /// <param name="index">The item's index, from 0 to the number of items; the number gives the end of the last row.</param>
    /// <returns>The position.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of that range.</exception>
    /// <exception cref="InvalidOperationException">The state is not the state of a list, or its list went away.</exception>
    public float PositionOf(int index)
    {
        IVirtualHost host = HostOrThrow();
        if ((uint)index > (uint)host.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "The index is from 0 to the number of the list's items.");
        }

        return host.PositionOf(index);
    }

    /// <summary>
    /// Returns the index of the item whose row is at a position along the axis that scrolls, in the coordinates of
    /// <see cref="PositionOf"/>: the last row that starts at or before it. A position before the first row gives 0, one past the
    /// last row the last index, and a list with no items -1.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <returns>The index.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is not a finite number.</exception>
    /// <exception cref="InvalidOperationException">The state is not the state of a list, or its list went away.</exception>
    public int IndexAt(float position)
    {
        IVirtualHost host = HostOrThrow();
        if (!float.IsFinite(position))
        {
            throw new ArgumentOutOfRangeException(nameof(position), position, "The position is a finite number.");
        }

        return host.Count == 0 ? -1 : host.IndexAt(position);
    }

    /// <summary>
    /// Tells the list that the length <see cref="VirtualOptions.ExtentOf"/> gives for an item's row changed: the list reads it again,
    /// and the next frame moves the rows after it by the difference. The row at the top of the viewport stays where it is.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an index of the items.</exception>
    /// <exception cref="InvalidOperationException">The state is not the state of a list, or its list went away; or the list has no
    /// <see cref="VirtualOptions.ExtentOf"/>, or it gave a length that is not a finite number above 0.</exception>
    [UiThreadOnly]
    public void InvalidateExtent(int index)
    {
        UiThread.VerifyAccess();
        HostOrThrow().InvalidateExtent(index);
    }

    /// <summary>
    /// Tells the list that the lengths <see cref="VirtualOptions.ExtentOf"/> gives changed: the list reads every row's again, and
    /// the next frame lays the rows out with them. The row at the top of the viewport stays where it is.
    /// </summary>
    /// <exception cref="InvalidOperationException">The state is not the state of a list, or its list went away; or the list has no
    /// <see cref="VirtualOptions.ExtentOf"/>, or it gave a length that is not a finite number above 0; the list then keeps the
    /// lengths before.</exception>
    [UiThreadOnly]
    public void InvalidateExtents()
    {
        UiThread.VerifyAccess();
        HostOrThrow().InvalidateExtents();
    }

    /// <summary>
    /// Keeps the place through the next change of the items, in place of the row at the top of the viewport (design §3.4, "スクロールの
    /// 基準"): the scroll offset stays, and the rows now at it show; a focus in a row goes to the row now at its index, without a
    /// scroll. A data grid's sort and filter change the items so (design §13.1, the owner's decision on Issue #1822's comment
    /// 8287837275). Before the list is built, nothing changes.
    /// </summary>
    [UiThreadOnly]
    internal void KeepPlace()
    {
        UiThread.VerifyAccess();
        Host?.KeepPlace();
    }

    /// <summary>
    /// Gets or sets the list the state belongs to.
    /// </summary>
    internal IVirtualHost? Host { get; set; }

    /// <summary>
    /// Gets or sets what the state's last list left of its end, which a list of the same keys made with the state goes on from (design
    /// §3.4, "下にそろえる一覧"); its type is the block's own.
    /// </summary>
    internal object? Left { get; set; }

    /// <summary>
    /// Notes, while a hot reload's rebuild makes new trees, that a new list takes the state from a list of an old tree, which takes it
    /// back when the rebuild fails and no list has it then (design §2.13, "作り直しで例外が出た時").
    /// </summary>
    /// <param name="state">The state.</param>
    /// <param name="held">The list that has it.</param>
    /// <param name="left">What that list left of its end (<see cref="Left"/>).</param>
    internal static void NoteMove(VirtualListState state, IVirtualHost held, object? left) =>
        HotReloadKeys.NoteMove(() =>
        {
            if (state.Host is null)
            {
                state.Host = held;
                state.Left = null;
                held.TakeBack(left);
            }
        });

    /// <summary>
    /// Gets or sets the columns that follow the state (<see cref="VirtualColumns"/>), which a grid of tiles does not take, and whose
    /// frozen part a strip of spans in the rows leaves out of its range; <see langword="null"/> for none.
    /// </summary>
    internal VirtualColumns? Columns { get; set; }

    /// <summary>
    /// Gets or sets where the last strip of spans in the rows was across in the list's content (<see cref="SpansHost"/>), which a strip
    /// made since takes until its first layout: the strips of a list's rows are mostly at the same place.
    /// </summary>
    internal float SpanStripLeft { get; set; }

    /// <summary>
    /// Gets the length before and after the viewport whose rows the list makes (<see cref="VirtualOptions.CacheExtent"/>), which
    /// the columns of its rows use across (<see cref="VirtualColumns"/>). A signal, so that columns made before the list is bound
    /// find their range again when the list writes its own.
    /// </summary>
    internal IReadOnlySignal<float> CacheExtent => _cacheExtent;

    /// <summary>
    /// Writes the length the list's options give, when it changed.
    /// </summary>
    /// <param name="length">The length.</param>
    internal void SetCacheExtent(float length)
    {
        if (length != _cacheExtent.Peek())
        {
            _cacheExtent.Set(length);
        }
    }

    /// <summary>
    /// Writes whether the list follows its end, and how many items came below while it does not, when they changed: both at once for
    /// an effect that reads both.
    /// </summary>
    /// <param name="following">Whether it follows.</param>
    /// <param name="below">The number of items.</param>
    internal void SetEnd(bool following, int below)
    {
        if (_following == following && _below == below)
        {
            return;
        }

        (_following, _below) = (following, below);
        ReactiveRuntime.EnterBatch();
        try
        {
            _isFollowing?.Set(following);
            _addedBelow?.Set(below);
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Gets the rows that show, without tracking the signal.
    /// </summary>
    internal IndexRange ShownRange => _visibleRange.Peek();

    /// <summary>
    /// Writes the rows that show, when they changed.
    /// </summary>
    /// <param name="range">The rows.</param>
    internal void SetVisibleRange(IndexRange range)
    {
        if (range != _visibleRange.Peek())
        {
            _visibleRange.Set(range);
        }
    }

    private IVirtualHost HostOrThrow() => Host ?? throw new InvalidOperationException("The state is not the state of a virtualized list.");
}

/// <summary>
/// An axis a box scrolls along (design §3.4, "行 B4 で広げること").
/// </summary>
public enum ScrollAxis : byte
{
    /// <summary>
    /// The vertical axis: the rows go down.
    /// </summary>
    Vertical,

    /// <summary>
    /// The horizontal axis: the rows go to the right.
    /// </summary>
    Horizontal,
}

/// <summary>
/// Where <see cref="VirtualListState.ScrollToIndex"/> puts a row in the viewport.
/// </summary>
public enum ScrollAlign : byte
{
    /// <summary>
    /// The least move that shows the row: none when it shows whole, its start at the viewport's start when it is before, its end at
    /// the viewport's end when it is after.
    /// </summary>
    Nearest,

    /// <summary>
    /// The row's start at the viewport's start.
    /// </summary>
    Top,

    /// <summary>
    /// The row's middle at the viewport's middle.
    /// </summary>
    Center,

    /// <summary>
    /// The row's end at the viewport's end.
    /// </summary>
    Bottom,
}
