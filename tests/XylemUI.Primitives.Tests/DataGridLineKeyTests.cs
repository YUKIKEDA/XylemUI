namespace XylemUI.Primitives.Tests;

// The keys of a grouped data grid's lines (design §13.1, "行のグループの形"; Issue #2361): a row's key, or a group's.
public sealed class DataGridLineKeyTests
{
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
}
