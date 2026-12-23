using System.Globalization;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The property grid (design §13.1, "The list and data group", "PropertyGrid").
/// </content>
public static partial class Primitive
{
    private static readonly PropertyGridOptions DefaultPropertyGridOptions = new();

    // A category's header with no theme: the category's text.
    private static readonly Func<string, Element> PlainHeader = static category => Elements.Text(category);

    /// <summary>
    /// Makes a property grid (design §13.1, "PropertyGrid"): the items the app writes out, each a row with its name, its description,
    /// its editor, and, while its value is not the default, a "Reset to default" button, under the header of its category. The
    /// categories and the items are in the order of <paramref name="items"/>, and the rows are a list box's with groups that take no
    /// focus: the headers scroll with their rows and do not stay at the start of the viewport, as on a settings page, and Tab walks the editors and the buttons in the
    /// order of the items, making the rows it reaches. A search field above the items hides the items that do not match what is
    /// typed, and the categories left empty: each word typed starts a word of the item's name, description, or category, compared
    /// as ordinal text with the case ignored. While none matches, the grid shows "No results found", which assistive technology
    /// reads politely. The name names the editor (its labelled-by) and the description describes it (its described-by); the grid is
    /// a list, each category a group named by its header, and each item a list item with its place and count in the category. The
    /// grid has no look of its own.
    /// </summary>
    /// <typeparam name="TKey">The type of an item's key, which tells the rows apart.</typeparam>
    /// <param name="items">The items, in the order of the grid; the items of a category are next to each other.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="options">Whether the grid has its search field; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid: a column of the search field, the text shown when nothing matches, and the list.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, there is no current scope, or the calling
    /// thread is not the UI thread. Items of a category put apart (the category again after another) are reported to
    /// <see cref="ErrorReporting"/> with this type, once for the change, and each run of them is shown under a header of its own; two
    /// items of one key are reported with this type, and the grid keeps the items it showed.</exception>
    [UiThreadOnly]
    public static Element PropertyGrid<TKey>(
        IReadOnlySignal<IReadOnlyList<PropertyItem>> items,
        Func<PropertyItem, TKey> key,
        PropertyGridOptions? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        UiThread.VerifyAccess();
        RequireScope(nameof(PropertyGrid));
        return new PropertyGridState<TKey>(items, null, key, options ?? DefaultPropertyGridOptions).Build();
    }

