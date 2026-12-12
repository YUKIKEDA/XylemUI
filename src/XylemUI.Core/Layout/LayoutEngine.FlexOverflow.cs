namespace XylemUI;

internal static partial class LayoutEngine
{
    // How much more than its room the items may take and still fit. A box laid out at its own max-content size gets back a main size
    // its container summed from the items' content contributions (DetermineContainerMainSize), which this step sums again from their
    // hypothetical sizes, in another order; without it, the rounding of the two sums could hide the last item of a box that fits.
    private const float OverflowTolerance = 0.01f;

    // Which children each run of a box that hides its children hides, one stack for the thread as the items (ComputeFlex).
    [ThreadStatic]
    private static ScratchStack<bool>? _overflowScratch;

    // The step of a box that hides the children that do not fit (design §13.1, "The overflow"), after the hypothetical main sizes
    // (9.2.3) and before the lines: it decides which items to hide in this run, as Flutter's text selection toolbar finds the first
    // child that does not fit while it lays its children out (material/text_selection_toolbar.dart 496 to 500, Flutter 3.47.8). It
    // moves the items left to the front of the span, in their order, and returns their number. A layout run marks the hidden
    // children, empties their boxes, and notes the change for the batch after the pass (UiTree.PublishOverflow); a measuring run
    // decides the same and writes nothing.
    private static int HideOverflowingItems(
        UiTree tree,
        NodeHandle container,
        Span<FlexItem> items,
        AvailableSize available,
        in FlexConstants constants,
        bool commit
    )
    {
        ScratchStack<bool> scratch = _overflowScratch ??= new ScratchStack<bool>();
        int top = scratch.Top;
        try
        {
            Span<bool> hide = scratch.Push(items.Length);
            bool fromStart = tree.OverflowRowOf(container)?.From == OverflowFrom.Start;
            int hidden = DecideOverflow(tree, items, hide, OverflowRoom(available, in constants), constants.GapMain, fromStart);
            if (commit)
            {
                bool changed = false;
                for (int i = 0; i < items.Length; i++)
                {
                    ref UiNode node = ref tree.Nodes.GetRef(items[i].Node);
                    if (node.OverflowHidden != hide[i])
                    {
                        node.OverflowHidden = hide[i];
                        changed = true;
                    }

                    if (hide[i])
                    {
                        HideSubtree(tree, items[i].Node);
                    }
                }

                // The children's nodes of the accessibility tree are made again before the frame is drawn (design §4.4.1).
                if (changed && tree.AccessibilityActive)
                {
                    tree.Accessibility.MarkChildren(container);
                }

                tree.NoteOverflowLayout(container, hidden, changed);
            }

            int kept = 0;
            for (int i = 0; i < items.Length; i++)
            {
                if (!hide[i])
                {
                    items[kept++] = items[i];
                }
            }

            return kept;
        }
        finally
        {
            scratch.PopTo(top);
        }
    }

    // Marks the items to hide and returns how many, the button not counted. When every item fits, only the button is hidden.
    // Otherwise the button and the kept items take their room first, and the others follow from the end opposite the hidden one
    // while they fit; from the first that does not, the rest are hidden.
    private static int DecideOverflow(UiTree tree, Span<FlexItem> items, Span<bool> hide, float room, float gap, bool fromStart)
    {
        float all = 0;
        int count = 0;
        foreach (ref FlexItem item in items)
        {
            if (!tree.Nodes.GetRef(item.Node).IsOverflowButton)
            {
                all += item.HypotheticalOuterMain + (count > 0 ? gap : 0);
                count++;
            }
        }

        if (all <= room + OverflowTolerance)
        {
            for (int i = 0; i < items.Length; i++)
            {
                hide[i] = tree.Nodes.GetRef(items[i].Node).IsOverflowButton;
            }

            return 0;
        }

        float used = 0;
        int shown = 0;
        for (int i = 0; i < items.Length; i++)
        {
            hide[i] = false;
            ref UiNode node = ref tree.Nodes.GetRef(items[i].Node);
            if (node.IsOverflowButton || node.OverflowKeep)
            {
                used += items[i].HypotheticalOuterMain + (shown > 0 ? gap : 0);
                shown++;
            }
        }

        int hidden = 0;
        bool full = false;
        for (int k = 0; k < items.Length; k++)
        {
            int i = fromStart ? items.Length - 1 - k : k;
            ref UiNode node = ref tree.Nodes.GetRef(items[i].Node);
            if (node.IsOverflowButton || node.OverflowKeep)
            {
                continue;
            }

            if (!full)
            {
                float add = items[i].HypotheticalOuterMain + (shown > 0 ? gap : 0);
                if (used + add <= room + OverflowTolerance)
                {
                    used += add;
                    shown++;
                    continue;
                }

                full = true;
            }

            hide[i] = true;
            hidden++;
        }

        return hidden;
    }

    // The room along the main axis for the items: the content box when its size is known; else the space the container is given, at
    // most its largest content box. Under a min-content constraint there is none, and every item that can be hidden is; under a
    // max-content constraint every item fits.
    private static float OverflowRoom(AvailableSize available, in FlexConstants constants)
    {
        bool row = constants.Row;
        float inner = constants.NodeInnerSize.Main(row);
        if (!float.IsNaN(inner))
        {
            return inner;
        }

        AvailableSpace space = available.Main(row);
        float room = space.Kind switch
        {
            AvailableSpaceKind.Definite => space.Value,
            AvailableSpaceKind.MinContent => 0,
            _ => float.PositiveInfinity,
        };
        float max = constants.Max.Main(row);
        return float.IsNaN(max) ? room : Math.Min(room, Math.Max(0, max - constants.Inset.MainSum(row)));
    }
}
