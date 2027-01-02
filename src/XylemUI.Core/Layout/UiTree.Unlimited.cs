using System.Numerics;

namespace XylemUI;

/// <content>
/// The virtualized lists whose boxes are as long as their rows (design §3.4, "長さの限りが無い場所の一覧", Issue #2400): the part of such a
/// list that shows through the boxes around it, and the scroll position of the container around it, kept so that what shows does not
/// move when rows are measured.
/// </content>
internal sealed partial class UiTree
{
    /// <summary>
    /// Gets or sets a value indicating whether a list of the tree was ever as long as its rows. Until one was, the frames of the other
    /// lists do nothing for such lists.
    /// </summary>
    internal bool HasUnlimitedLists { get; set; }

    /// <summary>
    /// Returns whether something other than a box's content bounds its length along an axis: a length or a maximum written on it, or a
    /// container with such a bound that stretches or shrinks it. A list in such a box scrolls itself, also while its rows are
    /// shorter than the box.
    /// </summary>
    /// <param name="box">A live box.</param>
    /// <param name="horizontal">Whether the axis is the horizontal one.</param>
    /// <returns>Whether its length is bounded.</returns>
    internal bool IsLengthGiven(NodeHandle box, bool horizontal)
    {
        for (NodeHandle at = box; ; )
        {
            ref UiNode n = ref Nodes.GetRef(at);
            ref readonly LayoutStyle s = ref n.Layout.Style;
            NodeHandle parent = n.Parent;
            if (parent.IsNone || !(horizontal ? s.Width : s.Height).IsAuto || !(horizontal ? s.MaxWidth : s.MaxHeight).IsAuto)
            {
                return true;
            }

            if (s.Position == Position.Absolute)
            {
                // Only two insets give a box out of the flow its length.
                return horizontal ? !s.Inset.Left.IsAuto && !s.Inset.Right.IsAuto : !s.Inset.Top.IsAuto && !s.Inset.Bottom.IsAuto;
            }

            ref readonly LayoutStyle around = ref Nodes.GetRef(parent).Layout.Style;
            switch (around.Algorithm)
            {
                case LayoutAlgorithm.Flex { Props: var flex } when horizontal == flex.Direction is FlexDirection.Row or FlexDirection.RowReverse:
                    // Along the line, an item longer than its share keeps its content's length unless it shrinks under it.
                    bool shrinks =
                        s.FlexShrink > 0
                        && (s.OverflowX >= Overflow.Hidden || s.OverflowY >= Overflow.Hidden || !(horizontal ? s.MinWidth : s.MinHeight).IsAuto);
                    if (!shrinks)
                    {
                        return false;
                    }

                    break;
                case LayoutAlgorithm.Flex { Props: var flex }:
                    if ((s.AlignSelf ?? flex.AlignItems).Keyword is not (AlignItemsKeyword.Normal or AlignItemsKeyword.Stretch))
                    {
                        return false;
                    }

                    break;
                case LayoutAlgorithm.Block when !horizontal:
                    return false;
                case LayoutAlgorithm.Grid when (horizontal ? around.OverflowX : around.OverflowY) >= Overflow.Hidden:
                    // The rows of a grid that scrolls grow with what is in them.
                    return false;
            }

            at = parent;
        }
    }

    /// <summary>
    /// Returns the part of a box that shows along an axis: what every box around it that clips its children leaves, up to its render
    /// root. Another box drawn over it is not counted.
    /// </summary>
    /// <param name="box">A live box that was laid out.</param>
    /// <param name="horizontal">Whether the axis is the horizontal one.</param>
    /// <returns>Where the part starts and ends, from the start of the box's border box; either can be outside the box, and the end
    /// before the start when nothing shows.</returns>
    internal (float Start, float End) ShownOf(NodeHandle box, bool horizontal)
    {
        float start = float.NegativeInfinity;
        float end = float.PositiveInfinity;
        List<HeldPlace> held = WindowOf(box).Rows.HeldPlaces;

        // From the coordinates of the box's border box to those of the node the walk is at.
        Matrix3x2 map = Matrix3x2.Identity;
        NodeHandle at = box;
        while (true)
        {
            ref UiNode n = ref Nodes.GetRef(at);
            Rect rect = n.Layout.Rect;
            bool clipsX = n.Layout.Style.OverflowX != Overflow.Visible;
            bool clipsY = n.Layout.Style.OverflowY != Overflow.Visible;
            if (at != box && (clipsX || clipsY))
            {
                Size viewport = ViewportOf(at);
                float left = n.Layout.Border.Left + n.Layout.Style.ScrollbarGutterLeft;
                float top = n.Layout.Border.Top;
                Clip(
                    in map,
                    horizontal,
                    clipsX ? (left, left + viewport.Width) : null,
                    clipsY ? (top, top + viewport.Height) : null,
                    ref start,
                    ref end
                );
            }

            NodeHandle parent = n.Parent;
            if (parent.IsNone)
            {
                // The window, or a popup: nothing shows outside it.
                Clip(in map, horizontal, (0, rect.Width), (0, rect.Height), ref start, ref end);
                return (start, end);
            }

            var origin = new Vector2(rect.X, rect.Y) + StuckShiftOf(at);
            if (n.Visual?.Transform is { } transform)
            {
                var center = new Vector2(rect.Width * 0.5f, rect.Height * 0.5f);
                map *= Matrix3x2.CreateTranslation(-center) * transform * Matrix3x2.CreateTranslation(center);
            }

            map *= Matrix3x2.CreateTranslation(origin);
            if (!n.Layout.Style.Pinned && Nodes.GetRef(parent).Layout.Style.IsScrollContainer)
            {
                map *= ContentTransformOf(parent, Vector2.Zero) * Matrix3x2.CreateTranslation(-OwedOf(held, parent));
            }

            at = parent;
        }
    }

