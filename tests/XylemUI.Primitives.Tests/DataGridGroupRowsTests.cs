namespace XylemUI.Primitives.Tests;

// The lines of a data grid whose rows are in groups (design §13.1, "行のグループ"; Issue #2361). An item is (name, city); the group's
// key is the city. The shown rows stand for what the filter leaves and the sort orders.
public sealed class DataGridGroupRowsTests
{
    private static readonly (string Name, string City)[] Items =
    [
        ("Sato", "Osaka"),
        ("Abe", "Tokyo"),
        ("Kato", "Osaka"),
        ("Ito", "Nagoya"),
        ("Baba", "Tokyo"),
    ];

    /// <summary>
    /// The groups are in the order their keys first come in the items, whatever order the shown rows are in, and each group's rows
    /// are in the shown order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The items, with Osaka first, then Tokyo, then Nagoya. The shown rows are the items sorted by name (Abe, Baba, Ito, Kato,
    ///   Sato), so that a Tokyo row comes first. Every group is open.
    ///
    /// Steps:
    /// - Make the lines and read each.
    ///
    /// Expected:
    /// - Osaka's header, Kato, Sato; Tokyo's header, Abe, Baba; Nagoya's header, Ito.
    /// </remarks>
    [Fact]
    public void Groups_FollowTheItemsOrder_AndRows_TheShownOrder()
    {
        var shown = Items.OrderBy(i => i.Name, StringComparer.Ordinal).ToArray();

        var lines = DataGridGroupRows<(string Name, string City), string>.Of(Items, shown, i => i.City, _ => true);

        Assert.Equal(["# Osaka", "Kato", "Sato", "# Tokyo", "Abe", "Baba", "# Nagoya", "Ito"], Texts(lines, shown));
    }

    /// <summary>
    /// A closed group shows its header only, keeps its count, and its rows have no line; the other groups' lines follow it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The items, shown in their order. Osaka is closed.
    ///
    /// Steps:
    /// - Make the lines; read them, Osaka's count, and the lines of Sato and Abe.
    ///
    /// Expected:
    /// - Osaka's header; Tokyo's header, Abe, Baba; Nagoya's header, Ito. Osaka's count is 2 and it is closed. Sato has no line (-1);
    ///   Abe is line 2.
    /// </remarks>
    [Fact]
    public void ClosedGroup_ShowsItsHeader_AndKeepsItsCount()
    {
        var lines = DataGridGroupRows<(string Name, string City), string>.Of(Items, Items, i => i.City, city => city != "Osaka");

        Assert.Equal(["# Osaka", "# Tokyo", "Abe", "Baba", "# Nagoya", "Ito"], Texts(lines, Items));
        Assert.Equal((2, false), (lines.CountOf(0), lines.IsExpanded(0)));
        Assert.Equal((-1, 2), (lines.LineOfRow(0), lines.LineOfRow(1)));
    }

    /// <summary>
    /// A group counts only the shown rows, and a group none of them is in does not show, though its key came first in the items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The shown rows are the items without Osaka's and without Baba, as a filter leaves them.
    ///
    /// Steps:
    /// - Make the lines; read them and the groups' counts.
    ///
    /// Expected:
    /// - Tokyo's header, Abe; Nagoya's header, Ito. Two groups, of 1 row each.
    /// </remarks>
    [Fact]
    public void Groups_CountTheShownRows_AndAnEmptyGroupDoesNotShow()
    {
        var shown = Items.Where(i => i.City != "Osaka" && i.Name != "Baba").ToArray();

        var lines = DataGridGroupRows<(string Name, string City), string>.Of(Items, shown, i => i.City, _ => true);

        Assert.Equal(["# Tokyo", "Abe", "# Nagoya", "Ito"], Texts(lines, shown));
        Assert.Equal((2, 1, 1), (lines.GroupCount, lines.CountOf(0), lines.CountOf(1)));
    }

    /// <summary>
    /// A row's place is within its group, and its group and line map back and forth; a header's group is the group it heads.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The items, shown in their order; every group is open.
    ///
    /// Steps:
    /// - Read the place, the group, and the line of each row; read the group of each header.
    ///
    /// Expected:
    /// - Places: Sato 0, Abe 0, Kato 1, Ito 0, Baba 1. Each row's line is a row's line, the row's own, in its group. Each header's
    ///   line heads its group.
    /// </remarks>
    [Fact]
    public void Rows_HaveTheirPlaceInTheirGroup()
    {
        var lines = DataGridGroupRows<(string Name, string City), string>.Of(Items, Items, i => i.City, _ => true);

        Assert.Equal([0, 0, 1, 0, 1], Enumerable.Range(0, Items.Length).Select(lines.PlaceOfRow));
        for (int row = 0; row < Items.Length; row++)
        {
            int line = lines.LineOfRow(row);
            Assert.Equal((false, row, lines.GroupOfRow(row)), (lines.IsHeader(line), lines.RowOf(line), lines.GroupOf(line)));
        }

        for (int group = 0; group < lines.GroupCount; group++)
        {
            int header = lines.HeaderOf(group);
            Assert.Equal((true, group), (lines.IsHeader(header), lines.GroupOf(header)));
        }
    }

    /// <summary>
    /// A header's line has no row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The items, shown in their order.
    ///
    /// Steps:
    /// - Read the row of line 0, Osaka's header.
    ///
    /// Expected:
    /// - ArgumentException.
    /// </remarks>
    [Fact]
    public void RowOf_AHeader_Throws()
    {
        var lines = DataGridGroupRows<(string Name, string City), string>.Of(Items, Items, i => i.City, _ => true);

        Assert.Throws<ArgumentException>(() => lines.RowOf(0));
    }

    private static string[] Texts(DataGridGroupRows<(string Name, string City), string> lines, (string Name, string City)[] shown) =>
        [
            .. Enumerable
                .Range(0, lines.Count)
                .Select(line => lines.IsHeader(line) ? "# " + lines.KeyOf(lines.GroupOf(line)) : shown[lines.RowOf(line)].Name),
        ];
}
