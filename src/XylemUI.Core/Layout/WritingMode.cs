namespace XylemUI;

/// <summary>
/// The direction a text's lines run and stack in (design §3.6 and §4.16; CSS Writing Modes 4 §3.2, <c>writing-mode</c>).
/// </summary>
internal enum WritingMode : byte
{
    /// <summary>The lines run across and stack from top to bottom. The default.</summary>
    HorizontalTb,

    /// <summary>The lines run from top to bottom and stack from right to left, as Japanese books do.</summary>
    VerticalRl,

    /// <summary>The lines run from top to bottom and stack from left to right.</summary>
    VerticalLr,
}
