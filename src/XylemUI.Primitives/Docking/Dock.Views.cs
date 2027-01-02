using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The dock's tree: the views of the layout's groups and splits, and how they follow a new layout (design §13.1, "ドッキング").
/// </content>
public static partial class Primitive
{
    private sealed partial class DockState
    {
        private readonly EmptyView _empty;
        private readonly Dictionary<NodeHandle, GroupView> _groupAt = [];
        private readonly Dictionary<string, GroupView> _groupOf = [];

        // The views of the parts shown, in the order of F6: the documents, then the left, the top, the right, and the bottom edge.
        private readonly List<DockNodeView> _order = [];
        private readonly List<DockNodeView> _live = [];
        private readonly List<DockNodeView> _gone = [];
        private readonly List<Panel> _gonePanels = [];

        // The number of the last choice of the layout that was brought into view.
        private long _seenChoice;
        private string? _appliedZoom;
        private int _generation;
        private bool _settling;

        // The layout or the zoomed panel changed.
        private void Changed()
        {
            DockLayout layout = _layout.Get();
            string? zoomed = _zoomed.Get();
            InOwner(() => Apply(layout, zoomed));
        }

        private void Apply(DockLayout layout, string? zoomed)
        {
            KeepFocus();
            if (!TakePanels(layout))
            {
                Settle();
                return;
            }

            var groups = new List<(DockGroup Model, Area Area)>();
            Collect(layout.Documents, _documents, groups);
            foreach (Area edge in _edges)
            {
                if (EdgeOf(layout, edge).Content is { } content)
                {
                    Collect(content, edge, groups);
                }
            }

            GroupView?[] views = Match(groups);

            _generation++;
            _groupOf.Clear();
            for (int i = 0; i < groups.Count; i++)
            {
                (DockGroup model, Area area) = groups[i];
                GroupView view = views[i] ??= Make(() => new GroupView(this, model, area));
                view.Generation = _generation;
                view.Area = area;
                view.Take(model);
                foreach (string id in model.Panels)
                {
                    _groupOf[id] = view;
                }
            }

            int next = 0;
            SetRoot(_documents, layout.Documents, views, ref next);
            foreach (Area edge in _edges)
            {
                DockEdge model = EdgeOf(layout, edge);
                SetRoot(edge, model.Content, views, ref next);
                if (!edge.Folded.Peek().SequenceEqual(model.AutoHidden))
                {
                    edge.Folded.Set(model.AutoHidden);
                }

                // A size the layout did not change leaves the signal alone: a line may be dragged now.
                if (edge.Written != model.Size)
                {
                    edge.Written = model.Size;
                    edge.Size.Set(model.Size);
                }
            }

            _order.Clear();
            if (_documents.Root.Peek() == _empty)
            {
                _order.Add(_empty);
            }

            _order.AddRange(views!);
            for (int i = _live.Count - 1; i >= 0; i--)
            {
                if (_live[i].Generation != _generation)
                {
                    _gone.Add(_live[i]);
                    _live.RemoveAt(i);
                }
            }

            _recent.RemoveAll(v => v != _empty && v.Generation != _generation);
            GroupView? zoomView = zoomed is null ? null : _groupOf.GetValueOrDefault(zoomed);

            // The panel chosen since the last layout comes into view: a zoom that hides it ends (the owner's answer, Issue #2181,
            // question 5), unless the app wrote the zoom in the same update, and a folded tool slides out. The choices are numbered, so
            // that an old layout the app sets again brings nothing into view.
            string? slide = null;
            if (layout.Chosen is { } chosen && chosen.Number > _seenChoice)
            {
                _seenChoice = chosen.Number;
                bool folded = Array.Exists(_edges, e => e.Folded.Peek().Contains(chosen.Id));
                if (zoomed == _appliedZoom && (folded || (_groupOf.TryGetValue(chosen.Id, out GroupView? at) && at != zoomView)))
                {
                    zoomView = null;
                }

                slide = folded && zoomView is null ? chosen.Id : null;
            }

            if (zoomed is not null && zoomView is null)
            {
                _zoomed.Set(null);
                zoomed = null;
            }

            ShowZoomed(zoomView);
            if (_slid.Peek() is { } slid && !Array.Exists(_edges, e => e.Folded.Peek().Contains(slid)))
            {
                _slid.Set(null);
            }

            DropSlides();
            if (slide is not null)
            {
                Reveal(slide);
            }

            _appliedZoom = zoomed;
            SayClosed();
            Settle();
        }

