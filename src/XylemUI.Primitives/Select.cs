using System.Text;
using XylemUI.RecordTextSwitches.Primitives;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// Which options of a select can be chosen, how they are found by typing, and how high its list is (design §13.1, "Select").
/// </summary>
/// <typeparam name="T">The type of an option.</typeparam>
public sealed record SelectOptions<T>
{
    private readonly float _maxDropDownHeight = 200;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "SelectOptions";
        }

        var text = RecordText.Begin("SelectOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets whether an option can be chosen; <see langword="null"/>, the default, lets every option be chosen. The keys pass over
    /// the options that cannot.
    /// </summary>
    public Func<T, bool>? Enabled { get; init; }

    /// <summary>
    /// Gets the text an option is found by when the user types its first letters; <see langword="null"/>, the default, finds none.
    /// </summary>
    public Func<T, string>? TextOf { get; init; }

    /// <summary>
    /// Gets the most height of the open list, in logical pixels, past which it scrolls; 200 by default.
    /// </summary>
    public float MaxDropDownHeight
    {
        get => _maxDropDownHeight;
        init => (_maxDropDownHeight, HasMaxDropDownHeight) = (value, true);
    }

    /// <summary>
    /// Gets the text the box shows, at half the opacity, in place of the value's look while the value is <see langword="null"/> and
    /// <see langword="null"/> is none of the options; <see langword="null"/>, the default, for none.
    /// </summary>
    public string? Placeholder { get; init; }

    /// <summary>
    /// Gets the look of the open list: given the list, it returns a node that holds it, or the list itself with a look (a background,
    /// a border, a padding); <see langword="null"/>, the default, shows the list with no look.
    /// </summary>
    public Func<Element, Element>? Panel { get; init; }

    /// <summary>
    /// Gets how the list comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }

    /// <summary>
    /// Gets when the scroll bars of the open list show, how thick they are, and what draws them (design §13.1, "The parts that take
    /// scroll bars"); <see langword="null"/> for the defaults, which follow the OS and draw nothing. The select puts them over the
    /// list with <see cref="Primitive.ScrollBars"/>; a theme passes its own, such as Fluent's.
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }

    /// <summary>
    /// Gets a value indicating whether the app gave <see cref="MaxDropDownHeight"/>: a theme gives its own height to a list that has
    /// none.
    /// </summary>
    internal bool HasMaxDropDownHeight { get; private init; }

    /// <summary>
    /// Gets where the list opens against the box: below it, which a theme moves off the box.
    /// </summary>
    internal PopupPlacement Placement { get; init; } = PopupPlacement.Below;

    /// <summary>
    /// Gets what a theme runs to give the box its look; <see langword="null"/> for none.
    /// </summary>
    internal SelectDress? Dress { get; init; }

    /// <summary>
    /// Gets what makes the part of the box after the value, a theme's chevron; read only with <see cref="Dress"/>, and
    /// <see langword="null"/> without one.
    /// </summary>
    internal Func<Element>? Trailing { get; init; }

    /// <summary>
    /// Gets what a theme runs to make each row of the list; <see langword="null"/> for the option's look itself.
    /// </summary>
    internal SelectRowDress? Row { get; init; }

    /// <summary>
    /// Gets a value indicating whether the list makes only the rows in and around its viewport: for a list of hundreds of options,
    /// each costly to make (a font picker's). Such a list is as wide as the box, since the rows not made have no known width.
    /// </summary>
    internal bool IsVirtual { get; init; }

    /// <summary>
    /// Gets what tells whether an option is the value; <see langword="null"/> for the type's own equality.
    /// </summary>
    internal IEqualityComparer<T>? Comparer { get; init; }

    /// <summary>
    /// Gets what makes the look of the value in the box; <see langword="null"/> for the look of its option.
    /// </summary>
    internal Func<T, Element>? BoxItem { get; init; }

    /// <summary>
    /// Gets a value indicating whether an open virtual list takes the options' changes at once, keeping its scroll position and the
    /// focus on the same option, rather than keeping the options it opened with until it closes: the font picker's, whose families
    /// change when the OS's fonts do (design §4.5, "OS のフォントの変化").
    /// </summary>
    internal bool FollowsOptionsWhileOpen { get; init; }
}

