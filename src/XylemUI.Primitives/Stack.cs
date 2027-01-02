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
    /// layout skips it) and the scope it was made in is paused, so that its effects run when it shows again. The child shown
    /// fills the stack's height where the stack has one, of its own or from its parent; else the stack is as tall as the child. The
    /// child of a key that leaves the items is taken out and its scope disposed: the nodes that scope owns are freed, and content an
    /// outer scope owns is only taken out of the tree, alive. A selected key that no item has shows nothing. The stack has no look
    /// and no role of its own.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the children apart.</typeparam>
    /// <param name="items">The items, one child for each.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selected">The key of the child shown.</param>
    /// <param name="content">Makes a child from its item's signal: a node of the current tree with no parent. A function that throws,
    /// or that returns a node the stack cannot take, is reported, and the child is the error node.</param>
    /// <param name="options">How the child shown changes; at once when <see langword="null"/>. It does not swipe: a stack that reads
    /// its key cannot write the key a swipe moves to.</param>
    /// <returns>The stack's box.</returns>
    /// <exception cref="ArgumentException"><paramref name="options"/> swipes (<see cref="StackOptions.Swipe"/>).</exception>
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
        if (options is { Swipe: true })
        {
            throw new ArgumentException("A stack that swipes writes the key it moves to: give it a Signal<TKey>.", nameof(options));
        }

        RequireScope(nameof(Stack));
        return StackState<T, TKey>.Create(items, key, selected, content, options).Element;
    }

    /// <summary>
    /// Makes a stack (design §13.1, "The container group") as <see cref="Stack{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T,
    /// TKey}, IReadOnlySignal{TKey}, Func{IReadOnlySignal{T}, Element}, StackOptions?)"/> does, with a key it can write: a swipe
    /// (<see cref="StackOptions.Swipe"/>) writes the key of the item next to the one shown, in the items' order, once its page has
    /// come to rest.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the children apart.</typeparam>
    /// <param name="items">The items, one child for each.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selected">The key of the child shown, which a swipe writes.</param>
    /// <param name="content">Makes a child from its item's signal: a node of the current tree with no parent. A function that throws,
    /// or that returns a node the stack cannot take, is reported, and the child is the error node.</param>
    /// <param name="options">How the child shown changes; at once, with no swipe, when <see langword="null"/>.</param>
    /// <returns>The stack's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Stack<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> selected,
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
        return StackState<T, TKey>.Create(items, key, selected, content, options, select: selected.Set).Element;
    }

    /// <summary>
    /// Finds the key next to a key that a stack's swipe shows (design §13.1, "The content's touch swipe").
    /// </summary>
    /// <typeparam name="TKey">The type of a key.</typeparam>
    /// <param name="from">The key shown.</param>
    /// <param name="forward">Whether the page after it, else the page before.</param>
    /// <param name="next">The key found.</param>
    /// <returns>Whether there is one.</returns>
    internal delegate bool StackNeighbor<TKey>(TKey from, bool forward, out TKey next);

    /// <summary>
    /// One stack: the children made so far, the one shown, and the motion between two. A child's panel is a box made in the child's
    /// scope with the content in it; hiding and pausing act on the panel and the scope, never on the content's own nodes, which may
    /// be an outer scope's (design §13.1, "Stack").
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    internal sealed partial class StackState<T, TKey>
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

        // The child of the key selected last, which has the focus: shown, or, while a child leaves, waiting wholly out over it. The
        // child that leaves, and the information its part gave its panel before the stack left it out of the accessibility tree. The
        // key selected last; whether a child was shown before.
        private Child? _shown;
        private Child? _leaving;
        private AccessibilityInfo? _leavingInfo;
        private TKey _target = default!;
        private bool _shownBefore;

        // Whether the next child shown takes the focus (FocusOnNextShow).
        private bool _focusOnShow;

        // The swipe of the content; null for a stack that does not swipe.
        private Swiper? _swiper;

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
        /// Gets what finds the page a swipe shows next to the one shown (design §13.1, "The content's touch swipe"): a set of tabs and
        /// a stepper pass over the items the user cannot choose. <see langword="null"/> takes the next item in the items' order.
        /// </summary>
        public StackNeighbor<TKey>? NeighborOf { get; init; }

        /// <summary>
        /// Gets the key of the page that no item has, which <see cref="ExtraContent"/> makes: a navigation view's content for no
        /// selection (design §13.1, "NavigationView", "何も選ばない時の中身"). It is made the first time its key is shown, and kept,
        /// hidden and paused, while another is, as an item's page is; a change of the items never takes it out.
        /// </summary>
        public TKey ExtraKey { get; private init; } = default!;

        /// <summary>
        /// Gets what makes the page of <see cref="ExtraKey"/>; <see langword="null"/> for none, so that the key shows nothing.
        /// </summary>
        public Func<Element>? ExtraContent { get; private init; }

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
        /// <param name="select">What writes the key a swipe moves to; <see langword="null"/> for a stack that cannot swipe. A stack
        /// whose options swipe swipes only with it.</param>
        /// <param name="neighborOf">What finds the page a swipe shows; <see langword="null"/> for the items' order.</param>
        /// <param name="extraKey">The key of the page that no item has.</param>
        /// <param name="extraContent">What makes the page of <paramref name="extraKey"/>; <see langword="null"/> for none.</param>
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
            Func<IReadOnlyList<T>?, IReadOnlyList<T>, TimeSpan>? delayOf = null,
            Action<TKey>? select = null,
            StackNeighbor<TKey>? neighborOf = null,
            TKey extraKey = default!,
            Func<Element>? extraContent = null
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
                NeighborOf = neighborOf,
                ExtraKey = extraKey,
                ExtraContent = extraContent,
            };
            Element box = Box();
            stack._tree = box.Tree!;
            stack.Element = box;
            StackPages.Add(stack._tree, box.Node, selected, stack);
            if (options is { Swipe: true } && select is not null)
            {
                // The page next to the one shown lies beside it while it follows the finger, and the stack cuts what lies outside, as
                // Flutter's PageView does by default (Clip.hardEdge, widgets/page_view.dart line 695).
                stack._swiper = new Swiper(stack, select);
                LayoutStyle style = stack._tree.WrittenStyleOf(box.Node);
                stack._tree.SetStyle(box.Node, style with { OverflowX = Overflow.Clip, OverflowY = Overflow.Clip });
                stack._tree.SetSwipeHost(box.Node, stack._swiper);
            }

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

            // A key written while a swipe runs ends it: its pages go back to their places, and the key's child shows as it would.
            if (_swiper is { Active: true } swiper && !Keys.Equals(target, _target))
            {
                swiper.Abort();
            }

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

            // New items end a swipe (design §13.1, "The content's touch swipe", the proposal of implementation PR 10).
            if (_swiper is { Active: true } swiper)
            {
                swiper.Abort();
            }

            foreach (KeyValuePair<TKey, Child> pair in _children)
            {
                if (_indexOf.TryGetValue(pair.Key, out int index))
                {
                    pair.Value.Item.Set(list[index]);
                }
                else if (!IsExtra(pair.Key))
                {
                    _gone.Add(pair.Value);
                }
            }

            bool leftGone = false;
            foreach (Child child in _gone)
            {
                _ = _children.Remove(child.Key);

                // The child that leaves is gone: its motion ends, and the child waiting enters. The child shown, or waiting, is gone:
                // Apply then shows the selected child.
                if (child == _leaving)
                {
                    (_leaving, _leavingInfo, leftGone) = (null, null, true);
                }
                else if (child == _shown)
                {
                    _shown = null;
                    if (
                        _hasLeavingFocus
                        && Keys.Equals(child.Key, _leavingFocus)
                        && _tree.IsInSubtree(_tree.WindowOfPart(Element.Node).Focus.Focused, child.Panel)
                    )
                    {
                        _focusOnShow = true;
                    }
                }

                Scope.Dispose(child.Scope);
            }

            _gone.Clear();
            (_leavingFocus, _hasLeavingFocus) = (default!, false);
            if (leftGone)
            {
                Enter();
            }
        }

        // Shows the child of a key: at once with no motion or nothing shown yet. Else the child shown leaves first, and the child of
        // the key takes the focus at once and waits wholly out over it until it has left (Issue #1428). When the key of the child that
        // leaves comes back, that child enters again from where it is and takes back the focus (design §13.1, "Stepper", question 5).
        private void Apply(TKey target)
        {
            _target = target;
            if (_presence is null || (_shown is null && _leaving is null))
            {
                Switch();
                return;
            }

            if (_leaving is { } leaving)
            {
                if (Keys.Equals(leaving.Key, target))
                {
                    if (_shown is { } waiting)
                    {
                        Park(waiting);
                    }

                    (_shown, _leaving) = (leaving, null);
                    Rejoin(leaving);
                    Scope.Resume(leaving.Scope);
                    _presence.Run(1);
                    _focusOnShow |= FocusOnEveryShow;
                    TakeFocus(leaving);
                    return;
                }

                // A change with no motion (MotionOf): the child that leaves gives way at once.
                if (_motion is null)
                {
                    EndLeaving();
                    Switch();
                    return;
                }

                if (_shown is { } shown)
                {
                    if (Keys.Equals(shown.Key, target))
                    {
                        _focusOnShow = false;
                        return;
                    }

                    Park(shown);
                    _shown = null;
                }

                Wait(target);
                return;
            }

            Child old = _shown!;
            if (Keys.Equals(old.Key, target))
            {
                _focusOnShow = false;
                return;
            }

            // A change with no motion (MotionOf): the child shown gives way at once.
            if (_motion is null)
            {
                Switch();
                return;
            }

            Hiding(old.Panel);
            Scope.Pause(old.Scope);
            Leave(old);
            _shown = null;
            Wait(target);
            _presence.Run(0);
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
            if (Reveal(_target) is not { } next)
            {
                return;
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

        // The child of a key, made the first time, or shown again and its scope resumed; null for a key no item has, which gives up a
        // focus asked for. A page stack with no pages selects the default key, null for a reference type.
        private Child? Reveal(TKey target)
        {
            int index = -1;
            bool extra = IsExtra(target);
            if (target is null || (!extra && !_indexOf.TryGetValue(target, out index)))
            {
                _focusOnShow = false;
                return null;
            }

            if (!_children.TryGetValue(target, out Child? child))
            {
                return Build(target, extra ? default! : _list![index], extra);
            }

            Scope.Resume(child.Scope);
            SetHidden(child.Panel, hidden: false);
            return child;
        }

        // Whether a key is that of the page no item has, while a function makes it.
        private bool IsExtra(TKey key) => ExtraContent is not null && Keys.Equals(key, ExtraKey);

        // The child of a key waits, while the child that leaves goes out: wholly out, out of the stack's layout over the top of it,
        // and with the focus and its place in the accessibility tree (Issue #1428).
        private void Wait(TKey target)
        {
            if (Reveal(target) is not { } next)
            {
                return;
            }

            _shown = next;
            SetWaiting(next.Panel, waiting: true);
            _tree.SetPresence(next.Panel, 0, _motion, Vector2.One);
            _focusOnShow |= FocusOnEveryShow;
            _shownBefore = true;
            TakeFocus(next);
        }

        // A child waiting gives way to another key: it is hidden and paused, as a child shown is.
        private void Park(Child child)
        {
            Hiding(child.Panel);
            Scope.Pause(child.Scope);
            SetWaiting(child.Panel, waiting: false);
            SetHidden(child.Panel, hidden: true);
        }

        // A child begins to leave: it takes neither the pointer nor the focus, and the accessibility tree leaves it out, as a removed
        // page (WinUI's Frame) or a route that goes back (Flutter's ModalRoute) is (Issue #1428).
        private void Leave(Child child)
        {
            _leaving = child;
            _tree.SetInert(child.Panel, inert: true);
            _leavingInfo = _tree.PartAccessibilityOf(child.Panel);
            _tree.SetPartAccessibility(child.Panel, (_leavingInfo ?? new AccessibilityInfo()) with { Excluded = true });
        }

        // The child that left, or that enters again, takes the pointer and the focus again and gives back its part's information.
        private void Rejoin(Child child)
        {
            _tree.SetInert(child.Panel, inert: false);
            if (_leavingInfo is { } info)
            {
                _tree.SetPartAccessibility(child.Panel, info);
            }
            else
            {
                _tree.ClearPartAccessibility(child.Panel);
            }

            _leavingInfo = null;
        }

        // The child that leaves has left: it is hidden, and the child waiting enters.
        private void EndLeaving()
        {
            Child old = _leaving!;
            _leaving = null;
            Rejoin(old);
            SetHidden(old.Panel, hidden: true);
            Enter();
        }

        // The child waiting enters from nothing, in the stack's layout, after the change's wait (DelayOf).
        private void Enter()
        {
            if (_shown is { } next)
            {
                SetWaiting(next.Panel, waiting: false);
                _presence!.Start(0);
                _presence.Run(1, _motion is null ? TimeSpan.Zero : _delay);
            }
        }

        // A panel hides: it gives up the focus, which goes to the child shown next when the focus follows the selection.
        private void Hiding(NodeHandle panel)
        {
            if (FocusFollowsSelection && _tree.IsInSubtree(_tree.WindowOfPart(Element.Node).Focus.Focused, panel))
            {
                _focusOnShow = true;
            }

            _tree.WindowOfPart(Element.Node).Focus.Lose(panel);
        }

        // The child that left gives way to the child waiting.
        private void Arrived(float presence)
        {
            if (presence == 0 && _leaving is not null)
            {
                EndLeaving();
            }
        }

        private void TakeFocus(Child child)
        {
            if (!_focusOnShow)
            {
                return;
            }

            _focusOnShow = false;
            FocusManager focus = _tree.WindowOfPart(Element.Node).Focus;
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

        // Makes a child in a scope of its own under the stack's, with the window as the current one, and with no effect reading what
        // the content reads. The panel's last cleanup to run takes the content out of it first, so that the panel's removal frees
        // only what the child's scope owns (design §13.1, round 4's question 8-3). The page no item has takes no item: its function
        // makes it.
        private Child Build(TKey key, T item, bool extra = false)
        {
            var child = new Child(key, Signal.Create(item));
            UiWindow? previousWindow = UiWindow.Current;
            Computation? running = ReactiveRuntime.Current;
            if (!Scope.TryEnter(_owner, out ScopeRef previousScope))
            {
                throw new InvalidOperationException("The scope of Stack was disposed.");
            }

            UiWindow.Current = _tree.WindowOfPart(Element.Node);
            ReactiveRuntime.Current = null;
            try
            {
                child.Scope = Scope.Create(
                    () =>
                    {
                        Element element;
                        try
                        {
                            element = extra ? ExtraContent!() : _content(child.Item);
                            ErrorNode.Verify(_tree, element, "A child of Stack must return a node of the same window with no parent.");
                        }
                        catch (Exception exception) when (exception is not InvariantViolationException)
                        {
                            element = ErrorNode.Create(_tree, exception, _maker);
                        }

                        // One cell of the stack's height, where it has one: the child fills it, as WinUI's content fills its row of
                        // `*` and Flutter's Overlay gives its child tight constraints. Else the cell is as tall as the child.
                        TrackSize fill = Track.MinMax(Track.Px(0), Track.Fr(1));
                        Element panel = Grid([fill], [fill], element)
                            .HeightFraction(1)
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
                                tree.WindowOfPart(child.Panel).Focus.Lose(child.Panel);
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
                UiWindow.Current = previousWindow;
                Scope.Exit(previousScope);
            }

            _tree.AppendChild(Element.Node, child.Panel);
            _children[key] = child;
            return child;
        }

        private void SetHidden(NodeHandle node, bool hidden)
        {
            LayoutStyle style = _tree.WrittenStyleOf(node);
            if (style.Hidden != hidden)
            {
                _tree.SetStyle(node, style with { Hidden = hidden });
            }
        }

        // A panel waiting is out of the stack's layout, placed over it, so that the stack keeps the size of the child that leaves
        // until it has left.
        private void SetWaiting(NodeHandle node, bool waiting)
        {
            LayoutStyle style = _tree.WrittenStyleOf(node);
            Position position = waiting ? Position.Absolute : Position.Relative;
            if (style.Position != position)
            {
                LengthPercentageAuto zero = LengthPercentageAuto.Px(0);
                EdgeInsets<LengthPercentageAuto> inset = waiting ? new(zero, zero, zero, LengthPercentageAuto.Auto) : default;
                _tree.SetStyle(node, style with { Position = position, Inset = inset });
            }
        }

        // The key of the page next to the one shown, one way: the neighbor's function, else the next item in the items' order.
        private bool Neighbor(TKey from, bool forward, out TKey next)
        {
            if (NeighborOf is { } neighborOf)
            {
                return neighborOf(from, forward, out next);
            }

            if (_indexOf.TryGetValue(from, out int index) && (forward ? index + 1 < _list!.Count : index > 0))
            {
                next = _key(_list![forward ? index + 1 : index - 1]);
                return true;
            }

            next = default!;
            return false;
        }

        // The swipe of the content (design §13.1, "The content's touch swipe"): the window's input gives it a touch's or a pen's drag
        // across the stack, as it gives a scroll container its drag (§7, "Touch and pen"). The drag's start shows the page next to the
        // one shown, that way, and resumes its scope; both pages follow the finger, side by side, by a transform, which asks for no
        // layout. The release moves on when it flings that way or passed half the width, else goes back, and the input's spring moves
        // the pages there; once they rest, the page that went back is hidden and paused again, or the key moved to is written.
        private sealed class Swiper(StackState<T, TKey> stack, Action<TKey> select) : ISwipeHost
        {
            private Child? _from;
            private Child? _to;
            private bool _forward;
            private bool _commits;
            private float _dx;
            private float _width;

            // Whether a drag, or the spring after it, moves the pages.
            public bool Active { get; private set; }

            public bool CanSwipe(bool forward) =>
                !Active
                && stack._shown is { } shown
                && stack._leaving is null
                && stack._presence is not { Moving: true }
                && stack._tree.Nodes.GetRef(stack.Element.Node).Layout.Rect.Width > 0
                && stack.Neighbor(shown.Key, forward, out _);

            public void SwipeStarted(bool forward)
            {
                Child from = stack._shown!;
                if (!stack.Neighbor(from.Key, forward, out TKey key) || stack.Reveal(key) is not { } to)
                {
                    return;
                }

                // The page beside lies over the stack's top, across its width, out of its layout, as a page waiting does.
                stack.SetWaiting(to.Panel, waiting: true);
                if (stack._presence is not null)
                {
                    stack._tree.SetPresence(to.Panel, 1, null, Vector2.One);
                }

                (_from, _to, _forward, _dx) = (from, to, forward, 0);
                _width = stack._tree.Nodes.GetRef(stack.Element.Node).Layout.Rect.Width;
                Active = true;
                Place();
            }

            public void SwipeMoved(float dx)
            {
                if (!Active)
                {
                    return;
                }

                // The pages move one way only: the one beside comes in, or goes back out, and stops at either end.
                _dx = _forward ? Math.Clamp(_dx + dx, -_width, 0) : Math.Clamp(_dx + dx, 0, _width);
                Place();
            }

            public bool SwipeReleased(double velocityX, bool flings, bool cancelled, out float offset, out float target)
            {
                offset = _dx;
                if (!Active)
                {
                    target = 0;
                    return false;
                }

                // A fling moves on when it goes the swipe's way and goes back when it goes the other (Flutter's PageScrollPhysics adds
                // half a page in the velocity's direction and rounds, widgets/page_view.dart lines 587 to 595); a slower release moves
                // on past half the width.
                _commits = !cancelled && (flings ? (_forward ? velocityX < 0 : velocityX > 0) : Math.Abs(_dx) > _width / 2);
                target =
                    !_commits ? 0
                    : _forward ? -_width
                    : _width;
                return true;
            }

            public void SwipeSettled()
            {
                if (!Active)
                {
                    return;
                }

                Active = false;
                Child from = _from!;
                Child to = _to!;
                (_from, _to) = (null, null);
                Unplace(from, to);
                if (!_commits)
                {
                    stack.Park(to);
                    return;
                }

                // The page that came in is the one shown, and takes the focus when the page that left had it; then the key moved to
                // is written, which shows the same page.
                if (stack._tree.IsInSubtree(stack._tree.WindowOfPart(stack.Element.Node).Focus.Focused, from.Panel))
                {
                    stack._focusOnShow = true;
                }

                stack.Hiding(from.Panel);
                Scope.Pause(from.Scope);
                stack.SetHidden(from.Panel, hidden: true);
                stack.SetWaiting(to.Panel, waiting: false);
                (stack._shown, stack._target) = (to, to.Key);
                stack._focusOnShow |= stack.FocusOnEveryShow;
                stack.TakeFocus(to);
                select(to.Key);
            }

            // The swipe ends before its pages rest: they go back to their places, and the page beside is hidden and paused again.
            public void Abort()
            {
                Active = false;
                Child from = _from!;
                Child to = _to!;
                (_from, _to) = (null, null);
                Unplace(from, to);
                stack.Park(to);
            }

            private void Place()
            {
                float beside = _forward ? _width : -_width;
                stack._tree.SetTransform(_from!.Panel, Matrix3x2.CreateTranslation(_dx, 0));
                stack._tree.SetTransform(_to!.Panel, Matrix3x2.CreateTranslation(_dx + beside, 0));
            }

            private void Unplace(Child from, Child to)
            {
                if (stack._tree.Nodes.IsAlive(from.Panel))
                {
                    stack._tree.SetTransform(from.Panel, null);
                }

                if (stack._tree.Nodes.IsAlive(to.Panel))
                {
                    stack._tree.SetTransform(to.Panel, null);
                }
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

        // How far the panel shown, or the one that leaves, is in, moved on the window's frames along the motion's curve, as a Show's
        // part is (design §2.14): the panel's presence, which the frame multiplies into its opacity and its offset.
        private sealed class Presence(StackState<T, TKey> stack) : Ticking
        {
            private PresenceCourse _course = new();
            private bool _started;
            private TimeSpan _start;

            // How long the run waits, wholly where it starts, before it moves.
            private TimeSpan _delay;

            // Whether the panel moves on the window's frames.
            public bool Moving { get; private set; }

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
                if (!_course.Begin(to, stack._motion, stack._tree.WindowOfPart(stack.Element.Node).Animations.ReduceMotion))
                {
                    Stop();
                    Write();
                    stack.Arrived(to);
                    return;
                }

                _started = false;
                Moving = true;
                stack._tree.WindowOfPart(stack.Element.Node).Animations.Add(this);
            }

            public void Stop()
            {
                Moving = false;
                LeaveClock();
            }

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
                Moving = false;
                stack.Arrived(to);
                if (!_started && Slot >= 0)
                {
                    // The panel that entered starts at this frame's time: the frame that ended the exit.
                    _started = true;
                    _start = now;
                    Moving = true;
                    return true;
                }

                return false;
            }

            private void Write()
            {
                if ((stack._leaving ?? stack._shown) is { } moving && stack._tree.Nodes.IsAlive(moving.Panel))
                {
                    stack._tree.SetPresence(moving.Panel, _course.Value, stack._motion, Vector2.One);
                }
            }
        }
    }
}