        private static DockEdge EdgeOf(DockLayout layout, Area edge) =>
            edge.Side switch
            {
                DockSide.Left => layout.Left,
                DockSide.Top => layout.Top,
                DockSide.Right => layout.Right,
                _ => layout.Bottom,
            };

        // The groups of a tree that hold a panel, in the order of the tree.
        private static void Collect(DockNode node, Area area, List<(DockGroup Model, Area Area)> groups)
        {
            if (node is DockGroup { Panels.Count: > 0 } group)
            {
                groups.Add((group, area));
            }
            else if (node is DockSplit split)
            {
                foreach (DockNode child in split.Children)
                {
                    Collect(child, area, groups);
                }
            }
        }

        // Asks for the definition of each panel of the layout. A panel with none leaves the layout, which comes back without it: false.
        private bool TakePanels(DockLayout layout)
        {
            List<string>? missing = null;
            int generation = _generation + 1;
            foreach (string id in PanelsOf(layout))
            {
                if (layout.Panels(id) is not { } definition)
                {
                    (missing ??= []).Add(id);
                }
                else if (_panels.TryGetValue(id, out Panel? panel))
                {
                    panel.Generation = generation;
                    if (!ReferenceEquals(panel.Definition.Peek(), definition))
                    {
                        panel.Definition.Set(definition);
                    }
                }
                else
                {
                    _panels.Add(id, new Panel(definition) { Generation = generation });
                }
            }

            if (missing is not null)
            {
                _layout.Set(DockEdits.Without(layout, missing));
                return false;
            }

            foreach ((string id, Panel panel) in _panels)
            {
                if (panel.Generation != generation)
                {
                    _ = _panels.Remove(id);
                    _gonePanels.Add(panel);
                }
            }

            return true;
        }

        // Every panel of a layout, the closed tools and the floating ones too, whose content is kept.
        private static IEnumerable<string> PanelsOf(DockLayout layout)
        {
            IEnumerable<string> trees = PanelsOf(layout.Documents).Concat(layout.Floating.SelectMany(w => PanelsOf(w.Content)));
            foreach (DockEdge edge in (DockEdge[])[layout.Left, layout.Top, layout.Right, layout.Bottom])
            {
                trees = trees.Concat(edge.Content is { } content ? PanelsOf(content) : []).Concat(edge.AutoHidden);
            }

            return trees.Concat(layout.Hidden.Select(h => h.Id));
        }

        private static IEnumerable<string> PanelsOf(DockNode node) =>
            node switch
            {
                DockGroup group => group.Panels,
                DockSplit split => split.Children.SelectMany(PanelsOf),
                _ => [],
            };

        // The view of each group: the old one that has the most panels in common with it, each view for one group. The nodes of a group
        // then stay when a panel joins it or leaves it. A group of the documents and one of an edge have tabs of two kinds, so neither
        // takes the other's view.
        private GroupView?[] Match(List<(DockGroup Model, Area Area)> groups)
        {
            var views = new GroupView?[groups.Count];
            var pairs = new List<(int Shared, int Group, GroupView View)>();
            for (int i = 0; i < groups.Count; i++)
            {
                foreach (IGrouping<GroupView, string> shared in groups[i].Model.Panels.Where(_groupOf.ContainsKey).GroupBy(id => _groupOf[id]))
                {
                    if ((shared.Key.Area == _documents) == (groups[i].Area == _documents))
                    {
                        pairs.Add((shared.Count(), i, shared.Key));
                    }
                }
            }

            var taken = new HashSet<GroupView>();
            foreach ((_, int group, GroupView view) in pairs.OrderByDescending(static p => p.Shared))
            {
                if (views[group] is null && taken.Add(view))
                {
                    views[group] = view;
                }
            }

            return views;
        }

