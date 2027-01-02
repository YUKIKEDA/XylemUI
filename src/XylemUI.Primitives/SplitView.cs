using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;
using ScopeRef = XylemUI.Handle<XylemUI.ScopeData>;

namespace XylemUI.Primitives;

/// <content>
/// The split view (design §13.1, "The container group", "SplitView").
/// </content>
public static partial class Primitive
{
    private static readonly SplitViewOptions DefaultSplitViewOptions = new();

    /// <summary>
    /// Makes a split view (design §13.1, "The container group", "SplitView"): panes along an axis with a splitter between each two,
    /// which the pointer drags, the keys move, and assistive technology reads as the size of the pane it acts on. A pane's size is its
    /// <see cref="SplitPane.Size"/>: logical pixels in a pane that keeps them, else a weight of the room left. A drag writes the two
    /// panes' signals and stops at their bounds; a double click gives both the sizes they had when they were made; Escape during a
    /// drag gives them back the sizes from the press. A collapsed pane is hidden, and its content's scope is paused; a move of its
    /// splitter gives it back first. A pane is made the first time its key is in the panes, and disposed when its key leaves them;
    /// one pane fills the view with no splitter, and none shows nothing. A pane clips its content. The view has no look:
    /// <see cref="SplitViewOptions.Splitter"/> makes the splitters' lines.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the panes apart.</typeparam>
    /// <param name="panes">The items, one pane for each, in order along the axis.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="pane">The function that describes an item's pane; it is called again when the items change.</param>
    /// <param name="content">Makes a pane's content from its item's signal: a node of the current tree with no parent. A function
    /// that throws, or that returns a node the view cannot take, is reported, and the content is the error node.</param>
    /// <param name="options">The axis, the step of the arrows, and the splitters' look and band; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The split view's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element SplitView<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> panes,
        Func<T, TKey> key,
        Func<T, SplitPane> pane,
        Func<IReadOnlySignal<T>, Element> content,
        SplitViewOptions? options = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(panes);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(pane);
        ArgumentNullException.ThrowIfNull(content);
        RequireScope(nameof(SplitView));
        return new SplitViewState<T, TKey>(panes, key, pane, content, options ?? DefaultSplitViewOptions).Element;
    }

    /// <summary>
    /// One split view: its panes by key, the splitters between them, and a drag.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    private sealed class SplitViewState<T, TKey> : INodeWatcher
        where TKey : notnull
    {
        // How near a bound, in logical pixels, a pane's size is at that bound: the layout's sizes are floats.
        private const double Held = 0.01;

        private readonly IReadOnlySignal<IReadOnlyList<T>> _items;
        private readonly Func<T, TKey> _key;
        private readonly Func<T, SplitPane> _describe;
        private readonly Func<IReadOnlySignal<T>, Element> _content;
        private readonly SplitViewOptions _options;
        private readonly bool _vertical;
        private readonly UiTree _tree;
        private readonly NodeHandle _root;
        private readonly string? _maker;
        private readonly Dictionary<TKey, Pane> _byKey = [];
        private readonly List<Pane> _order = [];

        // The generation of the list of panes, which each pane's sizing reads, so that it adds up the weights of the panes there are now.
        private readonly Signal<int> _panes = Signal.Create(0);
        private readonly List<Pane> _gone = [];
        private readonly List<Splitter> _splitters = [];
        private ScopeRef _owner;
        private IReadOnlyList<T>? _list;
        private int _generation;

        // The drag: its splitter, its pointer, where it was pressed along the axis, the panes as they were then, and whether it has
        // written a size.
        private Splitter? _dragged;
        private WindowInput? _input;
        private int _pointerId;
        private float _pressedAt;
        private Move _drag;
        private bool _dragMoved;

        public SplitViewState(
            IReadOnlySignal<IReadOnlyList<T>> items,
            Func<T, TKey> key,
            Func<T, SplitPane> describe,
            Func<IReadOnlySignal<T>, Element> content,
            SplitViewOptions options
        )
        {
            (_items, _key, _describe, _content, _options) = (items, key, describe, content, options);
            _vertical = options.Orientation == SemanticsOrientation.Vertical;
            _maker = Scope.NameOf(Scope.CurrentRef);
            Element root = _vertical ? Column() : Row();
            (_tree, _root) = (root.Tree!, root.Node);
            _tree.SetNodeWatcher(_root, this);
            string context = PrimitiveKeyBindings.SplitterContext;
            if (!_vertical)
            {
                context += " " + PrimitiveKeyBindings.HorizontalContext;
            }

            Element = root.OnActionsOf<SplitterAction>(Act)
                .On(PointerEventKind.Down, EventPhase.Bubble, Down)
                .On(PointerEventKind.Move, EventPhase.Bubble, MovePointer)
                .On(PointerEventKind.Up, EventPhase.Bubble, Up)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, Cancel);
            Context = context;
            _ = Scope.Create(
                () =>
                {
                    _owner = Scope.CurrentRef;
                    _ = Effect.Create(Changed);
                },
                "SplitView"
            );
        }

        public Element Element { get; }

        // The key context of a splitter's band.
        public string Context { get; }

        public UiTree Tree => _tree;

        public SplitViewOptions Options => _options;

        public bool Vertical => _vertical;

        /// <inheritdoc/>
        public void AfterLayout()
        {
            if (!_tree.Nodes.IsAlive(_root))
            {
                return;
            }

            ref readonly LayoutState root = ref _tree.Nodes.GetRef(_root).Layout;
            float hit = (float)_options.HitThickness;
            foreach (Splitter splitter in _splitters)
            {
                // The band lies centered on the line, from the start of the root's padding box, where its inset puts it.
                Rect line = _tree.Nodes.GetRef(splitter.Line).Layout.Rect;
                Matrix3x2 transform = _vertical
                    ? Matrix3x2.CreateTranslation(0, line.Y + (line.Height / 2) - (hit / 2) - root.Border.Top)
                    : Matrix3x2.CreateTranslation(line.X + (line.Width / 2) - (hit / 2) - root.Border.Left, 0);
                _tree.SetTransform(splitter.Band, transform);

                // The range is the pane's size and the sizes the splitter can give it now, which a layout may change without moving
                // the band: a wider view moves the bounds and leaves the value.
                SemanticsRange range = splitter.Range;
                if (splitter.Told != range)
                {
                    splitter.Told = range;
                    _tree.MarkAccessibilitySelf(splitter.Band);
                }
            }
        }

        /// <inheritdoc/>
        public void DisabledChanged()
        {
            // A drag ends when the view is disabled, as at the release.
            if (_dragged is not null && (_tree.Nodes.GetRef(_root).Pseudo & PseudoState.Disabled) != 0)
            {
                StopDrag();
            }
        }

        // The panes or a pane's item changed: kept panes take their item and their description, new keys make panes, the panes of the
        // keys that left are disposed, and the children are put in order with a splitter between each two.
        private void Changed()
        {
            IReadOnlyList<T> list = _items.Get();
            if (ReferenceEquals(list, _list))
            {
                return;
            }

            _list = list;
            Computation? running = ReactiveRuntime.Current;
            ReactiveRuntime.Current = null;
            try
            {
                Reconcile(list);
            }
            finally
            {
                ReactiveRuntime.Current = running;
            }
        }

        private void Reconcile(IReadOnlyList<T> list)
        {
            int generation = ++_generation;
            _order.Clear();
            foreach (T item in list)
            {
                TKey key = _key(item);
                SplitPane described = _describe(item) ?? throw new InvalidOperationException("The pane function of SplitView returned null.");
                if (_byKey.TryGetValue(key, out Pane? pane))
                {
                    if (pane.Generation == generation)
                    {
                        continue;
                    }

                    pane.Item.Set(item);
                    pane.Describe(described);
                }
                else
                {
                    pane = Build(key, item, described);
                    _byKey[key] = pane;
                }

                pane.Generation = generation;
                _order.Add(pane);
            }

            foreach (Pane pane in _byKey.Values)
            {
                if (pane.Generation != generation)
                {
                    _gone.Add(pane);
                }
            }

            foreach (Pane pane in _gone)
            {
                _ = _byKey.Remove(pane.Key);
                Scope.Dispose(pane.Holder);
            }

            _gone.Clear();
            int wanted = Math.Max(0, _order.Count - 1);
            while (_splitters.Count > wanted)
            {
                Splitter last = _splitters[^1];
                _splitters.RemoveAt(_splitters.Count - 1);
                if (last == _dragged)
                {
                    StopDrag();
                }

                Scope.Dispose(last.Scope);
            }

            while (_splitters.Count < wanted)
            {
                _splitters.Add(MakeSplitter());
            }

            // The panes and the lines in turn, then the bands over them all, so that a band is hit over the panes it lies on.
            _tree.DetachChildren(_root);
            for (int i = 0; i < _order.Count; i++)
            {
                _tree.AppendChild(_root, _order[i].Panel);
                if (i < _splitters.Count)
                {
                    _tree.AppendChild(_root, _splitters[i].Line);
                }
            }

            for (int i = 0; i < _splitters.Count; i++)
            {
                _splitters[i].Between(_order[i], _order[i + 1]);
            }

            foreach (Splitter splitter in _splitters)
            {
                _tree.AppendChild(_root, splitter.Band);
            }

            _panes.Set(generation);
        }

        // Runs a body in the view's scope, with the window as the current one and with no effect reading what the body reads.
        private void InOwner(Action body)
        {
            UiWindow? previousWindow = UiWindow.Current;
            Computation? running = ReactiveRuntime.Current;
            if (!Scope.TryEnter(_owner, out ScopeRef previousScope))
            {
                throw new InvalidOperationException("The scope of SplitView was disposed.");
            }

            UiWindow.Current = _tree.WindowOfPart(_root);
            ReactiveRuntime.Current = null;
            try
            {
                body();
            }
            finally
            {
                ReactiveRuntime.Current = running;
                UiWindow.Current = previousWindow;
                Scope.Exit(previousScope);
            }
        }

        // Makes a pane in a scope of its own: the panel, the effect that sizes and collapses it, and the content in a scope under it,
        // which a collapse pauses. The panel's last cleanup takes the content out first, so that the panel's removal frees only what
        // the content's scope owns, as a stack's child does (design §13.1, round 4's question 8-3).
        private Pane Build(TKey key, T item, SplitPane described)
        {
            var pane = new Pane(this, key, Signal.Create(item), described);
            InOwner(() =>
            {
                pane.Holder = Scope.Create(
                    () =>
                    {
                        Element panel = Box();
                        pane.Panel = panel.Node;
                        pane.Name();
                        pane.Content = Scope.Create(
                            () =>
                            {
                                Element element;
                                try
                                {
                                    element = _content(pane.Item);
                                    ErrorNode.Verify(_tree, element, "A pane of SplitView must return a node of the same window with no parent.");
                                }
                                catch (Exception exception) when (exception is not InvariantViolationException)
                                {
                                    element = ErrorNode.Create(_tree, exception, _maker);
                                }

                                _tree.AppendChild(pane.Panel, element.Node);
                            },
                            "SplitView pane"
                        );
                        UiTree tree = _tree;
                        Scope.OnCleanup(() =>
                        {
                            if (tree.Nodes.IsAlive(pane.Panel))
                            {
                                // Content an outer scope owns leaves the tree alive, so the focus in it leaves before it does; the
                                // panel's own removal takes the focus only from the nodes still in it.
                                tree.WindowOfPart(pane.Panel).Focus.Lose(pane.Panel);
                                tree.DetachChildren(pane.Panel);
                            }
                        });
                        _ = Effect.Create(pane.Apply);
                    },
                    "SplitView pane"
                );
            });
            return pane;
        }

        private Splitter MakeSplitter()
        {
            Splitter? splitter = null;
            InOwner(() =>
            {
                ScopeHandle scope = Scope.Create(() => splitter = new Splitter(this), "SplitView splitter");
                splitter!.Scope = scope;
            });
            return splitter!;
        }

        // Whether the weights of the weight panes shown add up to 0.
        private bool WeightsAreZero()
        {
            foreach (Pane pane in _order)
            {
                if (!pane.Described.KeepsPixels && !pane.Collapsed.Peek() && pane.Weight > 0)
                {
                    return false;
                }
            }

            return true;
        }

        // The layout's size of a pane along the axis: none for a collapsed one.
        private float SizeOf(Pane pane)
        {
            if (!_tree.Nodes.IsAlive(pane.Panel) || pane.Collapsed.Peek())
            {
                return 0;
            }

            Rect box = _tree.Nodes.GetRef(pane.Panel).Layout.Rect;
            return _vertical ? box.Height : box.Width;
        }

        // The two panes of a splitter as the last layout has them: their sizes, the room a weight takes, and how far the splitter can
        // move each way before one of them reaches a bound.
        private Move Measure(Splitter splitter, bool weightsOfOne = false)
        {
            Pane front = splitter.Front!;
            Pane back = splitter.Back!;
            double weights = 0;
            double room = 0;
            foreach (Pane pane in _order)
            {
                if (pane.Described.KeepsPixels || pane.Collapsed.Peek())
                {
                    continue;
                }

                // A pane the layout holds at its minimum or its maximum takes no share of the room, so its weight measures nothing;
                // leaving out one that is there by its share changes nothing, as its weight and its size are in the same ratio.
                double size = SizeOf(pane);
                bool held = size <= pane.Described.Minimum + Held || size >= pane.Described.Maximum - Held;
                if (pane == front || pane == back || !held)
                {
                    weights += weightsOfOne ? 1 : pane.Weight;
                    room += size;
                }
            }

            double frontSize = SizeOf(front);
            double backSize = SizeOf(back);

            // Weight panes with no room (shrunk to nothing beside panes that keep pixels) take a weight of 1 for each pixel, so that
            // the splitter can still move (design §13.1, round 5's question 19).
            double perPixel = room > 0 ? weights / room : 1;
            double low = Math.Max(front.Described.Minimum - frontSize, backSize - back.Described.Maximum);
            double high = Math.Min(front.Described.Maximum - frontSize, backSize - back.Described.Minimum);

            // Bounds that a pane already breaks leave the splitter nowhere to go.
            return low > high
                ? new Move(front, back, frontSize, backSize, perPixel, 0, 0)
                : new Move(front, back, frontSize, backSize, perPixel, low, high);
        }

        // Measures a splitter's panes for a move: a collapsed one comes back first, and the layout runs so that the sizes are the
        // ones it comes back at (design §13.1, round 5's question 1).
        private Move Start(Splitter splitter)
        {
            (bool front, bool back) = (splitter.Front!.Collapsed.Peek(), splitter.Back!.Collapsed.Peek());
            if (Expand(splitter.Front!) | Expand(splitter.Back!))
            {
                // The frame tells the watchers only after a layout it runs itself; this one places the bands now.
                LayoutEngine.RunLayoutPass(_tree.WindowOfPart(_root));
                AfterLayout();
            }

            // Weights that add up to 0, which the layout splits equally, count as 1 each; the first write of the move makes them 1
            // (design §13.1, round 5's question 20).
            bool weighed = WeightsAreZero();
            return new Move(Measure(splitter, weighed), front, back, weighed);
        }

        // Writes 1 into every weight pane shown, and makes 1 the size a double click gives back: the one move that writes the
        // signals of panes other than its two, so that they keep their shares beside the weights it writes (design §13.1, round
        // 5's questions 20 and 21). During a drag, each pane keeps what it had, which Escape gives back.
        private void Weigh()
        {
            foreach (Pane pane in _order)
            {
                if (!pane.Described.KeepsPixels && !pane.Collapsed.Peek())
                {
                    pane.Weighed(save: _dragged is not null);
                    Set(pane, 1);
                }
            }
        }

        // Gives back a collapsed pane, and sizes its panel at once, before the effect does, so that a layout now has it.
        private static bool Expand(Pane pane)
        {
            if (!pane.Collapsed.Peek())
            {
                return false;
            }

            pane.Collapsed.Set(false);
            pane.Apply();
            return true;
        }

        // Moves a splitter by a distance from where a measure had it, into its bounds: a pane that keeps pixels takes the distance,
        // and a weight the distance's share of the room, so that the other panes keep their sizes. Until the splitter has moved, a
        // distance of 0 writes nothing: a press that does not move is not a move. Moved is the move's own: a key's, or the drag's.
        private void Write(in Move move, double distance, ref bool moved)
        {
            double d = Math.Clamp(distance, move.Low, move.High);
            if (!moved)
            {
                if (d == 0)
                {
                    return;
                }

                moved = true;
                if (move.Weighed)
                {
                    Weigh();
                }
            }

            (double front, double back) = move.Weighed ? (1, 1) : (WeightOf(move.FrontValue), WeightOf(move.BackValue));
            Set(move.Front, move.Front.Described.KeepsPixels ? move.FrontSize + d : front + (d * move.WeightPerPixel));
            Set(move.Back, move.Back.Described.KeepsPixels ? move.BackSize - d : back - (d * move.WeightPerPixel));
        }

        // The weight a size gives the layout: none below 0, and none for a number that is not finite.
        private static double WeightOf(double size) => double.IsFinite(size) && size > 0 ? size : 0;

        private static void Set(Pane pane, double value)
        {
            Signal<double> size = pane.Described.Size;
            if (!size.Peek().Equals(value))
            {
                size.Set(value);
            }
        }

        // Moves a splitter so that the pane it acts on has a size, into the bounds.
        private void SetValue(Splitter splitter, double value)
        {
            Move move = Start(splitter);
            bool moved = false;
            Write(move, splitter.PrimaryIsFront ? value - move.FrontSize : move.BackSize - value, ref moved);
        }

        private void Act(in ActionEvent<SplitterAction> e)
        {
            if (SplitterOf(e.TargetNode) is not { } splitter)
            {
                e.Propagate();
                return;
            }

            switch (e.Action.Step)
            {
                case SplitterStep.Backward:
                    Step(splitter, -_options.KeyboardStep);
                    break;
                case SplitterStep.Forward:
                    Step(splitter, _options.KeyboardStep);
                    break;
                case SplitterStep.ToMinimum:
                    ToEnd(splitter, smallest: true);
                    break;
                case SplitterStep.ToMaximum:
                    ToEnd(splitter, smallest: false);
                    break;
                case SplitterStep.ToggleCollapse:
                    if (splitter.Primary is not { Described.Collapsible: true } primary)
                    {
                        e.Propagate();
                        return;
                    }

                    primary.Collapsed.Set(!primary.Collapsed.Peek());
                    break;
                default:
                    if (_dragged != splitter)
                    {
                        e.Propagate();
                        return;
                    }

                    // The two panes as they were at the press, and the panes the drag weighed as they were before it, a collapsed one
                    // collapsed again. Only a value that changed is written: a drag that moved nothing writes nothing.
                    Move drag = _drag;
                    Set(drag.Front, drag.FrontValue);
                    Set(drag.Back, drag.BackValue);
                    foreach (Pane pane in _order)
                    {
                        pane.Restore();
                    }

                    StopDrag();
                    SetCollapsed(drag.Front, drag.FrontCollapsed);
                    SetCollapsed(drag.Back, drag.BackCollapsed);
                    break;
            }
        }

        // Gives the pane a splitter acts on the smallest or the largest size the splitter can give it: Home and End.
        private void ToEnd(Splitter splitter, bool smallest)
        {
            Move move = Start(splitter);
            bool moved = false;
            Write(move, splitter.PrimaryIsFront == smallest ? move.Low : move.High, ref moved);
        }

        private void Step(Splitter splitter, double distance)
        {
            bool moved = false;
            Write(Start(splitter), distance, ref moved);
        }

        private static void SetCollapsed(Pane pane, bool collapsed)
        {
            if (pane.Collapsed.Peek() != collapsed)
            {
                pane.Collapsed.Set(collapsed);
            }
        }

        private Splitter? SplitterOf(NodeHandle node)
        {
            foreach (Splitter splitter in _splitters)
            {
                if (_tree.IsInSubtree(node, splitter.Band))
                {
                    return splitter;
                }
            }

            return null;
        }

        private float Along(in PointerEvent e) => _vertical ? e.Position.Y : e.Position.X;

        // A press on a band drags its splitter; a second press of a double click gives its two panes the sizes they were made with.
        private void Down(in PointerEvent e)
        {
            if (e.Button != PointerButton.Left || _dragged is not null || SplitterOf(e.TargetNode) is not { } splitter)
            {
                return;
            }

            e.StopPropagation();
            if (e.ClickCount == 2)
            {
                Move move = Start(splitter);
                Set(move.Front, move.Front.Initial);
                Set(move.Back, move.Back.Initial);
                return;
            }

            e.Capture(new Element(_tree, splitter.Band));
            (_drag, _dragMoved) = (Start(splitter), false);
            (_dragged, _input, _pointerId, _pressedAt) = (splitter, e.Input, e.PointerId, Along(e));
            splitter.Dragging.Set(true);
        }

        private void MovePointer(in PointerEvent e)
        {
            if (_dragged is null || e.PointerId != _pointerId)
            {
                return;
            }

            e.StopPropagation();
            Write(_drag, Along(e) - _pressedAt, ref _dragMoved);
        }

        private void Up(in PointerEvent e)
        {
            if (_dragged is null || e.PointerId != _pointerId || e.Button != PointerButton.Left)
            {
                return;
            }

            e.StopPropagation();
            EndDrag();
        }

        // A lost capture (the window went inactive) ends the drag as a release does.
        private void Cancel(in PointerEvent e)
        {
            if (_dragged is not null && e.PointerId == _pointerId)
            {
                EndDrag();
            }
        }

        // Ends the drag and lets the pointer go: the drag ends for a reason other than the pointer's.
        private void StopDrag()
        {
            (WindowInput? input, int pointer) = (_input, _pointerId);
            EndDrag();
            input?.CapturePointer(pointer, default);
        }

        private void EndDrag()
        {
            Splitter? dragged = _dragged;
            (_dragged, _input, _drag) = (null, null, default);
            foreach (Pane pane in _order)
            {
                pane.Forget();
            }

            dragged?.Dragging.Set(false);
        }

        // The two panes of a splitter at the start of a move: their layout's sizes, their signals' values, whether they were collapsed,
        // the weight one pixel of the room is, and how far the splitter can go back (Low, at most 0) and on (High, at least 0).
        private readonly struct Move(Pane front, Pane back, double frontSize, double backSize, double weightPerPixel, double low, double high)
        {
            // The same, with whether the panes were collapsed before the move gave them back, and whether it gave the weights that
            // added up to 0 the weight 1.
            public Move(in Move move, bool frontCollapsed, bool backCollapsed, bool weighed)
                : this(move.Front, move.Back, move.FrontSize, move.BackSize, move.WeightPerPixel, move.Low, move.High) =>
                (FrontCollapsed, BackCollapsed, Weighed) = (frontCollapsed, backCollapsed, weighed);

            public Pane Front { get; } = front;

            public Pane Back { get; } = back;

            public double FrontSize { get; } = frontSize;

            public double BackSize { get; } = backSize;

            public double FrontValue { get; } = front.Described.Size.Peek();

            public double BackValue { get; } = back.Described.Size.Peek();

            public bool FrontCollapsed { get; }

            public bool BackCollapsed { get; }

            public double WeightPerPixel { get; } = weightPerPixel;

            public double Low { get; } = low;

            public double High { get; } = high;

            // Whether the weights shown added up to 0, so that the move counts each as 1 and makes it 1 at its first write.
            public bool Weighed { get; }
        }

        /// <summary>
        /// One pane: its key, its item, its description, its scopes and its panel, and the size it was made with.
        /// </summary>
        private sealed class Pane
        {
            private readonly SplitViewState<T, TKey> _view;
            private readonly Signal<SplitPane> _described;
            private Signal<bool>? _own;
            private bool _paused;

            // What the pane had before a drag made its weight of 0 into 1: its size and the size a double click gives back.
            private bool _saved;
            private double _savedSize;
            private double _savedInitial;

            public Pane(SplitViewState<T, TKey> view, TKey key, Signal<T> item, SplitPane described)
            {
                (_view, Key, Item) = (view, key, item);
                _described = Signal.Create(described);
                Initial = described.Size.Peek();
            }

            public TKey Key { get; }

            public Signal<T> Item { get; }

            public int Generation { get; set; }

            public ScopeHandle Holder { get; set; }

            public ScopeHandle Content { get; set; }

            public NodeHandle Panel { get; set; }

            // The size of the pane's first signal when the pane was made, which a double click gives back.
            public double Initial { get; private set; }

            public SplitPane Described => _described.Peek();

            // The weight the layout has.
            public double Weight => WeightOf(Described.Size.Peek());

            // Whether the pane is collapsed: the app's signal, else one of the pane's own.
            public Signal<bool> Collapsed => Described.IsCollapsed ?? (_own ??= Signal.Create(false));

            // Makes 1 the size a double click gives back, as a move gives the pane the weight 1; a drag first keeps what the pane
            // had, once, so that a second weighing (a key before the pointer moves, then the pointer) keeps the first values.
            public void Weighed(bool save)
            {
                if (save && !_saved)
                {
                    (_saved, _savedSize, _savedInitial) = (true, Described.Size.Peek(), Initial);
                }

                Initial = 1;
            }

            // Gives the pane back what it had before the drag weighed it, the size exactly, NaN as NaN.
            public void Restore()
            {
                if (_saved)
                {
                    Set(this, _savedSize);
                    Initial = _savedInitial;
                    _saved = false;
                }
            }

            public void Forget() => _saved = false;

            public void Describe(SplitPane described)
            {
                SplitPane old = _described.Peek();
                if (old == described)
                {
                    return;
                }

                if (!ReferenceEquals(old.Size, described.Size))
                {
                    Initial = described.Size.Peek();
                }

                _described.Set(described);
                if (old.Name != described.Name)
                {
                    Name();
                }
            }

            // Makes the panel a group named as the pane, which its splitter's Controls relation points at (design §13.1, round 5's
            // question 8).
            public void Name()
            {
                UiTree tree = _view._tree;
                if (tree.Nodes.IsAlive(Panel))
                {
                    tree.SetPartAccessibility(Panel, new AccessibilityInfo { Role = SemanticsRole.Group, Name = Described.Name });
                }
            }

            // Sizes the panel from the description and the size, and hides and pauses a collapsed one. The layout gives each weight
            // pane its share of the free room only when the weights shown add up to 1 or more, as CSS's flex-grow does; weights that
            // add up to less are scaled to 1, so that the panes fill the view (a pane of weight 0.85 beside one that keeps pixels
            // would leave 15 % of the room empty), and weights that add up to 0 count as 1 each (design §13.1, round 5's questions 14
            // and 19).
            public void Apply()
            {
                SplitPane described = _described.Get();
                double size = described.Size.Get();
                bool collapsed = Collapsed.Get();
                _ = _view._panes.Get();
                double total = 0;
                foreach (Pane pane in _view._order)
                {
                    SplitPane other = pane._described.Get();
                    double weight = WeightOf(other.Size.Get());
                    total += !other.KeepsPixels && !pane.Collapsed.Get() ? weight : 0;
                }

                UiTree tree = _view._tree;
                if (!tree.Nodes.IsAlive(Panel))
                {
                    return;
                }

                LayoutStyle style = tree.WrittenStyleOf(Panel);
                float value = double.IsFinite(size) && size > 0 ? (float)size : 0;
                Length min = Length.Px((float)Math.Max(0, described.Minimum));
                Length max = double.IsPositiveInfinity(described.Maximum) ? Length.Auto : Length.Px((float)Math.Max(0, described.Maximum));
                LayoutStyle next = style with
                {
                    Hidden = collapsed,
                    FlexGrow =
                        described.KeepsPixels ? 0
                        : total == 0 ? 1
                        : total < 1 ? (float)(value / total)
                        : value,
                    FlexShrink = 1,
                    FlexBasis = Length.Px(described.KeepsPixels ? value : 0),
                    MinWidth = _view._vertical ? style.MinWidth : min,
                    MaxWidth = _view._vertical ? style.MaxWidth : max,
                    MinHeight = _view._vertical ? min : style.MinHeight,
                    MaxHeight = _view._vertical ? max : style.MaxHeight,
                    OverflowX = Overflow.Clip,
                    OverflowY = Overflow.Clip,
                };
                if (next != style)
                {
                    tree.SetStyle(Panel, next);
                }

                if (collapsed != _paused)
                {
                    _paused = collapsed;
                    if (collapsed)
                    {
                        Scope.Pause(Content);
                    }
                    else
                    {
                        Scope.Resume(Content);
                    }
                }
            }
        }

        /// <summary>
        /// One splitter: its line in the layout, the band over it that takes the pointer, the focus, and the keys, and what it tells
        /// assistive technology.
        /// </summary>
        private sealed class Splitter : IAccessibilityRange
        {
            private static readonly AccessibilityInfo AcrossInfo = new()
            {
                Role = SemanticsRole.Separator,
                Orientation = SemanticsOrientation.Vertical,
            };

            private static readonly AccessibilityInfo DownInfo = new()
            {
                Role = SemanticsRole.Separator,
                Orientation = SemanticsOrientation.Horizontal,
            };

            private readonly SplitViewState<T, TKey> _view;
            private NodeHandle _controls;

            public Splitter(SplitViewState<T, TKey> view)
            {
                _view = view;
                UiTree tree = view._tree;
                SemanticsOrientation line = view._vertical ? SemanticsOrientation.Horizontal : SemanticsOrientation.Vertical;
                Element look = view._options.Splitter?.Invoke(new SplitterLook(line, Dragging, Focused)) ?? Box();
                ErrorNode.Verify(tree, look, "The splitter of SplitView must be a node of the same window with no parent.");
                Element slot = Box(look);
                LineStyle(tree, slot.Node);
                Line = slot.Node;
                float hit = (float)view._options.HitThickness;
                Element band = Box()
                    .Focusable()
                    .Cursor(view._vertical ? CursorKind.ResizeNS : CursorKind.ResizeEW)
                    .PartKeyContext(view.Context)
                    .OnSetRangeValue(value => _view.SetValue(this, value))
                    .OnIncrement(() => _view.SetValue(this, Range.Value + view._options.KeyboardStep))
                    .OnDecrement(() => _view.SetValue(this, Range.Value - view._options.KeyboardStep))
                    .On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent e) => Focus(e.TargetNode, true))
                    .On(FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent e) => Focus(e.TargetNode, false));
                Band = band.Node;
                LayoutStyle style = tree.WrittenStyleOf(Band);
                tree.SetStyle(
                    Band,
                    style with
                    {
                        Position = Position.Absolute,
                        Inset = new EdgeInsets<LengthPercentageAuto>(
                            LengthPercentageAuto.Px(0),
                            LengthPercentageAuto.Px(0),
                            view._vertical ? LengthPercentageAuto.Px(0) : LengthPercentageAuto.Auto,
                            view._vertical ? LengthPercentageAuto.Auto : LengthPercentageAuto.Px(0)
                        ),
                        Width = view._vertical ? Length.Auto : Length.Px(hit),
                        Height = view._vertical ? Length.Px(hit) : Length.Auto,
                    }
                );
                tree.SetPartAccessibility(Band, view._vertical ? DownInfo : AcrossInfo);
                tree.SetAccessibilityRange(Band, this);
            }

            public ScopeHandle Scope { get; set; }

            public NodeHandle Line { get; }

            public NodeHandle Band { get; }

            public Signal<bool> Dragging { get; } = Signal.Create(false);

            public Signal<bool> Focused { get; } = Signal.Create(false);

            public Pane? Front { get; private set; }

            public Pane? Back { get; private set; }

            // The range assistive technology was last told, or null when it must be told again.
            public SemanticsRange? Told { get; set; }

            // Whether the splitter acts on the pane before it: when that one collapses (design §13.1, round 1's question 8).
            public bool PrimaryIsFront => Front!.Described.Collapsible;

            public Pane? Primary =>
                Front is null ? null
                : PrimaryIsFront ? Front
                : Back;

            /// <summary>
            /// Gets the range assistive technology reads; a splitter always has one.
            /// </summary>
            public SemanticsRange Range
            {
                get
                {
                    if (Front is null)
                    {
                        return default;
                    }

                    // The size of the pane the splitter acts on, between the sizes the splitter can give it now (design §13.1,
                    // round 5's question 2).
                    Move move = _view.Measure(this);
                    bool front = PrimaryIsFront;
                    double value = front ? move.FrontSize : move.BackSize;
                    double low = front ? move.FrontSize + move.Low : move.BackSize - move.High;
                    double high = front ? move.FrontSize + move.High : move.BackSize - move.Low;
                    double step = _view._options.KeyboardStep;
                    return new SemanticsRange(Math.Min(low, value), Math.Max(high, value), value, step);
                }
            }

            /// <inheritdoc/>
            SemanticsRange? IAccessibilityRange.Range => Range;

            /// <inheritdoc/>
            public string? ValueText => null;

            /// <inheritdoc/>
            public string? Name
            {
                get
                {
                    string? name = Primary?.Described.Name;
#if DEBUG
                    if (name is null)
                    {
                        Invariant.Fail("A splitter of SplitView acts on a pane with no name (SplitPane.Name).");
                    }
#endif
                    return name;
                }
            }

            // Puts the splitter between two panes, and points its Controls relation at the pane it acts on.
            public void Between(Pane front, Pane back)
            {
                // A drag writes the signals of the panes it started between; other panes end it.
                if (_view._dragged == this && (front != Front || back != Back))
                {
                    _view.StopDrag();
                }

                (Front, Back) = (front, back);
                UiTree tree = _view._tree;
                NodeHandle controls = Primary!.Panel;
                if (controls != _controls)
                {
                    if (!_controls.IsNone && tree.Nodes.IsAlive(Band))
                    {
                        tree.RemoveAccessibilityRelation(Band, AccessibilityRelation.Controls, _controls);
                    }

                    _controls = controls;
                    tree.AddAccessibilityRelation(Band, AccessibilityRelation.Controls, controls);
                }

                Told = null;
                tree.MarkAccessibilitySelf(Band);
            }

            // The line takes its look's thickness and does not shrink.
            private static void LineStyle(UiTree tree, NodeHandle line)
            {
                LayoutStyle style = tree.WrittenStyleOf(line);
                tree.SetStyle(line, style with { FlexShrink = 0 });
            }

            private void Focus(NodeHandle target, bool focused)
            {
                if (target == Band && Focused.Peek() != focused)
                {
                    Focused.Set(focused);
                }
            }
        }
    }
}
