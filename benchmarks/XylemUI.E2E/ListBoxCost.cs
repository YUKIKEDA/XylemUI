using System.Diagnostics;
using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a list box (row B4, design §13.1, "The list and data group", "What the implementation PRs measure" 1 to 4), with no
// window and no GPU: an extended list box of 10,000 items in a box of 320 x 400 with a padding of 20 at its right (the list's own room
// beside its rows, where a band starts), each row a box 20 high whose background follows its selection and its focus, in a window of
// 400 x 420. A second list has the same items in 100 groups of 100, each under a header 20 high that stays at the viewport's start.
// The clock is the scene's own and moves 16 ms a frame.
//
// Each measured step is timed in three stages: the input (the key's down and up, the text, the pointer's move, the scroll position
// set, or for the band's scroll at an edge the animations' tick that scrolls it), the materialization and layout (the list's rows
// made for its range and the layout passes, as RunFrame runs them), and the rest of the frame (RunFrame, which then finds no layout
// to do, and builds the display list; with any frame the step asked for after it). The bytes are those of the whole step on the
// thread. A step that makes rows, because the range moved, is counted apart: its bytes are given whole, and less the bytes its rows
// take to make (make_row_bytes, the median for each row of scroll steps that make rows and press no key): the median of what is
// left, the number of steps where something is left, and the most left in one.
//
//   1. Down, Shift+Down, Control+Down from the first item: a run of 40 from Home, which is not measured; the first steps move inside
//      the rows made, the later ones scroll the list a row at a time and make a row.
//      In a third list, of the same items in groups of 10, Down runs the same way (group_down): a run of 40 crosses four headers,
//      which the keys pass over, and a step that scrolls makes an item's row or a header's; the bytes left are less both kinds'
//      (group_make_row_bytes, group_make_header_bytes, from that list's scroll steps). Shift+Down runs the same way
//      (group_shift_down). The same list with StickyGroupHeaders off runs Down again (group_down_unstuck, with
//      unstuck_make_row_bytes and unstuck_make_header_bytes), so that the cost of the header that stays is the difference.
//      In a fourth list, of the same items in one group, Down runs 1,200 from Home twice and the second run is measured
//      (one_group_down): its places in the group run to 1,200, past the 1,024 records of places the list kept before row B13, which
//      it then made again as the keys moved; the list now gives the places as numbers and keeps no record.
//   2. Typing: four items near the top are named alpha, bravo, charlie, and delta, and a, b, c, d are typed in turn, each more than a
//      second after the one before, so that each starts a search; d's search starts after the item and finds it, and a's after delta
//      goes round the 10,000 items (type_round).
//   3. The band from the room beside the rows at the first row: moves between two points inside the viewport (to the 11th row and
//      the 13th); then the pointer 10 below the viewport, where the list scrolls itself 8 a frame and the band takes the rows it
//      brings, brought back to the top every 50 frames.
//   4. The list in groups scrolled back and forth by 10 across the start of group 50's header, which changes the header that stays,
//      and back and forth by 10 inside group 50, which changes none. The offsets are chosen so that the range's ends make no row;
//      the step back across the start makes group 49's header again, which stays at the start out of the range
//      (sticky_change_making).
//   5. Moving rows (row B4's fifth implementation PR), in a list whose app swaps between orders it made before, so that its own
//      writes allocate nothing: Alt+Down on item 5, which moves it past item 6, and Alt+Up, which moves it back (move_down,
//      move_up), and the same change of the items written with no key (items_swap). A drag of item 2 over the list: moves between y 135 and y 155, which change the place (the gap moves from before
//      item 7 to before item 8, and the rows between shift; drag_gap_change), and between y 135 and y 137, which do not
//      (drag_gap_same). The drop: item 2 dragged to before item 8 and released, then dragged back to before item 3 and released; the
//      release is measured (drop). Below the list, a check box's row turned by Space (check_row_space).
//
// With --a11y, the lists in groups run twice instead, without the accessibility tree (plain_) and with it started (a11y_), as a
// window's screen reader starts it. The frame brings the tree up to date after the layout (WindowFrames.RunFrame), so the tree's
// update is in the rest of the step: the difference between the two runs' figures is the tree's cost. The list of groups of 10 runs
// its scroll steps and Down as in 1 (group_make_row_bytes, group_down), so that the rows and the headers it makes, and the header the
// keys pass, are written to the tree; the list of groups of 100 runs the scrolls of 4 (sticky_change, sticky_same), which change the
// header that stays. After each kind with the tree, the node of the focused row, or of each header the list shows, is read from it.
internal static class ListBoxCost
{
    private const int Items = 10_000;
    private const int Groups = 100;
    private const int SmallGroup = 10;
    private const int LongRun = 1_200;
    private const int Steps = 1_000;
    private const int Warm = 200;
    private const float RowHeight = 20;

