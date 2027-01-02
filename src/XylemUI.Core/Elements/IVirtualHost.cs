using System.Numerics;

namespace XylemUI;

/// <summary>
/// What the layout, the frame, and the draw stage ask a virtualized list for (design §3.4, "The shape of P02e"), without its item
/// types.
/// </summary>
internal interface IVirtualHost : IVirtualizedFocusHost
{
    /// <summary>
    /// Gets the length every row takes along the axis that scrolls, margins included, or <see langword="null"/> when each row is
    /// measured.
    /// </summary>
    float? FixedExtent { get; }

    /// <summary>
    /// Gets a value indicating whether the app gives each row its length (<see cref="VirtualOptions.ExtentOf"/>): the layout takes
    /// <see cref="LengthOf"/> for the row and does not measure it.
    /// </summary>
    bool GivesExtents { get; }

    /// <summary>
    /// Reads the length the app gives for a row again (<see cref="VirtualListState.InvalidateExtent"/>).
    /// </summary>
    /// <param name="index">The row's index.</param>
    void InvalidateExtent(int index);

    /// <summary>
    /// Reads the length the app gives for every row again (<see cref="VirtualListState.InvalidateExtents"/>).
    /// </summary>
    void InvalidateExtents();

    /// <summary>
    /// Keeps the place through the next change of the items (<see cref="VirtualListState.KeepPlace"/>).
    /// </summary>
    void KeepPlace();

    /// <summary>
    /// Gets a value indicating whether the list's box scrolls along the horizontal axis; along the vertical one otherwise.
    /// </summary>
    bool Horizontal { get; }

    /// <summary>
    /// Gets the columns of the table whose rows the list makes (<see cref="VirtualListState.Columns"/>), or <see langword="null"/>.
    /// </summary>
    VirtualColumns? Columns { get; }

    /// <summary>
    /// Gets the lines of a list that lays its items out as tiles (<see cref="VirtualOptions.Tiles"/>, design §3.4, "タイルの格子"), or
    /// <see langword="null"/> for a list of rows: the layout reads the tiles' lengths and places from them, and a grid view reads an
    /// item's place in its line, the items of its line, and the rectangle of an item it has not made (PR #1505's proposal 7).
    /// </summary>
    TileLines? Tiles { get; }

    /// <summary>
    /// Returns whether a row is laid out (in view or in the cache extent), with its index; a row kept outside them is not.
    /// </summary>
    /// <param name="row">A child of the list's box.</param>
    /// <param name="index">The row's index among the items.</param>
    /// <returns>Whether the row is laid out.</returns>
    bool LaysOut(NodeHandle row, out int index);

    /// <summary>
    /// Returns whether a row is in the list's range (in view or in the cache extent), with its index: the rows the accessibility tree
    /// holds. A row made only to stay at the viewport's start (<see cref="VirtualOptions.StickyParent"/>), or kept outside the range,
    /// is not.
    /// </summary>
    /// <param name="row">A child of the list's box.</param>
    /// <param name="index">The row's index among the items.</param>
    /// <returns>Whether the row is in the range.</returns>
    bool InRange(NodeHandle row, out int index);

    /// <summary>
    /// Returns whether the list keeps a row outside its range for the accessibility tree (<see cref="VirtualOptions.KeptIndex"/>):
    /// the tree holds it as it holds the rows in the range.
    /// </summary>
    /// <param name="row">A child of the list's box.</param>
    /// <returns>Whether the list keeps it.</returns>
    bool Keeps(NodeHandle row);

    /// <summary>
    /// Gets the number of items.
    /// </summary>
    int Count { get; }

    /// <summary>
    /// Returns a row's index among the items, laid out or kept outside its range.
    /// </summary>
    /// <param name="row">A child of the list's box.</param>
    /// <param name="index">The row's index, or -1.</param>
    /// <returns>Whether the node is a row of the list.</returns>
    bool IndexOf(NodeHandle row, out int index);

