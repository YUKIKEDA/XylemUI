namespace XylemUI;

/// <summary>
/// The values that are tried on the app now, and the parts that show them: a part that is made again takes its values again, and a value
/// that no longer fits the app's code is taken away (design §12.6, "動いているアプリの値を変えて試す"). It runs on the UI thread.
/// </summary>
/// <param name="windows">Returns the app's open windows.</param>
internal sealed class TriedParts(Func<IReadOnlyList<InspectedWindow>> windows)
{
    // Enough for what a hot reload takes away at once; the older ones go first.
    private const int MostDropped = 100;

    // In the order they were tried. One for a single part comes after the one for its line, which it shows over.
    private readonly List<TriedValue> _values = [];

    private readonly List<DroppedValue> _dropped = [];

    /// <summary>
    /// Raised when a value was tried or taken away.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Gets the values that are tried now, in the order they were tried.
    /// </summary>
    /// <returns>The values.</returns>
    public IReadOnlyList<TriedValue> Values()
    {
        IReadOnlyList<InspectedWindow> open = windows();
        _ = _values.RemoveAll(value => !open.Contains(value.Window));
        foreach (TriedValue value in _values)
        {
            value.ForgetFreed();
        }

        return _values;
    }

    /// <summary>
    /// Returns the values that are tried now, part after part, in the order the parts were first changed.
    /// </summary>
    /// <returns>The values of each part, or of all the parts of a line.</returns>
    public IReadOnlyList<IReadOnlyList<TriedValue>> ByPart()
    {
        var parts = new List<IReadOnlyList<TriedValue>>();
        var left = new List<TriedValue>(Values());
        while (left.Count > 0)
        {
            TriedValue first = left[0];
            parts.Add(left.FindAll(first.HasPartOf));
            _ = left.RemoveAll(first.HasPartOf);
        }

        return parts;
    }

    /// <summary>
    /// Returns the values that are tried now, to bring some back later (<see cref="Restore"/>).
    /// </summary>
    /// <returns>A copy.</returns>
    public IReadOnlyList<TriedValue> Snapshot() => [.. Values()];

    /// <summary>
    /// Gets the values that the tools took away by themselves.
    /// </summary>
    public IReadOnlyList<DroppedValue> Dropped => _dropped;

    /// <summary>
    /// Finds the value that a node shows.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="node">The node.</param>
    /// <param name="state">The state whose look it is, or none.</param>
    /// <param name="value">Which value.</param>
    /// <returns>The value, or <see langword="null"/> when none is tried.</returns>
    public TriedValue? Find(InspectedWindow window, NodeHandle node, PseudoState state, StyleValue value) =>
        _values.FindLast(tried => tried.Window == window && tried.State == state && tried.Value == value && tried.Nodes.Contains(node));

    /// <summary>
    /// Tries a value.
    /// </summary>
    /// <param name="tried">The value.</param>
    /// <param name="node">The node it was asked for.</param>
    /// <exception cref="DevToolsException">The node cannot take it; nothing was changed.</exception>
    public void Add(TriedValue tried, NodeHandle node)
    {
        // From the first tried value on: until then each write in the app reads one flag, as with no tools.
        TriedStyles.SetActive(true);
        tried.Show(node);

        // The one before for the same parts, and with all the parts of a line each one's own. Its text lay under the same name, which the new
        // value has taken.
        foreach (TriedValue before in _values.FindAll(value => IsReplacedBy(value, tried)))
        {
            _ = _values.Remove(before);
            foreach (NodeHandle left in before.Nodes)
            {
                if (left != node)
                {
                    _ = before.Value.Undo(before.Window.Core.Tree, left);
                }
            }
        }

        _values.Add(tried);
        UiTree tree = tried.Window.Core.Tree;
        if (tried.ForAll)
        {
            foreach (NodeHandle other in Roots(tried.Window).SelectMany(root => Below(tree, root)).Where(tried.IsPart).ToList())
            {
                ShowOn(tried, other);
            }
        }

        ShowLook(tried, node);
        tried.Window.Core.UiWindow.PartWatcher ??= new Watcher(this, tried.Window);
        Changed?.Invoke();
    }