    // Cuts the part that shows to a rectangle of the node the walk is at; an axis the node does not clip has no edges.
    private static void Clip(
        in Matrix3x2 map,
        bool horizontal,
        (float Start, float End)? x,
        (float Start, float End)? y,
        ref float start,
        ref float end
    )
    {
        float near;
        float far;
        if (map.M12 == 0 && map.M21 == 0)
        {
            if ((horizontal ? x : y) is not { } edges)
            {
                return;
            }

            (float scale, float shift) = horizontal ? (map.M11, map.M31) : (map.M22, map.M32);
            if (scale == 0)
            {
                end = start;
                return;
            }

            near = (edges.Start - shift) / scale;
            far = (edges.End - shift) / scale;
            (near, far) = near <= far ? (near, far) : (far, near);
        }
        else
        {
            // A turned box: the rectangle around the clip's corners in the box's own coordinates.
            if (!Matrix3x2.Invert(map, out Matrix3x2 back))
            {
                end = start;
                return;
            }

            const float Far = 1e6f;
            (float left, float right) = x ?? (-Far, Far);
            (float top, float bottom) = y ?? (-Far, Far);
            (near, far) = (float.PositiveInfinity, float.NegativeInfinity);
            foreach (Vector2 corner in (ReadOnlySpan<Vector2>)[new(left, top), new(right, top), new(left, bottom), new(right, bottom)])
            {
                Vector2 point = Vector2.Transform(corner, back);
                float along = horizontal ? point.X : point.Y;
                (near, far) = (Math.Min(near, along), Math.Max(far, along));
            }
        }

        (start, end) = (Math.Max(start, near), Math.Min(end, far));
    }

    /// <summary>
    /// Finds the container that scrolls a box along an axis: the nearest one around it that has somewhere to go; with none, the nearest
    /// one whose content fits, if it is no list as long as its rows.
    /// </summary>
    /// <param name="box">A live box.</param>
    /// <param name="horizontal">Whether the axis is the horizontal one.</param>
    /// <returns>The container, or none.</returns>
    internal NodeHandle ScrollerOf(NodeHandle box, bool horizontal)
    {
        NodeHandle fits = default;
        for (NodeHandle below = box, at = Nodes.GetRef(box).Parent; !at.IsNone; below = at, at = Nodes.GetRef(at).Parent)
        {
            ref UiNode n = ref Nodes.GetRef(at);
            if (
                (horizontal ? n.Layout.Style.OverflowX : n.Layout.Style.OverflowY) < Overflow.Hidden
                || Nodes.GetRef(below).Layout.Style.Pinned
                || VirtualHostOf(at) is { Unlimited: true }
            )
            {
                continue;
            }

            Vector2 offset = ScrollStateOf(at)?.OffsetValue ?? Vector2.Zero;
            Vector2 range = ScrollRangeOf(at);
            if (Along(offset, horizontal) > 0 || Along(range, horizontal) > 0)
            {
                return at;
            }

            if (fits.IsNone)
            {
                fits = at;
            }
        }

        return fits;
    }

