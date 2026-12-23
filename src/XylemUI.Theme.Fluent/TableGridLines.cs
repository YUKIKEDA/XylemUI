namespace XylemUI.Theme.Fluent;

/// <summary>
/// Which lines a Fluent table draws between its rows and its cells (design §13.1, "表と列のあるツリーの値"): WinUI's TableView's
/// <c>GridLinesVisibility</c> (microsoft-ui-xaml 3f2cbed9, <c>controls/dev/TableView/TableView.idl</c> lines 31 to 37). The lines
/// between the column headers show whatever the value is.
/// </summary>
public enum TableGridLines : byte
{
    /// <summary>
    /// A line below each row and between the cells, the default.
    /// </summary>
    All,

    /// <summary>
    /// A line below each row alone.
    /// </summary>
    Horizontal,

    /// <summary>
    /// No line.
    /// </summary>
    None,

    /// <summary>
    /// A line between the cells alone.
    /// </summary>
    Vertical,
}