    public static int Run(bool accessibility = false)
    {
        UiThread.Initialize();
        using var report = new Report(accessibility ? "listbox-a11y" : "listbox");
        report.Number("items", Items);
        if (accessibility)
        {
            return RunAccessibility(report);
        }

        using (var scene = new ListBoxScene(0))
        {
            (double rowBytes, _) = MakeRowBytes(report, scene, string.Empty);
            Arrows(report, scene, "down", KeyModifiers.None, rowBytes);
            Arrows(report, scene, "shift_down", KeyModifiers.Shift, rowBytes);
            Arrows(report, scene, "ctrl_down", KeyModifiers.Control, rowBytes);
            Typing(report, scene);
            Band(report, scene, rowBytes);
        }

        // The same list from a list signal, whose rows a B+ tree holds (row P02e3, design §3.4): the scroll and the arrows' frames.
        using (var scene = new ListBoxScene(0, spliced: true))
        {
            (double rowBytes, _) = MakeRowBytes(report, scene, "spliced_");
            Arrows(report, scene, "spliced_down", KeyModifiers.None, rowBytes);
            Arrows(report, scene, "spliced_shift_down", KeyModifiers.Shift, rowBytes);
        }

        using (var scene = new ListBoxScene(Items / Groups))
        {
            report.Number("groups", Groups);
            Sticky(report, scene);
        }

        // Down in a list of groups of 10, so that a run of 40 crosses four headers: the keys pass over them, and a step that scrolls
        // makes an item's row or a header's.
        using (var scene = new ListBoxScene(SmallGroup))
        {
            report.Number("group_down_group_items", SmallGroup);
            (double rowBytes, double headerBytes) = MakeRowBytes(report, scene, "group_");
            Arrows(report, scene, "group_down", KeyModifiers.None, rowBytes, headerBytes);
            Arrows(report, scene, "group_shift_down", KeyModifiers.Shift, rowBytes, headerBytes);
        }

        using (var scene = new ListBoxScene(SmallGroup, sticky: false))
        {
            (double rowBytes, double headerBytes) = MakeRowBytes(report, scene, "unstuck_");
            Arrows(report, scene, "group_down_unstuck", KeyModifiers.None, rowBytes, headerBytes);
        }

        using (var scene = new ListBoxScene(Items))
        {
            (double rowBytes, double headerBytes) = MakeRowBytes(report, scene, "one_group_");
            OneGroup(report, scene, rowBytes, headerBytes);
        }

        using (var scene = new ListBoxScene(0, moves: true))
        {
            Moves(report, scene);
            Drags(report, scene);
            Drops(report, scene);
            CheckRowSpace(report, scene);
        }

        return 0;
    }

    // The lists in groups without the accessibility tree and with it: Down in groups of 10, and the staying header's scrolls in groups
    // of 100.
    private static int RunAccessibility(Report report)
    {
        report.Number("group_down_group_items", SmallGroup);
        report.Number("groups", Groups);
        foreach (bool accessibility in (bool[])[false, true])
        {
            string prefix = accessibility ? "a11y_" : "plain_";
            using (var scene = new ListBoxScene(SmallGroup, accessibility: accessibility))
            {
                (double rowBytes, double headerBytes) = MakeRowBytes(report, scene, prefix + "group_");
                Arrows(report, scene, prefix + "group_down", KeyModifiers.None, rowBytes, headerBytes);
                if (accessibility)
                {
                    scene.CheckAccessibleFocus();
                }
            }

            using (var scene = new ListBoxScene(Items / Groups, accessibility: accessibility))
            {
                Sticky(report, scene, prefix);
                if (accessibility)
                {
                    scene.CheckAccessibleSticky();
                }
            }
        }

        return 0;
    }

