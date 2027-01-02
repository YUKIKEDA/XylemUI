using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The moves of a data grid's columns (row DG1i, design §13.1, "列の順"; the owner's answers on Issue #1822's comments 8088014485,
// 8088157260, 8088229329 and 8116220848) over a headless window of 800 × 600. The grid is 400 × 300 below a focusable 50 × 20 box,
// at y 20; its rows are "r0" to "r9", and its columns 0 to 4 are 100 wide, with headers 20 high, the app's list moved by each
// request the grid makes. The cells hold text, so the tests are here and not in XylemUI.Primitives.Tests (testing rule).
public sealed class DataGridColumnMoveTests
{
    /// <summary>
    /// Control, Shift, and the arrows across on a header ask to move its column one place, and the header keeps the focus; the first
    /// column moves no further before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid whose columns move, column 1's header focused.
    ///
    /// Steps:
    /// - Control+Shift+Right; read the order and the focus. Control+Shift+Left twice, and once more; read the requests and the order.
    ///
    /// Expected:
    /// - 0 2 1 3 4; column 1's header. (1, 2), (1, 1), (1, 0), and no more; 1 0 2 3 4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveTheFocusedColumnOnePlace_AndItsHeaderKeepsTheFocus()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusHeader(1);

        scene.Press(Key.Right, KeyModifiers.Control | KeyModifiers.Shift);
        string after = scene.Order();
        NodeHandle focused = scene.App.Tree.MainWindow.Focus.Focused;
        scene.Press(Key.Left, KeyModifiers.Control | KeyModifiers.Shift);
        scene.Press(Key.Left, KeyModifiers.Control | KeyModifiers.Shift);
        scene.Press(Key.Left, KeyModifiers.Control | KeyModifiers.Shift);

