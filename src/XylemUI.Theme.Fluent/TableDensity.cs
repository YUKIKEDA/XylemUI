namespace XylemUI.Theme.Fluent;

/// <summary>
/// How high the rows and the headers of a Fluent table are (design §13.1, "表と列のあるツリーの値"): WinUI's TableView's
/// <c>Density</c> (microsoft-ui-xaml 3f2cbed9, <c>controls/dev/TableView/TableView.idl</c> lines 41 to 47, and
/// <c>TableView_themeresources.xaml</c> lines 194 to 213).
/// </summary>
public enum TableDensity : byte
{
    /// <summary>
    /// The rows of the default: at least 32 high, the cells' padding 6 above and below.
    /// </summary>
    Standard,

    /// <summary>
    /// The low rows: at least 24 high, the cells' padding 2 above and below.
    /// </summary>
    Compact,

    /// <summary>
    /// The high rows: at least 40 high, the cells' padding 10 above and below.
    /// </summary>
    Comfortable,
}