        private void SetRoot(Area area, DockNode? model, GroupView?[] views, ref int next)
        {
            DockNodeView? root = model switch
            {
                null => null,
                DockGroup { Panels.Count: 0 } => _empty,
                _ => ViewOf(model, views, ref next),
            };
            if (root is not null)
            {
                root.Parent = null;
            }

            if (area.Root.Peek() != root)
            {
                area.Root.Set(root);
            }
        }

        // The view of a node of the tree. A split keeps the view of the old split of its axis that held one of its children, so that only
        // the groups that moved are placed again.
        private DockNodeView ViewOf(DockNode model, GroupView?[] views, ref int next)
        {
            if (model is not DockSplit split)
            {
                return views[next++]!;
            }

            var children = new DockNodeView[split.Children.Count];
            for (int i = 0; i < children.Length; i++)
            {
                children[i] = ViewOf(split.Children[i], views, ref next);
            }

            SplitNodeView view = Array.Find(children, c => c.Parent is { } p && p.Axis == split.Axis && p.Generation != _generation)?.Parent
                ?? Make(() => new SplitNodeView(this, split));
            view.Generation = _generation;
            view.Take(split, children);
            foreach (DockNodeView child in children)
            {
                child.Parent = view;
            }

            return view;
        }

        // Makes a view in a scope of its own under the dock's.
        private T Make<T>(Func<T> make)
            where T : DockNodeView
        {
            T view = null!;
            ScopeHandle holder = Scope.Create(() => view = make(), "Dock view");
            view.Holder = holder;
            _live.Add(view);
            return view;
        }

        // Places a group over the whole dock, or gives it back to its place in the tree, which stays as it is behind it.
        private void ShowZoomed(GroupView? group)
        {
            if (_zoomShown.Peek() != group)
            {
                _zoomShown.Set(group);
                Hide(_main, group is not null);
                Hide(_front, group is null);
                if (group is not null)
                {
                    _slid.Set(null);
                }
            }
        }

        // Runs what waits for the effects to have built the new tree: the views and the panels that left go away, and the focus goes on.
        private void Settle()
        {
            if (!_settling)
            {
                _settling = true;
                ReactiveRuntime.WhenSettled(() => InOwner(Settled));
            }
        }

        private void Settled()
        {
            _settling = false;
            foreach (DockNodeView view in _gone)
            {
                Scope.Dispose(view.Holder);
            }

            _gone.Clear();
            foreach (Panel panel in _gonePanels)
            {
                panel.Content.Dispose();
            }

            _gonePanels.Clear();
            RestoreFocus();
        }

        // Writes the shares of a split, once its line is let go.
        private void Resize(DockSplit split, double[] sizes) => _layout.Set(DockEdits.Resize(_layout.Peek(), split, sizes));

        // Writes the sizes of the edges to the layout, once the line that changes one is let go; while it is dragged, this effect reads
        // nothing else, so a frame of the drag runs nothing here.
        private void CommitEdges()
        {
            if (_edgeDrag.Get())
            {
                return;
            }

            Span<double> sizes = [_edges[0].Size.Get(), _edges[1].Size.Get(), _edges[2].Size.Get(), _edges[3].Size.Get()];
            bool changed = false;
            for (int i = 0; i < sizes.Length; i++)
            {
                changed |= sizes[i] != _edges[i].Written;
            }

            if (changed)
            {
                _layout.Set(DockEdits.ResizeEdges(_layout.Peek(), sizes));
            }
        }

        // A node of the tree the dock shows.
        private abstract class DockNodeView
        {
            // The split that holds the node; null for the root of an area.
            public SplitNodeView? Parent { get; set; }

            public ScopeHandle Holder { get; set; }

            // The layout pass that saw the node last (_generation).
            public int Generation { get; set; }

