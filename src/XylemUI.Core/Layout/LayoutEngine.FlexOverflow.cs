namespace XylemUI;

internal static partial class LayoutEngine
{
    // How much more than its room the items may take and still fit. A box laid out at its own max-content size gets back a main size
    // its container summed from the items' content contributions (DetermineContainerMainSize), which this step sums again from their
    // hypothetical sizes, in another order; without it, the rounding of the two sums could hide the last item of a box that fits.
    private const float OverflowTolerance = 0.01f;

    // The kinds of item DecideByPriority tells apart: a plain item not placed yet, a kept one, a separator, the button, and a plain
    // item placed.
    private const int ItemPlain = 0;
    private const int ItemKept = 1;
    private const int ItemSeparator = 2;
    private const int ItemButton = 3;
    private const int ItemPlaced = 4;

    // Which children each run of a box that hides its children hides, one stack for the thread as the items (ComputeFlex).
    [ThreadStatic]
    private static ScratchStack<bool>? _overflowScratch;

    // The kinds and the priorities of the items of a box whose items set a priority or a separator, one stack for the thread.
    [ThreadStatic]
    private static ScratchStack<int>? _overflowOrderScratch;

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
                if (changed && tree.WindowOf(container).MadeAccessibility is { IsActive: true } accessibility)
                {
                    accessibility.MarkChildren(container);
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

    // Marks the items to hide and returns how many, the button and the separators not counted. Items that set a priority or are
    // separators take the way that orders them (DecideByPriority); the others keep the order of the children, which costs one walk.
    private static int DecideOverflow(UiTree tree, Span<FlexItem> items, Span<bool> hide, float room, float gap, bool fromStart)
    {
        foreach (ref FlexItem item in items)
        {
            if (tree.Nodes.GetRef(item.Node).HasOverflowEntry)
            {
                return DecideByPriority(tree, items, hide, room, gap, fromStart);
            }
        }

        return DecideInOrder(tree, items, hide, room, gap, fromStart);
    }

    // When every item fits, only the button is hidden, unless it is kept. Otherwise the button and the kept items take their room
    // first, and the others follow from the end opposite the hidden one while they fit; from the first that does not, the rest are
    // hidden.
    private static int DecideInOrder(UiTree tree, Span<FlexItem> items, Span<bool> hide, float room, float gap, bool fromStart)
    {
        float all = 0;
        int count = 0;
        foreach (ref FlexItem item in items)
        {
            ref UiNode node = ref tree.Nodes.GetRef(item.Node);
            if (!node.IsOverflowButton || node.OverflowKeep)
            {
                all += item.HypotheticalOuterMain + (count > 0 ? gap : 0);
                count++;
            }
        }

        if (all <= room + OverflowTolerance)
        {
            for (int i = 0; i < items.Length; i++)
            {
                ref UiNode node = ref tree.Nodes.GetRef(items[i].Node);
                hide[i] = node.IsOverflowButton && !node.OverflowKeep;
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

    // The way of a box whose items set a priority (design §13.1, "The menu and toolbar group", "CommandBar"; Fluent v9's
    // priority-overflow hides the lowest priority first, priority-overflow/src/types.ts lines 25 to 28) or are separators. When
    // every item fits, only the button is hidden, unless it is kept. Otherwise the button and the kept items take their room first,
    // and the plain items are placed one at a time while they fit, the highest priority first and, among equal ones, from the end
    // opposite the hidden one; from the first that does not fit, the rest are hidden. A separator is shown only between two items
    // shown, and takes room only then; its priority and keep mark are not read. It walks the items once for each item placed: a
    // toolbar has a few dozen.
    private static int DecideByPriority(UiTree tree, Span<FlexItem> items, Span<bool> hide, float room, float gap, bool fromStart)
    {
        ScratchStack<int> scratch = _overflowOrderScratch ??= new ScratchStack<int>();
        int top = scratch.Top;
        try
        {
            int n = items.Length;
            Span<int> kind = scratch.Push(n);
            Span<int> priority = scratch.Push(n);
            for (int i = 0; i < n; i++)
            {
                ref UiNode node = ref tree.Nodes.GetRef(items[i].Node);

                // A separator's keep mark is not read: it shows only between two items shown (design §13.1, "CommandBar").
                kind[i] =
                    node.IsOverflowButton ? ItemButton
                    : node.HasOverflowEntry && tree.IsOverflowSeparator(items[i].Node) ? ItemSeparator
                    : node.OverflowKeep ? ItemKept
                    : ItemPlain;
                priority[i] = node.HasOverflowEntry ? tree.OverflowPriorityOf(items[i].Node) : 0;
                hide[i] = kind[i] == ItemButton && !node.OverflowKeep;
            }

            TrimSeparators(items, hide, kind);
            if (ShownMain(items, hide, gap) <= room + OverflowTolerance)
            {
                return CountHidden(hide, kind);
            }

            for (int i = 0; i < n; i++)
            {
                hide[i] = kind[i] is ItemPlain or ItemSeparator;
            }

            while (true)
            {
                int next = -1;
                for (int k = 0; k < n; k++)
                {
                    int i = fromStart ? n - 1 - k : k;
                    if (kind[i] == ItemPlain && (next < 0 || priority[i] > priority[next]))
                    {
                        next = i;
                    }
                }

                if (next < 0)
                {
                    break;
                }

                kind[next] = ItemPlaced;
                hide[next] = false;
                TrimSeparators(items, hide, kind);
                if (ShownMain(items, hide, gap) > room + OverflowTolerance)
                {
                    hide[next] = true;
                    TrimSeparators(items, hide, kind);
                    break;
                }
            }

            return CountHidden(hide, kind);
        }
        finally
        {
            scratch.PopTo(top);
        }
    }

    // Shows each separator that has an item shown before it, with no separator shown since, and an item shown after it; hides the
    // others. The button is no item here.
    private static void TrimSeparators(Span<FlexItem> items, Span<bool> hide, Span<int> kind)
    {
        int pending = -1;
        bool afterItem = false;
        for (int i = 0; i < items.Length; i++)
        {
            switch (kind[i])
            {
                case ItemButton:
                    break;
                case ItemSeparator:
                    hide[i] = true;
                    if (afterItem && pending < 0)
                    {
                        pending = i;
                    }

                    break;
                default:
                    if (!hide[i])
                    {
                        if (pending >= 0)
                        {
                            hide[pending] = false;
                            pending = -1;
                        }

                        afterItem = true;
                    }

                    break;
            }
        }
    }

    // The main size the shown items take, with the gaps between them.
    private static float ShownMain(Span<FlexItem> items, Span<bool> hide, float gap)
    {
        float used = 0;
        int shown = 0;
        for (int i = 0; i < items.Length; i++)
        {
            if (!hide[i])
            {
                used += items[i].HypotheticalOuterMain + (shown > 0 ? gap : 0);
                shown++;
            }
        }

        return used;
    }

    // The number of hidden children, the button and the separators not counted: a separator the layout hides is no item for the
    // "More" menu (design §13.1, "The menu and toolbar group", "CommandBar").
    private static int CountHidden(Span<bool> hide, Span<int> kind)
    {
        int hidden = 0;
        for (int i = 0; i < hide.Length; i++)
        {
            if (hide[i] && kind[i] is not (ItemButton or ItemSeparator))
            {
                hidden++;
            }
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
