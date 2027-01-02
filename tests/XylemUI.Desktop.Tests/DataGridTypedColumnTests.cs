using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The default text and editors of a data grid's columns of the types it knows (row DG1a, design §13.1, "列の型ごとの既定の編集の部品",
// and "NumberBox", "decimal の値") over a headless window of 800 × 600 in the "en" locale. The grid is 800 × 300 under a focusable
// 50 × 20 box; its rows are "r0" to "r9", 20 high, under headers 20 high, and each column is 90 wide. The columns, by key: 0 Count
// (int), 1 a column that only shows a box the scene makes, to find the rows by, 2 Ratio (double?), 3 Price (decimal), 4 Day
// (DateOnly), 5 At (DateTime?), 6 Done (bool), 7 Maybe (bool?). None gives a Format or an Editor; each commit writes the row's
// value and accepts it, except Count's, which refuses 13 with "Unlucky". The cells and editors hold text, so the tests are here and
// not in XylemUI.Primitives.Tests, which CI runs without HarfBuzz (testing rule).
public sealed class DataGridTypedColumnTests
{
    /// <summary>
    /// A cell shows its value in the locale's form: grouping for the numbers, at most 3 fraction digits for a double and a decimal,
    /// the date picker's form for a day, and no text for null.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 holds Count 1234, Ratio 1.23456, Price 12345.6789, and Day 2026-12-26; r1's Ratio is null.
    ///
    /// Steps:
    /// - Count the cells named "1,234", "1.235", "12,345.679", and "12/26/2026", and read the name of r1's Ratio cell.
    ///
    /// Expected:
    /// - One each; r1's Ratio cell has no name.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Cells_ShowTheValuesInTheLocalesForm()
    {
        await using Scene scene = await Scene.StartAsync();

        int[] found =
        [
            scene.App.FindByRole(SemanticsRole.GridCell, "1,234").Count,
            scene.App.FindByRole(SemanticsRole.GridCell, "1.235").Count,
            scene.App.FindByRole(SemanticsRole.GridCell, "12,345.679").Count,
            scene.App.FindByRole(SemanticsRole.GridCell, "12/26/2026").Count,
        ];

        Assert.Equal([1, 1, 1, 1], found);
        Assert.Equal(string.Empty, scene.TextOf("r1", 2));
    }

    /// <summary>
    /// The number box of a double shows every digit, not the cell's 3; Enter with the text unchanged leaves the value as it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0's Ratio is 1.23456; (r0, 2) is current.
    ///
    /// Steps:
    /// - F2; read the editor's text; Enter; read the value.
    ///
    /// Expected:
    /// - "1.23456"; 1.23456.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DoubleEditor_ShowsEveryDigit_AndAnUnchangedCommitKeepsTheValue()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r0", 2);

        scene.Press(Key.F2);
        string? text = scene.EditorText();
        scene.Press(Key.Enter);

