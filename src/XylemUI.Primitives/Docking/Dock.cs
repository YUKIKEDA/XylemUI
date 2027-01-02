using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;
using ScopeRef = XylemUI.Handle<XylemUI.ScopeData>;

namespace XylemUI.Primitives;

/// <content>
/// The dock (design §13.1, "ドッキング").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a dock: the documents in the middle, split into groups of tabs, and the tools at the four edges, as the layout has them
    /// (design §13.1, "ドッキング"). The user selects, closes, and moves the tabs, drags the lines between the groups, and slides out the
    /// tools folded to an edge; each writes a new layout to the signal. The app changes the layout with the methods of
    /// <see cref="DockLayout"/>. A panel's content is made once, when it is first shown, and keeps its state and the focus wherever the
    /// panel goes, until the panel leaves the layout. The left and the right edge take the corners. A layout's floating windows are kept
    /// and not shown.
    /// </summary>
    /// <param name="layout">The layout, which the dock reads and writes.</param>
    /// <param name="options">What the dock asks the app; the defaults when <see langword="null"/>.</param>
    /// <returns>The dock. It has no size of its own: the parent stretches it, or the app gives it one.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Dock(Signal<DockLayout> layout, DockOptions? options = null) => ThemedDock(layout, options, new DockDress());

    /// <summary>
    /// Makes a dock with the looks of a theme (<see cref="Dock"/>).
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="options">What the dock asks the app; the defaults when <see langword="null"/>.</param>
    /// <param name="dress">The looks.</param>
    /// <returns>The dock.</returns>
    internal static Element ThemedDock(Signal<DockLayout> layout, DockOptions? options, DockDress dress)
    {
        ArgumentNullException.ThrowIfNull(layout);
        RequireScope(nameof(Dock));
        return new DockState(layout, options ?? new DockOptions(), dress).Element;
    }

    // One dock. The layout is the one source: an effect reads it and gives the parts of the tree their signals, and every act of the
    // user writes a new layout. A group's tabs and content are a movable content, and each panel's content is one inside it, so a group
    // keeps its nodes when the tree around it changes, and a panel when its group does.
    private sealed partial class DockState
    {
        private static readonly AccessibilityInfo FoldedInfo = new() { Role = SemanticsRole.Button, States = SemanticsStates.Expandable };
        private static readonly AccessibilityInfo SlidInfo = new()
        {
            Role = SemanticsRole.Button,
            States = SemanticsStates.Expandable | SemanticsStates.Expanded,
        };

        private readonly Signal<DockLayout> _layout;
        private readonly DockOptions _options;
        private readonly DockDress _dress;
        private readonly Signal<string?> _zoomed;
        private readonly IReadOnlySignal<PrimitiveStrings> _strings;
        private readonly ScopeRef _owner;
        private readonly UiTree _tree;
        private readonly NodeHandle _root;
        private readonly NodeHandle _main;

        // The place of the zoomed group, which takes the room of _main while there is one.
        private readonly NodeHandle _front;

        private readonly Dictionary<string, Panel> _panels = [];
        private readonly Area _documents = new(null);
        private readonly Area[] _edges = [new(DockSide.Left), new(DockSide.Top), new(DockSide.Right), new(DockSide.Bottom)];

        // Whether a line between an edge and the documents, or a slid-out tool's, is dragged: the layout takes the sizes at its end.
        private readonly Signal<bool> _edgeDrag = Signal.Create(false);

        // The tool slid out over the content, or null.
        private readonly Signal<string?> _slid = Signal.Create<string?>(null);
        private readonly Signal<GroupView?> _zoomShown = Signal.Create<GroupView?>(null);

        // The group the focus is in, or null.
        private readonly Signal<GroupView?> _active = Signal.Create<GroupView?>(null);
        private readonly Dictionary<string, NodeHandle> _buttons = [];

        // The column between the left and the right edge: the top edge, the documents, the bottom edge, and the names folded to the two.
        private NodeHandle _down;

        public DockState(Signal<DockLayout> layout, DockOptions options, DockDress dress)
        {
            (_layout, _options, _dress) = (layout, options, dress);
            _zoomed = options.Zoomed ?? Signal.Create<string?>(null);
            _strings = PrimitiveStrings.Use();
            _owner = Scope.CurrentRef;
            Element root = Row();
            Element main = Fill(Row());
            Element front = Fill(Row());
            (_tree, _root, _main, _front) = (root.Tree!, root.Node, main.Node, front.Node);
            Hide(_front, true);
            _announcer = BurstAnnouncer.Use(_tree, AnnouncePriority.Normal, strings => _said(strings));
            _empty = new EmptyView(this);
            _ = Effect.Create(Changed);
            _ = Effect.Create(CommitEdges);

            _tree.AppendChild(_main, Strip(_edges[0]).Node);
            _tree.AppendChild(_main, Body(Across(), _edges[0], _edges[2]).Node);
            _tree.AppendChild(_main, Strip(_edges[2]).Node);
            _tree.AppendChild(_root, _main);
            Computed<IReadOnlyList<GroupView>> zoomed = Computed.Create<IReadOnlyList<GroupView>>(() => _zoomShown.Get() is { } group ? [group] : []);
            _ = front.For(zoomed, static g => g, g => Fill(Placed(g.Get().View)));
            _tree.AppendChild(_root, _front);
            TakeDrops(root);

            Element = root.PartKeyContext(PrimitiveKeyBindings.DockContext)
                .OnActionsOf<DockAction>(Act)
                .OnActionsOf<PopupActions.Dismiss>(Dismiss, _ => _slid.Get() is not null)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut);
        }

        public Element Element { get; }

        // The window the dock is in. A dock an app still holds after it left the tree asks the main window, where nothing of it is.
        private UiWindow Window => _tree.WindowOfElement(_root);

        // The left edge, the middle, and the right edge, each edge while it has a group. The documents take the room the edges leave, and
        // the edges keep their pixels when the window changes its size.
        private Element Across() =>
            SplitView(
                Computed.Create<IReadOnlyList<AreaPane>>(() => [.. EdgePane(_edges[0]), new AreaPane(-1, Middle(), Down), .. EdgePane(_edges[2])]),
                static p => p.Key,
                static p => p.Pane,
                static p => p.Get().Render().HeightFraction(1),
                new SplitViewOptions { Splitter = Line(_edgeDrag) }
            );

        // The top edge, the documents, and the bottom edge, between the strips of the tools folded to the two edges.
        private Element Down()
        {
            Element view = SplitView(
                Computed.Create<IReadOnlyList<AreaPane>>(() =>
                    [
                        .. EdgePane(_edges[1]),
                        new AreaPane(
                            -1,
                            new SplitPane(_documents.Size) { Minimum = _documents.Minimum.Get().Height, Name = _strings.Get().DockDocumentsLabel },
                            () => Region(_documents)
                        ),
                        .. EdgePane(_edges[3]),
                    ]
                ),
                static p => p.Key,
                static p => p.Pane,
                static p => p.Get().Render().HeightFraction(1),
                new SplitViewOptions { Orientation = SemanticsOrientation.Vertical, Splitter = Line(_edgeDrag) }
            );
            Element down = Column(Strip(_edges[1]), Body(view, _edges[1], _edges[3]), Strip(_edges[3]));
            _down = down.Node;
            return down;
        }

        private readonly Signal<double> _middle = Signal.Create(1.0);

        private SplitPane Middle() =>
            new(_middle)
            {
                Minimum = Math.Max(_documents.Minimum.Get().Width, Math.Max(_edges[1].Minimum.Get().Width, _edges[3].Minimum.Get().Width)),
                Name = _strings.Get().DockDocumentsLabel,
            };

        // An edge's pane, or none while the edge has no group.
        private AreaPane[] EdgePane(Area edge)
        {
            if (edge.Root.Get() is null)
            {
                return [];
            }

            Size minimum = edge.Minimum.Get();
            var pane = new SplitPane(edge.Size)
            {
                KeepsPixels = true,
                Minimum = edge.IsAcross ? minimum.Width : minimum.Height,
                Name = NameOf(edge, _strings.Get()),
            };
            return [new AreaPane((int)edge.Side!, pane, () => Region(edge))];
        }

        // Lets a box take the room its parent has left, whatever its content: the basis of 0 keeps the layout from measuring the content
        // first, at each level of the dock.
        private static Element Fill(Element box) => box.FlexGrow(1).FlexBasis(0).MinWidth(0);

        // Shows a movable content in a cell that is as large as the place, where its own cell is at least as large as the content: that
        // one measures the content several times a layout, and a content in a content multiplies it.
        private Element Placed(MovableContent content)
        {
            Element box = content.Place();
            TrackSize fill = Track.MinMax(Track.Px(0), Track.Fr(1));
            _tree.SetStyle(
                box.Node,
                _tree.WrittenStyleOf(box.Node) with
                {
                    Algorithm = new LayoutAlgorithm.Grid(new GridProps { Columns = [fill], Rows = [fill] }),
                }
            );
            return box;
        }

        // The content between two strips, with the tools that slide out over it.
        private Element Body(Element view, Area first, Area last)
        {
            Element slides = Fill(Row(Fill(view))).MinHeight(0);
            _tree.AppendChild(slides.Node, Slide(first).Node);
            _tree.AppendChild(slides.Node, Slide(last).Node);

            // A tool on its way in or out goes behind the edge, not over the names folded there.
            return _dress.Slide is null ? slides : slides.Overflow(Overflow.Clip, Overflow.Clip);
        }

        // A named region that shows what an area holds.
        private Element Region(Area area)
        {
            Computed<IReadOnlyList<DockNodeView>> shown = Computed.Create<IReadOnlyList<DockNodeView>>(() =>
                area.Root.Get() is { } root ? [root] : []
            );
            Element region = Row().For(shown, static v => v, static v => Fill(v.Get().Build()));
            NodeHandle node = region.Node;
            area.Region = node;
            _ = Effect.Create(() =>
                _tree.SetPartAccessibility(node, new AccessibilityInfo { Role = SemanticsRole.Region, Name = NameOf(area, _strings.Get()) })
            );
            return region;
        }

        private static string NameOf(Area area, PrimitiveStrings strings) =>
            area.Side switch
            {
                DockSide.Left => strings.DockLeftLabel,
                DockSide.Top => strings.DockTopLabel,
                DockSide.Right => strings.DockRightLabel,
                DockSide.Bottom => strings.DockBottomLabel,
                _ => strings.DockDocumentsLabel,
            };

        // The look of the lines of a split view, which also tells while one is dragged.
        private Func<SplitterLook, Element> Line(Signal<bool> dragging) =>
            look =>
            {
                bool dragged = false;
                void Tell(bool now)
                {
                    if (dragged != now)
                    {
                        dragged = now;
                        dragging.Set(now);
                    }
                }

                _ = Effect.Create(() => Tell(look.IsDragging.Get()));
                Scope.OnCleanup(() => Tell(false));
                return _dress.Splitter?.Invoke(look) ?? Box();
            };

        // The names of the tools folded to an edge; nothing while there is none.
        private Element Strip(Area edge) => Show(Computed.Create(() => edge.Folded.Get().Count > 0), () =>
            {
                Element strip = (edge.IsAcross ? Column() : Row())
                    .For(edge.Folded, static id => id, id => FoldedButton(edge, id.Get()))
                    .FlexShrink(0);
                edge.Strip = strip.Node;
                _dress.Strip?.Invoke(edge.Side!.Value, strip);
                return strip;
            });

        // The button of a folded tool, which slides it out and back in.
        private Element FoldedButton(Area edge, string id)
        {
            Panel panel = _panels[id];
            Computed<bool> open = Computed.Create(() => _slid.Get() == id);
            Element button = Button(_dress.Folded?.Invoke(panel.Look, edge.Side!.Value, open) ?? PlainLook(panel.Look), () => ToggleSlide(id))
                .OnExpand(() => SetSlide(id, open: true))
                .OnCollapse(() => SetSlide(id, open: false));
            _ = AttachContextMenu(button, () => MenuOf(id), leavesState: true);
            NodeHandle node = button.Node;
            _ = Effect.Create(() => _tree.SetPartAccessibility(node, (open.Get() ? SlidInfo : FoldedInfo) with { Name = panel.Title.Get() }));
            _buttons[id] = node;
            Scope.OnCleanup(() =>
            {
                if (_buttons.TryGetValue(id, out NodeHandle kept) && kept == node)
                {
                    _ = _buttons.Remove(id);
                }
            });
            return button;
        }

        private Element TabLook(TabLook<string> look, DockGroupDress? dress)
        {
            string id = look.Item.Get();
            return (dress?.Tab(look) ?? PlainLook(_panels[id].Look)).ContextMenu(() => MenuOf(id));
        }

        private static Element PlainLook(DockPanelLook panel)
        {
            Element title = Elements.Text(() => panel.Title.Get());
            return panel.Icon is { } icon ? Row(icon(), title) : Row(title);
        }

        private void Hide(NodeHandle node, bool hidden) => _tree.SetStyle(node, _tree.WrittenStyleOf(node) with { Hidden = hidden });

        // Runs a body in the dock's scope, with its tree as the current one and with no effect reading what the body reads.
        private void InOwner(Action body)
        {
            UiTree? previousTree = UiTree.Current;
            Computation? running = ReactiveRuntime.Current;
            if (!Scope.TryEnter(_owner, out ScopeRef previousScope))
            {
                return;
            }

            UiTree.Current = _tree;
            ReactiveRuntime.Current = null;
            try
            {
                body();
            }
            finally
            {
                ReactiveRuntime.Current = running;
                UiTree.Current = previousTree;
                Scope.Exit(previousScope);
            }
        }

        // A pane of the dock's outer split views: an edge by its side, or the middle.
        private sealed class AreaPane(int key, SplitPane pane, Func<Element> render)
        {
            public int Key { get; } = key;

            public SplitPane Pane { get; } = pane;

            public Func<Element> Render { get; } = render;
        }

        // The documents' area or an edge: what its tree shows, its size along its axis, and the tools folded to it.
        private sealed class Area
        {
            public Area(DockSide? side)
            {
                Side = side;
                Minimum = Computed.Create(() => Root.Get()?.Minimum.Get() ?? default);
            }

            // The edge's side; null for the documents.
            public DockSide? Side { get; }

            public bool IsAcross => Side is DockSide.Left or DockSide.Right;

            // Whether a panel with these places may be here.
            public DockPlaces Place => Side is { } side ? (DockPlaces)(1 << (int)side) : DockPlaces.Documents;

            public Signal<DockNodeView?> Root { get; } = Signal.Create<DockNodeView?>(null);

            // The size of an edge in logical pixels; the weight of the documents, which nothing reads.
            public Signal<double> Size { get; } = Signal.Create(1.0);

            public Signal<IReadOnlyList<string>> Folded { get; } = Signal.Create<IReadOnlyList<string>>([]);

            public Computed<Size> Minimum { get; }

            // The size the layout had last.
            public double Written { get; set; } = 1;

            // The node that shows the area's tree, and the names of the tools folded to the edge.
            public NodeHandle Region { get; set; }

            public NodeHandle Strip { get; set; }

            // The box of the slid-out tool, while there is one.
            public NodeHandle Slide { get; set; }

            // The tool that box shows, or showed last, and the number of times the box was taken away for it (DropSlides).
            public string? SlideOf { get; set; }

            public Signal<int> SlideTurn { get; } = Signal.Create(0);
        }

        // A panel the layout holds: its definition, asked for at each layout, and its content, made once.
        private sealed class Panel
        {
            public Panel(DockPanel definition)
            {
                Definition = Signal.Create(definition);
                Title = Computed.Create(() => Definition.Get().Title.Get());
                Look = new DockPanelLook(Title, definition.Icon);
                Content = MovableContent.Create(definition.Content, "Dock panel");
            }

            public Signal<DockPanel> Definition { get; }

            public Computed<string> Title { get; }

            public DockPanelLook Look { get; }

            public MovableContent Content { get; }

            // The layout pass that saw the panel last (_generation).
            public int Generation { get; set; }

            // The box of the content while the tool is slid out, under its title row.
            public NodeHandle SlidContent { get; set; }

            // The node of the slid-out content that had the focus last.
            public NodeHandle LastFocused { get; set; }
        }
    }
}
