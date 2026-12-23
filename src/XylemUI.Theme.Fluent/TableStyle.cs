using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// How a Fluent table and tree table look (design §13.1, "表と列のあるツリーの値"): WinUI's TableView's density, its lines, and its
/// banded and borderless styles (microsoft-ui-xaml 3f2cbed9, <c>controls/dev/TableView/TableView_themeresources.xaml</c> lines 228 to 246).
/// </summary>
public sealed record TableStyle
{
    /// <summary>
    /// Gets how high the rows and the headers are; <see cref="TableDensity.Standard"/> by default.
    /// </summary>
    public TableDensity Density { get; init; }

    /// <summary>
    /// Gets which lines the table draws between its rows and its cells; <see cref="TableGridLines.All"/> by default.
    /// </summary>
    public TableGridLines GridLines { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether every other row has a ground, from the second (WinUI's banded style,
    /// <c>TableView_themeresources.xaml</c> lines 240 to 242); <see langword="false"/> by default.
    /// </summary>
    public bool Banded { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether the table has no frame; <see langword="false"/> by default. Without a frame,
    /// the line after the last column shows too.
    /// </summary>
    public bool Borderless { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TableStyle";
        }

        var text = RecordText.Begin("TableStyle");
        return RecordText.End(text, PrintMembers(text));
    }
}
