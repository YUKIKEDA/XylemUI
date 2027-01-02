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
    /// Gets a value indicating whether the list selects its first candidate when it opens and when it filters again (design §13.1,
    /// "The selected candidate"); <see langword="true"/> by default. With <see langword="false"/>, no candidate is selected until an
    /// arrow key moves: Down then selects the first and Up the last, Up on the first and Down on the last go back to none, and Enter
    /// with none selected closes the list and goes on to the field's <see cref="TextActions.Submit"/>. While none is selected, the
    /// field has no active descendant.
    /// </summary>
    public bool SelectsFirst { get; init; } = true;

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
    /// Gets the text of the row the list shows in place of the candidates while none is left and nothing loads (design §13.1, "文字の入力の
    /// 組", "合う候補が無い時"): a row that cannot be chosen, read politely as it shows; <see langword="null"/> shows no row and hides
    /// the list's content, as with no candidate.
    /// </summary>
    internal Func<string>? NoResultsText { get; init; }

    /// <summary>
    /// Gets whether the app loads the candidates (design §13.1, "文字の入力の組", "読み込み中"); <see langword="null"/> for a list
    /// that never loads.
    /// </summary>
    internal IReadOnlySignal<bool>? Loading { get; init; }

    /// <summary>
    /// Gets the text of the row the list shows while it loads and no candidate is left, from <see cref="Primitive.LoadingDelay"/> after that
    /// began; a row that cannot be chosen, which is not read as it shows. <see langword="null"/> shows no row: the content stays
    /// hidden while it loads.
    /// </summary>
    internal Func<string>? LoadingText { get; init; }

    /// <summary>
    /// Gets what gives a theme's look to the row of <see cref="NoResultsText"/> or <see cref="LoadingText"/>: it takes the row's text
    /// and returns the row; <see langword="null"/> shows the text as it is.
    /// </summary>
    internal Func<Element, Element>? StatusLook { get; init; }

    /// <summary>
    /// Gets a value indicating whether the field sends its text with Enter (design §13.1, "文字の入力の組", "先頭を選ばない AutoComplete と、
    /// 打った文字の確定"): Enter while a row shows in place of the candidates then closes the list and goes on to the field's
    /// <see cref="TextActions.Submit"/>; otherwise it leaves the list open.
    /// </summary>
    internal bool Submits { get; init; }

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
    /// text as it changes. The first candidate is selected, or none with <see cref="CandidateListOptions{T}.SelectsFirst"/> off; Up,
    /// Down, Ctrl+Home, Ctrl+End, PageUp, and PageDown move the selection, stopping at the ends, or going back to none past them with
    /// the option off; Enter or a press on a row chooses, Enter with none selected closes the list and goes on to the field, and Esc
    /// closes. While no candidate is left, the list hides and the keys go to the field. The field is expanded to assistive technology
    /// while the list shows, controls the list, and has the selected candidate, if any, as its active descendant.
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

    /// <summary>
    /// How long a list that loads and has no candidate left waits before it shows its loading row (design §13.1, "文字の入力の組",
    /// "読み込み中"): the tooltip's and the hover card's 400 ms, so that a short load does not make the row flicker.
    /// </summary>
    internal static readonly TimeSpan LoadingDelay = TimeSpan.FromMilliseconds(400);

    // What the open list shows in place of its candidates while none is left.
    private enum CandidateStatus : byte
    {
        // The candidates, or nothing: the content is hidden.
        None,

        // The row that says no candidate matches.
        NoResults,

        // The list loads, and waits before it shows its loading row: the content is hidden.
        Waiting,

        // The row that says the list loads.
        Loading,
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

        // A timer's callback that runs on the UI thread, as one delegate.
        private static readonly SendOrPostCallback Fire = static state => ((CandidateListState<T>)state!).LoadingElapsed();

        private readonly Signal<bool> _open = options.IsOpen ?? Signal.Create(false);
        private readonly List<Signal<T>> _rowItems = [];

        // Whether the rows in place of the candidates show, and the UI thread a timer's callback runs on.
        private readonly Signal<bool> _noResultsShown = Signal.Create(false);
        private readonly Signal<bool> _loadingShown = Signal.Create(false);
        private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
        private PopupBlock _block = null!;
        private KeyContext? _plain;
        private KeyContext _flagged = null!;

        // The candidates, and the indices of those the filter keeps, in their order; the array grows when a new list is longer.
        private IReadOnlyList<T> _source = [];
        private int[] _indices = [];

        // The rows the open list shows, and the content the popup shows (the app's panel around the list).
        private CandidateRows _rows = null!;
        private NodeHandle _content;

        // The list was opened with every candidate, and shows them all until the user's next edit (design §13.1, "文字の入力の組",
        // "打てる ComboBox"; Flutter's dropdown_menu.dart, lines 1098 to 1112).
        private bool _all;

        // Whether the content shows: the candidates, or a row in their place.
        private bool _visible;

        // The wait before the loading row: when it ends, whether it ended, and the window's timer, made at the first wait.
        private TimeSpan _loadingDue;
        private bool _waiting;
        private bool _loadingReady;
        private ITimer? _timer;

        private bool IsOpen => _block.Popup is { Closing: false };

        public void Build()
        {
            _rows = new CandidateRows(
                tree,
                options.MaxDropDownHeight,
                () => IsOpen,
                Row,
                (slot, index, _) => _rowItems[slot].Set(_source[_indices[index]]),
                Choose,
                static (_, selected) => selected ? Roles.SelectedListBoxItem : Roles.ListBoxItem
            )
            {
                SelectsFirst = options.SelectsFirst,
            };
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
                // A tick posted before this runs after it, when the field has no window to ask for the time.
                _waiting = false;
                _timer?.Dispose();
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

            // The start and the end of a load show or hide the rows in place of the candidates while the list is open.
            if (options.Loading is { } loading)
            {
                _ = Effect.Create(() =>
                {
                    _ = loading.Get();
                    if (IsOpen)
                    {
                        Untracked(ShowCount);
                    }
                });
            }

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

            // While a row shows in place of the candidates, the list's keys stay the list's and do nothing; Enter chooses only a
            // selected candidate (design §13.1, "文字の入力の組", "合う候補が無い時", "キー").
            _ = new Element(tree, field)
                .OnActionsOf<MenuAction>(MenuAct, a => a.Step == MenuStep.Confirm ? _rows.Shown && _rows.Selected >= 0 : _visible)
                .OnActionsOf<SelectAction>(SelectAct, _ => _visible)
                .OnAction<CandidatesActions.Close>(CloseAct)
                .ActiveDescendant(_rows.Active);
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

            if (!IsOpen && tree.WindowOfPart(field).Focus.Focused == field)
            {
                _open.Set(true);
            }
        }

        // The popup's content: the rows between two spacers that stand for the candidates above and below them, in a box that scrolls
        // past the most height, at least as wide as the field, in the app's panel.
        private Element List()
        {
            _rowItems.Clear();
            float width = tree.Nodes.GetRef(anchor).Layout.Rect.Width;
            Element list = _rows.Make(Length.Px(width), options.ScrollBars);
            Element inner = list;
            if (options.NoResultsText is not null || options.LoadingText is not null)
            {
                // The rows in place of the candidates are as wide as the list: at least as wide as the field.
                inner = Column(
                        list,
                        StatusRow(_noResultsShown, options.NoResultsText, live: true),
                        StatusRow(_loadingShown, options.LoadingText, live: false)
                    )
                    .MinWidth(width);
            }

            Element content = options.Panel?.Invoke(inner) ?? inner;
            _content = content.Node;
            Refilter(show: false);
            _rows.Follow();
            return content;
        }

        // A row in place of the candidates, while it shows: the text that says nothing matches is read politely as it shows, as the
        // focus stays in the field (Issue #1742's tree select); the loading row comes and goes as the user types, and is not read.
        private Element StatusRow(IReadOnlySignal<bool> shown, Func<string>? text, bool live) => text is null ? Box() : Elements.Show(shown, () =>
                {
                    Element words = live ? LiveText.Polite(text) : Elements.Text(text);
                    return options.StatusLook?.Invoke(words) ?? words;
                });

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
            tree.AddAccessibilityRelation(field, AccessibilityRelation.Controls, _rows.List);
            ShowCount();
        }

        private void Closed()
        {
            _all = false;
            StopWaiting();
            tree.RemoveAccessibilityRelation(field, AccessibilityRelation.Controls, _rows.List);
        }

        // Keeps the candidates the filter keeps for the text the field shows, selects the first or none, and scrolls to the top
        // (design §13.1, "The selected candidate"). It allocates nothing but what the filter does.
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

            _rows.Take(count);
            if (show)
            {
                ShowCount();
            }
        }

        private void ShowCount() => Show(_rows.Count > 0);

        // Shows the candidates, a row in their place, or nothing, while the popup stays open (design §13.1, "With no candidate";
        // "文字の入力の組", "合う候補が無い時", "読み込み中"): the field's Expanded and its flag follow whether the content shows, and its
        // active descendant whether the candidates show.
        private void Show(bool shown)
        {
            shown &= IsOpen;
            CandidateStatus status = IsOpen && !shown ? StatusNow() : CandidateStatus.None;
            if (status is CandidateStatus.None or CandidateStatus.NoResults)
            {
                StopWaiting();
            }

            bool visible = shown || status is CandidateStatus.NoResults or CandidateStatus.Loading;
            _visible = visible;
            if (IsOpen && tree.Nodes.IsAlive(_content))
            {
                LayoutStyle style = tree.WrittenStyleOf(_content);
                if (style.Hidden == visible)
                {
                    tree.SetStyle(_content, style with { Hidden = !visible });
                }

                LayoutStyle rows = tree.WrittenStyleOf(_rows.List);
                if (rows.Hidden == shown)
                {
                    tree.SetStyle(_rows.List, rows with { Hidden = !shown });
                }
            }

            if (_noResultsShown.Peek() != (status == CandidateStatus.NoResults))
            {
                _noResultsShown.Set(status == CandidateStatus.NoResults);
            }

            if (_loadingShown.Peek() != (status == CandidateStatus.Loading))
            {
                _loadingShown.Set(status == CandidateStatus.Loading);
            }

            if (tree.Nodes.IsAlive(field))
            {
                tree.SetPseudoState(field, PseudoState.Open, visible);
                tree.SetPartKeyContext(field, visible ? _flagged : _plain);
            }

            _rows.Show(shown);
        }

        // What the open list with no candidate left shows: the loading row once it has loaded for the delay, the wait before it, or
        // the row that says nothing matches.
        private CandidateStatus StatusNow()
        {
            if (LoadingNow())
            {
                if (_loadingReady)
                {
                    return options.LoadingText is null ? CandidateStatus.Waiting : CandidateStatus.Loading;
                }

                Wait();
                return CandidateStatus.Waiting;
            }

            return options.NoResultsText is null ? CandidateStatus.None : CandidateStatus.NoResults;
        }

        // Whether the app loads the candidates, read with no computation recording it: the effect on the load runs the list again.
        private bool LoadingNow()
        {
            if (options.Loading is not { } loading)
            {
                return false;
            }

            Computation? running = ReactiveRuntime.Current;
            ReactiveRuntime.Current = null;
            try
            {
                return loading.Get();
            }
            finally
            {
                ReactiveRuntime.Current = running;
            }
        }

        // Starts the wait before the loading row, unless it runs: the delay counts from when the list began to load with no
        // candidate left. A list with no window's timer shows the row at once.
        private void Wait()
        {
            if (_waiting)
            {
                return;
            }

            _waiting = true;
            _loadingDue = Now + LoadingDelay;
            if (_ui is null)
            {
                _loadingReady = true;
                return;
            }

            if (_timer is null)
            {
                _timer = tree.WindowOfPart(field)
                    .Time.CreateTimer(static state => ((CandidateListState<T>)state!).Tick(), this, LoadingDelay, Timeout.InfiniteTimeSpan);
            }
            else
            {
                _ = _timer.Change(LoadingDelay, Timeout.InfiniteTimeSpan);
            }
        }

        // Ends the wait: the candidates came, the load ended, or the list closed. The next wait counts from its own start.
        private void StopWaiting()
        {
            _loadingReady = false;
            if (_waiting)
            {
                _waiting = false;
                _ = _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            }
        }

        private TimeSpan Now => tree.WindowOfPart(@field).Time.GetElapsedTime(0);

        // The timer may fire on another thread: its work runs on the UI thread.
        private void Tick()
        {
            if (SynchronizationContext.Current != _ui)
            {
                _ui!.Post(Fire, this);
                return;
            }

            LoadingElapsed();
        }

        // A callback posted before this wait started finds time left, and waits for it; at the end, the loading row shows.
        private void LoadingElapsed()
        {
            if (!_waiting)
            {
                return;
            }

            if (TimerWait.Left(_loadingDue, Now) is { } left)
            {
                _ = _timer?.Change(left, Timeout.InfiniteTimeSpan);
                return;
            }

            _waiting = false;
            _loadingReady = true;
            if (IsOpen)
            {
                ShowCount();
            }
        }

        // The look of a row, from the signal of the candidate it shows.
        private Element Row(int index)
        {
            Signal<T> candidate = Signal.Create(_source[_indices[index]]);
            _rowItems.Add(candidate);
            return item(candidate);
        }

        // The moves of the selection and the choice, a menu's actions on the field while the list shows candidates: the moves stop
        // at the ends, or go back to none past them in a list that selects no first candidate.
        private void MenuAct(in ActionEvent<MenuAction> e)
        {
            bool confirm = e.Action.Step == MenuStep.Confirm;
            if (!_rows.Shown)
            {
                // A row in place of the candidates keeps the moves, which have nowhere to go; Enter goes on, and closes the list first
                // in a field that sends its text (design §13.1, "文字の入力の組", "合う候補が無い時", "キー").
                if (confirm && _visible && options.Submits)
                {
                    _block.Dismiss();
                }

                if (!_visible || confirm)
                {
                    e.Propagate();
                }

                return;
            }

            if (_rows.Move(e.Action.Step))
            {
                return;
            }

            if (confirm && _rows.Selected >= 0)
            {
                Choose(_rows.Selected);
                return;
            }

            // Enter with no candidate selected closes the list, then goes on to the field's submit (design §13.1, "先頭を選ばない一覧",
            // "Enter"; §7, "動作が使える時").
            if (confirm)
            {
                _block.Dismiss();
            }

            e.Propagate();
        }

        // A page of candidates up or down: as many as the list's viewport shows, stopping at the ends.
        private void SelectAct(in ActionEvent<SelectAction> e)
        {
            if (!_visible || (_rows.Shown && !_rows.Page(e.Action.Step)))
            {
                e.Propagate();
            }
        }

        private void CloseAct(in ActionEvent<CandidatesActions.Close> e)
        {
            if (!_visible)
            {
                e.Propagate();
                return;
            }

            _block.Dismiss();
        }

        // The list closes, the field's text takes the candidate's when TextOf is given, and the app hears of the choice.
        private void Choose(int index)
        {
            if (index < 0 || index >= _rows.Count)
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

    /// <summary>
    /// Runs a body with no computation reading it, so that the signals it reads are no dependency.
    /// </summary>
    /// <param name="body">The body.</param>
    internal static void Untracked(Action body)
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