    // Alt+Down and Alt+Up on item 5, by turns: the app swaps the orders.
    private static void Moves(Report report, ListBoxScene scene)
    {
        scene.Key(Key.Home, KeyModifiers.None);
        for (int i = 0; i < 5; i++)
        {
            scene.Key(Key.Down, KeyModifiers.None);
        }

        scene.Settle();
        var down = new Tally(Steps);
        var up = new Tally(Steps);
        int keys = 0;
        for (int i = -Warm; up.Inside.Count < Steps; i++)
        {
            keys++;
            bool forward = (i & 1) == 0;
            Stage stage = scene.Step(() => scene.Key(forward ? Key.Down : Key.Up, KeyModifiers.Alt));
            if (i >= 0)
            {
                (forward ? down : up).Add(stage);
            }
        }

        scene.CheckMoves(keys, 5);
        down.Inside.Write(report, "move_down");
        up.Inside.Write(report, "move_up");
        report.Number("move_making_steps", down.Made.Count + up.Made.Count);

        // The same change of the items written by the app with no key: what the list does for any change of 10,000 items.
        var swaps = new Tally(Steps);
        for (int i = -Warm; swaps.Inside.Count < Steps; i++)
        {
            Stage stage = scene.Step(scene.Swap);
            if (i >= 0)
            {
                swaps.Add(stage);
            }
        }

        swaps.Inside.Write(report, "items_swap");
    }

    // A drag of item 2 (y 50) over the list: between y 135 and 155 the place changes, between 135 and 137 it does not.
    private static void Drags(Report report, ListBoxScene scene)
    {
        scene.Settle();
        scene.Press(10, 50);
        scene.Move(10, 60);
        scene.Move(10, 135);
        scene.Settle();
        var change = new Tally(Steps);
        var same = new Tally(Steps);
        for (int i = -Warm; same.Inside.Count < Steps; i++)
        {
            int y = (i & 3) switch
            {
                0 => 155,
                2 => 137,
                _ => 135,
            };
            Stage stage = scene.Step(() => scene.Move(10, y));
            if (i >= 0)
            {
                (y == 137 || (y == 135 && (i & 3) == 3) ? same : change).Add(stage);
            }
        }

        scene.CheckGap();
        scene.Cancel();
        scene.Settle();
        change.Inside.Write(report, "drag_gap_change");
        same.Inside.Write(report, "drag_gap_same");
        report.Number("drag_making_steps", change.Made.Count + same.Made.Count);
    }

    // Item 2 dragged before item 8 and released, then from its new place (index 7, y 150) before item 3 (y 45) and released.
    private static void Drops(Report report, ListBoxScene scene)
    {
        var drops = new Tally(Steps);
        for (int i = -Warm; drops.Inside.Count + drops.Made.Count < Steps; i++)
        {
            bool there = (i & 1) == 0;
            int from = there ? 50 : 150;
            int to = there ? 155 : 45;
            scene.Press(10, from);
            scene.Move(10, from + 10);
            scene.Move(10, to);
            scene.Settle();
            Stage stage = scene.Step(() => scene.Drop(10, to));
            if (i >= 0)
            {
                drops.Add(stage);
            }
        }

        scene.CheckDrops();
        drops.Inside.Write(report, "drop");
        report.Number("drop_making_steps", drops.Made.Count);
    }

    // Space on the check box's row below the list.
    private static void CheckRowSpace(Report report, ListBoxScene scene)
    {
        scene.FocusCheckRow();
        var steps = new Tally(Steps);
        for (int i = -Warm; steps.Inside.Count < Steps; i++)
        {
            Stage stage = scene.Step(() => scene.Key(Key.Space, KeyModifiers.None));
            if (i >= 0)
            {
                steps.Add(stage);
            }
        }

        scene.CheckChecks(Steps + Warm);
        steps.Inside.Write(report, "check_row_space");
    }

    // The bytes of making an item's row, and in a list of groups a header's: scroll steps of one row from the top, each making a row
    // past the range's end and dropping one before its start; the median of the steps that made only rows of the kind.
    private static (double Row, double Header) MakeRowBytes(Report report, ListBoxScene scene, string prefix)
    {
        var steps = new Tally(Steps);
        int at = 0;
        for (int i = -Warm; steps.Made.Count < Steps; i++)
        {
            if (at == 0 || at > 200)
            {
                scene.ScrollTo(0);
                scene.Settle();
                at = 1;
            }

            Stage stage = scene.Step(() => scene.ScrollTo(at * RowHeight));
            at++;
            if (i >= 0)
            {
                steps.Add(stage);
            }
        }

        double bytes = steps.Made.RowBytes(headers: false);
        double header = steps.Made.RowBytes(headers: true);
        report.Number(prefix + "make_row_bytes", bytes);
        if (header > 0)
        {
            report.Number(prefix + "make_header_bytes", header);
        }

        steps.Made.Write(report, prefix + "scroll_making", bytes, header);
        return (bytes, header);
    }