    /// <summary>
    /// Returns where a container's viewport is along an axis, in the coordinates of a box inside it, and how long it is.
    /// </summary>
    /// <param name="scroller">The container (<see cref="ScrollerOf"/>).</param>
    /// <param name="box">The box.</param>
    /// <param name="horizontal">Whether the axis is the horizontal one.</param>
    /// <returns>The viewport's start from the start of the box's border box, and its length.</returns>
    internal (float Start, float Length) ViewFrom(NodeHandle scroller, NodeHandle box, bool horizontal)
    {
        ref UiNode n = ref Nodes.GetRef(scroller);
        Size viewport = ViewportOf(scroller);
        float edge = horizontal ? n.Layout.Border.Left + n.Layout.Style.ScrollbarGutterLeft : n.Layout.Border.Top;
        float offset = Along(ScrollStateOf(scroller)?.OffsetValue ?? Vector2.Zero, horizontal);
        return (edge + offset - PlaceIn(scroller, box, horizontal), horizontal ? viewport.Width : viewport.Height);
    }

    /// <summary>
    /// Returns the length that a page key moves by in a list: its box's, and for a list as long as its rows the viewport's of the
    /// container that scrolls it.
    /// </summary>
    /// <param name="box">The list's box.</param>
    /// <param name="horizontal">Whether the list goes across.</param>
    /// <returns>The length.</returns>
    internal float PageLengthOf(NodeHandle box, bool horizontal)
    {
        Rect rect = Nodes.GetRef(box).Layout.Rect;
        float own = horizontal ? rect.Width : rect.Height;
        if (VirtualHostOf(box) is not { Unlimited: true })
        {
            return own;
        }

        NodeHandle scroller = ScrollerOf(box, horizontal);
        return scroller.IsNone ? own : Math.Min(own, ViewFrom(scroller, box, horizontal).Length);
    }

    // The start of a box's border box in the content of a container around it, before the container's position; the boxes between that
    // scroll too take their own positions off.
    private float PlaceIn(NodeHandle container, NodeHandle box, bool horizontal)
    {
        float place = 0;
        for (NodeHandle at = box; at != container && !at.IsNone; at = Nodes.GetRef(at).Parent)
        {
            ref UiNode n = ref Nodes.GetRef(at);
            place += horizontal ? n.Layout.Rect.X : n.Layout.Rect.Y;
            if (at != box && !n.Layout.Style.Pinned && ScrollStateOf(at) is { } state)
            {
                place -= Along(state.OffsetValue, horizontal);
            }
        }

        return place;
    }

    private static float Along(Vector2 value, bool horizontal) => horizontal ? value.X : value.Y;

    // How far the frame is to move a container, once its layout is done.
    private static Vector2 OwedOf(List<HeldPlace> held, NodeHandle container)
    {
        Vector2 owed = Vector2.Zero;
        foreach (ref readonly HeldPlace place in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(held))
        {
            if (place.Scroller == container)
            {
                owed += place.Horizontal ? new Vector2(place.Owed, 0) : new Vector2(0, place.Owed);
            }
        }

        return owed;
    }

