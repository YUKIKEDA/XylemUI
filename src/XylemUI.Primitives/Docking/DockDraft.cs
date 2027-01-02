using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A copy of a <see cref="DockLayout"/> that its methods change, then freeze into a new layout (design §13.1, "ドッキング"). After
/// each change, <see cref="Tidy"/> removes empty groups and folds splits of one child, so the frozen tree is always in one form.
/// </summary>
internal sealed class DockDraft
{
    private const double SideEdge = 300;
    private const double EndEdge = 200;
    private const DockPlaces Edgewise = DockPlaces.Left | DockPlaces.Top | DockPlaces.Right | DockPlaces.Bottom;

    private readonly Func<string, DockPanel?> _panels;

    /// <summary>
    /// Initializes a new instance of the <see cref="DockDraft"/> class from a layout.
    /// </summary>
    /// <param name="layout">The layout.</param>
    public DockDraft(DockLayout layout)
    {
        _panels = layout.Panels;
        Documents = Node.From(layout.Documents);
        Edges = [Edge.From(layout.Left), Edge.From(layout.Top), Edge.From(layout.Right), Edge.From(layout.Bottom)];
        Windows = [.. layout.Floating.Select(w => new Window(Node.From(w.Content), w.Bounds, w.State))];
        Hidden = [.. layout.Hidden];
        Returns = [.. layout.Returns];
        Active = layout.Active;
        Chosen = layout.Chosen;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DockDraft"/> class with nothing placed.
    /// </summary>
    /// <param name="panels">Returns the definition of a panel.</param>
    public DockDraft(Func<string, DockPanel?> panels)
    {
        _panels = panels;
        Documents = new Group();
        Edges = [new Edge(), new Edge(), new Edge(), new Edge()];
        Windows = [];
        Hidden = [];
        Returns = [];
    }

    /// <summary>Gets or sets the documents' tree.</summary>
    public Node Documents { get; set; }

    /// <summary>Gets the edges, in the order of <see cref="DockSide"/>.</summary>
    public Edge[] Edges { get; }

    /// <summary>Gets the floating windows.</summary>
    public List<Window> Windows { get; }

    /// <summary>Gets the closed tools.</summary>
    public List<DockHidden> Hidden { get; }

    /// <summary>Gets the places floating panels came from.</summary>
    public List<DockHidden> Returns { get; }

    /// <summary>Gets or sets the panel whose group of the documents' area was used last.</summary>
    public string? Active { get; set; }

    /// <summary>Gets or sets the panel put or selected last.</summary>
    public DockChoice? Chosen { get; set; }

    /// <summary>
    /// Returns the definition of a panel.
    /// </summary>
    /// <param name="id">The panel.</param>
    /// <returns>The definition.</returns>
    /// <exception cref="ArgumentException">The ID is empty, the app has no definition for it, or a document may be put at an edge.</exception>
    public DockPanel Definition(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            throw new ArgumentException("A panel's ID is not empty.", nameof(id));
        }

        DockPanel panel = _panels(id) ?? throw new ArgumentException($"The app has no definition of the panel '{id}'.", nameof(id));
        if (panel.Kind == DockPanelKind.Document && (panel.Places & Edgewise) != 0)
        {
            throw new ArgumentException($"The document '{id}' may not be put at an edge.", nameof(id));
        }

        return panel;
    }

    /// <summary>
    /// Finds where a panel is.
    /// </summary>
    /// <param name="id">The panel.</param>
    /// <returns>The place, or a place of <see cref="Spot.None"/>.</returns>
    public Location Find(string id)
    {
        if (Documents.Find(id) is { } inDocuments)
        {
            return new(Spot.Documents, 0, inDocuments);
        }

        for (int side = 0; side < 4; side++)
        {
            if (Edges[side].Content?.Find(id) is { } inEdge)
            {
                return new(Spot.Edge, side, inEdge);
            }

            if (Edges[side].AutoHidden.Contains(id))
            {
                return new(Spot.Folded, side, null);
            }
        }

        for (int i = 0; i < Windows.Count; i++)
        {
            if (Windows[i].Content.Find(id) is { } inWindow)
            {
                return new(Spot.Window, i, inWindow);
            }
        }

        return new(Spot.None, 0, null);
    }

    /// <summary>
    /// Checks that a panel may be put at a place.
    /// </summary>
    /// <param name="panel">The panel's definition.</param>
    /// <param name="id">The panel.</param>
    /// <param name="target">The place.</param>
    /// <exception cref="ArgumentException">The place names the panel itself or a panel not in a group, or is not in the panel's places.</exception>
    public void Check(DockPanel panel, string id, DockTarget target)
    {
        if (target.Panel == id)
        {
            throw new ArgumentException($"The panel '{id}' cannot be put by its own tab.", nameof(target));
        }

        DockPlaces place = PlaceOf(target);
        if ((panel.Places & place) == 0)
        {
            throw new ArgumentException($"The panel '{id}' may not be put at {target}.", nameof(target));
        }
    }