    /// <summary>
    /// Records the length a row took along the axis that scrolls, margins included, when it was laid out.
    /// </summary>
    /// <param name="index">The row's index.</param>
    /// <param name="extent">The length.</param>
    void Measured(int index, float extent);

    /// <summary>
    /// Begins a layout of the box: the gap between rows, the padding before and after them, and the content box's length along the
    /// axis, resolved for this layout.
    /// </summary>
    /// <param name="gap">The gap.</param>
    /// <param name="start">The padding and border before the first row.</param>
    /// <param name="end">The padding after the last row, which counts in the scroll range.</param>
    /// <param name="content">The content box's length along the axis, or NaN when this layout does not know it.</param>
    void BeginLayout(float gap, float start, float end, float content);

    /// <summary>
    /// Returns the position of a row's start along the axis that scrolls, from the start of the content: the space before the
    /// first row (<see cref="SetContent"/>), the lengths of the rows before it, measured or estimated, and the gaps between them.
    /// </summary>
    /// <param name="index">The index, from 0 to the number of items.</param>
    /// <returns>The position.</returns>
    float PositionOf(int index);

    /// <summary>
    /// Returns the index of the row at a position along the axis that scrolls, in the coordinates of <see cref="PositionOf"/>: the
    /// last whose start is at or before it, clamped to the items; 0 with no items.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <returns>The index.</returns>
    int IndexAt(float position);

    /// <summary>
    /// Returns the length of a row along the axis that scrolls: its own when it was measured, the fixed or estimated one otherwise.
    /// </summary>
    /// <param name="index">The row's index.</param>
    /// <returns>The length.</returns>
    float LengthOf(int index);

    /// <summary>
    /// Returns the length of all the rows along the axis that scrolls, with the gaps between them.
    /// </summary>
    /// <returns>The length.</returns>
    float ContentLength();