    private static bool AnyUnlimited(WindowRows rows)
    {
        foreach (KeyValuePair<NodeHandle, IVirtualHost> pair in rows.VirtualHosts)
        {
            if (pair.Value.Unlimited)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Before a round of the materialization stage: each list as long as its rows that joins the pass reads the part of it that
    /// shows, and a container takes one of them to hold what shows; in a later round, how far each container is to move.
    /// </summary>
    /// <param name="rows">The window's rows, whose <see cref="WindowRows.HostsToRun"/> holds the lists.</param>
    /// <param name="round">The round of the frame.</param>
    private void HoldPlaces(WindowRows rows, int round)
    {
        List<HeldPlace> held = rows.HeldPlaces;
        if (round == 0)
        {
            held.Clear();
        }
        else
        {
            Owe(rows);
        }

        foreach (NodeHandle box in rows.HostsToRun)
        {
            if (!Nodes.IsAlive(box) || !rows.VirtualHosts.TryGetValue(box, out IVirtualHost? host) || !host.Unlimited)
            {
                continue;
            }

            if (round > 0 && host.IsHolding)
            {
                continue;
            }

            bool horizontal = host.Horizontal;
            NodeHandle scroller = ScrollerOf(box, horizontal);
            ScrollState? state = scroller.IsNone ? null : ScrollStateOf(scroller);
            float offset = state is null ? 0 : Along(state.OffsetValue, horizontal);
            bool atEnd = state is null || offset >= Along(ScrollRangeOf(scroller), horizontal) - 0.5f;
            HoldKind kind = host.BeginHold(offset, atEnd);
            if (scroller.IsNone || kind == HoldKind.None || (kind < HoldKind.FollowedEnd && offset <= 0))
            {
                continue;
            }

            NodeHandle from = HeldFrom(scroller, box);
            var place = new HeldPlace
            {
                Scroller = scroller,
                From = from,
                Box = box,
                Horizontal = horizontal,
                Kind = kind,
                Round = round,
                At = PlaceIn(from, box, horizontal) + host.HeldStart(kind),
                PageAtEnd = atEnd,
            };
            Take(held, in place);
        }
    }

    // Where a held place is measured from: the container, or, for a limited list, the row of it the box is in, whose own place that
    // list keeps.
    private NodeHandle HeldFrom(NodeHandle scroller, NodeHandle box)
    {
        if (VirtualHostOf(scroller) is null)
        {
            return scroller;
        }

        NodeHandle row = box;
        while (Nodes.GetRef(row).Parent != scroller)
        {
            row = Nodes.GetRef(row).Parent;
        }

        return row;
    }

    // One list of a container holds what shows: one with a move by index first, one that follows its end next, then the one whose first row that shows is the
    // nearest to the viewport's start (the inner one of two inside each other, the first of two next to each other), then the lowest of those above the viewport.
    private void Take(List<HeldPlace> held, in HeldPlace place)
    {
        for (int i = 0; i < held.Count; i++)
        {
            HeldPlace other = held[i];
            if (other.Scroller != place.Scroller || other.Horizontal != place.Horizontal)
            {
                continue;
            }

            bool wins =
                other.Round == place.Round
                && (
                    place.Kind != other.Kind ? place.Kind > other.Kind
                    : place.Kind == HoldKind.Row ? place.At < other.At - 0.5f || (place.At < other.At + 0.5f && IsInSubtree(place.Box, other.Box))
                    : place.At > other.At
                );
            if (wins)
            {
                held[i] = place;
            }

            return;
        }

        held.Add(place);
    }

    // How far each container moves so that its held place shows where it did: the way the place went in the container's content, as far
    // as the lists' own rows account for it. What the app changed around them moves what shows, as it does without a list.
    private void Owe(WindowRows rows)
    {
        List<HeldPlace> held = rows.HeldPlaces;
        for (int i = 0; i < held.Count; i++)
        {
            HeldPlace place = held[i];
            if (
                !Nodes.IsAlive(place.Scroller)
                || !Nodes.IsAlive(place.From)
                || !Nodes.IsAlive(place.Box)
                || !IsInSubtree(place.Box, place.From)
                || VirtualHostOf(place.Box) is not { Unlimited: true } host
            )
            {
                place.Owed = 0;
                held[i] = place;
                continue;
            }

            float now = PlaceIn(place.From, place.Box, place.Horizontal) + host.HeldPosition(place.Kind);
            float moved = now - place.At;
            (float least, float most) = Grown(rows, in place, host);
            moved = Math.Clamp(moved, least, most);
            if (place is { Kind: HoldKind.FollowedEnd, PageAtEnd: false })
            {
                // The page shows more under the list: it moves only as far as the list's end needs to show.
                (float start, float length) = ViewFrom(place.Scroller, place.Box, place.Horizontal);
                moved = Math.Max(0, host.HeldPosition(place.Kind) - (start + length));
            }

            place.Owed = moved;
            held[i] = place;
        }
    }

    // How far back and how far on the rows of the lists in a container can have moved a place in it.
    private (float Least, float Most) Grown(WindowRows rows, in HeldPlace place, IVirtualHost holder)
    {
        float own = holder.HeldGrowth(place.Kind);
        float least = Math.Min(0, own);
        float most = Math.Max(0, own);
        foreach (KeyValuePair<NodeHandle, IVirtualHost> pair in rows.VirtualHosts)
        {
            if (
                pair.Value != holder
                && pair.Value.IsHolding
                && pair.Value.Horizontal == place.Horizontal
                && Nodes.IsAlive(pair.Key)
                && IsInSubtree(pair.Key, place.Scroller)
            )
            {
                float growth = pair.Value.HeldGrowth(HoldKind.End);
                least += Math.Min(0, growth);
                most += Math.Max(0, growth);
            }
        }

        return (least, most);
    }

    /// <summary>
    /// After the layout pass, in the batch that writes the scroll ranges: moves each container by what the lists in it owe.
    /// </summary>
    /// <param name="rows">The window's rows.</param>
    private void MoveToHeldPlaces(WindowRows rows)
    {
        Owe(rows);
        foreach (HeldPlace place in rows.HeldPlaces)
        {
            if (place.Owed == 0 || !Nodes.IsAlive(place.Scroller))
            {
                continue;
            }

            ScrollState state = ScrollStateFor(place.Scroller);
            Vector2 by = place.Horizontal ? new Vector2(place.Owed, 0) : new Vector2(0, place.Owed);
            state.Correct(Vector2.Max(Vector2.Zero, state.OffsetValue + by));
        }

        rows.HeldPlaces.Clear();
    }
}
