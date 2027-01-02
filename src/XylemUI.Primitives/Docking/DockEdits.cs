namespace XylemUI.Primitives;

/// <summary>
/// The changes a <see cref="Primitive.Dock"/> makes to a layout that no public method makes: the sizes the user drags, the order of the
/// tabs, and the panels whose definition is gone (design §13.1, "ドッキング").
/// </summary>
internal static class DockEdits
{
    /// <summary>
    /// Takes panels out of a layout wherever they are, without asking for their definitions.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="ids">The panels.</param>
    /// <returns>The new layout.</returns>
    public static DockLayout Without(DockLayout layout, IReadOnlyList<string> ids)
    {
        var draft = new DockDraft(layout);
        foreach (string id in ids)
        {
            draft.Remove(id, draft.Find(id));
            draft.Hidden.RemoveAll(h => h.Id == id);
            draft.Returns.RemoveAll(r => r.Id == id);
        }

        draft.Tidy();
        return draft.Freeze();
    }

    /// <summary>
    /// Puts a panel at another place in the tabs of its group.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="id">The panel, which is in a group.</param>
    /// <param name="index">The place, once the panel is out of its old one.</param>
    /// <returns>The new layout.</returns>
    public static DockLayout Reorder(DockLayout layout, string id, int index)
    {
        var draft = new DockDraft(layout);
        List<string> panels = draft.Find(id).Group!.Panels;
        panels.Remove(id);
        panels.Insert(index, id);
        return draft.Freeze();
    }

    /// <summary>
    /// Puts a panel into the group of another one, at a place of its tabs.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="id">The panel, which is not in that group.</param>
    /// <param name="beside">A panel of the group.</param>
    /// <param name="index">The place.</param>
    /// <returns>The new layout.</returns>
    public static DockLayout MoveTo(DockLayout layout, string id, string beside, int index) =>
        Reorder(layout.Move(id, DockTarget.Tabs(beside)), id, index);

    /// <summary>
    /// Makes a group of the documents' area the one used last. The user is in it already, so its panel is not chosen, and one the app
    /// chose in the same update stays so.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="id">The panel its group shows.</param>
    /// <returns>The new layout.</returns>
    public static DockLayout Use(DockLayout layout, string id)
    {
        var draft = new DockDraft(layout) { Active = id };
        return draft.Freeze();
    }

    /// <summary>
    /// Gives the children of a split other shares.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="split">The split, a node of the layout.</param>
    /// <param name="sizes">The shares.</param>
    /// <returns>The new layout.</returns>
    public static DockLayout Resize(DockLayout layout, DockSplit split, IReadOnlyList<double> sizes)
    {
        DockSplit resized = split with { Sizes = sizes };
        DockEdge Edge(DockEdge edge) => edge.Content is { } content ? edge with { Content = Replace(content, split, resized) } : edge;
        return new(
            layout.Panels,
            Replace(layout.Documents, split, resized),
            [Edge(layout.Left), Edge(layout.Top), Edge(layout.Right), Edge(layout.Bottom)],
            layout.Floating,
            layout.Hidden,
            layout.Returns,
            layout.Active,
            layout.Chosen
        );
    }

    /// <summary>
    /// Gives the edges other sizes.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="sizes">The sizes, in the order of <see cref="DockSide"/>.</param>
    /// <returns>The new layout.</returns>
    public static DockLayout ResizeEdges(DockLayout layout, ReadOnlySpan<double> sizes) =>
        new(
            layout.Panels,
            layout.Documents,
            [
                layout.Left with
                {
                    Size = sizes[0],
                },
                layout.Top with
                {
                    Size = sizes[1],
                },
                layout.Right with
                {
                    Size = sizes[2],
                },
                layout.Bottom with
                {
                    Size = sizes[3],
                },
            ],
            layout.Floating,
            layout.Hidden,
            layout.Returns,
            layout.Active,
            layout.Chosen
        );

    // The nodes are found by their identity: two splits may hold equal values.
    private static DockNode Replace(DockNode node, DockSplit old, DockSplit resized)
    {
        if (ReferenceEquals(node, old))
        {
            return resized;
        }

        if (node is not DockSplit split)
        {
            return node;
        }

        for (int i = 0; i < split.Children.Count; i++)
        {
            DockNode child = Replace(split.Children[i], old, resized);
            if (!ReferenceEquals(child, split.Children[i]))
            {
                DockNode[] children = [.. split.Children];
                children[i] = child;
                return split with { Children = Array.AsReadOnly(children) };
            }
        }

        return node;
    }
}
