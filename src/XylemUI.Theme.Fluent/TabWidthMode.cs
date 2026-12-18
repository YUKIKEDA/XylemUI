namespace XylemUI.Theme.Fluent;

/// <summary>
/// How wide the tabs of a Fluent document tab strip are (design §13.1, "テーマ"): WinUI's <c>TabViewWidthMode</c>
/// (<c>TabView.idl</c> lines 6 to 11).
/// </summary>
public enum TabWidthMode : byte
{
    /// <summary>
    /// Every tab takes the same width, the room for the tabs shared among them, from 100 to 240; past 100 the tabs scroll. The
    /// default.
    /// </summary>
    Equal,

    /// <summary>
    /// Each tab is as wide as its label, with no least or most width.
    /// </summary>
    SizeToContent,

    /// <summary>
    /// The selected tab is as wide as its label; the others show only their icon.
    /// </summary>
    Compact,
}