            // The least size: a group's is the largest of its panels', and a split's the sum along its axis.
            public abstract IReadOnlySignal<Size> Minimum { get; }

            // The name of the line that acts on the node: the title of its first group's selected panel.
            public abstract string Name { get; }

            // Makes the node's element, in the place that shows it.
            public abstract Element Build();

            // Gives the node a box, and each part under it its own (Boxes): a part takes the box itself.
            public virtual void Lay(
                (double Left, double Top, double Right, double Bottom) box,
                Dictionary<DockNodeView, (double Left, double Top, double Right, double Bottom)> boxes
            ) => boxes[this] = box;
        }

        // The documents' area with no panel: the app's content, or nothing.
        private sealed class EmptyView(DockState dock) : DockNodeView
        {
            public NodeHandle Node { get; private set; }

            // The default of DockPanel.MinimumSize.
            public override IReadOnlySignal<Size> Minimum { get; } = Signal.Create(new Size(100, 100));

            public override string Name => string.Empty;

            public override Element Build()
            {
                Element element = dock._options.Empty?.Invoke() ?? Box();
                Node = element.Node;
                return element;
            }
        }

        // A group: its tabs over the content of the selected one, as one movable content.
        private sealed class GroupView : DockNodeView
        {
            private readonly DockState _dock;
            private readonly Signal<IReadOnlyList<string>> _shown;
            private readonly Signal<string> _selected;
            private readonly Signal<Area> _area;
            private TabsState<string, string>? _tabs;

            public GroupView(DockState dock, DockGroup model, Area area)
            {
                (_dock, Model) = (dock, model);
                _area = Signal.Create(area);
                _shown = Signal.Create(model.Panels);
                _selected = Signal.Create(model.Selected);
                View = MovableContent.Create(Content, "Dock group");
                Minimum = Computed.Create(() =>
                {
                    var least = default(Size);
                    foreach (string id in _shown.Get())
                    {
                        if (dock._panels.TryGetValue(id, out Panel? panel))
                        {
                            Size size = panel.Definition.Get().MinimumSize;
                            least = new Size(Math.Max(least.Width, size.Width), Math.Max(least.Height, size.Height));
                        }
                    }

                    return least;
                });
                _ = Effect.Create(() =>
                {
                    // The tabs selected another panel: the layout takes it.
                    string id = _selected.Get();
                    if (id != Model.Selected && dock._groupOf.GetValueOrDefault(id) == this)
                    {
                        dock._layout.Set(dock._layout.Peek().Select(id));
                    }
                });
            }

            public MovableContent View { get; }

            public DockGroup Model { get; private set; }

            public Area Area
            {
                get => _area.Peek();
                set => _area.Set(value);
            }

            // The node of the tabs and the content, once made.
            public NodeHandle Node { get; private set; }

            // The node of the group that had the focus last.
            public NodeHandle LastFocused { get; set; }

            public override IReadOnlySignal<Size> Minimum { get; }

            public override string Name => _dock._panels.TryGetValue(_selected.Get(), out Panel? panel) ? panel.Title.Get() : string.Empty;

            public void Take(DockGroup model)
            {
                Model = model;
                if (!_shown.Peek().SequenceEqual(model.Panels))
                {
                    _shown.Set(model.Panels);
                }

                if (_selected.Peek() != model.Selected)
                {
                    _selected.Set(model.Selected);
                }
            }

            // The group's place in the tree, which is empty while the zoom shows the group.
            public override Element Build() =>
                Row()
                    .For(
                        Computed.Create<IReadOnlyList<GroupView>>(() => _dock._zoomShown.Get() == this ? [] : [this]),
                        static g => g,
                        g => Fill(_dock.Placed(g.Get().View))
                    );

            // Selects a tab, with the focus going with it.
            public void Select(string id) => _tabs!.Select(id, _tabs.Strip.NodeOf(id));

            // The height of the strip of tabs, over the content.
            public float StripHeight => _dock._tree.Nodes.GetRef(_tabs!.Strip.Frame).Layout.Rect.Height;

