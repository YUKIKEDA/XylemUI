namespace XylemUI.Primitives;

/// <summary>
/// The places a dock's panel may be put (design §13.1, "ドッキング", "置ける所と端の数"): the four edges, the documents' area, and
/// floating windows. A document's places never include an edge.
/// </summary>
[Flags]
public enum DockPlaces : byte
{
    /// <summary>Nowhere.</summary>
    None = 0,

    /// <summary>The left edge.</summary>
    Left = 1,

    /// <summary>The top edge.</summary>
    Top = 2,

    /// <summary>The right edge.</summary>
    Right = 4,

    /// <summary>The bottom edge.</summary>
    Bottom = 8,

    /// <summary>The documents' area.</summary>
    Documents = 16,

    /// <summary>A floating window.</summary>
    Floating = 32,

    /// <summary>Every place.</summary>
    All = 63,
}