    /// <summary>
    /// Returns where a target lies.
    /// </summary>
    /// <param name="target">The place.</param>
    /// <returns>The flag of its place.</returns>
    /// <exception cref="ArgumentException">The place names a panel that is not in a group.</exception>
    public DockPlaces PlaceOf(DockTarget target)
    {
        switch (target.Kind)
        {
            case DockTargetKind.Documents:
                return DockPlaces.Documents;
            case DockTargetKind.Edge:
                return Flag(target.Side);
            default:
                Location at = Find(target.Panel!);
                return at.Spot switch
                {
                    Spot.Documents => DockPlaces.Documents,
                    Spot.Edge => Flag((DockSide)at.Index),
                    Spot.Window => DockPlaces.Floating,
                    _ => throw new ArgumentException($"The panel '{target.Panel}' is not in a group.", nameof(target)),
                };
        }
    }

    /// <summary>
    /// Returns the place a panel goes back to when it leaves: by the tab that becomes selected in its group, else its edge or the
    /// documents' area, else, from a floating window, its <see cref="DockPanel.DefaultPlace"/> (Issue #2073's answer).
    /// </summary>
    /// <param name="id">The panel.</param>
    /// <param name="panel">The panel's definition.</param>
    /// <param name="at">Where it is.</param>
    /// <returns>The place.</returns>
    public static DockTarget Home(string id, DockPanel panel, Location at)
    {
        if (at.Group?.Recent.FirstOrDefault(p => p != id) is { } next)
        {
            return DockTarget.Tabs(next);
        }

        return at.Spot switch
        {
            Spot.Edge or Spot.Folded => DockTarget.Edge((DockSide)at.Index),
            Spot.Documents => DockTarget.Documents,
            _ => panel.Kind == DockPanelKind.Tool ? DockTarget.Edge(panel.DefaultPlace) : DockTarget.Documents,
        };
    }

    /// <summary>
    /// Takes a panel out of its group or its folded edge; the group stays until <see cref="Tidy"/>.
    /// </summary>
    /// <param name="id">The panel.</param>
    /// <param name="at">Where it is.</param>
    public void Remove(string id, Location at)
    {
        if (Chosen?.Id == id)
        {
            Chosen = null;
        }

        if (at.Spot == Spot.Folded)
        {
            Edges[at.Index].AutoHidden.Remove(id);
            return;
        }

        at.Group?.Remove(id);
        if (Active == id)
        {
            Active = at.Group is { Panels.Count: > 0 } group ? group.Recent[0] : null;
        }
    }

    /// <summary>
    /// Puts a panel at a place and selects it.
    /// </summary>
    /// <param name="id">The panel.</param>
    /// <param name="panel">The panel's definition.</param>
    /// <param name="target">The place; <see cref="Check"/> has passed.</param>
    public void Insert(string id, DockPanel panel, DockTarget target)
    {
        Chosen = DockChoice.Of(id);
        Returns.RemoveAll(r => r.Id == id);
        switch (target.Kind)
        {
            case DockTargetKind.Documents:
                Group documents = (Active is { } active ? Documents.Find(active) : null) ?? Documents.First();
                documents.Insert(id, documents.Selected);
                Active = id;
                break;
            case DockTargetKind.Tabs:
                Location at = Find(target.Panel!);
                at.Group!.Insert(id, target.Panel);
                if (at.Spot == Spot.Documents)
                {
                    Active = id;
                }

                break;
            case DockTargetKind.Split:
                SplitAt(id, target);
                break;
            default:
                Edge edge = Edges[(int)target.Side];
                if (edge.Content is null)
                {
                    edge.Content = new Group(id);
                }
                else
                {
                    Group first = edge.Content.First();
                    first.Insert(id, first.Selected);
                }

                // An edge keeps the size it had (answer 2-14); one that never held a panel starts at 300 or 200, or the panel's
                // minimum when that is larger (Issue #2073's answer).
                edge.Size = EdgeSize(edge.Size, target.Side, panel);
                break;
        }
    }

    /// <summary>
    /// Folds a tool to an edge.
    /// </summary>
    /// <param name="id">The tool.</param>
    /// <param name="panel">The tool's definition.</param>
    /// <param name="side">The edge.</param>
    public void Fold(string id, DockPanel panel, DockSide side)
    {
        Edge edge = Edges[(int)side];
        edge.AutoHidden.Add(id);
        edge.Size = EdgeSize(edge.Size, side, panel);
    }