    /// <summary>
    /// Makes a property grid of the items of a list signal, as
    /// <see cref="PropertyGrid{TKey}(IReadOnlySignal{IReadOnlyList{PropertyItem}}, Func{PropertyItem, TKey}, PropertyGridOptions?)"/>
    /// does, with the list's keys. While nothing is typed in the search field, a splice of the list costs in proportion to the rows it
    /// changes (design §3.4, "並びの一部の差し替え"); while a search hides items, it costs in proportion to the items, as a word typed
    /// does.
    /// </summary>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, in the order of the grid; the items of a category are next to each other.</param>
    /// <param name="options">Whether the grid has its search field; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid: a column of the search field, the text shown when nothing matches, and the list.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, there is no current scope, or the calling
    /// thread is not the UI thread. Items of a category put apart are reported to <see cref="ErrorReporting"/> with this type, once
    /// for the change, and each run of them is shown under a header of its own.</exception>
    [UiThreadOnly]
    public static Element PropertyGrid<TKey>(ListSignal<PropertyItem, TKey> items, PropertyGridOptions? options = null)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        UiThread.VerifyAccess();
        RequireScope(nameof(PropertyGrid));
        return new PropertyGridState<TKey>(items, items, items.Key, options ?? DefaultPropertyGridOptions).Build();
    }

    /// <summary>
    /// Returns whether an item matches the words of a query: each word starts a word of its name, its description, or its category,
    /// compared as ordinal text with the case ignored, as zed's settings compare the words typed (settings_ui.rs lines 2340 to 2349
    /// and 2400 to 2410). It allocates nothing.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="query">The query; its words are the runs of characters between white space.</param>
    /// <returns>Whether every word of the query starts a word of the item; <see langword="true"/> for a query with no word.</returns>
    internal static bool PropertyMatches(PropertyItem item, ReadOnlySpan<char> query)
    {
        int at = 0;
        while (NextWord(query, ref at, out ReadOnlySpan<char> word))
        {
            if (!StartsAWord(item.Name, word) && !StartsAWord(item.Description, word) && !StartsAWord(item.Category, word))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Returns whether a query has no word: an empty query, or one of white space only, shows every item.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <returns>Whether the query has no word.</returns>
    internal static bool IsBlankQuery(ReadOnlySpan<char> query) => query.IsWhiteSpace();

    // The next word of a query, the characters between white space.
    private static bool NextWord(ReadOnlySpan<char> query, ref int at, out ReadOnlySpan<char> word)
    {
        while (at < query.Length && char.IsWhiteSpace(query[at]))
        {
            at++;
        }

        int start = at;
        while (at < query.Length && !char.IsWhiteSpace(query[at]))
        {
            at++;
        }

        word = query[start..at];
        return at > start;
    }

    // Whether a word of a text starts with a word typed: a word of the text is a run of letters, digits, and marks (zed's
    // split_into_words splits at the characters that are not alphanumeric, settings_ui.rs line 2405).
    private static bool StartsAWord(string? text, ReadOnlySpan<char> typed)
    {
        if (text is null)
        {
            return false;
        }

        ReadOnlySpan<char> span = text;
        int i = 0;
        while (i < span.Length)
        {
            while (i < span.Length && !IsWordChar(span[i]))
            {
                i++;
            }

            int start = i;
            while (i < span.Length && IsWordChar(span[i]))
            {
                i++;
            }

            if (i > start && span[start..i].StartsWith(typed, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsWordChar(char c) =>
        char.IsLetterOrDigit(c)
        || char.IsSurrogate(c)
        || CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    // One property grid: the query, the items it shows (a list signal of its own, which the list box with groups reads), and which of
    // the app's items are shown.
    private sealed class PropertyGridState<TKey>(
        IReadOnlySignal<IReadOnlyList<PropertyItem>> items,
        ListSignal<PropertyItem, TKey>? spliced,
        Func<PropertyItem, TKey> key,
        PropertyGridOptions options
    ) : IListSpliceListener
        where TKey : notnull
    {
        private readonly Signal<string> _query = options.Query ?? Signal.Create(string.Empty);
        private readonly Signal<bool> _noMatch = Signal.Create(false);

        // The shown list's keys wrap the app's, so that the shown list is of another closed type than the app's list signal: a list
        // signal is not written inside the write of another of its type (they share the staged items), and the grid writes the shown
        // list in the app's list's splice.
        private readonly ListSignal<PropertyItem, ShownKey<TKey>> _shown = Signal.CreateList<PropertyItem, ShownKey<TKey>>(
            [],
            item => new ShownKey<TKey>(key(item))
        );

        // For each of the app's items, whether it is shown, while a query hides some; the items to insert into the shown list.
        private bool[] _flags = [];
        private PropertyItem[] _buffer = [];
        private bool _allShown = true;

        // The app's list the grid read last, at its version, for the overload of a signal of a list.
        private IReadOnlyList<PropertyItem>? _read;
        private ulong _readVersion;
        private string _queryRead = string.Empty;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;

        public Element Build()
        {
            _strings = PrimitiveStrings.Use();
            if (spliced is not null)
            {
                spliced.AddListener(this);
                Scope.OnCleanup(() => spliced.RemoveListener(this));
            }

            _ = Effect.Create(Filter);
            var selection = new SelectionModel<ShownKey<TKey>>(SelectionMode.None);
            Func<string, Element> header = options.CategoryHeader ?? PlainHeader;
            Element list = new PropertyListState<TKey>(
                _shown,
                selection,
                Row,
                header,
                new ListBoxOptions<PropertyItem, ShownKey<TKey>> { ScrollBars = options.ScrollBars, StickyGroupHeaders = false }
            )
                .FromSpliced(_shown)
                .Build();
            UiTree tree = list.Tree!;
            tree.SetStyle(list.Node, tree.Nodes.GetRef(list.Node).Layout.Style with { FlexGrow = 1, MinHeight = Length.Px(0) });

            // The text shown while nothing matches, which assistive technology reads politely as it appears (Flutter's announcement
            // noResultsFound, widgets_en.arb line 16).
            Element empty = Elements.Text(() => _noMatch.Get() ? _strings.Get().NoResultsFound : string.Empty);
            tree.SetPartAccessibility(empty.Node, new AccessibilityInfo { Live = SemanticsLive.Polite });
            Element notice = options.NoResults is { } hold ? hold(empty) : empty;
            _ = Effect.Create(() => ThemeLayout.Show(notice, _noMatch.Get()));
            if (!options.Search)
            {
                return Column(notice, list);
            }

            var named = new SearchFieldOptions { FieldMade = NameSearch };
            Element search = options.SearchField is { } make ? make(_query, named) : SearchField(_query, named);
            return Column(search, notice, list);
        }

        // Names the search field by the window's strings (Flutter's searchFieldLabel, material_en.arb line 437).
        private void NameSearch(Element field)
        {
            UiTree tree = field.Tree!;
            NodeHandle node = field.Node;
            _ = Effect.Create(() =>
            {
                string name = _strings.Get().SearchFieldLabel;
                AccessibilityInfo own = tree.PartAccessibilityOf(node) ?? Roles.Edit;
                tree.SetPartAccessibility(node, own with { Name = name });
            });
        }

        // The query or the app's list changed: the shown items follow. A new list of the app's is taken whole; a new query, over the
        // same items, splices only the runs of items it shows or hides, so that a word that keeps the matches writes nothing.
        private void Filter()
        {
            string query = _query.Get();
            IReadOnlyList<PropertyItem> list;
            if (spliced is not null)
            {
                // The list signal's own splices come to Spliced; the effect reads the query alone, and takes the items once.
                list = spliced;
                if (!ReferenceEquals(_read, spliced))
                {
                    (_read, _queryRead) = (spliced, query);
                    TakeAll(list, query);
                    return;
                }
            }
            else
            {
                list = items.Get();
                ulong version = items is ReactiveNode node ? node.Version : 0;
                if (!ReferenceEquals(list, _read) || version != _readVersion)
                {
                    (_read, _readVersion, _queryRead) = (list, version, query);
                    TakeAll(list, query);
                    return;
                }
            }

            if (ReferenceEquals(query, _queryRead))
            {
                return;
            }

            _queryRead = query;
            Refilter(list, query);
        }

        // Shows the matching items of a list, in place of the items shown.
        private void TakeAll(IReadOnlyList<PropertyItem> list, string query)
        {
            bool all = IsBlankQuery(query);
            int count = list.Count;
            Grow(count);
            int shown = 0;
            for (int i = 0; i < count; i++)
            {
                PropertyItem item = list[i];
                bool on = all || PropertyMatches(item, query);
                _flags[i] = on;
                if (on)
                {
                    _buffer[shown++] = item;
                }
            }

            _allShown = all;
            try
            {
                _shown.Set(_buffer.AsSpan(0, shown));
            }
            catch (InvalidOperationException exception)
            {
                // Two items of one key: the grid keeps what it showed, as the list's own Set leaves it unchanged, and takes the next
                // change of the items or the query whole.
                _read = null;
                ErrorReporting.Report(exception, ExceptionSource.Effect);
                return;
            }
            finally
            {
                Array.Clear(_buffer, 0, shown);
            }

            _noMatch.Set(!all && _shown.Count == 0);
        }

        // Compares each item with a new query and splices the runs of items between two that stay as they are: in a run, the shown
        // items that no longer match go, and the hidden ones that match come, in their order.
        private void Refilter(IReadOnlyList<PropertyItem> list, string query)
        {
            bool all = IsBlankQuery(query);
            int count = list.Count;
            Grow(count);
            ReactiveRuntime.EnterBatch();
            try
            {
                int at = 0;
                int removing = 0;
                int inserting = 0;
                for (int i = 0; i < count; i++)
                {
                    PropertyItem item = list[i];
                    bool was = _allShown || _flags[i];
                    bool now = all || PropertyMatches(item, query);
                    _flags[i] = now;
                    if (was && now)
                    {
                        at = SpliceRun(at, ref removing, ref inserting) + 1;
                    }
                    else if (was)
                    {
                        removing++;
                    }
                    else if (now)
                    {
                        _buffer[inserting++] = item;
                    }
                }

                _ = SpliceRun(at, ref removing, ref inserting);
                _allShown = all;
                _noMatch.Set(!all && _shown.Count == 0);
            }
            finally
            {
                ReactiveRuntime.ExitBatch();
            }
        }

        // Splices one run of the shown list at an index, and returns the index after the items it inserted.
        private int SpliceRun(int at, ref int removing, ref int inserting)
        {
            if (removing == 0 && inserting == 0)
            {
                return at;
            }

            _shown.Splice(at, removing, _buffer.AsSpan(0, inserting));
            Array.Clear(_buffer, 0, inserting);
            int next = at + inserting;
            (removing, inserting) = (0, 0);
            return next;
        }

        private void Grow(int count)
        {
            if (_flags.Length < count)
            {
                int length = Math.Max(count, _flags.Length * 2);
                Array.Resize(ref _flags, length);
                Array.Resize(ref _buffer, length);
            }
        }

        /// <inheritdoc/>
        void IListSpliceListener.Removing(int start, int count) { }

        /// <inheritdoc/>
        void IListSpliceListener.Inserted(int start, int count) { }

        /// <inheritdoc/>
        void IListSpliceListener.Spliced(int start, int removed, int inserted)
        {
            // A splice of the app's list signal: with every item shown, the same splice of the shown list, in proportion to its rows;
            // while a query hides items, the shown items of the range go and the new ones that match come, in proportion to the items.
            ListSignal<PropertyItem, TKey> source = spliced!;
            int count = source.Count;
            Grow(count + removed);
            ListSignal<PropertyItem, TKey>.Reader reader = inserted > 0 ? source.From(start) : default;
            if (_allShown)
            {
                for (int i = 0; i < inserted; i++)
                {
                    _ = reader.Next(out _buffer[i]);
                }

                _shown.Splice(start, removed, _buffer.AsSpan(0, inserted));
                Array.Clear(_buffer, 0, inserted);
                return;
            }

            int at = 0;
            for (int i = 0; i < start; i++)
            {
                at += _flags[i] ? 1 : 0;
            }

            int gone = 0;
            for (int i = start; i < start + removed; i++)
            {
                gone += _flags[i] ? 1 : 0;
            }

            // The flags after the range move to their new places, the old length being count - inserted + removed.
            int after = count - inserted - start;
            Array.Copy(_flags, start + removed, _flags, start + inserted, after);
            string query = _queryRead;
            int coming = 0;
            for (int i = 0; i < inserted; i++)
            {
                _ = reader.Next(out PropertyItem item);
                bool on = PropertyMatches(item, query);
                _flags[start + i] = on;
                if (on)
                {
                    _buffer[coming++] = item;
                }
            }

            _shown.Splice(at, gone, _buffer.AsSpan(0, coming));
            Array.Clear(_buffer, 0, coming);
            _noMatch.Set(_shown.Count == 0);
        }

        // One item's row: its name and its "Reset to default" button, its description, and its editor, laid out in a row; a field
        // names the editor by the name and describes it by the description. The button is made only while the item has a Reset (the
        // owner's decision on PR #1496's question 13): an item that gains one makes it, and one that loses it disposes it.
        private Element Row(ListRowLook<PropertyItem> look)
        {
            IReadOnlySignal<PropertyItem> item = look.Item;
            PropertyItem first = item.Get();
            Element name = Elements.Text(() => item.Get().Name);
            Element description = Elements.Text(() => item.Get().Description ?? string.Empty);
            UiTree tree = name.Tree!;
            _ = Effect.Create(() => ThemeLayout.Show(description, item.Get().Description is not null));
            Element reset = Show(Computed.Create(() => item.Get().Reset is not null), () => ResetButton(item));
            Func<PropertyRowLook, Element>? lay = options.Row;
            Element field = Field(
                name,
                first.Editor,
                new FieldOptions
                {
                    Help = description,
                    Layout = parts =>
                        lay is null
                            ? Lay(parts, reset, tree)
                            : lay(new PropertyRowLook(item, parts.Label!.Value, reset, parts.Help!.Value, parts.Message, parts.Control)),
                }
            );
            return Box(field);
        }

        // The row's parts in a row: the name with its button after it and the description below them, then the editor, at the end.
        private static Element Lay(FieldParts parts, Element reset, UiTree tree)
        {
            Element title = Elements.Row(parts.Label!.Value, reset).AlignItems(AlignItems.Center);
            Element text = parts.Message is { } message ? Column(title, parts.Help!.Value, message) : Column(title, parts.Help!.Value);
            tree.SetStyle(text.Node, tree.Nodes.GetRef(text.Node).Layout.Style with { FlexGrow = 1, MinWidth = Length.Px(0) });
            return Elements.Row(text, parts.Control).AlignItems(AlignItems.Center);
        }

        // The "Reset to default" button of an item with a Reset: named and shown as a tooltip in the window's language, shown while
        // the value is not the default, and, when it hides, it gives the focus it had to the item's editor (the owner's decision on PR
        // #1496's question 6). An item that loses its Reset hides the button here, which gives the focus away, before the row
        // disposes it.
        private Element ResetButton(IReadOnlySignal<PropertyItem> item)
        {
            Element button = Button(Box(), () => item.Get().Reset?.Invoke());
            UiTree tree = button.Tree!;
            NodeHandle node = button.Node;
            _ = Effect.Create(() => tree.SetPartAccessibility(node, Roles.Button with { Name = _strings.Get().ResetToDefaultLabel }));
            _ = Effect.Create(() =>
            {
                PropertyItem now = item.Get();
                bool shows = now.Reset is not null && !(now.IsDefault?.Get() ?? false);
                if (!shows && tree.Focus.Focused == node)
                {
                    FocusEditor(tree, node);
                }

                _ = ThemeLayout.Show(button, shows);
            });
            _ = button.Tooltip(() => Elements.Text(() => _strings.Get().ResetToDefaultLabel));
            return options.ResetButton is { } dress ? dress(button) : button;
        }

        // Gives the focus of a button that hides to the first node of its row, after it, that takes the focus: the editor.
        private static void FocusEditor(UiTree tree, NodeHandle button)
        {
            NodeHandle row = button;
            while (!tree.Nodes.GetRef(row).Parent.IsNone && tree.VirtualHostOf(tree.Nodes.GetRef(row).Parent) is null)
            {
                row = tree.Nodes.GetRef(row).Parent;
            }

            bool passed = false;
            NodeHandle at = row;
            while (!at.IsNone)
            {
                if (at == button)
                {
                    passed = true;
                }
                else if (passed && tree.Focus.CanFocus(at) && tree.Nodes.GetRef(at).Input is { TabStop: true })
                {
                    _ = tree.Focus.Focus(at);
                    return;
                }

                at = NextIn(tree, at, row);
            }
        }

        // The next node after a node in the order of a subtree's walk, or none past its end.
        private static NodeHandle NextIn(UiTree tree, NodeHandle node, NodeHandle root)
        {
            ref UiNode n = ref tree.Nodes.GetRef(node);
            if (!n.FirstChild.IsNone)
            {
                return n.FirstChild;
            }

            for (NodeHandle at = node; at != root; at = tree.Nodes.GetRef(at).Parent)
            {
                NodeHandle next = tree.Nodes.GetRef(at).NextSibling;
                if (!next.IsNone)
                {
                    return next;
                }
            }

            return default;
        }
    }

    // The list of a property grid: a list box with groups, by the items' categories, whose rows take no focus and no keys, and which
    // holds no stop of Tab: the editors in its rows are the stops.
    private sealed class PropertyListState<TKey>(
        ListSignal<PropertyItem, ShownKey<TKey>> shown,
        SelectionModel<ShownKey<TKey>> selection,
        Func<ListRowLook<PropertyItem>, Element> look,
        Func<string, Element> header,
        ListBoxOptions<PropertyItem, ShownKey<TKey>> settings
    ) : GroupedListBoxState<PropertyItem, ShownKey<TKey>, string>(shown, shown.Key, selection, look, CategoryOf, header, settings)
        where TKey : notnull
    {
        private static readonly Func<PropertyItem, string> CategoryOf = static item => item.Category;

        protected override bool RowsTakeFocus => false;

        protected override bool TakesTab => false;
    }

    // The key of a shown item: the app's key, in a type of the grid's own.
    private readonly struct ShownKey<TKey>(TKey key) : IEquatable<ShownKey<TKey>>
        where TKey : notnull
    {
        private readonly TKey _key = key;

        public bool Equals(ShownKey<TKey> other) => EqualityComparer<TKey>.Default.Equals(_key, other._key);

        public override bool Equals(object? obj) => obj is ShownKey<TKey> other && Equals(other);

        public override int GetHashCode() => EqualityComparer<TKey>.Default.GetHashCode(_key);

        public override string ToString() => _key.ToString() ?? string.Empty;
    }
}