    private static void Arrows(Report report, ListBoxScene scene, string name, KeyModifiers modifiers, double rowBytes, double headerBytes = 0)
    {
        var steps = new Tally(Steps);
        int run = 0;
        for (int i = -Warm; steps.Inside.Count < Steps || steps.Made.Count < Steps; i++)
        {
            if (run == 0)
            {
                scene.Key(Key.Home, KeyModifiers.None);
                scene.Settle();
            }

            Stage stage = scene.Step(() => scene.Key(Key.Down, modifiers));
            run = (run + 1) % 40;
            if (i >= 0)
            {
                steps.Add(stage);
            }
        }

        // A run of 40 from Home ends on item 40, over four headers in a list of groups of 10.
        scene.CheckArrow(modifiers, run == 0 ? 40 : run);
        steps.Inside.Write(report, name);
        steps.Made.Write(report, name + "_making", rowBytes, headerBytes);
    }

    // Down 1,200 times from Home in one group, twice; the second run is measured. Most steps scroll and make a row, so the steps
    // inside the rows made are few.
    private static void OneGroup(Report report, ListBoxScene scene, double rowBytes, double headerBytes)
    {
        var steps = new Tally(LongRun);
        for (int pass = 0; pass < 2; pass++)
        {
            scene.Key(Key.Home, KeyModifiers.None);
            scene.Settle();
            for (int i = 0; i < LongRun; i++)
            {
                Stage stage = scene.Step(() => scene.Key(Key.Down, KeyModifiers.None));
                if (pass == 1)
                {
                    steps.Add(stage);
                }
            }
        }

        scene.CheckArrow(KeyModifiers.None, LongRun);
        steps.Inside.Write(report, "one_group_down");
        steps.Made.Write(report, "one_group_down_making", rowBytes, headerBytes);
    }

    private static void Typing(Report report, ListBoxScene scene)
    {
        scene.Key(Key.Home, KeyModifiers.None);
        scene.Settle();
        var near = new Tally(Steps);
        var round = new Tally(Steps);
        for (int i = -Warm; round.Inside.Count < Steps; i++)
        {
            int letter = ((i % 4) + 4) % 4;
            scene.Wait(TimeSpan.FromSeconds(2));
            Stage stage = scene.Step(() => scene.Type(letter));
            if (i >= 0)
            {
                (letter == 0 ? round : near).Add(stage);
            }
        }

        scene.CheckTyped();
        near.Inside.Write(report, "type");
        round.Inside.Write(report, "type_round");
        report.Number("type_making_steps", near.Made.Count + round.Made.Count);
    }

    private static void Band(Report report, ListBoxScene scene, double rowBytes)
    {
        scene.Key(Key.Home, KeyModifiers.None);
        scene.Settle();

        // In the room beside the rows, left of the list's scroll bar (PR #1377), which lies over the room's right 12 and shows
        // under the pointer: a press on it would drag the thumb, not start the band.
        scene.Press(302, 10);
        scene.Move(150, 200);
        scene.Settle();
        var moves = new Tally(Steps);
        for (int i = -Warm; moves.Inside.Count < Steps; i++)
        {
            int y = (i & 1) == 0 ? 200 : 250;
            Stage stage = scene.Step(() => scene.Move(150, y));
            if (i >= 0)
            {
                moves.Add(stage);
            }
        }

        scene.CheckBand(12);
        moves.Inside.Write(report, "band_move");
        report.Number("band_move_making_steps", moves.Made.Count);

        var edge = new Tally(Steps);
        int run = 0;
        for (int i = -Warm; edge.Inside.Count < Steps || edge.Made.Count < Steps; i++)
        {
            if (run == 0)
            {
                scene.Move(150, 200);
                scene.ScrollTo(0);
                scene.Settle();
                scene.Move(150, 410);
                scene.Frame();
            }

            Stage stage = scene.Step(scene.Tick, settle: false);
            run = (run + 1) % 50;
            if (i >= 0)
            {
                edge.Add(stage);
            }
        }

        scene.CheckEdge();
        edge.Inside.Write(report, "band_edge");
        edge.Made.Write(report, "band_edge_making", rowBytes);
        scene.Move(150, 200);
        scene.Release(150, 200);
        scene.Settle();
    }

    private static void Sticky(Report report, ListBoxScene scene, string prefix = "")
    {
        // Group 50's header starts at 50 groups of 101 rows; every row is 20 high.
        float header = 50 * 101 * RowHeight;
        (string Name, float Low, float High)[] kinds =
        [
            (prefix + "sticky_change", header - 5, header + 5),
            (prefix + "sticky_same", header + 30, header + 40),
        ];
        foreach ((string name, float low, float high) in kinds)
        {
            scene.ScrollTo(low);
            scene.Settle();
            var steps = new Tally(Steps);
            for (int i = -Warm; steps.Inside.Count < Steps; i++)
            {
                float offset = (i & 1) == 0 ? high : low;
                Stage stage = scene.Step(() => scene.ScrollTo(offset));
                if (i >= 0)
                {
                    steps.Add(stage);
                }
            }

            steps.Inside.Write(report, name);
            steps.Made.Write(report, name + "_making");
            report.Number(name + "_stuck", scene.StickyCount);
        }
    }