    /// <summary>
    /// Gets or sets a value indicating whether a run of the layout pass took the box's own length along the axis that scrolls from
    /// its content length (design §3.4, "フレームの中の段", Issue #1188's item 5a). The materialization stage clears it before each
    /// pass.
    /// </summary>
    bool SizedByContent { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the box's layout, in a pass that sized the box by its content, found its content
    /// length changed by the rows it measured: the box's own length is then stale, and the next round of the materialization stage
    /// lays it out again from its parent.
    /// </summary>
    bool LengthChanged { get; set; }

    /// <summary>
    /// Gets a value indicating whether the last layout gave the box the length of all its rows, with no length or limit of its own
    /// (design §3.4, "長さの限りが無い場所の一覧"): the container around it scrolls its rows.
    /// </summary>
    bool Unlimited { get; }

    /// <summary>
    /// Gets a value indicating whether the list joined the running pass's hold (<see cref="BeginHold"/>).
    /// </summary>
    bool IsHolding { get; }

    /// <summary>
    /// Notes, at the layout of the box, whether its length is that of all its rows (<see cref="Unlimited"/>).
    /// </summary>
    /// <param name="asLongAsRows">Whether it is.</param>
    void NoteLength(bool asLongAsRows);

    /// <summary>
    /// Begins the hold of an <see cref="Unlimited"/> list in a layout pass: reads the part of it that shows, and takes the row at the
    /// start of that part as the anchor.
    /// </summary>
    /// <param name="offset">The position of the container that scrolls it, along its axis.</param>
    /// <param name="pageAtEnd">Whether that container is at its end.</param>
    /// <returns>What the list can hold where it shows.</returns>
    HoldKind BeginHold(float offset, bool pageAtEnd);

    /// <summary>
    /// Returns where a held place was when the hold began, from the start of the box's border box.
    /// </summary>
    /// <param name="kind">What is held.</param>
    /// <returns>The place.</returns>
    float HeldStart(HoldKind kind);

    /// <summary>
    /// Returns where a held place is now, from the start of the box's border box.
    /// </summary>
    /// <param name="kind">What is held.</param>
    /// <returns>The place.</returns>
    float HeldPosition(HoldKind kind);

    /// <summary>
    /// Returns how far the list's own rows moved a held place since the hold began.
    /// </summary>
    /// <param name="kind">What is held.</param>
    /// <returns>The way; negative toward the start.</returns>
    float HeldGrowth(HoldKind kind);

    /// <summary>
    /// Ends the hold, after the scroll ranges are written: a move by index whose row is measured now is placed again.
    /// </summary>
    void EndHold();

    /// <summary>
    /// Returns the end of the box's scrollable overflow along the axis that scrolls, from its padding box's start: the padding
    /// before, the rows, and the padding after.
    /// </summary>
    /// <returns>The end.</returns>
    float ScrollableEnd();

    /// <summary>
    /// Makes the rows the range needs and takes out the rows outside it (design §3.4, "The frame's stages"). The first round runs
    /// before the layout pass; a later one, after a pass whose rows did not fill the range, makes twice as many more rows as the
    /// round before.
    /// </summary>
    /// <param name="round">The round of the frame, from 0.</param>
    /// <returns>Whether a row was made or taken out.</returns>
    bool Materialize(int round);

    /// <summary>
    /// Writes the position its anchor row gives the box's scroll state, and the rows that show, after a layout pass (design §3.4,
    /// "The anchor of the scroll"). It runs in the batch that writes the scroll ranges.
    /// </summary>
    void AfterLayout();

    /// <summary>
    /// Notes the position the scroll state holds after its range was written, which may have kept it in the range.
    /// </summary>
    void NotePosition();

    /// <summary>
    /// Returns whether a row is drawn: laid out, and in the viewport at the box's position now.
    /// </summary>
    /// <param name="row">A child of the list's box.</param>
    /// <returns>Whether the row is drawn.</returns>
    bool Draws(NodeHandle row);

    /// <summary>
    /// Scrolls so that a row shows (<see cref="VirtualListState.ScrollToIndex"/>).
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <param name="align">Where the row goes.</param>
    void ScrollToIndex(int index, ScrollAlign align);

    /// <summary>
    /// Scrolls to the end of the last row, and follows it in a list that does (<see cref="VirtualListState.ScrollToEnd"/>).
    /// </summary>
    void ScrollToEnd();

    /// <summary>
    /// Leaves what the next list of the state goes on from (<see cref="VirtualListState.Left"/>): the list goes away, or another list
    /// takes its state.
    /// </summary>
    void Leave();

    /// <summary>
    /// Takes the state back after a hot reload's rebuild that failed (<see cref="VirtualListState.NoteMove"/>): the list goes on from
    /// what it left.
    /// </summary>
    /// <param name="left">What it left of its end; <see langword="null"/> for a list that keeps nothing of it.</param>
    void TakeBack(object? left);

    /// <summary>
    /// Takes a move of the box's scroll state by an input or the app, as it happens: a list that follows its end stops, or follows
    /// again (design §3.4, "下にそろえる一覧"). A position a layout writes is no move.
    /// </summary>
    /// <param name="from">The position before.</param>
    /// <param name="to">The position now.</param>
    void ScrollMoved(Vector2 from, Vector2 to);

    /// <summary>
    /// Gets a value indicating whether the list has assistive technology read its new last items itself
    /// (<see cref="VirtualOptions.FollowEnd"/>), so that its rows are no live regions of its role.
    /// </summary>
    bool ReadsNewItems { get; }

    /// <summary>
    /// Has assistive technology read the items that wait to be read (<see cref="UiWindow.NoteUnread"/>), after the frame's layout and
    /// its accessibility stage.
    /// </summary>
    void ReadNewItems();

    /// <summary>
    /// Gets a value indicating whether Tab enters the list at its last item, or at the one that had the focus before
    /// (<see cref="VirtualOptions.BottomAligned"/>).
    /// </summary>
    bool EntersAtEnd { get; }

    /// <summary>
    /// Notes that a node in a row took the focus, in a list Tab enters at its end (<see cref="EntersAtEnd"/>).
    /// </summary>
    /// <param name="row">The row: a child of the list's box.</param>
    void NoteFocus(NodeHandle row);

    /// <summary>
    /// Makes at once, if the list has not made it, the row Tab enters the list at: the one that had the focus last, or the last
    /// item's when none had it or its item is gone.
    /// </summary>
    /// <param name="made">Whether it was made now.</param>
    /// <returns>The row, or none for a list with no item.</returns>
    NodeHandle MakeEntryRow(out bool made);

    /// <summary>
    /// Takes out a row <see cref="MakeEntryRow"/> made, which took no focus.
    /// </summary>
    /// <param name="row">The row.</param>
    void DropRow(NodeHandle row);

    /// <summary>
    /// Takes the content box's length, once the rows of a layout are measured: a list with
    /// <see cref="VirtualOptions.BottomAligned"/> leaves the space its rows do not fill before the first one, which
    /// <see cref="PositionOf"/> and <see cref="IndexAt"/> count from then on.
    /// </summary>
    /// <param name="content">The content box's length along the axis.</param>
    void SetContent(float content);

    /// <summary>
    /// Makes an item's row at once, scrolls to it, and focuses its own node, its first node in the order of Tab, or its first node
    /// that takes the focus (<see cref="VirtualListState.FocusIndex"/>).
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <param name="align">Where the row goes.</param>
    /// <returns>Whether a node took the focus.</returns>
    bool FocusIndex(int index, ScrollAlign align);

    /// <summary>
    /// Gets the number of rows that stay at the viewport's start now (<see cref="VirtualOptions.StickyParent"/>), written when the
    /// position or the rows change; 0 for a list without the option.
    /// </summary>
    int StickyCount { get; }

    /// <summary>
    /// Returns a row that stays at the viewport's start, in the order of the chain, and how far along the axis that scrolls the draw
    /// stage moves it from its own place to the place it stays at.
    /// </summary>
    /// <param name="slot">The place in the chain, from 0 to <see cref="StickyCount"/>.</param>
    /// <param name="shift">The distance, in logical pixels.</param>
    /// <returns>The row: a child of the list's box.</returns>
    NodeHandle StickyRow(int slot, out float shift);

    /// <summary>
    /// Returns how far along the axis that scrolls a row is moved from its own place while it stays at the viewport's start: the
    /// shift of <see cref="StickyRow"/>, read where a node's box in the window is found.
    /// </summary>
    /// <param name="row">A child of the list's box.</param>
    /// <returns>The distance, in logical pixels; 0 for a row that does not stay.</returns>
    float StuckShift(NodeHandle row);

    /// <summary>
    /// Gets a value indicating whether the list nests its rows' accessibility nodes (<see cref="VirtualOptions.AccessibleParent"/>).
    /// </summary>
    bool HasOutline { get; }

    /// <summary>
    /// Returns the index of the item under whose node an item's node goes in the accessibility tree, or -1 for the list's node.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The parent's index, or -1.</returns>
    int OutlineParent(int index);

    /// <summary>
    /// Returns the information of the node of an item whose row is not in the range (<see cref="VirtualOptions.AccessibleItem"/>).
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The information, or <see langword="null"/> when the list has no function for it.</returns>
    AccessibilityInfo? OutlineItem(int index);

    /// <summary>
    /// Returns an item's place among the items under the same node in the accessibility tree, from 1
    /// (<see cref="VirtualOptions.AccessiblePlace"/>).
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The place, or 0 for none.</returns>
    int OutlinePlace(int index);

    /// <summary>
    /// Returns the number of the items under an item's node in the accessibility tree, or under the list's node for -1
    /// (<see cref="VirtualOptions.AccessibleCount"/>).
    /// </summary>
    /// <param name="index">The item's index, or -1.</param>
    /// <returns>The number, or 0 for none.</returns>
    int OutlineCount(int index);

    /// <summary>
    /// Returns the place in its table, from 1, of an item's row of the role <see cref="SemanticsRole.Row"/>
    /// (<see cref="VirtualOptions.AccessibleRowIndex"/>): the function's, else the item's index plus 1.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The place.</returns>
    int RowIndexOf(int index);

    /// <summary>
    /// Returns a number for an item that stays the same until the accessibility tree releases it (<see cref="ReleaseOutlineId"/>): the
    /// key of the node the tree writes for an item with no row.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The number, from 1.</returns>
    int OutlineId(int index);

    /// <summary>
    /// Forgets a number <see cref="OutlineId"/> gave, when the node written with it leaves the accessibility tree: the list keeps the
    /// numbers of the nodes in the tree only, not one for each item the tree ever wrote.
    /// </summary>
    /// <param name="id">The number.</param>
    void ReleaseOutlineId(int id);

    /// <summary>
    /// Returns the row of an item when the list made it, or none.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The row: a child of the list's box, or none.</returns>
    NodeHandle RowOf(int index);

    /// <summary>
    /// Scrolls to a row when a node inside it is to be brought into view. A row kept outside the range has no position of its own
    /// (design §3.4, "The rows that leave the range"): the list scrolls to it and returns <see langword="true"/>, and the node is
    /// brought into view in the frame that lays the row out. A row in the range is brought into view as any node is, and the method
    /// returns <see langword="false"/>; in a list whose rows stay at the viewport's start, the list first scrolls the row out from
    /// under them (design §13.1, "The list and data group").
    /// </summary>
    /// <param name="row">A child of the list's box.</param>
    /// <returns>Whether the list scrolled to a row kept outside its range.</returns>
    bool RevealRow(NodeHandle row);

    /// <summary>
    /// Gets a value indicating whether the list's position is a value the user chose, as in a rolling column of a date or a time
    /// picker, whose row in the middle is its value. Bringing a row into view, which must not change a value, then leaves the list
    /// where it is and brings the list itself into view (design §3.4, "行を使い回す列"; Issue #1934).
    /// </summary>
    bool PositionIsValue { get; }

    /// <summary>
    /// Gets the node the list's box holds over its rows, apart from them (design §13.1, "The list and data group", the answer to
    /// question 24: a list box's rubber band), or none.
    /// </summary>
    NodeHandle Overlay { get; }

    /// <summary>
    /// Makes a node the one the box holds over its rows: it is the box's last child, positioned absolutely in the box's padding box
    /// as the content scrolls, laid out after the rows, drawn after them and after the rows that stay at the start, and neither a row
    /// nor in the accessibility tree. It is hidden until <see cref="PlaceOverlay"/> gives it a place.
    /// </summary>
    /// <param name="node">A node of the box's tree with no parent.</param>
    void SetOverlay(NodeHandle node);

    /// <summary>
    /// Shows the node over the rows at a rectangle, or hides it.
    /// </summary>
    /// <param name="rect">The rectangle, in the coordinates of the box's border box with its content not scrolled, the coordinates
    /// the rows are laid out in; <see langword="null"/> hides the node.</param>
    void PlaceOverlay(Rect? rect);

    /// <summary>
    /// Takes the end of a drag or a fling of the box's scroll: a list whose rows loop comes to rest with a row at the middle
    /// (design §3.4, "回る一覧"); any other list does nothing.
    /// </summary>
    void ScrollEnded();
}

/// <summary>
/// What the focus asks a virtualized list when Tab would leave it, or pass over items it has not made (design §3.4.2, "Keyboard
/// moves at a virtualized boundary").
/// </summary>
internal interface IVirtualizedFocusHost
{
    /// <summary>
    /// Makes, at once, the rows after a row (before it, for Shift+Tab) that are not made yet, up to the row the walk found next or one
    /// cache extent's length of rows made, so that Tab can go on into them. Returns whether it made a row; the focus then walks again, and leaves the
    /// list when the rows made have no node that takes the focus.
    /// </summary>
    /// <param name="row">The row the focus is in: a child of the list's box.</param>
    /// <param name="next">The row the walk found next in the list, or none when it found none in the list.</param>
    /// <param name="backward">Whether the move is Shift+Tab.</param>
    /// <returns>Whether a row was made.</returns>
    bool MaterializeBeyond(NodeHandle row, NodeHandle next, bool backward);
}
