namespace XylemUI.Primitives;

/// <summary>
/// Whether a dock's panel is a document or a tool (design §13.1, "ドッキング", answer 2-3 of Issue #2060).
/// </summary>
public enum DockPanelKind : byte
{
    /// <summary>A document: it opens in the documents' area, and closing it asks the app first.</summary>
    Document,

    /// <summary>A tool, such as an output or a list of files: it goes to an edge or the documents' area, and closing it hides it.</summary>
    Tool,
}
