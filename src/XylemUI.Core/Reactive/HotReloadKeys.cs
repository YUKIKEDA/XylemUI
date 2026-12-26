using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// The keys of the signals a hot reload keeps (design §2.13, "ホットリロード", row H1a): the key of each scope, the signals made in
/// the live tree by key, and, while a rebuild runs, the signals of the tree it replaces. Everything here is made only while
/// <see cref="KeptSignals.IsActive"/>; a NativeAOT publish leaves it out.
/// </summary>
/// <remarks>
/// <para>
/// A scope's key is its parent's key and a mark (design §2.13, the table of scope keys): a window's root takes the window's serial
/// number, a part of <c>Show</c> its branch, a row of <c>For</c> its item's key, and any other scope its maker's name and the number
/// of live scopes of that name beside it. An effect's scope has no key: a signal made in it is not kept, and the scopes under it
/// take the key of the nearest keyed scope above it.
/// </para>
/// <para>
/// Outside a rebuild a signal is never given twice: each call makes a new one and records it. A rebuild (<see cref="BeginRebuild"/>)
/// moves the recorded signals aside; a call of the new tree takes the one of its key, once, and the ones nobody took are dropped
/// when it ends (<see cref="EndRebuild"/>).
/// </para>
/// </remarks>
internal static class HotReloadKeys
{
    // The kinds of the marks the makers of scopes give.
    private const string WindowKind = "window";

    private static readonly Dictionary<ScopeRef, KeyedScope> Scopes = [];
    private static Dictionary<SignalKey, Kept> _live = [];
    private static Dictionary<SignalKey, Kept>? _previous;

    // The live table as it was when the rebuild began, for a rebuild that fails and keeps the trees that were (design §2.13, "作り直しで
    // 例外が出た時").
    private static Dictionary<SignalKey, Kept>? _saved;

    // How to give each state the app holds, which a node of a new tree took from a node of an old one, back to that node, when the
    // rebuild fails (design §2.13, "作り直しで例外が出た時").
    private static List<Action>? _moves;
    private static Mark _next;
    private static int _windows;
    private static int _trees;

    /// <summary>
    /// Gets the number of the tree being made, or made last: 0 for the first, one more at each rebuild; 0 while signals are not kept.
    /// An object that one part of a tree may hold, given to the app's code outside the root, records it when a part takes it.
    /// </summary>
    internal static int TreeNumber => KeptSignals.IsActive ? _trees : 0;

    /// <summary>
    /// Gets the number of scopes that have a key, for the tests.
    /// </summary>
    internal static int KeyedScopeCount => Scopes.Count;

    /// <summary>
    /// Gets the number of signals recorded in the live tree, for the tests.
    /// </summary>
    internal static int LiveCount => _live.Count;

    /// <summary>
    /// Gets the call names of the signals recorded in the live tree, for the tests.
    /// </summary>
    /// <returns>The names, one for each signal.</returns>
    internal static List<string> LiveCalls()
    {
        var calls = new List<string>(_live.Count);
        foreach (SignalKey key in _live.Keys)
        {
            calls.Add(key.Call);
        }

        return calls;
    }

    /// <summary>
    /// Forgets every key and signal, and the mark not taken yet, for the tests: a scope made while signals were kept and freed
    /// after is not forgotten by itself.
    /// </summary>
    internal static void Clear()
    {
        Scopes.Clear();
        _live.Clear();
        _previous = null;
        _saved = null;
        _moves = null;
        _trees = 0;
        _next = default;
    }

    /// <summary>
    /// Returns the next window's serial number: from 1 in the order the windows open, never used again.
    /// </summary>
    /// <returns>The serial number.</returns>
    internal static int TakeWindowSerial() => ++_windows;

    /// <summary>
    /// Marks the next scope made as a window's root with the window's serial number. The window's core calls it right before it
    /// makes the root scope.
    /// </summary>
    /// <param name="serial">The window's serial number, from 1 in the app, never used again.</param>
    internal static void NextIsWindow(int serial) => _next = new Mark(WindowKind, serial, null);

    /// <summary>
    /// Marks the next scope made as a part of <c>Show</c>, with its branch.
    /// </summary>
    /// <param name="fallback">Whether the part is the fallback, the false state's.</param>
    internal static void NextIsShowPart(bool fallback) => _next = new Mark("Show part", fallback ? 1 : 0, null);

