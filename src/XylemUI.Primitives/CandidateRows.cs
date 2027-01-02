using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// The rows of a list that keeps the focus in a field (design §13.1, "The candidate list"): as many rows as the list shows, used again
/// for other candidates as the list is filtered or scrolled, between two spacers that stand for the candidates above and below them,
/// in a box that scrolls. It holds the selected index, which stops at the ends or, in a list that selects no first candidate, goes
/// back to none past them, and gives the selected row to the field as its active descendant. The candidate list and the command
/// palette share it; a filter, a move, and a scroll allocate nothing once the rows are made.
/// </summary>
/// <param name="tree">The tree.</param>
/// <param name="maxHeight">The most height of the list, past which it scrolls.</param>
/// <param name="isOpen">Whether the list is open: a list that is closing shows what it showed.</param>
/// <param name="make">Makes the look of the next row, given the index it shows first, in a scope of the row's own.</param>
/// <param name="bind">Gives the row of a slot the candidate at an index, and whether it is the selected one.</param>
/// <param name="choose">What a press on the row of an index runs.</param>
/// <param name="infoOf">Gets what the row of an index is to assistive technology, selected or not: the same object while nothing
/// changed.</param>
internal sealed class CandidateRows(
    UiTree tree,
    float maxHeight,
    Func<bool> isOpen,
    Func<int, Element> make,
    Action<int, int, bool> bind,
    Action<int> choose,
    Func<int, bool, AccessibilityInfo> infoOf
)
{
    // The rows made when the list opens, before the height of a row is known.
    private const int FirstRows = 8;

    private readonly List<NodeHandle> _rows = [];
    private readonly List<AccessibilityInfo?> _infos = [];
    private readonly Signal<Element> _active = Signal.Create(default(Element));

    // The spacers above and below the rows, the node that holds the rows, and the scope the rows are made in.
    private NodeHandle _above;
    private NodeHandle _below;
    private NodeHandle _holder;
    private ScrollState _scroll = null!;
    private ScopeHandle _part;

    // The height of a row, from the first row's layout; 0 before it is known. The first index the rows show.
    private float _rowHeight;
    private int _first;

    // Laid, as one delegate for the effect that runs it at each scroll: a method group would make a delegate at each run.
    private Action? _laid;

    /// <summary>
    /// Gets the box that scrolls: the list box to assistive technology.
    /// </summary>
    public NodeHandle List { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a new number of candidates selects the first (design §13.1, "The selected candidate");
    /// <see langword="true"/> by default. With <see langword="false"/>, no candidate is selected until an arrow key moves, and Up on
    /// the first and Down on the last go back to none.
    /// </summary>
    public bool SelectsFirst { get; init; } = true;

    /// <summary>
    /// Gets the number of candidates.
    /// </summary>
    public int Count { get; private set; }

    /// <summary>
    /// Gets the index of the selected candidate; -1 while there is none.
    /// </summary>
    public int Selected { get; private set; } = -1;

    /// <summary>
    /// Gets the row of the selected candidate, while the list shows it: the field's active descendant.
    /// </summary>
    public IReadOnlySignal<Element> Active => _active;

    /// <summary>
    /// Gets a value indicating whether the list shows; <see cref="Show"/> sets it.
    /// </summary>
    public bool Shown { get; private set; }

    /// <summary>
    /// Makes the list, with no row yet, in the current scope, which owns the rows made later.
    /// </summary>
    /// <param name="minWidth">The least width of the list.</param>
    /// <param name="bars">The list's scroll bars; <see langword="null"/> for the defaults.</param>
    /// <returns>The box that scrolls.</returns>
    public Element Make(Length minWidth, ScrollBarOptions? bars)
    {
        _rows.Clear();
        _infos.Clear();
        _rowHeight = 0;
        _first = 0;
        _part = Scope.Current;
        _scroll = new ScrollState();

        Element above = Box();
        Element below = Box();
        Element holder = Column();
        _above = above.Node;
        _below = below.Node;
        _holder = holder.Node;
        Element list = Box(Column(above, holder, below))
            .Overflow(XylemUI.Overflow.Visible, XylemUI.Overflow.Scroll)
            .ScrollState(_scroll)
            .ScrollBars(bars);
        List = list.Node;
        tree.SetPartAccessibility(List, Roles.ListBox);
        tree.SetStyle(List, tree.WrittenStyleOf(List) with { MinWidth = minWidth, MaxHeight = Length.Px(maxHeight) });
        return list;
    }

    /// <summary>
    /// Follows the layout and the scroll position from now on, in the current scope: after a layout the height of a row is known, and
    /// a scroll shows other candidates in the same rows.
    /// </summary>
    public void Follow()
    {
        Action laid = _laid ??= Laid;
        _ = Effect.Create(() =>
        {
            _ = _scroll.Offset.Get();
            _ = _scroll.Viewport.Get();
            Primitive.Untracked(laid);
        });
    }

    /// <summary>
    /// Takes a new number of candidates, selects the first or, with <see cref="SelectsFirst"/> off, none, and scrolls to the top.
    /// </summary>
    /// <param name="count">The number of candidates.</param>
    public void Take(int count)
    {
        Count = count;
        Selected = SelectsFirst && count > 0 ? 0 : -1;
        if (_scroll.OffsetValue != Vector2.Zero)
        {
            _scroll.ScrollTo(Vector2.Zero);
        }

        Grow();
        Rebind();
    }

    /// <summary>
    /// Shows the selected row as the field's active descendant, or none.
    /// </summary>
    /// <param name="shown">Whether the list shows.</param>
    public void Show(bool shown)
    {
        Shown = shown;
        Activate();
    }

    /// <summary>
    /// Moves the selection, stopping at the ends; with <see cref="SelectsFirst"/> off, Up and Down from none select the last and the
    /// first, and past an end go back to none (design §13.1, "The selected candidate", "先頭を選ばない一覧").
    /// </summary>
    /// <param name="step">The step.</param>
    /// <returns>Whether the step is a move of the selection.</returns>
    public bool Move(MenuStep step)
    {
        switch (step)
        {
            case MenuStep.SelectPrevious:
                Select(
                    SelectsFirst ? Math.Max(0, Selected - 1)
                    : Selected < 0 ? Count - 1
                    : Selected - 1
                );
                return true;
            case MenuStep.SelectNext:
                Select(
                    SelectsFirst ? Math.Min(Count - 1, Selected + 1)
                    : Selected == Count - 1 ? -1
                    : Selected + 1
                );
                return true;
            case MenuStep.SelectFirst:
                Select(0);
                return true;
            case MenuStep.SelectLast:
                Select(Count - 1);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Moves the selection by as many candidates as the list's viewport shows, stopping at the ends and never going back to none: from
    /// none, PageUp selects the first and PageDown the candidate a page on from before the first.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <returns>Whether the step is a page up or down.</returns>
    public bool Page(SelectStep step)
    {
        if (step is not (SelectStep.PageUp or SelectStep.PageDown))
        {
            return false;
        }

        int page = _rowHeight > 0 ? Math.Max(1, (int)(_scroll.ViewportValue.Height / _rowHeight)) : 1;
        Select(Math.Clamp(Selected + (step == SelectStep.PageDown ? page : -page), 0, Count - 1));
        return true;
    }

    /// <summary>
    /// Gives the rows the candidates from the first one the scroll position shows, hides the rows past the last candidate, marks the
    /// selected row, and sizes the spacers for the candidates above and below the rows.
    /// </summary>
    public void Rebind()
    {
        if (!tree.Nodes.IsAlive(_holder))
        {
            return;
        }

        // The list holds the number of the candidates the filter keeps, not of the rows made (design §4.4.1, "The count on the
        // container").
        tree.SetAccessibilityPlace(List, place: 0, Count);
        float height = _rowHeight;
        int rows = _rows.Count;
        int first = height > 0 ? Math.Clamp((int)(_scroll.OffsetValue.Y / height), 0, Math.Max(0, Count - rows)) : 0;
        _first = first;
        for (int slot = 0; slot < rows; slot++)
        {
            NodeHandle row = _rows[slot];
            int index = first + slot;
            bool used = index < Count;
            bool selected = used && index == Selected;
            if (used)
            {
                bind(slot, index, selected);
                tree.SetAccessibilityPlace(row, index + 1, count: 0);
            }

            LayoutStyle style = tree.WrittenStyleOf(row);
            if (style.Hidden == used)
            {
                tree.SetStyle(row, style with { Hidden = !used });
            }

            if (((tree.Nodes.GetRef(row).Pseudo & PseudoState.Selected) != 0) != selected)
            {
                tree.SetPseudoState(row, PseudoState.Selected, selected);
            }

            AccessibilityInfo info = used ? infoOf(index, selected) : Roles.ListBoxItem;
            if (!ReferenceEquals(_infos[slot], info))
            {
                _infos[slot] = info;
                tree.SetPartAccessibility(row, info);
            }
        }

        int shownRows = Math.Min(rows, Math.Max(0, Count - first));
        Spacer(_above, first * height);
        Spacer(_below, Math.Max(0, Count - first - shownRows) * height);
        Activate();
    }

    // After a layout or a scroll: the height of a row from the first row, the rows the most height needs, and the candidates the rows
    // show from the scroll position.
    private void Laid()
    {
        if (!isOpen())
        {
            return;
        }

        if (_rowHeight == 0 && _rows.Count > 0 && tree.Nodes.IsAlive(_rows[0]))
        {
            _rowHeight = tree.Nodes.GetRef(_rows[0]).Layout.Rect.Height;
            Grow();
        }

        Rebind();
    }

    // Makes rows until there are as many as the most height shows and one more, or as many as the candidates, if fewer; the rows are
    // kept until the list closes. Before the height of a row is known, the first few.
    private void Grow()
    {
        int needed = _rowHeight > 0 ? (int)MathF.Ceiling(maxHeight / _rowHeight) + 1 : FirstRows;
        needed = Math.Min(needed, Count);
        if (_rows.Count < needed && tree.Nodes.IsAlive(_holder))
        {
            AddRows(needed);
        }
    }

    // Makes rows up to a number in the list's part. Apart from Grow, whose test runs at each keystroke: a lambda that captures a local
    // makes its closure where the local's scope starts, so in Grow it would allocate at each call.
    private void AddRows(int needed)
    {
        UiWindow? previousWindow = UiWindow.Current;
        Computation? running = ReactiveRuntime.Current;
        UiWindow.Current = tree.WindowOfPart(_holder);
        ReactiveRuntime.Current = null;
        try
        {
            _ = Scope.Run(_part, () =>
            {
                while (_rows.Count < needed)
                {
                    AddRow();
                }
            });
        }
        finally
        {
            ReactiveRuntime.Current = running;
            UiWindow.Current = previousWindow;
        }
    }

    // A row, in a scope of its own: the look, a list box item, which chooses its candidate.
    private void AddRow()
    {
        int slot = _rows.Count;
        Element row = default;
        _ = Scope.Create(() => row = make(Math.Min(slot, Count - 1)), "Candidate row");
        _ = row.OnClick(() => choose(_first + slot));
        tree.SetPartAccessibility(row.Node, Roles.ListBoxItem);
        tree.AppendChild(_holder, row.Node);
        _rows.Add(row.Node);
        _infos.Add(Roles.ListBoxItem);
    }

    private void Spacer(NodeHandle node, float height)
    {
        LayoutStyle style = tree.WrittenStyleOf(node);
        Length length = Length.Px(height);
        if (style.Height != length)
        {
            tree.SetStyle(node, style with { Height = length, FlexShrink = 0 });
        }
    }

    // The field's active descendant: the selected row while the list shows it, none otherwise (design §4.4.1, "Relations").
    private void Activate()
    {
        int slot = Selected - _first;
        Element active = Shown && slot >= 0 && slot < _rows.Count ? new Element(tree, _rows[slot]) : default;
        if (_active.Peek() != active)
        {
            _active.Set(active);
        }
    }

    // Selects a candidate and scrolls the least that shows its row; none scrolls to the top.
    private void Select(int index)
    {
        Selected = index;
        if (index < 0)
        {
            // Going back to none scrolls the list to its top, as WinUI's AutoSuggestBox does (AutoSuggestBox_Partial.cpp, lines 2311
            // to 2333), so that the next Down selects a first candidate in view (design §13.1, "選びが外れた時のスクロール", decided in
            // https://github.com/YUKIKEDA/XylemUI/pull/1995#issuecomment-8085998999).
            if (_scroll.OffsetValue != Vector2.Zero)
            {
                _scroll.ScrollTo(Vector2.Zero);
            }
        }
        else if (_rowHeight > 0)
        {
            float top = index * _rowHeight;
            float offset = _scroll.OffsetValue.Y;
            float viewport = _scroll.ViewportValue.Height;
            float next =
                top < offset ? top
                : top + _rowHeight > offset + viewport ? top + _rowHeight - viewport
                : offset;
            if (next != offset)
            {
                _scroll.ScrollTo(new Vector2(0, next));
            }
        }

        Rebind();
    }
}
