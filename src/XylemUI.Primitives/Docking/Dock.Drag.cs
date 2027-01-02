using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The drag of a dock's tabs and the places that take one (design §13.1, "ドッキング", "ドラッグ").
/// </content>
public static partial class Primitive
{
    private sealed partial class DockState
    {
        // How near an empty edge of the dock a tab is dropped to go there (the owner's answer, Issue #2181, question 2).
        private const float EdgeBand = 40;

        // The part of a group's width and height, at each side, over which a drop splits the group.
        private const float SideBand = 0.25f;

        // The face that shows what the drop makes.
        private NodeHandle _face;

        // Makes the root take the tabs of the dock where no strip does, with the face in front of all of it.
        private void TakeDrops(Element root)
        {
            Element face = (_dress.DropFace?.Invoke() ?? Box()).Absolute(left: 0, top: 0).HitTestVisible(false);
            _face = face.Node;
            Hide(_face, true);
            _tree.AppendChild(_root, _face);
            _ = root.DropTarget(
                new DropTargetOptions<TabDrag<string>>
                {
                    CanDrop = drag => ReferenceEquals(drag.Home, this),
                    CanDropAt = (drag, at) => FindDrop(drag.Key, at) is not null,
                    Enter = ShowFace,
                    Over = ShowFace,
                    Leave = (in DragEvent<TabDrag<string>> _) => Hide(_face, true),
                    Drop = (in DragEvent<TabDrag<string>> e) =>
                    {
                        Hide(_face, true);
                        string id = e.Value.Key;
                        if (FindDrop(id, e.Position) is { } drop)
                        {
                            Drop(id, layout => layout.Move(id, drop.Target), drop.Area);
                        }
                    },
                }
            );
        }

        private void ShowFace(in DragEvent<TabDrag<string>> e)
        {
            if (FindDrop(e.Value.Key, e.Position) is not { } drop)
            {
                Hide(_face, true);
                return;
            }

            LayoutStyle style = _tree.WrittenStyleOf(_face);
            _tree.SetStyle(
                _face,
                style with
                {
                    Hidden = false,
                    Inset = style.Inset with { Left = LengthPercentageAuto.Px(drop.Face.X), Top = LengthPercentageAuto.Px(drop.Face.Y) },
                    Width = Length.Px(drop.Face.Width),
                    Height = Length.Px(drop.Face.Height),
                }
            );
        }

        // Moves a panel as a drop says. The focus goes into its content (the owner's answer, Issue #2181, on where the focus is after a
        // drop), and the area is read.
        private void Drop(string id, Func<DockLayout, DockLayout> move, Area area)
        {
            _layout.Set(move(_layout.Peek()));
            SayMoved(id, strings => PlaceName(area, strings));
            ReactiveRuntime.WhenSettled(() =>
            {
                if (_groupOf.TryGetValue(id, out GroupView? group))
                {
                    group.FocusContent();
                }
            });
        }

        // Whether a group takes the tab of another one into its strip.
        private bool TakesTab(GroupView group, string id) =>
            _panels.TryGetValue(id, out Panel? panel)
            && panel.Definition.Peek() is { CanMove: true } definition
            && (definition.Places & group.Area.Place) != 0;

        // What a drop at a point of the dock makes, and the box it will have; null where nothing takes the panel. The strips of tabs are
        // drop targets of their own inside the dock, so a point over one that takes the panel does not come here (the owner's answer,
        // Issue #2181). An empty edge wins over the group under it.
        private DropPlace? FindDrop(string id, Vector2 at)
        {
            if (!_panels.TryGetValue(id, out Panel? panel) || panel.Definition.Peek() is not { CanMove: true } definition)
            {
                return null;
            }

            DockNodeView? part = PartUnder(at, out Rect box);
            if (_zoomShown.Peek() is null && EdgeUnder(at, definition, part, box) is { } edge)
            {
                return new DropPlace(DockTarget.Edge(edge.Side!.Value), FaceOf(edge, definition), edge);
            }

            if (part is not GroupView group)
            {
                return part is not null && (definition.Places & DockPlaces.Documents) != 0
                    ? new DropPlace(DockTarget.Documents, box, _documents)
                    : null;
            }

            if ((definition.Places & group.Area.Place) == 0)
            {
                return null;
            }

            bool own = group.Model.Panels.Contains(id);
            if (SideUnder(at, box) is not { } side)
            {
                // The panel is in its own group already.
                return own ? null : new DropPlace(DockTarget.Tabs(group.Model.Selected), box, group.Area);
            }

            string? beside = own ? OtherThan(group.Model, id) : group.Model.Selected;
            return beside is null ? null : new DropPlace(DockTarget.Split(beside, side), Half(box, side), group.Area);
        }

        // The group, or the documents' empty area, under a point, and its box in the dock's.
        private DockNodeView? PartUnder(Vector2 at, out Rect box)
        {
            GroupView? zoomed = _zoomShown.Peek();
            foreach (DockNodeView view in _order)
            {
                if (zoomed is null || view == zoomed)
                {
                    box = BoxOf(view is GroupView group ? group.Node : _documents.Region);
                    if (Holds(box, at))
                    {
                        return view;
                    }
                }
            }

            box = default;
            return null;
        }