            public bool IsOnTabs(NodeHandle node) => _tabs is not null && _dock._tree.IsInSubtree(node, _tabs.Strip.List);

            // Gives the focus to the selected tab.
            public void FocusTab() => FocusSelected(_tabs!.Strip, _dock._tree);

            // Gives the focus to the content of the selected tab, else to the tab.
            public void FocusContent() => _tabs!.FocusContent();

            private Element Content()
            {
                _tabs = new TabsState<string, string>(_selected)
                {
                    Prepare = strip =>
                    {
                        strip.Home = _dock;
                        strip.Takes = id => _dock.TakesTab(this, id);
                        strip.Arrived = (id, index) => _dock.Drop(id, layout => DockEdits.MoveTo(layout, id, Model.Selected, index), Area);
                    },
                };
                DockGroupDress? dress = _dock._dress.Group?.Invoke(Look());
                var options = new TabStripOptions<string>
                {
                    IsClosable = id => _dock.Allows(id, static p => p.CanClose),
                    CloseRequested = _dock.Close,
                    IsMovable = id => _dock.Allows(id, static p => p.CanMove),
                    MoveRequested = (id, index) => _dock._layout.Set(DockEdits.Reorder(_dock._layout.Peek(), id, index)),
                };
                Element element = _tabs.Build(
                    _shown,
                    static id => id,
                    TabStripState<string, string>.LookOf(look => _dock.TabLook(look, dress)),
                    id => _dock.Used(id.Get(), _dock.Placed(_dock._panels[id.Get()].Content)),
                    dress?.Strip?.Invoke(options) ?? options,
                    null
                );
                dress?.Root?.Invoke(element);
                _ = _tabs.Content.FlexBasis(0);
                Node = element.Node;
                _ = new Element(_dock._tree, _tabs.Strip.Frame).On(PointerEventKind.Down, EventPhase.Bubble, PressStrip);
                _dock._groupAt[Node] = this;
                Scope.OnCleanup(() => _dock._groupAt.Remove(Node));
                return element;
            }

            private DockGroupLook Look() =>
                new()
                {
                    IsDocuments = Area.Side is null,
                    Panels = _shown,
                    Selected = _selected,
                    IsActive = Computed.Create(() => _dock._active.Get() == this),
                    IsZoomed = Computed.Create(() => _dock._zoomShown.Get() == this),
                    ToggleZoom = ToggleZoom,
                    PanelOf = id => _dock._panels[id].Look,
                    Tool = new DockToolLook
                    {
                        CanFold = Computed.Create(() =>
                            _dock._panels.TryGetValue(_selected.Get(), out Panel? panel) && CanFold(panel.Definition.Get(), _area.Get())
                        ),
                        CanClose = Computed.Create(() => _dock.Allows(_selected.Get(), static p => p.CanClose)),
                        ToggleFold = () => _ = _dock.Fold(Model.Selected, this),
                        Close = () => _ = _dock.TryClose(Model.Selected),
                        Menu = () => _dock.MenuOf(Model.Selected),
                    },
                };

            private void ToggleZoom() => _dock._zoomed.Set(_dock._zoomShown.Peek() == this ? null : Model.Selected);

            // A double press on an empty part of the strip zooms the group, and ends the zoom.
            private void PressStrip(in PointerEvent e)
            {
                if (e.Button == PointerButton.Left && e.ClickCount == 2 && _tabs!.Strip.IsBlank(e.TargetNode))
                {
                    ToggleZoom();
                }
            }
        }

        // A split: a split view of the views of its children.
        private sealed class SplitNodeView : DockNodeView
        {
            private readonly DockState _dock;
            private readonly Signal<IReadOnlyList<Share>> _children = Signal.Create<IReadOnlyList<Share>>([]);
            private readonly Signal<bool> _dragging = Signal.Create(false);
            private DockSplit _model;