    // The times of a step's stages, its bytes, and the items' rows and the headers' rows it made.
    private readonly record struct Stage(double Input, double Layout, double Rest, long Bytes, int Made, int Headers);

    // The steps of one kind, split by whether they made rows.
    private sealed class Tally(int steps)
    {
        public Figures Inside { get; } = new(steps);

        public Figures Made { get; } = new(steps);

        public void Add(Stage stage) => (stage.Made > 0 || stage.Headers > 0 ? Made : Inside).Add(stage);
    }

    // At most a number of steps: the medians of their stages and of their whole, and their bytes and rows made.
    private sealed class Figures(int steps)
    {
        private readonly double[] _input = new double[steps];
        private readonly double[] _layout = new double[steps];
        private readonly double[] _rest = new double[steps];
        private readonly double[] _total = new double[steps];
        private readonly long[] _stepBytes = new long[steps];
        private readonly int[] _stepRows = new int[steps];
        private readonly int[] _stepHeaders = new int[steps];
        private long _bytes;
        private long _made;
        private long _headers;

        public int Count { get; private set; }

        // The median of a step's bytes for each row it made, over the steps that made only items' rows, or only headers' rows.
        public double RowBytes(bool headers)
        {
            int[] made = headers ? _stepHeaders : _stepRows;
            int[] other = headers ? _stepRows : _stepHeaders;
            double[] each = [.. Enumerable.Range(0, Count).Where(i => made[i] > 0 && other[i] == 0).Select(i => (double)_stepBytes[i] / made[i])];
            Array.Sort(each);
            return each.Length == 0 ? 0 : each[each.Length / 2];
        }

        public void Add(Stage stage)
        {
            if (Count == _input.Length)
            {
                return;
            }

            _input[Count] = stage.Input;
            _layout[Count] = stage.Layout;
            _rest[Count] = stage.Rest;
            _total[Count] = stage.Input + stage.Layout + stage.Rest;
            _stepBytes[Count] = stage.Bytes;
            _stepRows[Count] = stage.Made;
            _stepHeaders[Count] = stage.Headers;
            _bytes += stage.Bytes;
            _made += stage.Made;
            _headers += stage.Headers;
            Count++;
        }

        // The medians in microseconds, the bytes a step, and, given the bytes of making a row, what is left of a step's bytes less its
        // rows': the median, the steps where something is left, and the most.
        public void Write(Report report, string name, double rowBytes = double.NaN, double headerBytes = 0)
        {
            report.Number(name + "_steps", Count);
            report.Number(name + "_input_us_p50", Median(_input));
            report.Number(name + "_layout_us_p50", Median(_layout));
            report.Number(name + "_rest_us_p50", Median(_rest));
            report.Number(name + "_us_p50", Median(_total));
            report.Number(name + "_bytes_per_step", Count == 0 ? 0 : (double)_bytes / Count);
            if (!double.IsNaN(rowBytes))
            {
                report.Number(name + "_rows_per_step", Count == 0 ? 0 : (double)_made / Count);
                if (_headers > 0)
                {
                    report.Number(name + "_headers_per_step", (double)_headers / Count);
                }

                double[] left =
                [
                    .. Enumerable.Range(0, Count).Select(i => _stepBytes[i] - (_stepRows[i] * rowBytes) - (_stepHeaders[i] * headerBytes)),
                ];
                Array.Sort(left);
                report.Number(name + "_bytes_less_rows_p50", Count == 0 ? 0 : left[Count / 2]);
                report.Number(name + "_steps_with_bytes_left", left.Count(b => b > 0));
                report.Number(name + "_bytes_left_max", Count == 0 ? 0 : left[^1]);
            }
        }

        private double Median(double[] values)
        {
            if (Count == 0)
            {
                return 0;
            }

            Array.Sort(values, 0, Count);
            return values[Count / 2];
        }
    }