        // The empty edge a panel may go to whose band a point is in, the nearest one in a corner. The left and the right band are as high
        // as the dock; the top and the bottom one lie between the two edges, as the edges will. The top band begins below the strip of tabs
        // there. The buttons of the tools folded to an edge are a part of its band.
        private Area? EdgeUnder(Vector2 at, DockPanel panel, DockNodeView? part, Rect partBox)
        {
            Rect dock = _tree.Nodes.GetRef(_root).Layout.Rect;
            Rect middle = BoxOf(_down);
            Area? nearest = null;
            float least = EdgeBand;
            foreach (Area edge in _edges)
            {
                if (edge.Root.Peek() is not null || (panel.Places & edge.Place) == 0)
                {
                    continue;
                }

                if (!edge.IsAcross && (at.X < middle.X || at.X >= middle.X + middle.Width))
                {
                    continue;
                }

                float strip = StripSize(edge);
                float from = edge.Side switch
                {
                    DockSide.Left => at.X - strip,
                    DockSide.Right => dock.Width - strip - at.X,
                    DockSide.Bottom => dock.Height - strip - at.Y,
                    _ => at.Y - (part is GroupView group && partBox.Y <= strip + 1 ? partBox.Y + group.StripHeight : strip),
                };
                if (from < least)
                {
                    (nearest, least) = (edge, Math.Max(from, 0));
                }
            }

            return nearest;
        }

        // The box an empty edge takes when a panel goes to it: the size it will have, inside the names folded to it, as long as the edge.
        private Rect FaceOf(Area edge, DockPanel panel)
        {
            Rect dock = _tree.Nodes.GetRef(_root).Layout.Rect;
            Rect middle = BoxOf(_down);
            float strip = StripSize(edge);
            Size least = _documents.Minimum.Get();
            float size = (float)DockDraft.EdgeSize(edge.Written, edge.Side!.Value, panel);
            float width = Math.Min(size, Math.Max(panel.MinimumSize.Width, middle.Width - least.Width));
            float height = Math.Min(size, Math.Max(panel.MinimumSize.Height, middle.Height - least.Height));
            return edge.Side switch
            {
                DockSide.Left => new Rect(strip, 0, width, dock.Height),
                DockSide.Right => new Rect(dock.Width - strip - width, 0, width, dock.Height),
                DockSide.Top => new Rect(middle.X, strip, middle.Width, height),
                _ => new Rect(middle.X, dock.Height - strip - height, middle.Width, height),
            };
        }

        // How thick the names of the tools folded to an edge are.
        private float StripSize(Area edge)
        {
            if (!_tree.Nodes.IsAlive(edge.Strip))
            {
                return 0;
            }

            Rect box = _tree.Nodes.GetRef(edge.Strip).Layout.Rect;
            return edge.IsAcross ? box.Width : box.Height;
        }

        // The side of a box whose band a point is in, the nearest one in a corner; null in the middle.
        private static DockSide? SideUnder(Vector2 at, Rect box)
        {
            ReadOnlySpan<float> from = [at.X - box.X, at.Y - box.Y, box.X + box.Width - at.X, box.Y + box.Height - at.Y];
            DockSide? nearest = null;
            float least = float.MaxValue;
            for (int side = 0; side < from.Length; side++)
            {
                float band = SideBand * (side % 2 == 0 ? box.Width : box.Height);
                if (from[side] < band && from[side] < least)
                {
                    (nearest, least) = ((DockSide)side, from[side]);
                }
            }

            return nearest;
        }

        private static Rect Half(Rect box, DockSide side) =>
            side switch
            {
                DockSide.Left => box with { Width = box.Width / 2 },
                DockSide.Top => box with { Height = box.Height / 2 },
                DockSide.Right => box with { X = box.X + (box.Width / 2), Width = box.Width / 2 },
                _ => box with { Y = box.Y + (box.Height / 2), Height = box.Height / 2 },
            };

        private static string? OtherThan(DockGroup group, string id)
        {
            // By index: a drag asks this at each move, and the list's enumerator is an object.
            for (int i = 0; i < group.Panels.Count; i++)
            {
                if (group.Panels[i] != id)
                {
                    return group.Panels[i];
                }
            }

            return null;
        }

        private static bool Holds(Rect box, Vector2 at) => at.X >= box.X && at.Y >= box.Y && at.X < box.X + box.Width && at.Y < box.Y + box.Height;

        // The box of a node of the dock in the dock's.
        private Rect BoxOf(NodeHandle node)
        {
            Rect dock = _tree.WindowBoxOf(_root);
            Rect box = _tree.WindowBoxOf(node);
            return box with { X = box.X - dock.X, Y = box.Y - dock.Y };
        }

        // Where a drop puts a panel, the box it will have there, and the area it is in.
        private readonly struct DropPlace(DockTarget target, Rect face, Area area)
        {
            public DockTarget Target { get; } = target;

            public Rect Face { get; } = face;

            public Area Area { get; } = area;
        }
    }
}