        Assert.Equal("0 2 1 3 4", after);
        Assert.Equal(scene.HeaderOf(1), focused);
        Assert.Equal([(1, 2), (1, 1), (1, 0)], scene.Requests);
        Assert.Equal("1 0 2 3 4", scene.Order());
    }

    /// <summary>
    /// A grid with no MoveColumnRequested moves no column by the keys or by a drag.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid with no MoveColumnRequested, column 1's header focused.
    ///
    /// Steps:
    /// - Control+Shift+Right. Drag column 1's header 150 to the right, and read the header's transform; release.
    ///
    /// Expected:
    /// - The order 0 1 2 3 4 after both; no transform.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoRequest_MovesNoColumn()
    {
        await using Scene scene = await Scene.StartAsync(moves: false);
        scene.FocusHeader(1);

        scene.Press(Key.Right, KeyModifiers.Control | KeyModifiers.Shift);
        scene.DragHeader(1, 150);
        Matrix3x2? dragged = scene.TransformOf(1);
        scene.Release();

        Assert.Equal("0 1 2 3 4", scene.Order());
        Assert.True(dragged is null || dragged == Matrix3x2.Identity);
    }

    /// <summary>
    /// A column whose CanMove is false is not grabbed and does not move by the keys, but moves along when another moves past it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid whose column 1 cannot move.
    ///
    /// Steps:
    /// - Focus column 1's header; Control+Shift+Right. Drag it 150 to the right and release. Focus column 2's header;
    ///   Control+Shift+Left; read the requests and the order.
    ///
    /// Expected:
    /// - (2, 1) alone; 0 2 1 3 4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CanMoveFalse_IsNotGrabbed_ButMovesAlong()
    {
        await using Scene scene = await Scene.StartAsync(fixedColumn: 1);
        scene.FocusHeader(1);

        scene.Press(Key.Right, KeyModifiers.Control | KeyModifiers.Shift);
        scene.DragHeader(1, 150);
        scene.Release();
        scene.FocusHeader(2);
        scene.Press(Key.Left, KeyModifiers.Control | KeyModifiers.Shift);

        Assert.Equal([(2, 1)], scene.Requests);
        Assert.Equal("0 2 1 3 4", scene.Order());
    }

    /// <summary>
    /// No move takes a column across the border of the frozen columns: the keys stop at it, and a drag stops at the last place on
    /// its side.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid whose columns move, with two columns frozen.
    ///
    /// Steps:
    /// - Focus column 1's header; Control+Shift+Right. Focus column 2's header; Control+Shift+Left. Drag column 0's header 300 to the
    ///   right and release; read the requests.
    ///
    /// Expected:
    /// - (0, 1) alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FrozenBorder_IsNotCrossed()
    {
        await using Scene scene = await Scene.StartAsync(options: new() { FrozenCount = Signal.Create(2) });
        scene.FocusHeader(1);

        scene.Press(Key.Right, KeyModifiers.Control | KeyModifiers.Shift);
        scene.FocusHeader(2);
        scene.Press(Key.Left, KeyModifiers.Control | KeyModifiers.Shift);
        scene.DragHeader(0, 300);
        scene.Release();

        Assert.Equal([(0, 1)], scene.Requests);
    }

    /// <summary>
    /// A drag starts past the OS's drag size: the grabbed header follows the pointer, and each header it passed slides by its width
    /// over 200 ms to make room; the drop asks for the move once, the headers go back to their places, and the click that ends the
    /// drag sorts nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid whose columns move.
    ///
    /// Steps:
    /// - Press column 0's header at its middle; move 3 to the right; read its transform. Move to 210 to the right; read the
    ///   transforms of headers 1 to 3 50 ms later, and once the slides end. Release; read the requests, the transforms, and the sort.
    ///
    /// Expected:
    /// - None. 210, and headers 1 and 2 on their way to −100, header 3 at 0; then −100, −100, 0. (0, 2); none; no sort.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_FollowsThePointer_SlidesThePassedHeaders_AndAsksAtTheDrop()
    {
        await using Scene scene = await Scene.StartAsync();

        Vector2 middle = scene.Middle(0);
        scene.App.Pointer.Move((int)middle.X, (int)middle.Y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move((int)middle.X + 3, (int)middle.Y);
        _ = scene.App.PumpAndSettle();
        Matrix3x2? short_ = scene.TransformOf(0);
        scene.App.Pointer.Move((int)middle.X + 210, (int)middle.Y);
        scene.App.Pump(TimeSpan.Zero);
        scene.App.Pump(TimeSpan.FromMilliseconds(50));
        float grabbed = scene.TransformOf(0)!.Value.M31;
        float[] early = [scene.ShownX(1), scene.ShownX(2), scene.ShownX(3)];
        _ = scene.App.PumpAndSettle();
        float[] late = [scene.ShownX(1), scene.ShownX(2), scene.ShownX(3)];
        scene.Release();

        Assert.True(short_ is null || short_ == Matrix3x2.Identity);
        Assert.Equal(210, grabbed);
        Assert.InRange(early[0], -99.9f, -0.1f);
        Assert.InRange(early[1], -99.9f, -0.1f);
        Assert.Equal(0, early[2]);
        Assert.Equal([-100f, -100f, 0f], late);
        Assert.Equal([(0, 2)], scene.Requests);
        Assert.All([0, 1, 2, 3], column => Assert.Equal(0, scene.ShownX(column)));
        Assert.Empty(scene.Sort.Get());
    }

    /// <summary>
    /// With reduced motion, the passed headers take their places at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid whose columns move, in an app that reduces motion.
    ///
    /// Steps:
    /// - Drag column 0's header 210 to the right; run one frame; read the shown transforms of headers 1 and 2.
    ///
    /// Expected:
    /// - −100 and −100.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ReducedMotion_SlidesWithNoMotion()
    {
        await using Scene scene = await Scene.StartAsync(reduceMotion: true);

        scene.DragHeader(0, 210, settle: false);
        scene.App.Pump(TimeSpan.Zero);

        Assert.Equal([-100f, -100f], [scene.ShownX(1), scene.ShownX(2)]);
    }

    /// <summary>
    /// Escape during a drag ends it with no move: the headers go back, and the release asks for nothing and sorts nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid whose columns move.
    ///
    /// Steps:
    /// - Drag column 0's header 210 to the right; Escape; read the transforms of headers 0 to 2. Release; read the requests and the
    ///   sort.
    ///
    /// Expected:
    /// - All 0. None; no sort.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Escape_CancelsTheDrag()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.DragHeader(0, 210);
        scene.Press(Key.Escape);
        float[] shown = [scene.ShownX(0), scene.ShownX(1), scene.ShownX(2)];
        scene.Release();

        Assert.Equal([0f, 0f, 0f], shown);
        Assert.Empty(scene.Requests);
        Assert.Empty(scene.Sort.Get());
    }

    /// <summary>
    /// A drag at the right edge of the rows' box scrolls the grid across, and the column can go past the columns it showed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid whose columns move.
    ///
    /// Steps:
    /// - Drag column 0's header to 5 before the grid's right edge; let a second pass; release; read the position across and the
    ///   requests.
    ///
    /// Expected:
    /// - Past 0; one request of column 0, to a place past 3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_AtTheEdge_ScrollsAcross()
    {
        await using Scene scene = await Scene.StartAsync();
        Rect grid = scene.App.Frames.WindowBox(scene.Grid.Node);
        Vector2 middle = scene.Middle(0);

        scene.DragHeader(0, (int)(grid.X + grid.Width - 5 - middle.X));
        scene.App.Pump(TimeSpan.FromSeconds(1));
        scene.Release();

        Assert.True(scene.Scroll.Offset.Get().X > 0);
        (int column, int to) = Assert.Single(scene.Requests);
        Assert.Equal(0, column);
        Assert.True(to > 3);
    }

    /// <summary>
    /// An editing cell commits before its grid asks for a move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid whose columns move and edit, r0 focused, its current cell (r0, 0) in editing with "x" typed.
    ///
    /// Steps:
    /// - Drag column 1's header 110 to the right and release; read what happened in order.
    ///
    /// Expected:
    /// - The commit of "x" on r0, then the move of column 1 to 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Editing_CommitsBeforeTheMove()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.RowElement("r0"));
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.F2);
        _ = scene.App.Keyboard.Type("x");
        _ = scene.App.PumpAndSettle();

        scene.DragHeader(1, 110);
        scene.Release();

        Assert.Equal(["commit r0 r0.0x", "move 1 2"], scene.Log);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<int, Element> _headers = [];

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<IDataGridColumn<string, int>>> Columns { get; private set; } = null!;

        public Signal<IReadOnlyList<DataGridSort<int>>> Sort { get; } = Signal.Create<IReadOnlyList<DataGridSort<int>>>([]);

        public List<(int Column, int To)> Requests { get; } = [];

        public List<string> Log { get; } = [];

        public Element Grid { get; private set; }

        public ScrollState Scroll { get; private set; } = null!;

        public static async Task<Scene> StartAsync(
            bool moves = true,
            int fixedColumn = -1,
            DataGridOptions<string, string, int>? options = null,
            bool reduceMotion = false
        )
        {
            var scene = new Scene();
            var list = new IDataGridColumn<string, int>[5];
            for (int i = 0; i < list.Length; i++)
            {
                int column = i;
                list[i] = new DataGridColumn<string, int, string>(
                    column,
                    () => scene.MakeHeader(column),
                    s => $"{s}.{column}",
                    Signal.Create(ColumnWidth.Fixed(100))
                )
                {
                    CanMove = column != fixedColumn,
                    Commit = (row, value) =>
                    {
                        scene.Log.Add($"commit {row} {value}");
                        return null;
                    },
                };
            }

            scene.Columns = Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>(list);
            DataGridOptions<string, string, int> made = (options ?? new DataGridOptions<string, string, int>()) with
            {
                Sort = scene.Sort,
                MoveColumnRequested = moves ? scene.Move : null,
            };
            HeadlessOptions app = new() { ReduceMotion = reduceMotion };
            scene.App = await HeadlessApp.StartAsync(
                () =>
                {
                    scene.Grid = DataGrid(
                            Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, 10).Select(i => $"r{i}")]),
                            s => s,
                            scene.Columns,
                            new SelectionModel<string>(SelectionMode.Single),
                            made
                        )
                        .Width(400)
                        .Height(300);
                    return Column(Box().Width(50).Height(20).Focusable(), scene.Grid);
                },
                app
            );
            _ = scene.App.PumpAndSettle();
            scene.Scroll = scene.App.Tree.ScrollStateOf(scene.App.Tree.Nodes.GetRef(scene.RowOf("r0")).Parent)!;
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
        }

        // The columns' keys in the app's order.
        public string Order() => string.Join(' ', Columns.Get().Select(column => column.Key));

        // A column's header: the focusable node that holds the content its column made.
        public NodeHandle HeaderOf(int column) => App.Tree.Nodes.GetRef(_headers[column].Node).Parent;

        public void FocusHeader(int column)
        {
            _ = App.Focus(new Element(App.Tree, HeaderOf(column)));
            _ = App.PumpAndSettle();
        }

        public Vector2 Middle(int column)
        {
            Rect box = App.Frames.WindowBox(HeaderOf(column));
            return new Vector2(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        }

        // Presses a header at its middle and moves the pointer across by a distance, in two moves; then lets the slides end, or not.
        public void DragHeader(int column, int by, bool settle = true)
        {
            Vector2 middle = Middle(column);
            App.Pointer.Move((int)middle.X, (int)middle.Y);
            App.Pointer.Down();
            App.Pointer.Move((int)middle.X + (Math.Sign(by) * 10), (int)middle.Y);
            App.Pointer.Move((int)middle.X + by, (int)middle.Y);
            if (settle)
            {
                _ = App.PumpAndSettle();
            }
        }

        public void Release()
        {
            App.Pointer.Up();
            _ = App.PumpAndSettle();
        }

        public Matrix3x2? TransformOf(int column) => App.Tree.Nodes.GetRef(HeaderOf(column)).Visual?.Transform;

        // A header's shift across as drawn: its transition's value on the screen, or its own transform.
        public float ShownX(int column)
        {
            ref UiNode node = ref App.Tree.Nodes.GetRef(HeaderOf(column));
            Matrix3x2? shown = node.Visual?.Transitions is { } transitions ? transitions.ShownTransform : node.Visual?.Transform;
            return shown is { } m ? m.M31 : 0;
        }

        // A row's node: the row assistive technology reads at the item's place among the rows.
        public NodeHandle RowOf(string row) =>
            App.FindByRole(SemanticsRole.Row).First(r => App.AccessibilityOf(r).PositionInSet == int.Parse(row[1..]) + 1).Node;

        public Element RowElement(string row) => new(App.Tree, RowOf(row));

        private Element MakeHeader(int column)
        {
            Element header = Box().Height(20);
            _headers[column] = header;
            return header;
        }

        // Moves the column in the app's list, as the app does.
        private void Move(int column, int to)
        {
            Requests.Add((column, to));
            Log.Add($"move {column} {to}");
            var now = Columns.Get().ToList();
            IDataGridColumn<string, int> moved = now.First(c => c.Key == column);
            _ = now.Remove(moved);
            now.Insert(to, moved);
            Columns.Set(now);
        }
    }
}
