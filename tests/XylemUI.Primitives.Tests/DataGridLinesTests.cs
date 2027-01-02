namespace XylemUI.Primitives.Tests;

// The keys of a grouped data grid's lines and where its current line goes (design §13.1, "行のグループの形"; Issue #2361). An item is
// (name, city); a row's key is the name and its group's key the city. The items are Sato (Osaka), Abe (Tokyo), Kato (Osaka).
public sealed class DataGridLinesTests
{
    private static readonly (string Name, string City)[] Items = [("Sato", "Osaka"), ("Abe", "Tokyo"), ("Kato", "Osaka")];

    /// <summary>
    /// Each line's key is its row's or its group's, and the key finds the line again; a row of a closed group has no line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The items, shown in their order; Tokyo is closed.
    ///
    /// Steps:
    /// - Read each line's key and find its line; find Abe's line.
    ///
    /// Expected:
    /// - Header Osaka, row Sato, row Kato, header Tokyo, each at its own line. Abe has no line.
    /// </remarks>
    [Fact]
    public void Keys_FindTheirLines()
    {
        var lines = Lines(city => city != "Tokyo");

        Assert.Equal(
            [
                DataGridLineKey<string, string>.OfHeader("Osaka"),
                DataGridLineKey<string, string>.OfRow("Sato"),
                DataGridLineKey<string, string>.OfRow("Kato"),
                DataGridLineKey<string, string>.OfHeader("Tokyo"),
            ],
            Enumerable.Range(0, lines.Count).Select(lines.KeyOf)
        );
        for (int line = 0; line < lines.Count; line++)
        {
            Assert.True(lines.TryLineOf(lines.KeyOf(line), out int found));
            Assert.Equal(line, found);
        }

        Assert.False(lines.TryLineOf(DataGridLineKey<string, string>.OfRow("Abe"), out int abe));
        Assert.Equal(-1, abe);
    }

    /// <summary>
    /// A row and a header with keys of the same text are different lines.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Compare the keys of row "Osaka" and header "Osaka", and two keys of header "Osaka".
    ///
    /// Expected:
    /// - The row's and the header's differ; the two headers' are equal, with the same hash.
    /// </remarks>
    [Fact]
    public void RowAndHeader_OfTheSameText_Differ()
    {
        var row = DataGridLineKey<string, string>.OfRow("Osaka");
        var header = DataGridLineKey<string, string>.OfHeader("Osaka");

        Assert.NotEqual(row, header);
        Assert.Equal(header, DataGridLineKey<string, string>.OfHeader("Osaka"));
        Assert.Equal(header.GetHashCode(), DataGridLineKey<string, string>.OfHeader("Osaka").GetHashCode());
    }

    /// <summary>
    /// When a group closes, its current row goes to the group's header; a line that still shows stays where it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The items, shown in their order; Osaka is closed.
    ///
    /// Steps:
    /// - Follow row Kato, row Abe, and header Osaka after the toggle.
    ///
    /// Expected:
    /// - Kato goes to Osaka's header, line 0. Abe stays at its line, 2. Osaka's header stays at line 0.
    /// </remarks>
    [Fact]
    public void AfterToggle_ARowOfAClosedGroup_GoesToItsHeader()
    {
        var lines = Lines(city => city != "Osaka");

        Assert.Equal(
            (0, 2, 0),
            (
                lines.AfterToggle(DataGridLineKey<string, string>.OfRow("Kato")),
                lines.AfterToggle(DataGridLineKey<string, string>.OfRow("Abe")),
                lines.AfterToggle(DataGridLineKey<string, string>.OfHeader("Osaka"))
            )
        );
    }

    /// <summary>
    /// After a sort or a filter, the current line is the line at the same number, a header included, or the last line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The items, shown in their order; every group is open: header Osaka, Sato, Kato, header Tokyo, Abe.
    ///
    /// Steps:
    /// - Take the line at numbers 3 and 9; and at 0 in lines with no rows.
    ///
    /// Expected:
    /// - 3 (Tokyo's header), 4 (the last line), and -1.
    /// </remarks>
    [Fact]
    public void AtSameNumber_IsTheLineThereNow_OrTheLast()
    {
        var lines = Lines(_ => true);
        var empty = new DataGridLines<(string Name, string City), string, string>(
            DataGridGroupRows<(string Name, string City), string>.Of(Items, [], i => i.City, _ => true),
            [],
            i => i.Name
        );

        Assert.Equal((3, 4, -1), (lines.AtSameNumber(3), lines.AtSameNumber(9), empty.AtSameNumber(0)));
        Assert.True(lines.Rows.IsHeader(3));
    }

    private static DataGridLines<(string Name, string City), string, string> Lines(Func<string, bool> isExpanded) =>
        new(DataGridGroupRows<(string Name, string City), string>.Of(Items, Items, i => i.City, isExpanded), Items, i => i.Name);
}
