using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using XylemUI.Platform.Windows;

namespace XylemUI.E2E;

// Spike for row P02g2 (Issue #1594), not for merge: what AccessKit's text runs of a 10,000-line field cost to make and hand over.
// No window, no adapter, no screen reader: each update is made with AccessKit's node calls, as Win32Accessibility makes its nodes,
// and then freed (accesskit_tree_update_free) instead of being given to an adapter, so the adapter's own work (its diff of the tree
// and the UIA events) is not in these figures. The field is a MultilineTextInput whose children are one TextRun per line of 40 ASCII
// characters, 20 high; each run has its value, character_lengths, word_starts, bounds, and a transform to its origin.
//
// Cases, each timed over Samples updates after 10 warm-up updates:
//   caret     the caret moves one character: the field's node again, with its text_selection and its children.
//   insert    one character typed in line 5,000: that run and the field's node.
//   enter     Enter in the middle of line 5,000 (undone before the next sample): the two halves, every run below that moves down
//             one line, and the field's node with 10,001 children. With --line-ids, a run's id is its line number, so the runs below
//             also change their value; without it, a run keeps the id it was made with.
//   scroll    a scroll of one line: without --container, every run's transform takes the offset (10,000 runs again); with
//             --container, the runs are under a GenericContainer whose transform alone takes it (the container's node again).
// "whole" is the whole tree, made as at the first WM_GETOBJECT; "whole_first_us" is the first such build of the process alone.
// Reports the mean, median, and the managed bytes each update allocates (AccessKit's native allocations are not counted).
internal static unsafe partial class TextRunCost
{
    private const int Samples = 101;
    private const int Lines = 10_000;
    private const int Changed = 5_000;
    private const double LineHeight = 20;
    private const byte RoleTextRun = 1;
    private const byte RoleGenericContainer = 14;
    private const byte RoleMultilineTextInput = 31;
    private const ulong FieldId = 1;
    private const ulong ContainerId = 2;

    public static int Run(bool lineIds, bool container, bool positions)
    {
        var lines = new List<byte[]>(Lines + 1);
        for (int i = 0; i < Lines; i++)
        {
            lines.Add(
                Encoding.ASCII.GetBytes(
                    "line " + i.ToString("D5", System.Globalization.CultureInfo.InvariantCulture) + ": the quick brown fox jumps ok"
                )
            );
        }

        var ids = new List<ulong>(Lines + 1);
        ulong next = 100;
        for (int i = 0; i < Lines; i++)
        {
            ids.Add(next++);
        }

        byte[] lengths = new byte[64];
        Array.Fill(lengths, (byte)1);
        byte[] words = new byte[16];
        float[] xs = new float[64];
        float[] widths = new float[64];
        for (int i = 0; i < xs.Length; i++)
        {
            xs[i] = i * 7f;
            widths[i] = 7f;
        }

        ulong[] children = new ulong[Lines + 1];
        double scroll = 0;
        int caret = 0;

        ulong IdOf(int line) => lineIds ? 100 + (ulong)line : ids[line];

        void PushRun(nint update, int line, double offset)
        {
            byte[] text = lines[line];
            nint node = AccessKit.NodeNew(RoleTextRun);
            fixed (byte* t = text)
            {
                AccessKit.NodeSetValue(node, t, (nuint)text.Length);
            }

            int n = text.Length;
            int w = 0;
            for (int c = 0; c < n && w < words.Length; c++)
            {
                if (c == 0 || text[c - 1] == (byte)' ')
                {
                    words[w++] = (byte)c;
                }
            }

            fixed (byte* l = lengths)
            {
                fixed (byte* ws = words)
                {
                    NodeSetCharacterLengths(node, (nuint)n, l);
                    NodeSetWordStarts(node, (nuint)w, ws);
                }
            }

            if (positions)
            {
                fixed (float* x = xs)
                {
                    fixed (float* wd = widths)
                    {
                        NodeSetCharacterPositions(node, (nuint)n, x);
                        NodeSetCharacterWidths(node, (nuint)n, wd);
                    }
                }
            }

            AccessKit.NodeSetTransform(node, new AccessKit.Affine(1, 0, 0, 1, 0, (line * LineHeight) - offset));
            AccessKit.NodeSetBounds(node, new AccessKit.Rect(0, 0, n * 7, LineHeight));
            AccessKit.TreeUpdatePushNode(update, IdOf(line), node);
        }

        void PushChildren(nint node)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                children[i] = IdOf(i);
            }

