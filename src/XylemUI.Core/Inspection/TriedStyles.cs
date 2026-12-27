using System.Diagnostics.CodeAnalysis;

namespace XylemUI;

/// <summary>
/// The values of the layout and the look that the developer tools try on a tree's nodes in place of the app's (design §12.6, "動いている
/// アプリの値を変えて試す"). The tree's setters hand each value of the app to <see cref="Keep"/>, which keeps it and returns the one to
/// show; the layout and the draw stage read the node as ever.
/// </summary>
internal sealed class TriedStyles
{
    private static bool _active;

    private readonly Dictionary<(NodeHandle Node, StyleSlot Slot), Slot> _slots = [];

    // The slots of a node, so that a node that goes looks for none it does not have.
    private readonly Dictionary<NodeHandle, int> _nodes = [];

    /// <summary>
    /// Gets a value indicating whether values may be tried: while the developer tools run. A field, since each write of a value reads it.
    /// </summary>
    [FeatureSwitchDefinition(DevToolsSupport.SwitchName)]
    internal static bool IsActive => _active;

    /// <summary>
    /// Gets the number of values that are tried now.
    /// </summary>
    internal int Count { get; private set; }

    /// <summary>
    /// Sets whether values may be tried.
    /// </summary>
    /// <param name="on">Whether they may.</param>
    internal static void SetActive(bool on) => _active = on;

    /// <summary>
    /// Tries a value: puts a change over what the app wrote. The caller then writes <paramref name="app"/> through the tree's setter.
    /// </summary>
    /// <typeparam name="T">The type of what the setter takes.</typeparam>
    /// <param name="node">The node.</param>
    /// <param name="slot">What the setter writes.</param>
    /// <param name="name">The value's name: a slot can have several, as the layout has its padding and its width.</param>
    /// <param name="change">Lays the tried value over the app's.</param>
    /// <param name="app">What the app wrote last: what the node has, when nothing is tried in the slot yet.</param>
    internal void Set<T>(NodeHandle node, StyleSlot slot, string name, Func<T, T> change, T app)
    {
        if (!_slots.TryGetValue((node, slot), out Slot? found))
        {
            found = new Slot<T>(app);
            _slots.Add((node, slot), found);
            _nodes[node] = _nodes.GetValueOrDefault(node) + 1;
        }

        Count += ((Slot<T>)found).Set(name, change) ? 1 : 0;
    }

    /// <summary>
    /// Takes a tried value away. The caller then writes the app's value through the tree's setter.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="slot">What the setter writes.</param>
    /// <param name="name">The value's name.</param>
    /// <returns>Whether there was one.</returns>
    internal bool Unset(NodeHandle node, StyleSlot slot, string name)
    {
        if (!_slots.TryGetValue((node, slot), out Slot? found) || !found.Unset(name))
        {
            return false;
        }

        Count--;
        if (found.Count == 0)
        {
            _ = _slots.Remove((node, slot));
            int left = _nodes[node] - 1;
            if (left == 0)
            {
                _ = _nodes.Remove(node);
            }
            else
            {
                _nodes[node] = left;
            }
        }

        return true;
    }

    /// <summary>
    /// Keeps a value that the app writes, and returns what the node shows.
    /// </summary>
    /// <typeparam name="T">The type of what the setter takes.</typeparam>
    /// <param name="node">The node.</param>
    /// <param name="slot">What the setter writes.</param>
    /// <param name="app">The app's value.</param>
    /// <returns>The app's value with the tried ones laid over it.</returns>
    internal T Keep<T>(NodeHandle node, StyleSlot slot, T app)
    {
        if (Count == 0 || !_slots.TryGetValue((node, slot), out Slot? found))
        {
            return app;
        }

        var kept = (Slot<T>)found;
        kept.App = app;
        return kept.Shown();
    }

    /// <summary>
    /// Finds what the app wrote in a slot that has a tried value.
    /// </summary>
    /// <typeparam name="T">The type of what the setter takes.</typeparam>
    /// <param name="node">The node.</param>
    /// <param name="slot">What the setter writes.</param>
    /// <returns>Where the app's value is, or <see langword="null"/> when nothing is tried there: the node has it.</returns>
    internal Slot<T>? Find<T>(NodeHandle node, StyleSlot slot) =>
        Count > 0 && _slots.TryGetValue((node, slot), out Slot? found) ? (Slot<T>)found : null;

    /// <summary>
    /// Forgets the values of a node that is freed.
    /// </summary>
    /// <param name="node">The node.</param>
    internal void Forget(NodeHandle node)
    {
        if (!_nodes.Remove(node))
        {
            return;
        }

        for (StyleSlot slot = 0; slot <= StyleSlot.Last; slot++)
        {
            if (_slots.Remove((node, slot), out Slot? found))
            {
                Count -= found.Count;
            }
        }
    }

    /// <summary>
    /// The tried values over one value of the app.
    /// </summary>
    internal abstract class Slot
    {
        /// <summary>
        /// Gets the number of the tried values.
        /// </summary>
        internal abstract int Count { get; }

        /// <summary>
        /// Takes a tried value away.
        /// </summary>
        /// <param name="name">Its name.</param>
        /// <returns>Whether there was one.</returns>
        internal abstract bool Unset(string name);
    }

    /// <summary>
    /// The tried values over one value of the app, with that value.
    /// </summary>
    /// <typeparam name="T">The value's type.</typeparam>
    /// <param name="app">The app's value.</param>
    internal sealed class Slot<T>(T app) : Slot
    {
        private readonly List<(string Name, Func<T, T> Change)> _changes = [];

        /// <summary>
        /// The value the app wrote last. A field, so that a reader of the layout's style takes no copy of it.
        /// </summary>
        internal T App = app;

        /// <inheritdoc/>
        internal override int Count => _changes.Count;

        /// <summary>
        /// Lays a tried value over the others, in the place of the one with its name: of two values that write the same field, as the width
        /// in pixels and as a share of the parent's do, the one tried last shows.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <param name="change">Lays it over the app's value.</param>
        /// <returns>Whether there was none with its name.</returns>
        internal bool Set(string name, Func<T, T> change)
        {
            bool replaced = Unset(name);
            _changes.Add((name, change));
            return !replaced;
        }

        /// <inheritdoc/>
        internal override bool Unset(string name) => _changes.RemoveAll(one => one.Name == name) > 0;

        /// <summary>
        /// Returns the app's value with the tried ones laid over it.
        /// </summary>
        /// <returns>The value to show.</returns>
        internal T Shown()
        {
            T shown = App;
            foreach ((_, Func<T, T> change) in _changes)
            {
                shown = change(shown);
            }

            return shown;
        }
    }
}
