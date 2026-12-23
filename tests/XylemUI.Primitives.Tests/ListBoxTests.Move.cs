using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The list box's requests to move rows (design §13.1, "Reordering") from Alt and the arrows: which rows move, where they go, the
// ends, the lists that do not move rows, and the steady state. The app's handler records each request as "keys > target" and moves
// the items as asked, unless a test says otherwise.
public sealed partial class ListBoxTests
{
    /// <summary>
    /// Alt and Down asks to move the focused row past the row after it when the row is not selected, and Alt and Up moves it back;
    /// the focus stays on the row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list whose i5 is selected, the focus on i2.
    ///
    /// Steps:
    /// - Alt+Down; read the request, the first five items, and the focused row. Alt+Up; read again.
    ///
    /// Expected:
    /// - "i2 > i4"; i0 i1 i3 i2 i4; i2. "i2 > i3"; i0 i1 i2 i3 i4; i2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AltArrows_MoveTheFocusedRow_WhenItIsNotSelected()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, focus: "i2");
        scene.Preset("i5");
        var seen = new List<string>();

        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        seen.Add($"{moves[^1]}; {Head(scene, 5)}; {scene.FocusedText()}");
        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        seen.Add($"{moves[^1]}; {Head(scene, 5)}; {scene.FocusedText()}");