            fixed (ulong* c = children)
            {
                AccessKit.NodeSetChildren(node, (nuint)lines.Count, c);
            }
        }

        void PushField(nint update)
        {
            nint node = AccessKit.NodeNew(RoleMultilineTextInput);
            if (container)
            {
                ulong only = ContainerId;
                AccessKit.NodeSetChildren(node, 1, &only);
            }
            else
            {
                PushChildren(node);
            }

            AccessKit.NodeSetBounds(node, new AccessKit.Rect(0, 0, 400, 300));
            var at = new TextPosition(IdOf(0), (nuint)caret);
            NodeSetTextSelection(node, new TextSelection(at, at));
            AccessKit.TreeUpdatePushNode(update, FieldId, node);
        }

        void PushContainer(nint update)
        {
            nint node = AccessKit.NodeNew(RoleGenericContainer);
            PushChildren(node);
            AccessKit.NodeSetTransform(node, new AccessKit.Affine(1, 0, 0, 1, 0, -scroll));
            AccessKit.TreeUpdatePushNode(update, ContainerId, node);
        }

        using var report = new Report("textruns");
        report.Text("ids", lineIds ? "line" : "key");
        report.Number("container", container ? 1 : 0);
        report.Number("positions", positions ? 1 : 0);

        void PushWhole()
        {
            nint update = AccessKit.TreeUpdateWithCapacityAndFocus(Lines + 2, FieldId);
            PushField(update);
            if (container)
            {
                PushContainer(update);
            }

            for (int i = 0; i < Lines; i++)
            {
                PushRun(update, i, container ? 0 : scroll);
            }

            TreeUpdateFree(update);
        }

        // The first build of the process, alone (cold), then the same build timed as the other cases.
        long t0 = Stopwatch.GetTimestamp();
        PushWhole();
        report.Number("whole_first_us", Stopwatch.GetElapsedTime(t0).TotalMicroseconds);
        Measure(report, "whole", PushWhole);

        Measure(report, "caret", () =>
        {
            caret = (caret + 1) % 40;
            nint u = AccessKit.TreeUpdateWithCapacityAndFocus(1, FieldId);
            PushField(u);
            TreeUpdateFree(u);
        });

        Measure(report, "insert", () =>
        {
            byte[] line = lines[Changed];
            line[10] = (byte)(line[10] == (byte)'x' ? 'y' : 'x');
            nint u = AccessKit.TreeUpdateWithCapacityAndFocus(2, FieldId);
            PushRun(u, Changed, container ? 0 : scroll);
            PushField(u);
            TreeUpdateFree(u);
        });

        byte[] whole = lines[Changed];
        byte[] head = whole[..20];
        byte[] tail = whole[20..];
        Measure(report, "enter", () =>
        {
            lines[Changed] = head;
            lines.Insert(Changed + 1, tail);
            ids.Insert(Changed + 1, next++);
            int moved = lines.Count - Changed;
            nint u = AccessKit.TreeUpdateWithCapacityAndFocus((nuint)(moved + 2), FieldId);
            for (int i = Changed; i < lines.Count; i++)
            {
                PushRun(u, i, container ? 0 : scroll);
            }

            if (container)
            {
                PushContainer(u);
            }

            PushField(u);
            TreeUpdateFree(u);
            lines[Changed] = whole;
            lines.RemoveAt(Changed + 1);
            ids.RemoveAt(Changed + 1);
        });

        Measure(report, "scroll", () =>
        {
            scroll += LineHeight;
            if (container)
            {
                nint u = AccessKit.TreeUpdateWithCapacityAndFocus(1, FieldId);
                PushContainer(u);
                TreeUpdateFree(u);
            }
            else
            {
                nint u = AccessKit.TreeUpdateWithCapacityAndFocus(Lines, FieldId);
                for (int i = 0; i < Lines; i++)
                {
                    PushRun(u, i, scroll);
                }

                TreeUpdateFree(u);
            }
        });

        return 0;
    }

    private static void Measure(Report report, string name, Action step)
    {
        var times = new double[Samples];
        long bytes = 0;
        for (int i = -10; i < Samples; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long t = Stopwatch.GetTimestamp();
            step();
            double us = Stopwatch.GetElapsedTime(t).TotalMicroseconds;
            long after = GC.GetAllocatedBytesForCurrentThread();
            if (i >= 0)
            {
                times[i] = us;
                bytes += after - before;
            }
        }

        double mean = times.Average();
        Array.Sort(times);
        report.Number(name + "_mean_us", mean);
        report.Number(name + "_median_us", times[Samples / 2]);
        report.Number(name + "_bytes", bytes / Samples);
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct TextPosition(ulong node, nuint index)
    {
        private readonly ulong _node = node;
        private readonly nuint _index = index;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct TextSelection(TextPosition anchor, TextPosition focus)
    {
        private readonly TextPosition _anchor = anchor;
        private readonly TextPosition _focus = focus;
    }

    [LibraryImport("accesskit", EntryPoint = "accesskit_node_set_character_lengths")]
    private static partial void NodeSetCharacterLengths(nint node, nuint length, byte* values);

    [LibraryImport("accesskit", EntryPoint = "accesskit_node_set_word_starts")]
    private static partial void NodeSetWordStarts(nint node, nuint length, byte* values);

    [LibraryImport("accesskit", EntryPoint = "accesskit_node_set_character_positions")]
    private static partial void NodeSetCharacterPositions(nint node, nuint length, float* values);

    [LibraryImport("accesskit", EntryPoint = "accesskit_node_set_character_widths")]
    private static partial void NodeSetCharacterWidths(nint node, nuint length, float* values);

    [LibraryImport("accesskit", EntryPoint = "accesskit_node_set_text_selection")]
    private static partial void NodeSetTextSelection(nint node, TextSelection value);

    [LibraryImport("accesskit", EntryPoint = "accesskit_tree_update_free")]
    private static partial void TreeUpdateFree(nint update);
}