    /// <summary>
    /// Brings one value of a window back to what was tried before, on every part.
    /// </summary>
    /// <param name="before">What was tried before.</param>
    /// <param name="window">The window.</param>
    /// <param name="state">The state whose look it is, or none.</param>
    /// <param name="value">Which value.</param>
    public void Restore(IReadOnlyList<TriedValue> before, InspectedWindow window, PseudoState state, StyleValue value)
    {
        foreach (TriedValue after in _values.FindAll(tried => IsIt(tried) && !before.Contains(tried)))
        {
            Remove(after);
        }

        for (int i = 0; i < before.Count; i++)
        {
            TriedValue tried = before[i];
            if (!IsIt(tried) || _values.Contains(tried))
            {
                continue;
            }

            // Where it was: one for a single part stays after the one for its line.
            _values.Insert(Math.Min(i, _values.Count), tried);
            tried.ForgetFreed();
            foreach (NodeHandle node in tried.Nodes.ToList())
            {
                ShowOn(tried, node);
            }

            window.Core.UiWindow.PartWatcher ??= new Watcher(this, window);
        }

        Changed?.Invoke();

        bool IsIt(TriedValue tried) => tried.Window == window && tried.State == state && tried.Value == value;
    }

    /// <summary>
    /// Takes a value away: its nodes show the app's again, or, when it was a part's own, the one tried on all the parts of the line.
    /// </summary>
    /// <param name="tried">The value.</param>
    public void Remove(TriedValue tried)
    {
        UiTree tree = tried.Window.Core.Tree;
        _ = _values.Remove(tried);
        tried.ForgetFreed();
        foreach (NodeHandle node in tried.Nodes)
        {
            // Under a part's own value the one of the line is not there to be taken away.
            if (Find(tried.Window, node, tried.State, tried.Value) is { } other)
            {
                if (!tried.ForAll)
                {
                    other.Show(node);
                }

                continue;
            }

            _ = tried.Value.Undo(tree, node);
            if (tried.State != PseudoState.None && !_values.Exists(value => value.State == tried.State && IsOn(value, tried.Window, node)))
            {
                tree.ShowLookOf(node, tried.State, on: false);
            }
        }

        if (!_values.Exists(value => value.Window == tried.Window))
        {
            tried.Window.Core.UiWindow.PartWatcher = null;
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Forgets which values the tools took away by themselves.
    /// </summary>
    public void ForgetDropped()
    {
        _dropped.Clear();
        Changed?.Invoke();
    }

    private static bool IsOn(TriedValue value, InspectedWindow window, NodeHandle node) => value.Window == window && value.Nodes.Contains(node);

    private static bool IsReplacedBy(TriedValue before, TriedValue tried) =>
        before.State == tried.State
        && before.Value == tried.Value
        && (before.HasPartOf(tried) || (tried.ForAll && !before.ForAll && tried.IsOfLine(before)));

    private static IEnumerable<NodeHandle> Roots(InspectedWindow window) =>
        window.Core.UiWindow.Popups.Opened.Select(popup => popup.Root).Prepend(window.Core.RootNode);

    // The node and those below it, in the order of the tree.
    private static IEnumerable<NodeHandle> Below(UiTree tree, NodeHandle top)
    {
        var pending = new Stack<NodeHandle>();
        pending.Push(top);
        while (pending.Count > 0)
        {
            NodeHandle node = pending.Pop();
            yield return node;
            if (node != top && !tree.Nodes.GetRef(node).NextSibling.IsNone)
            {
                pending.Push(tree.Nodes.GetRef(node).NextSibling);
            }

            if (!tree.Nodes.GetRef(node).FirstChild.IsNone)
            {
                pending.Push(tree.Nodes.GetRef(node).FirstChild);
            }
        }
    }

    private static void ShowOn(TriedValue tried, NodeHandle node)
    {
        try
        {
            tried.Show(node);
        }
        catch (DevToolsException)
        {
            // A node of the same line that cannot take the value, as one with other limits, keeps the app's.
            return;
        }

        ShowLook(tried, node);
    }

    // A node shows the look of a state as long as a value of that look is tried on it.
    private static void ShowLook(TriedValue tried, NodeHandle node)
    {
        if (tried.State != PseudoState.None)
        {
            tried.Window.Core.Tree.ShowLookOf(node, tried.State, on: true);
        }
    }

    private void Drop(TriedValue tried, string reason)
    {
        string? app = tried.AppValue();
        Remove(tried);
        if (_dropped.Count == MostDropped)
        {
            _dropped.RemoveAt(0);
        }

        _dropped.Add(new DroppedValue(tried, app, reason));
        Changed?.Invoke();
    }

    // What the parts of one window tell.
    private sealed class Watcher(TriedParts parts, InspectedWindow window) : IPartWatcher
    {
        private readonly UiTree _tree = window.Core.Tree;

        // The values that a node showed when the rebuild began, while it goes on.
        private HashSet<TriedValue>? _shown;

        public void Attached(NodeHandle top)
        {
            // One for a single part waits only while no node of it is in the tree: a part that is moved keeps its node.
            List<TriedValue> wanted = Mine(value => value.ForAll || !value.Nodes.Exists(IsInTree));
            if (wanted.Count == 0)
            {
                return;
            }

            foreach (NodeHandle node in Below(_tree, top).ToList())
            {
                for (int i = 0; i < wanted.Count; i++)
                {
                    TriedValue value = wanted[i];
                    if (value.Nodes.Contains(node) || !value.IsPart(node))
                    {
                        continue;
                    }

                    if (value.IsToCompare && !value.HasSameAppValue(node))
                    {
                        parts.Drop(value, DroppedValue.CodeChanged);
                        wanted.RemoveAt(i--);
                        continue;
                    }

                    value.IsToCompare = false;
                    if (!value.ForAll)
                    {
                        // The node before is on its way out.
                        value.Nodes.Clear();
                        wanted.RemoveAt(i--);
                    }

                    if (_shown is null)
                    {
                        ShowOn(value, node);
                    }
                    else
                    {
                        ShowRebuilt(value, node);
                    }
                }
            }
        }

        public void Leaving(NodeHandle top)
        {
            // A list that is laid out in the rebuild takes its rows out and puts them back; what the app gave before the rebuild stays.
            if (_shown is not null)
            {
                return;
            }

            foreach (TriedValue value in Mine(value => !value.ForAll))
            {
                foreach (NodeHandle node in value.Nodes.FindAll(node => IsInTree(node) && _tree.IsInSubtree(node, top)))
                {
                    value.Remember(node);
                    if (value.Path is { } path && !IsKnown(path))
                    {
                        parts.Drop(value, DroppedValue.NotFound);
                        break;
                    }
                }
            }
        }

        public void ItemsChanged(NodeHandle list, Func<object, bool> has)
        {
            foreach (TriedValue value in Mine(value => value.Path is { IsInRow: true }))
            {
                if (value.Path!.Steps.Any(step => step.Key is { } key && step.List == list && !has(key)))
                {
                    parts.Drop(value, DroppedValue.ItemGone);
                }
            }
        }

        public void Rebuilding()
        {
            _shown = [];
            foreach (TriedValue value in Mine(_ => true))
            {
                if (value.Nodes.Exists(IsInTree))
                {
                    _ = value.Nodes.RemoveAll(node => !IsInTree(node));
                    value.RememberAll();
                    _ = _shown.Add(value);
                }
                else
                {
                    // Not in the tree now, as in a closed dialog: compared when it is made.
                    value.IsToCompare = true;
                }
            }
        }

        public void Rebuilt()
        {
            HashSet<TriedValue> shown = _shown ?? [];
            _shown = null;
            foreach (TriedValue value in Mine(shown.Contains))
            {
                if (value.Nodes.Count > 0)
                {
                    if (value.Nodes.Exists(value.HasSameAppValue))
                    {
                        value.RememberAll();
                    }
                    else
                    {
                        parts.Drop(value, DroppedValue.CodeChanged);
                    }
                }
                else if (value.Path is { IsInRow: true })
                {
                    // Its row may be one that the list has not made yet.
                    value.IsToCompare = true;
                }
                else
                {
                    parts.Drop(value, DroppedValue.NotFound);
                }
            }
        }

        // Without what makes the node known, the values the app gave before stay to be compared once the new root is whole.
        private static void ShowRebuilt(TriedValue value, NodeHandle node)
        {
            try
            {
                value.ShowAgain(node);
            }
            catch (DevToolsException)
            {
                return;
            }

            ShowLook(value, node);
        }

        // A popup whose nodes no line of the app made cannot be told from another: its value would go to the next tooltip.
        private bool IsKnown(PartPath path) => path.HasCall || path.Root == window.Core.UiWindow.Root;

        private bool IsInTree(NodeHandle node) => _tree.Nodes.IsAlive(node) && _tree.HangsFromRoot(node);

        // A copy, since a value may be dropped on the way.
        private List<TriedValue> Mine(Predicate<TriedValue> which)
        {
            List<TriedValue> mine = parts._values.FindAll(value => value.Window == window && which(value));
            mine.ForEach(static value => value.ForgetFreed());
            return mine;
        }
    }
}