    /// <summary>
    /// Removes empty groups, folds splits of one child, joins splits of the same axis, and keeps one group in the documents' area.
    /// </summary>
    public void Tidy()
    {
        Documents = Documents.Tidy() ?? new Group();
        foreach (Edge edge in Edges)
        {
            edge.Content = edge.Content?.Tidy();
        }

        for (int i = Windows.Count - 1; i >= 0; i--)
        {
            if (Windows[i].Content.Tidy() is { } content)
            {
                Windows[i].Content = content;
            }
            else
            {
                Windows.RemoveAt(i);
            }
        }

        if (Active is { } active && Documents.Find(active) is null)
        {
            Active = null;
        }
    }

    /// <summary>
    /// Freezes the draft.
    /// </summary>
    /// <returns>The layout.</returns>
    public DockLayout Freeze() =>
        new(
            _panels,
            Documents.Freeze(),
            [.. Edges.Select(e => e.Freeze())],
            Array.AsReadOnly([.. Windows.Select(w => new DockWindow(w.Content.Freeze(), w.Bounds, w.State))]),
            Array.AsReadOnly([.. Hidden]),
            Array.AsReadOnly([.. Returns]),
            Active,
            Chosen
        );

    /// <summary>
    /// Returns the size an edge has once a panel is at it: the one it had, else 300 or 200, or the panel's least size when that is larger
    /// (Issue #2073's answer).
    /// </summary>
    /// <param name="size">The size the edge had; 0 when it never had a panel.</param>
    /// <param name="side">The edge.</param>
    /// <param name="panel">The panel.</param>
    /// <returns>The size.</returns>
    public static double EdgeSize(double size, DockSide side, DockPanel panel) => size > 0 ? size : Math.Max(SizeOf(side), MinimumOf(side, panel));

    private static DockPlaces Flag(DockSide side) => (DockPlaces)(1 << (int)side);

    private static bool Across(DockSide side) => side is DockSide.Left or DockSide.Right;

    private static double SizeOf(DockSide side) => Across(side) ? SideEdge : EndEdge;

    private static double MinimumOf(DockSide side, DockPanel panel) => Across(side) ? panel.MinimumSize.Width : panel.MinimumSize.Height;

    private void SplitAt(string id, DockTarget target)
    {
        Location at = Find(target.Panel!);
        var added = new Group(id);
        Node root = at.Spot switch
        {
            Spot.Documents => Documents,
            Spot.Edge => Edges[at.Index].Content!,
            _ => Windows[at.Index].Content,
        };
        Node split = Node.SplitBeside(root, at.Group!, added, target.Side);
        switch (at.Spot)
        {
            case Spot.Documents:
                Documents = split;
                Active = id;
                break;
            case Spot.Edge:
                Edges[at.Index].Content = split;
                break;
            default:
                Windows[at.Index].Content = split;
                break;
        }
    }

    /// <summary>
    /// Where a panel is.
    /// </summary>
    internal enum Spot : byte
    {
        /// <summary>Nowhere.</summary>
        None,

        /// <summary>In the documents' area.</summary>
        Documents,

        /// <summary>In a group of an edge; the index is the side.</summary>
        Edge,

        /// <summary>Folded to an edge; the index is the side.</summary>
        Folded,

        /// <summary>In a floating window; the index is the window's.</summary>
        Window,
    }