            public SplitNodeView(DockState dock, DockSplit model)
            {
                (_dock, _model, Axis) = (dock, model, model.Axis);
                Minimum = Computed.Create(() =>
                {
                    var least = default(Size);
                    foreach (Share child in _children.Get())
                    {
                        Size size = child.View.Minimum.Get();
                        least =
                            Axis == SemanticsOrientation.Horizontal
                                ? new Size(least.Width + size.Width, Math.Max(least.Height, size.Height))
                                : new Size(Math.Max(least.Width, size.Width), least.Height + size.Height);
                    }

                    return least;
                });
                _ = Effect.Create(Commit);
            }

            public SemanticsOrientation Axis { get; }

            public override IReadOnlySignal<Size> Minimum { get; }

            public override string Name => _children.Get() is [var first, ..] ? first.View.Name : string.Empty;

            public void Take(DockSplit model, DockNodeView[] children)
            {
                _model = model;
                IReadOnlyList<Share> old = _children.Peek();
                var shares = new Share[children.Length];
                bool same = old.Count == children.Length;
                for (int i = 0; i < children.Length; i++)
                {
                    Share? kept = old.FirstOrDefault(s => s.View == children[i]);
                    same = same && kept is not null && old[i] == kept;
                    shares[i] = kept ?? new Share(children[i], model.Sizes[i]);
                    if (shares[i].Written != model.Sizes[i])
                    {
                        // A share the layout did not change leaves the signal alone: a line may be dragged now.
                        shares[i].Written = model.Sizes[i];
                        shares[i].Size.Set(model.Sizes[i]);
                    }
                }

                if (!same)
                {
                    _children.Set(shares);
                }
            }

            public override Element Build() =>
                SplitView(
                    Computed.Create<IReadOnlyList<SharePane>>(() => [.. _children.Get().Select(PaneOf)]),
                    static p => p.Share.View,
                    static p => p.Pane,
                    static p => p.Get().Share.View.Build().HeightFraction(1),
                    new SplitViewOptions { Orientation = Axis, Splitter = _dock.Line(_dragging) }
                );

            public override void Lay(
                (double Left, double Top, double Right, double Bottom) box,
                Dictionary<DockNodeView, (double Left, double Top, double Right, double Bottom)> boxes
            )
            {
                bool across = Axis == SemanticsOrientation.Horizontal;
                double from = across ? box.Left : box.Top;
                double length = (across ? box.Right : box.Bottom) - from;
                foreach (Share child in _children.Peek())
                {
                    double to = from + (length * child.Written);
                    child.View.Lay(across ? box with { Left = from, Right = to } : box with { Top = from, Bottom = to }, boxes);
                    from = to;
                }
            }

            private SharePane PaneOf(Share share)
            {
                Size least = share.View.Minimum.Get();
                return new SharePane(
                    share,
                    new SplitPane(share.Size)
                    {
                        Minimum = Axis == SemanticsOrientation.Horizontal ? least.Width : least.Height,
                        Name = share.View.Name,
                    }
                );
            }

            // The layout takes the shares once the line that changes them is let go; while it is dragged, this effect reads nothing else.
            private void Commit()
            {
                if (_dragging.Get())
                {
                    return;
                }

                IReadOnlyList<Share> children = _children.Get();
                var sizes = new double[children.Count];
                double sum = 0;
                bool changed = false;
                for (int i = 0; i < sizes.Length; i++)
                {
                    sizes[i] = Math.Max(0, children[i].Size.Get());
                    sum += sizes[i];
                    changed |= sizes[i] != children[i].Written;
                }

                if (changed && sum > 0)
                {
                    _dock.Resize(_model, [.. sizes.Select(s => s / sum)]);
                }
            }

            // A child and its share of the split.
            private sealed class Share(DockNodeView view, double size)
            {
                public DockNodeView View { get; } = view;

                public Signal<double> Size { get; } = Signal.Create(size);

                // The share the layout had last.
                public double Written { get; set; } = size;
            }

            private sealed class SharePane(Share share, SplitPane pane)
            {
                public Share Share { get; } = share;

                public SplitPane Pane { get; } = pane;
            }
        }
    }
}
