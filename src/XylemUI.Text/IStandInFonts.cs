namespace XylemUI.Text;

/// <summary>
/// Marks a font provider whose font stands in for every font of the OS, as the tests' does: a glyph it does not have says nothing of
/// what a user would see, so nothing is left out of a part for it (an emoji picker's emoji, design §13.1, "絵文字の選択").
/// </summary>
internal interface IStandInFonts;