        Assert.Equal(["i2 > i4; i0 i1 i3 i2 i4; i2", "i2 > i3; i0 i1 i2 i3 i4; i2"], seen);
    }

    /// <summary>
    /// When the focused row is selected, Alt and an arrow asks to move every selected row, in the order of the items: before the row
    /// before the first of them, or past the row after the last of them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list whose i4 and then i1 are selected (the selection's order is not the items'), the focus on i4; the handler
    ///   records the requests and does not move the items.
    ///
    /// Steps:
    /// - Alt+Up; Alt+Down.
    ///
    /// Expected:
    /// - "i1 i4 > i0"; "i1 i4 > i6".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AltArrows_MoveTheSelectedRows_InTheOrderOfTheItems()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Extended, moves, focus: "i4", apply: false);
        scene.Preset("i4 i1");

        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Alt);
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["i1 i4 > i0", "i1 i4 > i6"], moves);
    }

    /// <summary>
    /// After Select all, the rows that move are every item but those taken out, in the order of the items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list with every item selected (Control+A) and then i50 taken out (Deselect), the focus on i10; the
    ///   handler records the requests and does not move the items.
    ///
    /// Steps:
    /// - Alt+Up.
    ///
    /// Expected:
    /// - One request of 99 keys, i0 to i99 without i50 in order, before i50 (the first item that stays).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AltArrow_AfterSelectAll_MovesEveryItemButThoseTakenOut()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Extended, moves, focus: "i10", apply: false);
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        scene.Selection.Deselect("i50");
        _ = scene.App.PumpAndSettle();

        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();

        string expected = string.Join(' ', Enumerable.Range(0, 100).Where(i => i != 50).Select(i => $"i{i}")) + " > i50";
        Assert.Equal([expected], moves);
    }

    /// <summary>
    /// At the ends, a move that would leave the order as it is asks nothing; rows apart are gathered at the start or at the end; past
    /// the row before the last, the rows go to the end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list; the handler records the requests and does not move the items.
    ///
    /// Steps:
    /// - With i0 focused and nothing selected: Alt+Up. With i0 and i1 selected: Alt+Up. With i0 and i2 selected: Alt+Up. With i99
    ///   focused and nothing selected: Alt+Down. With i97 and i99 selected and i99 focused: Alt+Down. With i98 alone selected and
    ///   focused: Alt+Down. With i97 alone: Alt+Down.
    ///
    /// Expected:
    /// - Nothing, nothing, "i0 i2 > i1", nothing, "i97 i99 > end", "i98 > end", "i97 > i99".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AltArrows_AtTheEnds_AskNothingOrGatherTheRows()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Extended, moves, apply: false);
        var seen = new List<string>();

        void Move(string focus, string selected, Key key)
        {
            scene.Selection.Clear();
            scene.Preset(selected);
            _ = scene.App.Focus(scene.Row(focus));
            _ = scene.App.PumpAndSettle();
            int before = moves.Count;
            _ = scene.App.Keyboard.Press(key, KeyModifiers.Alt);
            _ = scene.App.PumpAndSettle();
            seen.Add(moves.Count == before ? "nothing" : moves[^1]);
        }

        Move("i0", string.Empty, Key.Up);
        Move("i0", "i1 i0", Key.Up);
        Move("i0", "i2 i0", Key.Up);
        _ = scene.App.Keyboard.Press(Key.End);
        _ = scene.App.PumpAndSettle();
        Move("i99", string.Empty, Key.Down);
        Move("i99", "i97 i99", Key.Down);
        Move("i98", "i98", Key.Down);
        Move("i97", "i97", Key.Down);

        Assert.Equal(["nothing", "nothing", "i0 i2 > i1", "nothing", "i97 i99 > end", "i98 > end", "i97 > i99"], seen);
    }

    /// <summary>
    /// A horizontal list moves rows with Alt and the left and the right arrows, and leaves Alt and the up and the down arrows to its
    /// ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A horizontal multiple list, the focus on i2; the handler records the requests and does not move the items; the root counts the
    ///   key downs that reach it.
    ///
    /// Steps:
    /// - Alt+Right; Alt+Left; Alt+Down; Alt+Up.
    ///
    /// Expected:
    /// - "i2 > i4", "i2 > i1"; the root saw the two last keys.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Horizontal_AltLeftAndRight_MoveRows()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, focus: "i2", apply: false, horizontal: true);
        _ = scene.App.Keyboard.Press(Key.Right, KeyModifiers.Alt);
        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Alt);
        int reached = scene.KeysReachingTheRoot(() =>
        {
            _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
            _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Alt);
        });
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["i2 > i4", "i2 > i1"], moves);
        Assert.Equal(2, reached);
    }

    /// <summary>
    /// A list with no handler of moves, and a list with groups that has one, ask nothing and leave Alt and the arrows to their
    /// ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list without OnMove, the focus on i2; a list with groups with OnMove, the focus on i2.
    ///
    /// Steps:
    /// - In each: Alt+Down and Alt+Up, counting the key downs that reach the root.
    ///
    /// Expected:
    /// - 2 and 2; the second list's handler was never called; the items are as they were.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoHandler_OrGroups_AskNothing_AndPassTheKeysOn()
    {
        var reached = new List<int>();
        await using (Scene plain = await Scene.StartAsync(SelectionMode.Multiple, focus: "i2"))
        {
            reached.Add(
                plain.KeysReachingTheRoot(() =>
                {
                    _ = plain.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
                    _ = plain.App.Keyboard.Press(Key.Up, KeyModifiers.Alt);
                })
            );
            _ = plain.App.PumpAndSettle();
        }

        var moves = new List<string>();
        await using (Scene grouped = await StartMoving(SelectionMode.Multiple, moves, focus: "i2", groups: true))
        {
            reached.Add(
                grouped.KeysReachingTheRoot(() =>
                {
                    _ = grouped.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
                    _ = grouped.App.Keyboard.Press(Key.Up, KeyModifiers.Alt);
                })
            );
            _ = grouped.App.PumpAndSettle();
            Assert.Equal("i0 i1 i2 i3 i4", Head(grouped, 5));
        }

        Assert.Equal([2, 2], reached);
        Assert.Empty(moves);
    }

    /// <summary>
    /// A row moved out of the viewport by Alt and an arrow is brought into view when the app writes the moved items inside the call.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list of 100 rows of 20 in a list 200 tall (i0 to i9 show), the focus on i9.
    ///
    /// Steps:
    /// - Alt+Down, settle; read whether the list draws the row, which it does when the row meets the viewport.
    ///
    /// Expected:
    /// - i9 is the eleventh item, focused, and drawn (at 200 to 220 it would be past the viewport, 0 to 200, unscrolled).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AltArrow_BringsTheMovedRowIntoView()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, focus: "i9");

        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        Assert.Equal("i9", scene.Items.Get()[10]);
        Assert.Equal("i9", scene.FocusedText());
        Assert.True(scene.List.Draws(scene.Row("i9").Node));
    }

    /// <summary>
    /// A row moved by Alt and an arrow is brought into view also when the app moves it in the list the items' signal holds and sets
    /// the signal again with that list, through a comparer that lets the same list notify.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list of 100 rows of 20 in a list 200 tall (i0 to i9 show), the items in a list the app changes in place, their
    ///   signal with a comparer that finds no two values equal; the focus on i9.
    ///
    /// Steps:
    /// - Alt+Down: the handler moves i9 after i10 in the same list and sets the signal with it; settle; read whether the list draws
    ///   the row.
    ///
    /// Expected:
    /// - i9 is the eleventh item, focused, and drawn (without the signal's version in the check, the same list read as no change and
    ///   the row stayed past the viewport).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AltArrow_BringsTheMovedRowIntoView_WhenTheSameListIsSetAgain()
    {
        List<string> list = [.. Enumerable.Range(0, 100).Select(i => $"i{i}")];
        Signal<IReadOnlyList<string>>? items = null;
        var options = new ListBoxOptions<string, string>
        {
            OnMove = (keys, target) =>
            {
                string[] moved = Moved(list, keys, target);
                list.Clear();
                list.AddRange(moved);
                items!.Set(list);
            },
        };
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, options, focus: "i9", itemsComparer: NeverEqual.Instance);
        items = scene.Items;
        items.Set(list);
        _ = scene.App.PumpAndSettle();

        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        Assert.Equal("i9", scene.Items.Get()[10]);
        Assert.Equal("i9", scene.FocusedText());
        Assert.True(scene.List.Draws(scene.Row("i9").Node));
    }

    /// <summary>
    /// Moving a row down and up again, with the app swapping two lists it made before, allocates nothing in the steady state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list whose handler writes one of two lists made before (i4 before i3, and the first order), the focus on i3. The
    ///   rows that move are below the first row shown: a move of that row makes the list follow it (design §3.4, the anchor), which
    ///   makes a row.
    ///
    /// Steps:
    /// - Warm up 100 steps; then 1,000 steps in the measuring helper, each Alt+Down on even indices and Alt+Up on odd ones, and a
    ///   settle.
    ///
    /// Expected:
    /// - No allocation; the focus is on i3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_AltArrows_AllocateNothing()
    {
        IReadOnlyList<string> first = [.. Enumerable.Range(0, 100).Select(i => $"i{i}")];
        IReadOnlyList<string> swapped = [first[0], first[1], first[2], first[4], first[3], .. first.Skip(5)];
        Signal<IReadOnlyList<string>>? items = null;
        var options = new ListBoxOptions<string, string>
        {
            OnMove = (keys, target) => items!.Set(ReferenceEquals(items.Peek(), first) ? swapped : first),
        };
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, options, items: [.. first]);
        items = scene.Items;
        items.Set(first);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Row("i3"));
        _ = scene.App.PumpAndSettle();

        void Step(int i)
        {
            _ = scene.App.Keyboard.Press((i & 1) == 0 ? Key.Down : Key.Up, KeyModifiers.Alt);
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, i => Step(i + 1_000_000));
        Assert.Equal("i3", scene.FocusedText());
    }

    // A list whose handler of moves records each request and, unless apply is false, moves the items as asked. With preview, or
    // with previews to record the keys each gets, the drags' preview is a box of its own, so that the scene's rows stay.
    private static async Task<Scene> StartMoving(
        SelectionMode mode,
        List<string> moves,
        string? focus = null,
        bool apply = true,
        bool horizontal = false,
        bool groups = false,
        bool preview = false,
        List<string>? previews = null,
        MoveTransition? slide = null,
        HeadlessOptions? app = null
    )
    {
        Scene? scene = null;
        var options = new ListBoxOptions<string, string>
        {
            MoveTransition = slide,
            MovePreview =
                preview || previews is not null
                    ? keys =>
                    {
                        previews?.Add(string.Join(' ', keys));
                        return Box().Width(10).Height(10);
                    }
                    : null,
            OnMove = (keys, target) =>
            {
                moves.Add(string.Join(' ', keys) + " > " + (target.AtEnd ? "end" : target.Before));
                if (apply)
                {
                    scene!.Items.Set(Moved(scene.Items.Peek(), keys, target));
                }
            },
        };
        scene = await Scene.StartAsync(mode, options, focus: focus, horizontal: horizontal, groups: groups, app: app);
        return scene;
    }

    // The items with the keys taken out and put before the target, or at the end.
    private static string[] Moved(IReadOnlyList<string> items, IReadOnlyList<string> keys, MoveTarget<string> target)
    {
        var rest = items.Where(i => !keys.Contains(i)).ToList();
        int at = target.AtEnd ? rest.Count : rest.IndexOf(target.Before);
        rest.InsertRange(at, keys);
        return [.. rest];
    }

    private static string Head(Scene scene, int count) => string.Join(' ', scene.Items.Get().Take(count));

    // A comparer that finds no two lists equal, so that a signal set again with the list it holds notifies.
    private sealed class NeverEqual : IEqualityComparer<IReadOnlyList<string>>
    {
        public static readonly NeverEqual Instance = new();

        public bool Equals(IReadOnlyList<string>? x, IReadOnlyList<string>? y) => false;

        public int GetHashCode(IReadOnlyList<string> obj) => 0;
    }
}
