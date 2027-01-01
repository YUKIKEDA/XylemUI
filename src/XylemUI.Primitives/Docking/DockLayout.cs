using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// Where every panel of a dock is (design §13.1, "ドッキング"): the documents' tree, the four edges, the floating windows, and the
/// closed tools. A layout does not change; its methods return a new one, which the app sets on the dock's signal. The layout holds
/// the function that returns each panel's definition (Issue #2060's answer), so that its methods know a document from a tool.
/// </summary>
public sealed record DockLayout
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DockLayout"/> class.
    /// </summary>
    /// <param name="panels">Returns the definition of a panel.</param>
    /// <param name="documents">The documents' tree.</param>
    /// <param name="edges">The edges, in the order of <see cref="DockSide"/>.</param>
    /// <param name="floating">The floating windows.</param>
    /// <param name="hidden">The closed tools.</param>
    /// <param name="returns">The places floating panels came from.</param>
    /// <param name="active">The panel whose group of the documents' area was used last.</param>
    /// <param name="chosen">The panel put or selected last.</param>
    internal DockLayout(
        Func<string, DockPanel?> panels,
        DockNode documents,
        DockEdge[] edges,
        IReadOnlyList<DockWindow> floating,
        IReadOnlyList<DockHidden> hidden,
        IReadOnlyList<DockHidden> returns,
        string? active,
        DockChoice? chosen
    )
    {
        Panels = panels;
        Documents = documents;
        (Left, Top, Right, Bottom) = (edges[0], edges[1], edges[2], edges[3]);
        Floating = floating;
        Hidden = hidden;
        Returns = returns;
        Active = active;
        Chosen = chosen;
    }

    /// <summary>
    /// Gets the tree of the documents' area: one group with no panel when no document is open (question 7).
    /// </summary>
    public DockNode Documents { get; }

    /// <summary>Gets the left edge.</summary>
    public DockEdge Left { get; }

    /// <summary>Gets the top edge.</summary>
    public DockEdge Top { get; }

    /// <summary>Gets the right edge.</summary>
    public DockEdge Right { get; }

    /// <summary>Gets the bottom edge.</summary>
    public DockEdge Bottom { get; }

    /// <summary>Gets the floating windows, in the order they were made.</summary>
    public IReadOnlyList<DockWindow> Floating { get; }

    /// <summary>Gets the closed tools and the places they come back to (question 4).</summary>
    public IReadOnlyList<DockHidden> Hidden { get; }

    /// <summary>Gets the function that returns the definition of a panel.</summary>
    internal Func<string, DockPanel?> Panels { get; }

    /// <summary>Gets the places floating panels came from, which docking them again returns them to (question 11).</summary>
    internal IReadOnlyList<DockHidden> Returns { get; }

    /// <summary>Gets the panel whose group of the documents' area was used last (answer 2-10), or <see langword="null"/>.</summary>
    internal string? Active { get; }

    /// <summary>
    /// Gets the panel a method put in a group or selected last, or <see langword="null"/>. A dock brings it into view, also when the
    /// layout is otherwise the same: it ends a zoom that hides the panel and slides a folded tool out. It is not saved.
    /// </summary>
    internal DockChoice? Chosen { get; }

    /// <summary>
    /// Makes a layout with nothing placed: one empty group in the documents' area.
    /// </summary>
    /// <param name="panels">Returns the definition of the panel of an ID, or <see langword="null"/> when the app has none.</param>
    /// <returns>The layout.</returns>
    public static DockLayout Create(Func<string, DockPanel?> panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        return new DockDraft(panels).Freeze();
    }

    /// <summary>
    /// Reads a layout <see cref="ToJson"/> wrote (design §13.1, "保存と読み戻し"). Panels whose definition is gone are dropped, and
    /// the groups left empty are removed.
    /// </summary>
    /// <param name="json">The text.</param>
    /// <param name="version">The version of the app's layout; a text written with another version is not read (answer 2-12).</param>
    /// <param name="panels">Returns the definition of the panel of an ID, or <see langword="null"/> when the app has none.</param>
    /// <returns>The layout, or <see langword="null"/> when the text is not a layout, or either of its versions differs.</returns>
    public static DockLayout? FromJson(string json, int version, Func<string, DockPanel?> panels)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(panels);
        return DockJson.Read(json, version, panels);
    }

    /// <summary>
    /// Writes the layout as JSON for the app to save: the trees, sizes, selected tabs, the most recently used order, the closed
    /// tools' places, the folded tools, and the floating windows (answer 2-13). The definitions are not written.
    /// </summary>
    /// <param name="version">The version of the app's layout, which <see cref="FromJson"/> compares.</param>
    /// <returns>The text.</returns>
    public string ToJson(int version) => DockJson.Write(this, version);

    /// <summary>
    /// Puts a panel and selects it; selects it when it is already placed (<see cref="Select"/>).
    /// </summary>
    /// <param name="id">The panel.</param>
    /// <param name="target">The place; by default the documents' group used last, directly right of its selected tab.</param>
    /// <returns>The new layout.</returns>
    /// <exception cref="ArgumentException">The app has no definition of the panel, or the place is not one of its places or names a
    /// panel not in a group.</exception>
    public DockLayout Open(string id, DockTarget target = default)
    {
        var draft = new DockDraft(this);
        DockPanel panel = draft.Definition(id);
        DockDraft.Location at = draft.Find(id);
        if (at.Spot != DockDraft.Spot.None)
        {
            return Selected(draft, id, at);
        }

        draft.Check(panel, id, target);
        draft.Hidden.RemoveAll(h => h.Id == id);
        draft.Insert(id, panel, target);
        return Done(draft);
    }

    /// <summary>
    /// Closes a panel: a document leaves the layout, and a tool is hidden with the place it comes back to (question 4). The
    /// method does not ask the app; the dock asks before it calls it (design §13.1, "閉じる要求").
    /// </summary>
    /// <param name="id">The panel.</param>
    /// <returns>The new layout.</returns>
    /// <exception cref="ArgumentException">The app has no definition of the panel, or it is not placed.</exception>
    public DockLayout Close(string id)
    {
        var draft = new DockDraft(this);
        DockPanel panel = draft.Definition(id);
        DockDraft.Location at = Placed(draft, id);
        if (panel.Kind == DockPanelKind.Tool)
        {
            draft.Hidden.RemoveAll(h => h.Id == id);
            draft.Hidden.Add(new(id, DockDraft.Home(id, panel, at)));
        }

        draft.Remove(id, at);
        draft.Returns.RemoveAll(r => r.Id == id);
        return Done(draft);
    }

    /// <summary>
    /// Shows a panel: a closed tool comes back where it was, a panel never placed goes to its <see cref="DockPanel.DefaultPlace"/>
    /// (a tool) or the documents' area (a document), and a placed panel is selected (<see cref="Select"/>).
    /// </summary>
    /// <param name="id">The panel.</param>
    /// <returns>The new layout.</returns>
    /// <exception cref="ArgumentException">The app has no definition of the panel, or none of those places is one of its places.</exception>
    public DockLayout Show(string id)
    {
        var draft = new DockDraft(this);
        DockPanel panel = draft.Definition(id);
        DockDraft.Location at = draft.Find(id);
        if (at.Spot != DockDraft.Spot.None)
        {
            return Selected(draft, id, at);
        }

        DockTarget fallback = panel.Kind == DockPanelKind.Tool ? DockTarget.Edge(panel.DefaultPlace) : DockTarget.Documents;
        DockTarget target = draft.Hidden.Find(h => h.Id == id)?.Place ?? fallback;
        if (!Allowed(draft, panel, id, target))
        {
            target = fallback;
        }

        draft.Check(panel, id, target);
        draft.Hidden.RemoveAll(h => h.Id == id);
        draft.Insert(id, panel, target);
        return Done(draft);
    }

    /// <summary>
    /// Moves a placed panel, folded or not, to another place. Into a floating window, it keeps the place it goes back to (as
    /// <see cref="Float"/> gives it).
    /// </summary>
    /// <param name="id">The panel.</param>
    /// <param name="target">The place.</param>
    /// <returns>The new layout.</returns>
    /// <exception cref="ArgumentException">The app has no definition of the panel, it is not placed, or the place is not one of its
    /// places, names the panel itself, or names a panel not in a group.</exception>
    public DockLayout Move(string id, DockTarget target)
    {
        var draft = new DockDraft(this);
        DockPanel panel = draft.Definition(id);
        DockDraft.Location at = Placed(draft, id);
        draft.Check(panel, id, target);

        // Into a floating window, the panel keeps a place to go back to, as Float gives it: the one it has when it floats already,
        // else the place it leaves.
        DockTarget? back = null;
        if (target.Panel is { } anchor && draft.Find(anchor).Spot == DockDraft.Spot.Window)
        {
            back = at.Spot == DockDraft.Spot.Window ? draft.Returns.Find(r => r.Id == id)?.Place : DockDraft.Home(id, panel, at);
        }

        draft.Remove(id, at);
        draft.Insert(id, panel, target);
        if (back is { } place)
        {
            draft.Returns.Add(new(id, place));
        }

        return Done(draft);
    }

    /// <summary>
    /// Puts a placed panel in a new floating window, and keeps the place it came from; a panel that floats already keeps the
    /// place it came from before it first floated.
    /// </summary>
    /// <param name="id">The panel.</param>
    /// <param name="bounds">The window's top left corner and size; by default a size of 0, which lets the dock make it at the panel's
    /// present size, centered on its owner (design §13.1, "`Float` の既定の位置").</param>
    /// <returns>The new layout.</returns>
    /// <exception cref="ArgumentException">The app has no definition of the panel, it is not placed, or it may not float.</exception>
    public DockLayout Float(string id, Rect? bounds = null)
    {
        var draft = new DockDraft(this);
        DockPanel panel = draft.Definition(id);
        DockDraft.Location at = Placed(draft, id);
        if ((panel.Places & DockPlaces.Floating) == 0)
        {
            throw new ArgumentException($"The panel '{id}' may not float.", nameof(id));
        }

        // A panel that floats already keeps the place it came from before it first floated: a window is not a place to go back to.
        bool floating = at.Spot == DockDraft.Spot.Window;
        if (!floating || !draft.Returns.Exists(r => r.Id == id))
        {
            DockTarget home = DockDraft.Home(id, panel, floating ? new(DockDraft.Spot.None, 0, null) : at);
            draft.Returns.RemoveAll(r => r.Id == id);
            draft.Returns.Add(new(id, home));
        }

        draft.Remove(id, at);
        draft.Windows.Add(new(new DockDraft.Group(id), bounds ?? default, WindowState.Normal));
        return Done(draft);
    }

    /// <summary>
    /// Folds a tool to its edge, or puts a folded tool back into the edge's group (question 3). A tool outside an edge folds to its
    /// <see cref="DockPanel.DefaultPlace"/>.
    /// </summary>
    /// <param name="id">The tool.</param>
    /// <param name="hidden">Whether to fold it.</param>
    /// <returns>The new layout.</returns>
    /// <exception cref="ArgumentException">The app has no definition of the panel, it is not placed, or the edge is not one of its places.</exception>
    public DockLayout AutoHide(string id, bool hidden)
    {
        var draft = new DockDraft(this);
        DockPanel panel = draft.Definition(id);
        DockDraft.Location at = Placed(draft, id);
        bool folded = at.Spot == DockDraft.Spot.Folded;
        if (folded == hidden)
        {
            return this;
        }

        DockSide side = at.Spot is DockDraft.Spot.Edge or DockDraft.Spot.Folded ? (DockSide)at.Index : panel.DefaultPlace;
        DockTarget edge = DockTarget.Edge(side);
        draft.Check(panel, id, edge);
        draft.Remove(id, at);
        if (hidden)
        {
            draft.Returns.RemoveAll(r => r.Id == id);
            draft.Fold(id, panel, side);
        }
        else
        {
            draft.Insert(id, panel, edge);
        }

        return Done(draft);
    }

    /// <summary>
    /// Selects a panel's tab, and makes its group the documents' group used last when it is in the documents' area. The dock shows the
    /// panel: a maximized group that hides it goes back to its size, and a tool folded to an edge slides out. The focus stays where it
    /// is, unless it was in a tool that slides in for this one.
    /// </summary>
    /// <param name="id">The panel.</param>
    /// <returns>The new layout.</returns>
    /// <exception cref="ArgumentException">The app has no definition of the panel, or it is not placed.</exception>
    public DockLayout Select(string id)
    {
        var draft = new DockDraft(this);
        draft.Definition(id);
        return Selected(draft, id, Placed(draft, id));
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DockLayout";
        }

        var text = RecordText.Begin("DockLayout");
        return RecordText.End(text, PrintMembers(text));
    }

    private static DockDraft.Location Placed(DockDraft draft, string id)
    {
        DockDraft.Location at = draft.Find(id);
        return at.Spot == DockDraft.Spot.None ? throw new ArgumentException($"The panel '{id}' is not placed.", nameof(id)) : at;
    }

    private static bool Allowed(DockDraft draft, DockPanel panel, string id, DockTarget target)
    {
        if (target.Panel is { } named && draft.Find(named).Group is null)
        {
            return false;
        }

        return target.Panel != id && (panel.Places & draft.PlaceOf(target)) != 0;
    }

    private static DockLayout Selected(DockDraft draft, string id, DockDraft.Location at)
    {
        at.Group?.Select(id);
        if (at.Spot == DockDraft.Spot.Documents)
        {
            draft.Active = id;
        }

        draft.Chosen = DockChoice.Of(id);
        return Done(draft);
    }

    private static DockLayout Done(DockDraft draft)
    {
        draft.Tidy();
        return draft.Freeze();
    }
}
