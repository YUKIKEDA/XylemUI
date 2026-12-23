using System.Numerics;
using XylemUI.RecordTextSwitches.Primitives;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// How a candidate list filters its candidates, writes the one chosen, opens, and is placed (design §13.1, "The candidate list").
/// </summary>
/// <typeparam name="T">The type of a candidate.</typeparam>
/// <param name="Editing">The <see cref="TextEditing"/> given to the field's <see cref="TextFieldOptions.Editing"/>: the list filters by
/// the text the field shows, the text being composed included, and opens when the user changes it.</param>
public sealed record CandidateListOptions<T>(TextEditing Editing)
{
    private readonly float _maxDropDownHeight = 200;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CandidateListOptions";
        }

        var text = RecordText.Begin("CandidateListOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets whether a candidate stays in the list for the text the field shows, the text being composed included;
    /// <see langword="null"/>, the default, keeps every candidate.
    /// </summary>
    public Func<string, T, bool>? Filter { get; init; }

    /// <summary>
    /// Gets whether the list is open, written both ways: the app opens it with <see langword="true"/>, and the list writes
    /// <see langword="false"/> when it closes; <see langword="null"/>, the default, keeps one in the list.
    /// </summary>
    public Signal<bool>? IsOpen { get; init; }

    /// <summary>
    /// Gets the range of the field's text the list is placed against (<see cref="PopupOptions.AnchorRange"/>);
    /// <see langword="null"/>, the default, places it against the field's box.
    /// </summary>
    public IReadOnlySignal<TextSelection?>? AnchorRange { get; init; }

    /// <summary>
    /// Gets the text a chosen candidate puts in the field: the list then replaces the field's text with it, with the caret at its
    /// end, before it calls <c>onChoose</c>; <see langword="null"/>, the default, leaves the field's text to <c>onChoose</c>.
    /// </summary>
    public Func<T, string>? TextOf { get; init; }

    /// <summary>
    /// Gets where the list is placed against the field or its range; <see cref="PopupPlacement.Below"/> by default, which goes above
    /// when it does not fit below.
    /// </summary>
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;

    /// <summary>
    /// Gets the most height of the list, in logical pixels, past which it scrolls; 200 by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The height is not positive, or is not a number.</exception>
    public float MaxDropDownHeight
    {
        get => _maxDropDownHeight;
        init => (_maxDropDownHeight, HasMaxDropDownHeight) = (Positive(value), true);
    }

    // The most height, when it is a positive, finite number.
    private static float Positive(float value) =>
        value > 0 && !float.IsPositiveInfinity(value)
            ? value
            : throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "The most height of a candidate list is a positive, finite number of pixels."
            );

    /// <summary>
    /// Gets the look of the list: given the list, it returns a node that holds it, or the list itself with a look (a background, a
    /// border, a padding); <see langword="null"/>, the default, shows the list with no look.
    /// </summary>
    public Func<Element, Element>? Panel { get; init; }

    /// <summary>
    /// Gets when the scroll bars of the list show, how thick they are, and what draws them (design §13.1, "The parts that take scroll
    /// bars"); <see langword="null"/> for the defaults, which follow the OS and draw nothing. The list puts them over its rows with
    /// <see cref="Primitive.ScrollBars"/>; a theme passes its own, such as Fluent's.
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }

    /// <summary>
    /// Gets the text the filter receives in place of the text the field shows: a <c>@</c> field's word at the caret (design §13.1,
    /// "文字の入力の組", "語の見つけ方"); <see langword="null"/> for the text the field shows. It is read only while there is a filter.
    /// </summary>
    internal Func<string>? Query { get; init; }

    /// <summary>
    /// Gets whether a user's edit opens the list: when it returns <see langword="false"/>, the edit closes an open list instead (design
    /// §13.1, "キャレットが語の外へ出た時"); <see langword="null"/> opens the list at every user's edit.
    /// </summary>
    internal Func<bool>? Opens { get; init; }

    /// <summary>
    /// Gets a value indicating whether the app gave <see cref="MaxDropDownHeight"/>: a theme gives its own height to a list that has
    /// none (design §13.1, "文字の入力の組", "テーマ", question 60).
    /// </summary>
    internal bool HasMaxDropDownHeight { get; private init; }
}

/// <summary>
/// The actions of a candidate list (design §7.3, "The keys of the second kind"; §7, "The default keys and actions"). The field the
/// list is attached to handles them while the list shows candidates.
/// </summary>
public static class CandidatesActions
{
    /// <summary>
    /// Closes the candidate list the focused field shows; the default of Esc while it shows candidates.
    /// </summary>
    [Action("candidates::Close")]
    public sealed class Close : IAction
    {
        /// <inheritdoc/>
        static void IAction.RegisterGroup() => PrimitiveGroups.Candidates();
    }
}

