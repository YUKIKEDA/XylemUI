using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The height of a row while one of its cells is edited (row DG1, design §13.1, "編集中のセルの見た目"; the owner's answer, PR
// #1937's comment 8086111827) over a headless window of 800 × 600. The grid is 400 × 300, its rows are "r0" to "r199", which it
// makes only in its range, and its one column of 200 is a typed column of text that edits in an editor box of the height the test
// gives. A value of three lines ("a\nb\nc") makes a row higher than one of one line ("a"). The cells hold text, so the tests are
// here and not in XylemUI.Primitives.Tests (testing rule).
public sealed class DataGridEditingHeightTests
{
    private const string Tall = "a\nb\nc";

    /// <summary>
    /// A row keeps the height it had before the editing while one of its cells is edited in an editor lower than the cell's text, and
    /// has the same height when the editing ends; no other row moves at the start or at the end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r52's value of three lines, the others' of one; r52 current, scrolled into view, and focused; the editor 4 high, lower than
    ///   the three lines and than one line.
    ///
    /// Steps:
    /// - Read the boxes of r50 to r56; F2, and read them again; Esc, and read them again.
    ///
    /// Expected:
    /// - The three readings are the same, and r52 is higher than r51.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EditingAWrappedRow_KeepsItsHeight_AndMovesNoOtherRow()
    {
        await using Scene scene = await Scene.StartAsync(4);
        scene.Values["r52"].Set(Tall);
        scene.Edit("r52");
        Rect[] before = scene.Boxes(50, 56);

        scene.Press(Key.F2);
        Rect[] editing = scene.Boxes(50, 56);
        scene.Press(Key.Escape);
        Rect[] after = scene.Boxes(50, 56);

        Assert.True(scene.EditorWasMade);
        Assert.Equal(before, editing);
        Assert.Equal(before, after);
        Assert.True(before[2].Height > before[1].Height);
    }

    /// <summary>
    /// A committed value that needs another height changes nothing while the editing lasts; the row takes its new height when the
    /// editing ends, and only then do the rows below it move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Every value of one line; r52 current, scrolled into view, and focused; the editor 4 high.
    ///
    /// Steps:
    /// - Read the boxes of r50 to r56; F2; write three lines to the editor's value; read them; Enter; read them.
    ///
    /// Expected:
    /// - The second reading is the first; in the third (which Enter's move down may scroll), r50 and r51 lie as far above r52's top
    ///   as before, r52 is higher, and r53 to r56 lie further below r52's top by what r52 grew.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CommittedValueOfAnotherHeight_TakesItWhenTheEditingEnds()
    {
        await using Scene scene = await Scene.StartAsync(4);
        scene.Edit("r52");
        Rect[] before = scene.Boxes(50, 56);

        scene.Press(Key.F2);
        scene.LastLook!.Value.Value.Set(Tall);
        _ = scene.App.PumpAndSettle();
        Rect[] typed = scene.Boxes(50, 56);
        scene.Press(Key.Enter);
        Rect[] after = scene.Boxes(50, 56);

        Assert.Equal(before, typed);
        Assert.Equal(Tall, scene.Values["r52"].Peek());
        float grew = after[2].Height - before[2].Height;
        Assert.True(grew > 0);
        Assert.Equal(Offsets(before[..2], before[2]), Offsets(after[..2], after[2]));
        Assert.Equal([.. Offsets(before[3..], before[2]).Select(y => y + grew)], Offsets(after[3..], after[2]), new Near());
    }

    // How far each box's top lies below a row's top.
    private static float[] Offsets(Rect[] boxes, Rect from) => [.. boxes.Select(r => r.Y - from.Y)];

    // Two offsets alike to a thousandth of a pixel: the layout's sums of fractional heights differ in their last bits.
    private sealed class Near : IEqualityComparer<float>
    {
        public bool Equals(float x, float y) => Math.Abs(x - y) < 0.001f;

        public int GetHashCode(float obj) => 0;
    }

    private sealed class Scene : IAsyncDisposable
    {
        public HeadlessApp App { get; private set; } = null!;

        public SelectionModel<string> Selection { get; } = new(SelectionMode.Single);

        public Signal<DataGridCellKey<string, int>?> Current { get; } = Signal.Create<DataGridCellKey<string, int>?>(null);

        // The values, each a signal that the cell's text reads, so that a commit shows.
        public Dictionary<string, Signal<string>> Values { get; } = [];

        public IReadOnlyList<string> Rows { get; } = [.. Enumerable.Range(0, 200).Select(i => $"r{i}")];

        // The look the editor was given last.
        public DataGridEditorLook<string>? LastLook { get; private set; }

        public bool EditorWasMade => LastLook is not null;

        public static async Task<Scene> StartAsync(float editorHeight)
        {
            var scene = new Scene();
            foreach (string row in scene.Rows)
            {
                scene.Values[row] = Signal.Create("a");
            }

            IDataGridColumn<string, int>[] columns =
            [
                new DataGridColumn<string, int, string>(
                    0,
                    () => Box().Height(20),
                    row => scene.Values[row].Get(),
                    Signal.Create(ColumnWidth.Fixed(200))
                )
                {
                    Commit = (row, value) =>
                    {
                        scene.Values[row].Set(value);
                        return null;
                    },
                    Editor = look =>
                    {
                        scene.LastLook = look;
                        return Box().Width(200).Height(editorHeight).Focusable();
                    },
                },
            ];
            var options = new DataGridOptions<string, string, int> { CurrentCell = scene.Current };
            scene.App = await HeadlessApp.StartAsync(() =>
                DataGrid(
                        Signal.Create(scene.Rows),
                        s => s,
                        Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>(columns),
                        scene.Selection,
                        options
                    )
                    .Width(400)
                    .Height(300)
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public void Press(Key key)
        {
            _ = App.Keyboard.Press(key);
            _ = App.PumpAndSettle();
        }

        // Makes the row's cell current, scrolled into view, and its row focused.
        public void Edit(string row)
        {
            Current.Set(new DataGridCellKey<string, int>(row, 0));
            _ = App.PumpAndSettle();
            _ = App.Focus(RowElement(row));
            _ = App.PumpAndSettle();
        }

        // The window boxes of the rows from one index to another, both included.
        public Rect[] Boxes(int from, int to) =>
            [.. Enumerable.Range(from, to - from + 1).Select(i => App.Frames.WindowBox(RowElement($"r{i}").Node))];

        // The row of an item: the node with the role Row whose place in its set is the item's index and 1.
        private Element RowElement(string row)
        {
            int place = int.Parse(row[1..], System.Globalization.CultureInfo.InvariantCulture) + 1;
            return App.FindByRole(SemanticsRole.Row).First(r => App.AccessibilityOf(r).PositionInSet == place);
        }
    }
}