/// <content>
/// The select (design §13.1, "Select").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a select (design §13.1, "Select", Avalonia's <c>ComboBox</c>): a box that takes the focus and shows the value made by
    /// <paramref name="item"/>, and opens a list of the options below it. While it is closed, Up and Down change the value to the
    /// option after or before, stopping at the ends; Alt+Up, Alt+Down, and F4 open and close it; Enter and Space open it. While it
    /// is open, the focus is on the value's option; Up, Down, Home, End, PageUp, and PageDown move it, stopping at the ends; Enter,
    /// Space, or a press choose the option focused, close the list, and give the focus back to the box; Esc and a press outside close
    /// it with the value kept, and Tab closes it and goes on. Typing an option's first letters finds it, when
    /// <see cref="SelectOptions{T}.TextOf"/> is given. The select has no look of its own.
    /// </summary>
    /// <typeparam name="T">The type of an option.</typeparam>
    /// <param name="value">The value chosen, written both ways.</param>
    /// <param name="options">The options, in the order of the list.</param>
    /// <param name="item">Makes the look of an option: in the box for the value, and each row of the list. A row takes the focus and
    /// is disabled when its option cannot be chosen, so that the look's <c>.Focused</c>, <c>.Hovered</c>, and <c>.Disabled</c> show
    /// there.</param>
    /// <param name="selectOptions">Which options can be chosen, how they are found by typing, and how high the list is; the defaults
    /// when <see langword="null"/>.</param>
    /// <returns>The box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Select<T>(Signal<T> value, IReadOnlyList<T> options, Func<T, Element> item, SelectOptions<T>? selectOptions = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(item);
        RequireScope(nameof(Select));
        return new SelectState<T>(value, Signal.Create(options), item, selectOptions ?? new SelectOptions<T>()).Build();
    }

    /// <summary>
    /// Makes a select whose options change while it is shown (design §13.1, "Select"), as
    /// <see cref="Select{T}(Signal{T}, IReadOnlyList{T}, Func{T, Element}, SelectOptions{T}?)"/> does otherwise. A change keeps the
    /// box, its value, and its focus: the closed box's keys and typing use the new options at once, and a list that is open keeps
    /// the options it opened with until it closes, so that its rows and the focus on them stay (WinUI's PagerControl changes its
    /// ComboBox's items in place, PagerControl.cpp lines 419 to 440).
    /// </summary>
    /// <typeparam name="T">The type of an option.</typeparam>
    /// <param name="value">The value chosen, written both ways.</param>
    /// <param name="options">The options, in the order of the list, as a signal.</param>
    /// <param name="item">Makes the look of an option, as the other overload's.</param>
    /// <param name="selectOptions">Which options can be chosen, how they are found by typing, and how high the list is; the defaults
    /// when <see langword="null"/>.</param>
    /// <returns>The box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Select<T>(
        Signal<T> value,
        IReadOnlySignal<IReadOnlyList<T>> options,
        Func<T, Element> item,
        SelectOptions<T>? selectOptions = null
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(item);
        RequireScope(nameof(Select));
        return new SelectState<T>(value, options, item, selectOptions ?? new SelectOptions<T>()).Build();
    }

    // The key of a null value in the box's one row, which takes the value as its key.
    private static readonly object NullValue = new();

    // One select: its box, its list's popup, and the rows of the list while it is open.
    private sealed class SelectState<T>(Signal<T> value, IReadOnlySignal<IReadOnlyList<T>> source, Func<T, Element> item, SelectOptions<T> settings)
    {
        private static readonly TimeSpan TypeAhead = TimeSpan.FromSeconds(1);

        private readonly Signal<bool> _open = Signal.Create(false);
        private readonly StringBuilder _typed = new();
        private UiTree _tree = null!;
        private NodeHandle _box;
        private PopupBlock _block = null!;
        private NodeHandle _list;
        private NodeHandle[] _rows = [];

        // The state of a virtual list, and the index of each row it has made; null in a list that makes every row (_rows).
        private VirtualListState? _virtual;
        private Dictionary<NodeHandle, int>? _madeAt;
        private long _typedAt;

        // The options the list opened with, which it keeps until it closes; or, with FollowsOptionsWhileOpen, the options now.
        private IReadOnlyList<T> _listed = [];

        // The keys of an open virtual list's rows: the index of each option, with the number of the options' changes since it
        // opened above it, so that a change makes every row again in place (FollowsOptionsWhileOpen).
        private Signal<IReadOnlyList<long>>? _keys;
        private long _taken;

        // The options now: those of the list while it is open, else the signal's.
        private IReadOnlyList<T> Options => _open.Peek() ? _listed : Untracked(source);

        public Element Build()
        {
            // The box's one row is keyed by the value: a new value makes the look again, and the same value keeps it.
            // While the placeholder shows, there is no row.
            IReadOnlySignal<IReadOnlyList<T>> shown = Computed.Create<IReadOnlyList<T>>(() => ShowsPlaceholder() ? [] : [value.Get()]);
            Func<T, Element> look = settings.BoxItem ?? item;
            Element box = Box().For(shown, v => (object?)v ?? NullValue, v => look(v.Get()));
            Element hint = default;
            if (settings.Placeholder is { } placeholder)
            {
                hint = Elements.Text(placeholder).Opacity(0.5f);
                Element shownHint = hint;
                _ = Effect.Create(() => _ = ThemeLayout.Show(shownHint, ShowsPlaceholder()));
                box = Column(box, hint);
            }

            if (settings.Dress is { } dress)
            {
                // The value's part takes the width the trailing part leaves.
                Element content = Row(box.FlexGrow(1).MinWidth(0)).FlexGrow(1).MinWidth(0);
                box = settings.Trailing is { } trailing ? Row(content, trailing()) : Row(content);
                dress(box, content, hint, _open);
            }

            _tree = box.Tree!;
            _box = box.Node;
            if (settings.FollowsOptionsWhileOpen && settings.IsVirtual)
            {
                _ = Effect.Create(() => TakeOptions(source.Get()));
            }

            // The list takes an outside press, as Avalonia's ComboBox does, so that a press on the box while the list is open closes
            // it and does not open it again.
            _block = PopupBlock.Create(
                _tree,
                _box,
                _open,
                List,
                new PopupOptions
                {
                    Placement = settings.Placement,
                    ConsumeOutsidePress = true,
                    Motion = settings.Motion,
                },
                _ => FocusOpened()
            );
            _tree.SetPartAccessibility(_box, Roles.ComboBox);
            FieldContext.AttachPart(box);
            return box.Focusable()
                .PartKeyContext(PrimitiveKeyBindings.SelectContext)
                .OnClick(Toggle)
                .OnActionsOf<SelectAction>(BoxAction)
                .OnTextInput(EventPhase.Bubble, Typed);
        }

        // Whether the box shows the placeholder: there is one, and the value is null and none of the options. A computation that reads
        // it follows the value, and the options while the value is null.
        private bool ShowsPlaceholder() => settings.Placeholder is not null && value.Get() is null && !HasNull(source.Get());

        private static bool HasNull(IReadOnlyList<T> options)
        {
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i] is null)
                {
                    return true;
                }
            }

            return false;
        }

        // The list: a row for each option, the option's own look, in a column that scrolls past the most height, at least as wide as
        // the box, in the app's panel.
        private Element List()
        {
            _listed = Untracked(source);
            Element list = (settings.IsVirtual ? VirtualRows() : AllRows()).ScrollBars(settings.ScrollBars);
            _list = list.Node;
            _tree.SetPartAccessibility(list.Node, Roles.ListBox);

            // A virtual list tells the places of its rows and their number itself.
            if (!settings.IsVirtual)
            {
                _tree.SetAccessibilityPlace(list.Node, place: 0, _listed.Count);
            }

            float width = _tree.Nodes.GetRef(_box).Layout.Rect.Width;
            LayoutStyle style = _tree.WrittenStyleOf(list.Node);
            _tree.SetStyle(
                list.Node,
                style with
                {
                    MinWidth = Length.Px(width),
                    MaxWidth = settings.IsVirtual ? Length.Px(width) : style.MaxWidth,
                    MaxHeight = Length.Px(settings.MaxDropDownHeight),
                }
            );
            _ = list.PartKeyContext(PrimitiveKeyBindings.SelectListContext)
                .OnActionsOf<MenuAction>(ListMenuAction)
                .OnActionsOf<SelectAction>(ListAction)
                .OnTextInput(EventPhase.Bubble, Typed);
            return settings.Panel?.Invoke(list) ?? list;
        }

        // A row for each option, in a column that scrolls.
        private Element AllRows()
        {
            _rows = new NodeHandle[_listed.Count];
            var rows = new Element[_listed.Count];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = MakeRow(i);
                _rows[i] = rows[i].Node;
                _tree.SetAccessibilityPlace(_rows[i], i + 1, count: 0);
            }

            return ScrollView(Column(rows));
        }

        // The rows in and around the viewport, by their indices, which stay while the list is open with its options.
        private Element VirtualRows()
        {
            var made = new Dictionary<NodeHandle, int>();
            (_madeAt, _virtual) = (made, new VirtualListState());
            _taken = 0;
            _keys = Signal.Create<IReadOnlyList<long>>(Keys());
            return Box()
                .Overflow(XylemUI.Overflow.Visible, XylemUI.Overflow.Scroll)
                .VirtualFor(
                    _keys,
                    static key => key,
                    key =>
                    {
                        int at = (int)(key.Get() & 0xFFFF_FFFF);
                        Element row = MakeRow(at);
                        NodeHandle node = row.Node;
                        made[node] = at;
                        Scope.OnCleanup(() => _ = made.Remove(node));
                        return row;
                    },
                    _virtual
                );
        }

        // The keys of the rows of _listed, with the number of changes taken above the index.
        private long[] Keys()
        {
            var keys = new long[_listed.Count];
            for (int i = 0; i < keys.Length; i++)
            {
                keys[i] = (_taken << 32) | (uint)i;
            }

            return keys;
        }

        // An open virtual list takes the options now: every row is made again in place, the list keeps its scroll position, and the
        // focus stays on the option it was on, or on the row at the same index when that option is gone (FollowsOptionsWhileOpen).
        private void TakeOptions(IReadOnlyList<T> options)
        {
            if (!_open.Peek() || _keys is not { } keys || _virtual is not { } rows || ReferenceEquals(options, _listed))
            {
                return;
            }

            int focused = FocusedRow();
            bool had = focused >= 0;
            T on = had ? _listed[focused] : default!;
            _listed = options;
            _taken++;
            keys.Set(Keys());
            if (had && options.Count > 0)
            {
                // After the list's own effect has taken the new keys: before it, the index finds a row of the old options, which the
                // update then drops with the focus.
                int at = IndexOf(on);
                int index = at >= 0 ? at : Math.Min(focused, options.Count - 1);
                ReactiveRuntime.WhenSettled(() =>
                {
                    if (_open.Peek() && ReferenceEquals(_virtual, rows) && index < _listed.Count)
                    {
                        _ = rows.FocusIndex(index);
                    }
                });
            }
        }

        // The row of an option: its look, which takes the focus and chooses the option at a press.
        private Element MakeRow(int index)
        {
            bool chosen = Same(_listed[index], value.Peek());
            bool enabled = Enabled(index);
            Element look = item(_listed[index]);
            Element row = (settings.Row?.Invoke(look, chosen, enabled) ?? look).Focusable().Disabled(!enabled);
            _tree.SetPartAccessibility(row.Node, chosen ? Roles.SelectedListBoxItem : Roles.ListBoxItem);
            return row.OnClick(() => Choose(index)).On(PointerEventKind.Enter, EventPhase.Bubble, RowEnter);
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

        private bool IsOpen => _block.Popup is { Closing: false };

        private void Toggle()
        {
            if (IsOpen)
            {
                _block.Dismiss();
            }
            else
            {
                Open();
            }
        }

        private void Open()
        {
            _listed = Untracked(source);
            _open.Set(true);
        }

        // The box's actions (Avalonia's ComboBox.cs lines 258 to 292). The list's actions go on to the box, so that Alt+Up,
        // Alt+Down, and F4 close the list from there too.
        private void BoxAction(in ActionEvent<SelectAction> e)
        {
            SelectStep step = e.Action.Step;
            if (step == SelectStep.Toggle)
            {
                Toggle();
                return;
            }

            // Enter, Space, and the arrows are the closed box's; in the open list they are the list's.
            if (IsOpen || e.TargetNode != _box || step is not (SelectStep.Open or SelectStep.Previous or SelectStep.Next))
            {
                e.Propagate();
                return;
            }

            if (step == SelectStep.Open)
            {
                Open();
                return;
            }

            // The arrows make the option before or after the value the value.
            bool down = step == SelectStep.Next;
            int at = IndexOf(value.Peek());
            int next = at < 0 ? (down ? Next(-1, 1) : Next(Options.Count, -1)) : Next(at, down ? 1 : -1);
            if (next >= 0)
            {
                value.Set(Options[next]);
            }
        }

        // The list's moves and its choice, from its focused row, which are a menu's actions: the moves stop at the ends.
        private void ListMenuAction(in ActionEvent<MenuAction> e)
        {
            int at = FocusedRow();
            switch (e.Action.Step)
            {
                case MenuStep.SelectPrevious:
                    FocusRow(Next(at, -1));
                    break;
                case MenuStep.SelectNext:
                    FocusRow(Next(at, 1));
                    break;
                case MenuStep.SelectFirst:
                    FocusRow(Next(-1, 1));
                    break;
                case MenuStep.SelectLast:
                    FocusRow(Next(Options.Count, -1));
                    break;
                case MenuStep.Confirm when at >= 0:
                    Choose(at);
                    break;
                case MenuStep.Confirm when e.TargetNode == _list:
                    // Nothing can be chosen.
                    break;
                default:
                    e.Propagate();
                    break;
            }
        }

        // The list's own actions: a page of rows, and Tab, which closes the list and gives the focus back to the box, from where
        // the focus then moves on (Avalonia's ComboBox.cs lines 277 to 280 close on Tab with or without Shift, and leave it
        // unhandled). The others are the box's.
        private void ListAction(in ActionEvent<SelectAction> e)
        {
            switch (e.Action.Step)
            {
                case SelectStep.PageUp or SelectStep.PageDown:
                    FocusRow(Page(FocusedRow(), e.Action.Step == SelectStep.PageDown ? 1 : -1));
                    break;
                case SelectStep.CloseAndFocusNext or SelectStep.CloseAndFocusPrevious:
                    _block.Dismiss();
                    IAction move = e.Action.Step == SelectStep.CloseAndFocusNext ? new FocusActions.Next() : new FocusActions.Previous();
                    _ = _tree.WindowOfPart(_box).Actions.Dispatch(_tree.WindowOfPart(_box).Focus.KeyTarget, move);
                    break;
                default:
                    e.Propagate();
                    break;
            }
        }

        private void RowEnter(in PointerEvent e)
        {
            if (_tree.WindowOfPart(_box).Focus.CanFocus(e.CurrentNode))
            {
                _ = _tree.WindowOfPart(_box).Focus.Focus(e.CurrentNode);
            }
        }

        // The list closes and gives the focus back to the box, and then the value changes.
        // The option is read before the list closes, which makes the options the signal's again.
        private void Choose(int index)
        {
            T chosen = _listed[index];
            _block.Dismiss();
            value.Set(chosen);
        }

        // The index of the option whose row has the focus, or -1.
        private int FocusedRow()
        {
            NodeHandle focused = _tree.WindowOfPart(_box).Focus.Focused;
            return _madeAt is { } made ? made.GetValueOrDefault(focused, -1) : Array.IndexOf(_rows, focused);
        }

        // The value's row takes the focus, else the first that can be chosen, else the list itself, so that the list's keys work and
        // none goes to the nodes behind it (Issue #1191).
        private void FocusOpened()
        {
            int at = IndexOf(value.Peek());
            int row = at >= 0 && Enabled(at) ? at : Next(-1, 1);
            if (row >= 0)
            {
                FocusRow(row);
            }
            else
            {
                FocusSurface(_tree, _list);
            }
        }

        private void FocusRow(int index)
        {
            if (_virtual is { } rows)
            {
                if (index >= 0 && index < _listed.Count)
                {
                    _ = rows.FocusIndex(index);
                }
            }
            else if (index >= 0 && index < _rows.Length)
            {
                _ = _tree.WindowOfPart(_box).Focus.Focus(_rows[index]);
            }
        }

        // Typing finds the next option whose text starts with what was typed in the last second (design §13.1): the letters typed
        // within a second join, and a letter typed after it starts again from the option after the one shown or focused (Avalonia's
        // SelectingItemsControl.cs lines 631 to 650).
        private void Typed(in TextInputEvent e)
        {
            if (settings.TextOf is not { } textOf || string.IsNullOrEmpty(e.Text) || (!IsOpen && e.TargetNode != _box))
            {
                return;
            }

            e.StopPropagation();
            long now = _tree.WindowOfPart(_box).Time.GetTimestamp();
            if (_typed.Length > 0 && _tree.WindowOfPart(_box).Time.GetElapsedTime(_typedAt, now) > TypeAhead)
            {
                _ = _typed.Clear();
            }

            _typedAt = now;
            _ = _typed.Append(e.Text);
            int from = IsOpen ? FocusedRow() : IndexOf(value.Peek());
            int found = Find(textOf, from);
            if (found < 0)
            {
                return;
            }

            if (IsOpen)
            {
                FocusRow(found);
            }
            else
            {
                value.Set(Options[found]);
            }
        }

        // The first enabled option after from (or from itself while more than one letter is typed), round the end, whose text
        // starts with what was typed.
        private int Find(Func<T, string> textOf, int from)
        {
            int count = Options.Count;
            int start = _typed.Length > 1 && from >= 0 ? from : from + 1;
            string typed = _typed.ToString();
            for (int i = 0; i < count; i++)
            {
                int at = (((start + i) % count) + count) % count;
                if (Enabled(at) && textOf(Options[at]).StartsWith(typed, StringComparison.OrdinalIgnoreCase))
                {
                    return at;
                }
            }

            return -1;
        }

        // The enabled option a page after or before a row: as many rows on as fit in the list's viewport, or the end.
        private int Page(int at, int step)
        {
            if (at < 0)
            {
                return Next(-1, 1);
            }

            int target = Math.Clamp(at + (step * RowsOfAPage(at, step)), 0, Options.Count - 1);
            if (Enabled(target))
            {
                return target;
            }

            int toward = Next(target, step);
            return toward >= 0 ? toward : Next(target, -step);
        }

        // How many rows on a page is from a row, at least 1: those that fit in the list's viewport, by the row's height, or, in a
        // virtual list, whose rows not made have no height yet, by the rows' positions.
        private int RowsOfAPage(int at, int step)
        {
            float viewport = _tree.Nodes.GetRef(_list).Layout.Rect.Height;
            if (_virtual is { } rows)
            {
                float target = rows.PositionOf(at) + (step * viewport);
                int found = rows.IndexAt(target);

                // Above, the row at that position fits only when it starts there: one that starts before it is cut, so a page up goes to
                // the row after it, and moves by as many rows as a page down. Half a pixel is for positions that are sums of heights.
                if (step < 0 && rows.PositionOf(found) + 0.5f < target)
                {
                    found++;
                }

                return Math.Max(1, Math.Abs(found - at));
            }

            float row = Math.Max(1, _tree.Nodes.GetRef(_rows[at]).Layout.Rect.Height);
            return Math.Max(1, (int)(viewport / row));
        }

        // The next enabled option from an index in a direction, or -1 past the end.
        private int Next(int from, int step)
        {
            for (int i = from + step; i >= 0 && i < Options.Count; i += step)
            {
                if (Enabled(i))
                {
                    return i;
                }
            }

            return -1;
        }

        private bool Enabled(int index) => settings.Enabled?.Invoke(Options[index]) ?? true;

        private bool Same(T option, T current) => settings.Comparer?.Equals(option, current) ?? EqualityComparer<T>.Default.Equals(option, current);

        private int IndexOf(T current)
        {
            for (int i = 0; i < Options.Count; i++)
            {
                if (Same(Options[i], current))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
