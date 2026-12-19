using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;
using ScopeRef = XylemUI.Handle<XylemUI.ScopeData>;

namespace XylemUI.Primitives;

/// <content>
/// The stack (design §13.1, "The container group").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a stack (design §13.1, "The container group"): a box that shows the child of the selected key alone. A child is made
    /// the first time its key is selected, and kept after: while another key is selected, it is hidden (it takes no room, and the
    /// layout skips it) and the scope it was made in is paused, so that its effects run when it shows again. The stack takes the
    /// size of the child it shows. The child of a key that leaves the items is taken out and its scope disposed: the nodes that scope
    /// owns are freed, and content an outer scope owns is only taken out of the tree, alive. A selected key that no item has shows
    /// nothing. The stack has no look and no role of its own.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the children apart.</typeparam>
    /// <param name="items">The items, one child for each.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selected">The key of the child shown.</param>
    /// <param name="content">Makes a child from its item's signal: a node of the current tree with no parent. A function that throws,
    /// or that returns a node the stack cannot take, is reported, and the child is the error node.</param>
    /// <param name="options">How the child shown changes; at once when <see langword="null"/>.</param>
    /// <returns>The stack's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Stack<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        IReadOnlySignal<TKey> selected,
        Func<IReadOnlySignal<T>, Element> content,
        StackOptions? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(content);
        RequireScope(nameof(Stack));
        return StackState<T, TKey>.Create(items, key, selected, content, options).Element;
    }

    /// <summary>
    /// One stack: the children made so far, the one shown, and the motion between two. A child's panel is a box made in the child's
    /// scope with the content in it; hiding and pausing act on the panel and the scope, never on the content's own nodes, which may
    /// be an outer scope's (design §13.1, "Stack").
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    internal sealed class StackState<T, TKey>
        where TKey : notnull
    {
        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        private readonly IReadOnlySignal<IReadOnlyList<T>> _items;
        private readonly Func<T, TKey> _key;
        private readonly IReadOnlySignal<TKey> _selected;
        private readonly Func<IReadOnlySignal<T>, Element> _content;
        private readonly Dictionary<TKey, Child> _children = [];
        private readonly Dictionary<TKey, int> _indexOf = [];
        private readonly List<Child> _gone = [];
        private readonly string? _maker;
        private ShowMotion? _motion;
        private TimeSpan _delay;
        private Presence? _presence;
        private UiTree _tree = null!;
        private ScopeRef _owner;
        private IReadOnlyList<T>? _list;

        // The child whose panel shows, or leaves while _leaving; the key selected last; whether a child was shown before.
        private Child? _shown;
        private bool _leaving;
        private TKey _target = default!;
        private bool _shownBefore;

        // Whether the next child shown takes the focus (FocusOnNextShow).
        private bool _focusOnShow;

        // The key whose child gives the focus on when it leaves, until the items next change (FocusOnRemovalOf).
        private TKey _leavingFocus = default!;
        private bool _hasLeavingFocus;

        private StackState(
            IReadOnlySignal<IReadOnlyList<T>> items,
            Func<T, TKey> key,
            IReadOnlySignal<TKey> selected,
            Func<IReadOnlySignal<T>, Element> content,
            StackOptions? options
        )
        {
            (_items, _key, _selected, _content) = (items, key, selected, content);
            _motion = options?.Motion;
            _maker = Scope.NameOf(Scope.CurrentRef);
        }

        /// <summary>
        /// Gets the stack's box.
        /// </summary>
        public Element Element { get; private set; }

        /// <summary>
        /// Gets what is told of each panel made, with its key, in the child's scope: a set of tabs names the panel by its tab.
        /// </summary>
        public Action<TKey, Element>? PanelMade { get; private init; }

        /// <summary>
        /// Gets what takes the focus when the next child shown has no node that can (<see cref="FocusOnNextShow"/>).
        /// </summary>
        public Action? FocusFallback { get; private init; }

        /// <summary>
        /// Gets a value indicating whether a child that hides with the focus in it gives the focus to the child shown next, as
        /// <see cref="FocusOnNextShow"/> does, whatever changed the selection: a stepper's content (design §13.1, "Stepper").
        /// </summary>
        public bool FocusFollowsSelection { get; private init; }

        /// <summary>
        /// Gets what gives the motion of each change of the items, from the items before (<see langword="null"/> at the first) and
        /// after: a page stack moves one way to go on and the other to go back (design §13.1, "The page stack", question 11). It is
        /// asked only when the key to show changes, or nothing is shown, so that new items under the same key keep the motion
        /// under way. <see langword="null"/> keeps the motion of the options for every change.
        /// </summary>
        public Func<IReadOnlyList<T>?, IReadOnlyList<T>, ShowMotion?>? MotionOf { get; private init; }

        /// <summary>
        /// Gets what gives, with <see cref="MotionOf"/>, how long the child shown next waits before it enters, wholly out, in each
        /// change of the items: a page stack's page below waits as the page taken off would leave (design §13.1, "The page stack",
        /// "Fluent's look and motion"). <see langword="null"/> enters at once.
        /// </summary>
        public Func<IReadOnlyList<T>?, IReadOnlyList<T>, TimeSpan>? DelayOf { get; private init; }

        /// <summary>
        /// Gets a value indicating whether every child shown takes the focus, as <see cref="FocusOnNextShow"/> makes the next one: a
        /// page stack's page (design §13.1, "The page stack", question 9). The first child shows while the stack is made, before it
        /// is in a window, where no node can take the focus.
        /// </summary>
        public bool FocusOnEveryShow { get; private init; }

        /// <summary>
        /// Makes a stack in a scope of its own under the current one.
        /// </summary>
        /// <param name="items">The items.</param>
        /// <param name="key">The key of an item.</param>
        /// <param name="selected">The key shown.</param>
        /// <param name="content">Makes a child.</param>
        /// <param name="options">The motion; <see langword="null"/> for none.</param>
        /// <param name="panelMade">What is told of each panel made; <see langword="null"/> for nothing. It is set before the first
        /// child is made.</param>
        /// <param name="focusFallback">What takes the focus when a child shown has no node that can; <see langword="null"/> for
        /// nothing.</param>
        /// <param name="focusFollowsSelection">Whether a child that hides with the focus in it gives the focus to the child shown
        /// next.</param>
        /// <param name="motionOf">What gives the motion of each change of the items; <see langword="null"/> for the options'.</param>
        /// <param name="focusOnEveryShow">Whether every child shown takes the focus.</param>
        /// <param name="delayOf">What gives the wait before the child shown next enters, in each change of the items that
        /// <paramref name="motionOf"/> gives a motion of; <see langword="null"/> for none.</param>
        /// <returns>The stack.</returns>
        public static StackState<T, TKey> Create(
            IReadOnlySignal<IReadOnlyList<T>> items,
            Func<T, TKey> key,
            IReadOnlySignal<TKey> selected,
            Func<IReadOnlySignal<T>, Element> content,
            StackOptions? options,
            Action<TKey, Element>? panelMade = null,
            Action? focusFallback = null,
            bool focusFollowsSelection = false,
            Func<IReadOnlyList<T>?, IReadOnlyList<T>, ShowMotion?>? motionOf = null,
            bool focusOnEveryShow = false,
            Func<IReadOnlyList<T>?, IReadOnlyList<T>, TimeSpan>? delayOf = null
        )
        {
            var stack = new StackState<T, TKey>(items, key, selected, content, options)
            {
                PanelMade = panelMade,
                FocusFallback = focusFallback,
                FocusFollowsSelection = focusFollowsSelection,
                MotionOf = motionOf,
                FocusOnEveryShow = focusOnEveryShow,
                DelayOf = delayOf,
            };
            Element box = Box();
            stack._tree = box.Tree!;
            stack.Element = box;
            _ = Scope.Create(
                () =>
                {
                    stack._owner = Scope.CurrentRef;
                    if (stack._motion is not null || motionOf is not null)
                    {
                        stack._presence = new Presence(stack);
                        Scope.OnCleanup(stack._presence.Stop);
                    }

                    _ = Effect.Create(stack.Changed);
                },
                "Stack"
            );
            return stack;
        }

        /// <summary>
        /// Makes the next child shown, when the selection changes, take the focus: the node in it that had the focus last, else its
        /// first node that can take the focus, else <see cref="FocusFallback"/> (design §13.1, round 1's question 4).
        /// </summary>
        public void FocusOnNextShow() => _focusOnShow = true;

        /// <summary>
        /// Makes the child of a key, when it is shown with the focus in it and its key leaves the items at their next change, give
        /// the focus to the child shown then, as <see cref="FocusOnNextShow"/> does: a set of tabs asked to close the tab.
        /// </summary>
        /// <param name="key">The key.</param>
        public void FocusOnRemovalOf(TKey key) => (_leavingFocus, _hasLeavingFocus) = (key, true);

        // The items or the key changed. New items: each kept child takes its item, and the children whose key left are taken out and
        // disposed. Then the child of the key shows.
        private void Changed()
        {
            IReadOnlyList<T> list = _items.Get();
            TKey target = _selected.Get();
            if (!ReferenceEquals(list, _list))
            {
                // New items with the same key to show keep the motion under way: only a change of the key shown moves.
                if (MotionOf is not null && (_shown is null || !Keys.Equals(target, _target)))
                {
                    _motion = MotionOf(_list, list);
                    _delay = DelayOf?.Invoke(_list, list) ?? TimeSpan.Zero;
                }

                ItemsChanged(list);
            }

            Apply(target);
        }

        private void ItemsChanged(IReadOnlyList<T> list)
        {
            _list = list;
            _indexOf.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                _indexOf[_key(list[i])] = i;
            }

            foreach (KeyValuePair<TKey, Child> pair in _children)
            {
                if (_indexOf.TryGetValue(pair.Key, out int index))
                {
                    pair.Value.Item.Set(list[index]);
                }
                else
                {
                    _gone.Add(pair.Value);
                }
            }

            foreach (Child child in _gone)
            {
                _ = _children.Remove(child.Key);

                // The child shown, or leaving, is gone: Apply then shows the selected child at once, which ends the leaving and its
                // motion.
                if (child == _shown)
                {
                    _shown = null;
                    if (_hasLeavingFocus && Keys.Equals(child.Key, _leavingFocus) && _tree.IsInSubtree(_tree.Focus.Focused, child.Panel))
                    {
                        _focusOnShow = true;
                    }
                }

                Scope.Dispose(child.Scope);
            }

            _gone.Clear();
            (_leavingFocus, _hasLeavingFocus) = (default!, false);
        }

        // Shows the child of a key: at once with no motion or nothing shown yet; else the child shown leaves first, or, when its key
        // comes back while it leaves, enters again from where it is, and takes back the focus it gave up when it began to leave
        // (design §13.1, "Stepper", question 5).
        private void Apply(TKey target)
        {
            _target = target;
            if (_presence is null || _shown is null)
            {
                Switch();
                return;
            }

            if (Keys.Equals(_shown.Key, target))
            {
                if (_leaving)
                {
                    _leaving = false;
                    Scope.Resume(_shown.Scope);
                    _presence.Run(1);
                    _focusOnShow |= FocusOnEveryShow;
                    TakeFocus(_shown);
                }

                _focusOnShow = false;
                return;
            }

            // A change with no motion (MotionOf): the child shown, or leaving, gives way at once.
            if (_motion is null)
            {
                _leaving = false;
                Switch();
                return;
            }

            if (!_leaving)
            {
                _leaving = true;
                Hiding(_shown.Panel);
                Scope.Pause(_shown.Scope);
                _presence.Run(0);
            }
        }

        // The child of the target key shows in place of the one shown, which is hidden and paused.
        private void Switch()
        {
            Child? old = _shown;
            if (old is not null && Keys.Equals(old.Key, _target))
            {
                _focusOnShow = false;
                return;
            }

            if (old is not null)
            {
                Hiding(old.Panel);
                Scope.Pause(old.Scope);
                SetHidden(old.Panel, hidden: true);
            }

            _shown = null;
            _leaving = false;

            // A page stack with no pages selects the default key, null for a reference type, which no item has.
            if (_target is null || !_indexOf.TryGetValue(_target, out int index))
            {
                _focusOnShow = false;
                return;
            }

            if (!_children.TryGetValue(_target, out Child? next))
            {
                next = Build(_target, _list![index]);
            }
            else
            {
                Scope.Resume(next.Scope);
                SetHidden(next.Panel, hidden: false);
            }

            _shown = next;
            if (_presence is not null)
            {
                // A first child shows at once; a later one enters from nothing, after the change's wait (DelayOf), at the first tick
                // in a change with no motion.
                _presence.Start(_shownBefore ? 0 : 1);
                if (_shownBefore)
                {
                    _presence.Run(1, _motion is null ? TimeSpan.Zero : _delay);
                }
            }

            _focusOnShow |= FocusOnEveryShow;
            _shownBefore = true;
            TakeFocus(next);
        }

        // A panel hides: it gives up the focus, which goes to the child shown next when the focus follows the selection.
        private void Hiding(NodeHandle panel)
        {
            if (FocusFollowsSelection && _tree.IsInSubtree(_tree.Focus.Focused, panel))
            {
                _focusOnShow = true;
            }

            _tree.Focus.Lose(panel);
        }

        // The child that left gives way to the child of the key selected last.
        private void Arrived(float presence)
        {
            if (presence == 0 && _leaving)
            {
                _leaving = false;
                Switch();
            }
        }

        private void TakeFocus(Child child)
        {
            if (!_focusOnShow)
            {
                return;
            }

            _focusOnShow = false;
            FocusManager focus = _tree.Focus;
            NodeHandle last = child.LastFocused;
            if (!last.IsNone && _tree.Nodes.IsAlive(last) && _tree.IsInSubtree(last, child.Panel) && focus.CanFocus(last) && focus.Focus(last))
            {
                return;
            }

            if (!focus.FocusFirstIn(child.Panel))
            {
                FocusFallback?.Invoke();
            }
        }

        // Makes a child in a scope of its own under the stack's, with the tree as the current one, and with no effect reading what
        // the content reads. The panel's last cleanup to run takes the content out of it first, so that the panel's removal frees
        // only what the child's scope owns (design §13.1, round 4's question 8-3).
        private Child Build(TKey key, T item)
        {
            var child = new Child(key, Signal.Create(item));
            UiTree? previousTree = UiTree.Current;
            Computation? running = ReactiveRuntime.Current;
            if (!Scope.TryEnter(_owner, out ScopeRef previousScope))
            {
                throw new InvalidOperationException("The scope of Stack was disposed.");
            }

            UiTree.Current = _tree;
            ReactiveRuntime.Current = null;
            try
            {
                child.Scope = Scope.Create(
                    () =>
                    {
                        Element element;
                        try
                        {
                            element = _content(child.Item);
                            ErrorNode.Verify(_tree, element, "A child of Stack must return a node of the same tree with no parent.");
                        }
                        catch (Exception exception) when (exception is not InvariantViolationException)
                        {
                            element = ErrorNode.Create(_tree, exception, _maker);
                        }

                        Element panel = Box(element)
                            .On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent e) =>
                            {
                                child.LastFocused = e.TargetNode;
                            });
                        child.Panel = panel.Node;
                        UiTree tree = _tree;
                        Scope.OnCleanup(() =>
                        {
                            if (tree.Nodes.IsAlive(child.Panel))
                            {
                                tree.Focus.Lose(child.Panel);
                                tree.DetachChildren(child.Panel);
                            }
                        });
                        PanelMade?.Invoke(key, panel);
                    },
                    "Stack child"
                );
            }
            finally
            {
                ReactiveRuntime.Current = running;
                UiTree.Current = previousTree;
                Scope.Exit(previousScope);
            }

            _tree.AppendChild(Element.Node, child.Panel);
            _children[key] = child;
            return child;
        }

        private void SetHidden(NodeHandle node, bool hidden)
        {
            LayoutStyle style = _tree.Nodes.GetRef(node).Layout.Style;
            if (style.Hidden != hidden)
            {
                _tree.SetStyle(node, style with { Hidden = hidden });
            }
        }

        // A child made: its key, its item's signal, its scope, its panel, and the node in it that had the focus last.
        private sealed class Child(TKey key, Signal<T> item)
        {
            public TKey Key { get; } = key;

            public Signal<T> Item { get; } = item;

            public ScopeHandle Scope { get; set; }

            public NodeHandle Panel { get; set; }

            public NodeHandle LastFocused { get; set; }
        }

        // How far the shown panel is in, moved on the window's frames along the motion's curve, as a Show's part is (design §2.14):
        // the panel's presence, which the frame multiplies into its opacity and its offset.
        private sealed class Presence(StackState<T, TKey> stack) : Ticking
        {
            private PresenceCourse _course = new();
            private bool _started;
            private TimeSpan _start;

            // How long the run waits, wholly where it starts, before it moves.
            private TimeSpan _delay;

            // Sets where the panel is now, with no move.
            public void Start(float value)
            {
                Stop();
                _course.Set(value);
                Write();
            }

            // Moves the panel to an end, after a wait, in the motion's duration of that way times the distance left; less motion, or
            // an exit the motion does not move, arrives at once, with no wait.
            public void Run(float to, TimeSpan delay = default)
            {
                _delay = delay;
                if (!_course.Begin(to, stack._motion, stack._tree.Animations.ReduceMotion))
                {
                    Stop();
                    Write();
                    stack.Arrived(to);
                    return;
                }

                _started = false;
                stack._tree.Animations.Add(this);
            }

            public void Stop() => stack._tree.Animations.Remove(this);

            internal override bool Tick(TimeSpan now)
            {
                if (!_started)
                {
                    _started = true;
                    _start = now;
                }

                // A move in a change with no motion (MotionOf) ends at its first tick.
                ShowMotion? motion = stack._motion;
                TimeSpan elapsed = now - _start - _delay;
                if (elapsed < TimeSpan.Zero)
                {
                    return true;
                }

                TimeSpan length = _course.Length(motion);
                double progress = length <= TimeSpan.Zero ? 1 : elapsed / length;
                if (progress < 1 && motion is not null)
                {
                    _course.At(motion, (float)progress);
                    Write();
                    return true;
                }

                float to = _course.End();
                Write();
                stack.Arrived(to);
                if (!_started && Slot >= 0)
                {
                    // The panel that entered starts at this frame's time: the frame that ended the exit.
                    _started = true;
                    _start = now;
                    return true;
                }

                return false;
            }

            private void Write()
            {
                if (stack._shown is { } shown && stack._tree.Nodes.IsAlive(shown.Panel))
                {
                    stack._tree.SetPresence(shown.Panel, _course.Value, stack._motion, Vector2.One);
                }
            }
        }
    }
}
