namespace XylemUI.Text;

/// <summary>
/// How the glyphs of a font run lie (design §4.16, "字の向き").
/// </summary>
internal enum RunOrientation : byte
{
    /// <summary>The run is in a horizontal text.</summary>
    Horizontal,

    /// <summary>The run stands in a vertical text: shaped top to bottom.</summary>
    Upright,

    /// <summary>The run lies on its side in a vertical text: shaped as horizontal text and turned 90 degrees to the right.</summary>
    Sideways,
}