        Assert.Equal("1.23456", text);
        Assert.Equal(1.23456, scene.Rows["r0"].Ratio);
    }

    /// <summary>
    /// A decimal column edits in a number box of a decimal, which loses no digit: a value of 20 significant digits is committed as
    /// typed, and Up moves it by the step with no digit lost.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - (r0, 3) is current.
    ///
    /// Steps:
    /// - F2; replace the text with "12345678901234567.89"; Enter; read the price. Make (r0, 3) current again; F2; Up; Enter; read the
    ///   price.
    ///
    /// Expected:
    /// - 12345678901234567.89; 12345678901234568.89.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DecimalEditor_LosesNoDigit()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r0", 3);

        scene.Press(Key.F2);
        scene.ReplaceText("12345678901234567.89");
        scene.Press(Key.Enter);
        decimal typed = scene.Rows["r0"].Price;
        scene.MakeCurrent("r0", 3);
        scene.Press(Key.F2);
        scene.Press(Key.Up);
        scene.Press(Key.Enter);

        Assert.Equal(12345678901234567.89m, typed);
        Assert.Equal(12345678901234568.89m, scene.Rows["r0"].Price);
    }

    /// <summary>
    /// The grid has its editor read what was typed before it commits (design §13.1, "確定の前に読む"): Tab commits the number typed in
    /// the number box of an int, the day typed in the date picker, and the segment stepped in the date and time field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0's Day is 2026-12-26 and its At 2026-12-26 14:30.
    ///
    /// Steps:
    /// - On (r0, 0): F2; replace the text with "42"; Tab. On (r0, 4): F2; replace the start field's text with "1/2/2027"; Tab. On
    ///   (r0, 5): F2; Down on its first segment, the month; Tab. Read the three values.
    ///
    /// Expected:
    /// - 42; 2027-01-02; 2026-11-26 14:30.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_CommitsWhatTheEditorHasNotReadYet()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.MakeCurrent("r0", 0);
        scene.Press(Key.F2);
        scene.ReplaceText("42");
        scene.Press(Key.Tab);
        scene.Press(Key.Escape);
        scene.MakeCurrent("r0", 4);
        scene.Press(Key.F2);
        scene.ReplaceText("1/2/2027");
        scene.Press(Key.Tab);
        scene.Press(Key.Escape);
        scene.MakeCurrent("r0", 5);
        scene.Press(Key.F2);
        scene.Press(Key.Down);
        scene.Press(Key.Tab);

        Assert.Equal(42, scene.Rows["r0"].Count);
        Assert.Equal(new DateOnly(2027, 1, 2), scene.Rows["r0"].Day);
        Assert.Equal(new DateTime(2026, 11, 26, 14, 30, 0), scene.Rows["r0"].At);
    }

    /// <summary>
    /// A press on another cell commits what the editor has not read yet, for each of the three parts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test above.
    ///
    /// Steps:
    /// - On (r0, 0): F2; replace the text with "7"; click r3's row-finding cell. On (r0, 4): F2; replace the text with "2/3/2027"; click
    ///   it. On (r0, 5): F2; Down; click it. Read the three values.
    ///
    /// Expected:
    /// - 7; 2027-02-03; 2026-11-26 14:30.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressOnAnotherCell_CommitsWhatTheEditorHasNotReadYet()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.MakeCurrent("r0", 0);
        scene.Press(Key.F2);
        scene.ReplaceText("7");
        scene.Click(scene.Marker("r3"));
        scene.MakeCurrent("r0", 4);
        scene.Press(Key.F2);
        scene.ReplaceText("2/3/2027");
        scene.Click(scene.Marker("r3"));
        scene.MakeCurrent("r0", 5);
        scene.Press(Key.F2);
        scene.Press(Key.Down);
        scene.Click(scene.Marker("r3"));

        Assert.Equal(7, scene.Rows["r0"].Count);
        Assert.Equal(new DateOnly(2027, 2, 3), scene.Rows["r0"].Day);
        Assert.Equal(new DateTime(2026, 11, 26, 14, 30, 0), scene.Rows["r0"].At);
    }

    /// <summary>
    /// A text the editor cannot read keeps the cell in editing with the part's reason, on Tab and on Enter, and the column's function
    /// is not called; an empty text of a column that cannot be null is refused too, and one that can be null commits null.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - (r0, 0) is current; r0's Ratio is 1.23456.
    ///
    /// Steps:
    /// - F2; replace the text with "abc"; Tab; read whether the editor holds the focus, the error frame's state, and the count. Replace
    ///   the text with nothing; Enter; read the same. Esc. On (r0, 2): F2; replace the text with nothing; Enter; read the ratio.
    ///
    /// Expected:
    /// - It does, shown, 1234, twice; null.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task UnreadableOrEmptyText_KeepsTheEditing()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r0", 0);

        scene.Press(Key.F2);
        scene.ReplaceText("abc");
        scene.Press(Key.Tab);
        (bool, bool, int) unreadable = (scene.EditorHasFocus("r0"), scene.ErrorShown(), scene.Rows["r0"].Count);
        scene.ReplaceText(string.Empty);
        scene.Press(Key.Enter);
        (bool, bool, int) empty = (scene.EditorHasFocus("r0"), scene.ErrorShown(), scene.Rows["r0"].Count);
        scene.Press(Key.Escape);
        scene.MakeCurrent("r0", 2);
        scene.Press(Key.F2);
        scene.ReplaceText(string.Empty);
        scene.Press(Key.Enter);

        Assert.Equal((true, true, 1234), unreadable);
        Assert.Equal((true, true, 1234), empty);
        Assert.Null(scene.Rows["r0"].Ratio);
    }

    /// <summary>
    /// A value the column's function refuses keeps the editing with its reason, as for a text column.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - (r0, 0) is current.
    ///
    /// Steps:
    /// - F2; replace the text with "13"; Enter; read whether the editor holds the focus, the error frame's state, and the count.
    ///
    /// Expected:
    /// - It does, shown, 1234.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RefusedValue_KeepsTheEditing()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r0", 0);

        scene.Press(Key.F2);
        scene.ReplaceText("13");
        scene.Press(Key.Enter);

        Assert.Equal((true, true, 1234), (scene.EditorHasFocus("r0"), scene.ErrorShown(), scene.Rows["r0"].Count));
    }

    /// <summary>
    /// A press on a check box's cell turns the value and commits it, current or not, with no editor; Space on the current one does
    /// too, in place of selecting the row; a bool? goes from off to on to neither to off. F2 there starts no editing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0's Done is false and its Maybe false; r0 focused, (r0, 0) current.
    ///
    /// Steps:
    /// - Click (r0, 6); read Done and whether an editor holds the focus. Space; read Done. F2; read whether an editor holds the focus.
    ///   Make (r0, 7) current; Space three times, reading Maybe after each.
    ///
    /// Expected:
    /// - True and no; false; no. True, null, false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CheckBoxCell_PressAndSpaceTurnAndCommit()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusRow("r0");

        scene.Click(scene.Cell("r0", 6));
        (bool, bool) pressed = (scene.Rows["r0"].Done, scene.EditorHasFocus("r0"));
        scene.Press(Key.Space);
        bool spaced = scene.Rows["r0"].Done;
        scene.Press(Key.F2);
        bool f2 = scene.EditorHasFocus("r0");
        scene.MakeCurrent("r0", 7);
        var maybe = new List<bool?>();
        for (int i = 0; i < 3; i++)
        {
            scene.Press(Key.Space);
            maybe.Add(scene.Rows["r0"].Maybe);
        }

        Assert.Equal((true, false), pressed);
        Assert.False(spaced);
        Assert.False(f2);
        Assert.Equal([true, null, false], maybe);
    }

    /// <summary>
    /// Assistive technology's click on a check box's cell does what a press does: in a column that edits it turns the value and
    /// commits it; in a column that only shows, it changes neither the app's value nor the state the box shows and reads.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0's Done and ReadDone are false; the column ReadDone shows ReadDone with no commit function.
    ///
    /// Steps:
    /// - Assistive technology's click on the box of (r0, ReadDone); read ReadDone and whether that box reads as checked. The same
    ///   on the box of (r0, Done), reading Done.
    ///
    /// Expected:
    /// - False and no; true and yes.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CheckBoxCell_ClickOfAssistiveTechnology_TurnsOnlyAColumnThatEdits()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.ClickOfAssistiveTechnology(scene.CheckBoxOf("r0", (int)Column.ReadDone));
        (bool, bool) readOnly = (scene.Rows["r0"].ReadDone.Peek(), scene.Checked(scene.CheckBoxOf("r0", (int)Column.ReadDone)));
        scene.ClickOfAssistiveTechnology(scene.CheckBoxOf("r0", (int)Column.Done));
        (bool, bool) edits = (scene.Rows["r0"].Done, scene.Checked(scene.CheckBoxOf("r0", (int)Column.Done)));

        Assert.Equal((false, false), readOnly);
        Assert.Equal((true, true), edits);
    }

    /// <summary>
    /// The app's change of a value that the cell of a check box reads through a signal is shown, and the grid commits nothing: the
    /// box that follows the change is not taken for a click, which would write the old value back. The app's own reader of the
    /// values, made before the grid, goes first, so that the cells' readers of each value run in another order than they were made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Done and ReadDone are read through signals; the column Done commits, and ReadDone shows with no commit function. The
    ///   app's reader of both, made before the grid, is disposed.
    ///
    /// Steps:
    /// - The app turns Done and ReadDone on, off, and on again in r0 and r1 together, the grid settling after each; read the
    ///   values, whether the boxes of (r0, Done), (r1, Done), (r0, ReadDone), and (r1, ReadDone) read as checked, and the commits.
    ///
    /// Expected:
    /// - The four values are on, the four boxes read as checked, and nothing was committed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CheckBoxCell_AppChangesTheValue_GridWritesNothingBack()
    {
        await using Scene scene = await Scene.StartAsync();
        Scope.Dispose(scene.Watcher);
        _ = scene.App.PumpAndSettle();

        foreach (bool on in new[] { true, false, true })
        {
            foreach (string row in new[] { "r0", "r1" })
            {
                scene.Rows[row].Done = on;
                scene.Rows[row].ReadDone.Set(on);
            }

            _ = scene.App.PumpAndSettle();
        }

        bool[] values = [scene.Rows["r0"].Done, scene.Rows["r1"].Done, scene.Rows["r0"].ReadDone.Peek(), scene.Rows["r1"].ReadDone.Peek()];
        bool[] boxes =
        [
            scene.Checked(scene.CheckBoxOf("r0", (int)Column.Done)),
            scene.Checked(scene.CheckBoxOf("r1", (int)Column.Done)),
            scene.Checked(scene.CheckBoxOf("r0", (int)Column.ReadDone)),
            scene.Checked(scene.CheckBoxOf("r1", (int)Column.ReadDone)),
        ];

        Assert.Equal([true, true, true, true], values);
        Assert.Equal([true, true, true, true], boxes);
        Assert.Empty(scene.Commits);
    }

    private enum Column
    {
        Count = 0,
        Marker = 1,
        Ratio = 2,
        Price = 3,
        Day = 4,
        At = 5,
        Done = 6,
        Maybe = 7,
        ReadDone = 8,
    }

    private sealed class Values
    {
        public int Count { get; set; }

        public double? Ratio { get; set; }

        public decimal Price { get; set; }

        public DateOnly Day { get; set; }

        public DateTime? At { get; set; }

        // Done is read through a signal, so that the grid's cells follow the app's change of it.
        public Signal<bool> DoneSignal { get; } = Signal.Create(false);

        public bool Done
        {
            get => DoneSignal.Get();
            set => DoneSignal.Set(value);
        }

        // What the column ReadDone shows, read through a signal of its own.
        public Signal<bool> ReadDone { get; } = Signal.Create(false);

        public bool? Maybe { get; set; } = false;
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _markers = [];

        public HeadlessApp App { get; private set; } = null!;

        public Signal<DataGridCellKey<string, int>?> Current { get; } = Signal.Create<DataGridCellKey<string, int>?>(null);

        public Dictionary<string, Values> Rows { get; } = [];

        // The values the columns' commit functions took, in order.
        public List<object?> Commits { get; } = [];

        // The app's own reader of every row's Done and ReadDone, made before the grid, so that it is the first reader of each.
        public ScopeHandle Watcher { get; private set; }

        // The error frames the grid asked for, and whether each was told to show.
        public List<IReadOnlySignal<bool>> ErrorFrames { get; } = [];

        public static async Task<Scene> StartAsync()
        {
            var scene = new Scene();
            for (int i = 0; i < 10; i++)
            {
                scene.Rows[$"r{i}"] = new Values
                {
                    Count = 1234,
                    Ratio = i == 1 ? null : 1.23456,
                    Price = 12345.6789m,
                    Day = new DateOnly(2026, 12, 26),
                    At = new DateTime(2026, 12, 26, 14, 30, 0),
                };
            }

            // Every row but r0 shows other values, so that r0's texts are the only ones of their kind.
            foreach ((string key, Values values) in scene.Rows.Where(row => row.Key != "r0"))
            {
                (values.Count, values.Price, values.Day) = (1, 1m, new DateOnly(2000, 1, 1));
                values.Ratio = values.Ratio is null ? null : 2;
            }

            IDataGridColumn<string, int>[] columns =
            [
                Typed(Column.Count, scene, v => v.Count, (v, x) => v.Count = x, refuse: x => x == 13 ? "Unlucky" : null),
                new TableColumn<string, int>((int)Column.Marker, () => Box().Height(20), item => scene.MakeMarker(item.Get()), Width()),
                Typed(Column.Ratio, scene, v => v.Ratio, (v, x) => v.Ratio = x),
                Typed(Column.Price, scene, v => v.Price, (v, x) => v.Price = x),
                Typed(Column.Day, scene, v => v.Day, (v, x) => v.Day = x),
                Typed(Column.At, scene, v => v.At, (v, x) => v.At = x),
                Typed(Column.Done, scene, v => v.Done, (v, x) => v.Done = x),
                Typed(Column.Maybe, scene, v => v.Maybe, (v, x) => v.Maybe = x),
                new DataGridColumn<string, int, bool>((int)Column.ReadDone, () => Box().Height(20), row => scene.Rows[row].ReadDone.Get(), Width()),
            ];
            var options = new DataGridOptions<string, string, int>
            {
                CurrentCell = scene.Current,
                ErrorFrame = shown =>
                {
                    scene.ErrorFrames.Add(shown);
                    return Box().Absolute(0, 0, 0, 0);
                },
            };
            scene.App = await HeadlessApp.StartAsync(
                () =>
                {
                    scene.Watcher = Scope.Create(() =>
                        _ = Effect.Create(() =>
                        {
                            foreach (Values values in scene.Rows.Values)
                            {
                                _ = (values.DoneSignal.Get(), values.ReadDone.Get());
                            }
                        })
                    );
                    return Column(
                        Box().Width(50).Height(20).Focusable(),
                        DataGrid(
                                Signal.Create<IReadOnlyList<string>>([.. scene.Rows.Keys]),
                                s => s,
                                Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>(columns),
                                new SelectionModel<string>(SelectionMode.Single),
                                options
                            )
                            .Width(800)
                            .Height(300)
                    );
                },
                new HeadlessOptions { SupportedLocales = [CldrLocales.En], SystemLocales = ["en-US"] }
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
        }

        public void ReplaceText(string text)
        {
            _ = App.Keyboard.Press(Key.A, KeyModifiers.Control);
            _ = App.Keyboard.Press(Key.Back);
            if (text.Length > 0)
            {
                _ = App.Keyboard.Type(text);
            }

            _ = App.PumpAndSettle();
        }

        public void Click(Element element)
        {
            App.Pointer.Click(element);
            _ = App.PumpAndSettle();
        }

        public void FocusRow(string row)
        {
            _ = App.Focus(new Element(App.Tree, RowOf(row)));
            _ = App.PumpAndSettle();
        }

        // The row's focus and a current cell of its, with no editing.
        public void MakeCurrent(string row, int column)
        {
            FocusRow(row);
            Current.Set(new DataGridCellKey<string, int>(row, column));
            _ = App.PumpAndSettle();
        }

        public Element Marker(string row) => _markers[row];

        // A row's cell of a column: the node with the role GridCell and the column's index among the row's children.
        public Element Cell(string row, int column)
        {
            AccessibilityTree tree = App.AccessibilityTree();
            for (NodeHandle child = App.Tree.Nodes.GetRef(RowOf(row)).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
            {
                if (tree.Find(child) is { Role: SemanticsRole.GridCell, ColumnIndex: var index } && index == column)
                {
                    return new Element(App.Tree, child);
                }
            }

            throw new InvalidOperationException($"No cell ({row}, {column}) is made.");
        }

        // The check box in a row's cell: the node under the cell with the role CheckBox.
        public NodeHandle CheckBoxOf(string row, int column)
        {
            AccessibilityTree tree = App.AccessibilityTree();
            var pending = new Stack<NodeHandle>([Cell(row, column).Node]);
            while (pending.TryPop(out NodeHandle node))
            {
                if (tree.Find(node) is { Role: SemanticsRole.CheckBox })
                {
                    return node;
                }

                for (NodeHandle child = App.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
                {
                    pending.Push(child);
                }
            }

            throw new InvalidOperationException($"No check box in ({row}, {column}).");
        }

        // Whether a check box reads as checked to assistive technology.
        public bool Checked(NodeHandle box) => App.AccessibilityOf(new Element(App.Tree, box)).States.HasFlag(SemanticsStates.Checked);

        public void ClickOfAssistiveTechnology(NodeHandle node)
        {
            App.Input.ClickFromKey(node, TimeSpan.Zero);
            _ = App.PumpAndSettle();
        }

        // The text of a row's cell: the name of the cell, which takes it from its content.
        public string TextOf(string row, int column) => App.AccessibilityOf(Cell(row, column)).Name ?? string.Empty;

        // The text of the focused field of the editor.
        public string? EditorText() => App.AccessibilityOf(new Element(App.Tree, App.Tree.MainWindow.Focus.Focused)).Value;

        public bool ErrorShown() => ErrorFrames.Count > 0 && ErrorFrames[^1].Get();

        // Whether the focus is in the row and not on the row itself: on its editor.
        public bool EditorHasFocus(string row)
        {
            NodeHandle rowNode = RowOf(row);
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            return focused != rowNode && Within(focused, rowNode);
        }

        // A row's node: the nearest node with the role Row above its marker.
        private NodeHandle RowOf(string row)
        {
            for (NodeHandle at = _markers[row].Node; ; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.AccessibilityTree().Find(at) is { Role: SemanticsRole.Row })
                {
                    return at;
                }
            }
        }

        private bool Within(NodeHandle node, NodeHandle ancestor)
        {
            for (NodeHandle at = node; !at.IsNone && App.Tree.Nodes.IsAlive(at); at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (at == ancestor)
                {
                    return true;
                }
            }

            return false;
        }

        private Element MakeMarker(string row)
        {
            Element marker = Box().Width(90).Height(20);
            _markers[row] = marker;
            return marker;
        }

        private static Signal<ColumnWidth> Width() => Signal.Create(ColumnWidth.Fixed(90));

        private static DataGridColumn<string, int, TValue> Typed<TValue>(
            Column key,
            Scene scene,
            Func<Values, TValue> value,
            Action<Values, TValue> write,
            Func<TValue, string?>? refuse = null
        ) =>
            new((int)key, () => Box().Height(20), row => value(scene.Rows[row]), Width())
            {
                Commit = (row, taken) =>
                {
                    if (refuse?.Invoke(taken) is { } reason)
                    {
                        return reason;
                    }

                    scene.Commits.Add(taken);
                    write(scene.Rows[row], taken);
                    return null;
                },
            };
    }
}
