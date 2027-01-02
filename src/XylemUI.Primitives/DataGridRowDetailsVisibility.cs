namespace XylemUI.Primitives;

/// <summary>
/// Which rows of a data grid show their details (design §13.1, "行の詳細"; the owner's answer on Issue #1822's comment 8116220848),
/// besides the rows the app opens with <c>OpenRowDetails</c>: WCT's <c>DataGridRowDetailsVisibilityMode</c>
/// (<c>DataGridEnumerations.cs</c> lines 129 to 145) and Avalonia's, of the same three values.
/// </summary>
public enum DataGridRowDetailsVisibility
{
    /// <summary>
    /// Only the selected rows show their details; the default.
    /// </summary>
    WhenSelected,

    /// <summary>
    /// Every row shows its details.
    /// </summary>
    Visible,

    /// <summary>
    /// No row shows its details but those the app opens.
    /// </summary>
    Collapsed,
}