    /// <summary>
    /// Marks the next scope made as a row of a list, with its item's key.
    /// </summary>
    /// <param name="kind">The maker's name of the row's scope.</param>
    /// <param name="item">The item's key, compared with <see cref="object.Equals(object?)"/>.</param>
    /// <param name="copy">The copy of the items the row is in: 0, but for a looping list's ring, which holds whole copies.</param>
    internal static void NextIsRow(string kind, object item, int copy) => _next = new Mark(kind, copy, item);

    /// <summary>
    /// Gives a scope just made its key, from the mark its maker gave or from its name among the scopes of the same keyed scope
    /// above. Called by <see cref="Scope"/> for every scope that is not an effect's, while signals are kept.
    /// </summary>
    /// <param name="scope">The scope, already linked under its parent.</param>
    /// <param name="parent">Its parent; <see langword="default"/> for a root.</param>
    /// <param name="owner">Its maker's name.</param>
    internal static void Made(ScopeRef scope, ScopeRef parent, string owner)
    {
        Mark mark = _next;
        _next = default;
        if (mark.Kind == WindowKind)
        {
            Scopes[scope] = new KeyedScope(new ScopeKey(null, WindowKind, mark.Number, null), null, null);
            return;
        }

        if (KeyedAbove(parent) is not { } above)
        {
            return;
        }

        if (mark.Kind is { } kind)
        {
            Scopes[scope] = new KeyedScope(new ScopeKey(above.Key, kind, mark.Number, mark.Item), above, null);
            return;
        }

        int number = above.TakeOrdinal(owner);
        Scopes[scope] = new KeyedScope(new ScopeKey(above.Key, owner, number, null), above, owner);
    }

    /// <summary>
    /// Forgets a scope that is being freed, its ordinal among its kind, and the signals it recorded in the live tree: a removed
    /// row's signals are dropped.
    /// </summary>
    /// <param name="scope">The scope.</param>
    internal static void Freed(ScopeRef scope)
    {
        if (!Scopes.Remove(scope, out KeyedScope? keyed))
        {
            return;
        }

        if (keyed.OrdinalKind is { } kind)
        {
            keyed.Above!.ReturnOrdinal(kind, keyed.Key.Number);
        }

        if (keyed.Signals is not { } signals)
        {
            return;
        }

        foreach (SignalKey key in signals)
        {
            if (_live.TryGetValue(key, out Kept kept) && kept.Owner == scope)
            {
                _ = _live.Remove(key);
            }
        }
    }

    /// <summary>
    /// Starts a rebuild: the signals of the live tree are moved aside, for the calls of the new tree to take.
    /// </summary>
    internal static void BeginRebuild()
    {
        _saved = new Dictionary<SignalKey, Kept>(_live);
        _moves = null;
        _previous = _live;
        _live = [];
        _trees++;
    }

    /// <summary>
    /// Tells whether a part of the tree being made may take an object that one part may hold from the part that holds it: only while a
    /// rebuild makes a new tree, from a part of an older tree, which the rebuild replaces (design §2.13, "窓の外でアプリが持つ物"). Two
    /// parts of the same tree still may not.
    /// </summary>
    /// <param name="heldIn">The <see cref="TreeNumber"/> of the tree whose part holds it.</param>
    /// <returns>Whether the new part takes it.</returns>
    internal static bool TakesOver(int heldIn) => KeptSignals.IsActive && _previous is not null && heldIn != _trees;

    /// <summary>
    /// Ends a rebuild: the signals of the tree before that no call took are dropped.
    /// </summary>
    internal static void EndRebuild()
    {
        _previous = null;
        _saved = null;
        _moves = null;
    }

    /// <summary>
    /// Notes, while a rebuild makes new trees, how to give a state the app holds back to the node of the old tree it left: the
    /// scroll, a layout size, the overflow, the trimmed text, a virtualized list (design §2.13, "作り直しで例外が出た時").
    /// </summary>
    /// <param name="back">Gives the state back, when the node it left is alive.</param>
    internal static void NoteMove(Action back)
    {
        if (IsRebuilding)
        {
            (_moves ??= []).Add(back);
        }
    }

    /// <summary>
    /// Gives the states the app holds back to the nodes of the old trees, the last move first, after a failed rebuild disposed the
    /// new trees.
    /// </summary>
    internal static void UndoMoves()
    {
        List<Action>? moves = _moves;
        _moves = null;
        if (moves is null)
        {
            return;
        }

        for (int i = moves.Count - 1; i >= 0; i--)
        {
            moves[i]();
        }
    }