    // The window with the list box, its input, and its clock.
    private sealed class ListBoxScene : IDisposable
    {
        private static readonly string[] Named = ["alpha", "bravo", "charlie", "delta"];
        private static readonly string[] Letters = ["a", "b", "c", "d"];

        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly HeldFrames _scheduler = new();
        private readonly SceneTime _time = new();
        private readonly UiTree _tree = new();
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly SelectionModel<int> _selection = new(SelectionMode.Extended);
        private readonly string[] _texts = new string[Items];

        // The item of each row, by its node's slot: a slot a dropped row frees is taken by a row made after it, so that the map stops
        // growing once the rows' slots are all used (keyed by the handle, it would keep a key for every row ever made).
        private readonly Dictionary<int, int> _rowItems = [];
        private readonly Signal<bool> _checked = Signal.Create(false);
        private Element _box;
        private Element _checkRow;
        private Signal<IReadOnlyList<int>>? _list;
        private IReadOnlyList<int>? _first;
        private IReadOnlyList<int>? _swapped;
        private IReadOnlyList<int>? _dropped;
        private int _moves;
        private int _drops;
        private int _turns;
        private ScrollState? _scroll;
        private int _made;
        private int _madeHeaders;

        // groupItems: the items in a group, 0 for a list with no groups; sticky: whether a group's header stays at the start; moves:
        // whether the rows move, the app swapping orders made before, with a check box's row below the list; spliced: whether the items
        // come from a list signal; accessibility: whether the accessibility tree is started, which each frame then brings up to date.
        public ListBoxScene(int groupItems, bool sticky = true, bool moves = false, bool spliced = false, bool accessibility = false)
        {
            for (int i = 0; i < _texts.Length; i++)
            {
                _texts[i] = i is >= 1 and <= 4 ? Named[i - 1] : $"Item {i:D5}";
            }

            int[] items = [.. Enumerable.Range(0, Items)];
            int[] swapped = [.. items];
            (swapped[5], swapped[6]) = (6, 5);
            int[] dropped = [0, 1, 3, 4, 5, 6, 7, 2, .. items[8..]];
            (_first, _swapped, _dropped) = (items, swapped, dropped);
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default, time: _time);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                // The English strings, which the list's scroll bar reads for its name (PR #1377 gave the list box the bar): without
                // them the list box throws while it is made.
                _scope = Scope.Create(() => _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), View).Node));
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(400, 420), 1);
            Frame();
            _scroll = _tree.ScrollStateOf(_box.Node) ?? throw new InvalidOperationException("The list box has no scroll state.");
            _ = _tree.MainWindow.Focus.Focus(_box.Node);
            if (accessibility)
            {
                _tree.MainWindow.Accessibility.Start();
            }

            Settle();

            Element View()
            {
                var options = new ListBoxOptions<int, int>
                {
                    TextOf = i => _texts[i],
                    RubberBandLook = Band,
                    StickyGroupHeaders = sticky,
                    OnMove = moves ? Moved : null,
                    MovePreview = moves ? static _ => Box().Width(40).Height(RowHeight) : null,
                };
                Signal<IReadOnlyList<int>> list = Signal.Create<IReadOnlyList<int>>(items);
                _list = list;
                _box = (
                    spliced ? ListBox(Signal.CreateList<int, int>(items, static i => i), _selection, MakeRow, options)
                    : groupItems > 0 ? ListBox(list, static i => i, _selection, MakeRow, i => i / groupItems, MakeHeader, options)
                    : ListBox(list, static i => i, _selection, MakeRow, options)
                )
                    .Width(320)
                    .Height(400)
                    .Padding(0, 0, 20, 0);
                _checkRow = CheckRow(_checked, Box().Width(320).Height(RowHeight));
                return moves ? Column(_box, _checkRow) : Column(_box);
            }
        }

        public int StickyCount => _tree.VirtualHostOf(_box.Node)?.StickyCount ?? 0;

        // One step: the input, the materialization and layout, and the rest of the frame with any frame it asked for after it.
        public Stage Step(Action input, bool settle = true)
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            int made = _made;
            int headers = _madeHeaders;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            input();
            long t1 = Stopwatch.GetTimestamp();
            _ = _tree.Materialize(0);
            LayoutEngine.RunLayoutPass(_tree);
            for (int round = 1; round <= 32 && _tree.Materialize(round); round++)
            {
                LayoutEngine.RunLayoutPass(_tree);
            }

            _tree.TellWatchersAfterLayout();
            _tree.PublishLayoutValues();
            long t2 = Stopwatch.GetTimestamp();
            _scheduler.Drop();
            _frames.RunFrame();
            int extra = 0;
            while (settle && extra < 4 && _scheduler.Run())
            {
                extra++;
            }

            long t3 = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            return new Stage(
                Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds,
                Stopwatch.GetElapsedTime(t1, t2).TotalMicroseconds,
                Stopwatch.GetElapsedTime(t2, t3).TotalMicroseconds,
                bytes,
                _made - made,
                _madeHeaders - headers
            );
        }

        public void Frame()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _scheduler.Drop();
            _frames.RunFrame();
        }

        // Runs the frames asked for until none is, at most 8.
        public void Settle()
        {
            Frame();
            for (int i = 0; i < 8 && _scheduler.Run(); i++)
            {
                _time.Advance(TimeSpan.FromMilliseconds(16));
            }
        }

        // The accessibility tree has a node for the focused row, the steps having written the rows they made.
        public void CheckAccessibleFocus()
        {
            if (_tree.MainWindow.Accessibility.Find(_tree.MainWindow.Focus.Focused) is null)
            {
                throw new InvalidOperationException("The accessibility tree has no node for the focused row.");
            }
        }

        // The accessibility tree has a node for each header the list keeps at the start.
        public void CheckAccessibleSticky()
        {
            if (StickyCount == 0)
            {
                throw new InvalidOperationException("No header stays at the start.");
            }

            for (NodeHandle at = _tree.Nodes.GetRef(_box.Node).FirstChild; !at.IsNone; at = _tree.Nodes.GetRef(at).NextSibling)
            {
                if (!_rowItems.ContainsKey(at.Index) && _tree.MainWindow.Accessibility.Find(at) is null && !_tree.Nodes.GetRef(at).HidesSubtree)
                {
                    throw new InvalidOperationException("The accessibility tree has no node for a header the list shows.");
                }
            }
        }

        public void Wait(TimeSpan time) => _time.Advance(time);

        public void Key(Key key, KeyModifiers modifiers)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, modifiers, false, TimeSpan.Zero));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, modifiers, false, TimeSpan.Zero));
        }

        public void Type(int letter) => _ = _input.Handle(new TextInput(Letters[letter], TimeSpan.Zero));

        public void ScrollTo(float offset) => _scroll!.ScrollTo(new Vector2(0, offset));

        public void Press(int x, int y)
        {
            Pointer(PointerInputKind.Move, x, y, PointerButton.None, PointerButtons.None, 0);
            Pointer(PointerInputKind.Down, x, y, PointerButton.Left, PointerButtons.Left, 1);
        }

        public void Move(int x, int y) => Pointer(PointerInputKind.Move, x, y, PointerButton.None, PointerButtons.Left, 0);

        public void Release(int x, int y) => Pointer(PointerInputKind.Up, x, y, PointerButton.Left, PointerButtons.None, 1);

        // Writes the other of the two orders of items 5 and 6.
        public void Swap() => _list!.Set(ReferenceEquals(_list.Peek(), _first) ? _swapped! : _first!);

        // A release that ends a drag of item 2, counted.
        public void Drop(int x, int y)
        {
            _turns++;
            Release(x, y);
        }

        // Esc cancels the drag; the button's up after it moves nothing.
        public void Cancel()
        {
            Key(XylemUI.Key.Escape, KeyModifiers.None);
            Release(10, 135);
        }

        public void FocusCheckRow()
        {
            _ = _tree.MainWindow.Focus.Focus(_checkRow.Node);
            Settle();
        }

        // Every Alt and arrow asked for a move, and the item moved has the focus.
        public void CheckMoves(int keys, int item)
        {
            if (_moves != keys || FocusedItem() != item)
            {
                throw new InvalidOperationException($"The keys asked for {_moves} moves, with the focus on item {FocusedItem()}.");
            }
        }

        // The drag shows the place before item 7 (y 135): item 6's row moved up by a row's length.
        public void CheckGap()
        {
            NodeHandle six = FindRow(6);
            if (six.IsNone || _tree.Nodes.GetRef(six).Visual?.Transform is not { M32: -RowHeight })
            {
                throw new InvalidOperationException("The drag did not move item 6's row up.");
            }
        }

        // Every release asked for its move.
        public void CheckDrops()
        {
            if (_drops != _turns)
            {
                throw new InvalidOperationException($"{_turns} releases asked for {_drops} moves.");
            }
        }

        // Each Space turned the check box's row.
        public void CheckChecks(int presses)
        {
            if (_checked.Peek() != ((presses & 1) == 1))
            {
                throw new InvalidOperationException("Space did not turn the check box's row each time.");
            }
        }

        // The animations' tick at the frame's time, which scrolls the list while the band is past its edge; the frame's own tick
        // after it, at the same time, scrolls it by nothing.
        public void Tick() => _tree.MainWindow.Animations.Tick(_time.GetElapsedTime(0));

        // The arrows moved the focus to the item after the run's last, and with no modifier or Shift selected it.
        public void CheckArrow(KeyModifiers modifiers, int item)
        {
            int focused = FocusedItem();
            if (focused != item)
            {
                throw new InvalidOperationException($"The arrows moved the focus to item {focused}, not {item}.");
            }

            int expected = modifiers switch
            {
                KeyModifiers.None => 1,
                KeyModifiers.Shift => focused + 1,
                _ => 1,
            };
            if (_selection.Count != expected)
            {
                throw new InvalidOperationException($"After the arrows {_selection.Count} items are selected, not {expected}.");
            }
        }

        // The last letter typed, a's after delta, found alpha.
        public void CheckTyped()
        {
            if (FocusedItem() != 1)
            {
                throw new InvalidOperationException("Typing a did not find alpha.");
            }
        }

        // The band from the room beside the rows to the point it moved to last selected the rows from the first.
        public void CheckBand(int last)
        {
            if (_selection.Count != last + 1 || !_selection.IsSelected(0) || !_selection.IsSelected(last))
            {
                throw new InvalidOperationException($"The band selected {_selection.Count} items, not the first {last + 1}.");
            }
        }

        // The band past the edge scrolled the list and took the rows it brought.
        public void CheckEdge()
        {
            if (_scroll!.OffsetValue.Y <= 0 || _selection.Count <= 20)
            {
                throw new InvalidOperationException("The band past the edge did not scroll the list.");
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
        }

        private static Element Band() => Box().Background(new Paint(Color.FromRgb(0x3366CC)));

        // The app's moves: Alt and the arrows swap items 5 and 6; a drop puts item 2 before item 8, and the next puts it back.
        private void Moved(IReadOnlyList<int> keys, MoveTarget<int> target)
        {
            if (keys.Count == 1 && keys[0] == 2)
            {
                _drops++;
                _list!.Set(target.Before == 8 ? _dropped! : _first!);
                return;
            }

            _moves++;
            _list!.Set(ReferenceEquals(_list.Peek(), _first) ? _swapped! : _first!);
        }

        private NodeHandle FindRow(int item)
        {
            for (NodeHandle at = _tree.Nodes.GetRef(_box.Node).FirstChild; !at.IsNone; at = _tree.Nodes.GetRef(at).NextSibling)
            {
                if (_rowItems.TryGetValue(at.Index, out int found) && found == item)
                {
                    return at;
                }
            }

            return default;
        }

        private void Pointer(PointerInputKind kind, int x, int y, PointerButton button, PointerButtons buttons, int clicks) =>
            _input.Handle(new PointerInput(kind, x, y, button, buttons, KeyModifiers.None, clicks, TimeSpan.Zero, PointerType.Mouse));

        private int FocusedItem()
        {
            for (NodeHandle at = _tree.MainWindow.Focus.Focused; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
            {
                if (_rowItems.TryGetValue(at.Index, out int item) && _tree.Nodes.GetRef(at).Parent == _box.Node)
                {
                    return item;
                }
            }

            return -1;
        }

        private Element MakeRow(ListRowLook<int> look)
        {
            _made++;
            IReadOnlySignal<bool> selected = look.IsSelected;
            Element row = Box()
                .Height(RowHeight)
                .Background(Computed.Create(() => new Paint(selected.Get() ? Color.FromRgb(0x3F4A66) : Color.FromRgb(0x2B3245))))
                .Focused(new PaintStyle { Background = Color.FromRgb(0x4F5A76) });
            _rowItems[row.Node.Index] = look.Item.Get();
            return row;
        }

        private Element MakeHeader(int group)
        {
            _madeHeaders++;
            return Box().Height(RowHeight).Background(new Paint((group & 1) == 0 ? Color.FromRgb(0x1B2030) : Color.FromRgb(0x202638)));
        }
    }

    // The scene's clock, which moves only when told.
    private sealed class SceneTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan time) => _ticks += time.Ticks;
    }

    private sealed class HeldFrames : IFrameScheduler
    {
        private Action? _callback;

        public void RequestFrame(Action callback) => _callback = callback;

        public void CancelFrame() => _callback = null;

        public void Drop() => _callback = null;

        // Runs the frame asked for, if any; whether there was one.
        public bool Run()
        {
            Action? callback = _callback;
            _callback = null;
            callback?.Invoke();
            return callback is not null;
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("No glyph is drawn.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) => throw new InvalidOperationException("No glyph is drawn.");
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