    /// <summary>
    /// Where a panel is: the area, the edge or window, and its group.
    /// </summary>
    /// <param name="Spot">The area.</param>
    /// <param name="Index">The edge's side or the window's index.</param>
    /// <param name="Group">The group, when the panel is in a tree.</param>
    internal readonly record struct Location(Spot Spot, int Index, Group? Group)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Location";
            }

            var text = RecordText.Begin("Location");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    /// <summary>
    /// A node of a draft's tree.
    /// </summary>
    internal abstract class Node
    {
        /// <summary>
        /// Copies a frozen node.
        /// </summary>
        /// <param name="node">The node.</param>
        /// <returns>The copy.</returns>
        public static Node From(DockNode node) =>
            node switch
            {
                DockGroup group => new Group(group),
                DockSplit split => new Split(split.Axis, [.. split.Children.Select(From)], [.. split.Sizes]),
                _ => throw new ArgumentException("A dock's node is a group or a split.", nameof(node)),
            };

        /// <summary>
        /// Puts a new group beside a group of a tree.
        /// </summary>
        /// <param name="root">The tree.</param>
        /// <param name="target">The group to split.</param>
        /// <param name="added">The new group.</param>
        /// <param name="side">The side of <paramref name="target"/> it takes.</param>
        /// <returns>The tree's new root.</returns>
        public static Node SplitBeside(Node root, Group target, Group added, DockSide side)
        {
            SemanticsOrientation axis = Across(side) ? SemanticsOrientation.Horizontal : SemanticsOrientation.Vertical;
            bool before = side is DockSide.Left or DockSide.Top;
            if (root == target)
            {
                return Pair(axis, target, added, before);
            }

            ((Split)root).SplitBeside(target, added, axis, before);
            return root;
        }

        /// <summary>
        /// Finds the group that holds a panel.
        /// </summary>
        /// <param name="id">The panel.</param>
        /// <returns>The group, or <see langword="null"/>.</returns>
        public abstract Group? Find(string id);

        /// <summary>
        /// Returns the first group, in the order of the tree.
        /// </summary>
        /// <returns>The group.</returns>
        public abstract Group First();

        /// <summary>
        /// Removes empty groups and folds splits.
        /// </summary>
        /// <returns>The node, another node in its place, or <see langword="null"/> when nothing is left.</returns>
        public abstract Node? Tidy();

        /// <summary>
        /// Freezes the node.
        /// </summary>
        /// <returns>The frozen node.</returns>
        public abstract DockNode Freeze();

        /// <summary>
        /// Makes a split of two groups.
        /// </summary>
        /// <param name="axis">The axis.</param>
        /// <param name="target">The group split.</param>
        /// <param name="added">The new group.</param>
        /// <param name="before">Whether the new group goes first.</param>
        /// <returns>The split.</returns>
        protected static Split Pair(SemanticsOrientation axis, Node target, Node added, bool before) =>
            new(axis, before ? [added, target] : [target, added], [0.5, 0.5]);
    }

    /// <summary>
    /// A group of a draft's tree.
    /// </summary>
    internal sealed class Group : Node
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Group"/> class with no panel.
        /// </summary>
        public Group() { }

        /// <summary>
        /// Initializes a new instance of the <see cref="Group"/> class with one panel.
        /// </summary>
        /// <param name="id">The panel.</param>
        public Group(string id)
        {
            Panels.Add(id);
            Recent.Add(id);
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="Group"/> class from a frozen group.
        /// </summary>
        /// <param name="group">The group.</param>
        public Group(DockGroup group)
        {
            Panels.AddRange(group.Panels);
            Recent.AddRange(group.Recent);
        }

        /// <summary>Gets the panels, in the order of their tabs.</summary>
        public List<string> Panels { get; } = [];

        /// <summary>Gets the panels, the most recently used first; the first is the selected one.</summary>
        public List<string> Recent { get; } = [];

        /// <summary>Gets the selected panel, or an empty string.</summary>
        public string Selected => Recent.Count > 0 ? Recent[0] : string.Empty;

        /// <summary>
        /// Puts a panel directly right of another and selects it (Issue #2073's answer).
        /// </summary>
        /// <param name="id">The panel.</param>
        /// <param name="after">The panel it goes right of; the end of the strip when it is not in the group.</param>
        public void Insert(string id, string? after)
        {
            int index = after is null ? -1 : Panels.IndexOf(after);
            Panels.Insert(index < 0 ? Panels.Count : index + 1, id);
            Recent.Insert(0, id);
        }

        /// <summary>
        /// Selects a panel of the group.
        /// </summary>
        /// <param name="id">The panel.</param>
        public void Select(string id)
        {
            Recent.Remove(id);
            Recent.Insert(0, id);
        }

        /// <summary>
        /// Takes a panel out; the most recently used of the others becomes selected (question 6).
        /// </summary>
        /// <param name="id">The panel.</param>
        public void Remove(string id)
        {
            Panels.Remove(id);
            Recent.Remove(id);
        }

        /// <inheritdoc/>
        public override Group? Find(string id) => Panels.Contains(id) ? this : null;

        /// <inheritdoc/>
        public override Group First() => this;

        /// <inheritdoc/>
        public override Node? Tidy() => Panels.Count > 0 ? this : null;

        /// <inheritdoc/>
        public override DockNode Freeze() => new DockGroup(Array.AsReadOnly([.. Panels]), Selected, Array.AsReadOnly([.. Recent]));
    }

    /// <summary>
    /// A split of a draft's tree.
    /// </summary>
    /// <param name="axis">The axis.</param>
    /// <param name="children">The children.</param>
    /// <param name="sizes">The children's shares.</param>
    internal sealed class Split(SemanticsOrientation axis, List<Node> children, List<double> sizes) : Node
    {
        /// <summary>Gets the axis.</summary>
        public SemanticsOrientation Axis { get; } = axis;

        /// <summary>Gets the children.</summary>
        public List<Node> Children { get; } = children;

        /// <summary>Gets the children's shares.</summary>
        public List<double> Sizes { get; } = sizes;

        /// <summary>
        /// Puts a new group beside a group under this split: in this split when the axis is the same, giving it half the group's
        /// share, else in a new split of two in the group's place.
        /// </summary>
        /// <param name="target">The group split.</param>
        /// <param name="added">The new group.</param>
        /// <param name="axis">The axis.</param>
        /// <param name="before">Whether the new group goes first.</param>
        /// <returns>Whether the group was under this split.</returns>
        public bool SplitBeside(Group target, Group added, SemanticsOrientation axis, bool before)
        {
            for (int i = 0; i < Children.Count; i++)
            {
                if (Children[i] == target)
                {
                    if (Axis == axis)
                    {
                        double half = Sizes[i] / 2;
                        Sizes[i] = half;
                        Children.Insert(before ? i : i + 1, added);
                        Sizes.Insert(before ? i : i + 1, half);
                    }
                    else
                    {
                        Children[i] = Pair(axis, target, added, before);
                    }

                    return true;
                }

                if (Children[i] is Split split && split.SplitBeside(target, added, axis, before))
                {
                    return true;
                }
            }

            return false;
        }

        /// <inheritdoc/>
        public override Group? Find(string id)
        {
            foreach (Node child in Children)
            {
                if (child.Find(id) is { } group)
                {
                    return group;
                }
            }

            return null;
        }

        /// <inheritdoc/>
        public override Group First() => Children[0].First();

        /// <inheritdoc/>
        public override Node? Tidy()
        {
            var children = new List<Node>();
            var sizes = new List<double>();
            for (int i = 0; i < Children.Count; i++)
            {
                switch (Children[i].Tidy())
                {
                    case null:
                        break;
                    case Split inner when inner.Axis == Axis:
                        double total = inner.Sizes.Sum();
                        for (int j = 0; j < inner.Children.Count; j++)
                        {
                            children.Add(inner.Children[j]);
                            sizes.Add(Sizes[i] * inner.Sizes[j] / total);
                        }

                        break;
                    case { } child:
                        children.Add(child);
                        sizes.Add(Sizes[i]);
                        break;
                }
            }

            if (children.Count <= 1)
            {
                return children.Count == 1 ? children[0] : null;
            }

            double sum = sizes.Sum();
            Children.Clear();
            Children.AddRange(children);
            Sizes.Clear();
            Sizes.AddRange(sizes.Select(s => s / sum));
            return this;
        }

        /// <inheritdoc/>
        public override DockNode Freeze() =>
            new DockSplit(Axis, Array.AsReadOnly([.. Children.Select(c => c.Freeze())]), Array.AsReadOnly([.. Sizes]));
    }

    /// <summary>
    /// An edge of a draft.
    /// </summary>
    internal sealed class Edge
    {
        /// <summary>Gets or sets the edge's tree.</summary>
        public Node? Content { get; set; }

        /// <summary>Gets or sets the edge's size.</summary>
        public double Size { get; set; }

        /// <summary>Gets the folded tools.</summary>
        public List<string> AutoHidden { get; } = [];

        /// <summary>
        /// Copies a frozen edge.
        /// </summary>
        /// <param name="edge">The edge.</param>
        /// <returns>The copy.</returns>
        public static Edge From(DockEdge edge)
        {
            var copy = new Edge { Content = edge.Content is null ? null : Node.From(edge.Content), Size = edge.Size };
            copy.AutoHidden.AddRange(edge.AutoHidden);
            return copy;
        }

        /// <summary>
        /// Freezes the edge.
        /// </summary>
        /// <returns>The frozen edge.</returns>
        public DockEdge Freeze() => new(Content?.Freeze(), Size, Array.AsReadOnly([.. AutoHidden]));
    }

    /// <summary>
    /// A floating window of a draft.
    /// </summary>
    /// <param name="content">The window's tree.</param>
    /// <param name="bounds">The window's bounds.</param>
    /// <param name="state">The window's state.</param>
    internal sealed class Window(Node content, Rect bounds, WindowState state)
    {
        /// <summary>Gets or sets the window's tree.</summary>
        public Node Content { get; set; } = content;

        /// <summary>Gets the window's bounds.</summary>
        public Rect Bounds { get; } = bounds;

        /// <summary>Gets the window's state.</summary>
        public WindowState State { get; } = state;
    }
}