/// <content>
/// The candidate list (design §13.1, "The candidate list").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Attaches a candidate list to a text field (design §13.1, "The candidate list"): a list with no look of its own, in a popup of
    /// <see cref="PopupShowMode.Attached"/>, that leaves the focus and the input method in the field. It opens when the user changes
    /// the text the field shows while the field has the focus, the text being composed included, and filters the candidates by that
    /// text as it changes. The first candidate is selected; Up, Down, Ctrl+Home, Ctrl+End, PageUp, and PageDown move the selection,
    /// stopping at the ends; Enter or a press on a row chooses, and Esc closes. While no candidate is left, the list hides and the
    /// keys go to the field. The field is expanded to assistive technology while the list shows, controls the list, and has the
    /// selected candidate as its active descendant.
    /// </summary>
    /// <typeparam name="T">The type of a candidate.</typeparam>
    /// <param name="field">The field, which has the <see cref="TextEditing"/> of <paramref name="options"/>.</param>
    /// <param name="items">The candidates. A new list makes the list's array of indices again; a keystroke does not.</param>
    /// <param name="item">Makes the look of a row from the signal of its candidate: the list keeps as many rows as it shows, and gives a
    /// row another candidate as the filter or the scroll changes, without making the row again. The selected row has the pseudo-state
    /// that <see cref="ElementExtensions.Selected"/> shows.</param>
    /// <param name="onChoose">What runs with the candidate chosen, after the list closed.</param>
    /// <param name="options">The field's text, the filter, and how the list opens and is placed.</param>
    /// <returns>The field, for the next call of the chain.</returns>
    /// <exception cref="ArgumentNullException">An argument, or <see cref="CandidateListOptions{T}.Editing"/>, is
    /// <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element CandidateList<T>(
        this Element field,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        Action<T> onChoose,
        CandidateListOptions<T> options
    )
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(onChoose);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Editing, nameof(options));
        RequireScope(nameof(CandidateList));

        // A field with frames before or after its text (TextFieldOptions.Leading, Trailing) is given as the row that holds them: the
        // list is placed against the row and as wide as it, and the keys and the accessibility go to the edit in it.
        UiTree tree = field.TreeOrThrow();
        NodeHandle edit = tree.Nodes.IsAlive(options.Editing.Field) ? options.Editing.Field : field.Node;
        new CandidateListState<T>(tree, field.Node, edit, items, item, onChoose, options).Build();
        return field;
    }

    // One candidate list: its popup, the indices of the candidates the filter keeps, the selected one, and the rows it shows.
    private sealed class CandidateListState<T>(
        UiTree tree,
        NodeHandle anchor,
        NodeHandle field,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        Action<T> onChoose,
        CandidateListOptions<T> options
    )
    {
        // The name the field's context has while the list shows candidates (design §7.3, "The keys of the second kind").
        private const string Flag = PrimitiveKeyBindings.CandidatesContext;

        // The rows made when the list opens, before the height of a row is known.
        private const int FirstRows = 8;

        private readonly Signal<bool> _open = options.IsOpen ?? Signal.Create(false);
        private readonly Signal<Element> _active = Signal.Create(default(Element));
        private readonly List<NodeHandle> _rows = [];
        private readonly List<Signal<T>> _rowItems = [];
        private PopupBlock _block = null!;
        private KeyContext? _plain;
        private KeyContext _flagged = null!;

        // The candidates, and the indices of those the filter keeps, in their order; the array grows when a new list is longer.
        private IReadOnlyList<T> _source = [];
        private int[] _indices = [];
        private int _count;
        private int _selected = -1;

        // The open list's nodes: the box that scrolls, the spacers above and below the rows, the node that holds the rows, and the
        // content the popup shows (the app's panel around the list); and the scope the rows are made in.
        private NodeHandle _list;
        private NodeHandle _above;
        private NodeHandle _below;
        private NodeHandle _holder;
        private NodeHandle _content;
        private ScrollState _scroll = null!;
        private ScopeHandle _part;

        // The height of a row, from the first row's layout; 0 before it is known. The first candidate the rows show.
        private float _rowHeight;
        private int _first;
        private bool _shown;

        // The list was opened with every candidate, and shows them all until the user's next edit (design §13.1, "文字の入力の組",
        // "打てる ComboBox"; Flutter's dropdown_menu.dart, lines 1098 to 1112).
        private bool _all;

        // Laid, as one delegate for the effect that runs it at each scroll: a method group would make a delegate at each run.
        private Action? _laid;

        private bool IsOpen => _block.Popup is { Closing: false };

        public void Build()
        {
            KeyContext? plain = tree.Nodes.GetRef(field).Input?.PartKeyContext;
            _plain = plain;
            _flagged = plain?.WithName(Flag) ?? KeyContext.Parse(Flag);
            _block = PopupBlock.Create(
                tree,
                field,
                _open,
                List,
                new PopupOptions
                {
                    ShowMode = PopupShowMode.Attached,
                    Placement = options.Placement,
                    AnchorRange = options.AnchorRange,
                    PlacementTarget = anchor == field ? default : anchor,
                },
                Opened
            );
            _block.Closed = Closed;

            TextEditing editing = options.Editing;
            editing.UserEdited = UserEdited;
            Action openAll = OpenAll;
            editing.OpenAll = openAll;
            Scope.OnCleanup(() =>
            {
                if (editing.UserEdited == UserEdited)
                {
                    editing.UserEdited = null;
                }

                if (editing.OpenAll == openAll)
                {
                    editing.OpenAll = null;
                }
            });

            // A new list of candidates makes the array of indices again (a longer one), and filters again while the list is open.
            _ = Effect.Create(() =>
            {
                IReadOnlyList<T> source = items.Get();
                _source = source;
                if (_indices.Length < source.Count)
                {
                    _indices = new int[source.Count];
                }

                if (IsOpen)
                {
                    Refilter();
                }
            });

            // The text the field shows filters again while the list is open.
            _ = Effect.Create(() =>
            {
                _ = editing.Value.Get();
                if (IsOpen)
                {
                    Refilter();
                }
            });

            // A list that closes, by itself or by the app, gives the keys back to the field.
            _ = Effect.Create(() =>
            {
                if (!_open.Get())
                {
                    Show(false);
                }
            });

            // A field with a list is a combo box the user types in (design §13.1, "文字の入力の組", "候補の一覧を付けた欄の役"): its text
            // stays its value, and its name, placeholder, and states stay its own.
            AccessibilityInfo own = tree.PartAccessibilityOf(field) ?? Roles.Edit;
            tree.SetPartAccessibility(field, own with { Role = SemanticsRole.ComboBox, PartStates = own.PartStates | AccessibilityStates.Editable });

            _ = new Element(tree, field)
                .OnActionsOf<MenuAction>(MenuAct, _ => _shown)
                .OnActionsOf<SelectAction>(SelectAct, _ => _shown)
                .OnAction<CandidatesActions.Close>(CloseAct)
                .ActiveDescendant(_active);
        }

        // The user changed the text the field shows: the list opens, while the field has the focus (design §13.1, "When it opens").
        private void UserEdited()
        {
            // A part that opens the list only for some edits (a @ field's word) closes it for the others.
            if (options.Opens is { } opens && !opens())
            {
                if (IsOpen)
                {
                    _block.Dismiss();
                }

                return;
            }

            // The edit ends a list of every candidate: the filter comes back, whether the list filtered for the edit already or not.
            if (_all)
            {
                _all = false;
                if (IsOpen)
                {
                    Refilter();
                }
            }

            if (!IsOpen && tree.Focus.Focused == field)
            {
                _open.Set(true);
            }
        }

        // The popup's content: the rows between two spacers that stand for the candidates above and below them, in a box that scrolls
        // past the most height, at least as wide as the field, in the app's panel.
        private Element List()
        {
            _rows.Clear();
            _rowItems.Clear();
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
                .ScrollBars(options.ScrollBars);
            _list = list.Node;
            tree.SetPartAccessibility(_list, Roles.ListBox);
            tree.SetStyle(
                _list,
                tree.Nodes.GetRef(_list).Layout.Style with
                {
                    MinWidth = Length.Px(tree.Nodes.GetRef(anchor).Layout.Rect.Width),
                    MaxHeight = Length.Px(options.MaxDropDownHeight),
                }
            );

            Element content = options.Panel?.Invoke(list) ?? list;
            _content = content.Node;
            Refilter(show: false);

            // After a layout: the height of a row is known, and a scroll shows other candidates in the same rows.
            Action laid = _laid ??= Laid;
            _ = Effect.Create(() =>
            {
                _ = _scroll.Offset.Get();
                _ = _scroll.Viewport.Get();
                Untracked(laid);
            });
            return content;
        }

        // Opens the list with every candidate, or shows them all in the list that is open.
        private void OpenAll()
        {
            _all = true;
            if (IsOpen)
            {
                Refilter();
            }
            else
            {
                _open.Set(true);
            }
        }

        // The popup opened: the field controls the list, and shows that it is open while the list shows candidates.
        private void Opened(NodeHandle root)
        {
            tree.AddAccessibilityRelation(field, AccessibilityRelation.Controls, _list);
            Show(_count > 0);
        }

        private void Closed()
        {
            _all = false;
            tree.RemoveAccessibilityRelation(field, AccessibilityRelation.Controls, _list);
        }

        // Keeps the candidates the filter keeps for the text the field shows, selects the first, and scrolls to it (design §13.1, "The
        // selected candidate"). It allocates nothing but what the filter does.
        private void Refilter(bool show = true)
        {
            Func<string, T, bool>? filter = _all ? null : options.Filter;
            string text = filter is not null && options.Query is { } query ? query() : options.Editing.Current.Text;
            IReadOnlyList<T> source = _source;
            int count = 0;
            for (int i = 0; i < source.Count; i++)
            {
                if (filter is null || filter(text, source[i]))
                {
                    _indices[count++] = i;
                }
            }

            _count = count;
            _selected = count > 0 ? 0 : -1;
            if (_scroll.OffsetValue != Vector2.Zero)
            {
                _scroll.ScrollTo(Vector2.Zero);
            }

            Grow();
            Rebind();
            if (show)
            {
                Show(_count > 0);
            }
        }

        // Shows or hides the list's content while the popup stays open (design §13.1, "With no candidate"): the field's Expanded, its
        // flag, and its active descendant follow.
        private void Show(bool shown)
        {
            shown &= IsOpen;
            _shown = shown;
            if (IsOpen && tree.Nodes.IsAlive(_content))
            {
                LayoutStyle style = tree.Nodes.GetRef(_content).Layout.Style;
                if (style.Hidden == shown)
                {
                    tree.SetStyle(_content, style with { Hidden = !shown });
                }
            }

            if (tree.Nodes.IsAlive(field))
            {
                tree.SetPseudoState(field, PseudoState.Open, shown);
                tree.SetPartKeyContext(field, shown ? _flagged : _plain);
            }

            Activate();
        }

        // After a layout or a scroll: the height of a row from the first row, the rows the most height needs, and the candidates the
        // rows show from the scroll position.
        private void Laid()
        {
            if (!IsOpen)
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

        // Makes rows until there are as many as the most height shows and one more, or as many as the candidates kept, if fewer; the
        // rows are kept until the list closes. Before the height of a row is known, the first few.
        private void Grow()
        {
            int needed = _rowHeight > 0 ? (int)MathF.Ceiling(options.MaxDropDownHeight / _rowHeight) + 1 : FirstRows;
            needed = Math.Min(needed, _count);
            if (_rows.Count < needed && tree.Nodes.IsAlive(_holder))
            {
                AddRows(needed);
            }
        }

        // Makes rows up to a number in the list's part. Apart from Grow, whose test runs at each keystroke: a lambda that captures a
        // local makes its closure where the local's scope starts, so in Grow it would allocate at each call.
        private void AddRows(int needed)
        {
            UiTree? previousTree = UiTree.Current;
            Computation? running = ReactiveRuntime.Current;
            UiTree.Current = tree;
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
                UiTree.Current = previousTree;
            }
        }

        // A row, in a scope of its own: the app's look from its candidate's signal, a list box item, which chooses its candidate.
        private void AddRow()
        {
            int slot = _rows.Count;
            Signal<T> candidate = Signal.Create(_source[_indices[Math.Min(slot, _count - 1)]]);
            Element row = default;
            _ = Scope.Create(() => row = item(candidate), "Candidate row");
            _ = row.OnClick(() => Choose(_first + slot));
            tree.SetPartAccessibility(row.Node, Roles.ListBoxItem);
            tree.AppendChild(_holder, row.Node);
            _rows.Add(row.Node);
            _rowItems.Add(candidate);
        }

        // Gives the rows the candidates from the first one the scroll position shows, hides the rows past the last candidate, marks
        // the selected row, and sizes the spacers for the candidates above and below the rows.
        private void Rebind()
        {
            if (!tree.Nodes.IsAlive(_holder))
            {
                return;
            }

            // The list holds the number of the candidates the filter keeps, not of the rows made (design §4.4.1, "The count on the
            // container").
            tree.SetAccessibilityPlace(_list, place: 0, _count);
            float height = _rowHeight;
            int rows = _rows.Count;
            int first = height > 0 ? Math.Clamp((int)(_scroll.OffsetValue.Y / height), 0, Math.Max(0, _count - rows)) : 0;
            _first = first;
            for (int slot = 0; slot < rows; slot++)
            {
                NodeHandle row = _rows[slot];
                int index = first + slot;
                bool used = index < _count;
                if (used)
                {
                    _rowItems[slot].Set(_source[_indices[index]]);
                    tree.SetAccessibilityPlace(row, index + 1, count: 0);
                }

                LayoutStyle style = tree.Nodes.GetRef(row).Layout.Style;
                if (style.Hidden == used)
                {
                    tree.SetStyle(row, style with { Hidden = !used });
                }

                bool selected = used && index == _selected;
                if (((tree.Nodes.GetRef(row).Pseudo & PseudoState.Selected) != 0) != selected)
                {
                    tree.SetPseudoState(row, PseudoState.Selected, selected);
                    tree.SetPartAccessibility(row, selected ? Roles.SelectedListBoxItem : Roles.ListBoxItem);
                }
            }

            int shownRows = Math.Min(rows, Math.Max(0, _count - first));
            Spacer(_above, first * height);
            Spacer(_below, Math.Max(0, _count - first - shownRows) * height);
            Activate();
        }

        private void Spacer(NodeHandle node, float height)
        {
            LayoutStyle style = tree.Nodes.GetRef(node).Layout.Style;
            Length length = Length.Px(height);
            if (style.Height != length)
            {
                tree.SetStyle(node, style with { Height = length, FlexShrink = 0 });
            }
        }

        // The field's active descendant: the selected row while the list shows it, none otherwise (design §4.4.1, "Relations").
        private void Activate()
        {
            int slot = _selected - _first;
            Element active = _shown && slot >= 0 && slot < _rows.Count ? new Element(tree, _rows[slot]) : default;
            if (_active.Peek() != active)
            {
                _active.Set(active);
            }
        }

        // The moves of the selection and the choice, a menu's actions on the field while the list shows candidates: the moves stop
        // at the ends.
        private void MenuAct(in ActionEvent<MenuAction> e)
        {
            if (!_shown)
            {
                e.Propagate();
                return;
            }

            switch (e.Action.Step)
            {
                case MenuStep.SelectPrevious:
                    Select(Math.Max(0, _selected - 1));
                    break;
                case MenuStep.SelectNext:
                    Select(Math.Min(_count - 1, _selected + 1));
                    break;
                case MenuStep.SelectFirst:
                    Select(0);
                    break;
                case MenuStep.SelectLast:
                    Select(_count - 1);
                    break;
                case MenuStep.Confirm when _selected >= 0:
                    Choose(_selected);
                    break;
                default:
                    e.Propagate();
                    break;
            }
        }

        // A page of candidates up or down: as many as the list's viewport shows, stopping at the ends.
        private void SelectAct(in ActionEvent<SelectAction> e)
        {
            if (!_shown || e.Action.Step is not (SelectStep.PageUp or SelectStep.PageDown))
            {
                e.Propagate();
                return;
            }

            int page = _rowHeight > 0 ? Math.Max(1, (int)(_scroll.ViewportValue.Height / _rowHeight)) : 1;
            int step = e.Action.Step == SelectStep.PageDown ? page : -page;
            Select(Math.Clamp(_selected + step, 0, _count - 1));
        }

        private void CloseAct(in ActionEvent<CandidatesActions.Close> e)
        {
            if (!_shown)
            {
                e.Propagate();
                return;
            }

            _block.Dismiss();
        }

        // Selects a candidate and scrolls the least that shows its row.
        private void Select(int index)
        {
            _selected = index;
            if (_rowHeight > 0)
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

        // The list closes, the field's text takes the candidate's when TextOf is given, and the app hears of the choice.
        private void Choose(int index)
        {
            if (index < 0 || index >= _count)
            {
                return;
            }

            T chosen = _source[_indices[index]];
            _block.Dismiss();
            if (options.TextOf is { } textOf)
            {
                options.Editing.Text?.Set(textOf(chosen));
            }

            onChoose(chosen);

            // A search field sends the text the choice left (design §13.1, "文字の入力の組", "候補を選んだ時").
            options.Editing.Chosen?.Invoke();
        }
    }

    // Runs a body with no computation reading it, so that the signals it reads are no dependency.
    private static void Untracked(Action body)
    {
        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        try
        {
            body();
        }
        finally
        {
            ReactiveRuntime.Current = running;
        }
    }
}
