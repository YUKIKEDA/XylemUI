namespace XylemUI.Tools.UnicodeTableGen;

/// <summary>
/// Builds the minimized automaton of a word list and lays it out as bytes (design §4.15, "辞書の表"). The layout is the one
/// XylemUI.Text's WordDictionaries reads:
/// <list type="bullet">
/// <item>A state is its edges, in the order of their labels; the root is at offset 0. A state with no edge takes no bytes.</item>
/// <item>An edge is one byte, its label (7 bits) with 0x80 on the last edge of the state, then an unsigned LEB128 number whose
/// three low bits are: 1, the target is the state that follows the last edge (only on the last edge); 2, the target ends a
/// word; 4, the target has no edge. Without 1 and 4, the bits above are the zigzag of the target's offset less the offset of
/// the edge's label byte.</item>
/// </list>
/// </summary>
internal static class Dafsa
{
    /// <summary>
    /// Returns the bytes of the automaton of the words.
    /// </summary>
    /// <param name="words">The words, each as its labels.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Build(IEnumerable<byte[]> words)
    {
        var root = new Node();
        foreach (byte[] word in words)
        {
            Node node = root;
            foreach (byte label in word)
            {
                if (!node.Edges.TryGetValue(label, out Node? next))
                {
                    next = new Node();
                    node.Edges.Add(label, next);
                }

                node = next;
            }

            node.Final = true;
        }

        // Minimize: a state is the same as another with the same finality and the same edges to the same states.
        var states = new List<State>();
        var registry = new Dictionary<string, int>();
        int rootState = Canon(root, states, registry);

        // Order: depth first from the root, the target of the last edge right after its state where it can be.
        var order = new List<int>();
        var placed = new bool[states.Count];
        var stack = new Stack<int>();
        stack.Push(rootState);
        while (stack.Count > 0)
        {
            int s = stack.Pop();
            if (placed[s] || states[s].Edges.Length == 0)
            {
                continue;
            }

            placed[s] = true;
            order.Add(s);
            (byte Label, int Target)[] edges = states[s].Edges;
            for (int i = 0; i < edges.Length; i++)
            {
                if (!placed[edges[i].Target])
                {
                    stack.Push(edges[i].Target);
                }
            }
        }

        // The sizes of the numbers only grow from one round to the next, so the rounds end; a number shorter than its size is
        // padded with continuation bytes.
        int edgeCount = order.Sum(s => states[s].Edges.Length);
        var sizes = new int[edgeCount];
        Array.Fill(sizes, 1);
        var offsets = new int[states.Count];
        while (true)
        {
            int position = 0;
            int e = 0;
            foreach (int s in order)
            {
                offsets[s] = position;
                foreach (var _ in states[s].Edges)
                {
                    position += 1 + sizes[e++];
                }
            }

            bool changed = false;
            e = 0;
            for (int k = 0; k < order.Count; k++)
            {
                int s = order[k];
                int position2 = offsets[s];
                (byte Label, int Target)[] edges = states[s].Edges;
                for (int i = 0; i < edges.Length; i++)
                {
                    int size = Length(Number(states, order, offsets, k, i, position2));
                    if (size > sizes[e])
                    {
                        sizes[e] = size;
                        changed = true;
                    }

                    position2 += 1 + sizes[e++];
                }
            }

            if (!changed)
            {
                break;
            }
        }

        var bytes = new List<byte>();
        int edge = 0;
        for (int k = 0; k < order.Count; k++)
        {
            int s = order[k];
            (byte Label, int Target)[] edges = states[s].Edges;
            for (int i = 0; i < edges.Length; i++)
            {
                int at = bytes.Count;
                bytes.Add((byte)(edges[i].Label | (i == edges.Length - 1 ? 0x80 : 0)));
                ulong number = Number(states, order, offsets, k, i, at);
                int size = sizes[edge++];
                for (int b = 0; b < size; b++)
                {
                    byte low = (byte)(number & 0x7F);
                    number >>= 7;
                    bytes.Add(b < size - 1 ? (byte)(low | 0x80) : low);
                }
            }
        }

        return [.. bytes];
    }

    private static ulong Number(List<State> states, List<int> order, int[] offsets, int k, int i, int labelAt)
    {
        (byte Label, int Target)[] edges = states[order[k]].Edges;
        int target = edges[i].Target;
        ulong flags = states[target].Final ? 2UL : 0UL;
        if (states[target].Edges.Length == 0)
        {
            return flags | 4;
        }

        if (i == edges.Length - 1 && k + 1 < order.Count && order[k + 1] == target)
        {
            return flags | 1;
        }

        long delta = offsets[target] - labelAt;
        ulong zigzag = (ulong)((delta << 1) ^ (delta >> 63));
        return (zigzag << 3) | flags;
    }

    private static int Length(ulong number)
    {
        int length = 1;
        while (number >= 0x80)
        {
            number >>= 7;
            length++;
        }

        return length;
    }

    private static int Canon(Node node, List<State> states, Dictionary<string, int> registry)
    {
        (byte Label, int Target)[] edges = [.. node.Edges.OrderBy(static p => p.Key).Select(p => (p.Key, Canon(p.Value, states, registry)))];
        string key = (node.Final ? "1" : "0") + string.Join(",", edges.Select(static e => $"{e.Label}:{e.Target}"));
        if (!registry.TryGetValue(key, out int index))
        {
            index = states.Count;
            states.Add(new State(node.Final, edges));
            registry.Add(key, index);
        }

        return index;
    }

    private sealed class Node
    {
        public Dictionary<byte, Node> Edges { get; } = [];

        public bool Final { get; set; }
    }

    private sealed record State(bool Final, (byte Label, int Target)[] Edges);
}
