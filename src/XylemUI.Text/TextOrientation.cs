namespace XylemUI.Text;

/// <summary>
/// How the characters of vertical text stand (design §4.16, "字の向き"; CSS Writing Modes 4 §5.1, <c>text-orientation</c>).
/// </summary>
internal enum TextOrientation : byte
{
    /// <summary>
    /// By each character's vertical orientation (UAX #50): those of U, Tu, and Tr stand, and those of R lie on their side, turned
    /// 90 degrees to the right. A character of Tr whose font has no vertical form lies on its side too. Japanese stands, and an
    /// English word lies. The default.
    /// </summary>
    Mixed,

    /// <summary>Every character stands.</summary>
    Upright,

    /// <summary>Every character lies on its side, turned 90 degrees to the right.</summary>
    Sideways,
}
