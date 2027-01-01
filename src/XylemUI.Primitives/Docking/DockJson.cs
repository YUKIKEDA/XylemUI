using System.Text.Json;
using System.Text.Json.Serialization;

namespace XylemUI.Primitives;

/// <summary>
/// Writes and reads a <see cref="DockLayout"/> as JSON (design §13.1, "保存と読み戻し"): through the classes below, which
/// <see cref="DockJsonContext"/>'s source generation writes and reads without reflection, so NativeAOT keeps no metadata for them.
/// The names are the members' in camel case.
/// </summary>
internal static class DockJson
{
    /// <summary>The version of the form, which a text of another form is not read for (answer 2-12).</summary>
    public const int Format = 1;

    /// <summary>
    /// Writes a layout.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="version">The app's version.</param>
    /// <returns>The text.</returns>
    public static string Write(DockLayout layout, int version)
    {
        var data = new DockLayoutData
        {
            Format = Format,
            Version = version,
            Documents = DockNodeData.Of(layout.Documents),
            Left = DockEdgeData.Of(layout.Left),
            Top = DockEdgeData.Of(layout.Top),
            Right = DockEdgeData.Of(layout.Right),
            Bottom = DockEdgeData.Of(layout.Bottom),
            Floating = [.. layout.Floating.Select(DockWindowData.Of)],
            Hidden = [.. layout.Hidden.Select(DockPlaceData.Of)],
            Returns = [.. layout.Returns.Select(DockPlaceData.Of)],
            Active = layout.Active,
        };
        return JsonSerializer.Serialize(data, DockJsonContext.Default.DockLayoutData);
    }

    /// <summary>
    /// Reads a layout; a text that is not one, or of another version, gives <see langword="null"/>, not an exception (design §13.1,
    /// "読めない時").
    /// </summary>
    /// <param name="json">The text.</param>
    /// <param name="version">The app's version.</param>
    /// <param name="panels">Returns the definition of a panel.</param>
    /// <returns>The layout, or <see langword="null"/>.</returns>
    public static DockLayout? Read(string json, int version, Func<string, DockPanel?> panels)
    {
        DockLayoutData? data;
        try
        {
            data = JsonSerializer.Deserialize(json, DockJsonContext.Default.DockLayoutData);
        }
        catch (JsonException)
        {
            return null;
        }

        if (data is null || data.Format != Format || data.Version != version || data.Documents is null)
        {
            return null;
        }

        var reader = new Reader(panels);
        return reader.Layout(data);
    }

    /// <summary>
    /// Checks a text's form and drops the panels the app no longer defines.
    /// </summary>
    /// <param name="panels">Returns the definition of a panel.</param>
    private sealed class Reader(Func<string, DockPanel?> panels)
    {
        private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

        public DockLayout? Layout(DockLayoutData data)
        {
            DockEdge?[] edges = [Edge(data.Left), Edge(data.Top), Edge(data.Right), Edge(data.Bottom)];
            DockNode? documents = Node(data.Documents);
            var windows = new List<DockWindow>();
            foreach (DockWindowData? window in data.Floating ?? [])
            {
                if (
                    window?.Content is null
                    || !Finite(window.X, window.Y, window.Width, window.Height)
                    || window.Width < 0
                    || window.Height < 0
                    || !Enum.IsDefined(window.State)
                )
                {
                    return null;
                }

                if (Node(window.Content) is not { } content)
                {
                    return null;
                }

                windows.Add(new(content, new(window.X, window.Y, window.Width, window.Height), window.State));
            }

            if (documents is null || Array.IndexOf(edges, null) >= 0)
            {
                return null;
            }

            List<DockHidden>? hidden = Places(data.Hidden, placed: false);
            List<DockHidden>? returns = Places(data.Returns, placed: true);
            if (hidden is null || returns is null)
            {
                return null;
            }

            var layout = new DockLayout(panels, documents, edges!, windows, hidden, returns, data.Active, null);
            var draft = new DockDraft(layout);
            draft.Tidy();
            return draft.Freeze();
        }