    /// <summary>
    /// Ends a rebuild that failed: the live table is the one before it, whose trees stay. The caller disposes the new trees' scopes
    /// after this, and their signals, taken from the old trees, stay in the table under the old trees' scopes.
    /// </summary>
    internal static void AbortRebuild()
    {
        _live = _saved!;
        _previous = null;
        _saved = null;
    }

    /// <summary>
    /// Gets a value indicating whether a rebuild is making new trees: the root function's exception then fails the rebuild, instead of becoming the
    /// root's error node (design §2.13, "作り直しで例外が出た時"). Always <see langword="false"/> under NativeAOT.
    /// </summary>
    internal static bool IsRebuilding => KeptSignals.IsActive && _previous is not null;

    /// <summary>
    /// Finds the key of a call in the current scope, counts it, and takes the signal the tree before a rebuild made at that key.
    /// </summary>
    /// <param name="call">The call's name.</param>
    /// <param name="key">The key; <see langword="default"/> when the current scope has none.</param>
    /// <param name="kept">The signal of the key from the tree before; <see langword="null"/> when there is none.</param>
    /// <returns>Whether a signal was taken.</returns>
    internal static bool TakeKept(string call, out SignalKey key, out object? kept)
    {
        kept = null;
        ScopeRef current = Scope.CurrentRef;
        if (current.IsNone || !Scopes.TryGetValue(current, out KeyedScope? scope))
        {
            key = default;
            return false;
        }

        key = new SignalKey(current, scope.Key, call, scope.Count(call));
        if (_previous is { } previous && previous.Remove(key, out Kept found))
        {
            kept = found.Signal;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Records a signal in the live tree under its key; a call with no key records nothing. A second signal of the same key, made
    /// beside the first, is not recorded.
    /// </summary>
    /// <param name="key">The key, from <see cref="TakeKept"/>.</param>
    /// <param name="signal">The signal.</param>
    internal static void Keep(SignalKey key, object signal)
    {
        if (key.Scope is null || !Scopes.TryGetValue(key.Owner, out KeyedScope? scope) || !_live.TryAdd(key, new Kept(signal, key.Owner)))
        {
            return;
        }

        (scope.Signals ??= []).Add(key);
    }

    /// <summary>
    /// Tells whether two scopes have equal keys: one of a tree and the one a rebuild makes in its place.
    /// </summary>
    /// <param name="first">A scope.</param>
    /// <param name="second">Another scope.</param>
    /// <returns>Whether both have a key and the keys are equal.</returns>
    internal static bool HaveSameKey(ScopeRef first, ScopeRef second) =>
        Scopes.TryGetValue(first, out KeyedScope? one) && Scopes.TryGetValue(second, out KeyedScope? other) && one.Key.Equals(other.Key);

    /// <summary>
    /// Returns a scope's key, for the tests; <see langword="null"/> when it has none.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The key's text.</returns>
    internal static string? KeyOf(ScopeRef scope) => Scopes.TryGetValue(scope, out KeyedScope? keyed) ? keyed.Key.ToString() : null;

    // The nearest scope above that has a key; effects' scopes have none and are passed over.
    private static KeyedScope? KeyedAbove(ScopeRef parent)
    {
        ScopeRef at = parent;
        while (!at.IsNone && Scope.IsAlive(at))
        {
            if (Scopes.TryGetValue(at, out KeyedScope? keyed))
            {
                return keyed;
            }

            at = Scope.Get(at).Parent;
        }

        return null;
    }

    /// <summary>
    /// The key of a signal: the scope's key, the call's name, and how many signals of that name the scope made before. The scope
    /// that recorded it goes with it and is not compared.
    /// </summary>
    /// <param name="owner">The scope that made the signal.</param>
    /// <param name="scope">The scope's key; <see langword="null"/> for a call with no key.</param>
    /// <param name="call">The call's name.</param>
    /// <param name="count">How many signals of the name the scope made before.</param>
    internal readonly struct SignalKey(ScopeRef owner, ScopeKey? scope, string call, int count) : IEquatable<SignalKey>
    {
        /// <summary>Gets the scope that made the signal.</summary>
        internal ScopeRef Owner { get; } = owner;

        /// <summary>Gets the scope's key; <see langword="null"/> for a call with no key.</summary>
        internal ScopeKey? Scope { get; } = scope;

        /// <summary>Gets the call's name.</summary>
        internal string Call { get; } = call;

        /// <summary>Gets how many signals of the name the scope made before.</summary>
        internal int Count { get; } = count;

        /// <inheritdoc/>
        public bool Equals(SignalKey other) =>
            Count == other.Count && string.Equals(Call, other.Call, StringComparison.Ordinal) && Equals(Scope, other.Scope);

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is SignalKey other && Equals(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(Scope, StringComparer.Ordinal.GetHashCode(Call ?? string.Empty), Count);
    }

    /// <summary>
    /// The key of a scope: its parent's key and its mark (a kind, a number, and an item's key).
    /// </summary>
    internal sealed class ScopeKey : IEquatable<ScopeKey>
    {
        private readonly int _hash;

        /// <summary>
        /// Initializes a new instance of the <see cref="ScopeKey"/> class.
        /// </summary>
        /// <param name="parent">The parent's key; <see langword="null"/> for a window's root.</param>
        /// <param name="kind">The mark's kind.</param>
        /// <param name="number">The mark's number: the window's serial, the branch, or the place among siblings.</param>
        /// <param name="item">The item's key of a row; <see langword="null"/> otherwise.</param>
        internal ScopeKey(ScopeKey? parent, string kind, int number, object? item)
        {
            Parent = parent;
            Kind = kind;
            Number = number;
            Item = item;
            _hash = HashCode.Combine(parent, StringComparer.Ordinal.GetHashCode(kind), number, item);
        }

        /// <summary>Gets the parent's key.</summary>
        internal ScopeKey? Parent { get; }

        /// <summary>Gets the mark's kind.</summary>
        internal string Kind { get; }

        /// <summary>Gets the mark's number.</summary>
        internal int Number { get; }

        /// <summary>Gets the item's key of a row.</summary>
        internal object? Item { get; }

        /// <inheritdoc/>
        public bool Equals(ScopeKey? other)
        {
            ScopeKey? a = this;
            ScopeKey? b = other;
            while (a is not null && b is not null)
            {
                if (ReferenceEquals(a, b))
                {
                    return true;
                }

                if (a._hash != b._hash || a.Number != b.Number || !string.Equals(a.Kind, b.Kind, StringComparison.Ordinal) || !Equals(a.Item, b.Item))
                {
                    return false;
                }

                a = a.Parent;
                b = b.Parent;
            }

            return a is null && b is null;
        }

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is ScopeKey other && Equals(other);

        /// <inheritdoc/>
        public override int GetHashCode() => _hash;

        /// <inheritdoc/>
        public override string ToString()
        {
            string mark = Item is null ? $"{Kind}#{Number}" : $"{Kind}[{Item}]#{Number}";
            return Parent is null ? mark : Parent + "/" + mark;
        }
    }

    // The signal recorded at a key, and the scope that made it.
    private readonly record struct Kept(object Signal, ScopeRef Owner)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Kept";
            }

            var text = RecordText.Begin("Kept");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    // A mark a maker gives the next scope; a null kind is none.
    private readonly record struct Mark(string? Kind, int Number, object? Item)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Mark";
            }

            var text = RecordText.Begin("Mark");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    // A keyed scope: its key, the keyed scope above and the kind it holds an ordinal of there, the number of the signals of each
    // call name it made, the keys it recorded, and the ordinals its keyed scopes below hold, by kind.
    private sealed class KeyedScope(ScopeKey key, KeyedScope? above, string? ordinalKind)
    {
        private Dictionary<string, int>? _counts;
        private Dictionary<string, List<int>>? _ordinals;

        internal ScopeKey Key { get; } = key;

        internal KeyedScope? Above { get; } = above;

        internal string? OrdinalKind { get; } = ordinalKind;

        internal List<SignalKey>? Signals { get; set; }

        internal int Count(string call)
        {
            _counts ??= new Dictionary<string, int>(StringComparer.Ordinal);
            _counts.TryGetValue(call, out int count);
            _counts[call] = count + 1;
            return count;
        }

        // The smallest ordinal of the kind that no live scope below holds: scopes made in order take 0, 1, 2, and one made again
        // after its scope was disposed (a popup opened again) takes its number back.
        internal int TakeOrdinal(string kind)
        {
            _ordinals ??= new Dictionary<string, List<int>>(StringComparer.Ordinal);
            if (!_ordinals.TryGetValue(kind, out List<int>? held))
            {
                held = [];
                _ordinals[kind] = held;
            }

            int number = 0;
            while (held.Contains(number))
            {
                number++;
            }

            held.Add(number);
            return number;
        }

        internal void ReturnOrdinal(string kind, int number)
        {
            if (_ordinals is not null && _ordinals.TryGetValue(kind, out List<int>? held))
            {
                _ = held.Remove(number);
            }
        }
    }
}
