using System.Globalization;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The calendar's accessibility tree (row B12, design §13.1, "The date and time group", "Calendar", a11y) in a headless window of the
// "en" locale, whose clock starts on Saturday 2000-01-01 (TestTime.Start). The calendar's keys, modes, and views are tested in
// XylemUI.Desktop.Tests' CalendarTests.
public sealed class CalendarTests
{
    private static readonly DateOnly Today = new(2000, 1, 1);

    /// <summary>
    /// The month, the year, and the decade view put no row between a grid and its cells (design §13.1, "Calendar", a11y; Issue
    /// #1459): the heads and the cells stand right under the grid in their order, keep their names, and take the focus as before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar in January 2000 with ShowWeekNumbers and Monday as the first weekday, so that the month's grid has a row head
    ///   before each week.
    ///
    /// Steps:
    /// - Month view: read the role and the name of each child of the grid in the accessibility tree and look for a node of the role
    ///   Row; focus 2000-01-15 and press Down; read the focused cell's parent in the accessibility tree.
    /// - Press Control and Up for the year view, then again for the decade view; in each, read the period grid's children and look
    ///   for a Row; press Down and read the focused cell's parent.
    ///
    /// Expected:
    /// - Month view: no Row; 56 children, the column heads "Week" and "Monday" to "Sunday", then for each of the 6 weeks its row
    ///   head, named by the locale's week, and its 7 day cells from 1999-12-27 on, each named by its day's number and its whole date,
    ///   today's with "Today" after it; after Down, 2000-01-22 has the focus and its parent is the grid.
    /// - Year view: no Row; 12 cells "January 2000" to "December 2000"; after Down from January, "May 2000" has the focus, a child
    ///   of the grid.
    /// - Decade view: no Row; 12 cells "1999" to "2010"; after Down from 2000, "2004" has the focus, a child of the grid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Grids_PutNoRowBetweenTheGridAndItsCells()
    {
        var options = new CalendarOptions { ShowWeekNumbers = true, FirstDayOfWeek = DayOfWeek.Monday };
        await using Scene scene = await Scene.StartAsync(() => Calendar(options: options));

        Element grid = scene.Grid();
        (SemanticsRole, string?)[] month = Children(grid);
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Row));
        var expected = new List<(SemanticsRole, string?)> { (SemanticsRole.ColumnHeader, "Week") };
        expected.AddRange(Enumerable.Range(0, 7).Select(d => (SemanticsRole.ColumnHeader, (string?)((DayOfWeek)((d + 1) % 7)).ToString())));
        for (int week = 0; week < 6; week++)
        {
            DateOnly monday = new DateOnly(1999, 12, 27).AddDays(week * 7);
            DateOnly sunday = monday.AddDays(6);
            string number = CldrLocales.En.WeekOfYear(sunday, out _).ToString(CultureInfo.InvariantCulture);
            expected.Add((SemanticsRole.RowHeader, number));
            for (int day = 0; day < 7; day++)
            {
                DateOnly date = monday.AddDays(day);
                expected.Add((SemanticsRole.GridCell, DayName(date)));
            }
        }

        Assert.Equal(expected, month);
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 15)));
        _ = scene.App.Keyboard.Press(Key.Down);
        Assert.Equal((new DateOnly(2000, 1, 22), grid.Node), (scene.FocusedDate(), FocusedParent()));

        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        Element periods = scene.PeriodGrid();
        (SemanticsRole, string?)[] year = Children(periods);
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Row));
        string[] months = [.. Enumerable.Range(1, 12).Select(m => new DateOnly(2000, m, 1).ToString("MMMM yyyy", CultureInfo.InvariantCulture))];
        Assert.Equal([.. months.Select(m => (SemanticsRole.GridCell, (string?)m))], year);
        _ = scene.App.Focus(scene.App.FindByRole(SemanticsRole.GridCell, "January 2000")[0]);
        _ = scene.App.Keyboard.Press(Key.Down);
        Assert.Equal(("May 2000", periods.Node), (scene.FocusedName(), FocusedParent()));

        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        (SemanticsRole, string?)[] decade = Children(periods);
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Row));
        Assert.Equal(
            [.. Enumerable.Range(1999, 12).Select(y => (SemanticsRole.GridCell, (string?)y.ToString(CultureInfo.InvariantCulture)))],
            decade
        );
        _ = scene.App.Focus(scene.App.FindByRole(SemanticsRole.GridCell, "2000")[0]);
        _ = scene.App.Keyboard.Press(Key.Down);
        Assert.Equal(("2004", periods.Node), (scene.FocusedName(), FocusedParent()));

        // The role and the name of each child of a node in the accessibility tree, in order.
        (SemanticsRole, string?)[] Children(Element parent) =>
            [
                .. scene
                    .App.AccessibilityTree()
                    .Find(parent.Node)!
                    .Children.Select(c => (c.Role, scene.App.AccessibilityOf(new Element(scene.App.Tree, c.Node)).Name)),
            ];

        // The node of the focused cell's parent in the accessibility tree.
        NodeHandle FocusedParent() => scene.App.AccessibilityTree().Find(scene.App.Tree.Focus.Focused)!.Parent!.Node;

        static string DayName(DateOnly date) =>
            date.Day.ToString(CultureInfo.InvariantCulture)
            + ", "
            + date.ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture)
            + (date == Today ? ", Today" : string.Empty);
    }

    private sealed class Scene(HeadlessApp app, Element calendar) : IAsyncDisposable
    {
        public HeadlessApp App { get; } = app;

        public Element Calendar { get; } = calendar;

        public static async Task<Scene> StartAsync(Func<Element> calendar)
        {
            Element made = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () => made = calendar(),
                new HeadlessOptions { SupportedLocales = [CldrLocales.En], Width = 900 }
            );
            _ = app.PumpAndSettle();
            return new Scene(app, made);
        }

        public Element Grid() => App.FindByRole(SemanticsRole.Grid)[0];

        // The calendar's root holds its head, the month view, and the period grid.
        public Element PeriodGrid()
        {
            NodeHandle child = App.Tree.Nodes.GetRef(Calendar.Node).FirstChild;
            for (int i = 0; i < 2; i++)
            {
                child = App.Tree.Nodes.GetRef(child).NextSibling;
            }

            return new Element(App.Tree, child);
        }

        // The cell of a day: the cell whose name holds its whole date, the one that takes the focus first.
        public Element Day(DateOnly date)
        {
            string whole = date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);
            return App.FindByRole(SemanticsRole.GridCell)
                .Where(c => App.AccessibilityOf(c).Name!.Contains(whole, StringComparison.Ordinal))
                .OrderBy(c => App.AccessibilityOf(c).IsFocusable ? 0 : 1)
                .First();
        }

        public DateOnly FocusedDate()
        {
            string name = FocusedName()!;
            int comma = name.IndexOf(", ", StringComparison.Ordinal);
            string rest = name[(comma + 2)..];
            rest = rest.EndsWith(", Today", StringComparison.Ordinal) ? rest[..^", Today".Length] : rest;
            return DateOnly.ParseExact(rest, "dddd, MMMM d, yyyy", CultureInfo.InvariantCulture);
        }

        public string? FocusedName() => App.AccessibilityOf(new Element(App.Tree, App.Tree.Focus.Focused)).Name;

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