        private static bool Finite(params ReadOnlySpan<float> values)
        {
            foreach (float value in values)
            {
                if (!float.IsFinite(value))
                {
                    return false;
                }
            }

            return true;
        }

        private bool Known(string? id) => !string.IsNullOrEmpty(id) && panels(id) is not null;

        // Each ID is in one place at most: the same ID twice is not a layout this class wrote.
        private bool Unseen(string id) => _seen.Add(id);

        private DockEdge? Edge(DockEdgeData? edge)
        {
            if (edge is null)
            {
                return new(null, 0, Array.Empty<string>());
            }

            if (!double.IsFinite(edge.Size) || edge.Size < 0)
            {
                return null;
            }

            DockNode? content = null;
            if (edge.Content is not null && (content = Node(edge.Content)) is null)
            {
                return null;
            }

            var folded = new List<string>();
            foreach (string? id in edge.AutoHidden ?? [])
            {
                if (string.IsNullOrEmpty(id) || !Unseen(id))
                {
                    return null;
                }

                if (Known(id))
                {
                    folded.Add(id);
                }
            }

            return new(content, edge.Size, folded.AsReadOnly());
        }

        // A node with no known panel left is a group of none, which DockDraft.Tidy removes.
        private DockNode? Node(DockNodeData? node)
        {
            if (node is null)
            {
                return null;
            }

            if (node.Children is { } children)
            {
                if (
                    node.Panels is not null
                    || node.Sizes is not { } sizes
                    || sizes.Count != children.Count
                    || children.Count == 0
                    || node.Axis is not (SemanticsOrientation.Horizontal or SemanticsOrientation.Vertical)
                )
                {
                    return null;
                }

                var nodes = new List<DockNode>();
                foreach (DockNodeData? child in children)
                {
                    if (Node(child) is not { } made)
                    {
                        return null;
                    }

                    nodes.Add(made);
                }

                foreach (double size in sizes)
                {
                    if (!double.IsFinite(size) || size <= 0)
                    {
                        return null;
                    }
                }

                return new DockSplit(node.Axis, nodes.AsReadOnly(), sizes.AsReadOnly());
            }

            if (node.Panels is not { } ids || node.Sizes is not null)
            {
                return null;
            }

            var kept = new List<string>();
            foreach (string? id in ids)
            {
                if (string.IsNullOrEmpty(id) || !Unseen(id))
                {
                    return null;
                }

                if (Known(id))
                {
                    kept.Add(id);
                }
            }

            // The most recently used order lists the group's panels; one it leaves out goes last.
            var recent = new List<string>();
            foreach (string? id in node.Recent ?? [])
            {
                if (id is not null && kept.Contains(id) && !recent.Contains(id))
                {
                    recent.Add(id);
                }
            }

            recent.AddRange(kept.Where(id => !recent.Contains(id)));
            return new DockGroup(kept.AsReadOnly(), recent.Count > 0 ? recent[0] : string.Empty, recent.AsReadOnly());
        }

        private List<DockHidden>? Places(List<DockPlaceData?>? places, bool placed)
        {
            var list = new List<DockHidden>();
            foreach (DockPlaceData? place in places ?? [])
            {
                if (
                    place is null
                    || string.IsNullOrEmpty(place.Id)
                    || !Enum.IsDefined(place.Kind)
                    || !Enum.IsDefined(place.Side)
                    || (place.Kind is DockTargetKind.Tabs or DockTargetKind.Split && string.IsNullOrEmpty(place.Panel))
                )
                {
                    return null;
                }

                // A closed tool is in no group; a floating panel's return place is kept only while it floats.
                if (!placed && !Unseen(place.Id))
                {
                    return null;
                }

                if (Known(place.Id) && list.TrueForAll(p => p.Id != place.Id))
                {
                    list.Add(new(place.Id, DockTarget.Of(place.Kind, place.Panel, place.Side)));
                }
            }

            return list;
        }
    }
}
