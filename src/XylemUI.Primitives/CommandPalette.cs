using System.Collections;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The command palette (design §13.1, "The command palette").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a command palette (design §13.1, "The command palette"): a modal dialog, its top edge 80 pixels below the window's, with a
    /// field and the list of the app's registered actions that can be dispatched where the focus was before it opened. Typing searches
    /// the actions' titles and their English names fuzzily; the actions used before come first, then the better matches. The focus
    /// stays in the field: Up, Down, Ctrl+Home, Ctrl+End, PageUp, and PageDown move the selection, stopping at the ends, and Enter or a
    /// press on a row chooses. The palette then closes, gives the focus back, and dispatches the action from where the focus was. Esc, a
    /// press outside, and <see cref="CommandPaletteActions.Toggle"/> close it with no action; Toggle also opens it, wherever the focus
    /// is in the window. The field is a combo box to assistive technology, which controls the list and has the selected row as its
    /// active descendant.
    /// </summary>
    /// <param name="isOpen">Whether the palette is open, written both ways.</param>
    /// <param name="options">The hidden and the used actions, and the look; the defaults when <see langword="null"/>.</param>
    /// <returns>A node of no size, out of its parent's flow, which the palette's popup belongs to.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isOpen"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element CommandPalette(Signal<bool> isOpen, CommandPaletteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        RequireScope(nameof(CommandPalette));
        return new CommandPaletteState(isOpen, options ?? new CommandPaletteOptions()).Build();
    }

    // A command palette: its dialog, and the names of the used actions, which stay from one opening to the next.
    private sealed class CommandPaletteState(Signal<bool> isOpen, CommandPaletteOptions options)
    {
        // The distance from the window's top edge to the surface's (question 13-7; zed's modal_layer.rs line 317, top_20).
        private const float Top = 80;

        private readonly List<string> _recent = [.. options.Recent.Take(options.MaxRecent)];
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private PopupBlock _block = null!;
        private Element _anchor;

        public Element Build()
        {
            _strings = PrimitiveStrings.Use();
            _anchor = ModalAnchor();
            UiTree tree = _anchor.Tree!;
            var dialog = new DialogOptions
            {
                DismissOnBackdropPress = true,
                Motion = options.Motion,
                Top = Top,
                Label = static text => text.CommandPaletteHint,
            };
            Func<DialogOptions, DialogOptions>? theme = options.Dress?.Dialog;
            _block = OpenDialog(tree, _anchor.Node, isOpen, Content, () => theme?.Invoke(dialog) ?? dialog, ofWindow: false);

            // At the window's root, so that the action opens the palette wherever the focus is; the popup's route ends there too.
            if (!tree.WindowOfPart(_anchor.Node).WindowRoot.IsNone)
            {
                _ = new Element(tree, tree.WindowOfPart(_anchor.Node).WindowRoot).OnAction<CommandPaletteActions.Toggle>(Toggle);
            }

            return _anchor;
        }

        // Closes the palette and gives the focus back.
        public void Close() => _block.Dismiss();

        // The action chosen: the palette is closed and the focus back before the action is dispatched (question 13-7).
        public void Run(string name, IAction action, Element from)
        {
            Close();
            _ = _anchor.Dispatch(action, from);
            _ = _recent.Remove(name);
            _recent.Insert(0, name);
            if (_recent.Count > options.MaxRecent)
            {
                _recent.RemoveRange(options.MaxRecent, _recent.Count - options.MaxRecent);
            }

            options.OnUsed?.Invoke(name);
        }

        // The palette's content, made while the focus is still where it was.
        private Element Content()
        {
            UiTree tree = _anchor.Tree!;
            var from = new Element(tree, tree.WindowOfPart(_anchor.Node).Focus.KeyTarget);
            return new OpenPalette(this, tree, from, options, _strings, _recent, () => _block.Popup is { Closing: false }).Build();
        }

        private void Toggle(in ActionEvent<CommandPaletteActions.Toggle> e)
        {
            if (isOpen.Peek())
            {
                Close();
            }
            else
            {
                isOpen.Set(true);
            }
        }
    }

    // One opening of a command palette: the actions listed, made once, and the field and the rows. A keystroke scores the actions,
    // sorts their indices, and writes the rows' signals, and allocates nothing; a new locale reads the titles again and keeps the text
    // typed.
    private sealed class OpenPalette(
        CommandPaletteState owner,
        UiTree tree,
        Element from,
        CommandPaletteOptions options,
        IReadOnlySignal<PrimitiveStrings> strings,
        List<string> recent,
        Func<bool> isOpen
    )
    {
        // The most height of the list, that of Fluent's candidate list (design §13.1, question 13-10).
        private const float MaxListHeight = 374;

        // The room for the matched positions before the ones that two words share are taken out: 16 words of the longest a path is
        // kept for.
        private const int MaxPositions = 16 * PaletteScoring.MaxWord;

        private readonly Signal<bool> _noMatch = Signal.Create(false);
        private readonly TextEditing _editing = new();
        private readonly List<RowSignals> _rowSignals = [];

        // The positions of a title's matched characters, before a row takes them.
        private readonly int[] _positions = new int[MaxPositions];

        // The actions in the order of their titles; the texts they are searched by; their scores; and the indices of those that match,
        // in the order shown.
        private Candidate[] _candidates = [];
        private PaletteSearch _search = new([]);
        private double[] _scores = [];
        private int[] _shown = [];
        private Comparison<int> _order = null!;

        private int _longestTitle;

        // The list was filled once: from then on, new titles fill it again.
        private bool _built;

        private CandidateRows _rows = null!;
        private Element _list;
        private Element _empty;
        private NodeHandle _field;
        private KeyContext? _plain;
        private KeyContext _flagged = null!;

        // What the field is to assistive technology while the list shows and while it does not, made once for each locale; none before
        // the first.
        private AccessibilityInfo? _expanded;
        private AccessibilityInfo? _collapsed;

        public Element Build()
        {
            Collect();
            _order = Compare;
            CommandPaletteDress? dress = options.Dress;
            Element field = TextField(
                Signal.Create(string.Empty),
                new TextFieldOptions
                {
                    Editing = _editing,
                    PlaceholderSource = () => strings.Get().CommandPaletteHint,
                    Dress = dress?.Field,
                    Leading = dress?.Leading,
                }
            );
            _field = _editing.Field;
            _plain = tree.Nodes.GetRef(_field).Input?.PartKeyContext;
            _flagged = _plain?.WithName(PrimitiveKeyBindings.CandidatesContext) ?? KeyContext.Parse(PrimitiveKeyBindings.CandidatesContext);

            _rows = new CandidateRows(tree, MaxListHeight, isOpen, Row, Bind, Choose, (index, selected) => _candidates[_shown[index]].Info(selected));
            _list = _rows.Make(Length.Px(0), dress?.ScrollBars);
            Element noMatch = Elements.Text(() => _noMatch.Get() ? strings.Get().NoResultsFound : string.Empty);
            tree.SetPartAccessibility(noMatch.Node, new AccessibilityInfo { Live = SemanticsLive.Polite });
            _empty = dress?.Empty?.Invoke(noMatch) ?? noMatch;

            // The titles follow the locale, and the keys the keymap and the locale, while the palette is open.
            _ = Effect.Create(ReadTitles);
            _ = Effect.Create(ReadKeys);

            // The text the field shows, the text being composed included, searches again.
            _ = Effect.Create(() =>
            {
                _ = _editing.Value.Get();
                Refilter();
            });
            _built = true;
            _rows.Follow();
            Describe();

            // A press on the surface leaves the focus in the field.
            Element head = Whole(options.Field?.Invoke(field) ?? field);
            Element column = ThemeLayout.ShrinkingColumn(
                dress?.Separator is { } separator ? Column(head, Whole(separator()), Whole(_empty), _list) : Column(head, Whole(_empty), _list)
            );
            return (options.Panel?.Invoke(column) ?? column).KeepsFocusOnPress();
        }

        // In a low window the list alone gives way: the other nodes of the column keep their height.
        private Element Whole(Element element)
        {
            tree.SetStyle(element.Node, tree.WrittenStyleOf(element.Node) with { FlexShrink = 0 });
            return element;
        }

        // The actions that the app does not hide and that a node on the route from where the focus was would handle.
        private void Collect()
        {
            var found = new List<Candidate>();
            foreach (string name in ActionRegistry.Names)
            {
                int end = name.IndexOf("::", StringComparison.Ordinal);
                if (
                    options.HiddenNamespaces.Contains(end < 0 ? string.Empty : name[..end])
                    || !ActionRegistry.TryCreate(name, out IAction? action)
                    || options.HiddenTypes.Contains(action.GetType())
                    || !from.CanDispatch(action, from)
                )
                {
                    continue;
                }

                int used = recent.IndexOf(name);
                found.Add(new Candidate(name, action, used < 0 ? int.MaxValue : used));
            }

            _candidates = [.. found];
            _scores = new double[_candidates.Length];
            _shown = new int[_candidates.Length];
        }

        // Reads the title of each action in the locale, and lists the actions again when one changed: the titles are read apart from a
        // keystroke, which reads no message. The selection goes back to the first row.
        private void ReadTitles()
        {
            bool changed = false;
            foreach (Candidate candidate in _candidates)
            {
                changed |= candidate.TakeTitle(ActionRegistry.TitleOf(candidate.Name));
            }

            if (changed)
            {
                Index();
                if (_built)
                {
                    Refilter();
                }
            }
        }

        // Puts the actions in the order of their titles, and makes the texts they are searched by.
        private void Index()
        {
            // Of two actions with one title, the one whose name comes first.
            Array.Sort(_candidates, static (a, b) =>
                string.CompareOrdinal(a.Title, b.Title) is var order and not 0 ? order : string.CompareOrdinal(a.Name, b.Name)
            );

            // Each action's title, then the English names of those whose title is another text (question 13-5).
            var texts = new List<string>(_candidates.Length);
            foreach (Candidate candidate in _candidates)
            {
                texts.Add(candidate.Title);
                _longestTitle = Math.Max(_longestTitle, candidate.Title.Length);
            }

            foreach (Candidate candidate in _candidates)
            {
                string english = ActionNames.Humanize(candidate.Name);
                candidate.English = 0;
                if (english != candidate.Title)
                {
                    candidate.English = texts.Count;
                    texts.Add(english);
                }
            }

            _search = new PaletteSearch(texts);
        }

        // Reads the keys of each action where the focus was, and what its row is to assistive technology: made here for both states
        // of the row, so that a keystroke makes nothing.
        private void ReadKeys()
        {
            PrimitiveStrings text = strings.Get();
            foreach (Candidate candidate in _candidates)
            {
                candidate.Keys = from.KeyBindingFor(candidate.Action, from);
                candidate.Describe(candidate.Keys?.ToDisplayString(text));
            }

            if (_rowSignals.Count > 0)
            {
                _rows.Rebind();
            }
        }

        // The field is a combo box with the list, named by the text it shows while it is empty. It anchors no popup, so its open state is
        // given here; assistive technology's Collapse closes the palette, as the list goes only with it.
        private void Describe()
        {
            tree.AddAccessibilityRelation(_field, AccessibilityRelation.Controls, _rows.List);
            _ = Effect.Create(() =>
            {
                string name = strings.Get().CommandPaletteHint;
                AccessibilityInfo own = tree.PartAccessibilityOf(_field) ?? Roles.Edit;
                _collapsed = own with
                {
                    Role = SemanticsRole.ComboBox,
                    Name = name,
                    PartStates = (own.PartStates | AccessibilityStates.Editable | AccessibilityStates.Expandable) & ~AccessibilityStates.Expanded,
                };
                _expanded = _collapsed with { PartStates = _collapsed.PartStates | AccessibilityStates.Expanded };
                tree.SetPartAccessibility(_field, _rows.Shown ? _expanded : _collapsed);
            });
            _ = new Element(tree, _field)
                .OnActionsOf<MenuAction>(MenuAct, _ => _rows.Shown)
                .OnActionsOf<SelectAction>(SelectAct, _ => _rows.Shown)
                .OnAction<CandidatesActions.Close>(CloseAct)
                .OnCollapse(owner.Close)
                .ActiveDescendant(_rows.Active);
        }

        // Scores every action for the text the field shows, puts those that match in order, and shows them from the first.
        private void Refilter()
        {
            _search.SetQuery(_editing.Current.Text);
            int count = 0;
            for (int i = 0; i < _candidates.Length; i++)
            {
                bool matches = _search.TryScore(i, out double score);
                if (_candidates[i].English is > 0 and int english && _search.TryScore(english, out double other))
                {
                    score = matches ? Math.Max(score, other) : other;
                    matches = true;
                }

                if (matches)
                {
                    _scores[i] = score;
                    _shown[count++] = i;
                }
            }

            _shown.AsSpan(0, count).Sort(_order);
            ReactiveRuntime.EnterBatch();
            try
            {
                _rows.Take(count);
                Show(count > 0);
            }
            finally
            {
                ReactiveRuntime.ExitBatch();
            }
        }

        // The used actions first, the newest before; then the higher score; then the title, which is the order of the indices.
        private int Compare(int a, int b)
        {
            int used = _candidates[a].Used.CompareTo(_candidates[b].Used);
            if (used != 0)
            {
                return used;
            }

            int score = _scores[b].CompareTo(_scores[a]);
            return score != 0 ? score : a.CompareTo(b);
        }

        // Shows the list, or the text that nothing matches in its place; the field's Expanded and its keys follow.
        private void Show(bool shown)
        {
            if ((shown ? _expanded : _collapsed) is { } info && shown != _rows.Shown)
            {
                tree.SetPartAccessibility(_field, info);
            }

            _ = ThemeLayout.Show(_list, shown);
            _ = ThemeLayout.Show(_empty, !shown);
            _noMatch.Set(!shown);
            tree.SetPseudoState(_field, PseudoState.Open, shown);
            tree.SetPartKeyContext(_field, shown ? _flagged : _plain);
            _rows.Show(shown);
        }

        private Element Row(int index)
        {
            var signals = new RowSignals(_candidates[_shown[index]], _longestTitle);
            _rowSignals.Add(signals);
            CommandPaletteRow row = signals.Row;
            return options.Row?.Invoke(row) ?? Box(Elements.Text(row.Title.Get));
        }

        // Writes the signals of a row, as one change: a reader never sees the title of one action with the positions of another's.
        private void Bind(int slot, int index, bool selected)
        {
            int i = _shown[index];
            int count = 0;
            if (!_search.IsEmpty && _search.TryScore(i, _positions, out _, out count))
            {
                count = SortDistinct(_positions.AsSpan(0, count));
            }

            ReactiveRuntime.EnterBatch();
            try
            {
                _rowSignals[slot].Write(_candidates[i], _positions.AsSpan(0, count), selected);
            }
            finally
            {
                ReactiveRuntime.ExitBatch();
            }
        }

        // Two words of a query can match the same character, and a later word an earlier one. The comparison is given, since under
        // NativeAOT a Sort without one makes a delegate at each call (docs/benchmarks/b8-command-palette.md).
        private static int SortDistinct(Span<int> positions)
        {
            positions.Sort(static (a, b) => a.CompareTo(b));
            int count = 0;
            foreach (int position in positions)
            {
                if (count == 0 || positions[count - 1] != position)
                {
                    positions[count++] = position;
                }
            }

            return count;
        }

        private void MenuAct(in ActionEvent<MenuAction> e)
        {
            if (!_rows.Shown)
            {
                e.Propagate();
            }
            else if (e.Action.Step == MenuStep.Confirm)
            {
                Choose(_rows.Selected);
            }
            else if (!_rows.Move(e.Action.Step))
            {
                e.Propagate();
            }
        }

        private void SelectAct(in ActionEvent<SelectAction> e)
        {
            if (!_rows.Shown || !_rows.Page(e.Action.Step))
            {
                e.Propagate();
            }
        }

        private void CloseAct(in ActionEvent<CandidatesActions.Close> e) => owner.Close();

        private void Choose(int index)
        {
            Candidate chosen = _candidates[_shown[index]];
            owner.Run(chosen.Name, chosen.Action, from);
        }
    }

    // An action the palette lists: its place among the used ones (int.MaxValue for none), the text of its English name when its title
    // is another (0, the first title, for none), its keys, and what its row is to assistive technology.
    private sealed class Candidate(string name, IAction action, int used)
    {
        private AccessibilityInfo _plain = Roles.ListBoxItem;
        private AccessibilityInfo _selected = Roles.SelectedListBoxItem;

        public string Name => name;

        public string Title { get; private set; } = string.Empty;

        public IAction Action => action;

        public int Used => used;

        public int English { get; set; }

        public KeyBinding? Keys { get; set; }

        public string? KeysText { get; private set; }

        public AccessibilityInfo Info(bool selected) => selected ? _selected : _plain;

        // Takes the title, and returns whether it differs from the one before.
        public bool TakeTitle(string title)
        {
            if (title == Title)
            {
                return false;
            }

            Title = title;
            Describe(KeysText);
            return true;
        }

        public void Describe(string? keys)
        {
            KeysText = keys;
            _plain = Roles.ListBoxItem with { Name = Title, Description = keys };
            _selected = Roles.SelectedListBoxItem with { Name = Title, Description = keys };
        }
    }

    // The signals of one row (CommandPaletteRow), which show one action after another.
    private sealed class RowSignals
    {
        private readonly Signal<string> _title;
        private readonly Signal<IAction> _action;
        private readonly Signal<KeyBinding?> _keys;
        private readonly Signal<string?> _keysText;
        private readonly Signal<bool> _isSelected = Signal.Create(false);
        private readonly MatchedPositions _positions;
        private readonly Signal<IReadOnlyList<int>> _matches;

        public RowSignals(Candidate candidate, int longestTitle)
        {
            _positions = new MatchedPositions(longestTitle);
            _title = Signal.Create(candidate.Title);
            _action = Signal.Create(candidate.Action);
            _keys = Signal.Create(candidate.Keys);
            _keysText = Signal.Create(candidate.KeysText);
            _matches = Signal.Create<IReadOnlyList<int>>(_positions, NeverEqual.Instance);
            Row = new CommandPaletteRow(_title, _action, _keys, _matches, _isSelected) { KeysText = _keysText };
        }

        public CommandPaletteRow Row { get; }

        public void Write(Candidate candidate, ReadOnlySpan<int> matches, bool selected)
        {
            _title.Set(candidate.Title);
            _action.Set(candidate.Action);
            _keys.Set(candidate.Keys);
            _keysText.Set(candidate.KeysText);
            _isSelected.Set(selected);
            if (_positions.Take(matches))
            {
                _matches.Set(_positions);
            }
        }
    }

    // The matched positions of a row: one list, as long as the longest title, changed in place, so that a keystroke allocates nothing; it
    // grows only when a new locale has a longer title.
    private sealed class MatchedPositions(int capacity) : IReadOnlyList<int>
    {
        private int[] _items = new int[capacity];

        public int Count { get; private set; }

        public int this[int index] =>
            index < Count ? _items[index] : throw new ArgumentOutOfRangeException(nameof(index), index, "There is no such position.");

        // Takes new positions, and returns whether they differ from those before.
        public bool Take(ReadOnlySpan<int> positions)
        {
            if (positions.SequenceEqual(_items.AsSpan(0, Count)))
            {
                return false;
            }

            if (_items.Length < positions.Length)
            {
                _items = new int[positions.Length * 2];
            }

            positions.CopyTo(_items);
            Count = positions.Length;
            return true;
        }

        public IEnumerator<int> GetEnumerator()
        {
            for (int i = 0; i < Count; i++)
            {
                yield return _items[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    // The signal of a list changed in place tells its readers at each set.
    private sealed class NeverEqual : IEqualityComparer<IReadOnlyList<int>>
    {
        public static readonly NeverEqual Instance = new();

        public bool Equals(IReadOnlyList<int>? x, IReadOnlyList<int>? y) => false;

        public int GetHashCode(IReadOnlyList<int> obj) => 0;
    }
}
